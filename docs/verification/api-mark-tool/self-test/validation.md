### Validation

<!-- cspell:ignore settargetdouble runint baseint -->

#### Verification Approach

`Validation` is verified through unit tests in
`test/ApiMark.Tool.Tests/SelfTest/ValidationTests.cs` that invoke
`Validation.Run(context)` with a real `Context` instance. `--silent` suppresses
console output and `--log <tempFile>` captures output for inspection. No mocking
is used except for one scenario that overrides the `APIMARK_CLANG_PATH`
environment variable with a nonexistent path (restored in a `finally` block) to
force the clang-unavailable skip path deterministically. Tests exercise the full
`Validation.Run` path, in which every self-test runs the tool end to end through
`Program.Run` against sample sources it writes into its own temporary directory (a FileScope
`ScratchDirectory`, deleted afterward without following links):
the `dotnet` (single-file and gradual-disclosure), `cpp`, and `vhdl` generation
commands and the `--enforce-docs` documentation-coverage gate of each language.
The cleanup of that workspace is verified by
`test/ApiMark.Tool.Tests/SelfTest/ValidationWorkspaceTests.cs`, which creates a workspace the
way the private `TemporaryDirectory` helper does, leaves a folder link inside it, and checks that
disposal removes the workspace while the link target is left alone.

The self-tests themselves are the evidence downstream projects rely on: each
asserts exact exit codes, report lines, generated file sets, and Markdown
fragments, so a passing `ApiMark_*` result in the `--validate` results file
shows that the tool generated or checked documentation correctly on that
platform and runtime. The CI integration-test job runs `apimark --validate
--results` on every operating system and .NET runtime in the matrix, and the
system-level and Validation requirements link the `ApiMark_*` test names
directly. The C++ tests are included: the Windows, Linux, and macOS runner
images provide a clang that `ClangDiscovery` finds (the same one the C++ unit
tests use), so they run and pass there rather than being skipped.

#### Test Environment

Standard .NET test runner. Tests write temporary files below the system temporary folder and delete them after
assertions; the self-tests use FileScope scratch folders. No external services, network access, or privileged
configuration is required.

#### Acceptance Criteria

- All `ValidationTests` tests pass with zero failures.
- `Validation.Run` returns with `ExitCode = 0` when all self-tests pass or are skipped.
- A `.trx` results file is created and contains TRX XML when `--results *.trx` is used,
  and round-trips all nine test names and outcomes.
- A `.xml` results file is created when `--results *.xml` is used, and round-trips all
  nine test names and outcomes.
- An unsupported results extension causes `ExitCode = 1`.
- Every row of the validation information table has the same width.
- The missing folder of the results file is created; a folder that cannot be created is
  reported as `Error: Failed to write results file:` with `ExitCode = 1`.
- Output log always mentions `"ApiMark_VersionDisplay"`, `"ApiMark_HelpDisplay"`,
  `"ApiMark_DotNetGeneration"`, `"ApiMark_GradualDisclosureOutput"`,
  `"ApiMark_CppGeneration"`, `"ApiMark_VhdlGeneration"`,
  `"ApiMark_DotNetEnforceDocs"`, `"ApiMark_CppEnforceDocs"`, and
  `"ApiMark_VhdlEnforceDocs"`.
- Output summary always includes a `"Skipped: N"` line.
- The `ApiMark_CppGeneration` and `ApiMark_CppEnforceDocs` tests are recorded as
  `NotExecuted` (skipped), not `Failed`, and do not affect `ExitCode`, when clang
  cannot be located.
- The `ApiMark_DotNetGeneration`, `ApiMark_GradualDisclosureOutput`, and
  `ApiMark_VhdlGeneration` tests produce exactly the expected files and Markdown
  content and pass; the gradual-disclosure link check accepts the numbered anchor
  `settargetdouble-1` of the sample's repeated `SetTarget` heading slug.
- The page ids read by the link check are the ids GitHub assigns: repeated heading
  slugs numbered `-1`, `-2` skipping taken ids, heading links reduced to their labels,
  closing `#` sequences and HTML tags dropped, explicit `<a id>` and `<a name>` ids
  included without numbering, and fenced code ignored; a page that lists an id twice
  is reported as `Page {page} repeats anchor id '{id}'`.
- The `ApiMark_DotNetEnforceDocs` test reports nothing for the fully documented
  sample assembly, reports exactly the method whose documentation was removed,
  fails the run only at `Error` severity, and passes.
- The `ApiMark_CppEnforceDocs` and `ApiMark_VhdlEnforceDocs` tests report exactly
  the intentionally undocumented declaration in their embedded sample sources,
  fail the run at `Error` severity, and pass.
- When run as `apimark --validate --results <file>.trx` from the built tool on
  .NET 10 and .NET 11, every test passes (the C++ tests pass when clang is
  found and are otherwise skipped) and the exit code is 0; a self-test whose
  expectation is not met is reported as `Failed` and the exit code is 1.

#### Test Scenarios

**`Validation_Run_WithValidContext_ExitsZero`**: `Context.Create(["--validate", "--silent"])` +
`Validation.Run(context)` → `ExitCode = 0`.

