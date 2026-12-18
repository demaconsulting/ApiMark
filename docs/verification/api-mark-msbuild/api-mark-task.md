## ApiMarkTask

### Verification Approach

`ApiMarkTask` is the MSBuild task that spawns the `ApiMark.Tool` child process with
language-appropriate arguments. Verification uses unit and integration tests in
`test/ApiMark.MSBuild.Tests/` that directly instantiate `ApiMarkTask` and set properties on
the task object, asserting that the correct child-process arguments are constructed and that
skip conditions are honored. End-to-end NuGet package integration tests in
`test/ApiMark.MSBuild.PackageTests/` verify the complete build path using real `.nupkg` and
fixture project files.

### Test Environment

Unit tests (`test/ApiMark.MSBuild.Tests/`) require the .NET SDK and a pre-built
`ApiMark.Tool.dll`; no fixture MSBuild project files, external service, network dependency,
or elevated permission is required, and the integration test requires a writable output
directory for generated Markdown. Package integration tests
(`test/ApiMark.MSBuild.PackageTests/`) additionally require the pre-built
`DemaConsulting.ApiMark.MSBuild` `.nupkg`, a `.vcxproj` fixture project, Windows with
MSBuild and VC++ tools installed; those tests skip gracefully when the package is absent.

The link tests (`ApiMarkTask_Execute_ItemsWithSamePageListInFolderAndLinkToIt_LogsErrorAndRunsNothing`,
`ApiMarkTask_Execute_SameNameInDifferentFoldersBelowLink_RunsEach`,
`ApiMarkTask_Execute_SameNameBelowLinkAndBelowItsTarget_RunsEach`,
`ApiMarkTask_Execute_SamePageListBelowLinkAndItsTargetWithMissingTail_LogsErrorAndRunsNothing`,
`ApiMarkTask_GetPhysicalFolder_LinkWithMissingTail_ResolvesLinkAndKeepsTail`,
`ApiMarkTask_GetFinalPathOnWindows_LinkWithMissingTail_ResolvesLinkAndKeepsTail` and
`ApiMarkTask_Execute_SamePageListInFolderAndLinkThroughShortName_LogsErrorAndRunsNothing`) create a symbolic link to
a temporary folder. On Windows without the symbolic link privilege they create a junction instead, and they are
skipped when neither can be created. The tests that run on every platform are traced to the Windows, Ubuntu and
macOS runs: Windows, where the task resolves paths with `GetFinalPathOnWindows` (and the GitHub runner's temporary
folder `C:\Users\RUNNER~1\...` holds a short 8.3 name), Linux, where it walks the path with `ResolveLinkTarget`, and
macOS, whose temporary folder below `/var` is itself reached through the link `/var` → `/private/var`.
`ApiMarkTask_GetFinalPathOnWindows_LinkWithMissingTail_ResolvesLinkAndKeepsTail` calls the Windows resolver
directly and `ApiMarkTask_Execute_SamePageListInFolderAndLinkThroughShortName_LogsErrorAndRunsNothing` writes both
folders through the short 8.3 form of the test folder path (from Win32 `GetShortPathNameW`); both are skipped off
Windows, the latter also when no part of that path has an 8.3 name, and they are traced to the Windows run. The task
uses the same Windows resolver under .NET and .NET Framework (Visual Studio `MSBuild.exe`); the package tests that
run the task on .NET Framework (`msbuild.exe` with the `.vcxproj` fixture) use no `ApiMarkOutput` items, so the
resolver is covered by these unit tests, which run on .NET.

### Acceptance Criteria

- All `ApiMarkTask` integration tests pass with zero failures.
- For the `dotnet` language, each non-empty `ApiMarkExternalLinks` entry is forwarded as its own
  `--external-link` argument, a packaged build forwards the property to the tool, and nothing is emitted when
  unset.
- `--visibility` is omitted when `ApiMarkVisibility` is unset, and a packaged build with it unset applies the
  tool's default.
- The task resolves the language from `ApiMarkLanguage` or infers it from the project
  extension (`.vcxproj` → `cpp`, otherwise → `dotnet`).
- For the `dotnet` language, the spawned command includes `--assembly` and `--xml-doc`
  arguments from `ApiMarkAssemblyPath` and `ApiMarkXmlDocPath`.
- For the `cpp` language, the spawned command includes `--includes` arguments from
  `ApiMarkIncludePaths`.
- `ApiMarkOutputDir` is forwarded as `--output` in all cases.
- `ApiMarkVisibility` is forwarded as `--visibility` when set.
- `ApiMarkIncludeObsolete` is forwarded as `--include-obsolete` when true.
- A non-empty `ApiMarkTitle` is forwarded as `--title`, and `ApiMarkNoTitle` and `ApiMarkCompactMembers` are
  forwarded as the valueless `--no-title` and `--compact-members` flags when true; a packaged single-file build
  shows each property changing the generated headings.
- `ApiMarkKeepStalePages` is forwarded as the valueless `--keep-stale-pages` flag when true and not by
  default; a packaged build with it keeps the pages of a renamed type.
- Each `ApiMarkOutput` item passes `--manifest-key` with a key derived from its name only, which always follows
  the tool's key rule and lower-cases only ASCII letters (non-ASCII letters become `-`); the single-invocation path
  passes no key; two items that would share a page list in one folder fail the build with an error before any
  process runs, also when one names the folder relative to the project directory and the other absolute, or when a
  symbolic link, junction, or other alias (on Windows a short 8.3 name) makes the two paths one folder, also when the
  rest of the path does not exist yet,
  while items of the same name in different folders run, also when one is reached through a link to the other's
  parent; folders that differ only in case are one folder on Windows and macOS and two folders elsewhere.
- For the `dotnet` language, `ApiMarkExclude` is split on `;` and each non-empty
  trimmed entry is forwarded as a separate `--exclude` argument.
