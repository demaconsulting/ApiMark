using ApiMark.Core;
using ApiMark.Vhdl.VhdlAst;
using DemaConsulting.FileScope;

namespace ApiMark.Vhdl;

/// <summary>IApiGenerator implementation that generates API documentation from VHDL source files.</summary>
public sealed class VhdlGenerator : IApiGenerator, IDocumentationCoverageCapable
{
    /// <summary>The three CLI vocabulary words accepted for <c>--enforce-docs</c>, matching the .NET/C++ tier names.</summary>
    private static readonly string[] ValidEnforceTiers = ["Public", "PublicAndProtected", "All"];

    /// <summary>The extensions of VHDL source files, selected by patterns that end in <c>*</c> or <c>**</c>.</summary>
    private static readonly string[] VhdlExtensions = [".vhd", ".vhdl"];

    /// <summary>The hint added to the error for a source file that is a link to a file that may not be read.</summary>
    private const string LinkHint = " To read it, add a --source pattern that selects the file it points to.";

    private readonly VhdlGeneratorOptions _options;

    /// <summary>
    ///     The file models parsed by <see cref="Parse"/>, cached so
    ///     <see cref="CheckDocumentationCoverage"/> can be called afterward without re-parsing.
    ///     <see langword="null"/> until <see cref="Parse"/> completes.
    /// </summary>
    private List<VhdlFileModel>? _fileModels;

