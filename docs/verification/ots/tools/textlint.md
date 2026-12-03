## TextLint

### Verification Approach

TextLint is verified by its self-validation. The CI quality-checks job runs
`dotnet textlint --validate --results artifacts/textlint-self-validation.trx`, which exercises the built-in test
suite and records the results for ReqStream. The same job then runs `lint.ps1 -All`, which spell-checks the
repository and fails the build on any reported issue.

### Test Environment

The CI quality-checks job (Ubuntu) with the tool restored from the tool manifest.

### Acceptance Criteria

- The self-validation step exits with code 0 and every named test passes.
- The requirement `ApiMark-OTS-TextLint-SpellCheck` is linked to its named tests in the ReqStream trace
  matrix.

### Test Scenarios

**Clean file**: TextLint shall report no issue for a correctly spelled file. This scenario is confirmed by
`TextLintTool_CheckCleanFile`.

**Misspelling**: TextLint shall report a misspelled word. This scenario is confirmed by
`TextLintTool_CheckMisspelling`.

**Settings file**: TextLint shall read its settings file. This scenario is confirmed by
`TextLintTool_CheckSettingsFile`.

**Technical terms**: TextLint shall accept the words of the configured technical-term dictionary. This scenario
is confirmed by `TextLintTool_CheckTechnicalTerms`.