- For the `dotnet` language, `ApiMarkReferencePaths` is split on `;` and each
  non-empty entry is forwarded as a separate `--reference-paths` argument; the
  flag is omitted entirely when the property is null or empty.
- When `ApiMarkReferencePaths` is non-empty, the `--reference-paths` pairs actually
  passed to the child process are substituted with a single `@<file>` response-file
  argument (one `--reference-paths` line and one path line per pair, written to a
  temporary file); the response file is deleted once the child process completes,
  whether it succeeded or failed. `BuildArguments`/`BuildArgumentsForOutput` still
  return the full, untransformed logical argument list. When `ApiMarkReferencePaths`
  is empty/unset, no response file is created and the fast path is unaffected.
- The response-file substitution walks the argument list positionally as an
  option/value token sequence rather than scanning for the literal string
  `--reference-paths`, so a caller-supplied value that happens to equal
  `--reference-paths` verbatim (e.g. an unusual `ApiMarkLibraryDescription`) is
  never misinterpreted as the flag itself.
- For .NET projects, when `ApiMarkReferencePaths` is not explicitly set, the `.targets` file
  automatically populates it from the resolved `@(ReferencePath)` items; a non-empty
  explicitly set value is never overridden. Because MSBuild cannot distinguish an unset
  property from one explicitly set to an empty value outside a target, setting
  `ApiMarkDisableReferencePathsHarvest=true` is the dedicated opt-out that suppresses
  auto-harvest even when `ApiMarkReferencePaths` is empty.
- For the `dotnet` language, `ApiMarkEnforceDocs` is forwarded as `--enforce-docs` and
  `ApiMarkEnforceDocsSeverity` is forwarded as `--enforce-docs-severity`, each omitted
  independently when its corresponding property is not set.
- For the `cpp` language, `ApiMarkEnforceDocs` is forwarded as `--enforce-docs` and
  `ApiMarkEnforceDocsSeverity` is forwarded as `--enforce-docs-severity` using the same
  independent-omission rule as `dotnet`, since cpp documentation-coverage enforcement
  uses the identical MSBuild properties and CLI flags.
- The `.targets` file binds `$(ApiMarkEnforceDocs)` and `$(ApiMarkEnforceDocsSeverity)`
  into the `ApiMarkTask` invocation alongside every other scalar MSBuild property, so
  real NuGet package consumers (not just direct task unit tests) can reach cpp and
  dotnet enforcement.
- `DisableApiMark` suppresses tool invocation and returns true with no side effects.
- A non-zero exit code from the spawned tool causes Execute to return false and log a
  MSBuild error.
- When `dotnet` cannot be located via `DOTNET_HOST_PATH` or `PATH`, Execute returns false
  and logs an MSBuild error.
- The spawned tool's standard output is forwarded to the MSBuild build log as informational
  messages.
- The spawned tool's standard error output is forwarded to the MSBuild build log as error
  messages.
- For C++ builds, `ApiMarkLibraryName` is forwarded as `--library-name` when set.
- For .NET and C++ builds, `ApiMarkLibraryDescription` is forwarded as
  `--library-description` when set.
- For C++ builds, `ApiMarkClangPath` is forwarded as `--clang-path` when set.
- For C++ builds, `ApiMarkClangTimeoutMs` is forwarded as `--clang-timeout-ms` when set.
- For C++ builds, each non-empty, trimmed `;`-separated entry of `ApiMarkClangArgs` is forwarded as its own
  `--clang-arg` argument in order, leading `-` kept; nothing is emitted when the property is unset.
- For C++ builds, `ApiMarkDefines` semicolons are converted to commas and forwarded as
  `--defines`.
- For C++ builds, `ApiMarkCppStandard` is forwarded as `--cpp-standard` when set.
- For C++ builds, each semicolon-delimited entry in `ApiMarkApiHeaders` is forwarded as its own
  `--api-headers` flag in order, with `!`-prefixed exclusion patterns passed verbatim.
- When `ApiMarkIncludePaths` is not set for a C++ project, the task returns true immediately
  with no side effects.
- When `ApiMarkXmlDocPath` is not set for a .NET project, the task returns true immediately
  with no side effects.
- When `ApiMarkOutputs` is non-empty, the task spawns one child process per item in the
  `ApiMarkOutput` item group, passing per-item metadata overrides for `OutputDir`, `Format`,
  and `Visibility`.

### Test Scenarios

**Clang arguments forwarded in order**: Verifies that `ApiMarkClangArgs = "--target=arm-none-eabi; -Wall;;"`
produces exactly `--clang-arg --target=arm-none-eabi --clang-arg -Wall` in that order, and that no `--clang-arg` is
emitted when the property is unset. Tested by `ApiMarkTask_Cpp_ClangArgs_ForwardedAsRepeatableFlagsInOrder` and
`ApiMarkTask_Cpp_ClangArgsNotSet_OmitsClangArgFlag`. The `.targets` wiring of the property is verified at the
ApiMarkMsbuild level by `ApiMarkMsbuild_NuGetPackage_CppVcxprojProject_ClangArgs_ReachClang`.

**Language inferred as cpp for vcxproj project**: Verifies that when no `ApiMarkLanguage`
is set and the project is a `.vcxproj`, the task spawns the tool with the `cpp` subcommand.
This scenario is tested by `ApiMarkTask_Language_InferredAsCpp_ForVcxproj`.

**Language inferred as dotnet for csproj project**: Verifies that when no `ApiMarkLanguage`
is set and the project is a `.csproj`, the task spawns the tool with the `dotnet` subcommand.
This scenario is tested by `ApiMarkTask_Language_InferredAsDotNet_ForCsproj`.

**DotNet tool invocation passes assembly and xml-doc paths**: Verifies that the assembly
path from `ApiMarkAssemblyPath` and the XML doc path from `ApiMarkXmlDocPath` appear as
`--assembly` and `--xml-doc` arguments in the spawned command. This scenario is tested by
`ApiMarkTask_DotNet_SpawnsToolWithCorrectAssemblyAndXmlDocArguments`.

