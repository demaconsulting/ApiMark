using System.Text;
using ApiMark.Core;
using DemaConsulting.FileScope;

namespace ApiMark.Tool.Cli;

/// <summary>
///     Context class that handles command-line arguments and program output.
/// </summary>
internal sealed class Context : IContext, IDisposable
{
    /// <summary>
    ///     Log file stream writer (if logging is enabled).
    /// </summary>
    private StreamWriter? _logWriter;

    /// <summary>
    ///     Indicates whether errors have been reported.
    /// </summary>
    private bool _hasErrors;

    /// <summary>
    ///     Gets the trusted FileScope scope of the run, whose base folder is the working directory at the
    ///     moment the context was created.
    /// </summary>
    /// <remarks>
    ///     The output folder is resolved through this scope and the <c>--page-list-peer</c> folders are
    ///     compared through it, so a later change of the working directory does not move them. A
    ///     trusted scope follows links and enforces no roots, as the user's own paths deserve. Disposed
    ///     with the context (a trusted scope holds no handles, so this only marks it as no longer usable).
    /// </remarks>
    public Scope Scope { get; } = Scope.Trusted();

    /// <summary>
    ///     Gets a value indicating whether the version flag was specified.
    /// </summary>
    public bool Version { get; private init; }

    /// <summary>
    ///     Gets a value indicating whether the help flag was specified.
    /// </summary>
    public bool Help { get; private init; }

    /// <summary>
    ///     Gets a value indicating whether the silent flag was specified.
    /// </summary>
    public bool Silent { get; private init; }

    /// <summary>
    ///     Gets a value indicating whether the validate flag was specified.
    /// </summary>
    public bool Validate { get; private init; }

    /// <summary>
    ///     Gets the validation results file path.
    /// </summary>
    public string? ResultsFile { get; private init; }

    /// <summary>
    ///     Gets the output format for generated Markdown documentation.
    ///     <see cref="OutputFormat.GradualDisclosure"/> produces one page per type (default);
    ///     <see cref="OutputFormat.SingleFile"/> writes all content to a single <c>api.md</c>.
    /// </summary>
    public OutputFormat Format { get; private init; } = OutputFormat.GradualDisclosure;

    /// <summary>
    ///     Gets the heading depth for markdown output (default is 1, valid range 1–6).
    /// </summary>
    public int HeadingDepth { get; private init; } = 1;

    /// <summary>
    ///     Gets the text of the top heading from <c>--title</c>, replacing the default
    ///     <c>{library name} API Reference</c> in both output formats. <see langword="null"/>
    ///     when the option was not supplied; never empty or white space.
    /// </summary>
    public string? Title { get; private init; }

    /// <summary>
    ///     Gets a value indicating whether <c>--no-title</c> was supplied, which leaves out the
    ///     top heading of single-file output and promotes every heading below it by one level.
    ///     Defaults to <see langword="false"/>.
    /// </summary>
    public bool NoTitle { get; private init; }

    /// <summary>
    ///     Gets a value indicating whether <c>--compact-members</c> was supplied, which writes the
    ///     members of single-file output as anchored bold entries instead of headings.
    ///     Defaults to <see langword="false"/>.
    /// </summary>
    public bool CompactMembers { get; private init; }

    /// <summary>
    ///     Gets a value indicating whether <c>--keep-stale-pages</c> was supplied, which keeps the pages
    ///     an earlier run wrote but this run does not write again, instead of deleting them.
    ///     Defaults to <see langword="false"/>.
    /// </summary>
    public bool KeepStalePages { get; private init; }

    /// <summary>
    ///     Gets the key from <c>--manifest-key</c> that names this run's page list in the output folder
    ///     (<c>.apimark-manifest-&lt;key&gt;</c>), so runs that share one folder keep each other's pages,
    ///     or <see langword="null"/> when absent, which uses the plain <c>.apimark-manifest</c> list.
    /// </summary>
    /// <remarks>
    ///     A non-null value always satisfies <see cref="OutputManifest.IsValidKey"/>: the parser rejects
    ///     any other value, so the key can never name a file outside the output folder.
    /// </remarks>
    public string? ManifestKey { get; private init; }

    /// <summary>
    ///     Gets the output folders from repeated <c>--page-list-peer</c> options: the folders of the other
    ///     outputs of one build that use the same page list as this run. Empty when none was given.
    /// </summary>
    /// <remarks>
    ///     The MSBuild task passes them, as configured, for every other <c>ApiMarkOutput</c> item whose name
    ///     gives the same page list; <see cref="Create"/> throws an <see cref="ArgumentException"/>, before it
    ///     opens the log, when one of them is, after links, the output folder of this run (see
    ///     <see cref="OutputManifest.FindPeerSharingFolder"/>). The values
    ///     are kept as given, in order; a blank value is kept too and never matches.
    /// </remarks>
    public string[] PageListPeers { get; private init; } = [];

    /// <summary>
    ///     Gets the language subcommand (<c>dotnet</c>, <c>cpp</c>, or null if not given).
    /// </summary>
    public string? Language { get; private init; }

    /// <summary>
    ///     Gets the path to the .NET assembly to document.
    /// </summary>
    public string? Assembly { get; private init; }

    /// <summary>
    ///     Gets the path to the XML documentation file alongside the assembly.
    /// </summary>
    public string? XmlDoc { get; private init; }

    /// <summary>
    ///     Gets the include directory paths for the C++ language subcommand.
    ///     Contains plain directory paths collected from repeated <c>--includes</c> invocations;
    ///     all entries are passed to Clang as <c>-I</c> paths.
    /// </summary>
    public string[] Includes { get; private init; } = [];

    /// <summary>
    ///     Gets the ordered list of glob and exclusion pattern strings for the C++ language subcommand.
    ///     Collected from repeated <c>--api-headers</c> invocations; entries with a <c>!</c>
    ///     prefix are exclusion patterns. Order is significant — gitignore semantics apply
    ///     (last matching pattern wins).
    /// </summary>
    public string[] ApiHeaders { get; private init; } = [];

