using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ApiMark.Core;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace ApiMark.DotNet;

/// <summary>Generates Markdown API documentation from a .NET assembly using Mono.Cecil.</summary>
/// <remarks>
///     Implements <see cref="IApiGenerator"/> for C#/.NET assemblies. Reads assembly metadata
///     via Mono.Cecil without loading the target assembly into the current process, which ensures
///     reliable operation against arbitrary build outputs and dependency graphs. Pairs the metadata
///     with developer-authored content from the XML documentation file to produce a gradual-disclosure
///     Markdown tree. Not thread-safe; construct and use one instance per generation run.
/// </remarks>
public sealed class DotNetGenerator : IApiGenerator, IDocumentationCoverageCapable
{
    /// <summary>
    ///     Deepest base-type chain walked when looking for the base member an override replaces; real
    ///     hierarchies are far shallower, so the limit only guards against malformed metadata.
    /// </summary>
    private const int MaxBaseTypeDepth = 256;

    /// <summary>
    ///     The code of the warning for a namespace doc file whose namespace is not in the documented
    ///     API; the C++ generator uses the same code for the same warning.
    /// </summary>
    internal const string UnknownNamespaceDocWarningCode = "APIMARK002";

    /// <summary>
    ///     A substitution that leaves every generic parameter unchanged, used for the member whose base
    ///     member is being looked for (its types are already in its own type's frame).
    /// </summary>
    private static readonly Func<GenericParameter, string?> NoSubstitution = _ => null;

    /// <summary>
    ///     The assembly that declares an inheritance target: its simple name, and the file Mono.Cecil
    ///     loaded it from when the target was resolved (<see langword="null"/> otherwise).
    /// </summary>
    /// <param name="Name">The declaring assembly's simple name, or <see langword="null"/> when unknown.</param>
    /// <param name="FilePath">The full path of the loaded assembly file, or <see langword="null"/> when unknown.</param>
    private readonly record struct DeclaringAssembly(string? Name, string? FilePath);
    /// <summary>Configuration controlling which assembly, XML doc, and visibility filter to use.</summary>
    private readonly DotNetGeneratorOptions _options;

    /// <summary>
    ///     The assembly parsed by <see cref="Parse"/>, cached so <see cref="CheckDocumentationCoverage"/>
    ///     can be called afterward without re-reading the assembly. <see langword="null"/> until
    ///     <see cref="Parse"/> completes successfully.
    /// </summary>
    private AssemblyDefinition? _assembly;

    /// <summary>
    ///     The XML documentation index built by <see cref="Parse"/>, cached so
    ///     <see cref="CheckDocumentationCoverage"/> can reuse it without re-parsing the XML doc file.
    ///     <see langword="null"/> until <see cref="Parse"/> completes successfully.
    /// </summary>
    private XmlDocReader? _xmlDocs;

    /// <summary>Initializes a new instance of <see cref="DotNetGenerator"/> with the specified options.</summary>
    /// <remarks>
    ///     No file system access occurs at construction time; all I/O is deferred to <see cref="Parse"/>.
    /// </remarks>
    /// <param name="options">The generator configuration options.</param>
    public DotNetGenerator(DotNetGeneratorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
    }