**Cpp tool invocation passes include paths**: Verifies that each semicolon-delimited entry in
`ApiMarkIncludePaths` is forwarded as its own `--includes` flag to the spawned `cpp`
subcommand; the joined string is never passed directly. This scenario is tested by
`ApiMarkTask_Cpp_SpawnsToolWithCorrectIncludePathArguments`.

**Output directory is forwarded as --output**: Verifies that the `ApiMarkOutputDir` value
is passed to the tool as the `--output` argument without modification. This scenario is
tested by `ApiMarkTask_OutputDir_ForwardedToToolAsOutputArgument`.

**Visibility is forwarded as --visibility**: Verifies that the `ApiMarkVisibility` value
is passed to the tool as the `--visibility` argument. This scenario is tested by
`ApiMarkTask_Visibility_ForwardedToToolAsVisibilityArgument`.

**DisableApiMark skips tool invocation**: Verifies that when `DisableApiMark` is true, the
task returns true immediately without spawning any process or producing any output. This
scenario is tested by `ApiMarkTask_DisableApiMark_True_SkipsToolInvocation`.

**C++ library name is forwarded as --library-name**: Verifies that the `ApiMarkLibraryName`
property is passed to the spawned tool as the `--library-name` argument for C++ builds.
This scenario is tested by `ApiMarkTask_Cpp_LibraryName_ForwardedToTool`.

**Library description is forwarded as --library-description for .NET and C++**: Verifies
that the `ApiMarkLibraryDescription` property is passed to the spawned tool as the
`--library-description` argument for both `dotnet` and `cpp` builds. These scenarios are
tested by `ApiMarkTask_Cpp_LibraryDescription_ForwardedToTool` and
`ApiMarkTask_DotNet_LibraryDescription_ForwardedToTool`.

**C++ clang path is forwarded as --clang-path**: Verifies that the `ApiMarkClangPath` property
is passed to the spawned tool as the `--clang-path` argument for C++ builds when set. This
scenario is tested by `ApiMarkTask_Cpp_ClangPath_ForwardedToTool`.

**C++ clang timeout is forwarded as --clang-timeout-ms**: Verifies that the
`ApiMarkClangTimeoutMs` property is passed to the spawned tool as the `--clang-timeout-ms`
argument for C++ builds when set. This scenario is tested by
`ApiMarkTask_Cpp_ClangTimeoutMs_ForwardedToTool`.

**C++ defines semicolons are converted to commas**: Verifies that semicolons in the
`ApiMarkDefines` property are converted to commas before being forwarded as the `--defines`
argument for C++ builds, because MSBuild uses semicolons as its list separator but the tool
expects commas. This scenario is tested by
`ApiMarkTask_Cpp_Defines_SemicolonsConvertedToCommas`.

**C++ standard is forwarded as --cpp-standard**: Verifies that the `ApiMarkCppStandard`
property is passed to the spawned tool as the `--cpp-standard` argument for C++ builds.
This scenario is tested by `ApiMarkTask_Cpp_CppStandard_ForwardedToTool`.

**C++ api-headers patterns are forwarded as individual flags**: Verifies that each
semicolon-delimited entry in `ApiMarkApiHeaders` is emitted as its own `--api-headers` flag in
order, and that `!`-prefixed exclusion patterns are forwarded verbatim so the tool can apply
last-match-wins gitignore semantics. This scenario is tested by
`ApiMarkTask_Cpp_ApiHeaders_ForwardedAsIndividualFlags`.

**Empty include paths skips execution for C++ project**: Verifies that when
`ApiMarkIncludePaths` is not set for a C++ project, the task returns true immediately without
spawning any process, providing graceful skip behavior parallel to the dotnet XmlDocPath
behavior. This scenario is tested by `ApiMarkTask_Cpp_EmptyIncludePaths_SkipsExecution`.

**Empty XmlDocPath skips execution for .NET project**: Verifies that when `ApiMarkXmlDocPath`
is not set for a .NET project, the task returns true immediately without spawning any process,
providing graceful skip behavior for projects that do not generate XML documentation. This
scenario is tested by `ApiMarkTask_DotNet_EmptyXmlDocPath_SkipsExecution`.

**ReferencePaths are forwarded as individual --reference-paths flags**: Verifies that
each semicolon-delimited entry in `ApiMarkReferencePaths` is forwarded as its own
`--reference-paths` flag to the spawned `dotnet` subcommand, enabling cross-assembly
`<inheritdoc/>` resolution. This scenario is tested by
`ApiMarkTask_DotNet_SpawnsToolWithCorrectReferencePathArguments`.

**ReferencePaths flag omitted when not set**: Verifies that the `--reference-paths`
flag is omitted entirely from the spawned command when `ApiMarkReferencePaths` is
null or empty, preserving existing build behavior for projects that do not opt in
to cross-assembly `<inheritdoc/>` resolution. This scenario is tested by
`ApiMarkTask_DotNet_OmitsReferencePathsFlag_WhenNotSet`.

**Small ReferencePaths list still succeeds via response file**: Regression test
confirming that a normal/small `ApiMarkReferencePaths` list still results in a
successful invocation, with the actually-observed arguments (via the overridden
`RunToolProcess`) containing exactly one `@`-prefixed response-file token in
place of the individual `--reference-paths` pairs, and the response file deleted
after the process completes. This scenario is tested by
`ApiMarkTask_Execute_SmallReferencePathsList_StillSucceedsViaResponseFile`.

**ReferencePaths response file has expected content**: Verifies that when
`ApiMarkReferencePaths` is set, the arguments observed by `RunToolProcess`
contain exactly one `@`-prefixed token and no individual `--reference-paths`
entries, and that the referenced response file (captured before deletion)
contains the expected `--reference-paths`/path line pairs. This scenario is
tested by `ApiMarkTask_Execute_WithReferencePaths_WritesResponseFileWithExpectedContent`.

