# ApiMarkTool

## Verification Approach

ApiMark.Tool is verified with CLI integration tests in `test/ApiMark.Tool.Tests/` that invoke the
`ApiMark.Tool.dll` entry point against representative inputs and assert on exit code, console
diagnostics, and emitted Markdown files. Tests use real command-line parsing and real generator
dispatch so they confirm that the shipped CLI correctly selects the generation path, validates
arguments, and reports failures in a way that users and build pipelines can act on. No internal
components are mocked; the integration path runs end to end.

The built-in `help` command is verified out of process by `IntegrationTests.cs`, which runs the
compiled `ApiMark.Tool.dll` with `dotnet` through `Runner.Run` and asserts on the exit code and
the captured output. The command examples of the help cards are verified with the example runner
of `DemaConsulting.HelpCards`: it gives each card a fresh scratch folder and calls a test delegate
for each command example. The delegate copies the input files the examples read into that folder
— `test/ApiMark.Tool.Tests/TestData/HelpExamples/counter.vhd`, and the self-validation sample
assembly written by `Validation.WriteSampleAssembly`, copied as `MyLib.dll` and `MyLib.xml` —
unless the card saved a file of the same name from its own source example. It then runs the
compiled tool there with `Runner.RunInDirectory`, and the runner compares the exit code and the
output with the `exit` and `expect` values of the example. The C++ generation examples are
snippets that the runner does not execute, because they need clang.

## Test Environment

Tests require the .NET SDK, compiled sample assemblies with XML documentation files, and a writable
output directory. No external service, privileged machine configuration, or network access is
required. The help tests also need the `dotnet` host on the `PATH` to run the compiled tool, and
the example runner writes a scratch folder per card in the temporary directory; clang is not
needed.

## Acceptance Criteria

- All ApiMark.Tool integration tests pass with zero failures.
- Valid arguments dispatch to the correct language generator and produce documentation.
- Invalid arguments and missing inputs return non-zero exit codes with actionable error text.
- Visibility option values are forwarded to the generator; invalid values are rejected with a non-zero exit
  code and an actionable error message.
- The `apimark dotnet` subcommand generates the expected Markdown tree for a sample assembly.
- The `vhdl` subcommand is verified at the Program unit level; see the *ApiMarkTool Program* section.
- Documentation coverage enforcement (`--enforce-docs` / `--enforce-docs-severity`) reports
  undocumented items and exits zero at `Warning` severity, fails the build at `Error` severity
  when violations are found, exits zero with zero reported violations for a fully documented
  scope, rejects invalid `--enforce-docs` / `--enforce-docs-severity` values with a non-zero
  exit code, and is dispatched polymorphically for `dotnet`, `cpp`, and `vhdl` alike via
  `IDocumentationCoverageCapable` rather than being a dotnet-only behavior.
- The `help` command lists the topics with exit code 0, and exits with code 2 for an unknown topic.
- Every command example in the help cards gives the exit code and output that its card states.
- Missing folders of `--log` and `--results` files are created; a folder that cannot be created
  is reported as a single `Error:` line (or an `Error:` line after the self-tests) with exit
  code 1 and no `Unexpected error`.
- An option of the tool given in place of the `--log` value is reported as a missing value with
  no parameter-name suffix, and no file is created.
- A `--source` file named without wildcards that does not exist fails the run with exit code 1
  and an `Error:` naming it, and leaves the pages of the earlier run unchanged.
- A `--source` folder named without wildcards fails the run the same way, and the `Error:` names
  the pattern that selects its files.
- The SBOM embedded in the packed tool package names a package for every third-party assembly the
  package ships.
- The SBOMs embedded in the packed tool package name no package used only to build it.
- Rerunning the built tool after a type was removed, and again after a switch to single-file output,
  deletes exactly the pages of its earlier runs that it did not write again and the folders this leaves
  empty, and never touches a file the user put in the output folder.
- Two runs of the built tool with different `--manifest-key` values into one output folder keep each
  other's pages across reruns, and each still deletes its own stale pages.
- `--library-description-file` makes a Markdown file the `api.md` landing text for `dotnet`, `cpp`, and
  `vhdl`, with its headings nested below the title; a missing or non-UTF-8 file, or the inline description
  given too, fails with exit code 1 before a page is written.
- An inline description over 20 lines or 2,000 characters writes `Warning APIMARK001` and exits zero; exactly
  20 lines or 2,000 characters does not warn.