    /// <summary>
    ///     Parses the configured .NET assembly and returns an emitter ready to produce
    ///     Markdown documentation in the requested format.
    /// </summary>
    /// <remarks>
    ///     Opens the assembly via Mono.Cecil, builds an <see cref="XmlDocReader"/> index from
    ///     the XML documentation file, then collects type and namespace data needed for
    ///     subsequent <see cref="IApiEmitter.Emit"/> calls. The
    ///     <see cref="AssemblyDefinition"/> remains open until <see cref="IApiEmitter.Emit"/>
    ///     completes and is then disposed.
    ///     <para>
    ///     A <see cref="DefaultAssemblyResolver"/> is seeded with one search directory per
    ///     distinct, existing directory among <see cref="DotNetGeneratorOptions.ReferencePaths"/>
    ///     entries so that base types/interfaces defined in externally referenced assemblies
    ///     (e.g. NuGet package dependencies) resolve successfully when building the inheritance
    ///     chain, rather than throwing <see cref="AssemblyResolutionException"/>. Ownership of
    ///     this resolver is transferred to the returned <see cref="IApiEmitter"/> on the success
    ///     path, so it is disposed alongside the parsed assembly once <see cref="IApiEmitter.Emit"/>
    ///     completes; on the failure path it is disposed here alongside the parsed assembly.
    ///     </para>
    ///     <para>
    ///     The entrypoint <c>api.md</c> lists all namespaces — both root and child — with a
    ///         direct type count column, followed by a file naming and path convention appendix. Each namespace page lists only its immediate child
    ///         namespaces and types, enabling gradual disclosure for AI consumers. Namespace-level
    ///         documentation comes from either of two equal sources: the <c>NamespaceDoc</c>
    ///         convention, an <c>internal static class NamespaceDoc</c> in a namespace that carries the
    ///         namespace summary and is excluded from type listings, or a Markdown text in
    ///         <see cref="DotNetGeneratorOptions.NamespaceDocs"/>. A namespace may use one of them.
    ///     </para>
    /// </remarks>
    /// <param name="context">
    ///     Output channel for informational messages. DotNetGenerator emits parsing progress and
    ///     type-count summary messages via <see cref="IContext.WriteLine"/>. Must not be null.
    /// </param>
    /// <returns>
    ///     An <see cref="IApiEmitter"/> holding all data required to emit documentation
    ///     in any supported <see cref="OutputFormat"/>. The caller must subsequently
    ///     invoke <see cref="IApiEmitter.Emit"/> to write output.
    /// </returns>
    /// <exception cref="FileNotFoundException">Thrown when the assembly file or XML documentation file does not exist.</exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when a namespace has both a <c>NamespaceDoc</c> class and a text in
    ///     <see cref="DotNetGeneratorOptions.NamespaceDocs"/>.
    /// </exception>
    public IApiEmitter Parse(IContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Fail early if the assembly is absent to give the caller an actionable exception
        if (!File.Exists(_options.AssemblyPath))
        {
            throw new FileNotFoundException("Assembly file not found.", _options.AssemblyPath);
        }

        // Fail early if the XML doc is absent rather than producing empty output
        if (!File.Exists(_options.XmlDocPath))
        {
            throw new FileNotFoundException("XML documentation file not found.", _options.XmlDocPath);
        }

        context.WriteLine($"Parsing assembly: {Path.GetFileName(_options.AssemblyPath)}");

        // Seed a Mono.Cecil assembly resolver with the directories of the configured reference
        // assembly paths so that base types/interfaces defined in externally referenced assemblies
        // (e.g. NuGet package dependencies) resolve successfully instead of throwing
        // AssemblyResolutionException — Mono.Cecil's default resolver does not implicitly search
        // the target assembly's own folder, only directories explicitly added here.
        // Each path is resolved via ResolveReferenceSearchDirectory so relative paths (including a
        // bare file name with no directory component at all, e.g. "External.dll"), "." / ".."
        // segments, and mixed directory separators resolve to the same directory consistently.
        // Directories are also normalized to their actual on-disk casing via
        // PathHelpers.NormalizeCase before the existence check and deduplication (not after), so
        // two spellings of the same directory that differ only in case collapse to a single
        // search directory regardless of whether the current platform or file system happens to
        // be case-sensitive. Normalizing before the existence check matters on a case-sensitive
        // file system: NormalizeCase resolves the real on-disk entry via case-insensitive
        // directory enumeration even when the as-supplied spelling itself would fail a literal
        // Directory.Exists check, so a configured directory whose case does not match disk exactly
        // is still recognized and included instead of being silently discarded.
        // Blank (null/empty/whitespace-only) entries are filtered out first — defense-in-depth
        // alongside the CLI's own blank-entry filtering in Context.cs, since ReferencePaths is
        // also a direct library API surface via DotNetGeneratorOptions — because
        // ResolveReferenceSearchDirectory/Path.GetFullPath("") would otherwise resolve a blank
        // entry to the current working directory, a bogus, legitimate-looking search directory.
        // A single directoryEntryCache dictionary, scoped to this call, is shared across every
        // NormalizeCase call below for the same reason ExternalXmlDocResolver's constructor
        // shares one: many reference paths commonly live under the same shared ancestor
        // directories (e.g. a NuGet package cache root), so caching avoids redundant directory
        // enumeration without risking staleness across independent Parse calls.
        var assemblyResolver = new DefaultAssemblyResolver();
        try
        {
            var directoryEntryCache = new Dictionary<string, string[]>(PathHelpers.Comparer);
            foreach (var directory in _options.ReferencePaths
                         .Where(path => !string.IsNullOrWhiteSpace(path))
                         .Select(ResolveReferenceSearchDirectory)
                         .Where(d => !string.IsNullOrEmpty(d))
                         .Select(d => PathHelpers.NormalizeCase(d!, directoryEntryCache))
                         .Where(Directory.Exists)
                         .Distinct(PathHelpers.Comparer))
            {
                assemblyResolver.AddSearchDirectory(directory);
            }

            // Opportunistically load debug symbols (portable PDB, side-by-side or embedded) so
            // DocumentationCoverageChecker can distinguish an explicit parameterless constructor
            // from the compiler-synthesized implicit default constructor — their IL bodies are
            // byte-for-byte identical, so sequence-point presence is the only available signal.
            // DefaultSymbolReaderProvider(false) never throws when no symbols are found at all
            // (e.g. a release build with DebugType=none), but it does not protect against a PDB
            // that is present but does not match the assembly (stale incremental-build output):
            // Mono.Cecil throws SymbolsNotMatchingException in that case. Since stale/mismatched
            // PDBs are a realistic artifact of CI/incremental builds and the absence of symbol
            // data is always handled gracefully at the point of use (ModuleDefinition.HasSymbols
            // is checked before any sequence-point logic runs), that specific failure is caught
            // here and the assembly is re-read without symbols rather than aborting the whole run.
            var assembly = ReadAssemblyWithOptionalSymbols(_options.AssemblyPath, assemblyResolver);
            try
            {
                // Recognize the C# 14 extension blocks first: the analysis rebinds the skeleton signatures
                // of generic blocks to the blocks' own type-parameter names once per module, so it runs
                // before any consumer reads a member signature or ID (the IDs do not change)
                DotNetExtensionBlocks.For(assembly.MainModule);
                // Build the inheritance chain from assembly metadata so that bare <inheritdoc />
                // elements in the XML doc file can be resolved to their base members. The chain
                // also carries a per-candidate declaring-assembly-name hint (assemblyHints) as a
                // fast path: when present, the resolver tries that one reference path first for
                // the common case where it actually contains the target, falling back to a full
                // scan of every configured reference path when it does not (see the
                // ExternalXmlDocResolver.TryGetMember(string, string?) overload below). This must
                // be done before constructing XmlDocReader.
                var (inheritanceChain, assemblyHints) = BuildInheritanceChain(assembly);

                // Only construct an external XML doc resolver when reference paths are configured —
                // this keeps the common case (no cross-assembly inheritdoc needed) allocation-free.
                var externalXmlDocResolver = _options.ReferencePaths.Count > 0
                    ? new ExternalXmlDocResolver(_options.ReferencePaths)
                    : null;

                // Wrap TryGetMember in a closure (rather than using the method group directly)
                // so each lookup can pass the target's precomputed declaring-assembly hint —
                // when present, the resolver tries that one reference path first instead of
                // scanning every configured reference assembly's XML documentation — and the file
                // Mono.Cecil actually loaded the declaring assembly from, whose sibling XML is
                // probed next (a framework assembly found beside a configured reference path)
                Func<string, XElement?>? externalMemberLookup = externalXmlDocResolver != null
                    ? memberId =>
                    {
                        var declaring = assemblyHints.GetValueOrDefault(memberId);
                        return externalXmlDocResolver.TryGetMember(memberId, declaring.Name, declaring.FilePath);
                    }
                : null;

                // Index the assembly's types and members by XML-doc ID once, and share the index
                // with both the XML doc reader (so every cref label to a method of this assembly
                // shows the parameter list its heading shows, in every output format) and the
                // model (for gradual-disclosure cref linking)
                var crefTargets = new CrefTargetResolver(assembly);
                var xmlDocs = new XmlDocReader(_options.XmlDocPath, inheritanceChain, externalMemberLookup, crefTargets);

                // Build namespace descriptions from the NamespaceDoc convention before filtering
                // visible types so that NamespaceDoc types are available for summary extraction
                // even though they are excluded from the public type listing
                var namespaceDocTypes = assembly.MainModule.Types
                    .Where(DotNetEmitter.IsNamespaceDocCarrier)
                    .ToList();
                var namespaceDocTypeSet = namespaceDocTypes.ToHashSet();

                var namespaceDescriptions = namespaceDocTypes
                    .GroupBy(t => t.Namespace, StringComparer.Ordinal)
                    .ToDictionary(
                        g => g.Key,
                        g => BuildNamespaceDescription(g, xmlDocs),
                        StringComparer.Ordinal);

                // Compile the configured exclude patterns once, up front, for reuse in the filter chain below
                // and, through the model, in the emitter's nested-type filter.
                var excludePatterns = CompileExcludePatterns(_options.ExcludePatterns);

                // Collect all types that pass the visibility, obsolete, compiler-generated, and exclude-pattern filters.
                // Exclude NamespaceDoc types — they are documentation carriers, not user-facing types.
                var visibleTypes = assembly.MainModule.Types
                    .Where(t => !DotNetEmitter.IsCompilerGenerated(t))
                    .Where(t => !namespaceDocTypeSet.Contains(t))
                    .Where(t => !t.IsNested && _options.Visibility switch
                    {
                        ApiVisibility.Public => t.IsPublic,
                        ApiVisibility.PublicAndProtected => t.IsPublic,
                        ApiVisibility.All => true,
                        _ => t.IsPublic,
                    })
                    .Where(t => _options.IncludeObsolete || !DotNetEmitter.IsObsolete(t))
                    .Where(t => !IsExcluded(t, excludePatterns))
                    .ToList();

                // Group by namespace and sort by ordinal comparison, so no machine culture changes the order
                var byNamespace = visibleTypes
                    .GroupBy(t => t.Namespace)
                    .OrderBy(g => g.Key, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => (IReadOnlyList<TypeDefinition>)g.OrderBy(t => t.Name, StringComparer.Ordinal).ToList());

                var allNamespaces = byNamespace.Keys.OrderBy(n => n, StringComparer.Ordinal).ToList();
                context.WriteLine($"Found {visibleTypes.Count} types across {allNamespaces.Count} namespace(s).");

                // Namespace texts from Markdown files, checked against the namespaces that get a page
                // and the NamespaceDoc classes, before any name is registered
                var namespaceFiles = BuildNamespaceFiles(context, byNamespace, namespaceDescriptions);

                // Root namespaces: those not prefixed by any other namespace present in the assembly
                var rootNamespaces = ComputeRootNamespaces(allNamespaces);

                // Register every symbol and resolve all file names up front (independent of visibility).
                // The emitters and link resolvers only read the approved names.
                DotNetNames.Attach(rootNamespaces, DotNetNames.For(assembly.MainModule));

                var resolver = new TypeLinkResolver(
                    rootNamespaces,
                    generateLinks: true,
                    externalLinks: BuildExternalLinkTargets(context),
                    documentedModule: assembly.MainModule);

                // Cache the parsed assembly and XML doc index so CheckDocumentationCoverage can be
                // called after Parse returns and before Emit disposes the assembly.
                _assembly = assembly;
                _xmlDocs = xmlDocs;

                // Ownership of both the assembly and the Mono.Cecil assembly resolver is transferred
                // to the returned model: the resolver may still be consulted for lazy metadata
                // resolution for as long as the assembly itself is alive, so it must share the
                // assembly's lifetime rather than being disposed here or left undisposed entirely.
                var model = new DotNetAstModel(new DotNetAstModelArgs(
                    assembly,
                    assemblyResolver,
                    xmlDocs,
                    allNamespaces,
                    byNamespace,
                    rootNamespaces,
                    namespaceDescriptions,
                    namespaceFiles,
                    resolver,
                    _options,
                    crefTargets,
                    excludePatterns));
                var emitter = new DotNetEmitter(model);

                // The member-to-page index and emitted-type-id set used for <see cref>/<seealso
                // cref> link resolution require the emitter's own visibility rules
                // (ShouldIncludeMember, GetVisibleNestedTypes), so — unlike CrefTargets, which
                // is built above before the model — they can only be computed
                // now, after the emitter exists.
                var (memberPageIndex, emittedTypeIds) = BuildCrefLinkIndices(emitter, byNamespace, rootNamespaces);
                model.SetMemberPageIndex(memberPageIndex, emittedTypeIds);

                // Type references in member tables link only to types that get a page, so the
                // resolver reads the same emitted-type set the cref links use
                resolver.SetDocumentedTypeFilter(type => emittedTypeIds.Contains(DotNetEmitter.BuildTypeId(type)));

                return emitter;
            }
            catch
            {
                assembly.Dispose();
                throw;
            }
        }
        catch
        {
            assemblyResolver.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Builds the external-link targets for <see cref="DotNetGeneratorOptions.ExternalLinks"/>,
    ///     reading each mapped assembly's public namespaces from <see cref="DotNetGeneratorOptions.ReferencePaths"/>.
    /// </summary>
    /// <remarks>
    ///     Every mapping that cannot be honored produces a <c>Warning:</c> line through
    ///     <paramref name="context"/> (informational channel, so the run still succeeds) and is
    ///     skipped: an invalid value, a DLL that cannot be found, a DLL that cannot be read, or a
    ///     key that duplicates an earlier key differing only in case.
    /// </remarks>
    /// <param name="context">Output channel for warning messages.</param>
    /// <returns>
    ///     A map of assembly name to link target. Mappings whose DLL cannot be found or read are
    ///     omitted so those types fall back to the External Types table.
    /// </returns>
    private Dictionary<string, TypeLinkResolver.ExternalLinkTarget> BuildExternalLinkTargets(IContext context)
    {
        var result = new Dictionary<string, TypeLinkResolver.ExternalLinkTarget>(StringComparer.OrdinalIgnoreCase);
        foreach (var (assemblyName, apiPath) in _options.ExternalLinks)
        {
            if (string.IsNullOrWhiteSpace(assemblyName) || !IsValidExternalLinkPath(apiPath))
            {
                context.WriteLine(
                    $"Warning: external link mapping '{assemblyName}' ignored: value '{apiPath}' must be a relative path or an http(s) URL.");
                continue;
            }

            if (result.ContainsKey(assemblyName))
            {
                context.WriteLine(
                    $"Warning: external link mapping '{assemblyName}' ignored: duplicate of an earlier mapping that differs only in case.");
                continue;
            }

            var dllPath = FindReferenceAssembly(assemblyName);
            if (dllPath == null)
            {
                context.WriteLine(
                    $"Warning: external link mapping '{assemblyName}' ignored: {assemblyName}.dll was not found in the reference paths.");
                continue;
            }

            try
            {
                using var module = ModuleDefinition.ReadModule(dllPath, new ReaderParameters { ReadingMode = ReadingMode.Deferred });
                var namespaces = module.Types
                    .Where(t => t.IsPublic && !string.IsNullOrEmpty(t.Namespace))
                    .Select(t => t.Namespace)
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(n => n, StringComparer.Ordinal)
                    .ToList();
                result[assemblyName] = new TypeLinkResolver.ExternalLinkTarget(apiPath, ComputeRootNamespaces(namespaces), namespaces);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // Mono.Cecil can fail in many ways on a malformed DLL (BadImageFormatException,
                // ArgumentException, NullReferenceException, ...): leave the assembly unmapped so the
                // table fallback applies instead of aborting Parse.
                context.WriteLine(
                    $"Warning: external link mapping '{assemblyName}' ignored: '{dllPath}' could not be read ({ex.GetType().Name}).");
            }
        }

        return result;
    }

    /// <summary>
    ///     Computes the root namespaces of a namespace list: those not prefixed by any other
    ///     namespace in the list. Shared by the documented assembly and mapped external assemblies
    ///     so both derive namespace folders identically.
    /// </summary>
    /// <param name="namespaces">The distinct namespaces of an assembly.</param>
    /// <returns>The root namespaces, in ordinal order.</returns>
    internal static List<string> ComputeRootNamespaces(IReadOnlyList<string> namespaces) =>
        namespaces
            .Where(n => !namespaces.Any(
                other => other.Length > 0 &&
                         !string.Equals(other, n, StringComparison.Ordinal) &&
                         n.StartsWith(other + ".", StringComparison.Ordinal)))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="value"/> is a relative path or an
    ///     absolute <c>http(s)</c> URL; any other form (rooted paths, <c>file:</c>,
    ///     <c>javascript:</c>, and other schemes) is rejected.
    /// </summary>
    /// <param name="value">The configured mapping value.</param>
    /// <returns><see langword="true"/> when the value is acceptable.</returns>
    internal static bool IsValidExternalLinkPath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
                   (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }

        // Anything else must be a plain relative path: no scheme or drive (':'), not rooted
        return !value.Contains(':') &&
               !Path.IsPathRooted(value) &&
               !value.StartsWith('/') &&
               !value.StartsWith('\\');
    }

    /// <summary>Locates <c>{assemblyName}.dll</c> among the configured reference paths.</summary>
    /// <remarks>
    ///     Each reference path may name the DLL itself (matched by file name, case-insensitively),
    ///     a file whose containing directory holds the DLL, or a directory holding the DLL. Candidates
    ///     are normalized with <see cref="PathHelpers.NormalizeCase(string, Dictionary{string, string[]}?)"/>
    ///     before the existence check, consistent with the search-directory seeding in <see cref="Parse"/>.
    /// </remarks>
    /// <param name="assemblyName">The assembly simple name.</param>
    /// <returns>The DLL path, or <see langword="null"/> when not found.</returns>
    private string? FindReferenceAssembly(string assemblyName)
    {
        var fileName = assemblyName + ".dll";
        var cache = new Dictionary<string, string[]>(PathHelpers.Comparer);
        foreach (var path in _options.ReferencePaths.Where(p => !string.IsNullOrWhiteSpace(p)))
        {
            var fullPath = Path.GetFullPath(path);
            if (string.Equals(Path.GetFileName(fullPath), fileName, StringComparison.OrdinalIgnoreCase))
            {
                var normalizedFile = PathHelpers.NormalizeCase(fullPath, cache);
                if (File.Exists(normalizedFile))
                {
                    return normalizedFile;
                }
            }

            var candidateDirectories = new List<string>();
            if (Directory.Exists(fullPath))
            {
                candidateDirectories.Add(fullPath);
            }

            var parent = ResolveReferenceSearchDirectory(path);
            if (parent != null)
            {
                candidateDirectories.Add(parent);
            }

            foreach (var directory in candidateDirectories)
            {
                var candidate = PathHelpers.NormalizeCase(Path.Join(directory, fileName), cache);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    /// <summary>
    ///     Reads <paramref name="assemblyPath"/> with debug-symbol loading enabled, falling back to
    ///     reading it without symbols when a PDB is present but does not match the assembly.
    /// </summary>
    /// <remarks>
    ///     <see cref="DefaultSymbolReaderProvider(bool)"/> constructed with <c>throwIfNoSymbol:
    ///     false</c> only suppresses the case where no symbol file is found at all; Mono.Cecil still
    ///     throws <see cref="SymbolsNotMatchingException"/> when a PDB exists next to the assembly
    ///     but its content does not correspond to it (for example a stale PDB left over from an
    ///     incremental build, or a DLL re-staged into an output directory without its matching PDB).
    ///     That specific, narrowly-scoped failure is treated the same as "no symbols available" —
    ///     the assembly is re-read without <see cref="ReaderParameters.ReadSymbols"/> — since the
    ///     implicit-default-constructor detection this enables already degrades gracefully when
    ///     <see cref="ModuleDefinition.HasSymbols"/> is <see langword="false"/>.
    /// </remarks>
    /// <param name="assemblyPath">The path of the assembly file to read.</param>
    /// <param name="assemblyResolver">The assembly resolver to associate with the read assembly.</param>
    /// <returns>The read <see cref="AssemblyDefinition"/>.</returns>
    private static AssemblyDefinition ReadAssemblyWithOptionalSymbols(
        string assemblyPath,
        DefaultAssemblyResolver assemblyResolver)
    {
        try
        {
            return AssemblyDefinition.ReadAssembly(assemblyPath, new ReaderParameters
            {
                AssemblyResolver = assemblyResolver,
                ReadSymbols = true,
                SymbolReaderProvider = new DefaultSymbolReaderProvider(false),
            });
        }
        catch (SymbolsNotMatchingException)
        {
            return AssemblyDefinition.ReadAssembly(assemblyPath, new ReaderParameters
            {
                AssemblyResolver = assemblyResolver,
            });
        }
    }

    /// <summary>
    ///     Resolves the directory that should be added as a Mono.Cecil assembly-resolver search
    ///     directory for a single configured <see cref="DotNetGeneratorOptions.ReferencePaths"/>
    ///     entry.
    /// </summary>
    /// <remarks>
    ///     <paramref name="path"/> is normalized with <see cref="Path.GetFullPath(string)"/>
    ///     <em>before</em> <see cref="Path.GetDirectoryName(string?)"/> is applied, specifically so
    ///     that a bare file name with no directory component at all (e.g. <c>"External.dll"</c>,
    ///     as produced by <c>--reference-paths External.dll</c> with no path separator) still
    ///     yields a non-empty search directory: <c>Path.GetFullPath</c> first expands it against
    ///     the current working directory (e.g. to <c>"/cwd/External.dll"</c>), whose directory
    ///     name (<c>"/cwd"</c>) is then non-empty. Calling <c>GetDirectoryName</c> directly on the
    ///     raw, un-normalized path would instead return an empty string for a bare file name,
    ///     which the caller's <c>!string.IsNullOrEmpty</c> filter would then silently drop.
    /// </remarks>
    /// <param name="path">A single configured reference-assembly path, absolute or relative.</param>
    /// <returns>
    ///     The full path to the directory containing <paramref name="path"/>, or <c>null</c> when
    ///     <paramref name="path"/> has no directory component even after normalization (occurs
    ///     only for a root path with no file name).
    /// </returns>
    internal static string? ResolveReferenceSearchDirectory(string path) =>
        Path.GetDirectoryName(Path.GetFullPath(path));

    /// <summary>
    ///     Scans the assembly parsed by the most recent <see cref="Parse"/> call for types and
    ///     members lacking an XML doc <c>&lt;summary&gt;</c>, at the visibility tier identified by
    ///     <paramref name="enforceTier"/>.
    /// </summary>
    /// <remarks>
    ///     Must be called after <see cref="Parse"/> returns and before the returned
    ///     <see cref="IApiEmitter.Emit"/> is invoked, because <c>Emit</c> disposes the parsed
    ///     assembly once it completes. The enforcement tier is independent of
    ///     <see cref="DotNetGeneratorOptions.Visibility"/> — the two options may differ.
    ///     <para>
    ///     <paramref name="enforceTier"/> is parsed case-insensitively into <see cref="ApiVisibility"/>.
    ///     When <see langword="null"/> or empty, <see cref="DotNetGeneratorOptions.EnforceDocsVisibility"/>
    ///     is used instead, preserving the options-driven construction style for direct API callers
    ///     that pre-populate the option rather than passing the tier through this method.
    ///     </para>
    /// </remarks>
    /// <param name="enforceTier">
    ///     The enforcement visibility tier as a string (<c>"Public"</c>, <c>"PublicAndProtected"</c>,
    ///     or <c>"All"</c>), or <see langword="null"/>/empty to fall back to
    ///     <see cref="DotNetGeneratorOptions.EnforceDocsVisibility"/>.
    /// </param>
    /// <returns>
    ///     A <see cref="DocumentationCoverageResult"/> describing every undocumented item found.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when called before <see cref="Parse"/> has completed successfully, or when neither
    ///     <paramref name="enforceTier"/> nor <see cref="DotNetGeneratorOptions.EnforceDocsVisibility"/>
    ///     is set.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="enforceTier"/> is set but not a recognized <see cref="ApiVisibility"/> value.
    /// </exception>
    public DocumentationCoverageResult CheckDocumentationCoverage(string? enforceTier)
    {
        if (_assembly is null || _xmlDocs is null)
        {
            throw new InvalidOperationException(
                $"{nameof(CheckDocumentationCoverage)} must be called after {nameof(Parse)} has completed successfully.");
        }

        ApiVisibility visibility;
        if (!string.IsNullOrEmpty(enforceTier))
        {
            if (!Enum.TryParse(enforceTier, ignoreCase: true, out visibility))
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
                $"{nameof(enforceTier)} parameter or {nameof(DotNetGeneratorOptions.EnforceDocsVisibility)}.");
        }

        return DocumentationCoverageChecker.Check(
            _assembly,
            _xmlDocs,
            visibility,
            _options.IncludeObsolete,
            _options.ExcludePatterns);
    }

    /// <summary>
    ///     Builds a <see cref="NamespaceDescription"/> for a namespace from its NamespaceDoc
    ///     carrier types, selecting the first non-empty summary, remarks, example parts, and
    ///     <c>&lt;seealso&gt;</c> references across the carriers.
    /// </summary>
    /// <remarks>
    ///     Preserves the historical "first non-empty summary wins" behavior and extends the
    ///     same selection to remarks and example parts so a NamespaceDoc carrier surfaces all
    ///     three the same way a type does.
    /// </remarks>
    /// <param name="carriers">The NamespaceDoc carrier types declared in the namespace.</param>
    /// <param name="xmlDocs">The XML documentation reader used to extract carrier documentation.</param>
    /// <returns>A <see cref="NamespaceDescription"/> bundling the selected summary, remarks, and example parts.</returns>
    private static NamespaceDescription BuildNamespaceDescription(
        IEnumerable<TypeDefinition> carriers,
        XmlDocReader xmlDocs)
    {
        // Materialize once — the selection makes multiple passes over the carriers
        var memberIds = carriers.Select(DotNetEmitter.BuildTypeId).ToList();

        // Record the winning carrier's ID rather than its rendered text, so the text can be
        // re-fetched at emission time with a CrefLinkContext scoped to the actual output
        // folder — see NamespaceDescription's remarks on cross-reference linking.
        var summaryMemberId = memberIds
            .FirstOrDefault(id => !string.IsNullOrEmpty(xmlDocs.GetSummary(id)));

        var remarksMemberId = memberIds
            .FirstOrDefault(id => !string.IsNullOrEmpty(xmlDocs.GetRemarks(id)));

        var exampleMemberId = memberIds
            .FirstOrDefault(id => xmlDocs.GetExampleParts(id).Count > 0);

        var seeAlsoMemberId = memberIds
            .FirstOrDefault(id => xmlDocs.GetSeeAlso(id).Count > 0);

        return new NamespaceDescription(summaryMemberId, remarksMemberId, exampleMemberId, seeAlsoMemberId);
    }

    /// <summary>
    ///     Parses the namespace texts of <see cref="DotNetGeneratorOptions.NamespaceDocs"/> for the
    ///     namespaces that get a page.
    /// </summary>
    /// <remarks>
    ///     A blank text counts as no text. A namespace without a page gets warning
    ///     <see cref="UnknownNamespaceDocWarningCode"/> and its text is ignored, so a misspelled name or
    ///     a namespace removed by the visibility or exclude options is reported but never fails the run.
    ///     A namespace that also has a <c>NamespaceDoc</c> class is an error: both are full ways to write
    ///     the namespace text, and silently preferring one would hide the other's edits.
    /// </remarks>
    /// <param name="context">Receives the warnings.</param>
    /// <param name="byNamespace">The visible types by namespace; its keys are the namespaces that get a page.</param>
    /// <param name="carriers">The namespace descriptions of the <c>NamespaceDoc</c> classes, by namespace.</param>
    /// <returns>The parsed texts by namespace, ordinal; texts with no content are left out.</returns>
    /// <exception cref="InvalidOperationException">Thrown when a namespace has both a text and a <c>NamespaceDoc</c> class; the message names the namespace.</exception>
    private IReadOnlyDictionary<string, MarkdownFragment> BuildNamespaceFiles(
        IContext context,
        IReadOnlyDictionary<string, IReadOnlyList<TypeDefinition>> byNamespace,
        IReadOnlyDictionary<string, NamespaceDescription> carriers)
    {
        var files = new Dictionary<string, MarkdownFragment>(StringComparer.Ordinal);
        foreach (var (namespaceName, markdown) in _options.NamespaceDocs.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(markdown))
            {
                continue;
            }

            if (!byNamespace.ContainsKey(namespaceName))
            {
                context.WriteWarning(
                    UnknownNamespaceDocWarningCode,
                    $"The namespace doc file for '{namespaceName}' is ignored: the namespace is not in the documented API " +
                    "(check the name, and the visibility and exclude options).");
                continue;
            }

            if (carriers.ContainsKey(namespaceName))
            {
                throw new InvalidOperationException(
                    $"Namespace '{namespaceName}' is documented both by a NamespaceDoc class and by a namespace doc file " +
                    "(--namespace-doc, MSBuild ApiMarkNamespaceDocs); keep one of them.");
            }

            var fragment = MarkdownFragment.Parse(markdown);
            if (!fragment.IsEmpty)
            {
                files[namespaceName] = fragment;
            }
        }

        return files;
    }

    /// <summary>
    ///     Builds a map of XML doc member ID to ordered list of base member IDs by walking
    ///     all types in the assembly (and, recursively, every resolvable base type and interface
    ///     reachable from them — even when defined in an externally referenced assembly) and
    ///     resolving virtual overrides and interface implementations.
    /// </summary>
    /// <remarks>
    ///     The map is used by <see cref="XmlDocReader"/> to resolve bare <c>&lt;inheritdoc /&gt;</c>
    ///     elements that carry no <c>cref</c> attribute. For each entry, the candidate list is ordered
    ///     so that the overridden base-class member (if any) appears before interface members.
    ///     <para>
    ///         Recursing into each resolved base type/interface (memoized via a visited-type set so
    ///         a common ancestor — e.g. <see cref="object"/> — is only processed once regardless of
    ///         how many local types ultimately derive from it) means the chain also contains entries
    ///         for members of externally referenced base types/interfaces themselves. This allows a
    ///         bare <c>&lt;inheritdoc /&gt;</c> to be followed correctly even when the member it
    ///         first resolves to (via <see cref="ExternalXmlDocResolver"/>) itself has its own bare
    ///         <c>&lt;inheritdoc /&gt;</c> pointing further up the hierarchy, rather than stopping
    ///         after a single hop out of the primary assembly.
    ///     </para>
    ///     <para>
    ///         Limitation: complex generic method signatures may not produce a correct XML doc ID
    ///         because generic parameter constraints and arity information in Mono.Cecil's FullName
    ///         representation differs from the XML doc format in some edge cases. Simple non-generic
    ///         methods, properties, and events are handled correctly.
    ///     </para>
    /// </remarks>
    /// <param name="assembly">The assembly to inspect.</param>
    /// <returns>
    ///     A tuple of: a read-only dictionary mapping derived member IDs to their base member ID
    ///     lists (<c>Chain</c>), and a read-only dictionary mapping each candidate target member ID
    ///     appearing anywhere in <c>Chain</c> to the simple name of the assembly that declares it,
    ///     when known (<c>AssemblyHints</c>) — used by <see cref="ExternalXmlDocResolver"/> to probe
    ///     only the specific configured reference path expected to contain a given target, instead
    ///     of scanning every configured reference assembly's XML documentation on a miss.
    /// </returns>
    private static (IReadOnlyDictionary<string, IReadOnlyList<string>> Chain, IReadOnlyDictionary<string, DeclaringAssembly> AssemblyHints) BuildInheritanceChain(AssemblyDefinition assembly)
    {
        var chain = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var assemblyHints = new Dictionary<string, DeclaringAssembly>(StringComparer.Ordinal);
        var visitedTypes = new HashSet<TypeDefinition>();

        // Phase 1: populate every primary-assembly type's own member entries authoritatively
        // (a straight overwrite is safe here because XML doc IDs are guaranteed unique within a
        // single assembly) before considering any externally referenced base type or interface.
        // This guarantees a primary-assembly member's chain entry can never be shadowed later by
        // an external member that happens to produce an identical XML doc ID — deliberately kept
        // authoritative because it is what a caller in the primary assembly actually meant.
        foreach (var type in assembly.MainModule.GetTypes())
        {
            visitedTypes.Add(type);
            AddTypeMemberEntries(type, chain, assemblyHints, authoritative: true);
        }

        // Phase 2: recurse into each primary type's resolved base type and interfaces, however far
        // up the hierarchy — and across assembly boundaries — that leads, so a bare <inheritdoc />
        // can still be followed after it first resolves to an externally referenced member that
        // itself has its own bare <inheritdoc />. Entries contributed here are added only when no
        // entry already exists for that key (see AddTypeMemberEntries's non-authoritative mode),
        // so an external member can never overwrite a primary-assembly entry populated in phase 1.
        foreach (var type in assembly.MainModule.GetTypes())
        {
            RecurseBaseTypeInheritanceEntries(type, chain, assemblyHints, visitedTypes);
        }

        // Project to the read-only interface expected by XmlDocReader
        return (
            chain.ToDictionary(
                kv => kv.Key,
                kv => (IReadOnlyList<string>)kv.Value.AsReadOnly(),
                StringComparer.Ordinal),
            assemblyHints);
    }

    /// <summary>
    ///     Populates inheritance entries for all methods, properties, and events declared directly
    ///     on <paramref name="type"/> into <paramref name="chain"/>.
    /// </summary>
    /// <param name="type">The type whose members to inspect.</param>
    /// <param name="chain">The chain dictionary to populate.</param>
    /// <param name="assemblyHints">
    ///     The declaring-assembly-name hint dictionary to populate; see <see cref="BuildInheritanceChain"/>.
    /// </param>
    /// <param name="authoritative">
    ///     When <c>true</c> (used only for the primary assembly's own types), an entry always
    ///     overwrites any existing entry for the same key. When <c>false</c> (used for externally
    ///     referenced base types/interfaces reached via <see cref="RecurseBaseTypeInheritanceEntries"/>),
    ///     an entry is added only when the key is not already present, so a primary-assembly entry
    ///     populated authoritatively can never be shadowed by an external member that happens to
    ///     produce an identical XML doc ID.
    /// </param>
    private static void AddTypeMemberEntries(
        TypeDefinition type,
        Dictionary<string, List<string>> chain,
        Dictionary<string, DeclaringAssembly> assemblyHints,
        bool authoritative)
    {
        // Methods (excluding constructors, static members, and compiler-generated accessors)
        foreach (var method in type.Methods)
        {
            if (method.IsConstructor || method.IsStatic || method.IsSpecialName)
            {
                continue;
            }

            var targets = CollectMethodInheritanceTargets(method, type, assemblyHints);
            if (targets.Count > 0)
            {
                SetChainEntry(chain, DotNetEmitter.BuildMethodId(method), targets, authoritative);
            }
        }

        // Properties (accessor overrides and interface implementations)
        foreach (var property in type.Properties)
        {
            var targets = CollectPropertyInheritanceTargets(property, type, assemblyHints);
            if (targets.Count > 0)
            {
                SetChainEntry(chain, DotNetEmitter.BuildMemberId(property), targets, authoritative);
            }
        }

        // Events (accessor overrides and interface implementations)
        foreach (var ev in type.Events)
        {
            var targets = CollectEventInheritanceTargets(ev, type, assemblyHints);
            if (targets.Count > 0)
            {
                SetChainEntry(chain, DotNetEmitter.BuildMemberId(ev), targets, authoritative);
            }
        }
    }

    /// <summary>
    ///     Records a single chain entry, honoring the authoritative/non-authoritative distinction
    ///     documented on <see cref="AddTypeMemberEntries"/>.
    /// </summary>
    private static void SetChainEntry(
        Dictionary<string, List<string>> chain,
        string memberId,
        List<string> targets,
        bool authoritative)
    {
        if (authoritative)
        {
            chain[memberId] = targets;
        }
        else
        {
            chain.TryAdd(memberId, targets);
        }
    }

    /// <summary>
    ///     Recurses into <paramref name="type"/>'s resolved base type and interfaces (guarded by
    ///     <paramref name="visitedTypes"/>), populating non-authoritative inheritance entries for
    ///     each one reached, however far up the hierarchy — and across assembly boundaries — that
    ///     leads.
    /// </summary>
    /// <param name="type">The type whose base type and interfaces to recurse into.</param>
    /// <param name="chain">The chain dictionary to populate.</param>
    /// <param name="assemblyHints">
    ///     The declaring-assembly-name hint dictionary to populate; see <see cref="BuildInheritanceChain"/>.
    /// </param>
    /// <param name="visitedTypes">
    ///     The set of types already processed in this <see cref="BuildInheritanceChain"/> call,
    ///     preventing infinite recursion on circular-looking hierarchies and redundant reprocessing
    ///     of a common ancestor type reached from multiple derived types.
    /// </param>
    private static void RecurseBaseTypeInheritanceEntries(
        TypeDefinition type,
        Dictionary<string, List<string>> chain,
        Dictionary<string, DeclaringAssembly> assemblyHints,
        HashSet<TypeDefinition> visitedTypes)
    {
        // Recurse into the resolved base type and interfaces, even when they are defined in an
        // externally referenced assembly (Mono.Cecil resolves them via the search directories
        // configured on the assembly resolver in Parse), so their own members' inheritance
        // entries are available too — this is what allows a second bare-inheritdoc hop, entirely
        // within an externally referenced assembly, to resolve correctly.
        if (type.BaseType != null)
        {
            try
            {
                var baseTypeDef = type.BaseType.Resolve();
                if (baseTypeDef != null && visitedTypes.Add(baseTypeDef))
                {
                    AddTypeMemberEntries(baseTypeDef, chain, assemblyHints, authoritative: false);
                    RecurseBaseTypeInheritanceEntries(baseTypeDef, chain, assemblyHints, visitedTypes);
                }
            }
            catch (AssemblyResolutionException)
            {
                // Base type could not be resolved even with configured reference-path search
                // directories — skip recursing into it defensively; entries for members already
                // reachable through this type are unaffected.
            }
        }

        foreach (var iface in type.Interfaces)
        {
            try
            {
                var ifaceTypeDef = iface.InterfaceType.Resolve();
                if (ifaceTypeDef != null && visitedTypes.Add(ifaceTypeDef))
                {
                    AddTypeMemberEntries(ifaceTypeDef, chain, assemblyHints, authoritative: false);
                    RecurseBaseTypeInheritanceEntries(ifaceTypeDef, chain, assemblyHints, visitedTypes);
                }
            }
            catch (AssemblyResolutionException)
            {
                // Interface could not be resolved even with configured reference-path search
                // directories — skip recursing into it defensively.
            }
        }
    }

    /// <summary>
    ///     Returns the simple name of the assembly that declares <paramref name="scope"/>'s type,
    ///     used to populate <c>assemblyHints</c> in <see cref="BuildInheritanceChain"/> without
    ///     requiring a full <see cref="TypeReference.Resolve"/> call.
    /// </summary>
    /// <param name="scope">
    ///     The <see cref="IMetadataScope"/> of a <see cref="TypeReference"/> (e.g.
    ///     <c>typeRef.Scope</c>), identifying the module or assembly that declares it.
    /// </param>
    /// <returns>
    ///     The declaring assembly's simple name (e.g. <c>"System.Private.CoreLib"</c>), or
    ///     <c>null</c> when it cannot be determined from the scope alone.
    /// </returns>
    private static string? GetAssemblyNameFromScope(IMetadataScope scope) => scope switch
    {
        AssemblyNameReference assemblyNameReference => assemblyNameReference.Name,
        ModuleDefinition moduleDefinition => moduleDefinition.Assembly?.Name?.Name,
        _ => null,
    };

    /// <summary>
    ///     Collects base member IDs for <paramref name="method"/>, including explicit overrides,
    ///     implicit base-class virtual overrides, and implicit interface implementations.
    /// </summary>
    /// <param name="method">The method to inspect.</param>
    /// <param name="type">The declaring type.</param>
    /// <param name="assemblyHints">The declaring-assembly hint dictionary to populate.</param>
    /// <returns>Ordered list of base member IDs; empty when the method does not override anything.</returns>
    private static List<string> CollectMethodInheritanceTargets(MethodDefinition method, TypeDefinition type, Dictionary<string, DeclaringAssembly> assemblyHints)
    {
        var targets = new List<string>();

        // Explicit overrides (covers explicit interface implementations such as IFoo.Bar())
        foreach (var overrideRef in method.Overrides)
        {
            var targetId = BuildMethodIdFromReference(overrideRef);
            if (string.IsNullOrEmpty(targetId))
            {
                continue;
            }

            targets.Add(targetId);
            TryAddAssemblyHint(assemblyHints, targetId, DescribeDeclaringAssembly(overrideRef.DeclaringType));
        }

        AddBaseClassVirtualOverride(method, type, targets, assemblyHints);
        AddInterfaceMethodImplementations(method, type, targets, assemblyHints);

        return targets;
    }

    /// <summary>
    ///     Records <paramref name="declaring"/> as the declaring-assembly hint for
    ///     <paramref name="targetId"/> when it names an assembly or a file and no hint has been
    ///     recorded for <paramref name="targetId"/> yet.
    /// </summary>
    /// <remarks>
    ///     First-wins is a best-effort heuristic, not a guarantee: XML doc member IDs do not carry
    ///     assembly identity, so in the extremely rare case where two distinct external assemblies
    ///     both declare a member whose ID is byte-identical to <paramref name="targetId"/> (e.g.
    ///     two unrelated NuGet packages that happen to define the same namespace, type name, and
    ///     member signature), only the first-seen assembly is retained as the hint here —
    ///     a later call site whose real target is actually declared in the other assembly would be
    ///     given the wrong hint. This is deliberately tolerated rather than tracked per call site
    ///     because <see cref="ExternalXmlDocResolver.TryGetMember(string, string?, string?)"/> treats the
    ///     hint purely as a fast-path probe with a full-scan fallback, so a wrong hint only
    ///     produces a wrong result if the wrongly-hinted assembly's XML documentation coincidentally
    ///     also defines a member with the identical ID — a second, independent collision on top of
    ///     the first.
    /// </remarks>
    /// <param name="assemblyHints">The declaring-assembly hint dictionary to update.</param>
    /// <param name="targetId">The candidate target member ID.</param>
    /// <param name="declaring">The declaring assembly's simple name and loaded file, either possibly unknown.</param>
    private static void TryAddAssemblyHint(Dictionary<string, DeclaringAssembly> assemblyHints, string targetId, DeclaringAssembly declaring)
    {
        if (!string.IsNullOrEmpty(declaring.Name) || !string.IsNullOrEmpty(declaring.FilePath))
        {
            assemblyHints.TryAdd(targetId, declaring);
        }
    }

    /// <summary>
    ///     Describes the assembly that declares a resolved member: its simple name and the file its
    ///     module was read from.
    /// </summary>
    /// <param name="member">The resolved member definition.</param>
    /// <returns>The declaring assembly; a part is <see langword="null"/> when unknown.</returns>
    private static DeclaringAssembly DescribeDeclaringAssembly(IMemberDefinition member)
    {
        var module = member.DeclaringType?.Module;
        var fileName = module?.FileName;
        return new DeclaringAssembly(module?.Assembly?.Name?.Name, string.IsNullOrEmpty(fileName) ? null : fileName);
    }

    /// <summary>
    ///     Describes the assembly that declares the type an override reference names: the simple name
    ///     from the reference's scope, and the loaded file when the type resolves.
    /// </summary>
    /// <param name="declaringType">The declaring type of an override reference.</param>
    /// <returns>The declaring assembly; a part is <see langword="null"/> when unknown.</returns>
    private static DeclaringAssembly DescribeDeclaringAssembly(TypeReference declaringType)
    {
        string? filePath = null;
        try
        {
            var fileName = declaringType.Resolve()?.Module?.FileName;
            filePath = string.IsNullOrEmpty(fileName) ? null : fileName;
        }
        catch (AssemblyResolutionException)
        {
            // The declaring assembly could not be loaded — only its name from the scope is known
        }

        return new DeclaringAssembly(GetAssemblyNameFromScope(declaringType.Scope), filePath);
    }

    /// <summary>
    ///     Inserts the base-class virtual method ID at the front of <paramref name="targets"/> when
    ///     <paramref name="method"/> overrides a virtual method of a base class.
    /// </summary>
    /// <remarks>
    ///     The whole resolvable base-class chain is searched, nearest first (see
    ///     <see cref="FindInBaseChain{T}"/>), so an override of a member that the immediate base class
    ///     only inherits (<c>Derived.ToString</c> when <c>Base</c> does not override <c>Object.ToString</c>)
    ///     still names its target. A base class reached through a constructed generic type
    ///     (<c>Base&lt;string&gt;</c>) is compared with its type arguments substituted.
    /// </remarks>
    /// <param name="method">The method to inspect.</param>
    /// <param name="type">The declaring type.</param>
    /// <param name="targets">The target list to update.</param>
    /// <param name="assemblyHints">The declaring-assembly hint dictionary to populate.</param>
    private static void AddBaseClassVirtualOverride(MethodDefinition method, TypeDefinition type, List<string> targets, Dictionary<string, DeclaringAssembly> assemblyHints)
    {
        if (!method.IsVirtual || method.IsNewSlot)
        {
            return;
        }

        var baseMethod = FindInBaseChain(type, (baseType, substitution) =>
            FindMatchingMethodDefinition(baseType, method, substitution, requireVirtual: true));
        if (baseMethod == null)
        {
            return;
        }

        // Base class override takes priority — insert at front
        var targetId = DotNetEmitter.BuildMethodId(baseMethod);
        if (!targets.Contains(targetId, StringComparer.Ordinal))
        {
            targets.Insert(0, targetId);
            TryAddAssemblyHint(assemblyHints, targetId, DescribeDeclaringAssembly(baseMethod));
        }
    }

    /// <summary>
    ///     Appends implicit interface method implementation IDs to <paramref name="targets"/> where
    ///     <paramref name="method"/>'s name and signature match an interface member.
    /// </summary>
    /// <remarks>
    ///     The interface member's parameter types are compared with the type arguments of the
    ///     implemented interface substituted, so <c>Compare(string, string)</c> implements
    ///     <c>IComparer&lt;string&gt;.Compare(T, T)</c>; the target is the open member's ID
    ///     (<c>M:System.Collections.Generic.IComparer`1.Compare(`0,`0)</c>).
    /// </remarks>
    /// <param name="method">The method to inspect.</param>
    /// <param name="type">The declaring type.</param>
    /// <param name="targets">The target list to update.</param>
    /// <param name="assemblyHints">The declaring-assembly hint dictionary to populate.</param>
    private static void AddInterfaceMethodImplementations(MethodDefinition method, TypeDefinition type, List<string> targets, Dictionary<string, DeclaringAssembly> assemblyHints)
    {
        foreach (var (ifaceType, substitution) in ResolveInterfaces(type))
        {
            var ifaceMethod = FindMatchingMethodDefinition(ifaceType, method, substitution, requireVirtual: false);
            if (ifaceMethod == null)
            {
                continue;
            }

            var ifaceId = DotNetEmitter.BuildMethodId(ifaceMethod);
            if (!targets.Contains(ifaceId, StringComparer.Ordinal))
            {
                targets.Add(ifaceId);
                TryAddAssemblyHint(assemblyHints, ifaceId, DescribeDeclaringAssembly(ifaceMethod));
            }
        }
    }

    /// <summary>
    ///     Collects base property IDs for <paramref name="property"/>, including an overridden
    ///     base-class property, explicit accessor overrides, and implicit interface property
    ///     implementations.
    /// </summary>
    /// <param name="property">The property to inspect.</param>
    /// <param name="type">The declaring type.</param>
    /// <param name="assemblyHints">The declaring-assembly hint dictionary to populate.</param>
    /// <returns>Ordered list of base property IDs; empty when the property does not override anything.</returns>
    private static List<string> CollectPropertyInheritanceTargets(PropertyDefinition property, TypeDefinition type, Dictionary<string, DeclaringAssembly> assemblyHints)
    {
        var targets = new List<string>();

        // Explicit accessor overrides map back to the owning interface property
        AddPropertyAccessorOverrides(property.GetMethod, "get_", targets, assemblyHints);
        AddPropertyAccessorOverrides(property.SetMethod, "set_", targets, assemblyHints);
        AddBaseClassPropertyOverride(property, type, targets, assemblyHints);
        AddInterfacePropertyImplementation(property, type, targets, assemblyHints);

        return targets;
    }

    /// <summary>
    ///     Appends explicit accessor override property IDs for <paramref name="accessor"/> (a property
    ///     get or set method) to <paramref name="targets"/>.
    /// </summary>
    /// <param name="accessor">The property accessor method, or <c>null</c> when absent.</param>
    /// <param name="prefix">The accessor prefix ("get_" or "set_") used to map back to a property ID.</param>
    /// <param name="targets">The target list to update.</param>
    /// <param name="assemblyHints">The declaring-assembly hint dictionary to populate.</param>
    private static void AddPropertyAccessorOverrides(MethodDefinition? accessor, string prefix, List<string> targets, Dictionary<string, DeclaringAssembly> assemblyHints)
    {
        if (accessor == null)
        {
            return;
        }

        foreach (var overrideRef in accessor.Overrides)
        {
            var propId = MapAccessorReferenceToPropertyId(overrideRef, prefix);
            if (propId == null || targets.Contains(propId, StringComparer.Ordinal))
            {
                continue;
            }

            targets.Add(propId);
            TryAddAssemblyHint(assemblyHints, propId, DescribeDeclaringAssembly(overrideRef.DeclaringType));
        }
    }

    /// <summary>
    ///     Inserts the ID of the base-class property that <paramref name="property"/> overrides at the
    ///     front of <paramref name="targets"/>.
    /// </summary>
    /// <remarks>
    ///     A property overrides when an accessor is virtual without a new slot; the nearest base class
    ///     (see <see cref="FindInBaseChain{T}"/>) declaring a virtual property of the same name and index
    ///     parameter types is its target. The property type is not compared, because a get-only
    ///     override may return a more derived type (C# 9 covariant returns).
    /// </remarks>
    /// <param name="property">The property to inspect.</param>
    /// <param name="type">The declaring type.</param>
    /// <param name="targets">The target list to update.</param>
    /// <param name="assemblyHints">The declaring-assembly hint dictionary to populate.</param>
    private static void AddBaseClassPropertyOverride(PropertyDefinition property, TypeDefinition type, List<string> targets, Dictionary<string, DeclaringAssembly> assemblyHints)
    {
        if (!IsOverridingAccessor(property.GetMethod ?? property.SetMethod))
        {
            return;
        }

        var baseProperty = FindInBaseChain(type, (baseType, substitution) => baseType.Properties.FirstOrDefault(p =>
            string.Equals(p.Name, property.Name, StringComparison.Ordinal) &&
            (p.GetMethod ?? p.SetMethod) is { IsVirtual: true } &&
            ParameterTypesMatch(p.Parameters, property.Parameters, substitution)));
        if (baseProperty == null)
        {
            return;
        }

        var basePropertyId = DotNetEmitter.BuildMemberId(baseProperty);
        if (!targets.Contains(basePropertyId, StringComparer.Ordinal))
        {
            targets.Insert(0, basePropertyId);
            TryAddAssemblyHint(assemblyHints, basePropertyId, DescribeDeclaringAssembly(baseProperty));
        }
    }

    /// <summary>
    ///     Appends the implicit interface property implementation ID to <paramref name="targets"/> where
    ///     <paramref name="property"/>'s name, type, and index parameter types match an interface property.
    /// </summary>
    /// <remarks>
    ///     The interface property's types are compared with the implemented interface's type arguments
    ///     substituted, as for methods (see <see cref="AddInterfaceMethodImplementations"/>).
    /// </remarks>
    /// <param name="property">The property to inspect.</param>
    /// <param name="type">The declaring type.</param>
    /// <param name="targets">The target list to update.</param>
    /// <param name="assemblyHints">The declaring-assembly hint dictionary to populate.</param>
    private static void AddInterfacePropertyImplementation(PropertyDefinition property, TypeDefinition type, List<string> targets, Dictionary<string, DeclaringAssembly> assemblyHints)
    {
        foreach (var (ifaceType, substitution) in ResolveInterfaces(type))
        {
            var ifaceProp = ifaceType.Properties.FirstOrDefault(p =>
                string.Equals(p.Name, property.Name, StringComparison.Ordinal) &&
                string.Equals(
                    GetComparableTypeName(p.PropertyType, substitution),
                    GetComparableTypeName(property.PropertyType, NoSubstitution),
                    StringComparison.Ordinal) &&
                ParameterTypesMatch(p.Parameters, property.Parameters, substitution));
            if (ifaceProp == null)
            {
                continue;
            }

            // The shared ID builder keeps an indexer's parameter list (P:Iface.Item(System.Int32))
            var ifacePropId = DotNetEmitter.BuildMemberId(ifaceProp);
            if (!targets.Contains(ifacePropId, StringComparer.Ordinal))
            {
                targets.Add(ifacePropId);
                TryAddAssemblyHint(assemblyHints, ifacePropId, DescribeDeclaringAssembly(ifaceProp));
            }
        }
    }

    /// <summary>
    ///     Collects base event IDs for <paramref name="ev"/>, including an overridden base-class event,
    ///     explicit accessor overrides, and implicit interface event implementations.
    /// </summary>
    /// <param name="ev">The event to inspect.</param>
    /// <param name="type">The declaring type.</param>
    /// <param name="assemblyHints">The declaring-assembly hint dictionary to populate.</param>
    /// <returns>Ordered list of base event IDs; empty when the event does not override anything.</returns>
    private static List<string> CollectEventInheritanceTargets(EventDefinition ev, TypeDefinition type, Dictionary<string, DeclaringAssembly> assemblyHints)
    {
        var targets = new List<string>();

        // Explicit accessor overrides map back to the owning interface event
        AddEventAccessorOverrides(ev.AddMethod, "add_", targets, assemblyHints);
        AddEventAccessorOverrides(ev.RemoveMethod, "remove_", targets, assemblyHints);
        AddBaseClassEventOverride(ev, type, targets, assemblyHints);
        AddInterfaceEventImplementation(ev, type, targets, assemblyHints);

        return targets;
    }

    /// <summary>
    ///     Appends explicit accessor override event IDs for <paramref name="accessor"/> (an event
    ///     add or remove method) to <paramref name="targets"/>.
    /// </summary>
    /// <param name="accessor">The event accessor method, or <c>null</c> when absent.</param>
    /// <param name="prefix">The accessor prefix ("add_" or "remove_") used to map back to an event ID.</param>
    /// <param name="targets">The target list to update.</param>
    /// <param name="assemblyHints">The declaring-assembly hint dictionary to populate.</param>
    private static void AddEventAccessorOverrides(MethodDefinition? accessor, string prefix, List<string> targets, Dictionary<string, DeclaringAssembly> assemblyHints)
    {
        if (accessor == null)
        {
            return;
        }

        foreach (var overrideRef in accessor.Overrides)
        {
            var evId = MapAccessorReferenceToEventId(overrideRef, prefix);
            if (evId == null || targets.Contains(evId, StringComparer.Ordinal))
            {
                continue;
            }

            targets.Add(evId);
            TryAddAssemblyHint(assemblyHints, evId, DescribeDeclaringAssembly(overrideRef.DeclaringType));
        }
    }

    /// <summary>
    ///     Inserts the ID of the base-class event that <paramref name="ev"/> overrides at the front of
    ///     <paramref name="targets"/>: the nearest base class (see <see cref="FindInBaseChain{T}"/>)
    ///     declaring a virtual event of the same name.
    /// </summary>
    /// <param name="ev">The event to inspect.</param>
    /// <param name="type">The declaring type.</param>
    /// <param name="targets">The target list to update.</param>
    /// <param name="assemblyHints">The declaring-assembly hint dictionary to populate.</param>
    private static void AddBaseClassEventOverride(EventDefinition ev, TypeDefinition type, List<string> targets, Dictionary<string, DeclaringAssembly> assemblyHints)
    {
        if (!IsOverridingAccessor(ev.AddMethod ?? ev.RemoveMethod))
        {
            return;
        }

        var baseEvent = FindInBaseChain(type, (baseType, _) => baseType.Events.FirstOrDefault(e =>
            string.Equals(e.Name, ev.Name, StringComparison.Ordinal) &&
            (e.AddMethod ?? e.RemoveMethod) is { IsVirtual: true }));
        if (baseEvent == null)
        {
            return;
        }

        var baseEventId = DotNetEmitter.BuildMemberId(baseEvent);
        if (!targets.Contains(baseEventId, StringComparer.Ordinal))
        {
            targets.Insert(0, baseEventId);
            TryAddAssemblyHint(assemblyHints, baseEventId, DescribeDeclaringAssembly(baseEvent));
        }
    }

    /// <summary>
    ///     Appends the implicit interface event implementation ID to <paramref name="targets"/> where
    ///     <paramref name="ev"/>'s name and type match an interface event.
    /// </summary>
    /// <remarks>
    ///     The interface event's type is compared with the implemented interface's type arguments
    ///     substituted, as for methods (see <see cref="AddInterfaceMethodImplementations"/>).
    /// </remarks>
    /// <param name="ev">The event to inspect.</param>
    /// <param name="type">The declaring type.</param>
    /// <param name="targets">The target list to update.</param>
    /// <param name="assemblyHints">The declaring-assembly hint dictionary to populate.</param>
    private static void AddInterfaceEventImplementation(EventDefinition ev, TypeDefinition type, List<string> targets, Dictionary<string, DeclaringAssembly> assemblyHints)
    {
        foreach (var (ifaceType, substitution) in ResolveInterfaces(type))
        {
            var ifaceEvent = ifaceType.Events.FirstOrDefault(e =>
                string.Equals(e.Name, ev.Name, StringComparison.Ordinal) &&
                string.Equals(
                    GetComparableTypeName(e.EventType, substitution),
                    GetComparableTypeName(ev.EventType, NoSubstitution),
                    StringComparison.Ordinal));
            if (ifaceEvent == null)
            {
                continue;
            }

            var ifaceEventId = DotNetEmitter.BuildMemberId(ifaceEvent);
            if (!targets.Contains(ifaceEventId, StringComparer.Ordinal))
            {
                targets.Add(ifaceEventId);
                TryAddAssemblyHint(assemblyHints, ifaceEventId, DescribeDeclaringAssembly(ifaceEvent));
            }
        }
    }

    /// <summary>
    ///     Returns <see langword="true"/> when <paramref name="accessor"/> overrides a base-class
    ///     accessor: it is virtual and reuses its base slot (C# <c>override</c>).
    /// </summary>
    /// <param name="accessor">A property or event accessor, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for an overriding accessor.</returns>
    private static bool IsOverridingAccessor(MethodDefinition? accessor) =>
        accessor is { IsVirtual: true, IsNewSlot: false };

    /// <summary>
    ///     Walks the resolvable base-class chain of <paramref name="type"/>, nearest base first, and
    ///     returns the first member <paramref name="find"/> reports.
    /// </summary>
    /// <remarks>
    ///     Each base class is passed with the substitution that maps its generic parameters to the
    ///     type arguments it is reached through, expressed in <paramref name="type"/>'s own frame (see
    ///     <see cref="CreateSubstitution"/>): for <c>C : B&lt;string&gt;</c> and
    ///     <c>B&lt;T&gt; : A&lt;List&lt;T&gt;&gt;</c>, <c>A</c>'s parameter maps to
    ///     <c>List&lt;string&gt;</c>. The walk stops at the first base type that cannot be resolved
    ///     (its assembly was not supplied), and after <see cref="MaxBaseTypeDepth"/> levels.
    /// </remarks>
    /// <typeparam name="T">The kind of member looked for.</typeparam>
    /// <param name="type">The type whose base classes to search.</param>
    /// <param name="find">Returns the matching member of one base class, or <see langword="null"/>.</param>
    /// <returns>The nearest matching member, or <see langword="null"/>.</returns>
    private static T? FindInBaseChain<T>(TypeDefinition type, Func<TypeDefinition, Func<GenericParameter, string?>, T?> find)
        where T : class
    {
        var substitution = NoSubstitution;
        var baseRef = type.BaseType;
        for (var depth = 0; baseRef != null && depth < MaxBaseTypeDepth; depth++)
        {
            TypeDefinition? baseType;
            try
            {
                baseType = baseRef.Resolve();
            }
            catch (AssemblyResolutionException)
            {
                // Base type could not be resolved even with configured reference-path search
                // directories (e.g., an unrestored or genuinely missing dependency) — stop the walk
                return null;
            }

            if (baseType == null)
            {
                return null;
            }

            substitution = CreateSubstitution(baseRef, substitution);
            if (find(baseType, substitution) is { } match)
            {
                return match;
            }

            baseRef = baseType.BaseType;
        }

        return null;
    }

    /// <summary>
    ///     Resolves every interface <paramref name="type"/> implements — the interfaces it declares and,
    ///     transitively, the interfaces those interfaces inherit — each with the substitution that maps
    ///     the interface's generic parameters to the type arguments it is implemented with.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The interface graph is walked breadth first, so the declared interfaces come first, in
    ///         declaration order. An inherited interface's substitution is composed through the interfaces
    ///         it is reached by (see <see cref="CreateSubstitution"/>): for <c>C : IDerived&lt;string&gt;</c>
    ///         and <c>IDerived&lt;T&gt; : IBase&lt;T&gt;</c>, <c>IBase</c>'s parameter maps to
    ///         <c>System.String</c>. The C# compiler usually lists the inherited interfaces of a type
    ///         flattened in its own metadata as well; each constructed interface is visited once,
    ///         identified by its comparable name in <paramref name="type"/>'s frame (see
    ///         <see cref="GetComparableTypeName"/>), so the flattened and the inherited entry coincide.
    ///     </para>
    ///     <para>
    ///         An interface whose assembly cannot be loaded (even with the configured reference-path
    ///         search directories) is skipped together with the interfaces only it inherits.
    ///     </para>
    ///     <para>
    ///         Widened from <see langword="private"/> to <see langword="internal"/> so that unit tests can
    ///         verify the traversal on metadata that does not list the inherited interfaces flattened.
    ///     </para>
    /// </remarks>
    /// <param name="type">The implementing type.</param>
    /// <returns>The resolved interfaces with their substitutions, nearest first.</returns>
    internal static IEnumerable<(TypeDefinition Interface, Func<GenericParameter, string?> Substitution)> ResolveInterfaces(TypeDefinition type)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Queue<(TypeReference Reference, Func<GenericParameter, string?> Outer)>();
        EnqueueInterfaces(pending, type, NoSubstitution);
        while (pending.TryDequeue(out var entry))
        {
            // The constructed interface named in the implementing type's frame identifies it, so an
            // interface listed both directly and through a derived interface is visited once
            if (!visited.Add(GetComparableTypeName(entry.Reference, entry.Outer)))
            {
                continue;
            }

            TypeDefinition? ifaceType;
            try
            {
                ifaceType = entry.Reference.Resolve();
            }
            catch (AssemblyResolutionException)
            {
                // Interface could not be resolved — skip it defensively
                continue;
            }

            if (ifaceType == null)
            {
                continue;
            }

            var substitution = CreateSubstitution(entry.Reference, entry.Outer);
            yield return (ifaceType, substitution);
            EnqueueInterfaces(pending, ifaceType, substitution);
        }
    }

    /// <summary>
    ///     Queues the interfaces <paramref name="type"/> declares, each paired with the substitution of
    ///     the frame its reference is written in.
    /// </summary>
    /// <param name="pending">The queue of interface references still to visit.</param>
    /// <param name="type">The type or interface whose declared interfaces to queue.</param>
    /// <param name="outer">The substitution of <paramref name="type"/>'s generic parameters.</param>
    private static void EnqueueInterfaces(
        Queue<(TypeReference Reference, Func<GenericParameter, string?> Outer)> pending,
        TypeDefinition type,
        Func<GenericParameter, string?> outer)
    {
        foreach (var iface in type.Interfaces)
        {
            pending.Enqueue((iface.InterfaceType, outer));
        }
    }

    /// <summary>
    ///     Creates the substitution for the generic parameters of the type <paramref name="reference"/>
    ///     names: each parameter maps to the comparable name (see <see cref="GetComparableTypeName"/>)
    ///     of the matching type argument, itself rendered with <paramref name="outer"/>.
    /// </summary>
    /// <param name="reference">A base type or interface reference, constructed or not.</param>
    /// <param name="outer">The substitution of the frame the reference is written in.</param>
    /// <returns>The substitution; <see cref="NoSubstitution"/> for a non-generic reference.</returns>
    private static Func<GenericParameter, string?> CreateSubstitution(TypeReference reference, Func<GenericParameter, string?> outer)
    {
        if (reference is not GenericInstanceType instance)
        {
            return NoSubstitution;
        }

        var names = instance.GenericArguments.Select(argument => GetComparableTypeName(argument, outer)).ToList();
        return parameter => parameter.Type == GenericParameterType.Type && parameter.Position < names.Count
            ? names[parameter.Position]
            : null;
    }

    /// <summary>
    ///     Returns a name for <paramref name="type"/> that two member signatures share exactly when C#
    ///     treats the types as the same, after substituting the declaring type's generic parameters.
    /// </summary>
    /// <remarks>
    ///     Custom modifiers are dropped (an <c>in</c> parameter matches whether or not it carries
    ///     <c>modreq(InAttribute)</c>, as in <see cref="DotNetEmitter.GetSignatureTypeName"/>), a method's
    ///     own generic parameter is named by its position (<c>!!0</c>, so <c>M&lt;T&gt;(T)</c> matches
    ///     <c>M&lt;U&gt;(U)</c>), and a type's generic parameter is replaced by
    ///     <paramref name="substitution"/>'s name when it has one. Arrays, pointers, by-reference types,
    ///     and constructed generic types are rendered recursively; every other type is its
    ///     <see cref="TypeReference.FullName"/>. Pure and thread-safe.
    /// </remarks>
    /// <param name="type">The type to name.</param>
    /// <param name="substitution">The generic parameter substitution of the type's frame.</param>
    /// <returns>The comparable name.</returns>
    private static string GetComparableTypeName(TypeReference type, Func<GenericParameter, string?> substitution) => type switch
    {
        RequiredModifierType modifier => GetComparableTypeName(modifier.ElementType, substitution),
        OptionalModifierType modifier => GetComparableTypeName(modifier.ElementType, substitution),
        GenericParameter { Type: GenericParameterType.Method } parameter => "!!" + parameter.Position.ToString(CultureInfo.InvariantCulture),
        GenericParameter parameter => substitution(parameter) ?? parameter.Name,
        ByReferenceType reference => GetComparableTypeName(reference.ElementType, substitution) + "&",
        PointerType pointer => GetComparableTypeName(pointer.ElementType, substitution) + "*",
        ArrayType array => GetComparableTypeName(array.ElementType, substitution) + (array.Rank <= 1 ? "[]" : $"[{new string(',', array.Rank - 1)}]"),
        GenericInstanceType generic =>
            $"{generic.ElementType.FullName}<{string.Join(",", generic.GenericArguments.Select(argument => GetComparableTypeName(argument, substitution)))}>",
        _ => type.FullName,
    };

    /// <summary>
    ///     Determines whether two parameter lists have the same types, the first one's after
    ///     <paramref name="substitution"/> (see <see cref="GetComparableTypeName"/>).
    /// </summary>
    /// <param name="baseParameters">The parameters of the base or interface member.</param>
    /// <param name="parameters">The parameters of the overriding or implementing member.</param>
    /// <param name="substitution">The substitution of the base or interface member's frame.</param>
    /// <returns><see langword="true"/> when the counts and every type match.</returns>
    private static bool ParameterTypesMatch(
        IList<ParameterDefinition> baseParameters,
        IList<ParameterDefinition> parameters,
        Func<GenericParameter, string?> substitution) =>
        baseParameters.Count == parameters.Count &&
        baseParameters.Zip(parameters).All(pair => string.Equals(
            GetComparableTypeName(pair.First.ParameterType, substitution),
            GetComparableTypeName(pair.Second.ParameterType, NoSubstitution),
            StringComparison.Ordinal));

    /// <summary>
    ///     Finds a method in <paramref name="searchType"/> that matches <paramref name="method"/>
    ///     by name, generic arity, and parameter types. Returns <c>null</c> when no match is found.
    /// </summary>
    /// <remarks>
    ///     Parameter types are compared by <see cref="GetComparableTypeName"/>, with
    ///     <paramref name="substitution"/> applied to <paramref name="searchType"/>'s generic parameters,
    ///     so a member of a constructed base type or interface (<c>IComparer&lt;string&gt;.Compare(T, T)</c>)
    ///     matches its implementation (<c>Compare(string, string)</c>).
    /// </remarks>
    /// <param name="searchType">The type to search.</param>
    /// <param name="method">The method whose signature to match.</param>
    /// <param name="substitution">The substitution of <paramref name="searchType"/>'s generic parameters.</param>
    /// <param name="requireVirtual">When <see langword="true"/>, only a virtual method matches (an override target).</param>
    /// <returns>The matching <see cref="MethodDefinition"/>, or <c>null</c>.</returns>
    private static MethodDefinition? FindMatchingMethodDefinition(
        TypeDefinition searchType,
        MethodDefinition method,
        Func<GenericParameter, string?> substitution,
        bool requireVirtual)
    {
        return searchType.Methods.FirstOrDefault(m =>
            !m.IsSpecialName &&
            (!requireVirtual || m.IsVirtual) &&
            string.Equals(m.Name, method.Name, StringComparison.Ordinal) &&
            m.GenericParameters.Count == method.GenericParameters.Count &&
            ParameterTypesMatch(m.Parameters, method.Parameters, substitution));
    }

    /// <summary>
    ///     Builds an XML doc method identifier string from a <see cref="MethodReference"/>.
    /// </summary>
    /// <remarks>
    ///     Widened from <see langword="private"/> to <see langword="internal"/> so that
    ///     unit tests (same assembly, via <c>InternalsVisibleTo</c>) can directly verify the
    ///     generated ID matches <see cref="DotNetEmitter.BuildMemberId"/>'s own output for the
    ///     same method. This does not change the public API surface of
    ///     <see cref="DotNetGenerator"/>.
    /// </remarks>
    /// <param name="methodRef">The method reference to convert.</param>
    /// <returns>The XML doc member identifier (e.g. <c>M:Namespace.Type.Method(ParamType)</c>).</returns>
    internal static string BuildMethodIdFromReference(MethodReference methodRef)
    {
        var typeName = GetOpenTypeIdName(methodRef.DeclaringType);

        // XML doc format uses #ctor and #cctor for the instance and static constructors; IL
        // metadata uses .ctor and .cctor. The mapping is shared with DotNetEmitter.BuildMethodId
        var methodName = DotNetEmitter.GetXmlDocConstructorName(methodRef.Name) ?? methodRef.Name;

        // Mirrors DotNetEmitter.BuildMethodId's generic arity suffix: an explicit-override
        // target ID must match the overridden generic method's own ID exactly, or the
        // inheritdoc-chain lookup will silently fail to find it.
        var genericArity = methodRef.HasGenericParameters ? $"``{methodRef.GenericParameters.Count}" : string.Empty;

        if (!methodRef.HasParameters)
        {
            return $"M:{typeName}.{methodName}{genericArity}";
        }

        var paramList = string.Join(",", methodRef.Parameters.Select(p => DotNetEmitter.ToXmlDocTypeName(p.ParameterType)));

        // Conversion operators carry the ~TargetType suffix; the shared test keeps this ID in step
        // with DotNetEmitter.BuildMemberId, including the checked explicit conversion
        if (DotNetEmitter.IsConversionOperatorName(methodRef.Name))
        {
            return $"M:{typeName}.{methodName}{genericArity}({paramList})~{DotNetEmitter.ToXmlDocTypeName(methodRef.ReturnType)}";
        }

        return $"M:{typeName}.{methodName}{genericArity}({paramList})";
    }

    /// <summary>
    ///     Maps an accessor method reference (getter or setter) to its owning property's XML doc ID,
    ///     including an indexer's own parameter type list when present. Returns <c>null</c> when
    ///     the accessor name does not start with <paramref name="prefix"/>.
    /// </summary>
    /// <remarks>
    ///     A setter accessor's parameter list is the indexer's own index parameters followed by
    ///     the assigned <c>value</c> parameter; the trailing <c>value</c> parameter is excluded
    ///     since it is not part of the property's own XML doc ID.
    ///     Widened from <see langword="private"/> to <see langword="internal"/> so that unit tests
    ///     (same assembly, via <c>InternalsVisibleTo</c>) can directly verify the indexer
    ///     parameter-list handling for explicit accessor overrides, without depending on the full
    ///     generator pipeline. This does not change the public API surface of
    ///     <see cref="DotNetGenerator"/>.
    /// </remarks>
    /// <param name="accessorRef">The accessor method reference.</param>
    /// <param name="prefix">The accessor prefix to strip (<c>get_</c> or <c>set_</c>).</param>
    /// <returns>The property XML doc ID, or <c>null</c>.</returns>
    internal static string? MapAccessorReferenceToPropertyId(MethodReference accessorRef, string prefix)
    {
        if (!accessorRef.Name.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var propertyName = accessorRef.Name[prefix.Length..];
        var typeName = GetOpenTypeIdName(accessorRef.DeclaringType);

        var isSetter = string.Equals(prefix, "set_", StringComparison.Ordinal);
        var indexParameters = isSetter
            ? accessorRef.Parameters.Take(accessorRef.Parameters.Count - 1)
            : accessorRef.Parameters;

        if (!indexParameters.Any())
        {
            return $"P:{typeName}.{propertyName}";
        }

        var paramList = string.Join(",", indexParameters.Select(p => DotNetEmitter.ToXmlDocTypeName(p.ParameterType)));
        return $"P:{typeName}.{propertyName}({paramList})";
    }

    /// <summary>
    ///     Maps an accessor method reference (add or remove) to its owning event's XML doc ID.
    ///     Returns <c>null</c> when the accessor name does not start with <paramref name="prefix"/>.
    /// </summary>
    /// <param name="accessorRef">The accessor method reference.</param>
    /// <param name="prefix">The accessor prefix to strip (<c>add_</c> or <c>remove_</c>).</param>
    /// <returns>The event XML doc ID, or <c>null</c>.</returns>
    /// <remarks>
    ///     <see langword="internal"/> (rather than <see langword="private"/>) so unit tests can verify the
    ///     ID of an explicit implementation of a closed generic interface event directly.
    /// </remarks>
    internal static string? MapAccessorReferenceToEventId(MethodReference accessorRef, string prefix)
    {
        if (!accessorRef.Name.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var eventName = accessorRef.Name[prefix.Length..];
        var typeName = GetOpenTypeIdName(accessorRef.DeclaringType);
        return $"E:{typeName}.{eventName}";
    }

    /// <summary>
    ///     Returns the type-name part of a member ID for the type that declares an overridden or
    ///     implemented member, as the compiler writes it for the member's own ID.
    /// </summary>
    /// <remarks>
    ///     The override reference of an explicit implementation of a closed generic interface
    ///     (<c>IGenericSource&lt;int&gt;.GetItem</c>) is declared on the constructed interface
    ///     (<c>IGenericSource`1&lt;System.Int32&gt;</c>), but the interface member's own ID names the
    ///     open type (<c>M:Ns.IGenericSource`1.GetItem</c>); its parameters already refer to the type's
    ///     parameters positionally. Using the open type makes the inheritance target match that ID.
    /// </remarks>
    /// <param name="declaringType">The declaring type of the override reference.</param>
    /// <returns>The open type's full name with nested-type separators written as <c>.</c>.</returns>
    private static string GetOpenTypeIdName(TypeReference declaringType) =>
        ((declaringType as GenericInstanceType)?.ElementType ?? declaringType).FullName.Replace('/', '.');

    /// <summary>
    ///     Compiles a list of <c>*</c>-wildcard exclude patterns into anchored, case-sensitive
    ///     regular expressions suitable for matching full namespace and type names.
    /// </summary>
    /// <param name="patterns">The wildcard patterns to compile. May be <see langword="null"/> or empty, and
    /// may contain <see langword="null"/> or whitespace-only entries, which are ignored.</param>
    /// <returns>The compiled regular expressions, in the same order as the non-empty entries of <paramref name="patterns"/>.</returns>
    /// <remarks>
    ///     Widened from <see langword="private"/> to <see langword="internal"/> so that
    ///     <see cref="DocumentationCoverageChecker"/> (same assembly) can reuse the same
    ///     exclude-pattern compilation logic instead of duplicating it. This does not change
    ///     the public API surface of <see cref="DotNetGenerator"/>.
    /// </remarks>
    internal static List<Regex> CompileExcludePatterns(IReadOnlyList<string>? patterns) =>
        (patterns ?? [])
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim())
            .Select(p => "^" + string.Join(".*", p.Split('*').Select(Regex.Escape)) + "$")
            .Select(p => new Regex(p, RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
            .ToList();

    /// <summary>
    ///     Determines whether a type should be excluded from documentation because its full
    ///     namespace-qualified name or its containing namespace matches one of the compiled
    ///     exclude patterns.
    /// </summary>
    /// <param name="type">The candidate type.</param>
    /// <param name="excludePatterns">The compiled exclude patterns (from <see cref="CompileExcludePatterns"/>).</param>
    /// <returns><see langword="true"/> if the type should be excluded; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    ///     Widened from <see langword="private"/> to <see langword="internal"/> so that
    ///     <see cref="DocumentationCoverageChecker"/> (same assembly) can reuse the same
    ///     exclude-pattern matching logic instead of duplicating it. This does not change
    ///     the public API surface of <see cref="DotNetGenerator"/>.
    /// </remarks>
    internal static bool IsExcluded(TypeDefinition type, IReadOnlyList<Regex> excludePatterns)
    {
        if (excludePatterns.Count == 0)
        {
            return false;
        }

        var fullName = type.FullName.Replace('/', '.');
        var ns = type.Namespace;
        return excludePatterns.Any(p => p.IsMatch(fullName) || p.IsMatch(ns));
    }

    /// <summary>
    ///     Builds the global member-to-page index and emitted-type-id set consulted when
    ///     resolving <c>&lt;see cref&gt;</c>/<c>&lt;seealso cref&gt;</c> references to real
    ///     Markdown links, by walking every visible top-level type plus its visible nested types,
    ///     transitively.
    /// </summary>
    /// <remarks>
    ///     Must be called after <paramref name="emitter"/> has been constructed: it relies on the
    ///     emitter's own visibility rules (<see cref="DotNetEmitter.ShouldIncludeMember"/>,
    ///     <see cref="DotNetEmitter.GetVisibleNestedTypes"/>) so that visibility logic is never
    ///     duplicated. Only meaningful for gradual-disclosure output — single-file mode never
    ///     consults either result — but is computed unconditionally in <see cref="Parse"/> since
    ///     the output format is not known until <see cref="IApiEmitter.Emit"/> is called.
    /// </remarks>
    /// <param name="emitter">The emitter whose visibility rules govern inclusion.</param>
    /// <param name="byNamespace">Visible top-level types grouped by namespace name.</param>
    /// <param name="rootNamespaces">Root namespaces identified during parse.</param>
    /// <returns>
    ///     The computed member-to-page index (see <see cref="DotNetAstModel.MemberPageIndex"/>)
    ///     and emitted-type-id set (see <see cref="DotNetAstModel.EmittedTypeIds"/>).
    /// </returns>
    private static (IReadOnlyDictionary<string, string> MemberPageIndex, IReadOnlySet<string> EmittedTypeIds) BuildCrefLinkIndices(
        DotNetEmitter emitter,
        IReadOnlyDictionary<string, IReadOnlyList<TypeDefinition>> byNamespace,
        IReadOnlyList<string> rootNamespaces)
    {
        var memberPageIndex = new Dictionary<string, string>(StringComparer.Ordinal);
        var emittedTypeIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (namespaceName, types) in byNamespace)
        {
            var namespaceFolderPath = DotNetEmitter.GetNamespaceFolderPath(namespaceName, rootNamespaces);
            foreach (var type in types)
            {
                CollectTypeCrefLinkIndex(emitter, type, namespaceFolderPath, memberPageIndex, emittedTypeIds);
            }
        }

        return (memberPageIndex, emittedTypeIds);
    }

    /// <summary>
    ///     Recursively indexes <paramref name="type"/> and all of its visible nested types for
    ///     <see cref="BuildCrefLinkIndices"/>, mirroring the folder-path recursion
    ///     <c>DotNetEmitterGradualDisclosure.WriteNestedTypesSection</c> uses when actually writing
    ///     nested-type pages.
    /// </summary>
    /// <param name="emitter">The emitter whose visibility rules govern inclusion.</param>
    /// <param name="type">The type to index (top-level or nested).</param>
    /// <param name="namespaceFolderPath">
    ///     The folder path for <paramref name="type"/>'s own page (its containing namespace's
    ///     folder for a top-level type, or its containing type's folder for a nested type).
    /// </param>
    /// <param name="memberPageIndex">Accumulator for member XML-doc-ID to page-key entries.</param>
    /// <param name="emittedTypeIds">Accumulator for emitted type XML-doc-ID values.</param>
    private static void CollectTypeCrefLinkIndex(
        DotNetEmitter emitter,
        TypeDefinition type,
        string namespaceFolderPath,
        Dictionary<string, string> memberPageIndex,
        HashSet<string> emittedTypeIds)
    {
        emittedTypeIds.Add(DotNetEmitter.BuildTypeId(type));

        foreach (var (memberId, pageKey) in DotNetEmitterGradualDisclosure.BuildMemberPageIndex(
                     type, namespaceFolderPath, emitter.ShouldIncludeMember))
        {
            memberPageIndex[memberId] = pageKey;
        }

        var nestedFolderPath = $"{namespaceFolderPath}/{DotNetEmitter.GetTypeFileName(type)}";
        foreach (var nested in emitter.GetVisibleNestedTypes(type))
        {
            CollectTypeCrefLinkIndex(emitter, nested, nestedFolderPath, memberPageIndex, emittedTypeIds);
        }
    }
}

/// <summary>Specifies which members are included in the generated API documentation.</summary>
public enum ApiVisibility
{
    /// <summary>Include only public members.</summary>
    Public,

    /// <summary>Include public and protected members.</summary>
    PublicAndProtected,

    /// <summary>Include all members regardless of access modifier.</summary>
    All,
}

/// <summary>Configuration options for <see cref="DotNetGenerator"/>.</summary>
public sealed class DotNetGeneratorOptions
{
    /// <summary>Gets or sets the path to the .NET assembly to document.</summary>
    public string AssemblyPath { get; set; } = string.Empty;

    /// <summary>
    ///     Gets or sets the path to the XML documentation file produced alongside the assembly.
    ///     <see cref="DotNetGenerator"/> throws <see cref="FileNotFoundException"/> if this file does not exist.
    /// </summary>
    public string XmlDocPath { get; set; } = string.Empty;

    /// <summary>
    ///     Gets or sets which members are visible in the generated output. Defaults to
    ///     <see cref="ApiVisibility.PublicAndProtected"/> so that protected members, which form part of the
    ///     inheritance API surface of unsealed public types, are documented by default.
    /// </summary>
    public ApiVisibility Visibility { get; set; } = ApiVisibility.PublicAndProtected;

    /// <summary>Gets or sets a value indicating whether obsolete members are included. Defaults to <c>false</c>.</summary>
    public bool IncludeObsolete { get; set; }

    /// <summary>
    ///     Gets or sets the wildcard patterns identifying namespaces and types to exclude from
    ///     the generated documentation. Defaults to an empty list (nothing excluded).
    /// </summary>
    /// <remarks>
    ///     Each pattern may contain <c>*</c> as a wildcard matching any sequence of characters
    ///     (including none). A pattern matches a type if it matches either the type's full
    ///     namespace-qualified name (e.g. <c>Antlr4.Runtime.ParserRuleContext</c>) or its
    ///     containing namespace (e.g. <c>Antlr4.Runtime</c>). Matching is case-sensitive and
    ///     ordinal, consistent with the rest of this class. A namespace whose every type is
    ///     excluded (whether by this option or by the visibility/obsolete filters above) does
    ///     not appear in any generated index or page, because <c>byNamespace</c>/<c>allNamespaces</c>
    ///     are derived from the same filtered type set.
    /// </remarks>
    public IReadOnlyList<string> ExcludePatterns { get; set; } = [];

    /// <summary>
    ///     Gets or sets the visibility tier at which XML doc <c>&lt;summary&gt;</c> coverage is
    ///     enforced, or <see langword="null"/> to disable enforcement entirely. Defaults to
    ///     <see langword="null"/> (disabled).
    /// </summary>
    /// <remarks>
    ///     This is a completely independent option from <see cref="Visibility"/> (which controls
    ///     Markdown emission). A project may, for example, emit only <see cref="ApiVisibility.Public"/>
    ///     documentation while enforcing <see cref="ApiVisibility.PublicAndProtected"/> documentation
    ///     coverage, or vice versa. Use <see cref="DotNetGenerator.CheckDocumentationCoverage"/> to
    ///     run the check once this option is set.
    /// </remarks>
    public ApiVisibility? EnforceDocsVisibility { get; set; }

    /// <summary>
    ///     Gets or sets the paths to referenced assembly DLLs used to resolve cross-assembly
    ///     <c>&lt;inheritdoc /&gt;</c> targets. Defaults to an empty list (no cross-assembly
    ///     resolution).
    /// </summary>
    /// <remarks>
    ///     Each entry serves two purposes: (1) its containing directory is added as a Mono.Cecil
    ///     assembly-resolution search directory so that base types/interfaces defined in the
    ///     referenced assembly (e.g. a NuGet package dependency) can be resolved while building the
    ///     inheritance chain, and (2) its own sibling (or <c>ref/</c>/<c>lib/</c>-swapped) XML
    ///     documentation file is consulted, via <see cref="ExternalXmlDocResolver"/>, when a bare or
    ///     <c>cref</c>-targeted <c>&lt;inheritdoc /&gt;</c> element cannot be resolved from the
    ///     assembly currently being documented. Leaving this empty preserves prior behavior exactly:
    ///     <c>&lt;inheritdoc /&gt;</c> elements targeting external assemblies remain unresolved and
    ///     the corresponding documentation content is simply absent, with no error.
    /// </remarks>
    public IReadOnlyList<string> ReferencePaths { get; set; } = [];

    /// <summary>
    ///     Gets or sets the mapping from referenced assembly name to the location of that assembly's
    ///     generated ApiMark documentation. Defaults to empty (no external links).
    /// </summary>
    /// <remarks>
    ///     Keys are assembly simple names (case-insensitive). Values are either a path relative to this
    ///     documentation's root (for example <c>../OtherLib/api</c>) or an absolute <c>http(s)</c> base URL.
    ///     Types from a mapped assembly are rendered as links in gradual-disclosure output instead of
    ///     appearing in the External Types table. The mapped assembly's DLL must be found in
    ///     <see cref="ReferencePaths"/> so its root namespaces can be computed; when it cannot be found
    ///     the mapping is ignored with a warning and the table fallback is used. Values that are neither
    ///     a relative path nor an <c>http(s)</c> URL (for example <c>javascript:</c>) are rejected with a
    ///     warning. Links are not verified to exist. Single-file output never emits links.
    ///     Callers that serialize the mapping into a single delimited string (such as the MSBuild
    ///     <c>ApiMarkExternalLinks</c> property) cannot represent a <c>;</c> inside a path or URL,
    ///     because <c>;</c> separates entries there.
    /// </remarks>
    public IReadOnlyDictionary<string, string> ExternalLinks { get; set; } = new Dictionary<string, string>();

    /// <summary>
    ///     Gets or sets an optional description for the library, emitted as an introductory
    ///     paragraph in <c>api.md</c>. When set, this takes precedence over the assembly's
    ///     compiled <see cref="System.Reflection.AssemblyDescriptionAttribute"/>, which is used
    ///     as a fallback only when this option is <see langword="null"/>, empty, or consists
    ///     only of whitespace. Defaults to <see langword="null"/> (no override — fall back to
    ///     the assembly attribute).
    /// </summary>
    public string? LibraryDescription { get; set; }

    /// <summary>
    ///     Gets or sets the namespace overview texts read from Markdown files, keyed by namespace name
    ///     (for example <c>Foo.Bar</c>). Defaults to empty (no namespace files).
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Each value is a Markdown document written on the namespace's page in place of the text a
    ///         <c>NamespaceDoc</c> class would give, with its headings below the page heading (see
    ///         <see cref="MarkdownFragment"/>); its first prose paragraph is the namespace's description
    ///         in the index tables. A file and a <c>NamespaceDoc</c> class are two equal ways to write the
    ///         same text, so a namespace documented by both is an error. A namespace with no page (not in
    ///         the documented API) gets warning <c>APIMARK002</c> and its text is ignored. A blank value
    ///         counts as no text. Keys are compared ordinally.
    ///     </para>
    /// </remarks>
    public IReadOnlyDictionary<string, string> NamespaceDocs { get; set; } = new Dictionary<string, string>();
}
