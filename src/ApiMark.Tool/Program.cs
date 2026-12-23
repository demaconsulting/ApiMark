// cspell:ignore FEFF
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Xml;
using ApiMark.Core;
using ApiMark.Cpp;
using ApiMark.DotNet;
using ApiMark.Tool.Cli;
using ApiMark.Tool.SelfTest;
using ApiMark.Vhdl;
using CppApiVisibility = ApiMark.Cpp.ApiVisibility;
using DotNetApiVisibility = ApiMark.DotNet.ApiVisibility;

namespace ApiMark.Tool;

/// <summary>
///     CLI entry point for the ApiMark documentation tool.
/// </summary>
/// <remarks>
///     <para>
///         The <c>help</c> command, when it is the first argument, is answered by
///         <see cref="Cli.HelpCommand"/> before the options are parsed. Otherwise, dispatch is
///         priority-ordered: version check first (no banner), then banner, then help,
///         then self-validation, then main tool logic. Only the highest-priority matching action
///         is executed per invocation.
///     </para>
///     <para>
///         Expected failures (see <see cref="IsExpectedError"/>) that reach <see cref="Main"/> have
///         their messages written to stderr as <c>Error: {message}</c>, and exit code 1 is returned
///         without a stack trace. Any other exception propagated out of <see cref="Main"/> is
///         re-thrown so that the runtime can record it in event logs.
///     </para>
/// </remarks>
internal static class Program
{
    /// <summary>The <c>dotnet</c> language subcommand identifier.</summary>
    private const string DotNetLanguageId = "dotnet";

    /// <summary>The <c>cpp</c> language subcommand identifier.</summary>
    private const string CppLanguageId = "cpp";

    /// <summary>The <c>vhdl</c> language subcommand identifier.</summary>
    private const string VhdlLanguageId = "vhdl";

    /// <summary>
    ///     The most lines an inline <c>--library-description</c> may have without
    ///     <see cref="LongInlineDescriptionWarningCode"/>; a longer text belongs in a Markdown file.
    /// </summary>
    private const int MaxInlineDescriptionLines = 20;

    /// <summary>
    ///     The most characters an inline <c>--library-description</c> may have without
    ///     <see cref="LongInlineDescriptionWarningCode"/>.
    /// </summary>
    private const int MaxInlineDescriptionCharacters = 2000;

    /// <summary>The code of the warning for a long inline library description.</summary>
    private const string LongInlineDescriptionWarningCode = "APIMARK001";

    /// <summary>
    ///     Gets the application version string.
    /// </summary>
    /// <remarks>
    ///     The version is read from the <see cref="AssemblyInformationalVersionAttribute"/> via
    ///     reflection on every access. Callers that need the value more than once should store
    ///     the result locally.
    /// </remarks>
    public static string Version
    {
        get
        {
            // Read the informational version from assembly metadata; fall back to AssemblyVersion
            // or a safe default when neither attribute is present (e.g., during unit tests)
            var assembly = typeof(Program).Assembly;
            return assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                   ?? assembly.GetName().Version?.ToString()
                   ?? "0.0.0";
        }
    }

