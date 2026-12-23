# ApiMarkMsbuild

## Verification Approach

ApiMark.MSBuild is verified through unit and integration tests in `test/ApiMark.MSBuild.Tests/`
that directly instantiate `ApiMarkTask`, set properties on the task object, and assert on
language resolution, argument construction, and execution behavior. The real out-of-process tool
spawn path is exercised in the end-to-end integration test so the system is verified as shipped.
Verification evidence focuses on the correct translation of MSBuild properties into tool
arguments and on the correct handling of skip conditions and successful generation.

## Test Environment

Tests require the .NET SDK and `ApiMark.Tool.dll` built and available. The end-to-end
integration test requires a writable output directory for generated Markdown. The NuGet
package integration tests additionally require the pre-built `DemaConsulting.ApiMark.MSBuild`
`.nupkg`; those tests skip gracefully when the package is absent so local developers who
have not run `dotnet pack` are not blocked. No external service dependency or elevated
permission is required.

OS requirements: unit tests run on Windows, Linux, and macOS. NuGet package integration
tests for `.csproj` projects run cross-platform. NuGet package integration tests for
`.vcxproj` C++ projects are Windows-only (MSBuild C++ toolchain required) and are skipped
on non-Windows environments.

## Acceptance Criteria

- All ApiMark.MSBuild integration tests pass with zero failures.
- The task spawns `ApiMark.Tool` with the correct language subcommand and arguments.
- `DisableApiMark` prevents tool invocation and returns success with no side effects.
- Language inference from project extension selects `cpp` for `.vcxproj` and `dotnet` for
  `.csproj` when `ApiMarkLanguage` is not explicitly set.
- `ApiMarkOutputDir` and `ApiMarkVisibility` are forwarded correctly to the tool.
- `ApiMarkFormat` is forwarded as the `--format` argument when set; it is omitted when not set.
- For .NET and C++ projects, `ApiMarkLibraryDescription` is forwarded as
  `--library-description` when set.
- `ApiMarkLibraryDescriptionFile` makes a README, in a folder with a space and a non-ASCII letter and named
  relative to the project folder, the landing text of `api.md` with its headings demoted; the file is an
  `UpToDateCheckInput` item; an edit to only the file reaches the page on the next build; and setting both
  description properties fails the build.
- A long `ApiMarkLibraryDescription` gives MSBuild warning `APIMARK001` without failing the build, and
  `NoWarn` suppresses it.
- `ApiMarkNamespaceDocs` items, named relative to the project folder, make their Markdown files the text of their
  namespace pages; the files are `UpToDateCheckInput` items; an item for a namespace without a page gives MSBuild
  warning `APIMARK002`; an item without `Namespace` metadata fails the build.
- For C++ projects, `ApiMarkClangPath` is forwarded as `--clang-path` when set.
- For C++ projects, `ApiMarkClangTimeoutMs` is forwarded as `--clang-timeout-ms` when set.
- For C++ projects, `ApiMarkClangArgs` set on a `.vcxproj` build reaches clang through the packaged `.targets`
  file, so a declaration that exists only under a define passed in that property is documented (Windows only).
- `ApiMarkIncludeObsolete` set to `true` adds the `--include-obsolete` flag to the spawned tool
  command.
- `ApiMarkReferencePaths` is forwarded to the tool as repeated `--reference-paths` flags for .NET builds, and is
  auto-populated from `@(ReferencePath)` via the `.targets` file when not explicitly set by the project.
- When `ApiMarkXmlDocPath` is empty or unset for a .NET project, the task returns success
  immediately without invoking the tool.
- A non-zero exit code from the spawned tool causes Execute to return false and log an MSBuild error.
- When `ApiMarkPackDocs` is `true`, the generated `api/` folder is included in the
  NuGet package; when `false` or unset, the `api/` folder is not packaged.
