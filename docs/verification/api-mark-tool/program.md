## Program

### Verification Approach

`Program` is the CLI entry point for the `apimark` tool. It is verified with integration tests in
`test/ApiMark.Tool.Tests/` that invoke the entry point through the .NET process API or test host,
passing representative command-line argument arrays and asserting on exit code, standard output,
standard error, and the presence of generated output files. The real argument parser and real
generator dispatch are used; no components are mocked. This confirms that argument parsing,
subcommand routing, option forwarding, and error reporting are all correct for the shipped binary.

### Test Environment

Tests require the .NET SDK, compiled sample assemblies with XML documentation files, and a writable
output directory. No external service, privileged configuration, or network access is required.
The `--clang-arg` tests also need clang with an ARM target (checked with `clang --print-targets`);
they skip when it is missing.

### Acceptance Criteria

- All `Program` integration tests pass with zero failures.
- `apimark dotnet` with valid arguments generates the expected output and returns exit code zero.
- `apimark dotnet --exclude <pattern>` is accepted and omits the matching type's page from
  generated output while still returning exit code zero.
- `apimark dotnet --reference-paths <path>` (repeatable) is accepted and resolves
  cross-assembly `<inheritdoc/>` content from the referenced assembly into the
  generated output.
- `apimark dotnet --library-description <text>` is accepted and the supplied text
  (not the compiled `AssemblyDescriptionAttribute` description) appears in the
  generated `api.md`.
- Invalid subcommands and missing required arguments return a non-zero exit code with descriptive
  error text.
- Invalid visibility option values are rejected with a non-zero exit code.
- `apimark cpp --clang-arg <arg>` passes the value to clang: with `--clang-arg --target=arm-none-eabi` a header that
  calls an ARM builtin is documented and the exit code is zero; without it the same header fails with exit code 1
  and clang's error on stderr.
- When --visibility is absent, dotnet defaults to PublicAndProtected and cpp/vhdl to Public.
- `apimark dotnet --external-link <name=path>` (repeatable) maps referenced assemblies to external
  ApiMark documentation (case-insensitive names, last entry wins, blank values skipped); missing or
  malformed values return a non-zero exit code naming --external-link.
- Missing input files produce a non-zero exit code and a clear file-not-found diagnostic.
- Exit code 1 and one `Error:` line on stderr are returned by `Program.Main` for an invalid
  argument (with no parameter-name suffix) and for a log file whose folder cannot be created.
- Argument, operation, file-system, bad-data, and parser exceptions are classed as expected
  errors; other exceptions are not.
- `--help` before and after a subcommand both display usage information and return exit code zero;
  the usage information includes the `apimark help [topic]` line and ends with the pointer to the
  help command.
- The usage information describes `--depth` as the level of the first heading that all other
  headings move with, not as a limit on how deep the output goes.
- `help` as the first argument prints the help topic index without the banner and returns exit
  code zero, because it is answered before the options are parsed.
- `--silent` suppresses console output; `--log <file>` captures output to a file.
- `--validate` runs self-validation tests and returns exit code zero when all pass.
- `--validate --results <file>` additionally writes the results to the specified file path.
- The `vhdl` subcommand rejects invocations without at least one non-exclusion `--source` pattern.
- `--format single-file --depth 4` returns a non-zero exit code with a diagnostic naming `--depth`
  because member headings in single-file output are at `depth+3` and depth 4 would produce H7.
- `--format gradual --depth 4` is accepted and returns exit code zero (the single-file depth
  constraint does not apply to the gradual-disclosure format).
- `--title` together with `--no-title` returns exit code 1 with
  `Error: --title and --no-title cannot be used together.` in both formats, and nothing is
  generated.
- `--format single-file --title TEXT` writes `TEXT` as the top heading.
- `--format single-file --no-title --depth 4` is accepted and the first heading is H4;
  `--depth 5` with `--no-title` is rejected with `--depth must be 1-4 for single-file output`.
- `--no-title` leaves the gradual-disclosure index heading unchanged.
- `--format single-file --compact-members` writes the members as anchored bold entries and no
  member-level heading; with `--no-title` too, `--depth 5` is accepted, and with
  `--compact-members` alone `--depth 5` is rejected with `--depth must be 1-4`.
