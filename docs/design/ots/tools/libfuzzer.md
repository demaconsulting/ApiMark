## LibFuzzer

LibFuzzer, as `libfuzzer-dotnet`, is the driver of the ApiMark fuzz campaign: an executable that embeds the libFuzzer
engine and runs a .NET fuzz target as a child process.

### Purpose

LibFuzzer generates and mutates inputs for the fuzz targets, keeps the inputs that reach new code (using the coverage
that SharpFuzz instrumentation reports), and saves every input that makes a target crash, run too long, or use too much
memory, so that the defect can be reproduced, fixed, and kept as a regression test.

### Features Used

- **Coverage-guided mutation** with a starting corpus (the committed seeds) and optional dictionaries of tokens
  (`fuzz/dict`).
- **Crash artifacts**: when the child process dies, the input is saved as `crash-{hash}`; an input that runs longer
  than the time limit is saved as `timeout-{hash}`, and one that exceeds the memory limit as `oom-{hash}`, in the
  folder named by `-artifact_prefix`.
- **Limits**: `-timeout` (a hang), `-rss_limit_mb`, `-max_len` (the longest input), and `-max_total_time`.
- **Child process protocol**: `--target_path=dotnet --target_arg=<harness dll>`, with the target selected by the
  `APIMARK_FUZZ_TARGET` environment variable that the child inherits.

### Integration Pattern

The driver is not a dotnet tool. It is a prebuilt release binary of the libfuzzer-dotnet project, which
`fuzz/run-fuzz.ps1` downloads into `fuzz/.tools` for the platform it runs on (Linux or Windows), after checking its
SHA-256 against a hash that is pinned in the script together with the release tag. A mismatch deletes the download and
stops the script. The script never executes an unverified binary. An existing binary can be given with
`-LibFuzzerPath`.

The scheduled fuzz workflow (`.github/workflows/fuzz.yaml`) runs the script on Linux for each target, with the
working corpus under `fuzz/work`, the time limit per target, and a `-timeout` of 30 seconds. It uploads the crash
artifacts and the log as workflow artifacts, and fails the job when an artifact exists. A saved input is reproduced
with the replay mode of the harness (`replay {target} {file}`), which needs no driver and runs on any platform, and is
then minimized and committed as `fuzz/corpus/{target}/regression-{id}.seed`, which the corpus replay tests of
`test/ApiMark.Fuzz.Tests` replay on every build.

LibFuzzer is a tool of the repository only; it is never part of an ApiMark package.