    /// <summary>
    ///     Application entry point.
    /// </summary>
    /// <param name="args">Command-line arguments from the host environment.</param>
    /// <returns>0 on success; non-zero on error.</returns>
    /// <exception cref="Exception">
    ///     Thrown when an unexpected error occurs; re-thrown after writing to stderr.
    /// </exception>
    /// <remarks>
    ///     The <c>help</c> command is answered first, by <see cref="HelpCommand"/>, before the
    ///     command-line options are parsed: <c>help</c> is a command and not an option or a language,
    ///     so <see cref="Context.Create"/> would not recognize it. Its exit code is returned as is.
    /// </remarks>
    public static int Main(string[] args)
    {
        try
        {
            // Answer the help command before the options are parsed
            if (HelpCommand.Default.TryRun(args, out var helpExitCode))
            {
                return helpExitCode;
            }

            // Create context from command-line arguments; argument parsing failures throw here
            using var context = Context.Create(args);

            // Run the program logic and return the exit code
            Run(context);
            return context.ExitCode;
        }
        catch (Exception ex) when (IsExpectedError(ex))
        {
            // Print expected failures (bad arguments, file or data problems) and return error code
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
        catch (Exception ex)
        {
            // Print unexpected exceptions and re-throw to generate event logs
            Console.Error.WriteLine($"Unexpected error: {ex.Message}");
            throw;
        }
    }

    /// <summary>
    ///     Determines whether an exception is an expected failure that is reported as a plain error.
    /// </summary>
    /// <param name="ex">The exception that reached <see cref="Main"/>. Must not be null.</param>
    /// <returns>
    ///     <see langword="true"/> for argument and operation errors, file-system errors
    ///     (<see cref="IOException"/> and its subclasses, <see cref="UnauthorizedAccessException"/>),
    ///     bad-data errors (<see cref="FormatException"/>, <see cref="InvalidDataException"/>), and the
    ///     errors of the parsers the tool uses (<see cref="JsonException"/> for the clang JSON AST,
    ///     <see cref="XmlException"/> for XML documentation files, and
    ///     <see cref="BadImageFormatException"/> for an assembly that Mono.Cecil cannot read);
    ///     otherwise <see langword="false"/>.
    /// </returns>
    /// <remarks>
    ///     These failures come from what the user supplied (arguments, files, data), so a one-line
    ///     <c>Error:</c> message and exit code 1 serve the user better than a stack trace and a runtime
    ///     crash code. The VHDL parser reports syntax errors as <see cref="InvalidOperationException"/>,
    ///     and the tool uses no network, so no other exception types are needed. Stateless and
    ///     thread-safe.
    /// </remarks>
    internal static bool IsExpectedError(Exception ex) =>
        ex is ArgumentException
            or InvalidOperationException
            or IOException
            or UnauthorizedAccessException
            or FormatException
            or InvalidDataException
            or JsonException
            or XmlException
            or BadImageFormatException;

    /// <summary>
    ///     Runs the program logic based on the provided context.
    /// </summary>
    /// <param name="context">The context containing command-line arguments and program state.</param>
    /// <remarks>
    ///     Dispatch is priority-ordered: version → banner → help → validate → main tool logic.
    ///     The version flag short-circuits before the banner so that <c>--version</c> output is
    ///     undecorated by the application header.
    /// </remarks>
    public static void Run(Context context)
    {
        // Priority 1: Version query — short-circuits before banner
        if (context.Version)
        {
            context.WriteLine(Version);
            return;
        }

        // Print application banner for all remaining paths
        PrintBanner(context);

        // Priority 2: Help
        if (context.Help)
        {
            PrintHelp(context);
            return;
        }

        // Priority 3: Self-Validation
        if (context.Validate)
        {
            Validation.Run(context);
            return;
        }

        // Priority 4: Main tool functionality
        RunToolLogic(context);
    }

    /// <summary>
    ///     Runs the main tool logic — validates required options, constructs the generator, and generates output.
    /// </summary>
    /// <param name="context">The context containing parsed options and program state.</param>
    /// <remarks>
    ///     After the pages are written, this run's page list of the output folder (the plain list, or the
    ///     one named by <c>--manifest-key</c>) is updated and the pages an earlier run with the same list
    ///     wrote but this run did not are deleted (see <see cref="OutputManifest"/>), unless
    ///     <c>--keep-stale-pages</c> was given; pages that another page list in the folder names are
    ///     never deleted. A run that fails while writing pages deletes nothing. A run whose output
    ///     folder is, after links, the folder of a <c>--page-list-peer</c> never gets here:
    ///     <see cref="Context.Create"/> rejects it before it opens the log or anything is written.
    /// </remarks>
    private static void RunToolLogic(Context context)
    {
        if (!ValidateRequiredOptions(context))
        {
            return;
        }

        // Reject a contradictory heading configuration: --title replaces the top heading and
        // --no-title removes it, so silently preferring one would hide a configuration error
        // (for example from MSBuild properties merged from several files). This applies to both
        // formats, because --title also sets the gradual-disclosure index heading.
        if (context.Title is not null && context.NoTitle)
        {
            context.WriteError("Error: --title and --no-title cannot be used together.");
            return;
        }

        // Reject a landing text given twice: the inline text and the file would each be expected to
        // appear, so silently preferring one would hide a configuration error. A blank value counts
        // as not given, as MSBuild forwards no empty property.
        if (!string.IsNullOrWhiteSpace(context.LibraryDescription) && !string.IsNullOrWhiteSpace(context.LibraryDescriptionFile))
        {
            context.WriteError(
                "Error: --library-description and --library-description-file cannot be used together " +
                "(MSBuild: ApiMarkLibraryDescription and ApiMarkLibraryDescriptionFile).");
            return;
        }

        // Reject namespace doc files for VHDL, which has no namespaces, so a mapping is never
        // silently dropped
        if (context.Language == VhdlLanguageId && context.NamespaceDocs.Length > 0)
        {
            context.WriteError("Error: --namespace-doc is not supported for the vhdl subcommand; VHDL has no namespaces.");
            return;
        }

        // Enforce the single-file format depth constraint: the single-file emitter writes member
        // headings at depth+3 (assembly at depth, namespace at depth+1, type at depth+2, member
        // at depth+3), so depth > 3 would produce H7+ headings which CommonMark does not support.
        // Each option that removes a heading level from the deepest heading raises the limit.
        // This check lives here (not in Context) because it is a format-specific, cross-argument
        // constraint discoverable only after --format, --depth, and the heading options are known.
        var maxSingleFileDepth = GetMaxSingleFileDepth(context);
        if (context.Format == OutputFormat.SingleFile && context.HeadingDepth > maxSingleFileDepth)
        {
            // With compact members the deepest headings are the type headings, not the member headings
            var deepestHeadings = context.CompactMembers ? "type headings" : "member headings";
            context.WriteError(
                $"--depth must be 1-{maxSingleFileDepth} for single-file output " +
                $"({deepestHeadings} would exceed H6 at depth {context.HeadingDepth}).");
            return;
        }

        // --enforce-docs is validated per-subcommand in CreateGenerator, then applied uniformly
        // below via IDocumentationCoverageCapable for whichever language generator is active.

        // A long inline landing text is advice, never an error: suggest the Markdown file instead
        WarnOnLongInlineDescription(context);

        try
        {
            // Read the landing text and the namespace doc files first, so a missing or unreadable file
            // fails before any page is written; then construct the generator and parse symbols.
            // Documentation coverage (when requested) must be checked before Emit, which disposes the
            // parsed assembly
            var landingText = ReadLandingText(context);
            var namespaceDocs = ReadNamespaceDocs(context);
            var generator = CreateGenerator(context, landingText, namespaceDocs);
            var emitter = generator.Parse(context);

            if (!string.IsNullOrEmpty(context.EnforceDocs) && generator is IDocumentationCoverageCapable coverageCapable)
            {
                ReportDocumentationCoverage(context, coverageCapable.CheckDocumentationCoverage(context.EnforceDocs));
            }
            else if (!string.IsNullOrEmpty(context.EnforceDocs))
            {
                // Defensive fallback: unreachable today since dotnet, cpp, and vhdl all
                // implement IDocumentationCoverageCapable, but keeps a future 4th language
                // generator that does not implement the interface from failing outright.
                context.WriteLine("Note: --enforce-docs is not supported for this generator; ignoring.");
            }

            // Output was already confirmed non-null and non-empty earlier in this method by the
            // required-options check; the null-forgiving operator below suppresses a nullable
            // warning the compiler cannot resolve across that separate validation step. The folder
            // is resolved once through the run's scope (against the working directory captured when
            // the context was created), so the pages and the page list use the same folder
            var outputDirectory = context.Scope.Resolve(context.Output!);
            var factory = new FileMarkdownWriterFactory(outputDirectory);
            var emitConfig = new EmitConfig
            {
                Format = context.Format,
                HeadingDepth = context.HeadingDepth,
                Title = context.Title,
                OmitTitle = context.NoTitle,
                CompactMembers = context.CompactMembers,
            };
            try
            {
                emitter.Emit(factory, emitConfig, context);
            }
            catch (Exception)
            {
                // A failed run keeps the ownership of the pages it already wrote, but deletes
                // nothing: the earlier pages may be all the user has until the error is fixed
                TryRecordPagesAfterFailure(context, outputDirectory, factory);
                throw;
            }

            // All pages are written: list them in this run's page list (named by --manifest-key) and
            // delete the earlier pages not written again, unless --keep-stale-pages asks to keep them.
            // A page list that cannot be written is a warning from OutputManifest, which then deletes
            // nothing, so the exit code is unchanged
            OutputManifest.Update(outputDirectory, context.ManifestKey, factory.WrittenFiles, removeStale: !context.KeepStalePages, context);
        }
        // Catch all generator construction and execution errors so failures produce
        // clean non-zero exits without an unhandled-exception stack trace
        catch (Exception ex)
        {
            context.WriteError($"Error: {ex.Message}");
        }
    }

    /// <summary>
    ///     Records the pages a failed run wrote in the page list without deleting any page.
    /// </summary>
    /// <param name="context">The context of the run; receives a warning when recording fails.</param>
    /// <param name="outputDirectory">The fully qualified output folder.</param>
    /// <param name="factory">The factory that wrote the pages of the failed run.</param>
    /// <remarks>
    ///     Best effort: the run is already failing, so the original error is always the one the user
    ///     sees. <see cref="OutputManifest"/> reports a page list that cannot be written as a warning
    ///     itself; any other unexpected failure is also reported as a warning here. Listing the
    ///     pages published before the failure lets the next successful run delete those that it does
    ///     not write again; the page whose writing failed was not published and keeps its earlier content.
    /// </remarks>
    private static void TryRecordPagesAfterFailure(Context context, string outputDirectory, FileMarkdownWriterFactory factory)
    {
        try
        {
            OutputManifest.Update(outputDirectory, context.ManifestKey, factory.WrittenFiles, removeStale: false, context);
        }
        catch (Exception ex)
        {
            // Catch every exception, not only the expected ones: any exception escaping here would
            // replace the original Emit error, which is the one the user needs to see and fix
            context.WriteLine($"Warning: could not update the ApiMark page list: {ex.Message}");
        }
    }

    /// <summary>
    ///     Returns the largest <c>--depth</c> value that keeps every single-file heading at H6 or above.
    /// </summary>
    /// <param name="context">The parsed options; only the heading options are read.</param>
    /// <returns>
    ///     3 by default, because single-file output nests three levels below the first heading;
    ///     one more with <c>--no-title</c>, which removes the top heading level, and one more with
    ///     <c>--compact-members</c>, which writes the member level as entries, not headings.
    /// </returns>
    /// <remarks>
    ///     The limit follows the deepest heading actually written rather than a fixed number, so an
    ///     option that removes a heading level lets the caller start that much deeper. Stateless
    ///     and thread-safe.
    /// </remarks>
    private static int GetMaxSingleFileDepth(Context context)
    {
        // Three levels below the first heading: namespace, type, member
        const int DefaultMaxSingleFileDepth = 3;
        return DefaultMaxSingleFileDepth + (context.NoTitle ? 1 : 0) + (context.CompactMembers ? 1 : 0);
    }

    /// <summary>
    ///     Validates the language subcommand and its required options, writing an error and the
    ///     help text when a required option is missing.
    /// </summary>
    /// <param name="context">The context containing parsed options and program state.</param>
    /// <returns><see langword="true"/> when all required options are present; otherwise <see langword="false"/>.</returns>
    private static bool ValidateRequiredOptions(Context context)
    {
        // Require a language subcommand before validating language-specific options
        if (string.IsNullOrEmpty(context.Language))
        {
            context.WriteError("Error: No language subcommand specified.");
            PrintHelp(context);
            return false;
        }

        // Require --output for every language subcommand
        if (string.IsNullOrEmpty(context.Output))
        {
            context.WriteError("Error: --output is required.");
            PrintHelp(context);
            return false;
        }

        // Validate dotnet-specific required options before constructing the generator
        if (context.Language == DotNetLanguageId && string.IsNullOrEmpty(context.Assembly))
        {
            context.WriteError("Error: --assembly is required for the dotnet subcommand.");
            PrintHelp(context);
            return false;
        }

        if (context.Language == DotNetLanguageId && string.IsNullOrEmpty(context.XmlDoc))
        {
            context.WriteError("Error: --xml-doc is required for the dotnet subcommand.");
            PrintHelp(context);
            return false;
        }

        // Validate cpp-specific required options before constructing the generator.
        // Whitespace-only entries in the Includes array are treated as absent for this check.
        if (context.Language == CppLanguageId && !context.Includes.Any(s => !string.IsNullOrWhiteSpace(s)))
        {
            context.WriteError("Error: --includes is required for the cpp subcommand.");
            PrintHelp(context);
            return false;
        }

        // Validate vhdl-specific required options: at least one non-empty, non-exclusion --source
        // pattern must be provided so the generator has something to scan.
        if (context.Language == VhdlLanguageId &&
            !context.Sources.Any(s => !s.StartsWith('!') && !string.IsNullOrWhiteSpace(s)))
        {
            context.WriteError("Error: at least one non-exclusion --source pattern is required for the vhdl subcommand.");
            PrintHelp(context);
            return false;
        }

        return true;
    }

    /// <summary>
    ///     Writes the documentation-coverage scan results to the context output stream, and
    ///     signals a build failure via <see cref="Context.WriteError"/> when the configured
    ///     severity is <c>Error</c> and at least one violation was found.
    /// </summary>
    /// <param name="context">The CLI context used to write output and, potentially, an error.</param>
    /// <param name="result">The documentation coverage scan result.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <see cref="Context.EnforceDocsSeverity"/> is not a recognized value.
    /// </exception>
    private static void ReportDocumentationCoverage(Context context, DocumentationCoverageResult result)
    {
        if (!Enum.TryParse<EnforcementSeverity>(context.EnforceDocsSeverity, ignoreCase: true, out var severity))
        {
            throw new ArgumentException(
                $"Invalid --enforce-docs-severity value '{context.EnforceDocsSeverity}'. " +
                $"Valid values are: {string.Join(", ", Enum.GetNames<EnforcementSeverity>())}.");
        }

        context.WriteLine("Documentation coverage check:");
        foreach (var item in result.UndocumentedItems)
        {
            context.WriteLine($"  [Undocumented] {item.Kind}: {item.DisplayName}");
        }

        context.WriteLine($"Documentation coverage: {result.UndocumentedCount} undocumented of {result.CheckedCount} checked.");

        // Only a single summary line goes through WriteError (which sets ExitCode = 1) — per-item
        // WriteError calls would be disproportionately noisy for what is, in essence, one failure
        if (result.HasViolations && severity == EnforcementSeverity.Error)
        {
            context.WriteError(
                $"Error: {result.UndocumentedCount} undocumented API item(s) found (--enforce-docs-severity Error).");
        }
    }

    /// <summary>Severity applied when documentation-coverage enforcement finds undocumented items.</summary>
    private enum EnforcementSeverity
    {
        /// <summary>Undocumented items are reported but do not fail the build.</summary>
        Warning,

        /// <summary>Undocumented items are reported and cause the build to fail.</summary>
        Error,
    }

    /// <summary>
    ///     Warns, with code <see cref="LongInlineDescriptionWarningCode"/>, when the inline
    ///     <c>--library-description</c> is longer than <see cref="MaxInlineDescriptionLines"/> lines or
    ///     <see cref="MaxInlineDescriptionCharacters"/> characters.
    /// </summary>
    /// <param name="context">The parsed options; receives the warning.</param>
    /// <remarks>
    ///     Long landing text in a build property has to be XML-escaped, cannot be linted, and drifts
    ///     from the package README it usually repeats; a Markdown file avoids all three. The text is
    ///     measured after its line endings are converted to <c>\n</c> and its trailing line endings
    ///     removed, so <c>\r\n</c> counts as one line break and a final line ending adds no line.
    ///     Exactly the limit does not warn. The warning never changes the exit code, and a
    ///     <c>--library-description-file</c> is never measured.
    /// </remarks>
    private static void WarnOnLongInlineDescription(Context context)
    {
        if (string.IsNullOrEmpty(context.LibraryDescription))
        {
            return;
        }

        // Measure the text as it will be written: \n line endings, no trailing line breaks
        var text = context.LibraryDescription
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .TrimEnd('\n');
        var lines = text.Length == 0 ? 0 : text.Count(c => c == '\n') + 1;
        if (lines <= MaxInlineDescriptionLines && text.Length <= MaxInlineDescriptionCharacters)
        {
            return;
        }

        var culture = System.Globalization.CultureInfo.InvariantCulture;
        var lineWord = lines == 1 ? "line" : "lines";
        ((IContext)context).WriteWarning(
            LongInlineDescriptionWarningCode,
            $"The library description is {lines.ToString(culture)} {lineWord} " +
            $"({text.Length.ToString("N0", culture)} characters) long; consider moving it to a Markdown file " +
            "with --library-description-file (MSBuild: ApiMarkLibraryDescriptionFile), for example the package README.");
    }

    /// <summary>
    ///     Returns the landing text of <c>api.md</c>: the content of the <c>--library-description-file</c>
    ///     when one was given, otherwise the inline <c>--library-description</c>.
    /// </summary>
    /// <param name="context">The parsed options.</param>
    /// <returns>
    ///     The landing text, or <see langword="null"/> when none was given or the file holds only white
    ///     space, so .NET falls back to the assembly's <c>AssemblyDescriptionAttribute</c>.
    /// </returns>
    /// <remarks>
    ///     The file is an input the operator names, so it is read with plain .NET I/O (see the
    ///     FileScope design). A relative path is resolved against the current directory through the
    ///     run's scope, as <c>--output</c> is. The file must be UTF-8; a leading byte order mark is
    ///     removed, and line endings are left for the Markdown writer to convert.
    /// </remarks>
    /// <exception cref="FileNotFoundException">Thrown when the file does not exist; the message names the path as given and in full.</exception>
    /// <exception cref="InvalidDataException">Thrown when the file is not valid UTF-8.</exception>
    /// <exception cref="IOException">Thrown when the file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Thrown when the file may not be read.</exception>
    private static string? ReadLandingText(Context context)
    {
        if (string.IsNullOrWhiteSpace(context.LibraryDescriptionFile))
        {
            return context.LibraryDescription;
        }

        return ReadMarkdownFile(context, context.LibraryDescriptionFile, "Library description file", string.Empty);
    }

    /// <summary>
    ///     Reads the namespace doc files of <c>--namespace-doc</c> into the namespace texts given to the
    ///     generator.
    /// </summary>
    /// <param name="context">The parsed options.</param>
    /// <returns>
    ///     The text of each file by namespace (ordinal); a file that holds only white space is left out,
    ///     as no text.
    /// </returns>
    /// <remarks>
    ///     Each entry is split at its first <c>=</c>; <see cref="Context"/> already rejected malformed
    ///     entries and namespaces given twice. The files are read like the
    ///     <c>--library-description-file</c> (see <see cref="ReadMarkdownFile"/>).
    /// </remarks>
    /// <exception cref="FileNotFoundException">Thrown when a file does not exist; the message names the namespace and the path.</exception>
    /// <exception cref="InvalidDataException">Thrown when a file is not valid UTF-8.</exception>
    /// <exception cref="IOException">Thrown when a file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Thrown when a file may not be read.</exception>
    private static Dictionary<string, string> ReadNamespaceDocs(Context context)
    {
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in context.NamespaceDocs)
        {
            var separator = entry.IndexOf('=');
            var namespaceName = entry.Substring(0, separator).Trim();
            var path = entry.Substring(separator + 1).Trim();
            var text = ReadMarkdownFile(context, path, "Namespace doc file", $" for namespace '{namespaceName}'");
            if (text is not null)
            {
                texts[namespaceName] = text;
            }
        }

        return texts;
    }