- For a multi-targeted project, a rebuild after a type was renamed deletes the old type's pages, keeps the new
  type's pages and the user's files, and `dotnet pack --no-build` packs exactly the pages on disk, without the old
  type's pages and without the `.apimark-manifest` page list.
- `ApiMarkKeepStalePages=true` keeps the pages of a renamed type.
- Two `ApiMarkOutput` items that share one folder each have their own page list, keep each other's pages across a
  no-op rebuild, delete all pages of a renamed type between them, and `dotnet pack --no-build` packs exactly the
  pages on disk and no page list.
- The SBOM embedded in the packed package names a package for every third-party assembly the
  package ships.
- The SBOMs embedded in the packed package name no package used only to build it.
- For C++ projects, when `ApiMarkIncludePaths` is not explicitly set, the task automatically
  populates it from `AdditionalIncludeDirectories` metadata on `ClCompile` items (Windows only).
- For C++ projects, `ApiMarkLibraryName` is forwarded as `--library-name` when set.
- For C++ projects, `ApiMarkDefines` semicolons are converted to commas when forwarding as
  `--defines`.
- For C++ projects, `ApiMarkCppStandard` is forwarded as `--cpp-standard` when set.
- For C++ projects, each entry in `ApiMarkApiHeaders` is forwarded as a separate `--api-headers`
  flag in order, with `!`-prefixed exclusion patterns passed verbatim.
- When `ApiMarkIncludePaths` is empty for a C++ project, the task returns success with no
  side effects.
- When `ApiMarkOutputs` is non-empty, the task spawns one child process per item in the
  `ApiMarkOutput` item group.
- For .NET and C++ projects, `ApiMarkEnforceDocs` and `ApiMarkEnforceDocsSeverity` are forwarded
  as `--enforce-docs` and `--enforce-docs-severity` respectively when set, and are omitted when
  not set, since cpp documentation-coverage enforcement uses the same MSBuild properties as
  dotnet. VHDL has no MSBuild wiring at all today; VHDL enforcement is reachable only through the
  `ApiMark.Tool` CLI directly.

## Test Scenarios

**DotNet project generates documentation via spawned tool**: Verifies that a .NET project
referencing the `DemaConsulting.ApiMark.MSBuild` NuGet package generates documentation
automatically when `dotnet build` is invoked, confirming the full end-to-end integration
from NuGet package import through task execution to Markdown output. This scenario is tested
by `ApiMarkMsbuild_NuGetPackage_DotNetProject_AutoDocumentsOnBuild`.

**Language is inferred from project extension**: Verifies that the task correctly infers
`cpp` when built in the context of a `.vcxproj` project and `dotnet` otherwise, without
requiring explicit `ApiMarkLanguage` configuration. This scenario is tested by
`ApiMarkTask_Language_InferredAsCpp_ForVcxproj` and
`ApiMarkTask_Language_InferredAsDotNet_ForCsproj`.

**DisableApiMark prevents tool invocation**: Verifies that when `DisableApiMark` is true,
the task returns success immediately without launching any child process, confirming that
projects can opt out of generation without side effects. This scenario is tested by
`ApiMarkTask_DisableApiMark_True_SkipsToolInvocation`.

**Output directory and visibility properties are forwarded**: Verifies that the values of
`ApiMarkOutputDir` and `ApiMarkVisibility` set in the project are passed to the spawned tool
as `--output` and `--visibility` arguments respectively. These scenarios are tested by
`ApiMarkTask_OutputDir_ForwardedToToolAsOutputArgument` and
`ApiMarkTask_Visibility_ForwardedToToolAsVisibilityArgument`.

**NuGet package includes generated docs when ApiMarkPackDocs is true**: Verifies that
when `ApiMarkPackDocs=true`, `dotnet pack` bundles the generated `api/` folder into the
`.nupkg` as `api/api.md`. This scenario is tested by
`ApiMarkMsbuild_NuGetPackage_DotNetProject_PacksDocs_WhenApiMarkPackDocsTrue`.