- The usage information lists `--title TEXT`, `--no-title`, and `--compact-members`.
- A rerun after a VHDL entity was removed deletes that entity's page and nothing else; a switch to
  single-file output leaves only `api.md` and the user's files; `--keep-stale-pages` keeps the stale
  page until a later run without it; a run that fails while writing pages exits with code 1 and
  deletes no earlier page; the usage information lists `--keep-stale-pages`.
- Runs with different `--manifest-key` values into one folder keep each other's pages across reruns and
  each deletes only its own stale pages; a failed run with a key records its pages in the keyed page list;
  the usage information lists `--manifest-key KEY`.
- `apimark dotnet --enforce-docs <tier>` with `--enforce-docs-severity Warning` (the default)
  reports undocumented API items to the console but still returns exit code zero.
- `apimark dotnet --enforce-docs <tier> --enforce-docs-severity Error` returns a non-zero
  exit code when violations are found, and the error message reports the undocumented count.
- `apimark dotnet --enforce-docs <tier> --enforce-docs-severity Error` returns exit code zero
  when no violations are found, even though severity is `Error`.
- An invalid `--enforce-docs` value returns a non-zero exit code with a diagnostic naming
  the invalid value, for the `dotnet`, `cpp`, and `vhdl` subcommands alike.
- An invalid `--enforce-docs-severity` value returns a non-zero exit code with a diagnostic
  naming the invalid value.
- `apimark vhdl --enforce-docs <tier>` with `--enforce-docs-severity Warning` (the default)
  reports undocumented VHDL entities/ports/generics/packages to the console but still
  returns exit code zero.
- `apimark vhdl --enforce-docs <tier> --enforce-docs-severity Error` returns a non-zero exit
  code when violations are found, and returns exit code zero when no violations are found,
  mirroring the dotnet behavior via the same `IDocumentationCoverageCapable` dispatch path.

### Test Scenarios

**C++ clang arguments reach clang**: Verifies that `apimark cpp --clang-arg --target=arm-none-eabi` documents a
temporary header that calls `__builtin_arm_dsb` (exit code zero, `fixtures/barrier.md` written), and that the
same command with `--clang-arg --target=x86_64-unknown-linux-gnu` returns exit code 1 with the clang error naming
`__builtin_arm_dsb` on stderr. Both targets are passed explicitly so the result does not depend on clang's default
target; each test skips when clang lacks its target. Tested by
`Program_Main_CppWithClangArgTarget_DocumentsTargetSpecificHeader` and
`Program_Main_CppWithClangArgX86Target_ReportsClangError`.

**DotNet subcommand with valid arguments generates expected output**: Verifies that invoking
`apimark dotnet --assembly <path> --output <dir>` produces the expected Markdown tree and returns
exit code zero, confirming that the full CLI path from argument parsing through generator dispatch
to file emission is operational. This scenario is tested by
`Program_Main_DotNetCommand_GeneratesExpectedOutput`.

**DotNet subcommand with --reference-paths resolves external inheritdoc**: Verifies that
invoking `apimark dotnet` with a repeatable `--reference-paths <path>` flag pointed at an
external fixture assembly resolves cross-assembly `<inheritdoc/>` content in the generated
Markdown output. This scenario is tested by
`Program_Main_DotNetWithReferencePathsFlag_ResolvesExternalInheritdocInOutput`.

**DotNet subcommand with --library-description uses the supplied text**: Verifies that
invoking `apimark dotnet --library-description <text>` produces an `api.md` whose
introductory paragraph contains the supplied text rather than the compiled assembly's
`AssemblyDescriptionAttribute` value, confirming the dotnet subcommand now honors this
option consistently with the cpp and vhdl subcommands. This scenario is tested by
`Program_Main_DotNetWithLibraryDescriptionFlag_UsesSuppliedDescriptionInOutput`.

**Invalid visibility value returns non-zero exit code**: Verifies that passing an unrecognized value
to `--visibility` causes the CLI to report an error and exit with a non-zero code before attempting
generation, so users receive immediate actionable feedback. This scenario is tested by
`Program_Main_WithInvalidVisibility_ReturnsNonZeroExitCode`.

