using ApiMark.Core;
using ApiMark.Cpp.CppAst;

namespace ApiMark.Cpp;

/// <summary>Generates Markdown API documentation from C++ headers using clang.</summary>
/// <remarks>
///     Implements <see cref="IApiGenerator"/> for C++ libraries. Enumerates public header
///     files, invokes clang with <c>-ast-dump=json</c> to obtain a fully resolved C++ AST,
///     applies a file-provenance ownership filter based on
///     <see cref="CppGeneratorOptions.PublicIncludeRoots"/>, and writes a gradual-disclosure
///     Markdown tree through <see cref="IMarkdownWriterFactory"/>. The output structure mirrors
///     <c>DotNetGenerator</c>: a library entrypoint, per-namespace summaries, per-type pages,
///     and per-member detail pages for every visible member. Not thread-safe; construct and use
///     one instance per generation run.
/// </remarks>
public sealed class CppGenerator : IApiGenerator, IDocumentationCoverageCapable
{
    /// <summary>
    ///     The code of the warning for a namespace doc file whose namespace is not in the documented
    ///     API; the .NET generator uses the same code for the same warning.
    /// </summary>
    internal const string UnknownNamespaceDocWarningCode = "APIMARK002";

    /// <summary>Configuration controlling which headers, roots, visibility, and other parse options to apply.</summary>
    private readonly CppGeneratorOptions _options;

    /// <summary>
    ///     The namespace declarations collected by <see cref="Parse"/>, cached so
    ///     <see cref="CheckDocumentationCoverage"/> can be called afterward without re-parsing.
    ///     <see langword="null"/> until <see cref="Parse"/> completes successfully.
    /// </summary>
    private SortedDictionary<string, CppEmitter.NamespaceDeclarations>? _namespaceDecls;

