namespace ApiMark.MSBuild;

using System.Diagnostics;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

/// <summary>
///     MSBuild task that integrates ApiMark documentation generation into any build pipeline.
/// </summary>
/// <remarks>
///     ApiMarkTask fires automatically <c>AfterTargets="Build"</c> for both <c>.csproj</c> SDK-style
///     builds and <c>.vcxproj</c> Visual Studio C++ builds. It translates MSBuild properties into a
///     <c>dotnet ApiMark.Tool.dll &lt;language&gt; [options]</c> child-process invocation and pipes
///     the output and exit code back to the MSBuild build log.
///
///     This task targets <c>netstandard2.0</c> so the same assembly runs under both .NET Framework
///     MSBuild (Visual Studio) and .NET SDK MSBuild (<c>dotnet build</c>). Language generators are
///     intentionally kept out-of-process in <c>ApiMark.Tool</c>, which targets <c>net10.0</c> and may
///     use libraries that do not support <c>netstandard2.0</c>.
///
///     The task is a thin trampoline: it only maps MSBuild properties and items to tool arguments,
///     launches the tool, and relays its output and exit code. It contains no file-system inspection,
///     link handling, or documentation logic; anything that needs those belongs in <c>ApiMark.Tool</c>.
///     The only file-system calls are the ones that locate and launch the tool: the
///     <see cref="ToolDllPath"/> existence check, the <c>dotnet</c> host search
///     (<see cref="ResolveDotNetExe"/>), the choice of the working directory
///     (<see cref="GetBaseDirectory"/>), and the temporary <c>--reference-paths</c> response file
///     (<see cref="CreateResponseFile"/>).
/// </remarks>
public class ApiMarkTask : Task
{
    /// <summary>Language identifier for .NET documentation generation.</summary>
    private const string DotNetLanguage = "dotnet";
    /// <summary>Language identifier for C++ documentation generation.</summary>
    private const string CppLanguage = "cpp";
    /// <summary>
    ///     The literal line prefix <c>ApiMark.Tool</c> writes to stdout for each undocumented API
    ///     item (see <c>Program.ReportDocumentationCoverage</c> in <c>ApiMark.Tool</c>). ApiMark.Tool
    ///     and ApiMark.MSBuild are separate, out-of-process assemblies with no shared project
    ///     reference (see the class remarks), so this prefix is a duplicated plain-text contract
    ///     rather than a shared constant.
    /// </summary>
    private const string UndocumentedLinePrefix = "  [Undocumented] ";
    /// <summary>
    ///     The format of a coded warning line ApiMark.Tool writes to stdout:
    ///     <c>Warning APIMARK&lt;digits&gt;: &lt;message&gt;</c> (see <c>IContext.WriteWarning</c> in
    ///     <c>ApiMark.Core</c>). Group 1 is the code and group 2 the message. A duplicated plain-text
    ///     contract, like <see cref="UndocumentedLinePrefix"/>.
    /// </summary>
    private static readonly System.Text.RegularExpressions.Regex CodedWarningPattern =
        new(@"^Warning (APIMARK\d+): (.*)$", System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    /// <summary>
    ///     The coded warning lines already logged by the current <see cref="Execute"/>, so a warning the
    ///     tool repeats for each output item is logged once. Cleared at the start of
    ///     <see cref="Execute"/>; locked because tool output arrives on thread-pool threads.
    /// </summary>
    private readonly HashSet<string> _loggedCodedWarnings = new(StringComparer.Ordinal);
    /// <summary>
    ///     Largest number of characters in a page list key, mirroring <c>OutputManifest.MaxKeyLength</c>
    ///     in <c>ApiMark.Core</c>; <see cref="GetManifestKey"/> never returns a longer key, so the tool
    ///     always accepts it.
    /// </summary>
    private const int MaxManifestKeyLength = 64;
    /// <summary>
    ///     Gets or sets a value indicating whether documentation generation is suppressed.
    /// </summary>
    /// <remarks>
    ///     When <c>true</c>, Execute returns <c>true</c> immediately with no side effects, allowing
    ///     projects to opt out of documentation generation without removing the NuGet package reference.
    ///     Maps to the <c>$(DisableApiMark)</c> MSBuild property.
    /// </remarks>
    public bool DisableApiMark { get; set; }

    /// <summary>
    ///     Gets or sets the explicit documentation language. When <c>null</c> or empty, the language
    ///     is inferred from <see cref="ProjectExtension"/>.
    /// </summary>
    /// <remarks>
    ///     Accepted values: <c>dotnet</c>, <c>cpp</c>. Maps to the <c>$(ApiMarkLanguage)</c> MSBuild
    ///     property. Leave unset to use automatic language inference.
    /// </remarks>
    public string? ApiMarkLanguage { get; set; }

    /// <summary>
    ///     Gets or sets the MSBuild project file extension, used to infer the language when
    ///     <see cref="ApiMarkLanguage"/> is not set.
    /// </summary>
    /// <remarks>
    ///     Maps to <c>$(MSBuildProjectExtension)</c>. A value of <c>.vcxproj</c> (case-insensitive)
    ///     causes the task to infer the language as <c>cpp</c>; all other extensions infer
    ///     <c>dotnet</c>. Must not be null or empty.
    /// </remarks>
    [Required]
    public string ProjectExtension { get; set; } = string.Empty;

    /// <summary>
    ///     Gets or sets the directory of the MSBuild project, against which relative folders are resolved.
    /// </summary>
    /// <remarks>
    ///     Maps to <c>$(MSBuildProjectDirectory)</c>. The tool process starts in this directory, so it
    ///     resolves a relative <c>--output</c> and every relative <c>--page-list-peer</c> (and every other
    ///     relative path) against it, so the folders it compares are the folders the items write to. Optional — when it is empty or does not exist, the current directory is used, which
    ///     MSBuild sets to the project directory while the task runs.
    /// </remarks>
    public string? ProjectDirectory { get; set; }

    /// <summary>
    ///     Gets or sets the directory where generated Markdown documentation is written.
    /// </summary>
    /// <remarks>
    ///     Maps to <c>$(ApiMarkOutputDir)</c>. When not set, the tool uses its own default output
    ///     directory. Optional — omit the <c>--output</c> flag when this property is empty.
    /// </remarks>
    public string? ApiMarkOutputDir { get; set; }

    /// <summary>
    ///     Gets or sets the visibility filter forwarded to the tool.
    /// </summary>
    /// <remarks>
    ///     Accepted values: <c>Public</c>, <c>PublicAndProtected</c>, <c>All</c>. Maps to
    ///     <c>$(ApiMarkVisibility)</c>. When not set, the tool applies its own default
    ///     (<c>PublicAndProtected</c> for dotnet, <c>Public</c> for cpp and vhdl). Optional — the
    ///     <c>--visibility</c> flag is omitted when this property is empty.
    /// </remarks>
    public string? ApiMarkVisibility { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether members marked <c>[Obsolete]</c> are included
    ///     in the generated documentation.
    /// </summary>
    /// <remarks>
    ///     When <c>true</c>, the <c>--include-obsolete</c> flag is passed to the tool. Maps to
    ///     <c>$(ApiMarkIncludeObsolete)</c>. Defaults to <c>false</c>.
    /// </remarks>
    public bool ApiMarkIncludeObsolete { get; set; }

    /// <summary>
    ///     Gets or sets the path to the compiled .NET assembly to document.
    /// </summary>
    /// <remarks>
    ///     Used for the <c>dotnet</c> language only. Maps to <c>$(ApiMarkAssemblyPath)</c>; the
    ///     <c>.targets</c> file defaults this to <c>$(TargetPath)</c> when not explicitly set.
    /// </remarks>
    public string? ApiMarkAssemblyPath { get; set; }

    /// <summary>
    ///     Gets or sets the path to the compiler-generated XML documentation file.
    /// </summary>
    /// <remarks>
    ///     Used for the <c>dotnet</c> language only. Maps to <c>$(ApiMarkXmlDocPath)</c>; the
    ///     <c>.targets</c> file defaults this to <c>$(DocumentationFile)</c> when not explicitly
    ///     set. When empty and the language is <c>dotnet</c>, the task skips generation gracefully
    ///     and returns <c>true</c>.
    /// </remarks>
    public string? ApiMarkXmlDocPath { get; set; }

    /// <summary>
    ///     Gets or sets the semicolon-separated list of wildcard patterns identifying namespaces
    ///     and types to exclude from generated documentation.
    /// </summary>
    /// <remarks>
    ///     Used for the <c>dotnet</c> language only. Maps to <c>$(ApiMarkExclude)</c>.
    ///     Each semicolon-delimited entry is forwarded as an individual <c>--exclude</c> flag.
    ///     Each entry may contain <c>*</c> as a wildcard matching any sequence of characters and
    ///     is matched against full namespace and type names (e.g. <c>Antlr4.*</c>).
    ///     Optional — when empty, nothing is excluded.
    /// </remarks>
    public string? ApiMarkExclude { get; set; }

    /// <summary>
    ///     Gets or sets the semicolon-separated list of referenced assembly DLL paths used to
    ///     resolve cross-assembly <c>&lt;inheritdoc /&gt;</c> targets.
    /// </summary>
    /// <remarks>
    ///     Used for the <c>dotnet</c> language only. Maps to <c>$(ApiMarkReferencePaths)</c>.
    ///     Each semicolon-delimited entry is forwarded as an individual <c>--reference-paths</c>
    ///     flag; used to resolve cross-assembly <c>&lt;inheritdoc /&gt;</c> against referenced
    ///     (including NuGet) assemblies. Optional — when empty, external
    ///     <c>&lt;inheritdoc /&gt;</c> targets are not resolved (unchanged prior behavior). The
    ///     <c>.targets</c> file auto-populates this from <c>@(ReferencePath)</c> when not
    ///     explicitly set.
    /// </remarks>
    public string? ApiMarkReferencePaths { get; set; }

    /// <summary>
    ///     Gets or sets the semicolon-separated list of <c>Assembly=path</c> pairs mapping a
    ///     referenced assembly to the location of its generated ApiMark documentation.
    /// </summary>
    /// <remarks>
    ///     Used for the <c>dotnet</c> language only. Maps to <c>$(ApiMarkExternalLinks)</c>. Each
    ///     entry is forwarded as an individual <c>--external-link</c> argument. The path is relative
    ///     to this project's API output root or an <c>http(s)</c> base URL. Optional — when empty,
    ///     external types are listed in the External Types table only.
    /// </remarks>
    public string? ApiMarkExternalLinks { get; set; }

    /// <summary>
    ///     Gets or sets an explicit version substituted for the <c>{version}</c> token in
    ///     <see cref="ApiMarkExternalLinks"/> values. Maps to <c>$(ApiMarkLinkVersion)</c>.
    /// </summary>
    /// <remarks>
    ///     Optional. When empty, <see cref="ApiMarkPackageVersion"/> is used first and
    ///     <see cref="ApiMarkProjectVersion"/> second.
    /// </remarks>
    public string? ApiMarkLinkVersion { get; set; }

    /// <summary>
    ///     Gets or sets the evaluated <c>$(PackageVersion)</c> of the project. Takes precedence over
    ///     <see cref="ApiMarkProjectVersion"/> when resolving the <c>{version}</c> link token.
    /// </summary>
    public string? ApiMarkPackageVersion { get; set; }

    /// <summary>
    ///     Gets or sets the evaluated <c>$(Version)</c> of the project. Used for the <c>{version}</c>
    ///     link token only when neither <see cref="ApiMarkLinkVersion"/> nor
    ///     <see cref="ApiMarkPackageVersion"/> is set.
    /// </summary>
    public string? ApiMarkProjectVersion { get; set; }

    /// <summary>
    ///     Gets or sets the visibility tier at which XML doc <c>&lt;summary&gt;</c> coverage is
    ///     enforced.
    /// </summary>
    /// <remarks>
    ///     Used for the <c>dotnet</c> and <c>cpp</c> languages. Maps to <c>$(ApiMarkEnforceDocs)</c>.
    ///     Accepted values: <c>Public</c>, <c>PublicAndProtected</c>, <c>All</c>. Optional — when
    ///     not set, the <c>--enforce-docs</c> flag is omitted and enforcement stays disabled
    ///     (this is a brand-new opt-in feature, so its absence must never change existing build
    ///     behavior). VHDL enforcement is CLI-only — <c>ApiMarkTask</c> has no VHDL language
    ///     support at all today, so this property has no effect for VHDL builds; use the
    ///     <c>ApiMark.Tool</c> CLI directly for VHDL documentation-coverage enforcement. Also
    ///     gates whether <see cref="LogToolOutputLine"/> elevates <c>[Undocumented]</c> findings
    ///     to real MSBuild warnings/errors.
    /// </remarks>
    public string? ApiMarkEnforceDocs { get; set; }

    /// <summary>
    ///     Gets or sets the severity applied when documentation-coverage enforcement finds
    ///     undocumented items.
    /// </summary>
    /// <remarks>
    ///     Used for the <c>dotnet</c> and <c>cpp</c> languages, and only takes effect when
    ///     <see cref="ApiMarkEnforceDocs"/> is also set. Maps to
    ///     <c>$(ApiMarkEnforceDocsSeverity)</c>. Accepted values: <c>Warning</c>, <c>Error</c>.
    ///     Optional — when not set, the <c>--enforce-docs-severity</c> flag is omitted and the
    ///     tool applies its own default of <c>Warning</c>. Has no effect for VHDL builds (see
    ///     <see cref="ApiMarkEnforceDocs"/>). Also determines whether
    ///     <see cref="LogToolOutputLine"/> elevates <c>[Undocumented]</c> findings to
    ///     <c>Log.LogWarning</c> or <c>Log.LogError</c>.
    /// </remarks>
    public string? ApiMarkEnforceDocsSeverity { get; set; }

    /// <summary>
    ///     Gets or sets the semicolon-separated list of include directory paths for C++ documentation.
    /// </summary>
    /// <remarks>
    ///     Used for the <c>cpp</c> language only. Maps to <c>$(ApiMarkIncludePaths)</c>.
    ///     Each semicolon-delimited entry is forwarded as an individual <c>--includes</c> flag;
    ///     all entries are passed to Clang as <c>-I</c> paths and serve as the base directories
    ///     for the default header glob when <see cref="ApiMarkApiHeaders"/> is not set.
    /// </remarks>
    public string? ApiMarkIncludePaths { get; set; }

    /// <summary>Gets or sets the library name for the C++ documentation root heading.</summary>
    /// <remarks>
    ///     Used for the <c>cpp</c> language only. Maps to <c>$(ApiMarkLibraryName)</c>; the
    ///     <c>.targets</c> file defaults this to <c>$(MSBuildProjectName)</c>.
    /// </remarks>
    public string? ApiMarkLibraryName { get; set; }

    /// <summary>Gets or sets an optional description for the library api.md introduction.</summary>
    /// <remarks>
    ///     Used for both the <c>dotnet</c> and <c>cpp</c> languages. Maps to
    ///     <c>$(ApiMarkLibraryDescription)</c>. Optional — omitted when empty. For <c>dotnet</c>,
    ///     an explicit value takes precedence over the assembly's compiled
    ///     <c>AssemblyDescriptionAttribute</c>.
    /// </remarks>
    public string? ApiMarkLibraryDescription { get; set; }

    /// <summary>Gets or sets the path of a Markdown file whose content is the api.md landing text.</summary>
    /// <remarks>
    ///     Used for both the <c>dotnet</c> and <c>cpp</c> languages. Maps to
    ///     <c>$(ApiMarkLibraryDescriptionFile)</c> and is forwarded as <c>--library-description-file</c>;
    ///     omitted when empty. A relative path is resolved by the tool against its working directory,
    ///     which is the project directory (see <see cref="GetBaseDirectory"/>). Setting it together with
    ///     <see cref="ApiMarkLibraryDescription"/> is an error the tool reports; the task forwards both
    ///     and leaves that check to the tool.
    /// </remarks>
    public string? ApiMarkLibraryDescriptionFile { get; set; }

    /// <summary>Gets or sets the namespace doc files: Markdown files that give the text of namespace pages.</summary>
    /// <remarks>
    ///     Used for both the <c>dotnet</c> and <c>cpp</c> languages. Maps to the <c>ApiMarkNamespaceDocs</c>
    ///     item group. Each item's <c>Include</c> is the Markdown file and its required <c>Namespace</c>
    ///     metadata the namespace it documents (<c>Foo.Bar</c> for .NET, <c>foo::bar</c> for C++). Each is
    ///     forwarded as <c>--namespace-doc Namespace=FullPath</c>, so a relative <c>Include</c> is relative
    ///     to the project, as MSBuild resolves it. An item without <c>Namespace</c> fails the build in
    ///     <see cref="Execute"/>; every other check (a namespace given twice, a missing file, a namespace
    ///     also documented another way) is left to the tool.
    /// </remarks>
    public Microsoft.Build.Framework.ITaskItem[]? ApiMarkNamespaceDocs { get; set; }

    /// <summary>Gets or sets semicolon-separated preprocessor definitions for the Clang parser.</summary>
    /// <remarks>
    ///     Used for the <c>cpp</c> language only. Maps to <c>$(ApiMarkDefines)</c>.
    ///     Semicolons are converted to commas for the <c>--defines</c> tool argument.
    /// </remarks>
    public string? ApiMarkDefines { get; set; }

    /// <summary>Gets or sets the C++ language standard passed to Clang.</summary>
    /// <remarks>
    ///     Used for the <c>cpp</c> language only. Maps to <c>$(ApiMarkCppStandard)</c>.
    ///     Accepted values: <c>c++14</c>, <c>c++17</c>, <c>c++20</c>, <c>c++23</c>.
    ///     Optional — omitted when empty; the tool defaults to <c>c++17</c>.
    /// </remarks>
    public string? ApiMarkCppStandard { get; set; }

    /// <summary>Gets or sets the path to the clang executable for C++ documentation generation.</summary>
    /// <remarks>
    ///     Used for the <c>cpp</c> language only. Maps to <c>$(ApiMarkClangPath)</c>.
    ///     Optional — when empty, clang is located automatically via PATH, xcrun (macOS), or
    ///     vswhere (Windows).
    /// </remarks>
    public string? ApiMarkClangPath { get; set; }

    /// <summary>Gets or sets the clang subprocess timeout, in milliseconds, for C++ documentation generation.</summary>
    /// <remarks>
    ///     Used for the <c>cpp</c> language only. Maps to <c>$(ApiMarkClangTimeoutMs)</c>.
    ///     Optional — when empty, the tool falls back to the <c>APIMARK_CLANG_TIMEOUT_MS</c>
    ///     environment variable, then its built-in 120000ms (2 minute) default.
    /// </remarks>
    public string? ApiMarkClangTimeoutMs { get; set; }

    /// <summary>Gets or sets the semicolon-separated arguments passed to clang for C++ documentation generation.</summary>
    /// <remarks>
    ///     Used for the <c>cpp</c> language only. Maps to <c>$(ApiMarkClangArgs)</c>. Each trimmed,
    ///     non-empty entry is forwarded as one <c>--clang-arg</c> argument, in order, and the tool
    ///     passes it to clang verbatim after its own arguments (for example
    ///     <c>--target=arm-none-eabi;-Wall</c>). Entries may start with <c>-</c>; a leading
    ///     <c>@</c> is escaped like every other forwarded value. An entry cannot contain <c>;</c>,
    ///     because MSBuild uses it as the list separator. Optional — omitted when empty.
    /// </remarks>
    public string? ApiMarkClangArgs { get; set; }

    /// <summary>Gets or sets the semicolon-separated, order-preserved list of glob and exclusion pattern strings for C++ header selection.</summary>
    /// <remarks>
    ///     Used for the <c>cpp</c> language only. Maps to <c>$(ApiMarkApiHeaders)</c>.
    ///     Entries are forwarded as individual <c>--api-headers</c> flags in the order they appear.
    ///     Entries with a <c>!</c> prefix are exclusion patterns; entries without are include
    ///     patterns. Gitignore semantics apply: the last matching pattern wins, enabling
    ///     include/exclude/re-include sequences.
    ///     Optional — when empty, all headers under <c>$(ApiMarkIncludePaths)</c> with recognized
    ///     C++ header extensions are documented.
    /// </remarks>
    public string? ApiMarkApiHeaders { get; set; }

    /// <summary>
    ///     Gets or sets the output format forwarded to the tool.
    /// </summary>
    /// <remarks>
    ///     Accepted values: <c>gradual</c>, <c>single-file</c>. Maps to <c>$(ApiMarkFormat)</c>.
    ///     When not set, the tool applies its own default (<c>gradual</c>).
    ///     Optional — omit the <c>--format</c> flag when this property is empty.
    /// </remarks>
    public string? ApiMarkFormat { get; set; }

    /// <summary>
    ///     Gets or sets the text of the top heading forwarded to the tool.
    /// </summary>
    /// <remarks>
    ///     Maps to <c>$(ApiMarkTitle)</c> and is passed as <c>--title</c>. It replaces the default
    ///     <c>{library name} API Reference</c> heading in both output formats. Optional — the
    ///     <c>--title</c> flag is omitted when this property is empty.
    /// </remarks>
    public string? ApiMarkTitle { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether the top heading of single-file output is left out.
    /// </summary>
    /// <remarks>
    ///     When <c>true</c>, the <c>--no-title</c> flag is passed to the tool, which leaves out the
    ///     top heading of single-file output and moves every other heading up one level. Maps to
    ///     <c>$(ApiMarkNoTitle)</c>. Defaults to <c>false</c>.
    /// </remarks>
    public bool ApiMarkNoTitle { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether members of single-file output are written as
    ///     compact entries instead of headings.
    /// </summary>
    /// <remarks>
    ///     When <c>true</c>, the <c>--compact-members</c> flag is passed to the tool, which keeps
    ///     namespaces and types as headings and writes members as anchored bold entries, so a table
    ///     of contents lists namespaces and types only. Maps to <c>$(ApiMarkCompactMembers)</c>.
    ///     Defaults to <c>false</c>.
    /// </remarks>
    public bool ApiMarkCompactMembers { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether pages an earlier build wrote, but this build does
    ///     not write again, are kept instead of deleted.
    /// </summary>
    /// <remarks>
    ///     When <c>true</c>, the <c>--keep-stale-pages</c> flag is passed to the tool, which then
    ///     deletes nothing but still lists every page it wrote, so a later build without the flag can
    ///     remove the stale ones. Intended for output folders that several projects share on purpose
    ///     (the <c>ApiMarkOutput</c> items of one project may share a folder without it, because each
    ///     keeps its own page list). Maps to <c>$(ApiMarkKeepStalePages)</c>. Defaults to <c>false</c>.
    /// </remarks>
    public bool ApiMarkKeepStalePages { get; set; }

    /// <summary>
    ///     Gets or sets an optional list of named output configurations for multi-format generation.
    /// </summary>
    /// <remarks>
    ///     Maps to the <c>ApiMarkOutput</c> item group. Each item may carry <c>OutputDir</c>,
    ///     <c>Format</c>, and <c>Visibility</c> metadata. When this collection is non-empty,
    ///     the task spawns one child process per item instead of the single-invocation path.
    ///     When empty or absent, the task uses the scalar <see cref="ApiMarkOutputDir"/>,
    ///     <see cref="ApiMarkVisibility"/>, and <see cref="ApiMarkFormat"/> properties.
    ///     Each item's name (its <c>Include</c>) gives its own page list in the output folder (see
    ///     <see cref="GetManifestKey"/>), so items that share a folder keep each other's pages. Each item's
    ///     run is told the folders of the other items whose names give the same list
    ///     (<c>--page-list-peer</c>, see <see cref="GetPageListPeers"/>), and fails before it writes
    ///     anything when one of them is, after links, its own folder, so two items never share one list
    ///     in one folder.
    /// </remarks>
    public Microsoft.Build.Framework.ITaskItem[]? ApiMarkOutputs { get; set; }

    /// <summary>
    ///     Gets or sets the full path to <c>ApiMark.Tool.dll</c> bundled inside the NuGet package.
    /// </summary>
    /// <remarks>
    ///     Set by the <c>.targets</c> file to the <c>tools/net10.0/ApiMark.Tool.dll</c> location
    ///     inside the installed NuGet package. Must not be overridden by project authors. Must not be
    ///     null or empty.
    /// </remarks>
    [Required]
    public string ToolDllPath { get; set; } = string.Empty;

    /// <summary>
    ///     Determines the documentation language to use, inferring from the project extension when
    ///     <see cref="ApiMarkLanguage"/> is not explicitly set.
    /// </summary>
    /// <returns>
    ///     <c>"dotnet"</c> for SDK-style projects; <c>"cpp"</c> when
    ///     <see cref="ProjectExtension"/> is <c>.vcxproj</c> (case-insensitive); the explicit value
    ///     of <see cref="ApiMarkLanguage"/> when set.
    /// </returns>
    internal string ResolveLanguage()
    {
        // Use the explicitly-configured language if provided
        if (!string.IsNullOrEmpty(ApiMarkLanguage))
        {
            return ApiMarkLanguage!;
        }

        // Infer from project extension: .vcxproj → cpp, all others → dotnet
        if (string.Equals(ProjectExtension, ".vcxproj", StringComparison.OrdinalIgnoreCase))
        {
            return "cpp";
        }

        return DotNetLanguage;
    }

    /// <summary>
    ///     Builds the argument list for <c>ApiMark.Tool.dll</c> based on the resolved language
    ///     and the current property values.
    /// </summary>
    /// <param name="language">
    ///     The resolved language; <c>"dotnet"</c> or <c>"cpp"</c>. Must not be null or empty.
    ///     Throws <see cref="InvalidOperationException"/> for any other value.
    /// </param>
    /// <returns>
    ///     An ordered list of individual arguments to pass to <c>dotnet ApiMark.Tool.dll</c>,
    ///     starting with the language subcommand. Each element is an unquoted value; callers
    ///     must add them via <c>ProcessStartInfo.ArgumentList</c> so that the runtime applies
    ///     correct OS-level quoting.
    /// </returns>
    internal IReadOnlyList<string> BuildArguments(string language)
    {
        var args = new List<string>();

        if (language == DotNetLanguage)
        {
            AppendDotNetArguments(args);
        }
        else if (language == CppLanguage)
        {
            AppendCppArguments(args);
        }
        else
        {
            throw new InvalidOperationException($"Unsupported language: '{language}'.");
        }

        AppendCommonArguments(args);

        return args;
    }

    /// <summary>
    ///     Appends the .NET-specific CLI arguments to <paramref name="args"/>, including the
    ///     language subcommand (<c>dotnet</c>), <c>--assembly</c>, <c>--xml-doc</c>, any
    ///     configured <c>--exclude</c> patterns, any configured <c>--reference-paths</c> entries,
    ///     and an optional <c>--library-description</c> or <c>--library-description-file</c>.
    /// </summary>
    /// <param name="args">The argument list being built by <see cref="BuildArguments"/>.</param>
    private void AppendDotNetArguments(List<string> args)
    {
        // Assembly and XML doc paths are both required for .NET documentation
        args.Add(DotNetLanguage);
        args.Add("--assembly");
        args.Add(EscapeLeadingAt(ApiMarkAssemblyPath ?? string.Empty));
        args.Add("--xml-doc");
        args.Add(EscapeLeadingAt(ApiMarkXmlDocPath ?? string.Empty));

        // Emit one --exclude flag per pattern entry — each semicolon-delimited entry becomes
        // a separate repeatable --exclude argument
        AppendDelimitedRepeatableArgs(args, "--exclude", ApiMarkExclude);

        // Emit one --reference-paths flag per entry — each semicolon-delimited entry becomes
        // a separate repeatable --reference-paths argument used to resolve cross-assembly
        // <inheritdoc/> targets
        AppendDelimitedRepeatableArgs(args, "--reference-paths", ApiMarkReferencePaths);
        AppendDelimitedRepeatableArgs(args, "--external-link", ExpandVersionToken(ApiMarkExternalLinks));

        // Optional library description — shared with cpp (see AppendCppArguments); an explicit
        // value overrides the assembly's compiled AssemblyDescriptionAttribute
        AppendOptionalArg(args, "--library-description", ApiMarkLibraryDescription);
        AppendOptionalArg(args, "--library-description-file", ApiMarkLibraryDescriptionFile);
        AppendNamespaceDocArgs(args);

        // Forward documentation-coverage enforcement options — shared with cpp (see
        // AppendCppArguments); mirrors how ApiMarkExclude is dotnet-only
        AppendOptionalArg(args, "--enforce-docs", ApiMarkEnforceDocs);
        AppendOptionalArg(args, "--enforce-docs-severity", ApiMarkEnforceDocsSeverity);
    }

    /// <summary>
    ///     Appends all C++ specific CLI arguments to <paramref name="args"/>, including the
    ///     <c>cpp</c> language subcommand and all optional C++ flags
    ///     (<c>--includes</c>, <c>--api-headers</c>, <c>--library-name</c>,
    ///     <c>--library-description</c>, <c>--library-description-file</c>, <c>--defines</c>, <c>--cpp-standard</c>,
    ///     <c>--clang-path</c>, <c>--clang-timeout-ms</c>, <c>--clang-arg</c>).
    /// </summary>
    /// <param name="args">The argument list being built by <see cref="BuildArguments"/>.</param>
    private void AppendCppArguments(List<string> args)
    {
        args.Add("cpp");

        // Emit one --includes flag per path entry — each semicolon-delimited entry becomes
        // a separate repeatable --includes argument so paths with spaces are unambiguous
        AppendDelimitedRepeatableArgs(args, "--includes", ApiMarkIncludePaths);

        // Emit one --api-headers flag per pattern entry, order-preserved including ! exclusion patterns
        AppendDelimitedRepeatableArgs(args, "--api-headers", ApiMarkApiHeaders);

        // Library name (defaults to project name via .targets)
        AppendOptionalArg(args, "--library-name", ApiMarkLibraryName);

        // Optional library description, inline or from a Markdown file, and namespace doc files
        AppendOptionalArg(args, "--library-description", ApiMarkLibraryDescription);
        AppendOptionalArg(args, "--library-description-file", ApiMarkLibraryDescriptionFile);
        AppendNamespaceDocArgs(args);

        // Preprocessor defines — semicolons converted to commas
        if (!string.IsNullOrEmpty(ApiMarkDefines))
        {
            AppendOptionalArg(args, "--defines", ApiMarkDefines!.Replace(';', ','));
        }

        // C++ standard
        AppendOptionalArg(args, "--cpp-standard", ApiMarkCppStandard);

        // Optional: explicit clang path
        AppendOptionalArg(args, "--clang-path", ApiMarkClangPath);

        // Optional: clang subprocess timeout override
        AppendOptionalArg(args, "--clang-timeout-ms", ApiMarkClangTimeoutMs);

        // Optional: extra clang arguments — one --clang-arg flag per entry, order-preserved
        AppendDelimitedRepeatableArgs(args, "--clang-arg", ApiMarkClangArgs);

        // Forward documentation-coverage enforcement options — now supported for cpp as well
        // as dotnet, mirroring AppendDotNetArguments's block.
        AppendOptionalArg(args, "--enforce-docs", ApiMarkEnforceDocs);
        AppendOptionalArg(args, "--enforce-docs-severity", ApiMarkEnforceDocsSeverity);
    }

    /// <summary>
    ///     Appends one <c>--namespace-doc Namespace=FullPath</c> pair to <paramref name="args"/> for each
    ///     <see cref="ApiMarkNamespaceDocs"/> item that has <c>Namespace</c> metadata, in item order.
    /// </summary>
    /// <remarks>
    ///     The namespace is trimmed; the path is the item's <c>FullPath</c>, so it does not depend on the
    ///     tool's working directory. An item without <c>Namespace</c> is skipped here;
    ///     <see cref="Execute"/> fails the build for it before the tool runs.
    /// </remarks>
    /// <param name="args">The argument list being built.</param>
    private void AppendNamespaceDocArgs(List<string> args)
    {
        foreach (var item in ApiMarkNamespaceDocs ?? Array.Empty<Microsoft.Build.Framework.ITaskItem>())
        {
            var namespaceName = item.GetMetadata("Namespace")?.Trim();
            if (string.IsNullOrEmpty(namespaceName))
            {
                continue;
            }

            args.Add("--namespace-doc");
            args.Add(EscapeLeadingAt($"{namespaceName}={item.GetMetadata("FullPath")}"));
        }
    }

    /// <summary>
    ///     Logs an error for each <see cref="ApiMarkNamespaceDocs"/> item without <c>Namespace</c>
    ///     metadata, naming the item.
    /// </summary>
    /// <returns><see langword="true"/> when every item has a namespace.</returns>
    private bool ValidateNamespaceDocItems()
    {
        var valid = true;
        foreach (var item in ApiMarkNamespaceDocs ?? Array.Empty<Microsoft.Build.Framework.ITaskItem>())
        {
            if (string.IsNullOrWhiteSpace(item.GetMetadata("Namespace")))
            {
                Log.LogError(
                    $"ApiMark: ApiMarkNamespaceDocs item '{item.ItemSpec}' has no Namespace metadata; " +
                    "set Namespace to the namespace the file documents.");
                valid = false;
            }
        }

        return valid;
    }

    /// <summary>
    ///     Resolves the version substituted for the <c>{version}</c> link token: an explicit
    ///     <see cref="ApiMarkLinkVersion"/> first, then <see cref="ApiMarkPackageVersion"/>, then
    ///     <see cref="ApiMarkProjectVersion"/>.
    /// </summary>
    /// <returns>The version text, or <see langword="null"/> when none of the three is set.</returns>
    internal string? ResolveLinkVersion()
    {
        var candidate = new[] { ApiMarkLinkVersion, ApiMarkPackageVersion, ApiMarkProjectVersion }
            .FirstOrDefault(c => !string.IsNullOrWhiteSpace(c));
        return candidate?.Trim();
    }

    /// <summary>
    ///     Replaces every <c>{version}</c> token in <paramref name="delimitedValue"/> with
    ///     <see cref="ResolveLinkVersion"/>; the value is returned unchanged when no version is set.
    /// </summary>
    /// <param name="delimitedValue">The raw semicolon-delimited external-link value.</param>
    /// <returns>The value with the token expanded.</returns>
    private string? ExpandVersionToken(string? delimitedValue)
    {
        var version = ResolveLinkVersion();
        if (string.IsNullOrEmpty(delimitedValue) || version is null)
        {
            return delimitedValue;
        }

        return delimitedValue!.Replace("{version}", version);
    }

    /// <summary>
    ///     Logs a build warning when external links are configured and the project sets both
    ///     <c>PackageVersion</c> and <c>Version</c> to different values.
    /// </summary>
    /// <remarks>
    ///     <c>dotnet pack -p:PackageVersion=1.2.3</c> leaves <c>Version</c> at its default
    ///     (<c>1.0.0</c>), so a mapping that references the wrong property yields dead links. The
    ///     <c>{version}</c> token prefers <c>PackageVersion</c> unless <c>ApiMarkLinkVersion</c> is
    ///     set, in which case the user has already chosen and no warning is logged.
    /// </remarks>
    internal void LogVersionMismatchWarning()
    {
        if (string.IsNullOrWhiteSpace(ApiMarkExternalLinks) ||
            !string.IsNullOrWhiteSpace(ApiMarkLinkVersion) ||
            string.IsNullOrWhiteSpace(ApiMarkPackageVersion) ||
            string.IsNullOrWhiteSpace(ApiMarkProjectVersion) ||
            string.Equals(ApiMarkPackageVersion!.Trim(), ApiMarkProjectVersion!.Trim(), StringComparison.Ordinal))
        {
            return;
        }

        Log.LogWarning(
            $"ApiMark: PackageVersion '{ApiMarkPackageVersion}' differs from Version '{ApiMarkProjectVersion}'. " +
            "The {version} token in ApiMarkExternalLinks uses PackageVersion; set ApiMarkLinkVersion to override.");
    }

    /// <summary>
    ///     Splits <paramref name="delimitedValue"/> on <c>;</c>, trims each entry, and appends
    ///     <paramref name="flagName"/> followed by the entry for every non-empty result —
    ///     producing one repeatable CLI flag occurrence per entry.
    /// </summary>
    /// <param name="args">The argument list being built.</param>
    /// <param name="flagName">The repeatable CLI flag name (e.g. <c>--includes</c>).</param>
    /// <param name="delimitedValue">The raw semicolon-delimited value, or <see langword="null"/>/empty when absent.</param>
    private static void AppendDelimitedRepeatableArgs(List<string> args, string flagName, string? delimitedValue)
    {
        if (string.IsNullOrEmpty(delimitedValue))
        {
            return;
        }

        // Manually trim each entry — StringSplitOptions.TrimEntries is not
        // available in netstandard2.0 which this assembly targets
        foreach (var entry in delimitedValue!.Split(';').Select(e => e.Trim()))
        {
            if (string.IsNullOrEmpty(entry))
            {
                continue;
            }

            args.Add(flagName);
            args.Add(EscapeLeadingAt(entry));
        }
    }

    /// <summary>
    ///     Appends <paramref name="flagName"/> followed by <paramref name="value"/> when
    ///     <paramref name="value"/> is non-null and non-empty; a no-op otherwise.
    /// </summary>
    /// <param name="args">The argument list being built.</param>
    /// <param name="flagName">The CLI flag name (e.g. <c>--library-name</c>).</param>
    /// <param name="value">The optional value, or <see langword="null"/>/empty when absent.</param>
    private static void AppendOptionalArg(List<string> args, string flagName, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        args.Add(flagName);
        args.Add(EscapeLeadingAt(value!));
    }

    /// <summary>
    ///     Escapes <paramref name="value"/> for safe forwarding as a single <c>ApiMark.Tool</c>
    ///     CLI argument value. <c>Context.ExpandResponseFileArguments</c> treats any top-level
    ///     argument starting with a literal <c>@</c> as either a response-file reference (a
    ///     single leading <c>@</c>) or an escaped literal (a leading <c>@@</c>) — a convention
    ///     this task's own generated response file (see <see cref="PrepareArgumentsForProcess"/>)
    ///     relies on. Because this task forwards MSBuild property/item values verbatim, a
    ///     caller-supplied value that happens to legitimately start with <c>@</c> (for example an
    ///     unusual path, library name, or description) must be escaped here as <c>@@rest</c> so
    ///     it round-trips back to its original literal value on the receiving end instead of
    ///     being misinterpreted as a response-file token.
    /// </summary>
    /// <param name="value">The raw value to escape.</param>
    /// <returns>
    ///     <paramref name="value"/> unchanged, unless it starts with <c>@</c>, in which case an
    ///     extra leading <c>@</c> is prefixed.
    /// </returns>
    private static string EscapeLeadingAt(string value) =>
        value.Length > 0 && value[0] == '@' ? "@" + value : value;

    /// <summary>
    ///     Appends the common output, visibility, and heading arguments to <paramref name="args"/>,
    ///     shared by both the .NET and C++ language paths: <c>--output</c>,
    ///     <c>--visibility</c>, <c>--include-obsolete</c>, <c>--format</c>, <c>--title</c>,
    ///     <c>--no-title</c>, <c>--compact-members</c>, and <c>--keep-stale-pages</c>.
    /// </summary>
    /// <param name="args">The argument list being built by <see cref="BuildArguments"/>.</param>
    private void AppendCommonArguments(List<string> args)
    {
        // Optional: output directory
        AppendOptionalArg(args, "--output", ApiMarkOutputDir);

        // Optional: visibility filter
        AppendOptionalArg(args, "--visibility", ApiMarkVisibility);

        // Optional: include obsolete members
        if (ApiMarkIncludeObsolete)
        {
            args.Add("--include-obsolete");
        }

        // Optional: output format
        AppendOptionalArg(args, "--format", ApiMarkFormat);

        // Optional: top heading text, or no top heading in single-file output
        AppendOptionalArg(args, "--title", ApiMarkTitle);
        if (ApiMarkNoTitle)
        {
            args.Add("--no-title");
        }

        // Optional: members of a single file as compact entries instead of headings
        if (ApiMarkCompactMembers)
        {
            args.Add("--compact-members");
        }

        // Optional: keep the pages of removed items instead of deleting them
        if (ApiMarkKeepStalePages)
        {
            args.Add("--keep-stale-pages");
        }
    }

    /// <summary>
    ///     Builds the argument list for a named output item from the <c>ApiMarkOutput</c> item group,
    ///     overriding scalar output, visibility, and format values with item metadata, naming the
    ///     item's own page list with <c>--manifest-key</c>, and passing the folder of every other item
    ///     with the same page list with <c>--page-list-peer</c>.
    /// </summary>
    /// <remarks>
    ///     The key comes from the item's name only (see <see cref="GetManifestKey"/>), so editing an
    ///     item's <c>Format</c>, <c>Visibility</c>, or <c>OutputDir</c> keeps its page list. An item
    ///     whose name gives no key passes no <c>--manifest-key</c> and uses the plain page list. The
    ///     peers (see <see cref="GetPageListPeers"/>) follow the key, so the tool can refuse to run when
    ///     another item would share the page list in the same folder. The scalar properties are always
    ///     restored, even when building the arguments fails.
    /// </remarks>
    /// <param name="language">Resolved language string (<c>"dotnet"</c> or <c>"cpp"</c>).</param>
    /// <param name="outputItem">The MSBuild item providing per-output metadata.</param>
    /// <returns>An ordered list of arguments for the child process invocation.</returns>
    internal IReadOnlyList<string> BuildArgumentsForOutput(string language, Microsoft.Build.Framework.ITaskItem outputItem)
    {
        // The peers are found before the scalar properties are overridden for this item
        var peers = GetPageListPeers(outputItem);

        // Override scalar properties for this invocation
        var savedOutputDir = ApiMarkOutputDir;
        var savedVisibility = ApiMarkVisibility;
        var savedFormat = ApiMarkFormat;

        try
        {
            var itemOutputDir = outputItem.GetMetadata("OutputDir");
            var itemVisibility = outputItem.GetMetadata("Visibility");
            var itemFormat = outputItem.GetMetadata("Format");

            if (!string.IsNullOrEmpty(itemOutputDir))
            {
                ApiMarkOutputDir = itemOutputDir;
            }

            if (!string.IsNullOrEmpty(itemVisibility))
            {
                ApiMarkVisibility = itemVisibility;
            }

            if (!string.IsNullOrEmpty(itemFormat))
            {
                ApiMarkFormat = itemFormat;
            }

            // Name the item's own page list, so items sharing a folder keep each other's pages
            var args = new List<string>(BuildArguments(language));
            var key = GetManifestKey(outputItem.ItemSpec);
            if (key != null)
            {
                args.Add("--manifest-key");
                args.Add(key);
            }

            // Name the folders of the other items with the same page list, so the tool fails before it
            // writes anything when one of them is its own folder
            foreach (var peer in peers)
            {
                args.Add("--page-list-peer");
                args.Add(peer);
            }

            return args;
        }
        finally
        {
            ApiMarkOutputDir = savedOutputDir;
            ApiMarkVisibility = savedVisibility;
            ApiMarkFormat = savedFormat;
        }
    }

    /// <summary>
    ///     Derives the page list key of an <c>ApiMarkOutput</c> item from its name (<c>Include</c>).
    /// </summary>
    /// <remarks>
    ///     A readable key (<c>.apimark-manifest-gradual</c> rather than a hash) lets a user find and
    ///     delete the list of a renamed item. The key depends only on the name, so it stays the same
    ///     when the item's metadata changes. The result always satisfies the tool's key rule: the name
    ///     is trimmed, ASCII <c>A-Z</c> are lower-cased, every character other than <c>a-z</c>,
    ///     <c>0-9</c>, <c>-</c> and <c>_</c> (including every non-ASCII letter) becomes <c>-</c>, leading
    ///     <c>-</c> and <c>_</c> are removed (so the key starts with a letter or digit and is never taken
    ///     for an option), and the key is cut to <see cref="MaxManifestKeyLength"/> characters. Only
    ///     ASCII letters are lower-cased, by hand rather than with culture or Unicode case rules, so the
    ///     key is the same under every culture and globalization mode (.NET Framework MSBuild and
    ///     <c>dotnet build</c> give the same key, and an item keeps its list in both). Examples:
    ///     <c>Single File</c> gives <c>single-file</c>, <c>docs/api.v2</c> gives <c>docs-api-v2</c>.
    ///     Stateless and thread-safe.
    /// </remarks>
    /// <param name="itemSpec">The item's name; may be null or empty.</param>
    /// <returns>
    ///     The key, or <see langword="null"/> when <paramref name="itemSpec"/> is null, empty, or white
    ///     space, or contains no ASCII letter or digit (for example a name of only non-ASCII letters);
    ///     such an item uses the plain page list.
    /// </returns>
    internal static string? GetManifestKey(string? itemSpec)
    {
        if (string.IsNullOrWhiteSpace(itemSpec))
        {
            return null;
        }

        // Keep the safe ASCII characters, lower-case A-Z by hand, and turn every other one into a separator
        var builder = new System.Text.StringBuilder(itemSpec!.Length);
        foreach (var c in itemSpec.Trim())
        {
            builder.Append(c switch
            {
                >= 'A' and <= 'Z' => (char)(c + ('a' - 'A')),
                (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_' => c,
                _ => '-',
            });
        }

        // Start with a letter or digit, and stay within the length the tool accepts
        var key = builder.ToString().TrimStart('-', '_');
        if (key.Length > MaxManifestKeyLength)
        {
            key = key.Substring(0, MaxManifestKeyLength);
        }

        return key.Length == 0 ? null : key;
    }

    /// <summary>
    ///     Gets the output folders, as configured, of the other <c>ApiMarkOutput</c> items whose names give
    ///     the same page list as an item.
    /// </summary>
    /// <remarks>
    ///     Two items that share a page list in one folder would each delete the other's pages as stale on
    ///     every build, silently. That can only happen when their names give the same key (see
    ///     <see cref="GetManifestKey"/>, for example <c>Docs</c> and <c>docs</c>) and they write to the
    ///     same folder. Whether two configured folders are one folder after symbolic links, junctions,
    ///     short names, and case is a question the tool answers with the real paths the file system reports
    ///     (this <c>netstandard2.0</c> task cannot follow links on every MSBuild host), so the task only
    ///     names the candidates: the folder of an item is its <c>OutputDir</c> metadata, otherwise
    ///     <see cref="ApiMarkOutputDir"/>, trimmed and passed as configured. The tool resolves a relative
    ///     folder against its working directory, which the task sets to <see cref="GetBaseDirectory"/>,
    ///     exactly as it resolves its own <c>--output</c>. An item without a folder writes no pages (the
    ///     tool reports the missing folder), so it is never a peer. Page list names are always lower case,
    ///     so comparing keys exactly is the same as ignoring case. Only string logic; no file-system
    ///     access. Thread-safe as long as <see cref="ApiMarkOutputs"/> is not changed concurrently.
    /// </remarks>
    /// <param name="outputItem">The item whose peers are wanted.</param>
    /// <returns>
    ///     The folders of the other items with the same page list, in item order; empty when there is none
    ///     or <see cref="ApiMarkOutputs"/> is not set.
    /// </returns>
    internal IReadOnlyList<string> GetPageListPeers(Microsoft.Build.Framework.ITaskItem outputItem)
    {
        var peers = new List<string>();
        if (ApiMarkOutputs == null)
        {
            return peers;
        }

        // Only items whose names give the same key (or both no key) share the page list
        var key = GetManifestKey(outputItem.ItemSpec);
        foreach (var item in ApiMarkOutputs)
        {
            if (ReferenceEquals(item, outputItem) || !string.Equals(GetManifestKey(item.ItemSpec), key, StringComparison.Ordinal))
            {
                continue;
            }

            // The folder the item writes to, resolved the same way BuildArgumentsForOutput does
            var itemOutputDir = item.GetMetadata("OutputDir");
            var folder = (string.IsNullOrEmpty(itemOutputDir) ? ApiMarkOutputDir : itemOutputDir)?.Trim();
            if (!string.IsNullOrEmpty(folder))
            {
                peers.Add(folder!);
            }
        }

        return peers;
    }

    /// <summary>
    ///     Gets the directory against which relative paths are resolved: the one the tool process starts
    ///     in, so it resolves a relative <c>--output</c> and every relative <c>--page-list-peer</c> alike.
    /// </summary>
    /// <returns>
    ///     The full path of <see cref="ProjectDirectory"/> when it is set and exists; otherwise the current
    ///     directory, which MSBuild sets to the project directory while the task runs and which the tool
    ///     process then inherits.
    /// </returns>
    private string GetBaseDirectory()
    {
        if (!string.IsNullOrWhiteSpace(ProjectDirectory))
        {
            try
            {
                var full = Path.GetFullPath(ProjectDirectory!.Trim());
                if (Directory.Exists(full))
                {
                    return full;
                }
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // An invalid project directory falls back to the current directory below
            }
        }

        return Directory.GetCurrentDirectory();
    }

    /// <summary>
    ///     MSBuild entry point; spawns the ApiMark.Tool child process and pipes its output to the
    ///     MSBuild build log.
    /// </summary>
    /// <returns>
    ///     <c>true</c> if the tool process exits with code zero or if generation was skipped
    ///     legitimately; <c>false</c> if the tool exits with a non-zero code or cannot be started,
    ///     causing MSBuild to mark the build as failed.
    /// </returns>
    public override bool Execute()
    {
        // Short-circuit immediately when the user has disabled ApiMark — no side effects
        if (DisableApiMark)
        {
            return true;
        }

        // A coded warning is logged once per build, however many tool runs repeat it
        lock (_loggedCodedWarnings)
        {
            _loggedCodedWarnings.Clear();
        }

        // Determine which language generator to invoke
        var language = ResolveLanguage();

        // For .NET projects, skip gracefully when no XML doc path is configured
        if (language == DotNetLanguage && string.IsNullOrEmpty(ApiMarkXmlDocPath))
        {
            Log.LogMessage(MessageImportance.Normal, "Skipping ApiMark: ApiMarkXmlDocPath not set.");
            return true;
        }

        // For C++ projects, skip gracefully when no include paths are configured
        if (language == CppLanguage && string.IsNullOrWhiteSpace(ApiMarkIncludePaths))
        {
            Log.LogMessage(MessageImportance.Normal,
                "Skipping ApiMark: no include paths resolved for C++ documentation generation. " +
                "Ensure ClCompile items have AdditionalIncludeDirectories set, " +
                "or set $(ApiMarkIncludePaths) explicitly in your .vcxproj.");
            return true;
        }

        // Reject unrecognized language values early to prevent silent argument mis-routing
        if (language != DotNetLanguage && language != CppLanguage)
        {
            Log.LogError(
                $"ApiMark: language '{language}' is not supported by the MSBuild task. " +
                "Supported values are 'dotnet' and 'cpp'. " +
                "Use the ApiMark.Tool CLI directly for other languages.");
            return false;
        }

        // Warn when the project's PackageVersion and Version disagree: links that embed the version
        // would otherwise silently use whichever one the project happened to reference
        if (language == DotNetLanguage)
        {
            LogVersionMismatchWarning();
        }

        // A namespace doc item must name its namespace; only the task can name the item in MSBuild terms
        if (!ValidateNamespaceDocItems())
        {
            return false;
        }

        // Verify the bundled tool DLL exists before attempting to spawn it
        if (!File.Exists(ToolDllPath))
        {
            Log.LogError(
                $"ApiMark.Tool not found at '{ToolDllPath}'. Ensure the NuGet package is installed correctly.");
            return false;
        }

        // Locate the dotnet executable needed to run the tool DLL
        var dotnetExe = ResolveDotNetExe();
        if (dotnetExe is null)
        {
            Log.LogError(
                "Cannot locate the 'dotnet' executable. " +
                "Ensure the .NET SDK is installed and available via DOTNET_HOST_PATH or PATH.");
            return false;
        }

        // When ApiMarkOutputs is populated, spawn one child process per output item
        if (ApiMarkOutputs != null && ApiMarkOutputs.Length > 0)
        {
            return ExecuteAllOutputs(dotnetExe, language);
        }

        // Single-invocation path: use scalar properties as before
        return RunToolProcessWithResponseFile(dotnetExe, BuildArguments(language));
    }

    /// <summary>
    ///     Spawns one ApiMark.Tool child process per configured output item and returns whether
    ///     all invocations succeeded.
    /// </summary>
    /// <remarks>
    ///     Each item may override the scalar <see cref="ApiMarkOutputDir"/>,
    ///     <see cref="ApiMarkVisibility"/>, and <see cref="ApiMarkFormat"/> properties for its
    ///     own invocation via item metadata, and each run is told the folders of the other items with the
    ///     same page list (see <see cref="GetPageListPeers"/>), so two items that would share one page list
    ///     in one folder both fail in their own runs before they write anything, while the other items
    ///     still run. When any child process fails, the method continues
    ///     processing the remaining items so that all failures are reported in a single build
    ///     rather than stopping at the first error.
    /// </remarks>
    /// <param name="dotnetExe">Full path to the <c>dotnet</c> executable used to spawn each tool process.</param>
    /// <param name="language">Resolved language string (<c>"dotnet"</c> or <c>"cpp"</c>).</param>
    /// <returns>
    ///     <c>true</c> when every child process exits with code zero; <c>false</c> if any invocation
    ///     fails, causing MSBuild to mark the build as failed.
    /// </returns>
    private bool ExecuteAllOutputs(string dotnetExe, string language)
    {
        // ToList forces all child processes to run before any result is inspected,
        // ensuring failures in one output do not suppress execution of the others.
        var results = ApiMarkOutputs!
            .Select(o => RunToolProcessWithResponseFile(dotnetExe, BuildArgumentsForOutput(language, o)))
            .ToList();
        return results.All(r => r);
    }

    /// <summary>
    ///     Rewrites any <c>("--reference-paths", path)</c> pairs in <paramref name="toolArgs"/>
    ///     into a single <c>@&lt;file&gt;</c> response-file argument when at least one such pair is
    ///     present, then invokes <see cref="RunToolProcess"/> with the (possibly transformed)
    ///     argument list, deleting the response file (if one was created) once the child process
    ///     has completed, whether it succeeded or failed.
    /// </summary>
    /// <remarks>
    ///     This transformation deliberately happens here — in the callers of
    ///     <see cref="RunToolProcess"/> — rather than inside <see cref="RunToolProcess"/> itself,
    ///     because <see cref="RunToolProcess"/> is <c>protected virtual</c> and is fully overridden
    ///     (without calling the base implementation) by test subclasses. Placing the substitution
    ///     inside the real <see cref="RunToolProcess"/> body would mean it never executes under
    ///     test. <see cref="BuildArguments"/>/<see cref="BuildArgumentsForOutput"/> remain
    ///     completely unchanged and still return the full logical argument list; this method only
    ///     transforms the arguments actually passed to <see cref="RunToolProcess"/>.
    /// </remarks>
    /// <param name="dotnetExe">Full path to the <c>dotnet</c> executable.</param>
    /// <param name="toolArgs">The full logical argument list, as returned by <see cref="BuildArguments"/>/<see cref="BuildArgumentsForOutput"/>.</param>
    /// <returns>
    ///     <c>true</c> when the process exits with code zero; <c>false</c> when the process fails,
    ///     or when the response file itself could not be created (e.g. a full temp volume or a
    ///     permissions failure), matching the existing graceful-failure convention used by every
    ///     other error path in <see cref="Execute"/> rather than letting the exception propagate
    ///     unhandled.
    /// </returns>
    private bool RunToolProcessWithResponseFile(string dotnetExe, IReadOnlyList<string> toolArgs)
    {
        string? responseFilePath = null;
        IReadOnlyList<string> transformedArgs;
        try
        {
            transformedArgs = PrepareArgumentsForProcess(toolArgs, out responseFilePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Scoped to response-file creation only (not the RunToolProcess call below) so a
            // failure spawning/reading the child process is never misreported as a response-file
            // creation failure.
            Log.LogError($"ApiMark: unable to create the reference-paths response file: {ex.Message}");
            return false;
        }

        try
        {
            return RunToolProcess(dotnetExe, transformedArgs);
        }
        finally
        {
            if (responseFilePath is not null)
            {
                try
                {
                    File.Delete(responseFilePath);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Cleanup failure (e.g. a transient file lock or permissions issue) must not
                    // override the already-determined result of the run above (a successful
                    // process result, or the graceful `false` from the catch block) by escaping
                    // this finally block as an unhandled exception. Log it as a warning — the
                    // stray temp file is harmless leftover, not a generation failure — and leave
                    // the method's return value untouched.
                    Log.LogWarning($"ApiMark: unable to delete the temporary response file '{responseFilePath}': {ex.Message}");
                }
            }
        }
    }

    /// <summary>
    ///     The set of CLI flags <see cref="BuildArguments"/>/<see cref="BuildArgumentsForOutput"/>
    ///     ever emit that take no value (i.e. their mere presence is the signal, with no
    ///     following token belonging to them).
    /// </summary>
    /// <remarks>
    ///     Used by <see cref="PrepareArgumentsForProcess"/> to walk <c>toolArgs</c> as a proper
    ///     sequence of option/value tokens (skipping over values) instead of scanning for the
    ///     literal string <c>--reference-paths</c> at arbitrary positions — a caller-supplied
    ///     value (for example <see cref="ApiMarkLibraryDescription"/>) that happens to equal
    ///     <c>--reference-paths</c> verbatim must never be mistaken for the flag itself.
    /// </remarks>
    private static readonly HashSet<string> ZeroArgFlags = ["--include-obsolete", "--no-title", "--compact-members", "--keep-stale-pages"];

    /// <summary>
    ///     Rewrites every <c>("--reference-paths", path)</c> option/value pair in
    ///     <paramref name="toolArgs"/> into a single <c>@&lt;file&gt;</c> response-file argument,
    ///     to avoid operating-system command-line length limits for large, MSBuild-harvested
    ///     <c>ApiMarkReferencePaths</c> lists.
    /// </summary>
    /// <remarks>
    ///     <paramref name="toolArgs"/> is walked as a proper option/value token sequence — the
    ///     first token is always the language subcommand, and every subsequent token is either a
    ///     known zero-arity flag (<see cref="ZeroArgFlags"/>) or a flag immediately followed by
    ///     its value — rather than scanned for the literal string <c>--reference-paths</c> at
    ///     arbitrary positions. This ensures a caller-supplied value that happens to equal
    ///     <c>--reference-paths</c> verbatim (for example an unusual <c>ApiMarkLibraryDescription</c>)
    ///     is correctly recognized as a value, not misinterpreted as the flag itself, which would
    ///     otherwise cause the following genuine flag/value token to be silently swallowed into
    ///     the generated response file. When no <c>--reference-paths</c> pairs are present,
    ///     <paramref name="toolArgs"/> is returned unchanged and no temporary file is created —
    ///     the common/fast path incurs no temp-file I/O. When one or more pairs are present, each
    ///     referenced path is written on its own line, preceded by a <c>--reference-paths</c>
    ///     line — matching <c>Context.ExpandResponseFileArguments</c>'s one-argument-per-line
    ///     convention exactly — to a new temporary file, and the returned argument list has those
    ///     pairs removed and a single <c>@&lt;file&gt;</c> token appended in their place.
    /// </remarks>
    /// <param name="toolArgs">The full logical argument list to transform.</param>
    /// <param name="responseFilePath">
    ///     Set to the path of the created response file, or <c>null</c> when no response file was
    ///     created (no <c>--reference-paths</c> pairs were present).
    /// </param>
    /// <returns>The argument list to actually pass to <see cref="RunToolProcess"/>.</returns>
    internal static IReadOnlyList<string> PrepareArgumentsForProcess(IReadOnlyList<string> toolArgs, out string? responseFilePath)
    {
        var responseFileLines = new List<string>();
        var remainingArgs = new List<string>();

        // The first token is always the language subcommand ("dotnet" or "cpp"); every remaining
        // token is a flag, never a bare value, since BuildArguments/BuildArgumentsForOutput only
        // ever emit flag/value pairs (or a known zero-arity flag) after it.
        if (toolArgs.Count > 0)
        {
            remainingArgs.Add(toolArgs[0]);
        }

        var i = 1;
        while (i < toolArgs.Count)
        {
            var token = toolArgs[i];
            if (token == "--reference-paths" && i + 1 < toolArgs.Count)
            {
                responseFileLines.Add("--reference-paths");
                responseFileLines.Add(toolArgs[i + 1]);
                i += 2;
            }
            else if (ZeroArgFlags.Contains(token) || i + 1 >= toolArgs.Count)
            {
                // Either a known zero-arity flag, or a trailing valueless token (the latter
                // should not occur in practice given how BuildArguments constructs the list).
                remainingArgs.Add(token);
                i += 1;
            }
            else
            {
                // Every other flag this task emits takes exactly one value; copy the pair
                // through untouched so the value is never re-examined as if it were a flag.
                remainingArgs.Add(token);
                remainingArgs.Add(toolArgs[i + 1]);
                i += 2;
            }
        }

        if (responseFileLines.Count == 0)
        {
            responseFilePath = null;
            return toolArgs;
        }

        // A GUID-based file name (rather than Path.GetTempFileName, which creates a zero-byte
        // file up front and returns a short, predictable 8.3-style name) avoids both the small
        // predictable-name/pre-existing-file race that static analysis flags and any risk of
        // collision between concurrent builds writing their own response files at the same time.
        responseFilePath = CreateResponseFile(responseFileLines);
        remainingArgs.Add($"@{responseFilePath}");
        return remainingArgs;
    }

    /// <summary>
    ///     Atomically creates a new, uniquely-named temporary response file containing
    ///     <paramref name="lines"/> (one per line) and returns its path.
    /// </summary>
    /// <remarks>
    ///     Uses <see cref="FileMode.CreateNew"/> rather than <see cref="File.WriteAllLines(string, IEnumerable{string})"/>
    ///     (which opens with <see cref="FileMode.Create"/>, silently truncating or writing through
    ///     any pre-existing file or symlink at the target path). <see cref="FileMode.CreateNew"/>
    ///     fails outright if anything already occupies the chosen path, closing the TOCTOU window
    ///     between generating the random file name and opening it — a local process that somehow
    ///     pre-created (or symlinked) that exact path can no longer cause the response-file
    ///     contents to be written to an unintended location. A GUID collision against a
    ///     concurrently-running build is astronomically unlikely but handled anyway by retrying
    ///     with a freshly generated name, bounded to a small number of attempts so a persistent,
    ///     unrelated failure (e.g. a full disk or a permissions problem) still surfaces as an
    ///     exception rather than looping. The retry is deliberately scoped to the creation step
    ///     only: once the file has actually been created, a subsequent failure writing or
    ///     flushing its content is a distinct, non-retryable failure (retrying would silently
    ///     leak that partially-written file), so it is instead cleaned up on a best-effort basis
    ///     and the original exception is left to propagate.
    /// </remarks>
    /// <param name="lines">The response-file lines to write, one argument per line.</param>
    /// <returns>The full path of the newly created response file.</returns>
    internal static string CreateResponseFile(IEnumerable<string> lines)
    {
        const int maxAttempts = 5;
        var attempt = 0;
        while (true)
        {
            attempt++;
            var path = Path.Join(Path.GetTempPath(), $"apimark_reference_paths_{Guid.NewGuid():N}.rsp");

            FileStream stream;
            try
            {
                stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            }
            catch (IOException) when (attempt < maxAttempts && File.Exists(path))
            {
                // The chosen path was already occupied before this attempt could create
                // anything (an exceedingly unlikely GUID collision, or a pre-existing
                // file/symlink) — retry with a freshly generated name. No file was created by
                // this attempt, so there is nothing to clean up.
                continue;
            }

            try
            {
                using (stream)
                using (var writer = new StreamWriter(stream))
                {
                    foreach (var line in lines)
                    {
                        writer.WriteLine(line);
                    }
                }

                return path;
            }
            catch
            {
                // The file above was successfully created, so a failure here (e.g. a full disk
                // during the write/flush) is not a name collision and must not be retried with a
                // fresh name — doing so would silently leave the partially-written file behind.
                // Best-effort delete it, then let the real failure propagate to the caller, which
                // already handles it via RunToolProcessWithResponseFile's catch block.
                try
                {
                    File.Delete(path);
                }
                catch (Exception)
                {
                    // Best-effort cleanup only; the original write/flush failure below is what
                    // actually matters and must not be masked by a secondary cleanup failure.
                }

                throw;
            }
        }
    }

    /// <summary>
    ///     Spawns an ApiMark.Tool child process with the given argument list and pipes
    ///     its output to the MSBuild build log.
    /// </summary>
    /// <param name="dotnetExe">Full path to the <c>dotnet</c> executable.</param>
    /// <param name="toolArgs">Ordered argument list starting with the language subcommand.</param>
    /// <returns><c>true</c> when the process exits with code zero; <c>false</c> otherwise.</returns>
    protected virtual bool RunToolProcess(string dotnetExe, IReadOnlyList<string> toolArgs)
    {
        // Configure the child process with redirected I/O so all output feeds the MSBuild log.
        // ArgumentList is used instead of Arguments so that the runtime applies correct
        // OS-level quoting regardless of whether the host is Windows, macOS, or Linux.
        var psi = new ProcessStartInfo
        {
            FileName = dotnetExe,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,

            // Start in the directory relative output folders and page list peers are resolved against
            WorkingDirectory = GetBaseDirectory(),
        };

        // First argument is the tool DLL path, followed by the language-specific arguments
        psi.ArgumentList.Add(ToolDllPath);
        foreach (var arg in toolArgs)
        {
            psi.ArgumentList.Add(arg);
        }

        // Start the tool process; a null return indicates the OS refused to launch it
        using var process = Process.Start(psi);
        if (process is null)
        {
            Log.LogError("Failed to start ApiMark.Tool process.");
            return false;
        }

        // Route stdout lines as normal informational build messages, except per-item
        // [Undocumented] findings, which are elevated to a real MSBuild warning/error so
        // --enforce-docs results are visible in the build summary and (for Warning severity, the
        // default) at normal verbosity, not only inside -v normal/detailed message output.
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                LogToolOutputLine(e.Data);
            }
        };

        // Route stderr lines as build errors so MSBuild surfaces them prominently
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                Log.LogError(e.Data);
            }
        };

        // Begin asynchronous reads and then wait; the no-timeout overload of WaitForExit
        // guarantees all DataReceived events are drained before returning
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.WaitForExit();

        // A non-zero exit code means the tool encountered an error during generation
        if (process.ExitCode != 0)
        {
            Log.LogError($"ApiMark.Tool exited with code {process.ExitCode}.");
            return false;
        }

        return true;
    }

    /// <summary>
    ///     Routes a single line of ApiMark.Tool stdout to the appropriate MSBuild log method: a
    ///     per-item <c>[Undocumented]</c> finding becomes a real build warning or error (so it is
    ///     counted in the build summary and visible at normal verbosity), a coded warning
    ///     (<c>Warning APIMARK001: ...</c>) becomes an MSBuild warning with that code, while every
    ///     other line is logged as a normal informational message, exactly as before.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Only lines beginning with the literal <see cref="UndocumentedLinePrefix"/> are elevated,
    ///         and only when <see cref="ApiMarkEnforceDocs"/> is set — matching the fact that ApiMark.Tool
    ///         only emits such lines when documentation-coverage enforcement is enabled. The chosen
    ///         MSBuild log method mirrors <see cref="ApiMarkEnforceDocsSeverity"/> (case-insensitive
    ///         <c>"Error"</c> maps to <c>Log.LogError</c>; anything else, including the unset/default
    ///         case, maps to <c>Log.LogWarning</c>, matching ApiMark.Tool's own "Warning" default).
    ///     </para>
    ///     <para>
    ///         A line matching <see cref="CodedWarningPattern"/> is the tool's coded-warning format (see
    ///         <c>IContext.WriteWarning</c> in <c>ApiMark.Core</c>, a duplicated plain-text contract like
    ///         <see cref="UndocumentedLinePrefix"/>). It is logged with its code, so MSBuild's
    ///         <c>NoWarn</c> (through <c>MSBuildWarningsAsMessages</c>) can suppress it. Each distinct
    ///         coded warning is logged once per <see cref="Execute"/>: with several
    ///         <c>ApiMarkOutput</c> items the tool runs once per item and repeats the same advice.
    ///     </para>
    /// </remarks>
    /// <param name="line">A single line of ApiMark.Tool stdout.</param>
    internal void LogToolOutputLine(string line)
    {
        if (!string.IsNullOrEmpty(ApiMarkEnforceDocs) && line.StartsWith(UndocumentedLinePrefix, StringComparison.Ordinal))
        {
            if (string.Equals(ApiMarkEnforceDocsSeverity, "Error", StringComparison.OrdinalIgnoreCase))
            {
                Log.LogError(line);
            }
            else
            {
                Log.LogWarning(line);
            }

            return;
        }

        var coded = CodedWarningPattern.Match(line);
        if (coded.Success)
        {
            // Log each distinct coded warning once per build, with its code so NoWarn applies
            bool first;
            lock (_loggedCodedWarnings)
            {
                first = _loggedCodedWarnings.Add(line);
            }

            if (first)
            {
                Log.LogWarning(
                    subcategory: null,
                    warningCode: coded.Groups[1].Value,
                    helpKeyword: null,
                    file: null,
                    lineNumber: 0,
                    columnNumber: 0,
                    endLineNumber: 0,
                    endColumnNumber: 0,
                    message: coded.Groups[2].Value);
            }

            return;
        }

        Log.LogMessage(MessageImportance.Normal, line);
    }

    /// <summary>
    ///     Locates the <c>dotnet</c> executable by checking <c>DOTNET_HOST_PATH</c> first and then
    ///     searching each directory listed in the <c>PATH</c> environment variable.
    /// </summary>
    /// <returns>
    ///     The full path to the <c>dotnet</c> executable, or <c>null</c> if it cannot be found in
    ///     either <c>DOTNET_HOST_PATH</c> or <c>PATH</c>.
    /// </returns>
    protected virtual string? ResolveDotNetExe()
    {
        // DOTNET_HOST_PATH is set by the .NET SDK on all platforms and points directly to the
        // dotnet host executable; prefer it over PATH for reliability in build environments
        var hostPath = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");
        if (!string.IsNullOrEmpty(hostPath) && File.Exists(hostPath))
        {
            return hostPath;
        }

        // Fall back to a PATH search; on Windows the executable has the .exe extension
        var pathVar = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var isWindows = Environment.OSVersion.Platform == PlatformID.Win32NT;
        var exeName = isWindows ? "dotnet.exe" : "dotnet";

        foreach (var dir in pathVar.Split(Path.PathSeparator))
        {
            // Skip empty entries that result from consecutive path separators
            if (string.IsNullOrEmpty(dir))
            {
                continue;
            }

            // exeName is a known literal ("dotnet" or "dotnet.exe") and never starts with a
            // separator, so Path.Join is correct and performs simple safe concatenation.
            var candidate = Path.Join(dir, exeName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }


}