    /// <summary>
    ///     Gets the output directory for generated Markdown files.
    /// </summary>
    public string? Output { get; private init; }

    /// <summary>
    ///     Gets the visibility filter applied to generated documentation.
    ///     Valid values are <c>Public</c>, <c>PublicAndProtected</c>, and <c>All</c>.
    ///     When <see langword="null"/> (the option was not supplied) each language applies its own
    ///     default: <c>PublicAndProtected</c> for dotnet and <c>Public</c> for cpp and vhdl.
    /// </summary>
    public string? Visibility { get; private init; }

    /// <summary>
    ///     Gets a value indicating whether members marked <c>[Obsolete]</c> are included
    ///     in generated output. Defaults to <see langword="false"/>.
    /// </summary>
    public bool IncludeObsolete { get; private init; }

    /// <summary>
    ///     Gets the wildcard exclude patterns for the .NET language subcommand.
    ///     Contains patterns collected from repeated <c>--exclude</c> invocations; each pattern
    ///     may contain <c>*</c> as a wildcard and is matched against full namespace and type names.
    /// </summary>
    public string[] Excludes { get; private init; } = [];

    /// <summary>
    ///     Gets the referenced assembly DLL paths for the .NET language subcommand, used to
    ///     resolve cross-assembly <c>&lt;inheritdoc /&gt;</c> targets. Contains paths collected
    ///     from repeated <c>--reference-paths</c> invocations. Defaults to an empty array — no
    ///     cross-assembly resolution unless explicitly supplied.
    /// </summary>
    public string[] ReferencePaths { get; private init; } = [];

    /// <summary>
    ///     Gets the external documentation links for the .NET language subcommand, as raw
    ///     <c>Assembly=path</c> entries collected from repeated <c>--external-link</c> invocations.
    ///     Each entry maps a referenced assembly name to the location of its generated ApiMark
    ///     documentation (a relative path or an <c>http(s)</c> base URL). Defaults to an empty array.
    /// </summary>
    public string[] ExternalLinks { get; private init; } = [];

    /// <summary>
    ///     Gets the namespace doc files for the <c>dotnet</c> and <c>cpp</c> subcommands, as raw
    ///     <c>Namespace=path</c> entries collected from repeated <c>--namespace-doc</c> invocations, each
    ///     for a different namespace. The namespace is the language's qualified name (<c>Foo.Bar</c> for
    ///     .NET, <c>foo::bar</c> for C++); the path, after the first <c>=</c>, names a UTF-8 Markdown file
    ///     and is resolved against the current directory. Defaults to an empty array.
    /// </summary>
    public string[] NamespaceDocs { get; private init; } = [];

    /// <summary>
    ///     Gets the documentation-coverage enforcement visibility tier for the .NET language
    ///     subcommand. Valid values are <c>Public</c>, <c>PublicAndProtected</c>, and <c>All</c>.
    ///     Defaults to <see langword="null"/> — enforcement is disabled unless this option is
    ///     explicitly supplied.
    /// </summary>
    public string? EnforceDocs { get; private init; }

    /// <summary>
    ///     Gets the severity applied when documentation-coverage enforcement finds undocumented
    ///     items. Valid values are <c>Warning</c> and <c>Error</c>. Defaults to <c>Warning</c>.
    /// </summary>
    public string EnforceDocsSeverity { get; private init; } = "Warning";

    /// <summary>
    ///     Gets the library name used as the top-level heading in C++ documentation.
    ///     Optional — when <see langword="null"/>, the tool defaults to the output directory name.
    /// </summary>
    public string? LibraryName { get; private init; }

    /// <summary>
    ///     Gets an optional description for the library, emitted as an introductory
    ///     paragraph in <c>api.md</c>. Shared across the <c>dotnet</c>, <c>cpp</c>, and
    ///     <c>vhdl</c> subcommands — for <c>dotnet</c>, an explicit value takes precedence
    ///     over the assembly's compiled <c>AssemblyDescriptionAttribute</c>. Optional —
    ///     omitted when <see langword="null"/>.
    /// </summary>
    public string? LibraryDescription { get; private init; }

    /// <summary>
    ///     Gets the path of a UTF-8 Markdown file whose content is the library description, for
    ///     example the package README, from <c>--library-description-file</c>. Shared across the
    ///     <c>dotnet</c>, <c>cpp</c>, and <c>vhdl</c> subcommands. A relative path is resolved against
    ///     the current directory. Setting it together with <see cref="LibraryDescription"/> is an
    ///     error that the program reports. Optional — <see langword="null"/> when not given.
    /// </summary>
    public string? LibraryDescriptionFile { get; private init; }

    /// <summary>
    ///     Gets the preprocessor symbol definitions passed to Clang for C++ documentation.
    ///     Each entry is in the form <c>"NAME"</c> or <c>"NAME=value"</c>.
    /// </summary>
    public string[] Defines { get; private init; } = [];

    /// <summary>
    ///     Gets the C++ language standard passed to Clang (e.g. <c>"c++17"</c>, <c>"c++20"</c>).
    ///     Optional — when <see langword="null"/>, the tool defaults to <c>c++17</c>.
    /// </summary>
    public string? CppStandard { get; private init; }

    /// <summary>
    ///     Gets the path to the clang executable, overriding automatic discovery.
    ///     Optional — when null, clang is located via PATH, xcrun (macOS), or vswhere (Windows).
    /// </summary>
    public string? ClangPath { get; private init; }

    /// <summary>
    ///     Gets the timeout in milliseconds for the clang subprocess, overriding the built-in
    ///     120000ms (2 minute) default. Optional — when <see langword="null"/>, the
    ///     <c>APIMARK_CLANG_TIMEOUT_MS</c> environment variable is consulted, falling back to
    ///     the built-in default when that is also unset.
    /// </summary>
    public int? ClangTimeoutMilliseconds { get; private init; }

