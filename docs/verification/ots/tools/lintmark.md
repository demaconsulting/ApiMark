## LintMark

### Verification Approach

LintMark is verified by its self-validation. The CI quality-checks job runs
`dotnet lintmark --validate --results artifacts/lintmark-self-validation.trx`, which exercises the built-in test
suite and records the results for ReqStream. The same job then runs `lint.ps1 -All`, which lints every Markdown
file of the repository and fails the build on any finding.

### Test Environment

The CI quality-checks job (Ubuntu) with the tool restored from the tool manifest.

### Acceptance Criteria

- The self-validation step exits with code 0 and every named test passes.
- The requirements `ApiMark-OTS-LintMark-Lint` and `ApiMark-OTS-LintMark-Fix` are linked to their named
  tests in the ReqStream trace matrix.

### Test Scenarios

**Clean file**: LintMark shall report no finding for a clean file. This scenario is confirmed by
`LintMark_CleanFileNoFindings`.

**Violations**: LintMark shall report the rule violations of a file. This scenario is confirmed by
`LintMark_ViolationsReported`.

**Configuration**: LintMark shall apply the settings of its configuration file. This scenario is confirmed by
`LintMark_ConfigurationHonored`.

**Fix**: LintMark shall rewrite fixable problems to the canonical form. This scenario is confirmed by
`LintMark_FixRewritesToCanonicalForm`.
