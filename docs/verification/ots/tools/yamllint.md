## YamlLint

### Verification Approach

YamlLint is verified by its self-validation. The CI quality-checks job runs
`dotnet yamllint --validate --results artifacts/yamllint-self-validation.trx`, which exercises the built-in test
suite and records the results for ReqStream. The same job then runs `lint.ps1 -All`, which lints every YAML file
of the repository and fails the build on any reported problem.

### Test Environment

The CI quality-checks job (Ubuntu) with the tool restored from the tool manifest.

### Acceptance Criteria

- The self-validation step exits with code 0 and every named test passes.
- The requirements `ApiMark-OTS-YamlLint-Lint` and `ApiMark-OTS-YamlLint-Fix` are linked to their named
  tests in the ReqStream trace matrix.

### Test Scenarios

**Problems detected**: YamlLint shall report the problems of a file with rule violations and exit 1. This
scenario is confirmed by `YamlLintTool_LintDetectsProblems`.

**Clean file accepted**: YamlLint shall report nothing for a clean file and exit 0. This scenario is confirmed by
`YamlLintTool_LintAcceptsCleanFile`.

**Configuration honored**: YamlLint shall apply the rule levels of its configuration file. This scenario is
confirmed by `YamlLintTool_LintHonorsConfiguration`.

**Problems fixed**: YamlLint shall repair fixable problems with `--fix` so the file then lints clean. This
scenario is confirmed by `YamlLintTool_FixRepairsProblems`.