**Missing assembly path returns non-zero exit code with diagnostic**: Verifies that the CLI does
not attempt generation when the specified assembly file does not exist and instead prints a clear
file-not-found message and exits with a non-zero code. This scenario is tested by
`Program_Main_WithMissingAssembly_PrintsErrorAndFails`.

**Help flag displays usage and exits zero**: Verifies that `--help` prints usage information
including "Usage:" and "Options:" sections and the `apimark help [topic]` usage line, ends with the
pointer to the help command, and returns exit code zero. This scenario is tested by
`Program_Main_WithHelpFlag_PrintsHelpAndExitsZero`.

**Help fits an 80-column terminal**: Verifies that no line of the `--help` output, including the
banner, is wider than 80 columns. This scenario is tested by
`Program_Main_WithHelpFlag_KeepsEveryLineWithin80Columns`.

**Help describes the depth option as the first heading level**: Verifies that the `--help` output
describes `--depth N` as the level of the first heading, states that all other headings move with
it, and states that it is not a limit on how deep the output goes. This scenario is tested by
`Program_Main_WithHelpFlag_DescribesDepthAsFirstHeadingLevel`.

**Help verb prints the help index**: Verifies that `Program.Main` invoked with `help`, which is not
an option or a language, exits with code 0, prints the `Help topics (apimark help <topic>):` heading
with a row (topic id, two or more spaces, description) for every root topic, and prints no banner,
confirming that the help command is answered before the options are parsed. This scenario is
tested by `Program_Main_WithHelpVerb_PrintsHelpIndex`.

**Help flag after subcommand displays usage and exits zero**: Verifies that the single-pass parser
accepts `--help` after the language token and still dispatches to help display. This scenario is
tested by `Program_Main_WithHelpAfterSubcommand_PrintsHelpAndExitsZero`.

**Silent and log options produce log file**: Verifies that `--silent` suppresses all console output
(stdout and stderr are both empty) and `--log <file>` creates a non-empty log file containing the
captured output. This scenario is tested by `Program_Main_WithSilentAndLog_DotNetCommand_ExitsZero`.

**Validate flag runs self-validation and exits zero**: Verifies that `--validate` executes internal
self-validation tests and returns exit code zero when all tests pass. This scenario is tested by
`Program_Main_WithValidateFlag_ExitsZero`.

**Validate flag with results file writes results**: Verifies that `--validate --results <file>`
executes internal self-validation tests, writes a results file to the specified path (verified to
exist and to contain the expected test names and outcomes), and returns exit code zero. This
scenario is tested by `Validation_Run_WithResultsTrxFile_CreatesTrxFile`.

**Version flag prints version and exits zero**: Verifies that `--version` prints a non-empty version
string to stdout and returns exit code zero without printing the application banner. This scenario is
tested by `Program_Main_WithVersionFlag_PrintsVersionAndExitsZero`.

**No arguments returns non-zero exit code**: Verifies that invoking the tool with no arguments
returns a non-zero exit code because no language subcommand was specified, confirming the tool
enforces the required subcommand positional argument. This scenario is tested by
`Program_Main_WithNoArguments_ReturnsNonZeroExitCode`.

**cpp subcommand with missing --includes returns non-zero exit code**: Verifies that invoking the
`cpp` subcommand without the required `--includes` option returns a non-zero exit code and a
descriptive error message, confirming that required option validation is enforced for the cpp
language. This scenario is tested by
`Program_Main_WithCppSubcommand_MissingIncludes_ReturnsNonZeroExitCode`.

**cpp subcommand with --api-headers flag is accepted**: Verifies that the `cpp`
subcommand accepts `--api-headers` without raising an unknown-flag error. The test
invokes `cpp --api-headers **/*.h --output out/` without `--includes`, expects a
non-zero exit code due to the missing `--includes` requirement, and confirms the
error message references `--includes` (not an unknown-flag error), proving the flag
was parsed successfully. This scenario is tested by
`Program_Main_CppWithApiHeadersFlag_FlagIsAccepted`.

**vhdl subcommand without --source returns non-zero exit code**: Verifies that invoking the `vhdl`
subcommand without any `--source` arguments returns a non-zero exit code and a descriptive error
message, confirming that the subcommand enforces the requirement for at least one non-exclusion
source pattern before attempting generation. This scenario is tested by
`Program_Main_WithVhdlSubcommand_MissingSourceFiles_ReturnsNonZeroExitCode`.