**No response file created when ReferencePaths is empty**: Verifies that when
`ApiMarkReferencePaths` is empty/unset, no `@`-prefixed token appears in the
observed arguments, regression-proving the empty-case fast path is unaffected by
the response-file feature. This scenario is tested by
`ApiMarkTask_Execute_WithoutReferencePaths_NoResponseFileCreated`.

**A caller-supplied value equal to the flag literal is not misinterpreted as the flag**:
Regression test for the `cpp` language (which has no `ApiMarkReferencePaths` support at
all) where `ApiMarkLibraryDescription` is set to the literal string
`--reference-paths` and immediately followed by a genuine `--defines FOO` pair. A
naive scan for the literal flag text would misidentify the library-description
value as the flag and incorrectly consume the following `--defines` token as if it
were a reference path, corrupting the response file and the remaining argument
list. Verifies no response file is created, `--library-description` is followed
by the literal `--reference-paths` value unchanged, and `--defines`/`FOO` survive
intact and in their original relative order. This scenario is tested by
`ApiMarkTask_Execute_LibraryDescriptionEqualsReferencePathsLiteral_NotMisinterpretedAsFlag`.

**ReferencePaths auto-populated from resolved @(ReferencePath) items**: End-to-end package
integration test that verifies `ApiMarkReferencePaths` is correctly defaulted from the
resolved `@(ReferencePath)` items (populated by `ResolveAssemblyReferences`/
`ResolveProjectReferences` for a project with a real `PackageReference`) when not
explicitly set, mirroring how `ApiMarkIncludePaths` is auto-populated from `ClCompile`
`AdditionalIncludeDirectories` for C++ builds. This scenario is tested by
`ApiMarkMsbuild_NuGetPackage_DotNetProject_AutoPopulatesReferencePathsFromResolvedReferences`.

**Explicitly set non-empty ReferencePaths is not overwritten**: End-to-end package
integration test that verifies a non-empty `ApiMarkReferencePaths` value set explicitly
via a project property is honored and not silently replaced by the `.targets` file's
auto-harvested `@(ReferencePath)` list. This scenario is tested by
`ApiMarkMsbuild_NuGetPackage_DotNetProject_ExplicitReferencePaths_NotOverwritten`.

**Disabling auto-harvest suppresses ReferencePaths even when empty**: End-to-end package
integration test that verifies `ApiMarkDisableReferencePathsHarvest=true` suppresses the
`.targets` file's auto-harvest, leaving `ApiMarkReferencePaths` empty. An explicit empty
value alone cannot signal this because MSBuild cannot distinguish it from a property that
was never set outside a target; `ApiMarkDisableReferencePathsHarvest` is the real opt-out
mechanism. This scenario is tested by
`ApiMarkMsbuild_NuGetPackage_DotNetProject_DisableReferencePathsHarvest_SuppressesAutoHarvest`.

**IncludeObsolete flag is forwarded**: Verifies that when `ApiMarkIncludeObsolete` is set to
`true`, the `--include-obsolete` flag is added to the spawned tool command. This scenario is
tested by `ApiMarkTask_IncludeObsolete_True_ForwardsIncludeObsoleteFlag`.

**DotNet project executes tool and generates documentation**: End-to-end integration test that
exercises the complete .NET documentation generation path — locates the bundled `ApiMark.Tool.dll`,
spawns it against a real fixture assembly, and verifies that `api.md` is produced in the output
directory. This scenario is tested by `ApiMarkTask_Execute_WithDotNetProject_GeneratesDocumentation`.

**C++ project generates documentation via spawned tool**: End-to-end package integration test
that verifies a C++ project referencing the `DemaConsulting.ApiMark.MSBuild` NuGet package
generates documentation when a `.vcxproj` build is invoked. Full C++ NuGet package
integration is verified by the package test (in `test/ApiMark.MSBuild.PackageTests/`);
unit-level CppGenerator invocation test is a known gap. This scenario is tested by
`ApiMarkMsbuild_NuGetPackage_CppVcxprojProject_AutoDocumentsOnBuild` (Windows-only).

**C++ include paths auto-populated from AdditionalIncludeDirectories**: End-to-end package
integration test that verifies `ApiMarkIncludePaths` is correctly defaulted from `ClCompile`
`AdditionalIncludeDirectories` metadata when not explicitly set in the project file. The
`.vcxproj` fixture uses only `ItemDefinitionGroup/ClCompile/AdditionalIncludeDirectories`
with no explicit `$(ApiMarkIncludePaths)` property, and documentation is still generated
successfully. This scenario is tested by
`ApiMarkMsbuild_NuGetPackage_CppVcxprojProject_AutoDocumentsOnBuild`.

**Format is forwarded as --format**: Verifies that the `ApiMarkFormat` value is passed to
the tool as the `--format` argument when set. This scenario is tested by
`ApiMarkTask_Format_ForwardedToToolAsFormatArgument`.

**Format is not forwarded when not set**: Verifies that the `--format` flag is omitted from
the spawned command when `ApiMarkFormat` is null or empty. This scenario is tested by
`ApiMarkTask_Format_NotForwarded_WhenNotSet`.

**BuildArgumentsForOutput overrides scalar properties from item metadata**: Verifies that
`BuildArgumentsForOutput` overrides the `OutputDir`, `Visibility`, and `Format` scalar
properties with values taken from the supplied output item's metadata, so per-output
overrides are applied correctly. This scenario is tested by
`ApiMarkTask_BuildArgumentsForOutput_OverridesScalarPropertiesFromMetadata`.

