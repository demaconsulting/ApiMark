## SharpFuzz

SharpFuzz is a pair of OTS items that let .NET code be fuzzed: the `SharpFuzz.CommandLine` dotnet tool (command
`sharpfuzz`), which instruments assemblies, and the `SharpFuzz` library, which runs a fuzz target inside the process
that the fuzzing driver starts.

### Purpose

ApiMark parses input it does not control: the JSON abstract syntax tree that clang prints for the headers of a user,
with the header text that ApiMark slices at the offsets in it, and the VHDL source that a user writes. SharpFuzz lets a
coverage-guided fuzzer (see *LibFuzzer*) see which branches of that code an input reaches, so that the fuzzer can steer
toward inputs that crash, hang, or exhaust the memory of a parser.

### Features Used

- **Assembly instrumentation** (`dotnet sharpfuzz <assembly>`): rewrites an assembly in place so that it reports the
  branches it executes. It is applied to the ApiMark.Core, ApiMark.Cpp, and ApiMark.Vhdl assemblies and to the FileScope
  and ANTLR runtime (Antlr4.Runtime.Standard) assemblies they use, so that the fuzzer also sees the branches of the
  generated VHDL lexer and parser that run inside the ANTLR runtime.
- **LibFuzzer entry point** (`SharpFuzz.Fuzzer.LibFuzzer.Run`): called once by the fuzz harness; it reads each
  generated input from the driver and passes it to the fuzz target as a span of bytes. An exception that escapes the
  target ends the process, which is how the driver recognizes a crash.

### Integration Pattern

The fuzz harness (`fuzz/ApiMark.Fuzz`) is an executable that is in the solution (so that the one Dependabot NuGet entry
sees it) but outside the project roots of `build.ps1`, so the test runs never run it. It references the `SharpFuzz`
package with a plain version, and the ApiMark.Cpp and ApiMark.Vhdl projects, whose internal entry points it reaches
through `InternalsVisibleTo`: `ClangAstParser.PruneAstForTests` (pruning), `ClangAstParser.ParseAstForTests` (the
conversion into the C++ model, with the header bytes from the input instead of the file system), and
`VhdlAstParser.Parse` (the VHDL parser, given the source text). The package reference is the only place where SharpFuzz
appears in code: the fuzz targets (`fuzz/ApiMark.Fuzz/Targets`) are plain functions of a span of bytes, so they are also
compiled into the `test/ApiMark.Fuzz.Tests` project and replayed there without SharpFuzz. The harness selects the target
to fuzz from the `APIMARK_FUZZ_TARGET` environment variable, which the driver passes on to the process it starts.

The `sharpfuzz` tool has the same version in `.config/dotnet-tools.json`, and the one Dependabot update stream bumps
both in the same pull request. `fuzz/run-fuzz.ps1` publishes the
harness, copies the published folder, and instruments the copy:

1. Every library is instrumented except the harness assembly itself, `SharpFuzz*.dll`, `dnlib.dll`, and the
   `System.*` assemblies. **The assembly that holds the `LibFuzzer.Run` call must never be instrumented**: doing so
   crashes the process at start-up. The code under test is therefore in separate assemblies, and the targets in the
   harness only call it. The script stops when ApiMark.Core, ApiMark.Cpp, ApiMark.Vhdl, or the ANTLR runtime is not
   instrumented.
2. The un-instrumented copy is kept for the replay mode, which needs no fuzzer.

The libFuzzer driver runs the instrumented harness as a child process, so its memory is not the memory that the
driver's `-rss_limit_mb` measures. `run-fuzz.ps1` therefore caps the managed memory of the target with
`DOTNET_GCHeapHardLimit` (4 GiB): a runaway allocation becomes an `OutOfMemoryException` that escapes the target and is
the crash signal. Native memory of the target is not capped. The script also unsets `DEMA_KEEP_TEMP` for the fuzz and
replay runs, and restores it afterwards: the code under test creates a scratch folder for every input and keeps it when
that variable is set, which would fill the disk during a campaign.

The replay mode (`replay {target} {path}...`) runs each input once, with no fuzzer, through `Targets/SeedReplay.cs`,
which gives each input a deadline of 30 seconds (the deadline of the fuzzer) and reports an input that does not finish
as a hang that names it. The first hang ends the replay: the stuck work of a timed-out input cannot be cancelled in the
process, so replaying more inputs would pile up blocked threads. Full isolation of a hanging input needs a process of
its own (`replay {target} {file}` per input) or libFuzzer's `-timeout` in the fuzzing loop. The corpus replay tests
call the same `SeedReplay`, so one implementation is under test. An exception that signals resource exhaustion is
thrown again by the replay instead of being reported for one input.

SharpFuzz is a build-time and test-time tool of the repository only; it is never part of an ApiMark package.