**Single-file format with depth 4 returns non-zero exit code**: Verifies that supplying
`--format single-file --depth 4` produces a non-zero exit code and a diagnostic naming
`--depth`, confirming that the cross-argument depth constraint is enforced in `RunToolLogic`
after both flags are known. The constraint exists because single-file emitters render member
headings at `depth+3`; depth 4 would produce H7+, which CommonMark does not support. This
scenario is tested by `Program_Main_WithSingleFileFormatAndDepth4_ReturnsNonZeroExitCode`.

**Gradual-disclosure format with depth 4 exits zero**: Verifies that supplying
`--format gradual --depth 4` with a valid dotnet subcommand exits with code zero, confirming
that the single-file depth constraint is not applied to the gradual-disclosure format. This
scenario is tested by `Program_Main_WithGradualFormatAndDepth4_ExitsZero`.

**Title with no-title is rejected**: Verifies, for single-file and gradual output, that
`--title Reference --no-title` exits with code 1, prints
`Error: --title and --no-title cannot be used together.`, and writes no `api.md`. This scenario
is tested by `Program_Main_WithTitleAndNoTitle_ReturnsNonZeroExitCode`.

**Inline description with description file is rejected**: Verifies that `--library-description` together with
`--library-description-file` exits with code 1, names both options and both MSBuild properties, and writes no
`api.md`. This scenario is tested by `Program_Main_LibraryDescriptionAndFile_ReturnsNonZeroAndNamesBoth`.

**Description file read and demoted**: Verifies that the file's text is the landing text with its headings one level
below the title (gradual, single-file, VHDL, and C++), the fence lines kept, and a `## Namespaces` heading after it;
that a byte order mark and CRLF give a page without BOM or CR and with the non-ASCII text exact; that an empty file
falls back to the assembly description; that a path with spaces and non-ASCII letters is read; and that a relative
path is resolved against the working folder of the tool process. These scenarios are tested by
`Program_Main_LibraryDescriptionFile_WritesTextWithDemotedHeadings`,
`Program_Main_LibraryDescriptionFile_SingleFile_HeadingsBelowTitle`,
`Program_Main_LibraryDescriptionFileWithBomAndCrLf_OutputHasNoBomAndLfOnly`,
`Program_Main_LibraryDescriptionFileEmpty_FallsBackToAssemblyDescription`,
`Program_Main_LibraryDescriptionFilePathWithSpacesAndNonAscii_Read`,
`Program_Main_LibraryDescriptionFileRelativePath_ResolvedAgainstCurrentDirectory`,
`Program_Main_VhdlLibraryDescriptionFile_WritesDemotedLandingText`, and
`Program_Main_CppLibraryDescriptionFile_WritesDemotedLandingText` (skipped when clang is not available).

**Description file errors**: Verifies that a missing file and a file that is not valid UTF-8 exit with code 1, name
the file or the encoding problem, and write no `api.md`. These scenarios are tested by
`Program_Main_LibraryDescriptionFileMissing_ReturnsNonZeroAndNamesFile` and
`Program_Main_LibraryDescriptionFileInvalidUtf8_ReturnsNonZero`.

**Long inline description warning (boundary)**: Verifies that 21 lines and 2,001 characters write
`Warning APIMARK001` with the counts and the file suggestion and exit zero, while exactly 20 lines (also with CRLF
line endings and a trailing line ending), exactly 2,000 characters, and a long description file do not warn. These
scenarios are tested by `Program_Main_InlineDescription21Lines_WarnsApimark001ExitsZero`,
`Program_Main_InlineDescription20Lines_NoWarning`, `Program_Main_InlineDescriptionCrLf20Lines_NoWarning`,
`Program_Main_InlineDescription2001Chars_Warns`, `Program_Main_InlineDescription2000Chars_NoWarning`, and
`Program_Main_LibraryDescriptionFileLong_NoWarning`.

**Title replaces the single-file top heading**: Verifies end to end that
`--format single-file --title "Fixture Reference"` writes an `api.md` that starts with
`# Fixture Reference` and contains no `API Reference` text. This scenario is tested by
`Program_Main_WithSingleFileAndTitle_WritesTitleHeading`.

