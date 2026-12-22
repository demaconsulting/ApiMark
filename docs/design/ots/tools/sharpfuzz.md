## SharpFuzz

SharpFuzz is a pair of OTS items that let .NET code be fuzzed: the `SharpFuzz.CommandLine` dotnet tool (command
`sharpfuzz`), which instruments assemblies, and the `SharpFuzz` library, which runs a fuzz target inside the process
that the fuzzing driver starts.

### Purpose

ApiMark parses input it does not control, such as the JSON abstract syntax tree that clang prints for the headers of a
user. SharpFuzz lets a coverage-guided fuzzer (see *LibFuzzer*) see which branches of that code an input reaches, so
that the fuzzer can steer toward inputs that crash, hang, or exhaust the memory of a parser.

### Features Used

- **Assembly instrumentation** (`dotnet sharpfuzz <assembly>`): rewrites an assembly in place so that it reports the
  branches it executes. It is applied to the ApiMark.Core and ApiMark.Cpp assemblies and to the FileScope assembly they
  use.
- **LibFuzzer entry point** (`SharpFuzz.Fuzzer.LibFuzzer.Run`): called once by the fuzz harness; it reads each
  generated input from the driver and passes it to the fuzz target as a span of bytes. An exception that escapes the
  target ends the process, which is how the driver recognizes a crash.

### Integration Pattern

The fuzz harness (`fuzz/ApiMark.Fuzz`) is an executable outside the solution and outside the project roots of
`build.ps1`, so the build and the test runs never see it. It references the `SharpFuzz` package, pinned to an exact
version, and the ApiMark.Cpp project, whose internal pruning entry point it reaches through `InternalsVisibleTo`. The
package reference is the only place where SharpFuzz appears in code: the fuzz targets (`fuzz/ApiMark.Fuzz/Targets`)
are plain functions of a span of bytes, so they are also compiled into the `test/ApiMark.Fuzz.Tests` project and
replayed there without SharpFuzz. The harness selects the target to fuzz from the `APIMARK_FUZZ_TARGET` environment
variable, which the driver passes on to the process it starts.

The `sharpfuzz` tool is pinned to the same version in `.config/dotnet-tools.json`. `fuzz/run-fuzz.ps1` publishes the
harness, copies the published folder, and instruments the copy:

1. Every library is instrumented except the harness assembly itself, `SharpFuzz*.dll`, `dnlib.dll`, and the
   `System.*` assemblies. **The assembly that holds the `LibFuzzer.Run` call must never be instrumented**: doing so
   crashes the process at start-up. The code under test is therefore in separate assemblies, and the targets in the
   harness only call it. The script stops when the ApiMark assemblies are not instrumented.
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