- `--namespace-doc NAMESPACE=PATH` writes a Markdown file as the text of that namespace's page for `dotnet` and
  `cpp`, with its headings demoted and its first paragraph in the namespace table; a namespace without a page warns
  `APIMARK002` and exits zero; a namespace also documented by a `NamespaceDoc` class, a missing or non-UTF-8 file, a
  malformed or repeated value, or the `vhdl` subcommand fails with exit code 1.

## Test Scenarios

**cpp subcommand dispatch is verified at the unit level via `ApiMarkTool-Program-SupportCppOptions` tests.**

**vhdl subcommand validation is verified at the Program unit level via `ApiMarkTool-Program` tests.**

**DotNet command generates documentation successfully**: Verifies that invoking `apimark dotnet`
with valid assembly, XML documentation, and output arguments produces the expected Markdown tree
for a sample assembly, confirming that CLI argument parsing, generator dispatch, and file emission
are all wired correctly. This scenario is tested by
`Program_Main_DotNetCommand_GeneratesExpectedOutput`.

**Stale pages are deleted, user files are kept**: Runs the built tool out of process three times on the
self-validation sample assembly into an output folder that also holds a user page: gradual output with both
types, gradual output with `--exclude ApiMarkSample.Thermostat`, and single-file output. Each run exits with
code 0. After the second run the `Thermostat` page and its emptied folder are gone, while the `Reading` page
stays; after the third run the only entries left are the page list, `api.md`, and the user page (the emptied
gradual folders are gone), and the user page is unchanged. This scenario is tested by
`ApiMarkTool_StalePages_ItemRemovedAndFormatSwitched_DeletesOnlyPagesItWrote`.

**Runs with different manifest keys share a folder**: Runs the built tool out of process with the `vhdl`
subcommand on two source files into one output folder that also holds a user page, with `--manifest-key a`
and `--manifest-key b`, twice; every run exits with code 0 and all pages of both runs are still there. Then
each source loses one entity and both runs repeat: exactly those two pages are gone, and `api.md`, the
current pages, and the unchanged user page stay. This scenario is tested by
`ApiMarkTool_StalePages_TwoManifestKeysShareFolder_KeepEachOthersPages`.

**Invalid visibility values are rejected**: Verifies that unsupported visibility arguments fail fast
with a non-zero exit code and a clear diagnostic so users can correct the command line quickly
without needing to inspect generated output. This scenario is tested by
`Program_Main_WithInvalidVisibility_ReturnsNonZeroExitCode`.

**Missing assembly paths fail with actionable diagnostics**: Verifies that the CLI does not
dispatch into generation when required input files are missing and instead reports the problem
clearly with a non-zero exit code. This scenario is tested by
`Program_Main_WithMissingAssembly_PrintsErrorAndFails`.

**Documentation coverage enforcement reports violations at Warning severity without failing the
build**: Verifies that `--enforce-docs` with the default `Warning` severity writes each
undocumented item and a summary count to standard output but still exits 0. This scenario is
tested by `Program_Main_EnforceDocsWarningSeverity_ReportsViolationsButExitsZero`.

**Documentation coverage enforcement fails the build at Error severity**: Verifies that
`--enforce-docs-severity Error` causes a non-zero exit code and an error message on standard
error when undocumented items are found. This scenario is tested by
`Program_Main_EnforceDocsErrorSeverity_ReturnsNonZeroExitCode`.

**Documentation coverage enforcement exits zero for a fully documented scope**: Verifies that
`--enforce-docs` with `--enforce-docs-severity Error` still exits 0 and reports zero undocumented
items when the scanned scope is fully documented, confirming the build only fails when
violations actually exist. This scenario is tested by
`Program_Main_EnforceDocsNoViolations_ExitsZeroAndReportsZeroUndocumented`.

**Invalid `--enforce-docs` value is rejected**: Verifies that an unrecognized `--enforce-docs`
visibility-tier value exits with a non-zero code and an error message naming the invalid value.
This scenario is tested by `Program_Main_WithInvalidEnforceDocsValue_ReturnsNonZeroExitCode`.

**Invalid `--enforce-docs-severity` value is rejected**: Verifies that an unrecognized
`--enforce-docs-severity` value exits with a non-zero code and an error message naming the
invalid value. This scenario is tested by
`Program_Main_WithInvalidEnforceDocsSeverityValue_ReturnsNonZeroExitCode`.

