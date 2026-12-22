## LibFuzzer

### Verification Approach

LibFuzzer has no self-validation and runs only in the scheduled fuzz campaign, which is not part of the build. Its
first local run against the clang JSON target found, within seconds, an input that crashed the target (saved as a
`crash-{hash}` file that the harness replays without the driver), which shows that it finds and saves defects; but a
campaign result cannot be named by a requirement.

The evidence that the build records is the replay of seeds of exactly this form. A saved crash artifact is a plain file
of bytes that the harness replays with `replay {target} {file}`; after the defect is fixed, the minimized file is
committed as `fuzz/corpus/{target}/regression-{id}.seed`. The corpus replay test runs every committed seed, including
every regression seed, through its target on every build, so the build proves that every input that LibFuzzer once
saved for a defect is still handled, and that the artifacts of the driver are in the form that the replay accepts.

**Limitation**: the replay tests do not run the driver, so they do not prove that the driver still detects a crash. That
evidence is the scheduled workflow, which is not part of the trace matrix and does not run in a pull request. The
replay tests enforce a time deadline of 30 seconds per seed, so a seed that makes a target hang fails the test with the
seed named instead of hanging the run; they do not isolate memory exhaustion, which is caught by the scheduled
libFuzzer runs (`run-fuzz.ps1` passes `-timeout=30` and `-rss_limit_mb=4096` to the driver and caps the .NET heap of
the target).

### Test Environment

The CI build job on Windows, Ubuntu, and macOS, which runs `test/ApiMark.Fuzz.Tests` with the other test projects. The
replay needs no driver binary, no clang, and no network.

### Acceptance Criteria

- The test linked to `ApiMark-OTS-LibFuzzer-CrashDetection` passes on every build platform and runtime.
- `pwsh ./fuzz/run-fuzz.ps1 -Target {target} -Duration 60` runs the driver, and a crash that it finds is saved as a
  file that `replay` reproduces (the supplementary evidence above).

### Test Scenarios

**Saved inputs are replayed**: for every registered target (one test case each), every seed of
`fuzz/corpus/{target}`, including the regression seeds that keep the minimized inputs of earlier findings, is replayed
through the target and handled; a seed that exposed a defect would fail the test and name the seed, and a target whose
corpus folder is missing or empty fails. Tested by `FuzzCorpus_Replay_EveryTarget_EveryInputIsHandled`.