    /// <summary>
    ///     Initializes a new instance of <see cref="CppGenerator"/> with the specified options.
    /// </summary>
    /// <remarks>
    ///     No file system access or parsing occurs at construction time; all I/O is deferred to
    ///     <see cref="Parse"/>.
    /// </remarks>
    /// <param name="options">
    ///     The generator configuration options. Must not be null.
    ///     <see cref="CppGeneratorOptions.LibraryName"/> must be non-empty and
    ///     <see cref="CppGeneratorOptions.PublicIncludeRoots"/> must contain at least one entry.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="options"/>.<see cref="CppGeneratorOptions.LibraryName"/> is null or whitespace.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="options"/>.<see cref="CppGeneratorOptions.PublicIncludeRoots"/> is null or empty.
    /// </exception>
    public CppGenerator(CppGeneratorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.LibraryName))
        {
            throw new ArgumentException("LibraryName must not be null or empty.", nameof(options));
        }

        if (options.PublicIncludeRoots == null || options.PublicIncludeRoots.Count == 0)
        {
            throw new ArgumentException("PublicIncludeRoots must contain at least one entry.", nameof(options));
        }

        _options = options;
    }

    /// <summary>
    ///     Parses the configured C++ library headers and returns an emitter ready to produce
    ///     Markdown documentation in the requested format.
    /// </summary>
    /// <remarks>
    ///     Execution steps:
    ///     <list type="number">
    ///       <item>Enumerate candidate header files under each <see cref="CppGeneratorOptions.PublicIncludeRoots"/> entry,
    ///         or those selected by <see cref="CppGeneratorOptions.ApiHeaderPatterns"/>, writing a warning for each
    ///         folder link that is not searched.</item>
    ///       <item>Run clang with <c>-ast-dump=json</c> on all candidate headers via <see cref="ClangAstParser"/>.</item>
    ///       <item>Log any clang diagnostic errors from system headers via the context output channel.</item>
    ///       <item>Walk the parsed namespaces, applying the deprecated filter.</item>
    ///       <item>Attach the <see cref="CppGeneratorOptions.NamespaceDocs"/> texts to their namespaces.</item>
    ///       <item>Build the intra-library type map by flattening owned types from each namespace.</item>
    ///       <item>Construct and return a <see cref="CppEmitter"/> wrapping the resolved namespace declarations.</item>
    ///     </list>
    ///     The caller must subsequently invoke <see cref="IApiEmitter.Emit"/> to write output.
    /// </remarks>
    /// <param name="context">
    ///     Output channel for informational messages. Must not be null. System-header diagnostic
    ///     messages from clang are emitted here via <see cref="IContext.WriteLine"/>.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is null.</exception>
    /// <exception cref="DirectoryNotFoundException">
    ///     Thrown when <see cref="CppGeneratorOptions.ApiHeaderPatterns"/> is empty and a
    ///     path in <see cref="CppGeneratorOptions.PublicIncludeRoots"/> does not exist on disk.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when a pattern in <see cref="CppGeneratorOptions.ApiHeaderPatterns"/> cannot be parsed;
    ///     the message names the pattern.
    /// </exception>
    /// <exception cref="FileNotFoundException">
    ///     Thrown when a pattern without wildcards in <see cref="CppGeneratorOptions.ApiHeaderPatterns"/>
    ///     names a file that does not exist or names a folder, naming each such pattern; thrown before clang
    ///     runs.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when clang cannot be located or exits with an error and produces no JSON output,
    ///     or when a namespace has both a doc comment and a text in
    ///     <see cref="CppGeneratorOptions.NamespaceDocs"/>.
    /// </exception>
    public IApiEmitter Parse(IContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Clear any cache retained from a previous successful parse before attempting a new
        // one, so a failed retry cannot leave CheckDocumentationCoverage reading stale
        // declarations from an earlier, unrelated parse.
        _namespaceDecls = null;

        // Normalize PublicIncludeRoots to their actual on-disk casing before any existence
        // check, glob pattern, or clang invocation uses them — mirroring
        // DotNetGenerator's reference-directory normalization. Without this, a root supplied
        // with different casing than its on-disk spelling would be rejected by
        // CollectHeaderFiles's Directory.Exists check (or silently fail to resolve headers via
        // clang's -I flag) on a case-sensitive file system, even though PathHelpers could
        // resolve it. PathHelpers.NormalizeCaseDirectory (rather than a manual
        // NormalizeCase+TrimEnd composition) is used specifically so a bare filesystem root
        // such as "C:\" or "/" is never trimmed down to an ambiguous drive-relative or empty
        // string before being re-used by CollectHeaderFiles. A single directoryEntryCache,
        // scoped to this call, is shared across every normalization call below since roots
        // commonly share ancestor directories.
        var directoryEntryCache = new Dictionary<string, string[]>(PathHelpers.Comparer);
        var normalizedRoots = _options.PublicIncludeRoots
            .Select(root => PathHelpers.NormalizeCaseDirectory(root, directoryEntryCache))
            .ToList();
        var normalizedOptions = _options.WithPublicIncludeRoots(normalizedRoots);

        // Collect candidate header files from all configured public include roots
        var headerFiles = CollectHeaderFiles(normalizedOptions, context);

        // Run clang -ast-dump=json on all headers and parse the resulting AST
        var result = ClangAstParser.Parse(headerFiles, normalizedOptions);

        // Throw on errors from the user's public headers; log errors from system headers
        CheckForErrors(result, headerFiles, context);

        // Walk parsed namespaces and group owned declarations by their qualified namespace key
        var namespaceDecls = new SortedDictionary<string, CppEmitter.NamespaceDeclarations>(StringComparer.Ordinal);
        foreach (var ns in result.Namespaces)
        {
            CollectResultNamespace(ns, namespaceDecls);
        }

        // Attach the namespace texts from Markdown files to the namespaces that get a page
        AttachNamespaceFiles(namespaceDecls, context);

        // Build the intra-library type map for link resolution.

        // Register and resolve every page name once; the emitters and the link resolver read only
        // the approved names
        var names = CppNames.Build(namespaceDecls);
        var cppResolver = new CppTypeLinkResolver(names.BuildKnownTypes(namespaceDecls));

        // Cache the parsed namespace declarations so CheckDocumentationCoverage can be
        // called after Parse returns.
        _namespaceDecls = namespaceDecls;

        return new CppEmitter(normalizedOptions, namespaceDecls, cppResolver, names);
    }

    /// <summary>
    ///     Scans the namespace declarations parsed by the most recent <see cref="Parse"/> call for
    ///     classes, functions, fields, enums, and type aliases lacking a Doxygen summary, at the
    ///     visibility tier identified by <paramref name="enforceTier"/>.
    /// </summary>
    /// <remarks>
    ///     Must be called after <see cref="Parse"/> returns. The enforcement tier is independent
    ///     of <see cref="CppGeneratorOptions.Visibility"/> — the two options may differ.
    ///     <para>
    ///     <paramref name="enforceTier"/> is parsed case-insensitively into <see cref="ApiVisibility"/>.
    ///     When <see langword="null"/> or empty, <see cref="CppGeneratorOptions.EnforceDocsVisibility"/>
    ///     is used instead, preserving the options-driven construction style for direct API callers
    ///     that pre-populate the option rather than passing the tier through this method.
    ///     </para>
    /// </remarks>
    /// <param name="enforceTier">
    ///     The enforcement visibility tier as a string (<c>"Public"</c>, <c>"PublicAndProtected"</c>,
    ///     or <c>"All"</c>), or <see langword="null"/>/empty to fall back to
    ///     <see cref="CppGeneratorOptions.EnforceDocsVisibility"/>.
    /// </param>
    /// <returns>
    ///     A <see cref="DocumentationCoverageResult"/> describing every undocumented item found.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when called before <see cref="Parse"/> has completed successfully, or when neither
    ///     <paramref name="enforceTier"/> nor <see cref="CppGeneratorOptions.EnforceDocsVisibility"/>
    ///     is set.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="enforceTier"/> is set but not a recognized <see cref="ApiVisibility"/> value.
    /// </exception>
    public DocumentationCoverageResult CheckDocumentationCoverage(string? enforceTier)
    {
        if (_namespaceDecls is null)
        {
            throw new InvalidOperationException(
                $"{nameof(CheckDocumentationCoverage)} must be called after {nameof(Parse)} has completed successfully.");
        }

        ApiVisibility visibility;
        if (!string.IsNullOrEmpty(enforceTier))
        {
            // Enum.TryParse alone accepts numeric strings (e.g. "999") and produces an
            // undefined ApiVisibility value, so Enum.IsDefined guards against silently
            // treating out-of-range numeric input as a valid tier.
            if (!Enum.TryParse(enforceTier, ignoreCase: true, out visibility) || !Enum.IsDefined(visibility))
            {
                throw new ArgumentException(
                    $"Invalid --enforce-docs value '{enforceTier}'. " +
                    $"Valid values are: {string.Join(", ", Enum.GetNames<ApiVisibility>())}.");
            }
        }
        else if (_options.EnforceDocsVisibility is not null)
        {
            visibility = _options.EnforceDocsVisibility.Value;
        }
        else
        {
            throw new InvalidOperationException(
                $"{nameof(CheckDocumentationCoverage)} requires an enforcement tier, either via the " +
                $"{nameof(enforceTier)} parameter or {nameof(CppGeneratorOptions.EnforceDocsVisibility)}.");
        }

        return DocumentationCoverageChecker.Check(_namespaceDecls, visibility, _options.IncludeDeprecated);
    }

    // =========================================================================
    // Header file collection
    // =========================================================================

    /// <summary>
    ///     Enumerates candidate header files using <see cref="GlobFileCollector"/> and returns
    ///     a sorted, deduplicated list ready for clang processing.
    /// </summary>
    /// <returns>
    ///     A sorted, deduplicated list of absolute header file paths selected by the configured
    ///     include folders or pattern list; in the default mode, and for patterns ending in
    ///     <c>*</c> or <c>**</c>, only files with recognized C++ header extensions (<c>.h</c>,
    ///     <c>.hpp</c>, <c>.hxx</c>, <c>.h++</c>).
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         When <see cref="CppGeneratorOptions.ApiHeaderPatterns"/> is empty, each
    ///         <see cref="CppGeneratorOptions.PublicIncludeRoots"/> entry is validated to
    ///         exist and every header file below it is collected with
    ///         <see cref="GlobFileCollector.CollectBelow"/>, which takes the folder name literally
    ///         (a folder named <c>inc[1]</c> is not a pattern), enters a folder that is itself a
    ///         link, and does not enter links to folders found below it (each is reported as a
    ///         warning through <paramref name="context"/>), so a link loop cannot hang the run or
    ///         document a header twice. A header below two include folders that are one folder (one is
    ///         a link to the other) is collected once, so a header without an include guard is not
    ///         given to clang twice. <paramref name="options"/> is expected to already carry
    ///         normalized (on-disk-cased), fully qualified roots produced by
    ///         <see cref="PathHelpers.NormalizeCaseDirectory"/>, so this existence check is reliable
    ///         on a case-sensitive file system even when the caller originally supplied a
    ///         differently-cased root.
    ///     </para>
    ///     <para>
    ///         When patterns are provided, they are forwarded to
    ///         <see cref="GlobFileCollector.Collect"/>, which resolves relative patterns against
    ///         <see cref="CppGeneratorOptions.WorkingDirectory"/> and walks absolute patterns from
    ///         their own folder part, with the same link rules.
    ///     </para>
    /// </remarks>
    /// <exception cref="DirectoryNotFoundException">
    ///     Thrown when <see cref="CppGeneratorOptions.ApiHeaderPatterns"/> is empty and a
    ///     configured public include root does not exist on disk.
    /// </exception>
    /// <exception cref="ArgumentException">Thrown when a header pattern cannot be parsed, naming the pattern.</exception>
    /// <exception cref="FileNotFoundException">
    ///     Thrown when a header pattern without wildcards names a file that does not exist or names a folder.
    /// </exception>
    /// <param name="options">
    ///     The generator options to use, with <see cref="CppGeneratorOptions.PublicIncludeRoots"/>
    ///     already normalized to actual on-disk casing by <see cref="Parse"/>.
    /// </param>
    /// <param name="context">Receives the warnings about links that were not searched.</param>
    private static List<string> CollectHeaderFiles(CppGeneratorOptions options, IContext context)
    {
        var headerExtensions = new[] { ".h", ".hpp", ".hxx", ".h++" };

        if (options.ApiHeaderPatterns.Count == 0)
        {
            // Default mode: validate each root exists, then collect every header below each root,
            // with the root as the base of its own walk so its name is never read as a pattern
            var missingRoot = options.PublicIncludeRoots.FirstOrDefault(r => !Directory.Exists(r));
            if (missingRoot is not null)
            {
                throw new DirectoryNotFoundException(
                    $"Public include root not found: '{missingRoot}'");
            }

            return GlobFileCollector.CollectBelow(options.PublicIncludeRoots, headerExtensions, context).ToList();
        }

        // Explicit patterns: relative patterns resolve against the working directory, absolute
        // patterns walk from their own folder part
        var cwd = Path.GetFullPath(options.WorkingDirectory ?? Directory.GetCurrentDirectory());
        return GlobFileCollector.Collect(options.ApiHeaderPatterns, headerExtensions, cwd, context).ToList();
    }

    // =========================================================================
    // Error checking
    // =========================================================================

    /// <summary>
    ///     Throws <see cref="InvalidOperationException"/> when clang reported error-class diagnostics
    ///     in the user's public headers; logs errors from system or third-party headers via
    ///     <paramref name="context"/> without halting generation.
    /// </summary>
    /// <remarks>
    ///     clang may report errors from system or third-party headers (e.g., unrecognized compiler
    ///     builtins) while still producing a valid and complete AST for the public headers being
    ///     documented. Only errors whose path starts with a known public header file are treated as
    ///     hard failures to avoid false positives from the compiler's own standard library headers.
    /// </remarks>
    /// <param name="result">The compilation result whose <see cref="CppCompilationResult.Errors"/> to check.</param>
    /// <param name="headerFiles">The list of public header files passed to clang; used to identify user errors.</param>
    /// <param name="context">Output channel for informational system-header diagnostic messages.</param>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <paramref name="result"/> contains error-class diagnostics from one or more
    ///     of the user's public header files.
    /// </exception>
    internal static void CheckForErrors(CppCompilationResult result, IReadOnlyList<string> headerFiles, IContext context)
    {
        if (result.Errors.Count == 0)
        {
            return;
        }

        // Normalize header paths to forward slashes because clang emits diagnostics with '/'
        // even on Windows, while Directory.GetFiles returns native '\' paths.
        var normalizedHeaders = headerFiles
            .Select(h => Path.GetFullPath(h).Replace('\\', '/'))
            .ToList();
        var userErrors = result.Errors
            .Where(e => normalizedHeaders.Any(h => e.Contains(h, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        var systemErrors = result.Errors.Except(userErrors).ToList();

        foreach (var error in systemErrors)
        {
            context.WriteLine($"[CppGenerator] clang: {error}");
        }

        if (userErrors.Count > 0)
        {
            var message = string.Join(Environment.NewLine, userErrors.Select(e => $"[CppGenerator] clang: {e}"));
            throw new InvalidOperationException(
                $"clang reported errors in public headers during AST generation:{Environment.NewLine}{message}");
        }
    }

    // =========================================================================
    // AST result collection
    // =========================================================================

    /// <summary>
    ///     Maps a parsed <see cref="CppNamespaceDecl"/> into the generator's internal
    ///     <see cref="CppEmitter.NamespaceDeclarations"/> accumulator, applying the
    ///     deprecated filter.
    /// </summary>
    /// <param name="ns">The namespace declaration to process.</param>
    /// <param name="result">Dictionary that accumulates declarations grouped by namespace key.</param>
    private void CollectResultNamespace(
        CppNamespaceDecl ns,
        SortedDictionary<string, CppEmitter.NamespaceDeclarations> result)
    {
        // Derive the file-path-compatible key (:: -> .) and the display name; the global namespace has the
        // reserved key and display name, and its declarations stay unqualified (an empty qualified name)
        var qualName = ns.QualifiedName;
        var nsKey = string.IsNullOrEmpty(qualName)
            ? CppEmitter.GlobalNamespaceKey
            : qualName.Replace("::", ".", StringComparison.Ordinal);
        var displayName = string.IsNullOrEmpty(qualName) ? CppEmitter.GlobalNamespaceDisplayName : qualName;

        CollectNamespaceClasses(ns, result, nsKey, displayName);
        CollectNamespaceFreeFunctions(ns, result, nsKey, displayName);
        CollectNamespaceEnums(ns, result, nsKey, displayName);
        CollectNamespaceTypeAliases(ns, result, nsKey, displayName);
        CollectNamespaceConcepts(ns, result, nsKey, displayName);
        CollectNamespaceVariables(ns, result, nsKey, displayName);
    }

    /// <summary>Collects owned classes from <paramref name="ns"/> into <paramref name="result"/>, applying the deprecated filter.</summary>
    /// <param name="ns">The namespace declaration to collect from.</param>
    /// <param name="result">Dictionary that accumulates declarations grouped by namespace key.</param>
    /// <param name="nsKey">The file-path-compatible namespace key.</param>
    /// <param name="displayName">The name shown for the namespace, used as the Markdown page heading.</param>
    private void CollectNamespaceClasses(
        CppNamespaceDecl ns,
        SortedDictionary<string, CppEmitter.NamespaceDeclarations> result,
        string nsKey,
        string displayName)
    {
        foreach (var cls in ns.Classes)
        {
            if (!_options.IncludeDeprecated && cls.IsDeprecated)
            {
                continue;
            }

            EnsureNamespace(result, nsKey, displayName, ns);
            result[nsKey].Classes.Add(cls);
        }
    }

    /// <summary>Collects owned free functions from <paramref name="ns"/> into <paramref name="result"/>, applying the deprecated filter.</summary>
    /// <param name="ns">The namespace declaration to collect from.</param>
    /// <param name="result">Dictionary that accumulates declarations grouped by namespace key.</param>
    /// <param name="nsKey">The file-path-compatible namespace key.</param>
    /// <param name="displayName">The name shown for the namespace, used as the Markdown page heading.</param>
    private void CollectNamespaceFreeFunctions(
        CppNamespaceDecl ns,
        SortedDictionary<string, CppEmitter.NamespaceDeclarations> result,
        string nsKey,
        string displayName)
    {
        foreach (var fn in ns.FreeFunctions)
        {
            if (!_options.IncludeDeprecated && fn.IsDeprecated)
            {
                continue;
            }

            EnsureNamespace(result, nsKey, displayName, ns);
            result[nsKey].FreeFunctions.Add(fn);
        }
    }

    /// <summary>Collects owned enums from <paramref name="ns"/> into <paramref name="result"/>, applying the deprecated filter.</summary>
    /// <param name="ns">The namespace declaration to collect from.</param>
    /// <param name="result">Dictionary that accumulates declarations grouped by namespace key.</param>
    /// <param name="nsKey">The file-path-compatible namespace key.</param>
    /// <param name="displayName">The name shown for the namespace, used as the Markdown page heading.</param>
    private void CollectNamespaceEnums(
        CppNamespaceDecl ns,
        SortedDictionary<string, CppEmitter.NamespaceDeclarations> result,
        string nsKey,
        string displayName)
    {
        foreach (var en in ns.Enums)
        {
            if (!_options.IncludeDeprecated && en.IsDeprecated)
            {
                continue;
            }

            EnsureNamespace(result, nsKey, displayName, ns);
            result[nsKey].Enums.Add(en);
        }
    }

    /// <summary>Collects owned type aliases from <paramref name="ns"/> into <paramref name="result"/>, applying the deprecated filter.</summary>
    /// <param name="ns">The namespace declaration to collect from.</param>
    /// <param name="result">Dictionary that accumulates declarations grouped by namespace key.</param>
    /// <param name="nsKey">The file-path-compatible namespace key.</param>
    /// <param name="displayName">The name shown for the namespace, used as the Markdown page heading.</param>
    private void CollectNamespaceTypeAliases(
        CppNamespaceDecl ns,
        SortedDictionary<string, CppEmitter.NamespaceDeclarations> result,
        string nsKey,
        string displayName)
    {
        foreach (var alias in ns.TypeAliases)
        {
            if (!_options.IncludeDeprecated && alias.IsDeprecated)
            {
                continue;
            }

            EnsureNamespace(result, nsKey, displayName, ns);
            result[nsKey].TypeAliases.Add(alias);
        }
    }

    /// <summary>Collects owned concepts from <paramref name="ns"/> into <paramref name="result"/>, applying the deprecated filter.</summary>
    /// <remarks>
    ///     Concepts are named, namespace-scope parts of a C++20 API (they constrain the templates a
    ///     caller may instantiate), so they are collected alongside the other namespace members and
    ///     filtered by the same deprecated rule.
    /// </remarks>
    /// <param name="ns">The namespace declaration to collect from.</param>
    /// <param name="result">Dictionary that accumulates declarations grouped by namespace key.</param>
    /// <param name="nsKey">The file-path-compatible namespace key.</param>
    /// <param name="displayName">The name shown for the namespace, used as the Markdown page heading.</param>
    private void CollectNamespaceConcepts(
        CppNamespaceDecl ns,
        SortedDictionary<string, CppEmitter.NamespaceDeclarations> result,
        string nsKey,
        string displayName)
    {
        foreach (var concept in ns.Concepts)
        {
            if (!_options.IncludeDeprecated && concept.IsDeprecated)
            {
                continue;
            }

            EnsureNamespace(result, nsKey, displayName, ns);
            result[nsKey].Concepts.Add(concept);
        }
    }

    /// <summary>Collects owned namespace-scope variables from <paramref name="ns"/> into <paramref name="result"/>, applying the deprecated filter.</summary>
    /// <param name="ns">The namespace declaration to collect from.</param>
    /// <param name="result">Dictionary that accumulates declarations grouped by namespace key.</param>
    /// <param name="nsKey">The file-path-compatible namespace key.</param>
    /// <param name="displayName">The name shown for the namespace, used as the Markdown page heading.</param>
    private void CollectNamespaceVariables(
        CppNamespaceDecl ns,
        SortedDictionary<string, CppEmitter.NamespaceDeclarations> result,
        string nsKey,
        string displayName)
    {
        foreach (var variable in ns.Variables)
        {
            if (!_options.IncludeDeprecated && variable.IsDeprecated)
            {
                continue;
            }

            EnsureNamespace(result, nsKey, displayName, ns);
            result[nsKey].Variables.Add(variable);
        }
    }

    /// <summary>
    ///     Ensures a <see cref="CppEmitter.NamespaceDeclarations"/> entry exists in the result dictionary,
    ///     creating a new one with the supplied display name when the key is absent.
    /// </summary>
    /// <param name="result">The dictionary to update in-place.</param>
    /// <param name="key">The file-path-compatible namespace key.</param>
    /// <param name="displayName">The name shown for the namespace, used as the Markdown page heading.</param>
    /// <param name="ns">The parsed namespace, which gives the doc comment and the qualified name.</param>
    private static void EnsureNamespace(
        SortedDictionary<string, CppEmitter.NamespaceDeclarations> result,
        string key,
        string displayName,
        CppNamespaceDecl ns)
    {
        if (!result.ContainsKey(key))
        {
            result[key] = new CppEmitter.NamespaceDeclarations(displayName, ns.Doc, ns.QualifiedName) { IsInline = ns.IsInline };
        }
    }

    /// <summary>
    ///     Parses the namespace texts of <see cref="CppGeneratorOptions.NamespaceDocs"/> and attaches each
    ///     to its namespace's <see cref="CppEmitter.NamespaceDeclarations.File"/>.
    /// </summary>
    /// <remarks>
    ///     A blank text counts as no text. A qualified name with no namespace page gets warning
    ///     <see cref="UnknownNamespaceDocWarningCode"/> and its text is ignored, so a misspelled name or
    ///     a namespace whose declarations are all filtered out is reported but never fails the run. A
    ///     namespace that also has a Doxygen doc comment is an error: both are full ways to write the
    ///     namespace text, and silently preferring one would hide the other's edits.
    /// </remarks>
    /// <param name="namespaceDecls">The documented namespaces; their <c>File</c> is set.</param>
    /// <param name="context">Receives the warnings.</param>
    /// <exception cref="InvalidOperationException">Thrown when a namespace has both a text and a doc comment; the message names the namespace.</exception>
    private void AttachNamespaceFiles(SortedDictionary<string, CppEmitter.NamespaceDeclarations> namespaceDecls, IContext context)
    {
        var byQualifiedName = namespaceDecls.Values
            .Where(n => !string.IsNullOrEmpty(n.QualifiedName))
            .ToDictionary(n => n.QualifiedName, StringComparer.Ordinal);
        foreach (var (qualifiedName, markdown) in _options.NamespaceDocs.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(markdown))
            {
                continue;
            }

            if (!byQualifiedName.TryGetValue(qualifiedName, out var nsDecls))
            {
                context.WriteWarning(
                    UnknownNamespaceDocWarningCode,
                    $"The namespace doc file for '{qualifiedName}' is ignored: the namespace is not in the documented API " +
                    "(check the qualified name, for example mylib::detail, and the header, visibility, and deprecated options).");
                continue;
            }

            if (nsDecls.Doc is not null)
            {
                throw new InvalidOperationException(
                    $"Namespace '{qualifiedName}' is documented both by a doc comment on the namespace and by a namespace doc file " +
                    "(--namespace-doc, MSBuild ApiMarkNamespaceDocs); keep one of them.");
            }

            var fragment = MarkdownFragment.Parse(markdown);
            if (!fragment.IsEmpty)
            {
                nsDecls.File = fragment;
            }
        }
    }
}
