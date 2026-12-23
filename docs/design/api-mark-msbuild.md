# ApiMarkMsbuild

![ApiMarkMsbuild Structure](ApiMarkMsbuildView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

## Architecture

ApiMarkMsbuild is a single-unit system containing only the ApiMarkTask unit. It is
the MSBuild integration layer that runs documentation generation as part of any
build — both `.csproj` SDK-style builds (Windows, macOS, Linux) and `.vcxproj`
Visual Studio C++ builds (Windows).

Rather than calling language generators in-process, ApiMarkTask spawns the
`ApiMark.Tool` .NET executable as a child process, passing all configuration as
command-line arguments. This out-of-process design allows the language generators
to target a modern .NET framework freely — using libraries that do not support
`netstandard2.0` — while the MSBuild task itself
targets `netstandard2.0` for full compatibility with both .NET Framework MSBuild (Visual
Studio) and the .NET SDK MSBuild (`dotnet build`).

The NuGet package `ApiMark.MSBuild` bundles the task assembly under
`tasks/netstandard2.0/` and the pre-compiled `ApiMark.Tool` DLL and its
dependencies under `tools/net10.0/`. The `.targets` file wires `ApiMarkTask`
into `AfterTargets="Build"` and sets the `ToolDllPath` property to the
bundled tool location.

When `ApiMarkPackDocs` is set to `true`, the `.targets` file also hooks the
`_ApiMarkIncludeDocsInPackage` target into `TargetsForTfmSpecificContentInPackage`
so that `dotnet pack` includes the generated `api/` folder in the NuGet package under
`api/`. This feature defaults to `false` so the package size is unaffected unless the
project explicitly opts in.

### Stale Pages and Multi-Targeting

ApiMark.Tool itself removes stale pages: every run writes its page list in the output folder
(`.apimark-manifest`, or `.apimark-manifest-<key>` with `--manifest-key`) and deletes the pages that
list named before that it did not write again, but never a page another list in the folder names (see
*OutputManifest*). The MSBuild layer adds no cleanup of its own. It only has to make sure that the
tool runs once per build, that each `ApiMarkOutput` item has its own page list, and that no page list
is packed:

- **Once per build.** `GenerateApiMarkDocumentation` runs only when `TargetFrameworks` is empty (a
  single-target project or a `.vcxproj`) or when `TargetFramework` equals the first framework of
  `TargetFrameworks` (`_ApiMarkPackDocsTargetFramework`). The outer build of a multi-targeted project
  has no `TargetFramework`, so it never runs the tool; the inner builds of the other frameworks never
  run it either, even when they build in parallel. The tool, and with it the cleanup, therefore runs
  once per project and `ApiMarkOutput` item per build, and no framework can delete pages that another
  framework wrote. The pages always describe the first framework, which is also the one
  `_ApiMarkIncludeDocsInPackage` packs.
- **Every build rewrites every page.** The target has no `Inputs`/`Outputs`, so it runs after every
  `Build`, including an incremental build with no changes, and rewrites every current page before any
  stale page is deleted. A build that MSBuild skips entirely (for example the Visual Studio fast
  up-to-date check) runs nothing and deletes nothing. `Inputs`/`Outputs` are not added for the
  Markdown inputs either: an incremental skip would also skip the run that removes stale pages.
- **Markdown inputs and the up-to-date check.** A `dotnet build` always reruns the target, so an edit to
  the `ApiMarkLibraryDescriptionFile` alone regenerates the pages. For the Visual Studio fast up-to-date
  check, which skips the build when no known input changed, the `.targets` file adds the file as an
  `UpToDateCheckInput` item at evaluation time (outside any target, where the check reads it). The C++
  (`.vcxproj`) up-to-date check of Visual Studio does not read these items, so there an edit to only the
  Markdown file needs a rebuild; this limitation is documented for users. The `ApiMarkNamespaceDocs` items
  (namespace doc files) are added as `UpToDateCheckInput` items the same way; the project's own items are
  already evaluated when the package's `.targets` file is imported.
- **`dotnet pack --no-build`** does not run the tool; it packs the pages on disk from the last build.
- **One page list per output item.** `ApiMarkOutput` items run one after the other, each with its own tool process, and
  each passes `--manifest-key` with a key derived from its name (its `Include`), so items may share a folder and keep
  each other's pages. The key depends on the name only, so editing an item's `Format`, `Visibility`, or `OutputDir`
  keeps its list. Two items whose names give the same key (for example `Docs` and `docs`) in the same folder would
  share a list and delete each other's pages. The task therefore passes each item's run the folders, as configured, of
  the other items with the same key (`--page-list-peer`), and the tool compares their real paths (symbolic links,
  junctions, short 8.3 names, and case resolved, on every MSBuild host) and fails before it writes anything when one is
  its own folder; both conflicting items fail and the build fails, while the other items still run. The task itself
  does no file-system link logic. A page that
  several items write, such as `api.md`, holds the version of the item that ran last. The single-invocation path passes
  no key and uses the plain list. Several **projects** that share one folder still need their own folders or
  `ApiMarkKeepStalePages`, because the projects' scalar paths all use the plain list.

## External Interfaces

**MSBuild task (provided)**: ApiMarkTask is consumed by MSBuild as an in-process
task.

- *Type*: MSBuild task (`netstandard2.0`, in-process in the MSBuild host).
- *Role*: Provider — `.csproj` and `.vcxproj` files reference the task via the
  NuGet package; MSBuild invokes the task at build time.
- *Contract*: MSBuild properties `ApiMarkLanguage`, `ApiMarkOutputDir`,
  `ApiMarkVisibility`, `ApiMarkIncludeObsolete`, `DisableApiMark`,
  `ApiMarkFormat` (string, optional; accepted values: `gradual`
  (default) and `single-file`; controls the `--format` argument forwarded to
  ApiMark.Tool and therefore the `EmitConfig.Format` used during emit),
  `ProjectExtension` (required; maps to `$(MSBuildProjectExtension)` and is used
  to infer the language when `ApiMarkLanguage` is not set), `ProjectDirectory` (maps to
  `$(MSBuildProjectDirectory)`; the tool process starts there, and relative output folders are
  resolved against it), `ApiMarkPackDocs`
  (opt-in; when `true`, causes the generated `api/` folder, without ApiMark's page lists, to be
  included in the NuGet package via `TargetsForTfmSpecificContentInPackage`),
  `ApiMarkKeepStalePages` (bool, default `false`; when `true`, forwarded as `--keep-stale-pages` so
  pages of removed API items are kept instead of deleted), and language-specific
  properties:
  - .NET: `ApiMarkAssemblyPath`, `ApiMarkXmlDocPath`, `ApiMarkExclude`
    (semicolon-delimited wildcard patterns identifying namespaces/types to
    exclude, forwarded as repeated `--exclude` flags; optional),
    `ApiMarkReferencePaths` (semicolon-delimited referenced-assembly DLL paths
    for cross-assembly `<inheritdoc/>` resolution, forwarded as repeated
    `--reference-paths` flags; auto-populated from `@(ReferencePath)` when not
    set; optional), `ApiMarkExternalLinks` (semicolon-delimited `Assembly=path` pairs,
    path being a relative path or `http(s)` URL to separately generated ApiMark docs,
    forwarded as repeated `--external-link` flags; optional; values containing `;`
    cannot be expressed), `ApiMarkLibraryDescription` (optional; an explicit value
    overrides the assembly's compiled `AssemblyDescriptionAttribute`), `ApiMarkLibraryDescriptionFile`
    (optional; a UTF-8 Markdown file, such as the package README, whose text is the landing text; a relative
    path is relative to the project folder, where the tool runs; forwarded as `--library-description-file`;
    setting both description properties fails the build in the tool), `ApiMarkNamespaceDocs` items (optional;
    `Include` is a UTF-8 Markdown file and the required `Namespace` metadata the namespace whose page text it
    is, an equal alternative to a `NamespaceDoc` class; each forwarded as `--namespace-doc Namespace=FullPath`;
    an item without `Namespace` fails the build in the task)
  - C++: `ApiMarkIncludePaths` (semicolon-delimited `-I` include roots),
    `ApiMarkLibraryName` (defaults to `$(MSBuildProjectName)` via `.targets`),
    `ApiMarkLibraryDescription`, `ApiMarkLibraryDescriptionFile`, and `ApiMarkNamespaceDocs` (optional; shared with
    the .NET path above; `Namespace` is the C++ qualified name),
    `ApiMarkApiHeaders`
    (semicolon-delimited ordered glob/exclusion patterns; optional),
    `ApiMarkDefines` (semicolon-delimited preprocessor defines; semicolons
    converted to commas for the tool argument),
    `ApiMarkCppStandard` (e.g. `c++17`; optional, defaulted to `c++17` by the `.targets` file
    when not set by the project),
    `ApiMarkClangPath` (optional explicit clang executable path),
    `ApiMarkClangTimeoutMs` (optional clang subprocess timeout in milliseconds),
    `ApiMarkClangArgs` (optional semicolon-delimited clang arguments, each forwarded as one
    `--clang-arg`).
  Optional input item group `ApiMarkOutput` (exposed to MSBuild projects via the task property
  `ApiMarkOutputs`); each item carries `OutputDir`, `Format`, and `Visibility` metadata that
  overrides the corresponding scalar properties for that named output configuration; one child
  process is spawned per item; documentation packaging is handled by `_ApiMarkIncludeDocsInPackage`.
  Fires `AfterTargets="Build"` unless `DisableApiMark` is true. Language is
  inferred from `ProjectExtension` when `ApiMarkLanguage` is not explicitly set.
- *Constraints*: Must not load any language-generator libraries in the MSBuild
  process; all generation is delegated out-of-process. `dotnet` must be locatable
  at task execution time.

**ApiMark.Tool process (spawned)**: ApiMarkTask spawns the `ApiMark.Tool` .NET
executable to perform generation.

- *Type*: Child process; invoked via `dotnet <ToolDllPath> <language> [options]`.
- *Role*: Consumer — ApiMarkTask locates `dotnet`, builds the argument list from
  MSBuild properties, and starts the process.
- *Contract*: `dotnet <ToolDllPath> dotnet --assembly <path> --xml-doc <path>
  [--output <dir>] [--visibility <value>] [--include-obsolete]
  [--exclude <pattern> ...] [--reference-paths <path> ...] [--external-link <Assembly=path> ...]
  [--library-description <desc>] [--library-description-file <path>] [--namespace-doc <Namespace=path> ...]
  [--format <gradual|single-file>]` for .NET;
  `dotnet <ToolDllPath> cpp
  --includes <path> [--includes <path> ...] [--api-headers <pattern> ...]
  [--library-name <name>] [--library-description <desc>] [--library-description-file <path>]
  [--namespace-doc <Namespace=path> ...]
  [--defines <NAME[=val],NAME[=val],...>] [--cpp-standard <std>]
  [--clang-path <path>] [--output <dir>] [--visibility <value>]
  [--include-obsolete] [--format <gradual|single-file>]` for C++.
- *Constraints*: `ToolDllPath` is set by the `.targets` file to the bundled
  `ApiMark.Tool.dll`. The `dotnet` executable is resolved from the
  `DOTNET_HOST_PATH` environment variable first, then from `PATH`. The task treats
  a non-zero exit code as a build failure. A stdout line `Warning APIMARK<digits>: <message>` (the
  coded-warning format of `IContext.WriteWarning`) is logged as an MSBuild warning with that code, once per
  task run, so `NoWarn` suppresses it through `MSBuildWarningsAsMessages`; other stdout lines are messages.

## Dependencies

- **ApiMark.Tool** (out-of-process): all documentation generation is delegated to
  the spawned tool process; no in-process dependency on ApiMarkDotNet or ApiMarkCpp.
- **Microsoft.Build.Framework / Microsoft.Build.Utilities.Core**: the MSBuild task
  base class and logging APIs. Declared with `ExcludeAssets="runtime"` because the
  MSBuild host provides these assemblies at runtime; they are compile-time references
  only and must not be copied to the build output.

## Risk Control Measures

N/A - not a safety-classified software item.

## Data Flow

1. MSBuild evaluates the `.targets` file and sets `ApiMarkTask` properties from the
   project property bag before invoking the task. For `.vcxproj` projects where
   `ApiMarkIncludePaths` is not explicitly set, the `.targets` file harvests
   `AdditionalIncludeDirectories` metadata from all `ClCompile` items (stripping
   unexpanded MSBuild sentinels and non-existent paths via `Exists()`) and
   deduplicates the result into `ApiMarkIncludePaths`. This ensures that NuGet
   package-injected include paths are resolved automatically without manual
   configuration.
2. ApiMarkTask checks `DisableApiMark`; if true, returns success immediately.
3. ApiMarkTask determines `ApiMarkLanguage`: if not set, infers `cpp` for
   `.vcxproj` projects and `dotnet` for all others.
4. ApiMarkTask resolves the `dotnet` executable path using `DOTNET_HOST_PATH`,
   falling back to searching `PATH`.
5. ApiMarkTask builds the CLI argument list from MSBuild properties according to
   the language-specific argument mapping.
6. ApiMarkTask starts the child process `dotnet <ToolDllPath> <language> [args]`
   and captures both stdout and stderr.
7. While the process runs, ApiMarkTask pipes stdout lines as MSBuild messages and
   stderr lines as MSBuild errors.
8. When the process exits, ApiMarkTask returns true if the exit code is zero or
   false if non-zero, causing MSBuild to mark the build as failed.

**NuGet packaging flow (when `ApiMarkPackDocs` is `true`)**: The `.targets` file
hooks `_ApiMarkIncludeDocsInPackage` into `TargetsForTfmSpecificContentInPackage`.
During `dotnet pack`, this target collects all files under `ApiMarkOutputDir` in an intermediate
`_ApiMarkDocsFile` item, with `PackagePath="api/<RecursiveDir><Filename><Extension>"` set on the wildcard
`Include` itself, removes the page lists, and adds the rest as `TfmSpecificPackageFile` items (a plain copy
of the items, which keeps that metadata), causing them to be
bundled in the NuGet package. Only the exact names ApiMark writes in the root of the folder are removed:
the page lists (`.apimark-manifest`, `.apimark-manifest-<key>` with a lower-case key). A batched `Remove`
matches each root file name against the regular expression `^\.apimark-manifest(-[a-z0-9][a-z0-9_-]{0,63})?\z`,
the same grammar as `OutputManifest.IsPageListFile`, so any other file, even one whose name starts with
`.apimark-manifest` (such as `.apimark-manifest.notes.md`), is packed. A second batched `Remove` drops, in
every folder, the temporary file that a killed build leaves next to a page or a page list, both written by
FileScope: `^\.fs-[0-9a-f]{12}\.tmp\z`. The pattern is FileScope's stable temporary-name contract since 0.2.0
(`Scope.IsTemporaryName`); the task targets `netstandard2.0` and cannot call FileScope, so the targets file
repeats it and must follow that contract (see *FileScope*, Known Limits). The package therefore holds the pages and the
user's own files only. Because the tool has already
deleted the stale pages, the package holds no pages of removed API items.

User file and folder names with special characters (`'`, `;`, `%`, `$`, `@`, `(`, `)`, spaces) are packed under
their own names. Items created from a wildcard keep their names escaped (`'` as `%27`, `;` as `%3B`), and batched
metadata puts that escaped text into the `Remove` condition, so a name never changes how the condition is
parsed, and no escaped name can match the regular expression. `PackagePath` is set where the item is created
and never recomputed from batched metadata in a later attribute: batched metadata comes out unescaped there,
and NuGet would split a `PackagePath` holding a `;` into two paths. A task in `ApiMark.MSBuild.dll` that
filters the files was not chosen, because the escaped item metadata already makes the filter independent
of the characters in a file name.

## Design Constraints

- Task platform: targets `netstandard2.0` so the same assembly runs in .NET
  Framework MSBuild (Visual Studio) and .NET SDK MSBuild (`dotnet build`).
- Tool platform: `ApiMark.Tool.dll` targets `net10.0` (rolling forward to later runtimes); language generators are free
  to use any library regardless of `netstandard2.0` support.
- Cross-platform `dotnet` resolution: `DOTNET_HOST_PATH` is set by the SDK on all
  platforms; the task must fall back to searching `PATH` for environments where it
  is not set (e.g., Visual Studio on .NET Framework MSBuild).
- No in-process generation: language libraries must never be loaded into the MSBuild
  host process; ApiMarkTask must remain a thin process spawner.
- Thin trampoline: ApiMarkTask (`netstandard2.0`) only maps MSBuild properties and items to
  ApiMark.Tool arguments, launches the `net10.0`/`net11.0` tool out of process, and relays its output
  and exit code. It contains no file-system inspection, no symbolic link, junction, or real-path
  handling, and no documentation logic: it never reads source, output folders, pages, or page lists,
  and never compares folders. Anything that needs those belongs in ApiMark.Tool, which runs on a
  modern runtime with FileScope on every MSBuild host, while this task also runs inside the .NET
  Framework `MSBuild.exe` of Visual Studio. For example, the task passes the configured folders of the
  items that share a page list as `--page-list-peer`, and the tool decides whether they are one folder.
  The only file-system calls left are the ones needed to locate and launch the tool:
  - `File.Exists(ToolDllPath)`, so a missing tool is reported as a clear build error instead of an
    obscure failure of the `dotnet` host.
  - `File.Exists` on `DOTNET_HOST_PATH` and on each `PATH` candidate, to locate the `dotnet` host.
  - `Path.GetFullPath` and `Directory.Exists` on `ProjectDirectory`, falling back to
    `Directory.GetCurrentDirectory()`, to choose the working directory of the tool process, because a
    process cannot start in a folder that does not exist. The tool itself resolves every relative path
    against that working directory.
  - Creating a uniquely named temporary response file for `--reference-paths` and deleting it after the
    run, because a large list of referenced assemblies can exceed the command-line length limit of the
    operating system. The file only carries arguments; the task never reads the files it names.
- Graceful opt-out: when `DisableApiMark` is true, the task returns success with no
  side effects so projects can suppress generation without removing the package.
- Package SBOM: the package embeds a CycloneDX 1.6 and an SPDX 2.3 SBOM that SbomMark
  (`DemaConsulting.SbomMark.MSBuild`, a build-only package reference) generates during `dotnet pack`. The package
  publishes `ApiMark.Tool` under `tools/net10.0/` without a reference to its assembly, so the project names the
  restore graph of the tool as an `SbomMarkAssetsFile` item marked `Bundled`; the tool, its libraries, and their
  packages become components of the package. `SbomMarkPublishedProjects` names `DemaConsulting.ApiMark.Tool`, so
  the bundled tool keeps its package identity with the version of this package. `SbomMarkIncludeBuildDependencies`
  is `false`, so packages used only to build the package (analyzers, SourceLink, the MSBuild reference assemblies,
  SbomMark itself) are left out; Polyfill stays, because its source is compiled into the task assembly. A shipped
  binary that no component accounts for fails the pack (`SBM3016`), and the package tests compare the shipped
  assemblies with the SBOM.
- No consumer NuGet dependencies: `SuppressDependenciesWhenPacking=true` is set in
  the project file. This package is a build plugin — the MSBuild host provides
  `Microsoft.Build.*` at runtime and `ApiMark.Tool` with its dependencies is bundled
  directly in the package under `tools/`. No NuGet dependency should ever propagate
  to a consumer's dependency graph.