**No-title raises the single-file depth limit by one**: Verifies that
`--format single-file --no-title --depth 4` exits with code 0, writes no error, writes no title,
and starts the output with an H4 heading (the new upper boundary). This scenario is tested by
`Program_Main_WithSingleFileNoTitleAndDepth4_ExitsZero`.

**No-title depth above the limit is rejected**: Verifies that
`--format single-file --no-title --depth 5` exits with code 1 and reports
`--depth must be 1-4 for single-file output`. This scenario is tested by
`Program_Main_WithSingleFileNoTitleAndDepth5_ReturnsNonZeroExitCode`.

**No-title leaves gradual output unchanged**: Verifies that `--format gradual --no-title`
exits with code 0 and the `api.md` index page still starts with its default heading. This
scenario is tested by `Program_Main_WithGradualAndNoTitle_KeepsIndexHeading`.

**Help lists the heading options**: Verifies that the `--help` output lists `--title TEXT`,
`--no-title`, and `--compact-members`. This scenario is tested by
`Program_Main_WithHelpFlag_ListsHeadingOptions`.

**Removed entity page is deleted**: Two entities are documented, a user page is added, and one entity is
removed from the source; the rerun exits with code 0, the removed entity's page is gone, and the other
entity's page, `api.md`, and the user page stay. Tested by `Program_Main_VhdlEntityRemoved_DeletesStalePageOnly`.

**Format switch deletes the gradual pages**: Gradual output of two entities and a user page is followed by a
single-file run of the same source; only `api.md` and the user page are left. Tested by
`Program_Main_FormatSwitchedToSingleFile_DeletesGradualPages`.

**Keep-stale-pages keeps the stale page**: After an entity is removed, a run with `--keep-stale-pages` keeps its
page, and the next run without the option deletes it. Tested by `Program_Main_WithKeepStalePages_KeepsStalePages`.

**Failed run deletes nothing**: A folder named like the page of a new entity makes writing the pages fail; the
run exits with code 1 with an `Error:` message and the page of the removed entity stays. Once the folder is
removed, the next run deletes the stale page and writes the new one. Tested by
`Program_Main_WritingPagesFails_KeepsEarlierPages`.

**Help lists the keep-stale-pages option**: Verifies that the `--help` output lists `--keep-stale-pages`.
Tested by `Program_Main_WithHelpFlag_ListsKeepStalePagesOption`.

**Two manifest keys share a folder**: Two VHDL sources (entities `alpha` and `beta`, and `gamma` and
`delta`) are documented into one folder with `--manifest-key a` and `--manifest-key b`, twice; every page,
`api.md`, and a user page stay. Then `beta` and `delta` are removed and both runs repeat: their pages are
gone, the other pages stay, and only `.apimark-manifest-a` and `.apimark-manifest-b` exist. Tested by
`Program_Main_TwoManifestKeysShareFolder_KeepEachOthersPages`.

**Failed run with a key records its pages in the keyed list**: As *Failed run deletes nothing*, with
`--manifest-key k`: the failed run exits with code 1, `.apimark-manifest-k` exists and no plain
`.apimark-manifest`, and the stale page stays; once the blocking folder is removed, the next run with the key
deletes it. Tested by `Program_Main_WritingPagesFails_WithManifestKey_RecordsPagesInKeyedList`.

**Help lists the manifest-key option**: Verifies that the `--help` output lists `--manifest-key KEY`. Tested
by `Program_Main_WithHelpFlag_ListsManifestKeyOption`.

**A page list peer that is the output folder stops the run**: A `vhdl` run with `--manifest-key Docs`, one
unrelated `--page-list-peer`, and one that names the output folder with a `.` segment and a trailing separator
exits with code 1, writes one error that names the peer as given and `.apimark-manifest-docs`, and creates no
output folder. Tested by `Program_Main_PageListPeerIsOutputFolder_ReportsErrorAndWritesNothing`.

**A page list peer that is the output folder writes no log**: A `vhdl` run with `--manifest-key docs`, the output
folder as `--page-list-peer`, and `--log` inside the output folder exits with code 1, prints the error on standard
error starting with `Error: the output folder`, and creates neither the log file nor the output folder. Tested by
`Program_Main_PageListPeerIsOutputFolder_WithLogInOutputFolder_WritesNoLog`.