    /// <summary>
    ///     Gets the extra arguments for clang collected from repeated <c>--clang-arg</c> options,
    ///     in command-line order.
    /// </summary>
    /// <remarks>
    ///     Each value is passed to clang verbatim, after every argument the tool derives from its
    ///     other options, so a value such as <c>-std=c++20</c> or <c>--target=arm-none-eabi</c> can
    ///     override or extend them. A value may start with <c>-</c> unless it is one of the tool's own
    ///     option names. Defaults to an empty array.
    /// </remarks>
    public string[] ClangArgs { get; private init; } = [];

    /// <summary>
    ///     Gets the ordered list of glob and exclusion pattern strings for the VHDL language subcommand.
    ///     Collected from repeated <c>--source</c> invocations; entries with a <c>!</c>
    ///     prefix are exclusion patterns. Order is significant — gitignore semantics apply
    ///     (last matching pattern wins).
    /// </summary>
    public string[] Sources { get; private init; } = [];

    /// <summary>
    ///     Gets the proposed exit code for the application (0 for success, 1 for errors).
    /// </summary>
    public int ExitCode => _hasErrors ? 1 : 0;

    /// <summary>
    ///     Private constructor — use <see cref="Create"/> factory method instead.
    /// </summary>
    private Context()
    {
    }

    /// <summary>
    ///     Creates a <see cref="Context"/> instance from command-line arguments.
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns>A new <see cref="Context"/> instance.</returns>
    /// <remarks>
    ///     When <c>--output</c> and <c>--page-list-peer</c> were given, the peers are checked before the
    ///     <c>--log</c> file is opened: a run whose output folder is, after symbolic links, junctions,
    ///     short 8.3 names, and case, also the folder of a peer would delete the other output's pages as
    ///     stale on every run, so it must fail before it creates or writes anything, its log included.
    ///     The context is disposed again when the check or the log fails.
    /// </remarks>
    /// <exception cref="ArgumentException">
    ///     Thrown when arguments are invalid, or when the output folder is the folder of a
    ///     <c>--page-list-peer</c> (the message names the output folder, the peer, and the page list).
    /// </exception>
    /// <exception cref="InvalidOperationException">Thrown when the specified log file cannot be opened.</exception>
    public static Context Create(string[] args)
    {
        // Validate input
        ArgumentNullException.ThrowIfNull(args);

        var parser = new ArgumentParser();
        parser.ParseArguments(args);

        var result = new Context
        {
            Version = parser.Version,
            Help = parser.Help,
            Silent = parser.Silent,
            Validate = parser.Validate,
            ResultsFile = parser.ResultsFile,
            Format = parser.Format,
            HeadingDepth = parser.HeadingDepth,
            Title = parser.Title,
            NoTitle = parser.NoTitle,
            CompactMembers = parser.CompactMembers,
            KeepStalePages = parser.KeepStalePages,
            ManifestKey = parser.ManifestKey,
            PageListPeers = [.. parser.PageListPeers],
            Language = parser.Language,
            Assembly = parser.Assembly,
            XmlDoc = parser.XmlDoc,
            Includes = [.. parser.Includes],
            ApiHeaders = [.. parser.ApiHeaders],
            Output = parser.Output,
            Visibility = parser.Visibility,
            IncludeObsolete = parser.IncludeObsolete,
            Excludes = [.. parser.Excludes],
            ReferencePaths = [.. parser.ReferencePaths],
            ExternalLinks = [.. parser.ExternalLinks],
            NamespaceDocs = [.. parser.NamespaceDocs],
            EnforceDocs = parser.EnforceDocs,
            EnforceDocsSeverity = parser.EnforceDocsSeverity,
            LibraryName = parser.LibraryName,
            LibraryDescription = parser.LibraryDescription,
            LibraryDescriptionFile = parser.LibraryDescriptionFile,
            Defines = parser.Defines,
            CppStandard = parser.CppStandard,
            ClangPath = parser.ClangPath,
            ClangTimeoutMilliseconds = parser.ClangTimeoutMilliseconds,
            ClangArgs = [.. parser.ClangArgs],
            Sources = [.. parser.Sources],
        };

        try
        {
            // Refuse an output folder that another output of the build with the same page list also
            // uses before anything is written, the log included, so a clashing run leaves no trace
            result.RejectPageListPeerInSameFolder();

            // Open log file if specified
            if (parser.LogFile != null)
            {
                result.OpenLogFile(parser.LogFile);
            }
        }
        catch
        {
            // The caller never receives the context, so release it here
            result.Dispose();
            throw;
        }

        return result;
    }

    /// <summary>
    ///     Throws when the output folder is also the folder of another output of the build that uses the
    ///     same page list.
    /// </summary>
    /// <remarks>
    ///     Two outputs that share one page list in one folder would each delete the other's pages as
    ///     stale on every run, silently. The MSBuild task passes each run the folders, as configured, of
    ///     the other <c>ApiMarkOutput</c> items whose names give the same page list; this check runs
    ///     before the log is opened and before any generator exists, so nothing is written, and both
    ///     conflicting runs fail. Folders are compared by their real paths
    ///     (<see cref="OutputManifest.FindPeerSharingFolder"/>), so links, junctions, short names, and
    ///     case are resolved on every host the build runs on. Without <c>--output</c> there is nothing
    ///     to compare; the missing option is reported later.
    /// </remarks>
    /// <exception cref="ArgumentException">
    ///     Thrown when a <c>--page-list-peer</c> is the output folder; the message names the output
    ///     folder, the peer, and the page list.
    /// </exception>
    private void RejectPageListPeerInSameFolder()
    {
        if (PageListPeers.Length == 0 || string.IsNullOrWhiteSpace(Output))
        {
            return;
        }

        var peer = OutputManifest.FindPeerSharingFolder(Scope, Output, PageListPeers);
        if (peer != null)
        {
            // No parameter name, so the message stays one plain sentence after the tool's "Error: "
            throw new ArgumentException(
                $"the output folder '{Output}' is also the folder '{peer}' of another output of this build " +
                $"that uses the page list '{OutputManifest.GetFileName(ManifestKey)}', so each would delete the " +
                "other's pages. Give the outputs different keys (in MSBuild, rename one ApiMarkOutput item) or different " +
                "output folders.");
        }
    }