**BuildArgumentsForOutput restores scalar properties after call**: Verifies that the scalar
properties (`OutputDir`, `Visibility`, `Format`) are restored to their original values after
`BuildArgumentsForOutput` returns, so subsequent calls still use the original property
values. This scenario is tested by
`ApiMarkTask_BuildArgumentsForOutput_RestoresScalarPropertiesAfterCall`.

**Non-zero tool exit returns false and logs error**: Verifies that when the spawned tool
process exits with a non-zero exit code, `Execute` returns false and a MSBuild error is
logged. This scenario is tested by
`ApiMarkTask_Execute_ToolExitsNonZero_ReturnsFalseAndLogsError`.

**dotnet executable not resolved returns false and logs error**: Verifies that when neither
`DOTNET_HOST_PATH` nor `PATH` provides a valid `dotnet` executable, `Execute` returns false
and logs an MSBuild error identifying the problem, allowing the build failure to be diagnosed
quickly. This scenario is tested by
`ApiMarkTask_Execute_DotNetExeNotResolved_ReturnsFalseAndLogsError`.

**Stdout from spawned tool forwarded as informational messages**: Verifies that standard
output written by the spawned `ApiMark.Tool` child process is routed to the MSBuild build log
as informational messages, making generation progress visible in the IDE output window and CI
logs. This scenario is tested by `ApiMarkTask_Execute_WithDotNetProject_GeneratesDocumentation`.

**Undocumented findings elevated to a warning at the default severity**: Verifies that
`LogToolOutputLine` routes a stdout line beginning with the `[Undocumented]` finding prefix
to a real MSBuild warning (not merely an informational message) when `ApiMarkEnforceDocs` is
set and `ApiMarkEnforceDocsSeverity` is left at its default/unset value, so Warning-severity
documentation-coverage findings are visible at normal build verbosity and counted in the
build's warning summary. This scenario is tested by
`ApiMarkTask_LogToolOutputLine_UndocumentedLineWithDefaultSeverity_LogsWarning`.

**Undocumented findings elevated to an error at Error severity**: Verifies that
`LogToolOutputLine` routes a stdout line beginning with the `[Undocumented]` finding prefix
to a real MSBuild error when `ApiMarkEnforceDocsSeverity` is `"Error"` (case-insensitive).
This scenario is tested by
`ApiMarkTask_LogToolOutputLine_UndocumentedLineWithErrorSeverity_LogsError`.

**Non-finding stdout lines remain informational messages**: Verifies that `LogToolOutputLine`
leaves a non-finding line (e.g. the documentation-coverage summary line) as a normal
informational message even when enforcement is enabled, so only genuine per-item findings are
elevated. This scenario is tested by `ApiMarkTask_LogToolOutputLine_NonFindingLine_LogsAsMessage`.

**Undocumented findings not elevated when enforcement is disabled**: Verifies that
`LogToolOutputLine` never elevates an `[Undocumented]` line when `ApiMarkEnforceDocs` is not
set, matching the fact that ApiMark.Tool only emits such lines when documentation-coverage
enforcement is enabled in the first place. This scenario is tested by
`ApiMarkTask_LogToolOutputLine_EnforceDocsNotSet_LogsAsMessage`.

**Stderr from spawned tool forwarded as MSBuild errors**: Verifies that standard error output
written by the spawned tool is routed to the MSBuild build log as error messages, so
diagnostic information is surfaced in the IDE error list and CI failure summary. This scenario
is tested by `ApiMarkTask_Execute_ToolWritesToStderr_ForwardsToMsBuildErrors`.

**Multiple outputs run tool once per output item**: Verifies that when `ApiMarkOutputs` is
non-empty, `Execute` delegates to `ExecuteAllOutputs` and calls `RunToolProcess` exactly once
per item in the `ApiMarkOutput` item group, using per-item metadata to override scalar
properties for each invocation. This scenario is tested by
`ApiMarkTask_Execute_WithMultipleOutputs_RunsToolForEachOutput`.

**DotNet tool invocation forwards enforce-docs arguments**: Verifies that when both
`ApiMarkEnforceDocs` and `ApiMarkEnforceDocsSeverity` are set, the spawned `dotnet`
subcommand includes `--enforce-docs <value>` and `--enforce-docs-severity <value>`
arguments matching the configured properties. This scenario is tested by
`ApiMarkTask_DotNet_SpawnsToolWithEnforceDocsArguments`.

**DotNet tool invocation omits enforce-docs arguments when properties are unset**:
Verifies that when neither `ApiMarkEnforceDocs` nor `ApiMarkEnforceDocsSeverity` is
set, the spawned `dotnet` command contains neither `--enforce-docs` nor
`--enforce-docs-severity`, preserving existing build behavior for projects that do
not opt in to this feature. This scenario is tested by
`ApiMarkTask_DotNet_WithoutEnforceDocsProperties_OmitsEnforceDocsArguments`.

**DotNet tool invocation omits severity argument when only enforce-docs is set**:
Verifies that when `ApiMarkEnforceDocs` is set but `ApiMarkEnforceDocsSeverity` is
not, the spawned command includes `--enforce-docs` but omits
`--enforce-docs-severity` entirely, relying on the tool's own default of `Warning`.
This scenario is tested by `ApiMarkTask_DotNet_WithEnforceDocsOnly_OmitsSeverityArgument`.

**Cpp tool invocation forwards enforce-docs arguments**: Verifies that when both
`ApiMarkEnforceDocs` and `ApiMarkEnforceDocsSeverity` are set on a `cpp`-language task
invocation, the spawned command includes `--enforce-docs <value>` and
`--enforce-docs-severity <value>` arguments matching the configured properties,
confirming that documentation-coverage enforcement forwarding is supported for cpp,
not just dotnet. This scenario is tested by
`ApiMarkTask_Cpp_WithEnforceDocsProperties_ForwardsEnforceDocsArguments`.