**A page list peer that is another folder does not stop the run**: A `vhdl` run whose peer is a sibling of the
output folder exits with code 0, writes its page and `.apimark-manifest-docs`, and writes nothing to standard
error. Tested by `Program_Main_PageListPeerIsOtherFolder_GeneratesPages`.

**Help lists the page-list-peer option**: Verifies that the `--help` output lists `--page-list-peer DIR`. Tested
by `Program_Main_WithHelpFlag_ListsPageListPeerOption`.

**Compact members end to end**: Verifies that `--format single-file --compact-members` exits
with code 0 and writes an `api.md` with anchored bold entries and no `####` heading. This
scenario is tested by `Program_Main_WithSingleFileCompactMembers_WritesMembersAsAnchoredEntries`.

**No-title and compact members together allow depth 5**: Verifies that
`--format single-file --no-title --compact-members --depth 5` (the new upper boundary) exits
with code 0 and no error, starts with an H5 namespace heading, and writes `SampleClass` as H6.
This scenario is tested by `Program_Main_WithSingleFileNoTitleCompactMembersAndDepth5_ExitsZero`.

**Compact members alone reject depth 5**: Verifies that
`--format single-file --compact-members --depth 5` exits with code 1 and reports
`--depth must be 1-4 for single-file output`. This scenario is tested by
`Program_Main_WithSingleFileCompactMembersAndDepth5_ReturnsNonZeroExitCode`.

**Enforce-docs with Warning severity reports violations but exits zero**: Verifies that
`apimark dotnet --enforce-docs <tier>` with the default `Warning` severity prints the
documentation-coverage scan (including undocumented item lines and the summary counts) to
stdout but still returns exit code zero, confirming that warn-only enforcement never fails
an otherwise-successful build. This scenario is tested by
`Program_Main_EnforceDocsWarningSeverity_ReportsViolationsButExitsZero`.

**Enforce-docs with Error severity returns non-zero exit code**: Verifies that
`apimark dotnet --enforce-docs <tier> --enforce-docs-severity Error` returns a non-zero exit
code and writes an error message reporting the undocumented count when violations are found,
confirming that error-severity enforcement gates the build via the existing
`Context.WriteError`/`ExitCode` mechanism. This scenario is tested by
`Program_Main_EnforceDocsErrorSeverity_ReturnsNonZeroExitCode`.

**Enforce-docs with no violations exits zero and reports zero undocumented**: Verifies that
when the scoped scan finds no undocumented items, the tool exits zero and reports zero
undocumented items even when severity is `Error`, confirming that `WriteError` is only
invoked when `HasViolations` is `true`. This scenario is tested by
`Program_Main_EnforceDocsNoViolations_ExitsZeroAndReportsZeroUndocumented`.

**Invalid --enforce-docs value returns non-zero exit code**: Verifies that an unrecognized
`--enforce-docs` visibility value causes `CreateGenerator` to throw `ArgumentException`,
which is caught and routed to `context.WriteError`, and that the resulting error message
includes the invalid value supplied. This scenario is tested by
`Program_Main_WithInvalidEnforceDocsValue_ReturnsNonZeroExitCode`.

**Invalid --enforce-docs-severity value returns non-zero exit code**: Verifies that an
unrecognized `--enforce-docs-severity` value causes `ReportDocumentationCoverage` to throw
`ArgumentException`, which is caught and routed to `context.WriteError`, and that the
resulting error message includes the invalid value supplied. This scenario is tested by
`Program_Main_WithInvalidEnforceDocsSeverityValue_ReturnsNonZeroExitCode`.

**Invalid --enforce-docs value is rejected for the cpp subcommand**: Verifies that an
unrecognized `--enforce-docs` value supplied alongside the `cpp` subcommand is validated in
`CreateGenerator` before `Parse` runs (and therefore before clang is ever invoked), exiting
with a non-zero code and an error message naming the invalid value, confirming that
documentation-coverage enforcement dispatches through `IDocumentationCoverageCapable`
uniformly rather than being dotnet-only. This scenario is tested by
`Program_Main_Cpp_WithInvalidEnforceDocsValue_ReturnsNonZeroExitCode`.