    /// <summary>
    ///     Opens the log file for writing.
    /// </summary>
    /// <param name="logFile">Log file path, absolute or relative to the working directory.</param>
    /// <remarks>
    ///     The folder of the log file is created when it does not exist, and an earlier file at the path
    ///     is overwritten. Entries are flushed as they are written (UTF-8 without a byte-order mark), so
    ///     they are in the file even if the tool stops before <see cref="Dispose"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the path cannot be resolved, the folder cannot be created, or the file cannot be opened.
    /// </exception>
    private void OpenLogFile(string logFile)
    {
        try
        {
            // Create the folder of the log file when it does not exist
            var folder = Path.GetDirectoryName(Path.GetFullPath(logFile));
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            // Keep AutoFlush on so log entries reach the file even if the application terminates
            // unexpectedly before Dispose is called
            _logWriter = new StreamWriter(logFile, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
            {
                AutoFlush = true,
            };
        }
        // Generic catch is justified here to wrap any file system exception with context.
        // Expected exceptions include IOException, UnauthorizedAccessException, ArgumentException,
        // NotSupportedException, and other file system-related exceptions.
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to open log file '{logFile}': {ex.Message}", ex);
        }
    }

    /// <summary>
    ///     Writes a line of output to the console and log file (if logging is enabled).
    /// </summary>
    /// <param name="message">The message to write.</param>
    /// <remarks>
    ///     Output is written to stdout. When <see cref="Silent"/> is <c>true</c>, stdout output is
    ///     suppressed, but the message is still written to the log file when one is open.
    /// </remarks>
    public void WriteLine(string message)
    {
        // Write to console unless silent mode is enabled
        if (!Silent)
        {
            Console.WriteLine(message);
        }

        // Write to log file if logging is enabled
        _logWriter?.WriteLine(message);
    }

    /// <summary>
    ///     Writes an error message to the error console and log file (if logging is enabled).
    /// </summary>
    /// <param name="message">The error message to write.</param>
    /// <remarks>
    ///     <c>_hasErrors</c> is set to <c>true</c> unconditionally, so <see cref="ExitCode"/> will
    ///     return 1 regardless of whether <see cref="Silent"/> suppresses the console output.
    ///     Stderr output is suppressed when <see cref="Silent"/> is <c>true</c>, but the message
    ///     is still written to the log file when one is open.
    /// </remarks>
    public void WriteError(string message)
    {
        // Mark that we have encountered errors
        _hasErrors = true;

        // Write to error console unless silent mode is enabled
        if (!Silent)
        {
            var previousColor = Console.ForegroundColor;
            Console.ForegroundColor = ConsoleColor.Red;
            Console.Error.WriteLine(message);
            Console.ForegroundColor = previousColor;
        }

        // Write to log file if logging is enabled
        _logWriter?.WriteLine(message);
    }

    /// <summary>
    ///     Disposes resources used by the <see cref="Context"/>.
    /// </summary>
    public void Dispose()
    {
        // Close and dispose the log file writer if it exists, then the scope of the run
        _logWriter?.Dispose();
        _logWriter = null;
        Scope.Dispose();
    }

    /// <summary>
    ///     Helper class for parsing command-line arguments.
    /// </summary>
    private sealed class ArgumentParser
    {
        /// <summary>
        ///     Every option name the parser accepts; keep in step with <see cref="ParseArgument"/>.
        /// </summary>
        /// <remarks>
        ///     An option that takes a value must not swallow another option of the tool as that value
        ///     (for example <c>--log --silent</c>), so the next token is checked against this exact list,
        ///     which covers the global options and the options of every language subcommand. Other values
        ///     that start with <c>-</c> are still accepted.
        /// </remarks>
        private static readonly HashSet<string> KnownOptions = new(StringComparer.Ordinal)
        {
            "-v", "--version",
            "-?", "-h", "--help",
            "--silent",
            "--validate",
            "--log",
            "--results", "--result",
            "--depth",
            "--title",
            "--no-title",
            "--compact-members",
            "--keep-stale-pages",
            "--manifest-key",
            "--page-list-peer",
            "--format",
            "--assembly",
            "--xml-doc",
            "--includes",
            "--api-headers",
            "--output",
            "--visibility",
            "--include-obsolete",
            "--exclude",
            "--reference-paths",
            "--external-link",
            "--namespace-doc",
            "--enforce-docs",
            "--enforce-docs-severity",
            "--library-name",
            "--library-description",
            "--library-description-file",
            "--defines",
            "--cpp-standard",
            "--clang-path",
            "--clang-timeout-ms",
            "--clang-arg",
            "--source"
        };

        /// <summary>
        ///     Gets a value indicating whether the version flag was specified.
        /// </summary>
        public bool Version { get; private set; }

        /// <summary>
        ///     Gets a value indicating whether the help flag was specified.
        /// </summary>
        public bool Help { get; private set; }

        /// <summary>
        ///     Gets a value indicating whether the silent flag was specified.
        /// </summary>
        public bool Silent { get; private set; }

        /// <summary>
        ///     Gets a value indicating whether the validate flag was specified.
        /// </summary>
        public bool Validate { get; private set; }

        /// <summary>
        ///     Gets the log file path.
        /// </summary>
        public string? LogFile { get; private set; }

        /// <summary>
        ///     Gets the validation results file path.
        /// </summary>
        public string? ResultsFile { get; private set; }

        /// <summary>
        ///     Gets the output format for generated Markdown documentation.
        ///     Defaults to <see cref="OutputFormat.GradualDisclosure"/>.
        /// </summary>
        public OutputFormat Format { get; private set; } = OutputFormat.GradualDisclosure;

        /// <summary>
        ///     Gets the heading depth for markdown output.
        /// </summary>
        public int HeadingDepth { get; private set; } = 1;

        /// <summary>
        ///     Gets the top heading text from <c>--title</c>, or <see langword="null"/> when absent.
        /// </summary>
        public string? Title { get; private set; }

        /// <summary>
        ///     Gets a value indicating whether the <c>--no-title</c> flag was specified.
        /// </summary>
        public bool NoTitle { get; private set; }