    /// <summary>Initializes a new VhdlGenerator with the specified options.</summary>
    /// <param name="options">Generator options. Must not be null. LibraryName must not be null or whitespace.</param>
    /// <exception cref="ArgumentNullException">Thrown when options is null.</exception>
    /// <exception cref="ArgumentException">Thrown when options.LibraryName is null or whitespace.</exception>
    /// <remarks>If <c>options.Sources</c> is <see langword="null"/>, it is normalized to an empty list in-place before use.</remarks>
    public VhdlGenerator(VhdlGeneratorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.LibraryName))
        {
            throw new ArgumentException("LibraryName must not be null or whitespace.", nameof(options));
        }

        // Normalize null Sources to empty list to prevent NullReferenceException
        options.Sources ??= new List<string>();
        _options = options;
    }

    /// <inheritdoc/>
    /// <remarks>
    ///     <para>
    ///         The files the <see cref="VhdlGeneratorOptions.Sources"/> patterns select (see
    ///         <see cref="GlobFileCollector.Collect"/>) are read through a read-only DemaConsulting.FileScope
    ///         scope in the within link mode, whose roots are the real folders of the selected files that are
    ///         not themselves links (<see cref="GlobFileCollector.GetReadRoots"/>). A file is read only when
    ///         the file opened is inside one of them, at any depth. So a symbolic link to a file elsewhere (or
    ///         one swapped in after the patterns were expanded) is not read, whatever patterns were given: it
    ///         is reported as one <c>Error:</c> line and the run continues with the other files. A file named
    ///         through a linked folder that a pattern names, and a file with several hard links, are read. A
    ///         file with VHDL syntax errors is reported the same way. A missing file or a folder named by a
    ///         pattern without wildcards stops the run before any file is read.
    ///     </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when a source pattern cannot be parsed, naming the pattern.</exception>
    /// <exception cref="FileNotFoundException">
    ///     Thrown when a <see cref="VhdlGeneratorOptions.Sources"/> pattern without wildcards names a file
    ///     that does not exist or names a folder, naming each such pattern; thrown before any file is read
    ///     or parsed.
    /// </exception>
    public IApiEmitter Parse(IContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var cwd = Path.GetFullPath(_options.WorkingDirectory ?? Directory.GetCurrentDirectory());
        var allFiles = CollectSourceFiles(cwd, context);

        if (allFiles.Count == 0)
        {
            context.WriteError("Error: no .vhd or .vhdl files matched the --source patterns.");
            _fileModels = [];
            return new VhdlEmitter(_options, []);
        }

        // Read and parse each file; a file that is refused or has VHDL syntax errors is reported and skipped
        var fileModels = new List<VhdlFileModel>();
        foreach (var (file, text) in ReadSourceFiles(allFiles, cwd, context))
        {
            context.WriteLine($"Parsing {file}");
            try
            {
                fileModels.Add(VhdlAstParser.Parse(file, text));
            }
            catch (InvalidOperationException ex)
            {
                // VhdlAstParser reports syntax errors as InvalidOperationException; any other exception
                // is a defect and stops the run instead of being reported as a syntax error of the file
                context.WriteError($"Error: failed to parse {file} — {ex.Message}");
            }
        }

        // Cache the parsed file models so CheckDocumentationCoverage can be called after
        // Parse returns.
        _fileModels = fileModels;

        return new VhdlEmitter(_options, fileModels);
    }

    /// <summary>
    ///     Scans the file models parsed by the most recent <see cref="Parse"/> call for entities,
    ///     ports, generics, packages, and package-level exports lacking a documentation summary.
    /// </summary>
    /// <remarks>
    ///     Must be called after <see cref="Parse"/> returns.
    ///     <para>
    ///     VHDL has no visibility/accessibility concept, so <paramref name="enforceTier"/> is
    ///     validated purely for CLI vocabulary consistency with the .NET and C++ subcommands —
    ///     <c>Public</c>, <c>PublicAndProtected</c>, and <c>All</c> are all accepted and behave
    ///     identically, enabling the same public-interface-only check
    ///     (see <see cref="DocumentationCoverageChecker"/>). When <see langword="null"/> or
    ///     empty, <see cref="VhdlGeneratorOptions.EnforceDocsVisibility"/> is used instead.
    ///     </para>
    /// </remarks>
    /// <param name="enforceTier">
    ///     The enforcement tier as a string (<c>"Public"</c>, <c>"PublicAndProtected"</c>, or
    ///     <c>"All"</c> — case-insensitive), or <see langword="null"/>/empty to fall back to
    ///     <see cref="VhdlGeneratorOptions.EnforceDocsVisibility"/>.
    /// </param>
    /// <returns>
    ///     A <see cref="DocumentationCoverageResult"/> describing every undocumented declaration found.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when called before <see cref="Parse"/> has completed, or when neither
    ///     <paramref name="enforceTier"/> nor <see cref="VhdlGeneratorOptions.EnforceDocsVisibility"/>
    ///     is set.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="enforceTier"/> is set but not one of <c>Public</c>,
    ///     <c>PublicAndProtected</c>, or <c>All</c> (case-insensitive).
    /// </exception>
    public DocumentationCoverageResult CheckDocumentationCoverage(string? enforceTier)
    {
        if (_fileModels is null)
        {
            throw new InvalidOperationException(
                $"{nameof(CheckDocumentationCoverage)} must be called after {nameof(Parse)} has completed successfully.");
        }

        var tier = !string.IsNullOrEmpty(enforceTier) ? enforceTier : _options.EnforceDocsVisibility;

        if (string.IsNullOrEmpty(tier))
        {
            throw new InvalidOperationException(
                $"{nameof(CheckDocumentationCoverage)} requires an enforcement tier, either via the " +
                $"{nameof(enforceTier)} parameter or {nameof(VhdlGeneratorOptions.EnforceDocsVisibility)}.");
        }

        if (!ValidEnforceTiers.Any(t => string.Equals(t, tier, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException(
                $"Invalid --enforce-docs value '{tier}'. " +
                $"Valid values are: {string.Join(", ", ValidEnforceTiers)}.");
        }

        // The parsed tier value is intentionally discarded beyond validation — VHDL has no
        // visibility concept, so all three recognized values enable the identical
        // public-interface-only check.
        return DocumentationCoverageChecker.Check(_fileModels);
    }

    // =========================================================================
    // Source file collection and reading
    // =========================================================================

    /// <summary>
    ///     Enumerates <c>.vhd</c> and <c>.vhdl</c> files using <see cref="GlobFileCollector"/>
    ///     and returns a sorted, deduplicated list of absolute file paths.
    /// </summary>
    /// <param name="cwd">The fully qualified folder relative patterns are resolved against.</param>
    /// <param name="context">Receives a warning for each folder link that is not searched.</param>
    /// <returns>Sorted, deduplicated list of absolute file paths selected for documentation.</returns>
    /// <exception cref="ArgumentException">Thrown when a source pattern cannot be parsed, naming the pattern.</exception>
    /// <exception cref="FileNotFoundException">
    ///     Thrown when a source pattern without wildcards names a file that does not exist or names a folder.
    /// </exception>
    private List<string> CollectSourceFiles(string cwd, IContext context) =>
        GlobFileCollector.Collect(_options.Sources, VhdlExtensions, cwd, context).ToList();

    /// <summary>
    ///     Reads the selected source files through a read-only scope in the within link mode whose roots
    ///     are the real folders of the selected files that are not links, yielding the text of each file
    ///     that may be read.
    /// </summary>
    /// <remarks>
    ///     The roots are the real paths (links resolved, short 8.3 names expanded) of the folders of the
    ///     selected files that are not themselves symbolic links or junctions
    ///     (<see cref="GlobFileCollector.GetReadRoots"/>), so no pattern, whether excluded, ignored, or
    ///     naming a folder, widens them, and a link adds no folder. Each file is read at its real path,
    ///     because a contained scope refuses short names and decides on the file it opened. A file whose
    ///     real location is outside every root is not read and is reported as an <c>Error:</c> line
    ///     through <paramref name="context"/>, as is a file the operating system refuses; the other files
    ///     are still read. When every selected file is a link there is no root, and each file is reported
    ///     as an <c>Error:</c> line without being read. When the scope cannot be created no file is read
    ///     and one error says why. The files are read one at a time, as the caller asks for them, so only
    ///     one text is held at once.
    /// </remarks>
    /// <param name="files">The selected files, as returned by <see cref="CollectSourceFiles"/>.</param>
    /// <param name="cwd">The fully qualified folder relative patterns are resolved against.</param>
    /// <param name="context">Receives the errors for files that are not read.</param>
    /// <returns>The path and text of each file read, in the order of <paramref name="files"/>.</returns>
    private static IEnumerable<(string File, string Text)> ReadSourceFiles(IReadOnlyList<string> files, string cwd, IContext context)
    {
        // The roots are the real folders of the selected files that are not links: no pattern, kept or
        // not, widens them, and a link is read only when it points into one of them (at any depth)
        var roots = GlobFileCollector.GetReadRoots(files);
        if (roots.Count == 0)
        {
            // A contained scope needs a root: with every selected file a link, none may be read
            foreach (var file in files)
            {
                context.WriteError($"Error: did not read {file} — every selected file is a link, so no source folder may be read.{LinkHint}");
            }

            yield break;
        }

        // Create the read-only scope that allows reads inside those folders only
        using var trusted = Scope.Trusted(cwd);
        using var sources = CreateSourceScope(roots, context);
        if (sources is null)
        {
            yield break;
        }

        // Read each file at its real path, one at a time as the caller asks for it (the query stays
        // lazy, so one text is held at once and errors appear in file order); a refusal is reported
        // and the next file is read
        var reads = files
            .Select(file => (
                File: file,
                IsRead: TryReadSource(trusted, sources, file, context, out var text),
                Text: text))
            .Where(read => read.IsRead);
        foreach (var read in reads)
        {
            yield return (read.File, read.Text);
        }
    }

    /// <summary>
    ///     Creates the read-only within-mode scope over the source folders, or reports why it cannot be
    ///     created.
    /// </summary>
    /// <remarks>
    ///     Hard links are allowed (a hard-linked source tree is the user's own files) and reduced
    ///     guarantees are accepted (containers and network shares, where FileScope falls back to checks by
    ///     name), so neither causes a false refusal.
    /// </remarks>
    /// <param name="roots">The real paths of the source folders; not empty.</param>
    /// <param name="context">Receives the error when the scope cannot be created.</param>
    /// <returns>The scope, which the caller disposes, or <see langword="null"/> after an error.</returns>
    private static Scope? CreateSourceScope(IReadOnlyList<string> roots, IContext context)
    {
        try
        {
            return Scope.Create(new ScopeOptions
            {
                BaseDirectory = roots[0],
                Roots = [.. roots],
                LinkMode = LinkMode.Within,
                ReadOnly = true,
                AllowHardLinks = true,
                AcceptReducedGuarantees = true,
            });
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            context.WriteError($"Error: could not read the VHDL sources: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    ///     Reads one source file at its real path through the source scope, reporting a refusal or an
    ///     operating-system error as an <c>Error:</c> line.
    /// </summary>
    /// <param name="trusted">The trusted scope used to find the file's real path.</param>
    /// <param name="sources">The within-mode scope over the source folders.</param>
    /// <param name="file">The selected file, as named in messages.</param>
    /// <param name="context">Receives the error when the file is not read.</param>
    /// <param name="text">The text of the file when it was read; empty otherwise.</param>
    /// <returns><see langword="true"/> when the file was read.</returns>
    private static bool TryReadSource(Scope trusted, Scope sources, string file, IContext context, out string text)
    {
        text = string.Empty;
        try
        {
            // Read at the real path, decided on the opened file: a link to a file outside every
            // source folder is refused even when it was swapped in after the patterns were expanded
            PathDecision decision;
            if (TryGetRealPath(trusted, file, out var realPath, out decision) &&
                sources.TryReadAllText(realPath, out var read, out decision) &&
                read is not null)
            {
                text = read;
                return true;
            }

            var hint = decision.Fault is PathFault.OutsideRoots or PathFault.LinkRefused or PathFault.Escapes
                ? LinkHint
                : string.Empty;
            context.WriteError($"Error: did not read {file} — {decision.Message}{hint}");
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            context.WriteError($"Error: could not read {file} — {ex.Message}");
            return false;
        }
    }

    /// <summary>Resolves the real path of an existing entry through a trusted scope.</summary>
    /// <param name="trusted">The trusted scope.</param>
    /// <param name="path">The fully qualified path.</param>
    /// <param name="realPath">The real path when resolved; empty otherwise.</param>
    /// <param name="decision">The decision of the scope.</param>
    /// <returns><see langword="true"/> when the real path was resolved.</returns>
    /// <exception cref="IOException">Thrown for operating-system errors that are not decisions.</exception>
    /// <exception cref="UnauthorizedAccessException">Thrown when the operating system denies access.</exception>
    private static bool TryGetRealPath(Scope trusted, string path, out string realPath, out PathDecision decision)
    {
        var resolved = trusted.TryGetRealPath(path, out var real, out decision) && real is not null;
        realPath = resolved ? real! : string.Empty;
        return resolved;
    }
}