**Enforce-docs with Warning severity reports VHDL violations but exits zero**: Verifies that
`apimark vhdl --enforce-docs <tier>` with the default `Warning` severity prints the
documentation-coverage scan for undocumented entities/ports/generics/packages to stdout but
still returns exit code zero, mirroring the dotnet behavior through the same
`IDocumentationCoverageCapable` dispatch path. This scenario is tested by
`Program_Main_Vhdl_EnforceDocsWarningSeverity_ReportsViolationsButExitsZero`.

**Enforce-docs with Error severity returns non-zero exit code for VHDL**: Verifies that
`apimark vhdl --enforce-docs <tier> --enforce-docs-severity Error` returns a non-zero exit
code when violations are found, confirming that error-severity enforcement gates the VHDL
build the same way it gates the dotnet build. This scenario is tested by
`Program_Main_Vhdl_EnforceDocsErrorSeverity_ReturnsNonZeroExitCode`.

**Enforce-docs with no VHDL violations exits zero and reports zero undocumented**: Verifies
that when the scoped VHDL scan finds no undocumented items, the tool exits zero and reports
zero undocumented items even when severity is `Error`. This scenario is tested by
`Program_Main_Vhdl_EnforceDocsNoViolations_ExitsZeroAndReportsZeroUndocumented`.

**Invalid --enforce-docs value returns non-zero exit code for VHDL**: Verifies that supplying
an unrecognized `--enforce-docs` value for the `vhdl` subcommand exits with a non-zero code
and writes an error message containing the invalid value, mirroring the dotnet and cpp
validation behavior. This scenario is tested by
`Program_Main_Vhdl_WithInvalidEnforceDocsValue_ReturnsNonZeroExitCode`.

**All three VHDL enforcement tiers are accepted and behave identically**: Verifies that
`Public`, `PublicAndProtected`, and `All` are all accepted for the `vhdl` subcommand and
report the same undocumented count, since VHDL has no visibility/accessibility concept and
accepts the shared three-word vocabulary purely for CLI consistency. This scenario is tested
by `Program_Main_Vhdl_AllThreeEnforceTierValues_AreAcceptedAndReportSameCount`.

**Dotnet visibility default and override**: Arrange the fixture assembly and two temp output
directories. Act by running `apimark dotnet` once without `--visibility` and once with
`--visibility Public`. Expected: both exit zero; the default run generates the page for a
protected member (`AbstractFixtureClass/ProtectedProperty.md`) and the `Public` run does not.
Tested by `Program_Main_DotNetVisibilityDefault_IsPublicAndProtectedUnlessOverridden`;
`Program_CreateGenerator_DotNetWithoutVisibility_DefaultsToPublicAndProtected` additionally
asserts the resolved generator option.

**Cpp and vhdl visibility defaults**: Because `Context.Visibility` is `null` when the option is
absent, `Program.CreateGenerator` resolves the default per language. These tests do not invoke
Clang: they arrange a parsed context, invoke `CreateGenerator` by reflection (construction
only; `Parse` is never called) and inspect the result. For `cpp` the generator's options carry
`Visibility == Public`
(`Program_CreateGenerator_CppWithoutVisibility_DefaultsToPublic`). For `vhdl`, which has no
visibility concept, a `VhdlGenerator` is created without error, proving the `Public` fallback
parses cleanly (`Program_CreateGenerator_VhdlWithoutVisibility_CreatesGenerator`).

**External link mapping is applied**: Arrange the fixture assembly plus the logging abstractions
DLL (supplied via `--reference-paths`), whose `ILogger` type appears in the `TypeLinkFixture.Log`
signature. Act by running `apimark dotnet ... --external-link
Microsoft.Extensions.Logging.Abstractions=../OtherLib/api`. Expected: exit zero and the
`Log.md` page contains a link into `OtherLib/api/Microsoft.Extensions.Logging/ILogger1.md`.
Tested by `Program_Main_DotNetWithExternalLink_LinksExternalType`.

**External link assembly name is case-insensitive**: Same arrangement with the assembly name
written in upper case. Expected: exit zero and the same link is produced. Tested by
`Program_Main_DotNetWithExternalLink_AssemblyNameIsCaseInsensitive`.