        /// <summary>
        ///     Gets a value indicating whether the <c>--compact-members</c> flag was specified.
        /// </summary>
        public bool CompactMembers { get; private set; }

        /// <summary>
        ///     Gets a value indicating whether the <c>--keep-stale-pages</c> flag was specified.
        /// </summary>
        public bool KeepStalePages { get; private set; }

        /// <summary>
        ///     Gets the validated page list key from <c>--manifest-key</c>, or <see langword="null"/> when absent.
        /// </summary>
        public string? ManifestKey { get; private set; }

        /// <summary>
        ///     Gets the folders from repeated <c>--page-list-peer</c> options, in order.
        /// </summary>
        public List<string> PageListPeers { get; } = [];

        /// <summary>
        ///     Gets the language subcommand (<c>dotnet</c>, <c>cpp</c>, or null if not specified).
        /// </summary>
        public string? Language { get; private set; }

        /// <summary>
        ///     Gets the path to the .NET assembly.
        /// </summary>
        public string? Assembly { get; private set; }

        /// <summary>
        ///     Gets the path to the XML documentation file.
        /// </summary>
        public string? XmlDoc { get; private set; }

        /// <summary>
        ///     Gets the include directory paths for the C++ language subcommand.
        ///     Accumulated by repeated <c>--includes</c> invocations; each invocation appends
        ///     one plain directory path.
        /// </summary>
        public List<string> Includes { get; } = new List<string>();

        /// <summary>
        ///     Gets the ordered list of glob and exclusion pattern strings for the C++ language subcommand.
        ///     Accumulated by repeated <c>--api-headers</c> invocations; each invocation appends
        ///     one pattern (with or without a leading <c>!</c>). Order is preserved for
        ///     gitignore-style last-match-wins evaluation.
        /// </summary>
        public List<string> ApiHeaders { get; } = new List<string>();

        /// <summary>
        ///     Gets the output directory.
        /// </summary>
        public string? Output { get; private set; }

        /// <summary>
        ///     Gets the visibility filter value.
        /// </summary>
        public string? Visibility { get; private set; }

        /// <summary>
        ///     Gets a value indicating whether to include obsolete members.
        /// </summary>
        public bool IncludeObsolete { get; private set; }

        /// <summary>
        ///     Gets the wildcard exclude patterns for the .NET language subcommand.
        ///     Accumulated by repeated <c>--exclude</c> invocations; each invocation appends
        ///     one <c>*</c>-wildcard pattern matched against full namespace and type names.
        /// </summary>
        public List<string> Excludes { get; } = new List<string>();

        /// <summary>
        ///     Gets the referenced assembly DLL paths for the .NET language subcommand.
        ///     Accumulated by repeated <c>--reference-paths</c> invocations; each invocation
        ///     appends one path used to resolve cross-assembly <c>&lt;inheritdoc /&gt;</c> targets.
        /// </summary>
        public List<string> ReferencePaths { get; } = new List<string>();

        /// <summary>
        ///     Gets the <c>Assembly=path</c> external link entries accumulated by repeated
        ///     <c>--external-link</c> invocations.
        /// </summary>
        public List<string> ExternalLinks { get; } = new List<string>();

        /// <summary>
        ///     Gets the <c>Namespace=path</c> namespace doc entries accumulated by repeated
        ///     <c>--namespace-doc</c> invocations, each for a different namespace.
        /// </summary>
        public List<string> NamespaceDocs { get; } = new List<string>();

        /// <summary>
        ///     Gets the documentation-coverage enforcement visibility tier value.
        ///     <see langword="null"/> when <c>--enforce-docs</c> was not supplied (enforcement disabled).
        /// </summary>
        public string? EnforceDocs { get; private set; }

        /// <summary>
        ///     Gets the documentation-coverage enforcement severity value.
        /// </summary>
        public string EnforceDocsSeverity { get; private set; } = "Warning";

        /// <summary>
        ///     Gets the library name for the C++ documentation root heading.
        ///     Optional — when <see langword="null"/>, the tool derives it from the output directory.
        /// </summary>
        public string? LibraryName { get; private set; }

        /// <summary>
        ///     Gets an optional description for the library introduction. Shared across the
        ///     <c>dotnet</c>, <c>cpp</c>, and <c>vhdl</c> subcommands. Optional — omitted when
        ///     <see langword="null"/>.
        /// </summary>
        public string? LibraryDescription { get; private set; }

        /// <summary>
        ///     Gets the path of a Markdown file holding the library description. Shared across the
        ///     <c>dotnet</c>, <c>cpp</c>, and <c>vhdl</c> subcommands. Optional — <see langword="null"/>
        ///     when <c>--library-description-file</c> was not given.
        /// </summary>
        public string? LibraryDescriptionFile { get; private set; }

        /// <summary>
        ///     Gets the preprocessor definitions parsed from the <c>--defines</c> comma-separated list.
        /// </summary>
        public string[] Defines { get; private set; } = [];

        /// <summary>
        ///     Gets the C++ language standard passed to Clang.
        ///     Optional — when <see langword="null"/>, the tool defaults to <c>c++17</c>.
        /// </summary>
        public string? CppStandard { get; private set; }

        /// <summary>
        ///     Gets the path to the clang executable, overriding automatic discovery.
        ///     Optional — when <see langword="null"/>, clang is located via PATH, xcrun (macOS),
        ///     or vswhere (Windows).
        /// </summary>
        public string? ClangPath { get; private set; }

        /// <summary>
        ///     Gets the timeout in milliseconds for the clang subprocess.
        ///     Optional — when <see langword="null"/>, <c>APIMARK_CLANG_TIMEOUT_MS</c> or the
        ///     built-in 120000ms default is used.
        /// </summary>
        public int? ClangTimeoutMilliseconds { get; private set; }

        /// <summary>
        ///     Gets the extra clang arguments accumulated by repeated <c>--clang-arg</c> invocations,
        ///     in command-line order; each invocation appends one argument verbatim.
        /// </summary>
        public List<string> ClangArgs { get; } = new List<string>();

