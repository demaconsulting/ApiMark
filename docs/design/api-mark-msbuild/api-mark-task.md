## ApiMarkTask

![ApiMarkTask Structure](ApiMarkMsbuildView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

ApiMarkTask is the MSBuild task entry point for ApiMarkMsbuild. It fires
automatically `AfterTargets="Build"` unless `DisableApiMark` is true. Its sole
responsibility is to translate MSBuild properties into a `dotnet ApiMark.Tool.dll
<language> [options]` child-process invocation and surface the exit code and output
back to the MSBuild build log. ApiMarkTask never loads language-generator code into
the MSBuild host process.

### Data Model

**ApiMarkTask**: MSBuild `Task`-derived class — the single public entry point of
the ApiMarkMsbuild system.

**ApiMarkTask.DisableApiMark**: `bool` — MSBuild property `$(DisableApiMark)`;
when true, the task returns success immediately with no side effects, allowing
projects to opt out of documentation generation without removing the package.

**ApiMarkTask.ApiMarkLanguage**: `string` — MSBuild property `$(ApiMarkLanguage)`;
selects the generation language. Accepted values: `dotnet`, `cpp`. Any other value
causes `Execute` to log an error and return `false`. When not set,
the task infers the language: `.vcxproj` project → `cpp`, all others → `dotnet`.

**ApiMarkTask.ProjectExtension**: `string` — MSBuild property
`$(MSBuildProjectExtension)`; required. Provides the project file extension used
to infer the generation language when `ApiMarkLanguage` is not explicitly set.
A value of `.vcxproj` (case-insensitive) causes the task to infer `cpp`; all
other extensions infer `dotnet`.

**ApiMarkTask.ProjectDirectory**: `string` — MSBuild property
`$(MSBuildProjectDirectory)`; optional. The directory the tool process starts in, so the
tool resolves a relative `--output` (and every other relative path) against it, and the
directory `HaveDistinctPageLists` resolves relative output folders against, so both agree
(see `GetBaseDirectory`). When it is empty or does not exist, the current directory is used,
which MSBuild sets to the project directory while the task runs.

**ApiMarkTask.ApiMarkOutputDir**: `string` — MSBuild property `$(ApiMarkOutputDir)`;
the directory where Markdown output is written.

**ApiMarkTask.ApiMarkVisibility**: `string` — MSBuild property
`$(ApiMarkVisibility)`; the visibility filter forwarded to the tool. Accepted
values: `Public`, `PublicAndProtected`, `All`. When not set, the `--visibility`
flag is omitted (the `.targets` file does not force a default) and the tool applies its own
per-language default: `PublicAndProtected` for `dotnet`, `Public` for `cpp` and `vhdl`.

**ApiMarkTask.ApiMarkIncludeObsolete**: `bool` — MSBuild property
`$(ApiMarkIncludeObsolete)`; when true, the tool includes members marked
`[Obsolete]`. Defaults to false.

**ApiMarkTask.ApiMarkAssemblyPath**: `string` — MSBuild property
`$(ApiMarkAssemblyPath)`; for the `dotnet` language, the path to the compiled
assembly. Defaults to `$(TargetPath)` via the `.targets` file when not explicitly
set.

**ApiMarkTask.ApiMarkXmlDocPath**: `string` — MSBuild property
`$(ApiMarkXmlDocPath)`; for the `dotnet` language, the path to the
compiler-generated XML documentation file. Defaults to `$(DocumentationFile)` via
the `.targets` file when not explicitly set. If not set and the language is
`dotnet`, the task skips generation and returns success.

**ApiMarkTask.ApiMarkExclude**: `string` — MSBuild property `$(ApiMarkExclude)`;
for the `dotnet` language, a semicolon-separated list of wildcard (`*`) patterns
identifying namespaces and types to exclude from generated documentation. Each
non-empty, trimmed entry is forwarded as an individual `--exclude` flag by
`AppendDotNetArguments`, mirroring the `ApiMarkIncludePaths` → `--includes` loop
structure used for `cpp`. Optional — when empty, nothing is excluded.

**ApiMarkTask.ApiMarkReferencePaths**: `string?` — MSBuild property
`$(ApiMarkReferencePaths)`; for the `dotnet` language, a semicolon-separated list of
referenced assembly DLL paths used to resolve cross-assembly `<inheritdoc />` targets.
Each non-empty entry is forwarded as an individual `--reference-paths` flag by
`AppendDotNetArguments`. Optional — when empty, external `<inheritdoc/>` targets are
not resolved (unchanged prior behavior). Auto-populated by the `.targets` file from
`@(ReferencePath)` (filtered by `Exists()`, deduplicated via `Distinct()`) when not
explicitly set by the project; setting the property explicitly to a non-empty list
suppresses auto-harvesting for that project.
<br/>
MSBuild cannot distinguish a property that was never set from one explicitly set to
an empty value, so setting `ApiMarkReferencePaths=""` does **not** suppress
auto-harvesting — the `.targets` file still sees an empty value and repopulates it.
Projects that need to intentionally disable auto-harvesting (e.g. to pass no
reference paths at all) must instead set `$(ApiMarkDisableReferencePathsHarvest)` to
`true`, mirroring the existing `$(DisableApiMark)` boolean opt-out convention.

**ApiMarkTask.ApiMarkExternalLinks**: `string?` — MSBuild property
`$(ApiMarkExternalLinks)`; for the `dotnet` language, a semicolon-separated list of
`Assembly=path` pairs mapping a referenced assembly name to the location (a relative
path or `http(s)` URL) of its separately generated ApiMark documentation. Each
non-empty entry is forwarded as an individual `--external-link` flag by
`AppendDotNetArguments`. Optional — when empty, no external links are configured. The
referenced assembly's DLL must also be available through `ApiMarkReferencePaths`
(auto-harvested by default). Because `;` is the list separator, a path or URL that
itself contains `;` cannot be expressed through this property. The `.targets` file
forwards `$(ApiMarkExternalLinks)` to the task; it is not forwarded for `cpp`.

**Version token**: before forwarding, `ApiMarkTask` replaces the literal `{version}` in
`ApiMarkExternalLinks` with the first non-blank of `ApiMarkLinkVersion` (explicit override),
`ApiMarkPackageVersion` (the `.targets` file passes `$(PackageVersion)`), and
`ApiMarkProjectVersion` (`$(Version)`), matching NuGet's pack precedence; the token is
left unchanged when none is set. Expansion happens inside the task because properties set in
the `.targets` file are not yet defined while the user's project body is evaluated.
When external links are configured and both `PackageVersion` and `Version` are set but differ,
`LogVersionMismatchWarning` emits a build warning naming both values, unless an explicit
`ApiMarkLinkVersion` override is set (the user has already chosen the link version).

**ApiMarkTask.ApiMarkEnforceDocs**: `string?` — MSBuild property
`$(ApiMarkEnforceDocs)`; for the `dotnet` and `cpp` languages, the enforcement
visibility tier for documentation-coverage checking. Accepted values:
`Public`, `PublicAndProtected`, `All`. Optional — when not set, the
`--enforce-docs` flag is omitted entirely by `AppendDotNetArguments`/
`AppendCppArguments` and enforcement stays disabled, preserving existing
build behavior for every project that does not opt in to this feature. VHDL
enforcement is CLI-only — `ApiMarkTask` has no VHDL language support at all
today, so this property has no effect for VHDL builds.

**ApiMarkTask.ApiMarkEnforceDocsSeverity**: `string?` — MSBuild property
`$(ApiMarkEnforceDocsSeverity)`; for the `dotnet` and `cpp` languages, and only
meaningful when `ApiMarkEnforceDocs` is also set. Accepted values: `Warning`,
`Error`. Optional — when not set, the `--enforce-docs-severity` flag is
omitted and the tool applies its own default of `Warning`.

**ApiMarkTask.ApiMarkIncludePaths**: `string` — MSBuild property
`$(ApiMarkIncludePaths)`; for the `cpp` language, a semicolon-separated list of
include directory paths. Each entry is forwarded as an individual `--includes`
flag; all paths are passed to Clang as `-I` flags. When `ApiMarkApiHeaders` is
not set, all headers with recognized C++ extensions under these paths are
documented. For `.vcxproj` projects this property is automatically defaulted by
the `.targets` file from the `AdditionalIncludeDirectories` metadata of all
`ClCompile` items (including paths injected by NuGet packages) when the property
is not set explicitly. Setting `$(ApiMarkIncludePaths)` in the project file
suppresses auto-population and uses the supplied value instead.

**ApiMarkTask.ApiMarkApiHeaders**: `string` — MSBuild property
`$(ApiMarkApiHeaders)`; for the `cpp` language, a semicolon-separated,
order-preserved list of glob and exclusion pattern strings forwarded as individual
`--api-headers` flags. Entries with a `!` prefix are exclusion patterns;
gitignore-style last-match-wins semantics apply. Optional — when empty or not
set, all headers with recognized C++ extensions under `ApiMarkIncludePaths` are
documented.

**ApiMarkTask.ApiMarkLibraryName**: `string` — MSBuild property
`$(ApiMarkLibraryName)`; for the `cpp` language, the library name used as the
top-level heading in `api.md`. The `.targets` file defaults this to
`$(MSBuildProjectName)` when not explicitly set.

**ApiMarkTask.ApiMarkLibraryDescription**: `string` — MSBuild property
`$(ApiMarkLibraryDescription)`; for both the `dotnet` and `cpp` languages, an
optional description emitted as an introductory paragraph in `api.md`. Omitted
when empty or not set; for `dotnet`, an explicit value takes precedence over
the assembly's compiled `AssemblyDescriptionAttribute`.

**ApiMarkTask.ApiMarkDefines**: `string` — MSBuild property
`$(ApiMarkDefines)`; for the `cpp` language, a semicolon-separated list of
preprocessor symbol definitions passed to the Clang parser. Semicolons are
converted to commas when forwarding to the `--defines` argument.

**ApiMarkTask.ApiMarkCppStandard**: `string` — MSBuild property
`$(ApiMarkCppStandard)`; for the `cpp` language, the C++ language standard
passed to Clang (e.g. `c++17`, `c++20`). The `.targets` file defaults this to
`c++17` when not explicitly set.

**ApiMarkTask.ApiMarkClangPath**: `string` — MSBuild property
`$(ApiMarkClangPath)`; for the `cpp` language, the path to the clang
executable. Optional — when empty, clang is located using the priority order:
`APIMARK_CLANG_PATH` environment variable → `clang` on PATH → `xcrun` (macOS)
→ vswhere / default LLVM path (Windows).

**ApiMarkTask.ApiMarkClangTimeoutMs**: `string` — MSBuild property
`$(ApiMarkClangTimeoutMs)`; for the `cpp` language, the clang subprocess
timeout in milliseconds. Optional — when empty, the tool falls back to the
`APIMARK_CLANG_TIMEOUT_MS` environment variable, then its built-in 120000ms
(2 minute) default.

**ApiMarkTask.ApiMarkClangArgs**: `string` — MSBuild property
`$(ApiMarkClangArgs)`; for the `cpp` language, a semicolon-separated list of
arguments passed to clang verbatim, in order, after the tool's own arguments.
Each trimmed, non-empty entry becomes one `--clang-arg` argument (a leading `@` is
escaped as `@@` like every other forwarded value), so an entry may start with `-`
but cannot contain `;`. Optional — omitted when empty.

**ApiMarkTask.ApiMarkFormat**: `string` — MSBuild property `$(ApiMarkFormat)`;
controls the output format forwarded to the tool. Accepted values: `gradual`
(multi-file gradual-disclosure tree) or `single-file` (single `api.md`
document). Defaults to empty — the tool uses its own default of `gradual` when
not set.

**ApiMarkTask.ApiMarkTitle**: `string?` — MSBuild property `$(ApiMarkTitle)`;
forwarded as `--title` (with a literal leading `@` escaped as `@@`) when non-empty,
replacing the default `{name} API Reference` top heading in both formats. Omitted when
empty.

**ApiMarkTask.ApiMarkNoTitle**: `bool` — MSBuild property `$(ApiMarkNoTitle)`; when
true, the valueless `--no-title` flag is passed, which leaves out the top heading of
single-file output. Defaults to `false`. The tool itself rejects `ApiMarkTitle` and
`ApiMarkNoTitle` set together, so the task forwards both unchanged and the build fails
with the tool's error message.

**ApiMarkTask.ApiMarkCompactMembers**: `bool` — MSBuild property
`$(ApiMarkCompactMembers)`; when true, the valueless `--compact-members` flag is passed,
which writes the members of single-file output as anchored bold entries instead of
headings. Defaults to `false`.

**ApiMarkTask.ApiMarkKeepStalePages**: `bool` — MSBuild property
`$(ApiMarkKeepStalePages)`; when true, the valueless `--keep-stale-pages` flag is passed,
so the tool deletes none of the pages an earlier build wrote but this build does not
write, while still listing them so a later build without the flag removes them. Like the
other common output options it applies to every `ApiMarkOutput` item. It is meant for
several projects that share one output folder on purpose; the `ApiMarkOutput` items of one
project do not need it, because each keeps its own page list. Defaults to `false`.

**ApiMarkTask.ApiMarkOutputs**: `ITaskItem[]` — MSBuild item group
`@(ApiMarkOutput)`; optional. When non-empty, the task spawns one child process
per item. Each item's `OutputDir`, `Format`, and `Visibility` metadata override
the corresponding scalar properties (`ApiMarkOutputDir`, `ApiMarkFormat`,
`ApiMarkVisibility`) for that invocation, and the item's name (`Include`) gives the
key of its own page list (`--manifest-key`, see `GetManifestKey`), so items may share an
output folder and keep each other's pages. Two items whose names give the same page list
in the same folder fail the build (see `HaveDistinctPageLists`). The scalar `ApiMarkOutputDir`,
`ApiMarkFormat`, and `ApiMarkVisibility` remain fully backward-compatible; when
`ApiMarkOutputs` is empty or absent, the task behaves exactly as before and passes no key.

Example item group usage:

```xml
<ItemGroup>
  <ApiMarkOutput Include="InternalDocs">
    <OutputDir>$(MSBuildProjectDirectory)\docs\api</OutputDir>
    <Format>single-file</Format>
    <Visibility>All</Visibility>
  </ApiMarkOutput>
  <ApiMarkOutput Include="PublicDocs">
    <OutputDir>$(MSBuildProjectDirectory)\api</OutputDir>
    <Format>gradual</Format>
    <Visibility>Public</Visibility>
  </ApiMarkOutput>
</ItemGroup>
```

**ApiMarkTask.ToolDllPath**: `string` — set by the `.targets` file to the path of
the bundled `ApiMark.Tool.dll` inside the NuGet package `tools/net10.0/` directory.
Not intended to be overridden by project authors.

### Key Methods

**ApiMarkTask.Execute**: MSBuild entry point; resolves all paths, builds the
argument list, spawns the tool process, and pipes its output to the MSBuild log.

- *Parameters*: none — MSBuild sets task properties before calling Execute.
- *Returns*: `bool` — true if the child process exits with code zero; false
  otherwise.
- *Preconditions*: `ToolDllPath` must point to a file that exists on disk;
  `dotnet` must be locatable via `DOTNET_HOST_PATH` or `PATH`.
- *Postconditions*: On success (exit code zero), the `ApiMarkOutputDir` contains
  the generated Markdown tree. On failure (non-zero exit code), at least one
  MSBuild error has been logged and Execute returns false, causing MSBuild to mark
  the build as failed.

Execution steps: check `DisableApiMark` — if true, return true immediately; resolve
language from `ApiMarkLanguage` or project extension inference; if language is
not `dotnet` or `cpp`, log an error and return false; if language is
`dotnet` and `ApiMarkXmlDocPath` is not set, return true (skip generation); if
language is `cpp` and `ApiMarkIncludePaths` is not set, return true (skip
generation with an informational log message); resolve the `dotnet` executable
path (check `DOTNET_HOST_PATH` environment variable first, then search `PATH`);
if `ApiMarkOutputs` is non-empty, delegate to `ExecuteAllOutputs` which spawns one
child process per item using metadata overrides for `OutputDir`, `Format`, and
`Visibility`; otherwise build the argument list from scalar MSBuild properties
according to language-specific mapping (for `dotnet`, append `--assembly` and
`--xml-doc`, then split `ApiMarkExclude` on `;` and emit one `--exclude` flag
per non-empty trimmed entry, then split `ApiMarkReferencePaths` on `;` and emit
one `--reference-paths` flag per non-empty entry, then split `ApiMarkExternalLinks` on `;`
and emit one `--external-link` flag per non-empty entry, then if
`ApiMarkLibraryDescription` is set, append `--library-description` (shared with
the `cpp` path below; an explicit value overrides the assembly's compiled
`AssemblyDescriptionAttribute`), then append `--enforce-docs`
`ApiMarkEnforceDocs` when non-empty and `--enforce-docs-severity`
`ApiMarkEnforceDocsSeverity` when non-empty (each flag independently omitted
when its property is unset); for `cpp`, split `ApiMarkIncludePaths` on
`;` and emit one `--includes` flag per entry; split `ApiMarkApiHeaders` on `;` and
emit one `--api-headers` flag per entry, order-preserved including `!` exclusion
patterns; if `ApiMarkLibraryName` is set, append `--library-name`; if
`ApiMarkLibraryDescription` is set, append `--library-description`; if
`ApiMarkDefines` is set, convert semicolons to commas and append `--defines`; if
`ApiMarkCppStandard` is set, append `--cpp-standard`; if `ApiMarkClangPath` is set,
append `--clang-path`; if `ApiMarkClangTimeoutMs` is set, append `--clang-timeout-ms`; split
`ApiMarkClangArgs` on `;` and emit one `--clang-arg` flag per non-empty entry, in order; then append
`--enforce-docs`/`--enforce-docs-severity` using
the same non-empty checks as the `dotnet` path, since cpp documentation-coverage
enforcement uses the identical MSBuild properties; if `ApiMarkFormat` is set,
append `--format`); this full logical argument list (from `BuildArguments`/
`BuildArgumentsForOutput`, both left entirely unchanged) is then passed through
`RunToolProcessWithResponseFile` (rather than directly to `RunToolProcess`) —
start the child process and pipe each stdout line through
`LogToolOutputLine` (stderr lines are still forwarded directly as MSBuild
errors); wait for exit; return true if exit code is zero, otherwise log an
error with the exit code and return false.

**ApiMarkTask.LogToolOutputLine** (internal): Routes a single stdout line from
the spawned ApiMark.Tool process. When `ApiMarkEnforceDocs` is set and the line
starts with the literal prefix `"  [Undocumented] "` — the exact text
ApiMark.Tool's `Program.ReportDocumentationCoverage` writes for each
documentation-coverage finding — the line is elevated to a real MSBuild
warning (`Log.LogWarning`), or to an error (`Log.LogError`) when
`ApiMarkEnforceDocsSeverity` case-insensitively equals `"Error"`; the warning
path is also the default when the property is unset, matching ApiMark.Tool's
own default severity. Every other line (including all `[Undocumented]` lines
when `ApiMarkEnforceDocs` is unset) is still logged as an informational
message via `Log.LogMessage(MessageImportance.Normal, ...)`, exactly as
before this method existed.

- *Rationale*: `ApiMark.MSBuild` (`netstandard2.0`) and `ApiMark.Tool`
  (`net10.0`) are separate, out-of-process assemblies with no shared project
  reference (see the class remarks), so there is no shared constant or type
  to carry a finding's severity across the process boundary — only
  ApiMark.Tool's plain stdout text. Matching that exact literal prefix is a
  deliberate, narrowly-scoped plain-text contract between the two assemblies,
  chosen so that `--enforce-docs` findings (which were previously only
  visible as low-visibility informational messages, leaving Warning- and
  Error-severity findings out of the build summary count) become real,
  visible build warnings/errors without requiring a shared assembly
  reference.

The `.targets` file forwards `$(ApiMarkEnforceDocs)` and
`$(ApiMarkEnforceDocsSeverity)` into the `ApiMarkTask` invocation's
`ApiMarkEnforceDocs`/`ApiMarkEnforceDocsSeverity` task parameters alongside the
other scalar MSBuild properties, so both the `dotnet` and `cpp` project types
reach this enforcement path through normal package consumption (not just
when the task is invoked directly in isolation).

**ApiMarkTask.RunToolProcessWithResponseFile** (private): Transforms the full
logical argument list via `PrepareArgumentsForProcess`, invokes the (possibly
test-overridden) `RunToolProcess` with the transformed arguments, and deletes
the response file (if one was created) in a `finally` block regardless of
whether the child process succeeded or failed.

- *Parameters*: `string dotnetExe`, `IReadOnlyList<string> toolArgs` — the full
  logical argument list as returned by `BuildArguments`/`BuildArgumentsForOutput`.
- *Returns*: `bool` — `true` when the process exits with code zero; `false`
  when the process fails, or when the response file itself could not be
  created (e.g. a full temp volume or a permissions failure) — an `IOException`
  or `UnauthorizedAccessException` raised while preparing/writing the response
  file is caught and reported via `Log.LogError`, returning `false`, matching
  the graceful-failure convention used by every other error path in `Execute`
  rather than letting the exception propagate unhandled out of the task.
- *Rationale*: `RunToolProcess` is `protected virtual` and is fully overridden
  (without calling the base implementation) by test subclasses
  (`FailingApiMarkTask`, `RecordingApiMarkTask` in `ApiMarkTaskTests.cs`).
  Placing the response-file substitution inside the real `RunToolProcess` body
  would mean it never executes under those tests, so the transformation is
  applied here, in the caller, instead. Both `Execute()`'s single-invocation
  path and `ExecuteAllOutputs` call this method rather than `RunToolProcess`
  directly. `PrepareArgumentsForProcess` is called from inside the `try` block
  (rather than before it) specifically so that a response-file creation
  failure is caught by the same handler as a process-launch failure and
  reported through the same graceful path.

**ApiMarkTask.PrepareArgumentsForProcess** (internal static, so the unit tests can call
it with a hand-ordered argument list): Rewrites
consecutive `("--reference-paths", path)` pairs in the full logical argument
list into a single `@<file>` response-file argument, to avoid operating-system
command-line length limits for large, MSBuild-harvested `ApiMarkReferencePaths`
lists.

- *Parameters*: `IReadOnlyList<string> toolArgs`, `out string? responseFilePath`.
- *Returns*: `IReadOnlyList<string>` — the argument list to actually pass to
  `RunToolProcess`.
- *Algorithm*: walks `toolArgs` positionally as a proper option/value token
  sequence, not by scanning for the literal string `--reference-paths` at
  arbitrary positions. The first token is always the language subcommand and
  is copied through unchanged. Each subsequent token is classified as either
  the `--reference-paths` flag (its following token is its path value, both
  extracted into the response file), a known zero-arity flag from
  `ZeroArgFlags` (`--include-obsolete`, `--no-title`, `--compact-members`, and `--keep-stale-pages`; every
  valueless flag the
  task emits must be listed there), or any other flag immediately followed by its value token
  (both copied through unchanged as a pair) — so a caller-supplied value that
  happens to equal `--reference-paths` verbatim (for example an unusual
  `ApiMarkLibraryDescription`) is correctly treated as a value and never
  misinterpreted as the flag itself. When no `--reference-paths` pairs are
  found, returns `toolArgs` unchanged and sets `responseFilePath` to
  `null` — no temp-file I/O occurs in this common/fast-path case. When one or
  more pairs are found, writes each pair to its own two lines (a
  `--reference-paths` line followed by a path line — matching
  `Context.ExpandResponseFileArguments`'s one-argument-per-line convention
  exactly) in a new temporary file named with a `Guid`-derived, unique file
  name under `Path.GetTempPath()` (avoiding both the small predictable-name
  race that `Path.GetTempFileName()` carries and any collision between
  concurrent builds), removes those pairs from the returned argument
  list, and appends a single `@<file>` token referencing the new file.

**ApiMarkTask.ExecuteAllOutputs** (private): Iterates `ApiMarkOutputs` and spawns
one child process per item.

- *Parameters*: `string dotnetExe`, `string language`.
- *Returns*: `bool` — true only when every child process exits with code zero.
- *Algorithm*: first calls `HaveDistinctPageLists`; when two items would share a page list,
  returns false without starting any process. Otherwise, for each `ApiMarkOutputs` item calls
  `BuildArgumentsForOutput` then `RunToolProcessWithResponseFile`; accumulates failures; returns
  false if any process failed.

**ApiMarkTask.BuildArgumentsForOutput** (internal): Builds the argument list of one
`ApiMarkOutput` item. It saves the scalar `ApiMarkOutputDir`, `ApiMarkVisibility`, and
`ApiMarkFormat`, overrides each with the item's non-empty `OutputDir`, `Visibility`, or
`Format` metadata, calls `BuildArguments`, and restores the scalars in a `finally` block. When
`GetManifestKey(item.ItemSpec)` returns a key, it appends `--manifest-key <key>`, so each item
writes its own page list in its output folder. The tool accepts global options anywhere, so the
position after the language options is valid.

**ApiMarkTask.GetManifestKey** (internal static): Derives the page list key of an item from its
name (`ItemSpec`). Returns `null` for a null, empty, or white-space name. Otherwise it trims the
name, lower-cases ASCII `A`–`Z` by hand, replaces every other character outside `a-z`, `0-9`, `-`,
and `_` (including every non-ASCII letter, such as U+0130 or U+212A) with `-`, removes
leading `-` and `_`, and cuts the result to 64 characters; it returns `null` when nothing is left
(for example a name of only non-ASCII letters), and that item then uses the plain list. It uses no
culture or Unicode case rules (`ToLowerInvariant` would map U+0130 and U+212A to ASCII letters,
and its result can differ between the NLS globalization of .NET Framework MSBuild and the ICU of
`dotnet build`), so the same item gets the same key, and keeps its list, in both. Examples:
`gradual` gives `gradual`, `Single File` gives `single-file`, `docs/api.v2` gives `docs-api-v2`.
The result always satisfies the tool's key rule (`OutputManifest.IsValidKey`), which the task
cannot call because it does not reference ApiMark.Core. A readable key, not a hash, lets a user
find and delete the list of a renamed item (`.apimark-manifest-gradual`), and because it depends on
the name only, editing an item's metadata keeps its list.

**ApiMarkTask.HaveDistinctPageLists** (private): Checks, before any item runs, that no two
`ApiMarkOutputs` items would share one page list in one folder. The folder of an item is its
`OutputDir` metadata, otherwise `ApiMarkOutputDir`; a relative folder is resolved against
`GetBaseDirectory`, the directory the tool process starts in, so `api` and
`$(MSBuildProjectDirectory)\api` are the same folder, exactly as the tool will write them. The
folder is compared as a full path (`Path.GetFullPath` of a rooted folder as it is, or of a relative
one joined under the base with a separator, exactly as `Path.Combine(base, folder)` would; `Path.Join`
is not available on netstandard2.0; or the trimmed value when that fails) without a trailing
separator. An item without a folder
writes no pages and is skipped. The page list is `.apimark-manifest-<key>`, or `.apimark-manifest`
for an item without a key. `GetManifestKey` lower-cases every key, so list names are compared
exactly, which is the same as ignoring case. Each item's folder is also resolved once to its
physical path with `GetPhysicalFolder`. The items are grouped by page list; each item is compared
with every earlier item of the same list, and two items conflict exactly when their physical paths
are equal under `FolderComparer`. For the first such pair, it logs the error `ApiMark: the
ApiMarkOutput items '<a>' and '<b>' write to the same folder '<dir>' and would share the page list
'<name>', so each would delete the other's pages. Rename one item (the list is named after its
Include in lower case, with characters other than ASCII letters, digits, '-' and '_' turned into
'-', leading '-' and '_' removed, and cut to 64 characters), or give the items different OutputDir
values.` and returns false. When the two folder paths as written differ under `FolderComparer`, the
folder phrase reads `write to the folders '<dir a>' and '<dir b>', which are one folder through a
symbolic link, junction, or other alias,` instead, and the rest of the message is the same. The message names the
folders as written, not their physical paths, so the user recognizes them. Two items that shared a
list would silently delete each other's pages on every build. Comparing physical paths rejects a
folder reached through a link or another alias and directly, also when the rest of the path does not exist yet,
while two different folders reached through one shared link (a project below `/var`, which links
to `/private/var` on macOS) both run. A folder whose path cannot be resolved is compared as
written, so a failure never gives a conflict error; both items run, and the tool reports its own
error for that path.

**ApiMarkTask.GetPhysicalFolder** (internal static): Returns the physical path of a normalized
output folder: its full path after following every symbolic link and junction on the way. A path
that is not rooted (`NormalizeFolder` keeps an invalid path as written) is returned as is. On Windows
(`RuntimeInformation.IsOSPlatform`), under every runtime (`dotnet build` on .NET and Visual Studio
`MSBuild.exe` on .NET Framework, the usual host of `.vcxproj` builds), it calls
`GetFinalPathOnWindows`, so Windows gives one form for every alias of the deepest existing folder:
symbolic links, junctions, short 8.3 names, substituted and mapped drives, and the case stored on
disk. .NET's `ResolveLinkTarget` is not used on Windows: it returns a link target in long names,
while a plain folder keeps the 8.3 names it was written with (the `C:\Users\RUNNER~1` temporary
folder of GitHub runners), so a folder and a link to it could give different paths and the conflict
could be missed. On Linux and macOS, where the runtime has `FileSystemInfo.ResolveLinkTarget(bool)`
(.NET 6 and later, which runs `dotnet build`), it calls `ResolveLinkComponents`. netstandard2.0
cannot call that method directly, so it is bound once, in a static initializer, by reflection
(`Type.GetMethod("ResolveLinkTarget", Public | Instance, [bool])`) to an open-instance
`Func<FileSystemInfo, bool, FileSystemInfo?>` delegate; the delegate is immutable, so calls from
parallel builds are thread-safe, and a binding failure leaves it null. On a runtime without it
(Mono) the path is used as is. Any `IOException`, `UnauthorizedAccessException`,
`ArgumentException`, `NotSupportedException` or `SecurityException` (an invalid, too long,
unreachable or protected path, a link loop) gives the path as is: a failure never makes two
different paths equal, so it never reports a conflict, and the tool reports its own error when the
item runs. Bind mounts on Linux and macOS are not resolved.

**ApiMarkTask.ResolveLinkComponents** (private static): The Linux and macOS resolver. Splits a
rooted path after its root (`Path.GetPathRoot`) into folder names and walks them from the root. For
each name it checks that the folder exists with `Directory.Exists`. File attributes cannot be used
for this check: the attributes of a missing path are reported as -1, with every flag set, so they
look like a link. The first missing folder, a file, or a broken link ends the walk, and the
remaining names are appended as written, so a folder the tool will create is compared where it will
be. Names are appended with `JoinUnder`, which adds a separator as text, never with `Path.Combine`,
which would discard the folder above a name that looks rooted. An existing folder is passed to
`ResolveLinkTarget(returnFinalTarget: true)`: null means a plain folder, which is kept; otherwise
the final target's full path is resolved again from its root, because on Linux and macOS the
runtime returns the target as stored, whose parent folders may themselves be links. At most
`MaxLinksFollowed` (40, the Linux limit) links are followed for one path; one more throws an
`IOException`, so a link loop gives the path as is (the runtime also throws an `IOException` for
loops it detects itself). The runtime makes a relative link target full by applying `..` to the
text of the path, not by the POSIX rule of going to the parent of the folder a link points to. A
target such as `sub/lnk/../x`, where `lnk` is itself a link, is therefore resolved by its text; such
a target is rare.

**ApiMarkTask.GetFinalPathOnWindows** (internal static): The Windows resolver, used under every
runtime. Climbs from the path with `Path.GetDirectoryName` to the deepest existing folder, collecting
the missing names below it (a path with no existing folder is returned as is). It opens that folder
with Win32 `CreateFileW` (no access rights, all sharing, `OPEN_EXISTING`, `FILE_FLAG_BACKUP_SEMANTICS`
to open a folder; following links) into a `SafeFileHandle`, and asks `GetFinalPathNameByHandleW`
(flags 0: the normalized path with a drive letter) for its final path, which has long names and the
case stored on disk, starting with a `MAX_PATH` buffer and retrying once with the size the first
call reports as needed. An invalid handle, a zero result, or a buffer that is still too small gives
the path as is. The `\\?\UNC\` prefix becomes `\\` and the `\\?\` prefix is removed, and the missing
names are appended with `JoinUnder`, so a name that looks rooted (`C:b`) cannot discard the final
path. Both functions are declared `private static extern` with `CharSet.Unicode` and
`DefaultDllImportSearchPaths(DllImportSearchPath.System32)`; they are only called on Windows, and a
failure is handled by returning the path as is, so the Win32 error code is not read. It is internal
so the unit tests can exercise it directly on Windows.

**ApiMarkTask.FolderComparer** (internal static): The comparer for physical folders:
`StringComparer.OrdinalIgnoreCase` on Windows and macOS (`RuntimeInformation.IsOSPlatform`), whose
default file systems (NTFS, APFS) ignore case, and `StringComparer.Ordinal` elsewhere. A folder that
tells case apart on Windows or macOS can only give a false conflict between items that already share
a list name; a mount that ignores case on Linux (such as a FAT drive) can miss one, as the check rejects
only folders it knows are one.

**ApiMarkTask.GetBaseDirectory** (private): Returns the directory against which relative paths are
resolved: the full path of `ProjectDirectory` when it is set and exists, otherwise the current
directory (which MSBuild sets to the project directory while the task runs). `RunToolProcess`
starts the tool process in this directory (`ProcessStartInfo.WorkingDirectory`), and
`HaveDistinctPageLists` resolves relative output folders against it, so the duplicate check and
the tool always agree on which folder a relative `OutputDir` names.

### Error Handling

A non-zero exit code from the child process is logged as an MSBuild error and causes
Execute to return false, failing the build. If the `dotnet` executable cannot be
found, the task logs a clear error identifying the problem and returns false. If
`ToolDllPath` does not exist, the task logs an error and returns false before
attempting to spawn the process. When `DisableApiMark` is true, `ApiMarkXmlDocPath`
is not set (dotnet language), or `ApiMarkIncludePaths` is not set (cpp language),
the task returns true silently with no side effects. When two `ApiMarkOutput` items would
share one page list in one folder, the task logs an error and returns false before it starts
any process.

### Dependencies

- **Microsoft.Build.Framework** — `ITask`, `IBuildEngine` (provided by the MSBuild
  host; no NuGet reference needed when targeting `netstandard2.0` with the
  appropriate SDK package).
- **Microsoft.Build.Utilities.Core** — `Task` base class, `Log.LogMessage`,
  `Log.LogError`.
- **System.Diagnostics.Process** — BCL; used to spawn the `dotnet` child process
  and capture stdout/stderr.

### Callers

N/A - entry point, called by the MSBuild host environment via the task execution
pipeline when the `AfterTargets="Build"` target fires.
