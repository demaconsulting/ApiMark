# ApiMark Fuzz Testing

This folder holds the fuzz testing of ApiMark: a harness with its targets, the seed corpora, the libFuzzer
dictionaries, and `run-fuzz.ps1`, which builds, instruments, and runs them. The harness is deliberately outside
`ApiMark.slnx` and outside the project roots of `build.ps1`, so the normal build and test runs never build it. What
the normal build does run is the replay of every committed seed (`test/ApiMark.Fuzz.Tests`).

## Approach

ApiMark reads input that it does not control: the JSON AST that clang prints for the headers of a user. A *target* is
one real code path of ApiMark driven by one input:

- A target returns normally when the input was handled, including when ApiMark rejected it with an exception that the
  code path documents for such input.
- A target throws when ApiMark threw something it does not document for that input, or when an oracle of the target
  found the result inconsistent with the documented contract (`FuzzCrashException`).
- A hang, an out-of-memory condition, and a stack overflow cannot be caught. They are found by the limits of the
  driver (`-timeout=30` seconds, `-rss_limit_mb=4096`, and the .NET heap limit, all set by `run-fuzz.ps1`, which the
  scheduled workflow runs). The managed memory of the target is capped by the .NET heap limit
  (`DOTNET_GCHeapHardLimit`, 4 GiB): `libfuzzer-dotnet` runs the target as a child process, so `-rss_limit_mb`
  measures the native driver and is only a backstop. The replay (the `replay` command, and the replay tests in the
  normal build) enforces a time deadline of 30 seconds per input through one shared mechanism
  (`Targets/SeedReplay.cs`): a hang fails the replay and names the input, so a saved `timeout-*` artifact does not
  block it. The first hang ends the replay; replay a hanging input alone, in its own process, or use libFuzzer's
  `-timeout` for full isolation.

**SharpFuzz** instruments the assemblies under test (ApiMark.Core, ApiMark.Cpp, and FileScope), so that **libFuzzer**
(`libfuzzer-dotnet`) can mutate inputs toward new branches. The assembly that holds the loop (`ApiMark.Fuzz`) must
never be instrumented: that crashes the process at start-up. The target code is therefore in the harness and the code
under test is in the instrumented libraries.

The code under test keeps its scratch folders when the `DEMA_KEEP_TEMP` environment variable is set. Every input
creates one, so `run-fuzz.ps1` unsets the variable for the fuzz and replay runs and restores it afterwards; a manual
run must unset it too.

## Targets