**Duplicate external link: last entry wins**: Supply two mappings for the same assembly (the
second with different casing and a different path). Expected: exit zero, the page links into
the second path and contains no link into the first. Tested by
`Program_Main_DotNetWithDuplicateExternalLink_LastEntryWins`.

**Blank external link value is skipped**: Supply `--external-link ""`. Expected: exit zero, a
generated page that still names the type, and no mapped link in the output (the type falls back to
the unmapped presentation). Tested by
`Program_Main_DotNetWithBlankExternalLink_IsSkipped`.

**Malformed or missing external link value is rejected**: Supply `NoSeparator`, `=../path`,
`Assembly=`, or omit the value after `--external-link`. Expected: non-zero exit code and an
error message naming `--external-link`. Tested by
`Program_Main_DotNetWithMalformedExternalLink_ReturnsNonZeroExitCode`.

**Argument errors have no parameter-name suffix**: `Program.Main` is invoked with
`["--invalid-argument"]`; the exit code is 1 and standard error is exactly
`Error: Unsupported argument '--invalid-argument'`, with no `(Parameter 'args')` suffix. Tested by
`Program_Main_WithInvalidArgs_ReportsErrorWithoutParameterName`.

**A file failure is reported as an error**: `Program.Main` is invoked with a `--log` path whose
folder name is taken by an existing file; standard error holds one line that starts with
`Error: Failed to open log file` and the exit code is 1, confirming that a file failure goes
through the expected-error catch of `Main`. Tested by
`Program_Main_WithBlockedLogFolder_ReportsErrorAndReturnsOne`.

**Expected failure types are classified as expected**: `Program.IsExpectedError` is called with
an `ArgumentException`, `ArgumentNullException`, `InvalidOperationException`, `IOException`,
`FileNotFoundException`, `DirectoryNotFoundException`, `UnauthorizedAccessException`,
`FormatException`, `InvalidDataException`, `JsonException`, `XmlException`, and
`BadImageFormatException`; it returns true for each. This verifies only the classification: these
types take the expected-error catch of `Program.Main`, whose report and exit code are verified end
to end by the two scenarios above, because the generators report the other types themselves
before they reach `Main`. Tested by `Program_IsExpectedError_ExpectedFailure_ReturnsTrue`.

**A programming fault is not an expected failure**: `Program.IsExpectedError` is called with a
`NullReferenceException`; it returns false, so the failure stays on the unexpected-error path.
Tested by `Program_IsExpectedError_UnexpectedFailure_ReturnsFalse`.

**Namespace doc files read**: Verifies that a `--namespace-doc` file with a byte order mark, CRLF line endings, and
non-ASCII text, at a path with spaces, a non-ASCII letter, and `=`, is written below its namespace heading without BOM
or CR; that its first paragraph is the namespace's description in `api.md`; that an empty file counts as no text and
so does not conflict with a `NamespaceDoc` class; and that the C++ subcommand writes the text on the namespace page.
These scenarios are tested by `Program_Main_NamespaceDoc_SingleFile_WritesTextBelowNamespaceHeading`,
`Program_Main_NamespaceDoc_SummaryInIndexTable`, `Program_Main_NamespaceDocEmptyFile_NoTextAndNoConflict`, and
`Program_Main_CppNamespaceDoc_WritesNamespaceText` (skipped when clang is not available).

**Namespace doc file errors and warnings**: Verifies that a missing file and a file that is not valid UTF-8 exit with
code 1, name the namespace and the file, and write no `api.md`; that a namespace with a `NamespaceDoc` class exits 1
naming it; that a malformed or repeated value exits 1; that the `vhdl` subcommand rejects the option; and that a
namespace without a page writes `Warning APIMARK002` and exits zero. These scenarios are tested by
`Program_Main_NamespaceDocMissingOrInvalidFile_ReturnsNonZeroNamingNamespaceAndFile`,
`Program_Main_NamespaceDoc_WithCarrier_ReturnsNonZeroNamingNamespace`,
`Program_Main_NamespaceDocMalformedOrRepeated_ReturnsNonZero`, `Program_Main_NamespaceDoc_Vhdl_ReturnsNonZero`, and
`Program_Main_NamespaceDoc_UnknownNamespace_WarnsApimark002ExitsZero`.