**Documentation coverage enforcement dispatches polymorphically to cpp and vhdl**: Verifies
that `--enforce-docs` for the `cpp` subcommand is fully enforced (not a no-op) via
`IDocumentationCoverageCapable`, returning a non-zero exit code for an invalid value exactly
like `dotnet`. This scenario is tested at the Program unit level by
`Program_Main_Cpp_WithInvalidEnforceDocsValue_ReturnsNonZeroExitCode` and the full suite of
`Program_Main_Vhdl_*` tests; see the *ApiMarkTool Program* section for the complete list.

**Help command lists the topics**: Invokes the compiled tool with `help` as the sole argument and
asserts that the exit code is 0, that the output has the `Help topics (apimark help <topic>):`
heading followed by a row (topic id, two or more spaces, description) for every topic, and that no
banner is printed. This scenario is tested by `ApiMarkTool_HelpTopics_HelpVerb_ListsTopics`.

**Unknown help topic returns the usage-error exit code**: Invokes the compiled tool with
`help no-such-topic` and asserts that the exit code is 2 and that the output names the topic.
This scenario is tested by `ApiMarkTool_HelpTopics_UnknownTopic_ReturnsUsageError`.

**Every help example gives its stated result**: Builds the catalog that the tool ships and runs
every command example of every card against the compiled tool in a scratch folder that holds the
staged input files; asserts that at least one command example exists and that each gives the exit
code and output fragment its card states. This scenario is tested by
`ApiMarkTool_HelpExamples_AllCommandExamples_GiveStatedResults`.

**Output files in missing folders are written**: Runs the compiled tool with `--validate` and
`--log` and `--results` paths below folders that do not exist; asserts exit code 0, and that the
log file and the TRX file are written into the newly created folders. This scenario is tested by
`ApiMarkTool_OutputFiles_MissingFolder_CreatesFolders`.

**A page list peer reached through a link stops the run**: Runs the compiled tool with the `vhdl` subcommand and
`--manifest-key docs` twice: with a real output folder and a link to it (a junction on Windows, a symbolic link
elsewhere) as `--page-list-peer`, and with the link as output folder and the real folder as peer, both with `--log`
inside the shared folder; both runs exit with code 1, print the conflict error, and leave the folder empty, so no
log was written either. A third run whose peer is another folder exits with
code 0 and writes its page and page list (requirement `ApiMarkTool-RejectPageListPeerInSameFolder`). This scenario
is tested by `ApiMarkTool_PageListPeer_SameFolderThroughLink_FailsBeforeWriting`.

**Pages replace hard links instead of writing through them**: Runs the compiled tool with the `vhdl`
subcommand while the path of a page (`api/api.md`) is a hard link (created with FileScope's
`ScratchDirectory.TryCreateLink`) to a file outside the output folder; asserts exit code 0, that the page
holds this run's output, and that the outside file keeps its content (requirement
`ApiMarkTool-ReplaceOutputsAtomically`). This scenario is tested by
`ApiMarkTool_Outputs_HardLinkAtPagePath_IsReplacedNotWrittenThrough`.

**A link inside the output folder fails the run**: Runs the compiled tool with the `dotnet` subcommand on
the sample assembly while the namespace folder of its pages (`api/ApiMarkSample`) is a link (a junction on
Windows, a symbolic link elsewhere) to an outside folder; asserts exit code 1, an error that names the link
inside the output folder, and an outside folder that stays empty (requirement
`ApiMarkTool-WritePagesInsideOutputFolder`). This scenario is tested by
`ApiMarkTool_Outputs_FolderLinkInsideOutputFolder_FailsWithoutWritingOutside`.

**A log folder that cannot be created is an error**: Runs the compiled tool with a `--log` path
whose folder name is taken by an existing file; asserts exit code 1, output that starts with
`Error: Failed to open log file`, and no `Unexpected error`. This scenario is tested by
`ApiMarkTool_LogFlag_FolderCannotBeCreated_ReportsError`.

**A results folder that cannot be created is an error**: Runs the compiled tool with
`--validate` and a `--results` path whose folder name is taken by an existing file; asserts that
the self-tests ran, that the output contains `Error: Failed to write results file:` and no
`Unexpected error`, and exit code 1. This scenario is tested by
`ApiMarkTool_ResultsFlag_FolderCannotBeCreated_ReportsError`.

**A missing source file named without wildcards keeps the pages**: Runs the compiled tool once on
a VHDL source, then again with a second `--source` naming a file that does not exist; asserts
exit code 1, output that contains `Error: File not found` and the file name, and that the list
of pages and the text of `api.md` are those of the first run (requirement
`ApiMarkTool-ReportExpectedErrors`). This scenario is tested by
`ApiMarkTool_VhdlSource_MissingNamedFile_FailsWithoutChangingPages`.