**NuGet package excludes generated docs by default**: Verifies that when `ApiMarkPackDocs`
is not set or is `false`, `dotnet pack` does not include any `api/` content in the `.nupkg`,
confirming the opt-in default. This scenario is tested by
`ApiMarkMsbuild_NuGetPackage_DotNetProject_DoesNotPackDocs_ByDefault`.

**Multi-targeted rebuild packs only current pages**: Builds the multi-targeted `SampleLib` fixture, then builds
it again without any change and checks that exactly the same pages are still there (a no-op build deletes no current
page). It then adds a user file to the output folder, renames `SampleClass` to `RenamedClass` in the copied source,
builds again, and packs with `--no-build`. Expected: no file under the output folder names `SampleClass` (the
folders that held only its pages are removed with them), a
`RenamedClass` page exists after both target frameworks built (so no framework deleted another's pages), the user
file is unchanged, and the package has no `SampleClass` entry, no `api/.apimark-manifest` entry, and exactly the
Markdown pages that are on disk. This scenario is tested by
`ApiMarkMsbuild_NuGetPackage_DotNetProject_MultiTarget_RemovedTypePagesDeletedAndNotPacked`.

**ApiMarkKeepStalePages keeps stale pages**: Builds the `SampleLib` fixture, renames `SampleClass`, and builds
again with `ApiMarkKeepStalePages=true`; the pages of `SampleClass` are still there next to those of
`RenamedClass`. This scenario is tested by
`ApiMarkMsbuild_NuGetPackage_DotNetProject_KeepStalePages_KeepsRemovedTypePages`.

**Output items that share a folder keep each other's pages**: Adds two `ApiMarkOutput` items to the copied `SampleLib`
project: `full` (no `OutputDir`, so it falls back to `ApiMarkOutputDir`, visibility `PublicAndProtected`) runs first,
and `public` (`OutputDir` set to the same folder, visibility `Public`) runs second. After the first build, a page for
the protected `ProtectedSentinelValue` member, which only `full` writes, still exists, and the folder holds exactly the
page lists `.apimark-manifest-full` and `.apimark-manifest-public`. A no-op rebuild keeps exactly the same pages. After
a user file is added and `SampleClass` is renamed to `RenamedClass`, a rebuild leaves no file named `SampleClass` (each
item deleted its own stale pages, the second one also those the first handed over, with the folders this leaves empty),
a `RenamedClass` page for `ProtectedSentinelValue` exists, and the user file is unchanged. `dotnet pack --no-build`
packs no page list and exactly the Markdown pages on disk. This scenario is tested by
`ApiMarkMsbuild_NuGetPackage_DotNetProject_OutputItemsShareFolder_KeepEachOthersPagesAndRemoveOwnStalePages`.

**Output items that would share a page list fail the build and write nothing**: Adds the items `Docs`
(`OutputDir="api"`), `docs` (`OutputDir="$(MSBuildProjectDirectory)/api"`), and `public` (`OutputDir="public-api"`)
to the copied `SampleLib` project. `dotnet build` fails with the error that the output folder is also the folder of
another output that uses `.apimark-manifest-docs`, the shared `api` folder holds nothing, and `public-api` holds the
pages and the page list of item `public` (requirement `ApiMarkMsbuild-RejectItemsSharingPageList`). This scenario is
tested by `ApiMarkMsbuild_NuGetPackage_DotNetProject_OutputItemsWithSamePageListInOneFolder_FailBuildAndWriteNothing`.

**Only ApiMark's page lists are left out of the package**: Builds the copied `SampleLib` project with
`ApiMarkPackDocs=true`, then adds the user files `.apimark-manifest.notes.md`, `.apimark-manifest-notes.md`,
`.apimark-manifest.bak`, and `.apimark-manifest.<guid>.tmp` (the name of an old temporary page list, now an
ordinary user file), and the temporary files `.fs-0123456789ab.tmp` and `.apimark-0123456789ab.tmp` of an
interrupted page list or page write to the root of
the output folder, and user files named `owner's-notes.md`, `notes;v2.md`, `100%.md`, `$x.md`, `@x.md`, `(x).md` and
`a b.md` to the root, to a `guides` subfolder, and to a subfolder named `o'x;y (z)`. `dotnet pack --no-build`
succeeds and packs `api/api.md`, the four user files, and each special-character file exactly once in each of
the three folders, at `api/<name>`, `api/guides/<name>` and `api/o'x;y (z)/<name>` (entry names compared
unescaped), but neither the page list `api/.apimark-manifest` nor the temporary files. This
scenario is tested by
`ApiMarkMsbuild_NuGetPackage_DotNetProject_PacksUserFilesNamedLikePageLists`.

**C++ library name is forwarded to the tool**: Verifies that the `ApiMarkLibraryName` property
is passed to the spawned tool as the `--library-name` argument for C++ builds. This scenario is
tested by `ApiMarkTask_Cpp_LibraryName_ForwardedToTool`.

**C++ defines semicolons converted to commas**: Verifies that the semicolons in
`ApiMarkDefines` are converted to commas before being forwarded as the `--defines` argument for
C++ builds. This scenario is tested by `ApiMarkTask_Cpp_Defines_SemicolonsConvertedToCommas`.

**C++ standard is forwarded to the tool**: Verifies that the `ApiMarkCppStandard` property is
passed to the spawned tool as the `--cpp-standard` argument for C++ builds. This scenario is
tested by `ApiMarkTask_Cpp_CppStandard_ForwardedToTool`.

**C++ api-headers patterns are forwarded as individual flags**: Verifies that each
semicolon-delimited entry in `ApiMarkApiHeaders` is emitted as its own `--api-headers` flag
in order, and that `!`-prefixed exclusion patterns are forwarded verbatim so the generator
can apply last-match-wins gitignore semantics. This scenario is tested by
`ApiMarkTask_Cpp_ApiHeaders_ForwardedAsIndividualFlags`.

**Empty include paths causes graceful skip for C++ project**: Verifies that when
`ApiMarkIncludePaths` is not set for a C++ project, the task returns success immediately with no
side effects and no tool invocation. This scenario is tested by
`ApiMarkTask_Cpp_EmptyIncludePaths_SkipsExecution`.

**C++ include paths auto-populated from ClCompile metadata (Windows)**: Verifies that when
`ApiMarkIncludePaths` is not explicitly set, the task harvests `AdditionalIncludeDirectories`
from `ClCompile` items and uses those paths as the include root for the tool invocation. This
scenario is exercised by `ApiMarkMsbuild_NuGetPackage_CppVcxprojProject_AutoDocumentsOnBuild`
on Windows.

**DotNet project executes tool and generates documentation**: End-to-end integration test that
exercises the complete .NET documentation generation path — locates the bundled `ApiMark.Tool.dll`,
spawns it against a real fixture assembly, and verifies that `api.md` is produced in the output
directory. This scenario is tested by `ApiMarkTask_Execute_WithDotNetProject_GeneratesDocumentation`.

**C++ project generates documentation via spawned tool**: Verifies that a C++ project
referencing the `DemaConsulting.ApiMark.MSBuild` NuGet package generates documentation
automatically when a `.vcxproj` build is invoked, confirming end-to-end integration from
package import through task execution to Markdown output. Full C++ NuGet package integration
is verified by the package test; unit-level CppGenerator invocation test is a known gap.
This scenario is tested by
`ApiMarkMsbuild_NuGetPackage_CppVcxprojProject_AutoDocumentsOnBuild`.

**ApiMarkIncludeObsolete flag is forwarded**: Verifies that when `ApiMarkIncludeObsolete` is
set to `true`, the `--include-obsolete` flag is added to the spawned tool command. This
scenario is tested by `ApiMarkTask_IncludeObsolete_True_ForwardsIncludeObsoleteFlag`.

**Format property is forwarded when set and omitted when unset**: Verifies that the
`ApiMarkFormat` property is passed to the spawned tool as the `--format` argument when it
has a value, and that the argument is omitted entirely when `ApiMarkFormat` is not set. These
scenarios are tested by `ApiMarkTask_Format_ForwardedToToolAsFormatArgument` and
`ApiMarkTask_Format_NotForwarded_WhenNotSet`.

**Library description is forwarded to the tool for .NET and C++**: Verifies that the
`ApiMarkLibraryDescription` property is passed to the spawned tool as the
`--library-description` argument for both `dotnet` and `cpp` builds. These scenarios are
tested by `ApiMarkTask_Cpp_LibraryDescription_ForwardedToTool` and
`ApiMarkTask_DotNet_LibraryDescription_ForwardedToTool`.

**C++ clang path is forwarded to the tool**: Verifies that the `ApiMarkClangPath` property is
passed to the spawned tool as the `--clang-path` argument for C++ builds when set. This scenario
is tested by `ApiMarkTask_Cpp_ClangPath_ForwardedToTool`.

**C++ clang timeout is forwarded to the tool**: Verifies that the `ApiMarkClangTimeoutMs`
property is passed to the spawned tool as the `--clang-timeout-ms` argument for C++ builds
when set. This scenario is tested by `ApiMarkTask_Cpp_ClangTimeoutMs_ForwardedToTool`.

**C++ clang arguments reach clang through the package (Windows)**: Restores and builds the `Cpp/SampleLib`
`.vcxproj` fixture against the packed `DemaConsulting.ApiMark.MSBuild` package with
`/p:ApiMarkClangArgs=-DX_CLANG_ARG_PROBE`. The fixture's `SampleLib::ClangArgProbe` class is guarded by
`#ifdef X_CLANG_ARG_PROBE`. Expected: the build succeeds and the generated Markdown mentions
`ClangArgProbe`, which proves that the `.targets` file binds the property to the task and that the define
reached clang. This scenario is tested by `ApiMarkMsbuild_NuGetPackage_CppVcxprojProject_ClangArgs_ReachClang`.

**Empty XmlDocPath causes graceful skip for .NET project**: Verifies that when
`ApiMarkXmlDocPath` is empty or unset for a .NET project, the task returns success immediately
with no tool invocation. This scenario is tested by
`ApiMarkTask_DotNet_EmptyXmlDocPath_SkipsExecution`.

**Multiple outputs spawn one tool process per item**: Verifies that when `ApiMarkOutputs` is
non-empty, `Execute` spawns one child process per item in the `ApiMarkOutput` item group,
applying per-item metadata overrides for `OutputDir`, `Format`, and `Visibility` so that
multiple documentation artifacts are produced in a single build invocation. This scenario is
tested by `ApiMarkTask_Execute_WithMultipleOutputs_RunsToolForEachOutput`.

**Documentation coverage enforcement properties are forwarded for both .NET and C++**: Verifies
that `ApiMarkEnforceDocs` and `ApiMarkEnforceDocsSeverity` are forwarded to the spawned tool as
`--enforce-docs` and `--enforce-docs-severity` for both .NET and C++ projects when set, that the
severity argument is omitted when only `ApiMarkEnforceDocs` is set, and that both arguments are
omitted entirely when neither property is set — identically for both languages, since cpp
documentation-coverage enforcement uses the same MSBuild properties as dotnet. These scenarios
are tested by
`ApiMarkTask_DotNet_SpawnsToolWithEnforceDocsArguments`,
`ApiMarkTask_DotNet_WithoutEnforceDocsProperties_OmitsEnforceDocsArguments`,
`ApiMarkTask_DotNet_WithEnforceDocsOnly_OmitsSeverityArgument`,
`ApiMarkTask_Cpp_WithEnforceDocsProperties_ForwardsEnforceDocsArguments`,
`ApiMarkTask_Cpp_WithoutEnforceDocsProperties_OmitsEnforceDocsArguments`, and
`ApiMarkTask_Cpp_WithEnforceDocsOnly_OmitsSeverityArgument`. End-to-end `.targets` wiring is
verified by
`ApiMarkMsbuild_NuGetPackage_DotNetProject_EnforceDocs_FailsBuildOnUndocumentedApi`.

**The embedded SBOM lists every bundled third-party library**: Opens the packed
`DemaConsulting.ApiMark.MSBuild` `.nupkg`, lists the third-party assemblies under `tools/` (every
assembly that is not one of ApiMark's own `ApiMark.*` assemblies), and asserts that
`_manifest/spdx_2.3/manifest.spdx.json` names a package for each of them, and that the package itself
is recorded with the version it was packed with instead of the `0.0.0` placeholder. An assembly maps to
a package when its name equals the package name or continues it after a dot (`Mono.Cecil.Mdb` belongs
to `Mono.Cecil`). This scenario is tested by
`ApiMarkMsbuild_NuGetPackage_Sbom_ListsEveryBundledThirdPartyLibrary`.

**The embedded SBOMs name no build-only package**: Opens the packed `DemaConsulting.ApiMark.MSBuild` `.nupkg`
and asserts that neither `_manifest/spdx_2.3/manifest.spdx.json` nor
`_manifest/cyclonedx_1.6/manifest.cdx.json` names an analyzer, SourceLink, MSBuild reference assembly, or SBOM
generator package, and that the CycloneDX SBOM marks no component as excluded from the delivery (requirement
`ApiMarkMsbuild-PackageSbomShippedOnly`). This scenario is tested by
`ApiMarkMsbuild_NuGetPackage_Sbom_ExcludesBuildOnlyPackages`.

**Landing text from a README**: Builds the sample library from another folder with
`ApiMarkLibraryDescriptionFile` naming, relative to the project folder, a README with a byte order mark and CRLF line
endings in a folder whose name has a space and a non-ASCII letter. Asserts the README is the landing text with its
`#` and `##` headings at `##` and `###`, followed by `## Namespaces`, with no CR or byte order mark in the page;
that `dotnet msbuild -getItem:UpToDateCheckInput` lists the README; and that after editing only the README the next
build writes the new text and not the old. This scenario is tested by
`ApiMarkMsbuild_NuGetPackage_DotNetProject_LibraryDescriptionFile_WritesReadmeTracksAndRegenerates`.

**Both description properties fail the build**: Builds with `ApiMarkLibraryDescription` and
`ApiMarkLibraryDescriptionFile` both set and asserts a failed build whose error names both properties. This scenario
is tested by `ApiMarkMsbuild_NuGetPackage_DotNetProject_LibraryDescriptionAndFile_FailBuild`.

**Coded warning shown and suppressed**: Builds with a 2,001-character `ApiMarkLibraryDescription` and asserts a
successful build that shows `warning APIMARK001` with the file suggestion; builds again with
`-p:NoWarn=APIMARK001` and asserts a successful build without `APIMARK001`. This scenario is tested by
`ApiMarkMsbuild_NuGetPackage_DotNetProject_LongInlineDescription_WarnsWithCodeAndNoWarnSuppresses`.

**Namespace doc items**: Builds the packed SampleLib fixture with two `ApiMarkNamespaceDocs` items whose files sit in
a folder with a space and a non-ASCII letter, from another working folder, and checks the namespace page text with
its headings demoted before `## Types`, the first paragraph in `api.md`, MSBuild warning `APIMARK002` for the item
whose namespace has no page, both files listed by `-getItem:UpToDateCheckInput`, and a failed build naming the item
once its `Namespace` metadata is removed (requirement `ApiMarkMsbuild-NamespaceDocItems`). Tested by
`ApiMarkMsbuild_NuGetPackage_DotNetProject_NamespaceDocItems_WriteNamespaceText`.
