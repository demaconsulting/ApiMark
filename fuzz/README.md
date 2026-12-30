# ApiMark Fuzz Testing

This folder holds the fuzz testing of ApiMark: a harness with its targets, the seed corpora, the libFuzzer
dictionaries, and `run-fuzz.ps1`, which builds, instruments, and runs them. The harness is in
`ApiMark.slnx` (so that Dependabot sees it) but outside the project roots of `build.ps1`, so the normal test runs never
run it. What the normal build does run is the replay of every committed seed (`test/ApiMark.Fuzz.Tests`).

## Approach

ApiMark reads input that it does not control: the JSON AST that clang prints for the headers of a user, the header text
that it slices at the offsets in that JSON, and the VHDL source that a user writes. A *target* is one real code path of
ApiMark driven by one input:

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

**SharpFuzz** instruments the assemblies under test (ApiMark.Core, ApiMark.Cpp, ApiMark.Vhdl, FileScope, and the ANTLR
runtime that runs the generated VHDL lexer and parser), so that **libFuzzer**
(`libfuzzer-dotnet`) can mutate inputs toward new branches. The assembly that holds the loop (`ApiMark.Fuzz`) must
never be instrumented: that crashes the process at start-up. The target code is therefore in the harness and the code
under test is in the instrumented libraries.

The code under test keeps its scratch folders when the `DEMA_KEEP_TEMP` environment variable is set. Every input
creates one, so `run-fuzz.ps1` unsets the variable for the fuzz and replay runs and restores it afterwards; a manual
run must unset it too.

## Targets

- `clang-ast`: `ClangAstParser.ParseAstForTests`, which converts clang's JSON AST output into the C++ model as
  `ClangAstParser.Parse` does once clang has run (it shares the read and the walk), but runs no clang and reads no
  header file. The layout is the one of `clang-json`; the bytes of the selected header come from the input.
  - Input format: the JSON, then optionally one NUL byte (`0x00`) and the bytes of the selected header
    `/apimark-fuzz/include/api.h`. JSON text cannot hold a raw NUL, so the first NUL always ends the JSON part; every
    byte after it, later NULs included, is the header, and nothing is ignored. Without a NUL the header has no source,
    as for a header that cannot be read. The JSON part is decoded as UTF-8; the header bytes are passed as they are,
    because they are sliced at byte offsets and may be invalid UTF-8.
  - Handled by design: an `InvalidOperationException` of exactly that type that wraps the `JsonException` of an input
    that is not one valid JSON value or is cut short (message prefix `Failed to parse clang JSON AST output: `, thrown
    by ApiMark.Cpp; accepted only when the validity check rejected the input), and the decode failures and file-system
    failures of `clang-json`, accepted by the same rule. Everything else is a defect: a value of an unexpected JSON
    type, a missing property, a new node kind, and offsets that do not fit the header must be skipped or degraded,
    because the shape of clang's output changes between versions. The walk does not yet meet this for every value of an
    unexpected JSON type; see the open class under Findings.
  - Oracles: the input is read first with the reader options of the parser (a wrapped JSON error on an input that this
    validity check accepts is a defect, and so is success on an input that it rejects). Every source location of the
    result, on every class, member, field, nested class, enum, type alias, using-declaration, function, concept, and
    variable, at every depth, names the selected header (resolved as ownership resolves it), because only declarations
    of a selected header under a public include root are converted; and the result has no errors, because no clang
    runs.
  - Not checked: that a line is at least 1 (a missing `line` degrades to 0 by design), the text sliced from the header
    (it cannot be told apart from text rebuilt from the JSON), idempotence, and which declarations are owned (the
    location replay is not repeated).
  - Coverage limits: only the selected header has a source; the comment-only clang run that parses the doc comments
    above macro uses is not started, so those comments are sliced but not parsed; an input is at most 64 KiB, so the
    growth of the 1 MiB read buffer is not reached; and the file paths in the input are resolved against the real file
    system.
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