**`Validation_Run_WithResultsTrxFile_CreatesTrxFile`**: `--results *.trx` →
file created; deserializes to 9 results including `ApiMark_DotNetGeneration`,
`ApiMark_GradualDisclosureOutput`, `ApiMark_VhdlGeneration`, `ApiMark_DotNetEnforceDocs`, and `ApiMark_VhdlEnforceDocs`
as `Passed`, and `ApiMark_CppGeneration`/`ApiMark_CppEnforceDocs` as `Passed` or
`NotExecuted` depending on clang availability.

**`Validation_Run_WithResultsXmlFile_CreatesXmlFile`**: `--results *.xml` →
file created; deserializes with the same 9-result content as the TRX scenario above.

**`Validation_Run_WithUnsupportedResultsExtension_SetsExitCodeToOne`**: `--results *.json`
→ `ExitCode = 1`.

**`Validation_Run_WritesVersionAndHelpTestResults`**: log output contains both
`"ApiMark_VersionDisplay"` and `"ApiMark_HelpDisplay"`.

**`Validation_Run_WritesFunctionalGenerationTestResults`**: log output contains all
four functional generation test names (`ApiMark_DotNetGeneration`,
`ApiMark_GradualDisclosureOutput`, `ApiMark_CppGeneration`, `ApiMark_VhdlGeneration`) and all three functional
enforcement test names (`ApiMark_DotNetEnforceDocs`, `ApiMark_CppEnforceDocs`,
`ApiMark_VhdlEnforceDocs`).

**`Validation_Run_WritesSkippedSummaryLine`**: summary output matches `Skipped: \d+`
regardless of clang availability.

**`Validation_Run_CppTestsSkippedWhenClangUnavailable`**: forces clang discovery to
fail by overriding `APIMARK_CLANG_PATH` with a nonexistent path →
`ApiMark_CppGeneration` and `ApiMark_CppEnforceDocs` both recorded as
`NotExecuted` and `ExitCode` remains `0`.

**`Validation_Run_DotNetEnforceDocsTestPasses`**: `--results *.trx` →
`ApiMark_DotNetEnforceDocs` recorded as `Passed` and `ExitCode` remains `0`.

**`Validation_Run_VhdlEnforceDocsTestPasses`**: `--results *.trx` →
`ApiMark_VhdlEnforceDocs` recorded as `Passed` and `ExitCode` remains `0`.

**`Validation_Run_NullContext_ThrowsArgumentNullException`**: `Validation.Run(null)` →
`ArgumentNullException` thrown.

**`Validation_Run_InformationTable_AllRowsHaveSameWidth`**: `Validation.Run` with a silent
context and a log file → the information table in the log has seven rows (header, separator,
and five values, including the time stamp), and every row has the same width.

**`Validation_Run_WithResultsFileInMissingFolder_WritesFile`**: `--results` with a `.trx` path
below a folder that does not exist → the folder is created, the file contains a `<TestRun`
XML element, and `ExitCode = 0`.

**`Validation_Run_WithResultsFolderBlockedByFile_ReportsError`**: a silent context, a log file,
and a `.trx` results path whose folder name is taken by an existing file → `ExitCode = 1` and
the log contains `Error: Failed to write results file:`.

**`ValidationWorkspace_Dispose_LinkInside_RemovesFolderAndKeepsLinkTarget`**: a validation
workspace (a `ScratchDirectory` with the `apimark_validation_` prefix) holding a page and a folder
link (a junction on Windows, a symbolic link elsewhere) to a folder outside it → disposal removes
the workspace, and the folder the link points to and the file in it are left alone. Skipped when
`DEMA_KEEP_TEMP=1` keeps scratch folders.

**`Validation_Run_DotNetGradualDisclosureWithCollidingOverloads_Passes`**: `--results *.trx` →
`ApiMark_GradualDisclosureOutput` recorded as `Passed` and `ExitCode` remains `0`, although the sample's
`Read` remarks link to `SetTarget.md#settargetdouble-1`, the numbered id of the `SetTarget(double[])`
heading, whose slug repeats that of `SetTarget(double)`.

**`Validation_ReadPageAnchors_RepeatedHeadings_NumbersLikeGitHub`**: headings `# A`, `## A`, `## A-1`, `## A`
→ ids `a`, `a-1`, `a-1-1`, `a-2` (the third heading's own slug was already generated, so it is skipped).

**`Validation_ReadPageAnchors_HeadingWithLink_UsesLinkText`**: an "Inherited from" heading with a link and
escaped angle brackets, a heading with a closing `##` sequence, and a heading with a raw HTML tag and `C#` →
ids `inherited-from-baseint`, `closing`, and `tagged-c`.

**`Validation_ReadPageAnchors_ExplicitAnchor_Included`**: an `<a id="x">`, a heading `X`, an
`<a name="operator-plus">`, and another heading `X` → ids `x`, `x`, `operator-plus`, `x-1`: the explicit ids
are listed literally and take no part in the heading numbering.

**`Validation_ReadPageAnchors_FencedHeading_Ignored`**: a heading line and an `<a id>` inside a fenced code
block are not ids; the two headings `Title` outside it give `title` and `title-1`.

**`Validation_CheckLinksResolve_NumberedAnchorAndRepeatedId_ResolvedAndReported`**: a link to `#runint-1` on a
page with the headings `Run(int)` and `Run(int[])` resolves (`null`); a page whose `<a id="runint">` repeats the
id of its `Run(int)` heading is reported as `Page Page.md repeats anchor id 'runint'`.