**Cpp tool invocation omits enforce-docs arguments when properties are unset**:
Verifies that when neither `ApiMarkEnforceDocs` nor `ApiMarkEnforceDocsSeverity` is set
on a `cpp`-language task invocation, the spawned command contains neither
`--enforce-docs` nor `--enforce-docs-severity`, preserving existing build behavior for
cpp projects that do not opt in to this feature. This scenario is tested by
`ApiMarkTask_Cpp_WithoutEnforceDocsProperties_OmitsEnforceDocsArguments`.

**Cpp tool invocation omits severity argument when only enforce-docs is set**:
Verifies that when `ApiMarkEnforceDocs` is set but `ApiMarkEnforceDocsSeverity` is not,
on a `cpp`-language task invocation, the spawned command includes `--enforce-docs` but
omits `--enforce-docs-severity` entirely, relying on the tool's own default of
`Warning`. This scenario is tested by
`ApiMarkTask_Cpp_WithEnforceDocsOnly_OmitsSeverityArgument`.

**MSBuild package wiring forwards enforce-docs to a real dotnet build**: End-to-end
package integration test that builds a fixture `.csproj` referencing the packaged
`DemaConsulting.ApiMark.MSBuild` NuGet package with `-p:ApiMarkEnforceDocs=Public
-p:ApiMarkEnforceDocsSeverity=Error` against a fixture containing an intentionally
undocumented public member, and asserts that the real `dotnet build` invocation fails
— proving the `.targets` file actually binds these two MSBuild properties into the
task invocation, which the task-level unit tests above cannot verify because they
construct `ApiMarkTask` directly rather than going through the `.targets` import. This
scenario is tested by
`ApiMarkMsbuild_NuGetPackage_DotNetProject_EnforceDocs_FailsBuildOnUndocumentedApi`.

**External links are forwarded one flag per entry**: Arrange a dotnet task with
`ApiMarkExternalLinks` set to `Lib.One=../One/api;Lib.Two=https://example.com/two/api` and a
second task with the property unset. Act: call
`BuildArguments("dotnet")` on both. Expected: the first yields two `--external-link` flags in order,
each followed by its entry; the second yields none. Tested by
`ApiMarkTask_DotNet_ExternalLinks_EmitsOneFlagPerEntry`. Because `;` is the list separator, a value
containing `;` cannot be expressed (documented limitation; not tested).

**Evaluated `$(PackageVersion)` passes through**: Arrange a task whose `ApiMarkExternalLinks` holds an
already-evaluated URL containing `1.2.3-beta.4+build.5`. Act: call `BuildArguments("dotnet")`. Expected: the
`--external-link` value equals the input exactly. Tested by
`ApiMarkTask_DotNet_ExternalLinks_EvaluatedPackageVersionPassesThroughUnchanged`.

**`{version}` token precedence**: Arrange tasks whose `ApiMarkExternalLinks` contains `{version}` with
combinations of `ApiMarkLinkVersion`, `ApiMarkPackageVersion`, and `ApiMarkProjectVersion` (explicit wins, then
package, then project, blank values skipped). Act: call `BuildArguments("dotnet")`. Expected: the token is
replaced by the first non-empty value, and left unchanged when none is set. Tested by
`ApiMarkTask_DotNet_ExternalLinks_VersionToken_UsesPackageVersionThenVersion` and
`ApiMarkTask_DotNet_ExternalLinks_VersionToken_NeitherSet_LeavesTokenUnchanged`.

**Version mismatch warning**: Arrange a task with external links and differing `PackageVersion` and `Version`,
and variants where they match, one is unset, or no links are configured. Act: call
`LogVersionMismatchWarning()`. Expected: exactly one warning naming both versions in the mismatch case and
no warning otherwise, including when an explicit `ApiMarkLinkVersion` override is set. Tested by
`ApiMarkTask_LogVersionMismatchWarning_BothSetAndDifferent_LogsWarning`,
`ApiMarkTask_LogVersionMismatchWarning_LinkVersionOverride_LogsNothing` and
`ApiMarkTask_LogVersionMismatchWarning_NoMismatch_LogsNothing`. The packaged-build scenario below shows the
warning reaching the build log end to end.

**Packaged build forwards the version properties**: End-to-end package integration test. Arrange the
`SampleLibWithReference` fixture (`Version` `1.0.0`) with `ApiMarkExternalLinks` mapping `ReferencedLib` to a URL
containing `{version}`. Act: build it with `PackageVersion=2.0.0`, then again with `ApiMarkLinkVersion=3.0.0`.
Expected: the first output links into the `2.0.0` URL and the build log has the mismatch warning naming `2.0.0`
and `1.0.0`; the second output links into the `3.0.0` URL with no warning. Tested by
`ApiMarkMsbuild_NuGetPackage_DotNetProject_VersionProperties_ExpandVersionTokenAndWarnOnMismatch`.

**Packaged build forwards ApiMarkExternalLinks**: End-to-end package integration test. Arrange the
`SampleLibWithReference` fixture, whose `Describable` type derives from `ReferencedLib.ReferencedClass`. Act: build
it with `ApiMarkExternalLinks` mapping `ReferencedLib` to a fixed base URL. Expected: the build succeeds and the
generated Markdown links into that base URL. Tested by
`ApiMarkMsbuild_NuGetPackage_DotNetProject_ExternalLinks_LinksReferencedTypesToMappedDocs`.

**Unset visibility is not forwarded**: Arrange a dotnet task with `ApiMarkVisibility` unset. Act:
`BuildArguments("dotnet")`. Expected: no `--visibility` argument, so the tool's per-language default
applies. Tested by `ApiMarkTask_VisibilityUnset_OmitsVisibilityArgument`.