        /// <summary>
        ///     Gets the VHDL source glob patterns from repeated --source flags.
        /// </summary>
        public List<string> Sources { get; } = new List<string>();

        /// <summary>
        ///     Parses command-line arguments using a single-pass strategy.
        /// </summary>
        /// <param name="args">Command-line arguments.</param>
        /// <remarks>
        ///     Standard flags (<c>-v</c>, <c>--version</c>, <c>--help</c>, <c>--silent</c>, etc.) are
        ///     valid anywhere in the argument list. The language subcommand is the first positional
        ///     non-flag token. Language-specific options may appear anywhere after the language is found.
        /// </remarks>
        public void ParseArguments(string[] args)
        {
            // Validate input
            ArgumentNullException.ThrowIfNull(args);

            // Expand any "@<file>" response-file tokens into their constituent arguments before
            // the rest of parsing runs, so ParseArgument/its callers are unaware of the
            // substitution.
            args = ExpandResponseFileArguments(args);

            int i = 0;
            while (i < args.Length)
            {
                var arg = args[i++];
                i = ParseArgument(arg, args, i);
            }
        }

        /// <summary>
        ///     Expands any <c>@&lt;file&gt;</c> response-file tokens in <paramref name="args"/> into
        ///     their constituent arguments, one per non-blank line of the referenced file.
        /// </summary>
        /// <remarks>
        ///     This is a single, non-recursive expansion pass: a line read from a response file is
        ///     never itself re-checked for a leading, unescaped <c>@</c> that would trigger a
        ///     nested response-file expansion — a response-file line starting with a single
        ///     <c>@</c> always passes through as a literal argument. Tokens that do not start with
        ///     <c>@</c> also pass through unchanged. Blank/whitespace-only lines in a response file
        ///     are skipped so authors can use blank lines for readability without producing empty
        ///     arguments. This convention exists so that MSBuild-driven invocations (e.g. a large,
        ///     harvested <c>ApiMarkReferencePaths</c> list) can avoid operating-system command-line
        ///     length limits by writing arguments to a file and passing a single <c>@&lt;file&gt;</c>
        ///     token instead.
        ///     A legitimate argument value that itself needs to start with a literal <c>@</c>
        ///     (for example a library description or defines value) can be written as
        ///     <c>@@rest</c>: a leading <c>@@</c> is treated as an escape for a literal leading
        ///     <c>@</c> and is passed through as <c>@rest</c> without response-file expansion,
        ///     rather than being misinterpreted as a response-file token. This escape is honored
        ///     consistently whether the <c>@@rest</c> token appears directly on the command line
        ///     or as a line within an expanded response file, so a value forwarded via either path
        ///     round-trips to the same literal result. The escape and response-file grammars are
        ///     not fully orthogonal in one narrow corner case: a response file whose own file name
        ///     starts with <c>@</c> (e.g. a file literally named <c>@config.rsp</c>) cannot be
        ///     referenced via this convention, since the token that would name it
        ///     (<c>@@config.rsp</c>) is instead interpreted as the escaped literal value
        ///     <c>@config.rsp</c>. This is considered acceptable: such a file name is exceedingly
        ///     unlikely in practice.
        /// </remarks>
        /// <param name="args">The raw, unexpanded command-line arguments.</param>
        /// <returns>The arguments with any response-file tokens expanded in place.</returns>
        /// <exception cref="ArgumentException">
        ///     Thrown when a response-file token references a file that does not exist or cannot be
        ///     read, naming the offending path.
        /// </exception>
        private static string[] ExpandResponseFileArguments(string[] args)
        {
            List<string>? expanded = null;
            for (var i = 0; i < args.Length; i++)
            {
                var arg = args[i];
                if (arg.StartsWith("@@", StringComparison.Ordinal))
                {
                    // Escaped literal: "@@rest" means a literal argument "@rest", not a
                    // response-file token. Strip exactly one leading '@'.
                    expanded ??= new List<string>(args[..i]);
                    expanded.Add(arg[1..]);
                }
                else if (arg.Length > 1 && arg[0] == '@')
                {
                    // Once a response-file token is seen, switch to building an explicit list
                    // (rather than mutating/returning the original array), copying every prior
                    // pass-through argument first.
                    expanded ??= new List<string>(args[..i]);

                    var responseFilePath = arg[1..];
                    expanded.AddRange(ReadResponseFileArguments(responseFilePath));
                }
                else
                {
                    expanded?.Add(arg);
                }
            }

            return expanded?.ToArray() ?? args;
        }