- `vhdl`: `VhdlAstParser.Parse`, given the input as the text of a VHDL file and the fixed display name
  `/apimark-fuzz/src/fuzz.vhd`, which the parser uses only to name the file. The text goes through the lexer, the body
  skipper (which collapses every design-unit body), and the declaration parser. Invalid UTF-8 becomes U+FFFD, which
  the lexer reports as an unexpected character.
  - Handled by design: an `InvalidOperationException` of exactly that type, thrown by ApiMark.Vhdl, without an inner
    exception, whose message starts with `VHDL syntax errors in '/apimark-fuzz/src/fuzz.vhd': `. The parser throws it
    for every error it reports: an unexpected character, an unterminated block comment, a design unit that is not
    closed, an end clause without its semicolon, parentheses nested deeper than 256 levels outside a body, a syntax
    error of the declaration parser, and declarations nested deeper than the parser's limit of 1,000 rules. Anything
    else is a defect, including a `ParseCanceledException` and a subtype. A stack overflow cannot be caught; the driver
    reports it as a crash, and the nesting limits exist to prevent it.
  - Oracles: the model names the file by the display name, and every name that the parser takes from one identifier
    token (entities and their generics and ports, architectures, packages and their generics) is non-empty and written
    verbatim in the input; every element of every list is checked.
  - Not checked: the entity name of an architecture (the text of its tokens joined without whitespace), type and value
    text, documentation text, the number and form of the error messages, and determinism.
  - Coverage limits: an input is at most 64 KiB and is decoded as UTF-8, so the byte order mark and encoding detection
    of the file read that comes before the parser are not reached.

## Running

Run the script from any folder:

```text
pwsh ./fuzz/run-fuzz.ps1 -Help
pwsh ./fuzz/run-fuzz.ps1 -Mode Replay -Target All             # the committed seeds and saved crashes, any OS
pwsh ./fuzz/run-fuzz.ps1 -Target clang-json -Duration 60      # one target for one minute
pwsh ./fuzz/run-fuzz.ps1 -Target vhdl -Duration 300           # the VHDL parser for five minutes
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
   trace tells whether the defect is in ApiMark or in a library. For a `timeout-*` artifact of `clang-json` or
   `clang-ast`, check first whether the input names a network path, which the file system lookups of ownership can
   wait on.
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
type, an id that cannot be decoded, repeated `inner` properties, and content after the root value.

The seeds of `clang-ast` pair the reduced clang output of a C++ fixture (as for `clang-json`, with the fixture presented
as the selected header) with a NUL byte and the bytes of that fixture header. The reduction removes nodes but never
changes an offset, and the fixtures are checked out with LF line endings, so the offsets point into the header bytes as
they pointed into the file that clang read. The fixtures are chosen for the text that the conversion slices from the
header: default arguments, template parameters, concepts, class template members named by using-declarations, field
declarators, explicit specifiers, doc comments, typedef-named records, unions, variables, operators, specializations,
and the doc comments above macro uses. Hand-written seeds cover the input format: JSON without a header, an empty
header, a header cut short so that the offsets point past its end, a header that holds NUL bytes, no JSON, and JSON cut
short.

The seeds of `vhdl` are the VHDL fixtures of the tests (`test/ApiMark.Vhdl.Tests/Fixtures`), byte for byte, and
hand-written sources: every kind of package item, a generic package and its instantiation, a configuration and a
context, architecture items (types, constants, signals, labeled processes, blocks, and generates), doc comment
commands, extended identifiers, literals that the lexer must tell apart from a tick, a block comment, CRLF and CR line
endings, each documented error (an unterminated block comment, an unexpected character, a design unit that is not
closed, an end clause without its semicolon, an empty file, and more errors than the message lists), and the nesting
limits (parentheses at and beyond the limit of the body skipper, deep generate statements that only the skipper reads,
and package declarations nested beyond the rule-depth limit of the parser).

Regenerate the seeds of every target with:

```text
pwsh ./fuzz/run-fuzz.ps1 -Mode Build
dotnet fuzz/bin/plain/ApiMark.Fuzz.dll seed fuzz/corpus --clang /path/to/clang
```

The command must run inside the repository (it finds `test/ApiMark.Cpp.Fixtures` and `test/ApiMark.Vhdl.Tests/Fixtures`
next to `ApiMark.slnx`; pass `--fixtures` and `--vhdl-fixtures` otherwise). Without `--clang` it uses
`APIMARK_CLANG_PATH`, then `clang` on the PATH. Seeds named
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
- ApiMark `ClangAstParser`: a class template member whose location `offset` is not a number made the matching of the
  template's members with the members of its instantiation (`TryGetDeclarationOffset`) throw `InvalidOperationException`
  from `JsonElement.TryGetInt64`. Found by review while the `clang-ast` target was planned. Fixed: such an offset is
  ignored, as if it were not printed. A named unit test of `ClangAstParser` covers it. Repro:
  `clang-ast/regression-template-member-offset-of-unexpected-type.seed` (2,133 bytes).
- ApiMark `ClangAstParser`: a source-location endpoint read where header text is sliced (`TryGetEndpoint`) with an
  `offset` or `tokLen` that is a number but not an `int` (such as `1e99`) made `JsonElement.GetInt32` throw
  `FormatException`; an endpoint or expansion location that is not an object, or a `file` that is not a string, made it
  throw `InvalidOperationException`. Found by the first `clang-ast` campaign after 599 executions. Fixed: such an
  endpoint gives no position, so the text falls back to what the JSON holds, and a `file` that is not a string is
  ignored. A named unit test of `ClangAstParser` covers it. Repro:
  `clang-ast/regression-endpoint-offset-of-unexpected-type.seed` (476 bytes).
- ApiMark `ClangAstParser`: a macro endpoint whose `offset` and `tokLen` add up to more than `int.MaxValue` made the end
  of a default argument wrap to a negative offset, and the scan through the macro arguments then read outside the header
  and threw `IndexOutOfRangeException`. Found by review of the fix above. Fixed: such an endpoint gives no position. The
  unit test of the fix above covers it. Repro: `clang-ast/regression-endpoint-end-past-int-range.seed` (549 bytes).
- ApiMark `ClangAstParser`: a node whose `kind` was not a string (an array or a number), and in the same way a `name`,
  `storageClass`, or `type.qualType` that is not a string, a `type` that is not an object, or a boolean flag that is not
  a boolean, made the shared JSON helpers of the walk throw `InvalidOperationException`. Found by a 4-minute survey run
  of `clang-ast` (libFuzzer `-fork=2 -ignore_crashes=1`, 57 crash inputs, all of this class or the next one). Fixed:
  such a value is ignored, as if it were not printed. A named unit test of `ClangAstParser` covers it. Repro:
  `clang-ast/regression-kind-of-unexpected-type.seed` (100 bytes).
- ApiMark `ClangAstParser`: a root that is not an object (44 of the 57 survey inputs), an `inner` of the root or of a
  class that is not an array, and an element of an `inner` array that is not an object made the walk throw
  `InvalidOperationException`. Found by the same survey run. Fixed: such a part holds no declaration the walk can read
  and is skipped. A named unit test of `ClangAstParser` covers it. Repro:
  `clang-ast/regression-root-of-unexpected-type.seed` (21 bytes) and `regression-inner-element-of-unexpected-type.seed`
  (53 bytes).
- ApiMark `ClangAstParser`: a class template specialization whose name offset was past the end of the header bytes made
  the check for a qualified declarator name (`IsQualifiedDeclaratorName`) read outside the header and throw
  `IndexOutOfRangeException`: a location that does not fit the header must never index outside it. Found by the second
  `clang-ast` campaign after 71,605 executions. Fixed: such an offset is treated like a header that cannot be read. A
  named unit test of `ClangAstParser` covers it. Repro: `clang-ast/regression-name-offset-past-end-of-header.seed` (266
  bytes).
- ApiMark `ClangAstParser`: a literal in the initializer of a static constant whose `value` was not a string (`true`),
  and in the same way an `opcode` or a referenced declaration of another type, or an `inner` that is not an array, in
  the extraction of literal and default-argument values, made the walk throw `InvalidOperationException`. Found by the
  third `clang-ast` campaign after 160,170 executions. Fixed: such a value is not a literal the walk can show. A named
  unit test of `ClangAstParser` covers it. Repro: `clang-ast/regression-literal-value-of-unexpected-type.seed` (512
  bytes).
- ApiMark `ClangAstParser`: an owned namespace whose `inner` was not an array (such as `5`) made the read of its doc
  comment (`ReadOwnDoc`, which runs for every documented declaration) throw `InvalidOperationException`; the fix of the
  tree shape above had skipped such an `inner` in the walk but not here. Found by review of the findings above. Fixed:
  such an `inner` holds no doc comment. A named unit test of `ClangAstParser` covers it. Repro:
  `clang-ast/regression-namespace-inner-of-unexpected-type.seed` (213 bytes).
- ApiMark `ClangAstParser`: 14 reads of a boolean flag (`isImplicit`, `isDeprecated`, `completeDefinition`, `variadic`,
  and `explicitlyDeleted` of classes, nested records, class templates, enums, member functions, and free functions),
  and the read of a member function's `storageClass`, were inline copies of the shared helpers that did not check the
  JSON type, so a flag that was not a boolean (such as a method `"isImplicit":"yes"` or a function `"variadic":1`) still
  made the walk throw `InvalidOperationException` after the helper fix above. Found by review of the findings above.
  Fixed: every boolean flag is read through `GetBoolProperty`, and the storage class through `GetStorageClass`, so such
  a value is read as not set. A named unit test of `ClangAstParser` covers it. Repro:
  `clang-ast/regression-method-flag-of-unexpected-type.seed`, `regression-function-flag-of-unexpected-type.seed`,
  `regression-template-record-flag-of-unexpected-type.seed`, and `regression-nested-record-flag-of-unexpected-type.seed`
  (235 to 438 bytes).
- Harness: the first local run (about 29,000 executions) crashed in the oracle of `clang-json`, whose JSON reader
  failed on a property name that holds an escaped lone surrogate, which is valid JSON. Fixed in the harness. Repro:
  `clang-json/regression-escaped-lone-surrogate-name.seed` (12 bytes).

The first clean campaign of `clang-json` ran for 5 minutes on WSL (Ubuntu on WSL2, .NET 10, a copy of the repository on
the WSL file system), from the committed seeds: 441,350 executions (about 1,470 per second), coverage features (`ft:`)
from 2,723 to 3,826, a working corpus from 29 to 334 inputs, and no crash, hang, or out-of-memory input. The `cov:`
counter of libFuzzer is the counter of the driver itself; the size of the covered feature set is `ft:`.

The first campaigns of `vhdl` and `clang-ast` ran in the same setup, 5 minutes each, one after the other, at low
priority (`nice -n 10`):

- `vhdl`: 246,079 executions (about 817 per second), `ft:` from 13,229 to 29,975, a working corpus from 47 to 1,674
  inputs, a steady `rss:` of 121 MB, and no crash, hang, or out-of-memory input. Every working-corpus input replays
  cleanly on Windows.
- `clang-ast`: the first runs found the defects listed above, after 599, 71,605, and 160,170 executions. A 4-minute
  survey run between them (libFuzzer `-fork=2 -ignore_crashes=1`) collected 57 crash inputs, all of the shape class
  fixed above, and a second survey after those fixes ran 548,758 executions without a crash. The first clean campaign,
  from the committed seeds and with every campaign fix above (the namespace `inner` and boolean-flag fixes came
  later): 447,585 executions (about 1,486 per second), `ft:` from 10,038 to 19,146, a working corpus from 44 to 1,273
  inputs, a steady `rss:` of 121 MB, and no crash, hang, or out-of-memory input. Every working-corpus input replays
  cleanly on Windows.
- `clang-json`, as a check of the changed parser: 77,191 executions in 1 minute, `ft:` from 2,837 to 3,592, no crash.

Open class: the walk of `ClangAstParser` still reads about 60 nested values without checking their JSON type. They
include an `inner` read as an array or as an object (such as in `CollectTemplateParams`, `ParseFreeFunction`, and
`BuildEnum`), a nested object such as a `range` (`ReadDeclarationHead`), and string properties read outside the shared
helpers (such as `tagUsed` and `access`). Changing a single value of an owned declaration to an unexpected JSON kind
reaches these reads. Examples are a class template or a function whose `inner` is an object, an enum whose `inner` is a
number, and a function whose `range` is a number. The walk then fails with an undocumented `InvalidOperationException`
from System.Text.Json, which the oracle reports as a defect. The clean campaign above is a sampling result and does not
show that the class is closed. The scheduled campaign of `fuzz.yaml` is expected to report findings in this class until
the follow-up lands. Each finding is a defect of the same class as the fixes above, to be fixed the same way (treat the
value as not printed). The central fix is a type-checked accessor layer for every nested read of the walk. It is larger
than the local fixes above and is left to a follow-up; filing a follow-up issue for it is recommended.

## Dictionary

`dict/clang-json.dict` lists the tokens that the reader and the pruner look for (property names, node kinds, the paths
of the fixed layout, and the escapes that the reader must decode or reject), so that mutations produce them whole.
`dict/clang-ast.dict` adds the separator, the node kinds and properties that the walk reads, and the C++ tokens that the
slicing of header text looks for. `dict/vhdl.dict` lists the reserved words and delimiters of the VHDL lexer, the
comment and documentation markers, the shapes of literals, and runs of nesting. libFuzzer takes one dictionary per run,
so each target has its own `{target}.dict`.

## Versions

The `SharpFuzz` package of the harness and the `sharpfuzz.commandline` tool of `.config/dotnet-tools.json` must have
the same version: the instrumentation and the runtime must match. Dependabot has one NuGet entry (group
`nuget-dependencies`) that reads `ApiMark.slnx`, which includes the harness, and the tool manifest, so it bumps both in
the same pull request. The tag of the
`libfuzzer-dotnet` release and the SHA-256 of its assets are pinned in `run-fuzz.ps1`.