**A source folder named without wildcards keeps the pages**: Runs the compiled tool once on a
VHDL source, then again with a second `--source` naming an existing folder (absolute, holding a
VHDL file) without wildcards; asserts exit code 1, output that contains `Error: File not found`
and `a folder; use '<folder>/**'`, no `Unexpected error`, and that the list of pages and the
text of `api.md` are those of the first run (requirement `ApiMarkTool-ReportExpectedErrors`).
This scenario is tested by `ApiMarkTool_VhdlSource_NamedFolder_FailsWithoutChangingPages`.

**An option given as the `--log` value is a missing value**: Runs the compiled tool with
`--log --silent` in an empty working folder; asserts exit code 1, output that is exactly
`Error: --log requires a filename argument but got another flag '--silent'` (no parameter-name
suffix), and that no file is created. This scenario is tested by
`ApiMarkTool_LogFlag_FollowedByOption_ReportsMissingValue`.

**The embedded SBOM lists every bundled third-party library**: Opens the packed
`DemaConsulting.ApiMark.Tool` `.nupkg`, lists the third-party assemblies it ships (every assembly that
is not one of ApiMark's own `ApiMark.*` assemblies), and asserts that
`_manifest/spdx_2.3/manifest.spdx.json` names a package for each of them, and that the package itself
is recorded with the version it was packed with instead of the `0.0.0` placeholder. This scenario is
tested by `ApiMarkTool_NuGetPackage_Sbom_ListsEveryBundledThirdPartyLibrary` in
`test/ApiMark.MSBuild.PackageTests/`, which runs against the packages that `build.ps1` and CI pack into
`test/packages`.

**The embedded SBOMs name no build-only package**: Opens the packed `DemaConsulting.ApiMark.Tool` `.nupkg`
and asserts that neither `_manifest/spdx_2.3/manifest.spdx.json` nor
`_manifest/cyclonedx_1.6/manifest.cdx.json` names an analyzer, SourceLink, MSBuild, or SBOM generator package,
and that the CycloneDX SBOM marks no component as excluded from the delivery (requirement
`ApiMarkTool-PackageSbomShippedOnly`). This scenario is tested by
`ApiMarkTool_NuGetPackage_Sbom_ExcludesBuildOnlyPackages`.

**Landing text from a Markdown file**: Runs the tool with `--library-description-file` for `dotnet` (gradual and
single-file), `cpp`, and `vhdl`, and checks the landing text with its headings one level below the title, a
`## Namespaces` heading after headed text where the page lists namespaces, code-fence lines kept, and no byte order
mark or CR in the page; a relative path resolved against the working folder of a separate tool process; a path with
spaces and non-ASCII letters; and the error paths (both description options, a missing file, invalid UTF-8)
(requirements `ApiMarkTool-ReadLandingTextFromFile` and `ApiMarkTool-NestLandingTextBelowPage`). Tested by the
`Program_Main_LibraryDescriptionFile*`, `Program_Main_LibraryDescriptionAndFile_ReturnsNonZeroAndNamesBoth`,
`Program_Main_VhdlLibraryDescriptionFile_WritesDemotedLandingText`, and
`Program_Main_CppLibraryDescriptionFile_WritesDemotedLandingText` tests.

**Long inline description warning (boundary)**: Runs the tool with inline descriptions of 21 lines (warns), 20 lines
with LF and with CRLF line endings (no warning), 2,001 characters (warns), and 2,000 characters (no warning), and a
200-line description file (no warning); every run exits zero (requirement `ApiMarkTool-WarnLongInlineDescription`).
Tested by the `Program_Main_InlineDescription*` tests and `Program_Main_LibraryDescriptionFileLong_NoWarning`.

**Namespace text from Markdown files**: Runs the tool with `--namespace-doc` for `dotnet` (single-file and gradual)
and `cpp` and checks the text below the namespace heading with its headings demoted, no byte order mark or CR in the
page, a path with spaces, non-ASCII letters, and `=`, and the first paragraph in the namespace table; then the
warning and error paths: a namespace without a page (`Warning APIMARK002`, exit zero), a namespace with a
`NamespaceDoc` class, a missing file, invalid UTF-8, a malformed value, a namespace given twice, and the `vhdl`
subcommand (each exit 1) (requirement `ApiMarkTool-ReadNamespaceTextFromFiles`). Tested by the
`Program_Main_NamespaceDoc*` tests and `Program_Main_CppNamespaceDoc_WritesNamespaceText` (skipped when clang is not
available).