        /// <summary>
        ///     Reads the arguments from a single response file, skipping blank lines and honoring the
        ///     <c>@@</c> literal-<c>@</c> escape.
        /// </summary>
        /// <param name="responseFilePath">Path to the response file.</param>
        /// <returns>The arguments, one per non-blank line.</returns>
        /// <exception cref="ArgumentException">Thrown when the file cannot be read.</exception>
        private static IEnumerable<string> ReadResponseFileArguments(string responseFilePath)
        {
            string[] lines;
            try
            {
                lines = File.ReadAllLines(responseFilePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new ArgumentException(
                    $"Unable to read response file '{responseFilePath}': {ex.Message}", ex);
            }

            // Apply the same "@@" escape used for top-level arguments: a line beginning with "@@" is a
            // literal value starting with '@', not a nested response-file reference. Lines beginning
            // with a single '@' are NOT expanded recursively (single-pass semantics) and pass through
            // unchanged.
            return lines
                .Where(line => !string.IsNullOrWhiteSpace(line))
                .Select(line => line.StartsWith("@@", StringComparison.Ordinal) ? line[1..] : line);
        }

        /// <summary>
        ///     Parses a single argument and returns the updated index.
        /// </summary>
        /// <param name="arg">Argument to parse.</param>
        /// <param name="args">All arguments.</param>
        /// <param name="index">Current index (pointing past <paramref name="arg"/>).</param>
        /// <returns>Updated index after consuming any value token for this argument.</returns>
        private int ParseArgument(string arg, string[] args, int index)
        {
            switch (arg)
            {
                case "-v":
                case "--version":
                    Version = true;
                    return index;

                case "-?":
                case "-h":
                case "--help":
                    Help = true;
                    return index;

                case "--silent":
                    Silent = true;
                    return index;

                case "--validate":
                    Validate = true;
                    return index;

                case "--log":
                    LogFile = GetRequiredStringArgument(arg, args, index, "a filename argument");
                    return index + 1;

                case "--results":
                case "--result":
                    ResultsFile = GetRequiredStringArgument(arg, args, index, "a results filename argument");
                    return index + 1;

                case "--depth":
                    // Context validates the first-principles range (1–6: valid ATX heading levels in Markdown).
                    // Format-specific constraints (e.g. single-file requires depth ≤ 3 to keep member headings
                    // at H6 or above) are enforced by the program layer after all arguments are known, not here.
                    HeadingDepth = GetRequiredIntArgument(arg, args, index, "a heading depth argument", 1, 6);
                    return index + 1;

                case "--title":
                    {
                        // A blank title cannot be written as a heading; leaving the heading out is
                        // the separate --no-title flag, so point the user at it. Combining --title
                        // with --no-title is a cross-argument check made by the program layer.
                        var title = GetRequiredStringArgument(arg, args, index, "a title argument");
                        if (string.IsNullOrWhiteSpace(title))
                        {
                            throw new ArgumentException("--title requires a non-empty title; use --no-title to omit the heading");
                        }

                        Title = title;
                        return index + 1;
                    }

                case "--no-title":
                    NoTitle = true;
                    return index;

                case "--compact-members":
                    CompactMembers = true;
                    return index;

                case "--keep-stale-pages":
                    KeepStalePages = true;
                    return index;

                case "--manifest-key":
                    {
                        // The key becomes part of a file name in the output folder, so only the safe
                        // grammar of OutputManifest is accepted: it can never leave the folder, and a
                        // key that starts with a letter or digit is never mistaken for an option
                        var key = GetRequiredStringArgument(arg, args, index, "a page list key argument");
                        if (!OutputManifest.IsValidKey(key))
                        {
                            throw new ArgumentException(
                                $"--manifest-key requires 1 to {OutputManifest.MaxKeyLength} letters, digits, '-' or '_', " +
                                $"starting with a letter or digit, got '{key}'");
                        }

                        ManifestKey = key;
                        return index + 1;
                    }

                case "--page-list-peer":
                    // Each value is the output folder of another output that uses the same page list
                    PageListPeers.Add(GetRequiredStringArgument(arg, args, index, "a directory path argument"));
                    return index + 1;

                case "--format":
                    {
                        var formatValue = GetRequiredStringArgument(arg, args, index, "a format value argument");
                        Format = formatValue.ToLowerInvariant() switch
                        {
                            "gradual" => OutputFormat.GradualDisclosure,
                            "single-file" => OutputFormat.SingleFile,
                            _ => throw new ArgumentException(
                                $"'{arg}' value must be 'gradual' or 'single-file', got '{formatValue}'."),
                        };

                        return index + 1;
                    }

                // Language-specific options — accepted anywhere; validated at run time if needed
                case "--assembly":
                    Assembly = GetRequiredStringArgument(arg, args, index, "a file path argument");
                    return index + 1;

                case "--xml-doc":
                    XmlDoc = GetRequiredStringArgument(arg, args, index, "a file path argument");
                    return index + 1;

                case "--includes":
                    {
                        // Append each --includes invocation as one plain directory path
                        // — repeated --includes flags accumulate the full list
                        var path = GetRequiredStringArgument(arg, args, index, "a directory path argument");
                        Includes.Add(path);
                        return index + 1;
                    }

                case "--api-headers":
                    {
                        // Append each --api-headers invocation as one pattern string
                        // — may start with '!' for exclusion; order is preserved for gitignore evaluation
                        var pattern = GetRequiredStringArgument(arg, args, index, "a glob pattern argument");
                        ApiHeaders.Add(pattern);
                        return index + 1;
                    }

                case "--output":
                    Output = GetRequiredStringArgument(arg, args, index, "a directory path argument");
                    return index + 1;

                case "--visibility":
                    Visibility = GetRequiredStringArgument(arg, args, index, "a visibility value argument");
                    return index + 1;

                case "--include-obsolete":
                    IncludeObsolete = true;
                    return index;

                case "--exclude":
                    {
                        // Append each --exclude invocation as one wildcard pattern
                        // — repeated --exclude flags accumulate the full list
                        var pattern = GetRequiredStringArgument(arg, args, index, "a wildcard pattern argument");
                        Excludes.Add(pattern);
                        return index + 1;
                    }

                case "--reference-paths":
                    {
                        // Append each --reference-paths invocation as one referenced assembly
                        // DLL path — repeated --reference-paths flags accumulate the full list.
                        // A blank value is silently skipped rather than added: MSBuild's
                        // semicolon-splitting of the ApiMarkReferencePaths property can realistically
                        // produce an empty segment (e.g. a leading/trailing/double semicolon), and an
                        // empty path would otherwise make ExternalXmlDocResolver probe paths relative
                        // to the current working directory, potentially picking up an unrelated .xml
                        // file as if it were external documentation.
                        var path = GetRequiredStringArgument(arg, args, index, "a reference assembly path argument");
                        if (!string.IsNullOrWhiteSpace(path))
                        {
                            ReferencePaths.Add(path);
                        }

                        return index + 1;
                    }

                case "--external-link":
                    {
                        // Each invocation supplies one Assembly=path mapping. Blank values are skipped
                        // (MSBuild semicolon-splitting can produce empty segments); malformed entries
                        // fail fast with a clear message.
                        var entry = GetRequiredStringArgument(arg, args, index, "an Assembly=path argument");
                        if (!string.IsNullOrWhiteSpace(entry))
                        {
                            var separator = entry.IndexOf('=');
                            if (separator <= 0 || separator == entry.Length - 1 ||
                                string.IsNullOrWhiteSpace(entry.Substring(0, separator)) ||
                                string.IsNullOrWhiteSpace(entry.Substring(separator + 1)))
                            {
                                throw new ArgumentException(
                                    $"--external-link requires an Assembly=path value but got '{entry}'");
                            }

                            ExternalLinks.Add(entry);
                        }

                        return index + 1;
                    }

                case "--namespace-doc":
                    {
                        // Each invocation maps one namespace to one Markdown file, split at the first =
                        // (a path may hold more). Blank values are skipped, as for --external-link;
                        // malformed entries and a namespace mapped twice fail fast with a clear message
                        var entry = GetRequiredStringArgument(arg, args, index, "a Namespace=path argument");
                        if (!string.IsNullOrWhiteSpace(entry))
                        {
                            var separator = entry.IndexOf('=');
                            if (separator <= 0 ||
                                string.IsNullOrWhiteSpace(entry.Substring(0, separator)) ||
                                string.IsNullOrWhiteSpace(entry.Substring(separator + 1)))
                            {
                                throw new ArgumentException(
                                    $"--namespace-doc requires a Namespace=path value but got '{entry}'");
                            }

                            var namespaceName = entry.Substring(0, separator).Trim();
                            if (NamespaceDocs.Any(e => string.Equals(e.Substring(0, e.IndexOf('=')).Trim(), namespaceName, StringComparison.Ordinal)))
                            {
                                throw new ArgumentException(
                                    $"--namespace-doc maps namespace '{namespaceName}' more than once");
                            }

                            NamespaceDocs.Add(entry);
                        }

                        return index + 1;
                    }

                case "--enforce-docs":
                    EnforceDocs = GetRequiredStringArgument(arg, args, index, "an enforcement visibility value argument");
                    return index + 1;

                case "--enforce-docs-severity":
                    EnforceDocsSeverity = GetRequiredStringArgument(arg, args, index, "an enforcement severity value argument");
                    return index + 1;

                case "--library-name":
                    LibraryName = GetRequiredStringArgument(arg, args, index, "a library name argument");
                    return index + 1;

                case "--library-description":
                    LibraryDescription = GetRequiredStringArgument(arg, args, index, "a description argument");
                    return index + 1;

                case "--library-description-file":
                    LibraryDescriptionFile = GetRequiredStringArgument(arg, args, index, "a Markdown file path argument");
                    return index + 1;

                case "--defines":
                    Defines = GetRequiredStringArgument(arg, args, index, "a comma-separated defines argument")
                        .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                    return index + 1;

                case "--cpp-standard":
                    CppStandard = GetRequiredStringArgument(arg, args, index, "a C++ standard argument");
                    return index + 1;

                case "--clang-path":
                    ClangPath = GetRequiredStringArgument(arg, args, index, "a clang executable path argument");
                    return index + 1;

                case "--clang-timeout-ms":
                    ClangTimeoutMilliseconds = GetRequiredIntArgument(
                        arg, args, index, "a clang timeout in milliseconds argument", 1000, int.MaxValue);
                    return index + 1;

                case "--clang-arg":
                    {
                        // Append each --clang-arg value verbatim, in order; the value may start with
                        // '-' (such as --target=arm-none-eabi) because only the tool's own option names
                        // are rejected as values. A blank value is skipped, as for --reference-paths,
                        // because MSBuild's semicolon-splitting of ApiMarkClangArgs can produce one.
                        var clangArg = GetRequiredStringArgument(arg, args, index, "a clang argument");
                        if (!string.IsNullOrWhiteSpace(clangArg))
                        {
                            ClangArgs.Add(clangArg);
                        }

                        return index + 1;
                    }

                case "--source":
                    {
                        var pattern = GetRequiredStringArgument(arg, args, index, "a glob pattern argument");
                        Sources.Add(pattern);
                        return index + 1;
                    }

                default:
                    // First positional non-flag token is the language subcommand
                    if (!arg.StartsWith('-') && Language == null)
                    {
                        Language = arg;
                        return index;
                    }

                    // No parameter name: Program prints the message, which must not end in "(Parameter 'args')"
                    throw new ArgumentException($"Unsupported argument '{arg}'");
            }
        }

        /// <summary>
        ///     Gets a required string argument value from the argument array.
        /// </summary>
        /// <param name="arg">Argument name (used in error messages).</param>
        /// <param name="args">All arguments.</param>
        /// <param name="index">Index of the value token.</param>
        /// <param name="description">Description of what is required (used in error messages).</param>
        /// <returns>The string value at <paramref name="index"/>.</returns>
        /// <exception cref="ArgumentException">
        ///     Thrown when the value is missing or is one of the tool's own option names.
        /// </exception>
        private static string GetRequiredStringArgument(string arg, string[] args, int index, string description)
        {
            if (index >= args.Length)
            {
                throw new ArgumentException($"{arg} requires {description}");
            }

            // Another option of the tool in place of the value means the value is missing; any other
            // value, including one that starts with '-', is accepted
            var value = args[index];
            if (KnownOptions.Contains(value))
            {
                throw new ArgumentException($"{arg} requires {description} but got another flag '{value}'");
            }

            return value;
        }

        /// <summary>
        ///     Gets a required integer argument value from the argument array.
        /// </summary>
        /// <param name="arg">Argument name (used in error messages).</param>
        /// <param name="args">All arguments.</param>
        /// <param name="index">Index of the value token.</param>
        /// <param name="description">Description of what is required (used in error messages).</param>
        /// <param name="min">Minimum valid value (inclusive).</param>
        /// <param name="max">Maximum valid value (inclusive).</param>
        /// <returns>The integer value at <paramref name="index"/> in [<paramref name="min"/>, <paramref name="max"/>].</returns>
        private static int GetRequiredIntArgument(string arg, string[] args, int index, string description, int min = 1, int max = int.MaxValue)
        {
            var value = GetRequiredStringArgument(arg, args, index, description);
            if (!int.TryParse(value, out var result) || result < min || result > max)
            {
                throw new ArgumentException($"{arg} requires an integer between {min} and {max} for {description}");
            }

            return result;
        }
    }
}
