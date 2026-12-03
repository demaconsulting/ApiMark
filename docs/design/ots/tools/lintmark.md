## LintMark

### Purpose

LintMark (`DemaConsulting.LintMark`) lints and auto-fixes the Markdown files of the repository, so the
documentation compiled into the release documents keeps a consistent structure and formatting.

### Features Used

- **Linting**: checks Markdown files against the rules in `.lintmark.yaml`.
- **Auto-fix**: rewrites fixable problems to the canonical form in place.
- **Self-validation**: runs its built-in test suite and writes the results (`--validate --results`).

### Integration Pattern

LintMark is installed as a `dotnet` tool via the `dotnet-tools.json` manifest. `lint.ps1` runs it and fails
the lint gate on any finding; `fix.ps1` runs it in fix mode on the changed Markdown files, or on the whole
repository. The CI quality-checks job runs the self-validation and stores
`artifacts/lintmark-self-validation.trx` as OTS evidence.