- `clang-json`: `ClangAstParser.PruneAstForTests`, which spools the input to a temporary file, reads it once with the
  streaming reader of the C++ generator, replays every location to decide which declarations are in the selected
  header, writes the pruned document, and parses it back. The layout is fixed: the public include root
  `/apimark-fuzz/include` and the selected header `/apimark-fuzz/include/api.h`. On Windows these paths resolve onto
  the current drive, and so do the input paths that spell them, so ownership is decided the same way on every
  operating system.
  - Handled by design: a `JsonException` when the input is not one valid JSON value, and an
    `InvalidOperationException` of exactly that type when the parser fails to decode a string or property name of the
    input (an escaped lone surrogate, which clang never prints), or when the scratch folder or temporary file cannot be
    used (the exception wraps an `IOException` or `UnauthorizedAccessException`). A decode failure is accepted only when
    System.Text.Json threw it, without an inner exception, and with a message that the validity check got from the same
    reader for a string of this input (even in an input that it then rejects); an input with such a string does not
    make any other exception acceptable. Any other `InvalidOperationException` is a defect: a value of an unexpected
    JSON type must be tolerated, because the shape of clang's output changes between versions.
  - Oracles: the input is read first with the reader options of the parser (a JSON error on an input that this validity
    check accepts is a defect, and so is success on an input that it rejects). The pruned text must be one valid JSON
    value, no larger than the input, and is compared with the input node by node at every depth, by raw bytes: pruning
    only leaves out `inner` properties of namespace-scope nodes and copies every other token unchanged (it never
    rewrites or injects a location's `file`). The root keeps every property in order, and every value other than an
    `inner` array; an `inner` array of the root, or a kept one of a namespace, an `extern` block, or a template that
    pruning can reduce, keeps every element in place; each namespace-scope node keeps every property other than
    `inner`, in order and unchanged; and an `inner` property may be missing only where pruning can leave it out (a
    namespace with a reserved name, or a declaration other than a namespace, an `extern` block, or a template, with a
    string `id` and a non-empty `loc`). Otherwise a kept `inner` must be unchanged.
  - Oracle limit: ownership comes from the location replay, which the oracle does not repeat, so it checks necessary
    conditions only. A node that pruning could reduce or leave out by its properties is accepted whether or not it was,
    so a defect that only drops or keeps the `inner` of such a node is not seen.
  - Not checked: idempotence. Pruning the pruned document again can give a different result by design, because clang
    prints a location's file only when it changes, and the location that set the file of a later node can be inside
    a part that the first pass dropped.
  - Coverage limits: an input is at most 64 KiB, so the growth of the 1 MiB read buffer and the shift of a token that
    spans two reads are never reached; the unit tests of the parser cover them with large outputs. Each input creates
    a scratch folder and a temporary file, and the file paths in the input are resolved against the real file system.

Planned: targets for the clang AST to model conversion (with in-memory header sources) and for the VHDL parser.

## Running

Run the script from any folder:

```text
pwsh ./fuzz/run-fuzz.ps1 -Help
pwsh ./fuzz/run-fuzz.ps1 -Mode Replay -Target All             # the committed seeds and saved crashes, any OS
pwsh ./fuzz/run-fuzz.ps1 -Target clang-json -Duration 60      # one target for one minute
pwsh ./fuzz/run-fuzz.ps1 -Target All -Duration 600            # every target, ten minutes each
pwsh ./fuzz/run-fuzz.ps1 -Mode Build                          # only publish and instrument the harness
```

The script publishes the harness to `fuzz/bin/plain`, instruments a copy in `fuzz/bin/instrumented`, downloads the
pinned `libfuzzer-dotnet` release into `fuzz/.tools` (the tag and the SHA-256 are in the script; a mismatch stops it),
and fuzzes each target with a working corpus under `fuzz/work/corpus/{target}` that starts from the committed seeds.
Crash artifacts are saved under `fuzz/work/crashes/{target}`, the log under `fuzz/work/{target}.log`. The exit code is
1 when an artifact was saved, and the script prints the exact `replay` command for each.

Where to run it:

- **Linux**: fully supported, with the .NET 10 SDK and PowerShell.
- **WSL**: fully supported. Do not fuzz under `/mnt/c`: that file system is very slow for the build and for the many
  small files of a fuzz run, and a git worktree there cannot be used by the git of WSL. Copy the tree to the WSL file
  system first; the script needs no git:

  ```text
  rsync -a --delete --exclude .git --exclude bin/ --exclude obj/ --exclude artifacts/ \
    --exclude fuzz/work/ --exclude fuzz/.tools/ /mnt/c/path/to/ApiMark/ ~/apimark-fuzz/
  cd ~/apimark-fuzz && unset DEMA_KEEP_TEMP && pwsh ./fuzz/run-fuzz.ps1 -Target clang-json -Duration 300
  ```

  The first run restores every tool of the manifest and downloads the driver, so it needs the network. Copy a crash
  artifact back to `fuzz/work/crashes/{target}` of the Windows checkout to replay it there.
- **Windows**: the script uses the Windows release of the driver; it needs the .NET 10 SDK or later. Prefer Linux or
  WSL for long runs: a path in the input that names a network share can make the file system lookups of a target
  slow.
- **GitHub Actions**: the scheduled workflow `.github/workflows/fuzz.yaml` runs the script for every target, 10 minutes
  each, and uploads the artifacts; a manual run chooses the target and a whole number of minutes from 1 to 300 per
  target, and any other duration, 0 included, fails the run.
- **macOS**: only `-Mode Replay` and `-Mode Build`; the driver has no macOS release.

## Without the script

The equivalent commands, for a machine where PowerShell is not available:

```text
dotnet tool restore
dotnet publish fuzz/ApiMark.Fuzz -c Release -o fuzz/bin/plain
cp -r fuzz/bin/plain fuzz/bin/instrumented
ls fuzz/bin/instrumented/*.dll | grep -Ev '/(ApiMark.Fuzz|SharpFuzz.*|System.*|dnlib).dll$' \
  | xargs -n1 dotnet sharpfuzz
mkdir -p fuzz/work/corpus/clang-json fuzz/work/crashes/clang-json
cp fuzz/corpus/clang-json/* fuzz/work/corpus/clang-json/
unset DEMA_KEEP_TEMP
APIMARK_FUZZ_TARGET=clang-json DOTNET_GCHeapHardLimit=0x100000000 ./fuzz/.tools/libfuzzer-dotnet-ubuntu \
  -max_total_time=60 -timeout=30 -max_len=65536 -dict=fuzz/dict/clang-json.dict \
  -artifact_prefix=fuzz/work/crashes/clang-json/ \
  --target_path=dotnet --target_arg=$PWD/fuzz/bin/instrumented/ApiMark.Fuzz.dll \
  fuzz/work/corpus/clang-json fuzz/corpus/clang-json
dotnet fuzz/bin/plain/ApiMark.Fuzz.dll replay clang-json fuzz/work/crashes/clang-json
```

## Triage of a finding

1. Reproduce it: `dotnet fuzz/bin/plain/ApiMark.Fuzz.dll replay {target} {artifact}` (the script prints the command).
   The replay stops an input after 30 seconds and reports it as a hang, so a `timeout-*` artifact returns. The stack
   trace tells whether the defect is in ApiMark or in a library. For a `timeout-*` artifact of `clang-json`, check
   first whether the input names a network path, which the file system lookups of ownership can wait on.
2. Minimize it: run libFuzzer with `-minimize_crash=1 -runs=10000` on the artifact, or reduce it by hand.
3. Fix it in ApiMark, with a named unit test of the unit that had the defect.
4. Keep the minimized input as `fuzz/corpus/{target}/regression-{short-id}.seed`. The seeds are inputs, byte for byte:
   they are marked `binary` in `.gitattributes` so that line endings are never rewritten, and they must stay small (a
   few kilobytes) and free of secrets. Never commit the input of a defect that is not fixed: the replay tests would
   fail.

## Corpus

The seeds of `clang-json` are generated with clang from the C++ fixtures of the tests, using the flags of the C++
generator, and reduced to a few kilobytes each: the declarations of other files and the implicit declarations are
removed, every path is moved onto the fixed layout of the target, and the pointer ids are shortened. Some fixtures are
presented as a header that is not selected, so that pruning drops their members. Hand-written seeds cover the edge
paths: a location before the id and kind, a namespace with a reserved name, an empty location, roots that are not an
object, a macro spelled in clang's scratch space, escaped names, deep nesting, a location value of an unexpected JSON
type, an id that cannot be decoded, repeated `inner` properties, and content after the root value. Regenerate them with:

```text
pwsh ./fuzz/run-fuzz.ps1 -Mode Build
dotnet fuzz/bin/plain/ApiMark.Fuzz.dll seed fuzz/corpus --clang /path/to/clang
```

The command must run inside the repository (it finds `test/ApiMark.Cpp.Fixtures` next to `ApiMark.slnx`; pass
`--fixtures` otherwise). Without `--clang` it uses `APIMARK_CLANG_PATH`, then `clang` on the PATH. Seeds named
`regression-*` (the minimized input of a fixed defect) and `found-*` (an input the fuzz campaign found interesting)
are added by hand and kept when the generated seeds are regenerated.

## Findings

Every finding below is fixed, and its minimized input is a `regression-*.seed` that the replay tests run.

- ApiMark `ClangAstParser`: a location whose file path holds a NUL character made the ownership check throw
  `ArgumentException` from `Path.GetFullPath`, an exception the JSON reader does not document. clang never prints such
  a path, but the reader must not fail on it. Fixed: a path that cannot be resolved is not owned. A named unit test of
  `ClangAstParser` covers it. Repro: `clang-json/regression-nul-file-path.seed` (53 bytes).
- ApiMark `ClangAstParser`: a location `offset` or `line` that is not a number, or a `file` that is not a string, in any
  object that the replay probes as a location, made the streaming reader throw `InvalidOperationException` with the
  raw message of `Utf8JsonReader`. The oracle of the first campaign accepted that exception, so the review of the
  campaign found it. clang prints these values with fixed types, but the shape of its output changes
  between versions, and the reader must tolerate it. Fixed: such a value is ignored, as if it were not printed. A named
  unit test of `ClangAstParser` covers it. Repro: `clang-json/regression-location-offset-of-unexpected-type.seed`,
  `regression-location-file-of-unexpected-type.seed`, and `regression-location-line-of-unexpected-type.seed` (20 to
  29 bytes).
- Harness: the first local run (about 29,000 executions) crashed in the oracle of `clang-json`, whose JSON reader
  failed on a property name that holds an escaped lone surrogate, which is valid JSON. Fixed in the harness. Repro:
  `clang-json/regression-escaped-lone-surrogate-name.seed` (12 bytes).

The first clean campaign of `clang-json` ran for 5 minutes on WSL (Ubuntu on WSL2, .NET 10, a copy of the repository on
the WSL file system), from the committed seeds: 441,350 executions (about 1,470 per second), coverage features (`ft:`)
from 2,723 to 3,826, a working corpus from 29 to 334 inputs, and no crash, hang, or out-of-memory input. The `cov:`
counter of libFuzzer is the counter of the driver itself; the size of the covered feature set is `ft:`.

## Dictionary

`dict/clang-json.dict` lists the tokens that the reader and the pruner look for (property names, node kinds, the paths
of the fixed layout, and the escapes that the reader must decode or reject), so that mutations produce them whole.

## Versions

The `SharpFuzz` package of the harness and the `sharpfuzz.commandline` tool of `.config/dotnet-tools.json` are pinned
to the same version and must be bumped together: the instrumentation and the runtime must match. The tag of the
`libfuzzer-dotnet` release and the SHA-256 of its assets are pinned in `run-fuzz.ps1`.