    /// <summary>
    ///     Reads a UTF-8 Markdown file the operator named on the command line.
    /// </summary>
    /// <param name="context">The parsed options; its scope resolves a relative path.</param>
    /// <param name="path">The path as given.</param>
    /// <param name="kind">What the file is, for the messages (for example <c>Library description file</c>).</param>
    /// <param name="qualifier">Text after the quoted path in the messages (for example <c> for namespace 'N'</c>); may be empty.</param>
    /// <returns>The text without a leading byte order mark, or <see langword="null"/> when the file holds only white space.</returns>
    /// <remarks>
    ///     The file is an input the operator names, so it is read with plain .NET I/O (see the
    ///     FileScope design). A relative path is resolved against the current directory through the
    ///     run's scope, as <c>--output</c> is. The file must be UTF-8; a leading byte order mark is
    ///     removed, and line endings are left for the Markdown writer to convert.
    /// </remarks>
    /// <exception cref="FileNotFoundException">Thrown when the file does not exist; the message names the path as given and in full.</exception>
    /// <exception cref="InvalidDataException">Thrown when the file is not valid UTF-8.</exception>
    /// <exception cref="IOException">Thrown when the file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Thrown when the file may not be read.</exception>
    private static string? ReadMarkdownFile(Context context, string path, string kind, string qualifier)
    {
        // Resolve the path the way --output is resolved, and name both forms in the errors
        var fullPath = context.Scope.Resolve(path);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"{kind} '{path}'{qualifier} was not found ('{fullPath}').", fullPath);
        }

        // Decode strictly, so a file in another encoding fails instead of writing replacement characters
        var bytes = File.ReadAllBytes(fullPath);
        string text;
        try
        {
            text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidDataException($"{kind} '{path}'{qualifier} is not valid UTF-8 ('{fullPath}').");
        }

        // Remove the byte order mark; a file with no text is no text at all
        text = text.TrimStart('\uFEFF');
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    /// <summary>
    ///     Converts <c>Assembly=path</c> entries into an assembly-name-to-path dictionary.
    ///     Later entries for the same assembly replace earlier ones. Entries without a
    ///     name before the <c>=</c> are ignored defensively (<see cref="Context"/> already
    ///     rejects them, so this only guards against misuse).
    /// </summary>
    /// <param name="entries">The validated entries from <see cref="Context.ExternalLinks"/>.</param>
    /// <returns>The mapping, keyed case-insensitively by assembly name.</returns>
    private static Dictionary<string, string> ParseExternalLinks(string[] entries)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            var separator = entry.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }

            map[entry.Substring(0, separator).Trim()] = entry.Substring(separator + 1).Trim();
        }

        return map;
    }

    /// <summary>
    ///     Constructs and returns an <see cref="IApiGenerator"/> configured from the parsed context.
    /// </summary>
    /// <param name="context">Fully parsed CLI context.</param>
    /// <param name="landingText">
    ///     The library description (landing text of <c>api.md</c>) from <see cref="ReadLandingText"/>,
    ///     or <see langword="null"/> when none was given.
    /// </param>
    /// <param name="namespaceDocs">
    ///     The namespace texts from <see cref="ReadNamespaceDocs"/>, by namespace; given to the .NET and
    ///     C++ generators (the VHDL subcommand rejects <c>--namespace-doc</c> before this is called).
    /// </param>
    /// <returns>A configured generator ready for <c>Parse</c> to be called.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <see cref="Context.Visibility"/> is not a recognized
    ///     <see cref="DotNetApiVisibility"/> value.
    /// </exception>
    /// <exception cref="NotSupportedException">
    ///     Thrown when <see cref="Context.Language"/> identifies an unrecognized or
    ///     not-yet-implemented language subcommand.
    /// </exception>
    private static IApiGenerator CreateGenerator(Context context, string? landingText, IReadOnlyDictionary<string, string> namespaceDocs)
    {
        // Resolve the visibility: an explicit --visibility wins; otherwise dotnet defaults to
        // PublicAndProtected (protected members are part of the inheritance API surface) while
        // every other language keeps its historical Public default
        var visibilityText = context.Visibility ??
            (context.Language == DotNetLanguageId ? nameof(DotNetApiVisibility.PublicAndProtected) : nameof(DotNetApiVisibility.Public));

        // Parse the visibility string case-insensitively; reject unknown values early
        if (!Enum.TryParse<DotNetApiVisibility>(visibilityText, ignoreCase: true, out var visibility))
        {
            throw new ArgumentException(
                $"Invalid visibility value '{visibilityText}'. " +
                $"Valid values are: {string.Join(", ", Enum.GetNames<DotNetApiVisibility>())}.");
        }

        // Resolve the cpp library name: the explicit --library-name flag takes precedence,
        // falling back to the output directory name or a safe default when neither is set.
        // Trailing path separators are trimmed first because Path.GetFileName returns an
        // empty string when the path ends with a separator (e.g. "docs/api/").
        var outputTrimmed = context.Output?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var defaultLibraryName = !string.IsNullOrEmpty(outputTrimmed) ? Path.GetFileName(outputTrimmed) : "Library";

        // Guard against root-only output paths where Path.GetFileName returns empty —
        // for example when the output path resolves to a drive root after separator trimming
        if (string.IsNullOrEmpty(defaultLibraryName))
        {
            defaultLibraryName = "Library";
        }

        var cppLibraryName = !string.IsNullOrEmpty(context.LibraryName) ? context.LibraryName : defaultLibraryName;

        // Parse the optional --enforce-docs enforcement tier; absent/empty means enforcement is
        // disabled (each generator's own EnforceDocsVisibility option stays null). Validated
        // per-subcommand here so an invalid value fails fast, before Parse runs, for all three
        // languages uniformly.
        var (enforceDocsVisibility, cppEnforceDocsVisibility, vhdlEnforceDocsVisibility) =
            ResolveEnforceDocsTiers(context);

        return context.Language switch
        {
            // Construct a DotNetGenerator from the dotnet-specific options
            DotNetLanguageId => new DotNetGenerator(new DotNetGeneratorOptions
            {
                AssemblyPath = context.Assembly ?? string.Empty,
                XmlDocPath = context.XmlDoc ?? string.Empty,
                Visibility = visibility,
                IncludeObsolete = context.IncludeObsolete,
                ExcludePatterns = context.Excludes,
                EnforceDocsVisibility = enforceDocsVisibility,
                ReferencePaths = context.ReferencePaths,
                ExternalLinks = ParseExternalLinks(context.ExternalLinks),

                // Restores parity with cpp/vhdl: the dotnet backend previously silently
                // ignored --library-description / ApiMarkLibraryDescription.
                LibraryDescription = landingText,
                NamespaceDocs = namespaceDocs,
            }),

            // Construct a CppGenerator from the cpp-specific options; cast visibility via its
            // integer ordinal because ApiMark.Cpp.ApiVisibility mirrors ApiMark.DotNet.ApiVisibility
            // with identical values and the projects must not depend on each other
            CppLanguageId => new CppGenerator(new CppGeneratorOptions
            {
                LibraryName = cppLibraryName,
                Description = landingText ?? string.Empty,
                PublicIncludeRoots = context.Includes,
                ApiHeaderPatterns = context.ApiHeaders,
                Defines = context.Defines,
                CppStandard = context.CppStandard ?? "c++17",
                Visibility = (CppApiVisibility)(int)visibility,
                IncludeDeprecated = context.IncludeObsolete,
                ClangPath = context.ClangPath,
                ClangTimeoutMilliseconds = context.ClangTimeoutMilliseconds,

                // --clang-arg values go to clang verbatim, after the arguments derived above
                AdditionalCompilerArguments = context.ClangArgs,
                EnforceDocsVisibility = cppEnforceDocsVisibility,
                NamespaceDocs = namespaceDocs,
            }),

            // Construct a VhdlGenerator from the vhdl-specific options
            VhdlLanguageId => new VhdlGenerator(new VhdlGeneratorOptions
            {
                LibraryName = !string.IsNullOrEmpty(context.LibraryName) ? context.LibraryName : defaultLibraryName,
                Description = landingText ?? string.Empty,
                Sources = new List<string>(context.Sources),
                EnforceDocsVisibility = vhdlEnforceDocsVisibility,
            }),

            // Any other token is an unrecognized subcommand
            _ => throw new NotSupportedException(
                $"Unrecognized language subcommand '{context.Language}'."),
        };
    }

    /// <summary>
    ///     Parses the optional <c>--enforce-docs</c> value into the per-language enforcement tier
    ///     understood by whichever generator matches <see cref="Context.Language"/>.
    /// </summary>
    /// <param name="context">The context containing parsed options and program state.</param>
    /// <returns>
    ///     A tuple of the parsed dotnet, cpp, and vhdl enforcement tiers; at most one is
    ///     non-<see langword="null"/>, matching <see cref="Context.Language"/>. All three are
    ///     <see langword="null"/> when <see cref="Context.EnforceDocs"/> is not set.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <see cref="Context.EnforceDocs"/> is set but is not a recognized
    ///     visibility tier for the active language.
    /// </exception>
    private static (DotNetApiVisibility? DotNet, CppApiVisibility? Cpp, string? Vhdl) ResolveEnforceDocsTiers(
        Context context)
    {
        if (string.IsNullOrEmpty(context.EnforceDocs))
        {
            return (null, null, null);
        }

        switch (context.Language)
        {
            case DotNetLanguageId:
                return (ParseEnforceDocsTier<DotNetApiVisibility>(context.EnforceDocs), null, null);

            case CppLanguageId:
                return (null, ParseEnforceDocsTier<CppApiVisibility>(context.EnforceDocs), null);

            case VhdlLanguageId:
                // VHDL has no visibility/accessibility concept: Public, PublicAndProtected,
                // and All are all accepted (using the same vocabulary as dotnet/cpp purely
                // for a consistent CLI experience and error message) but behave identically —
                // see ApiMark.Vhdl.DocumentationCoverageChecker. The parsed enum value itself
                // is discarded; only the raw string is forwarded to VhdlGeneratorOptions.
                ParseEnforceDocsTier<DotNetApiVisibility>(context.EnforceDocs);
                return (null, null, context.EnforceDocs);

            default:
                return (null, null, null);
        }
    }

    /// <summary>
    ///     Parses <paramref name="enforceDocs"/> into <typeparamref name="TEnum"/>, throwing a
    ///     descriptive <see cref="ArgumentException"/> when the value is not recognized.
    /// </summary>
    /// <typeparam name="TEnum">The visibility enumeration to parse into.</typeparam>
    /// <param name="enforceDocs">The raw <c>--enforce-docs</c> value to parse.</param>
    /// <returns>The parsed enumeration value.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="enforceDocs"/> is not a recognized value.</exception>
    private static TEnum ParseEnforceDocsTier<TEnum>(string enforceDocs) where TEnum : struct, Enum
    {
        if (!Enum.TryParse<TEnum>(enforceDocs, ignoreCase: true, out var parsed))
        {
            throw new ArgumentException(
                $"Invalid --enforce-docs value '{enforceDocs}'. " +
                $"Valid values are: {string.Join(", ", Enum.GetNames<TEnum>())}.");
        }

        return parsed;
    }

    /// <summary>
    ///     Prints the application banner to the context output stream.
    /// </summary>
    /// <param name="context">The context for output.</param>
    private static void PrintBanner(Context context)
    {
        context.WriteLine($"ApiMark.Tool version {Version}");
        context.WriteLine("Copyright (c) DEMA Consulting");
        context.WriteLine("");
    }

    /// <summary>
    ///     Prints usage and option information to the context output stream.
    /// </summary>
    /// <param name="context">The context for output.</param>
    private static void PrintHelp(Context context)
    {
        // Keep every line within 80 columns: long descriptions wrap with a hanging indent at the
        // description column, and the per-language details live in the help topics
        context.WriteLine($"Usage: {HelpCommand.ToolName} [OPTIONS] [LANGUAGE [LANGUAGE-OPTIONS]]");
        context.WriteLine($"       {HelpCommand.ToolName} help [topic]");
        context.WriteLine("");
        context.WriteLine("Options:");
        context.WriteLine("  -v, --version              Display version information");
        context.WriteLine("  -?, -h, --help             Display this help message");
        context.WriteLine("  --silent                   Suppress console output");
        context.WriteLine("  --log FILE                 Write all output to FILE");
        context.WriteLine("  --output DIR               Folder for the pages, required with a language");
        context.WriteLine("  --format VALUE             gradual (default) or single-file");
        context.WriteLine("  --depth N                  Level of the first heading, 1 to 6 (default: 1);");
        context.WriteLine("                             all other headings move with it, so it is not");
        context.WriteLine("                             a limit on how deep the output goes;");
        context.WriteLine("                             1 to 3 with --format single-file, one more");
        context.WriteLine("                             each with --no-title and --compact-members");
        context.WriteLine("  --title TEXT               Text of the top heading (default: NAME API");
        context.WriteLine("                             Reference)");
        context.WriteLine("  --no-title                 Leave out the top heading of a single file and");
        context.WriteLine("                             move the other headings up one level");
        context.WriteLine("  --compact-members          Write the members of a single file as bold");
        context.WriteLine("                             entries, not headings, for a short contents");
        context.WriteLine("  --keep-stale-pages         Keep pages an earlier run wrote that this run");
        context.WriteLine("                             does not write (default: delete them)");
        context.WriteLine("  --manifest-key KEY         Name of this run's page list, so runs that");
        context.WriteLine("                             share one --output folder keep each other's pages");
        context.WriteLine("  --page-list-peer DIR       Output folder of another run with the same page");
        context.WriteLine("                             list; fail if it is the --output folder");
        context.WriteLine("  --visibility VALUE         Public, PublicAndProtected, or All (default per");
        context.WriteLine("                             language)");
        context.WriteLine("  --enforce-docs TIER        Report undocumented items at TIER: Public,");
        context.WriteLine("                             PublicAndProtected, or All (default: off)");
        context.WriteLine("  --enforce-docs-severity VALUE");
        context.WriteLine("                             Warning (default) or Error to fail the run");
        context.WriteLine("  --validate                 Run self-validation tests");
        context.WriteLine("  --results, --result FILE   Write validation results to FILE (.trx or .xml)");
        context.WriteLine("");
        context.WriteLine("Languages:");
        context.WriteLine($"  dotnet    Document a .NET assembly         ({HelpCommand.ToolName} help dotnet)");
        context.WriteLine($"  cpp       Document C++ headers with clang  ({HelpCommand.ToolName} help cpp)");
        context.WriteLine($"  vhdl      Document VHDL source files       ({HelpCommand.ToolName} help vhdl)");
        context.WriteLine("");
        context.WriteLine($"Any argument can come from a file as @FILE ({HelpCommand.ToolName} help response-files).");
        context.WriteLine("");
        context.WriteLine(HelpCommand.Default.Footer);
    }
}