**Packaged build does not force a visibility default**: End-to-end package integration test. Arrange the
`SampleLib` fixture, which declares the protected `ProtectedSentinelValue` property. Act: build it with
`ApiMarkVisibility` unset, then again with `ApiMarkVisibility=Public`. Expected: the first output documents the
protected member (the tool's `PublicAndProtected` default applied, so the targets file forced no value) and the
second omits it (the set value is still forwarded). Tested by
`ApiMarkMsbuild_NuGetPackage_DotNetProject_Visibility_UnsetKeepsToolDefaultAndSetValueIsForwarded`.

**Title is forwarded**: Verifies, for the dotnet and cpp argument lists, that a non-empty
`ApiMarkTitle` is passed as the value after `--title`, that a title starting with `@` is
escaped as `@@`, and that an empty title passes no `--title`. Tested by
`ApiMarkTask_Title_Set_ForwardsTitleOption`.

**No-title flag is forwarded**: Verifies that `ApiMarkNoTitle=true` adds `--no-title` exactly
once and that the default adds nothing. Tested by `ApiMarkTask_NoTitle_True_ForwardsNoTitleFlag`.

**Packaged build forwards the title properties**: End-to-end package integration test. Arrange the
`SampleLib` fixture. Act: build single-file output with `ApiMarkTitle` set to a distinctive title, then again
with `ApiMarkNoTitle=true`. Expected: the first `api.md` opens with that title as its level-1 heading, keeps the
`SampleLib` namespace at level 2, and has no default `API Reference` heading; the second opens with the
`SampleLib` namespace at level 1 and the `SampleClass` type at level 2, with no `API Reference` heading. Tested
by `ApiMarkMsbuild_NuGetPackage_DotNetProject_TitleProperties_SetOrLeaveOutTopHeading`.

**Packaged build forwards ApiMarkCompactMembers**: End-to-end package integration test. Arrange the `SampleLib`
fixture. Act: build single-file output with `ApiMarkCompactMembers=true`. Expected: the build succeeds, the
`SampleClass` type is still a level-3 heading, no heading is deeper than level 3, and the `Name` property is
written as an anchored bold entry (`<a id="..."></a>**Name**`). Tested by
`ApiMarkMsbuild_NuGetPackage_DotNetProject_CompactMembers_WritesMembersAsAnchoredEntries`.

**Valueless flags survive the response-file rewrite**: Arrange a hand-ordered argument list in which `--no-title`,
`--compact-members`, and `--keep-stale-pages` each stand directly before a `--reference-paths` pair. Act: call
`PrepareArgumentsForProcess`. Expected: the response file holds all three reference-path pairs and the returned
arguments are the subcommand, `--no-title`, `--compact-members`, `--keep-stale-pages`, and the `@` response-file
argument. A flag missing from `ZeroArgFlags` would take `--reference-paths` as its value and keep a pair out of the
response file, so the scenario detects it. Tested by
`ApiMarkTask_PrepareArgumentsForProcess_ValuelessFlagsBeforeReferencePaths_StayOnCommandLine`.

**Compact-members flag is forwarded**: Verifies that `ApiMarkCompactMembers=true` adds
`--compact-members` exactly once and that the default adds nothing. Tested by
`ApiMarkTask_CompactMembers_True_ForwardsCompactMembersFlag`.

**Keep-stale-pages flag is forwarded**: Verifies that `ApiMarkKeepStalePages` is `false` by default and adds
nothing then, and that `true` adds `--keep-stale-pages` exactly once. Tested by
`ApiMarkTask_KeepStalePages_True_ForwardsKeepStalePagesFlag`.

**Packaged build forwards ApiMarkKeepStalePages**: End-to-end package integration test. Arrange the `SampleLib`
fixture, build it, and rename `SampleClass` to `RenamedClass`. Act: build again with
`ApiMarkKeepStalePages=true`. Expected: the build succeeds and the pages of `SampleClass` are still there next to
those of `RenamedClass`, which happens only when the `.targets` file passed the property to the task and the task
forwarded `--keep-stale-pages`. Tested by
`ApiMarkMsbuild_NuGetPackage_DotNetProject_KeepStalePages_KeepsRemovedTypePages`.

**Manifest key is derived from the item name**: Verifies that `GetManifestKey` gives `gradual` for `gradual`,
`single-file` for `Single File`, `docs-api-v2` for `docs/api.v2`, `public_api` for `  Public_API  `, `x` for
`--x`, 64 characters for a 70-character name, and no key for an empty, white-space, or non-ASCII name, and that
every key matches `^[a-z0-9][a-z0-9_-]{0,63}$`. Non-ASCII letters, which Unicode case rules could map to ASCII,
become `-`: `a-b` for `a` U+0130 `b`, `x-` for `x` U+212A, `1` for U+212A `1`, and `pi` for U+00C4 `PI`.
Tested by `ApiMarkTask_GetManifestKey_SanitizesItemSpec`.

**Output items forward their manifest key**: Verifies that `BuildArgumentsForOutput` adds `--manifest-key
gradual-docs` for an item named `Gradual Docs`, and the same key for a second item of that name with different
`Format` and `Visibility`. Tested by `ApiMarkTask_BuildArgumentsForOutput_ForwardsManifestKeyFromItemSpec`.

**Single invocation passes no manifest key**: Verifies that `BuildArguments` without output items contains no
`--manifest-key`. Tested by `ApiMarkTask_BuildArguments_WithoutOutputItems_PassesNoManifestKey`.

**Output items that would share a page list are rejected**: Items `Docs` (with `OutputDir` set to the scalar
folder plus a trailing separator) and `docs` (falling back to `ApiMarkOutputDir`) make `Execute` return false
with one error that names both items and `.apimark-manifest-docs`, and no tool process runs. Tested by
`ApiMarkTask_Execute_ItemsWithSamePageListInSameFolder_LogsErrorAndRunsNothing`.

**Relative and absolute spellings of one folder are the same folder**: With `ProjectDirectory` set to a directory
other than the current directory, items `Docs` (`OutputDir="api"`) and `docs` (`OutputDir` set to the project
directory's `api` folder as an absolute path) make `Execute` return false with one error that names the absolute
`api` folder, `.apimark-manifest-docs`, and the advice to rename an item or use different `OutputDir` values,
and no tool process runs. Tested by
`ApiMarkTask_Execute_RelativeAndAbsoluteOutputDirOfSameFolder_LogsErrorAndRunsNothing`.

**Output items of the same name in different folders run**: Two items named `docs` with different `OutputDir` values
both run, with no error. Tested by `ApiMarkTask_Execute_ItemsWithSameNameInDifferentFolders_RunsEach`.

**A folder and a link to it are one folder**: In a temporary folder with a folder `real` and a symbolic link or
junction `alias` to it, items `Docs` (`OutputDir` = `real`) and `docs` (`OutputDir` = `alias`) make `Execute`
return false with one error that names both items, `.apimark-manifest-docs`, and "symbolic link, junction, or other
alias", and no tool process runs. Tested by
`ApiMarkTask_Execute_ItemsWithSamePageListInFolderAndLinkToIt_LogsErrorAndRunsNothing`.

**Output items of the same name in different folders below a link run**: With a link `alias` to a folder that holds
the plain folders `one` and `two`, two items named `docs` with `OutputDir` set to `alias/one` and `alias/two` both
run, with no error, because their physical folders differ. Tested by
`ApiMarkTask_Execute_SameNameInDifferentFoldersBelowLink_RunsEach`.

**Different folders below a link and below its target run**: With a link `alias` to a folder `real`, two items
named `docs` with `OutputDir` set to `alias/out1` and `real/out2` (neither exists) both run, with no error,
because their physical folders `real/out1` and `real/out2` differ; this is the macOS case of a project below `/var`
and one below `/private/var`. Tested by `ApiMarkTask_Execute_SameNameBelowLinkAndBelowItsTarget_RunsEach`.

**One folder below a link and below its target is one folder, also before it exists**: With a link `alias` to a
folder `real`, items `Docs` (`OutputDir` = `alias/new/out`) and `docs` (`OutputDir` = `real/new/out`), where `new`
does not exist, make `Execute` return false with one error that names both items, `.apimark-manifest-docs`, and
"symbolic link, junction, or other alias", and no tool process runs. Tested by
`ApiMarkTask_Execute_SamePageListBelowLinkAndItsTargetWithMissingTail_LogsErrorAndRunsNothing`.

**The physical folder follows links and keeps the missing tail**: With a link `alias` to a folder `real`,
`GetPhysicalFolder` gives `alias/new/out` and `real/new/out` both as the physical folder of `real` followed by
`new/out`, and gives a physical folder unchanged. Tested by
`ApiMarkTask_GetPhysicalFolder_LinkWithMissingTail_ResolvesLinkAndKeepsTail`.

**The Windows resolver follows links and keeps the missing tail**: On Windows, with a link `alias` to a
folder `real`, `GetFinalPathOnWindows` gives for `real` a fully qualified path that ends in `real` and has no `\\?\`
prefix, and gives `alias/new/out` and `real/new/out` both as that path followed by `new/out`. Tested by
`ApiMarkTask_GetFinalPathOnWindows_LinkWithMissingTail_ResolvesLinkAndKeepsTail`.

**A folder and a link to it written through a short 8.3 name are one folder**: On Windows, in a temporary folder
with a long name that has a short 8.3 name and holds a folder `real` and a link `alias` to it, items `Docs`
(`OutputDir` = `<short>/real`) and `docs` (`OutputDir` = `<short>/alias`) make `Execute` return false with one error
that names both items, `.apimark-manifest-docs`, and "symbolic link, junction, or other alias", and no tool process
runs; `GetPhysicalFolder` gives `<short>/real`, `<short>/alias` and `<long>/real` as one physical folder (the
task's `Path.GetFullPath` already expands the short names of existing folders, so these direct calls are the ones
that fail when a link and a plain folder resolve to different forms). Skipped when no part of the
test folder path has a short 8.3 name. Tested by
`ApiMarkTask_Execute_SamePageListInFolderAndLinkThroughShortName_LogsErrorAndRunsNothing`.

**A missing name that looks rooted stays below its folder**: `GetPhysicalFolder` of `<temp>/new/C:b`, where `new`
does not exist, gives the physical folder of `<temp>` followed by `new/C:b`: the missing names are appended as text,
so a name that looks rooted on Windows never discards the folder above it. Tested by
`ApiMarkTask_GetPhysicalFolder_MissingNameThatLooksRooted_KeepsFolderAbove`.

**Folders that differ only in case follow the platform rule**: Items `Docs` (`OutputDir` = `<temp>/API`) and
`docs` (`OutputDir` = `<temp>/api`), neither existing, make `Execute` return false with one "same folder" error
naming `.apimark-manifest-docs` and run nothing on Windows and macOS, whose file systems ignore case, and both run
with no error elsewhere. Tested by
`ApiMarkTask_Execute_SamePageListInFoldersDifferingOnlyInCase_FollowsPlatformCaseRule`.

**An invalid or overlong output folder gives no false conflict**: Two items named `docs`, one with `OutputDir` set to
a fresh temporary folder and the other to a folder next to it whose name is 300 characters long, holds `|`, or holds a
NUL character, both run, and no error is logged: a path that cannot be resolved is compared as written, so the tool
can report its own error for the bad path instead of a false conflict. Tested by
`ApiMarkTask_Execute_SameNameWithInvalidOrOverlongOutputDir_RunsEachWithoutConflictError`.

**Deferred: end-to-end Warning-severity package test**: A package-level test proving that
default (Warning) severity findings surface as MSBuild warnings is deferred. The elevation logic is
fully covered by the four `LogToolOutputLine` unit tests, and the end-to-end path requires packing
the NuGet package and building a fixture project, which the existing Error-severity package test
already exercises for property binding; adding a second full pack/build cycle would substantially
lengthen the package test run for a gap limited to a single log-method choice.
