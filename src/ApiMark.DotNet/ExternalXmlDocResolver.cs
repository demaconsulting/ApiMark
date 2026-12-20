using System.Xml.Linq;
using ApiMark.Core;

namespace ApiMark.DotNet;

/// <summary>
///     Locates and lazily parses the XML documentation files of externally referenced assemblies
///     (e.g. NuGet package dependencies) so that <c>&lt;inheritdoc /&gt;</c> elements can resolve
///     against base types/members defined outside the assembly currently being documented.
/// </summary>
/// <remarks>
///     For each configured reference assembly path, the corresponding XML documentation file is
///     located using the standard convention of a sibling file with the same name and a
///     <c>.xml</c> extension. When that sibling file does not exist, a <c>ref/</c>&#8596;<c>lib/</c>
///     folder-segment swap is attempted, because some NuGet packages ship compile-time reference
///     assemblies under a <c>ref/</c> folder while their XML documentation is published only
///     alongside the runtime assembly under the corresponding <c>lib/</c> folder (or vice versa).
///     This mirrors the well-known fallback behavior of the community <c>SauceControl.InheritDoc</c>
///     tool, reimplemented natively here without taking a dependency on that package.
///     <para>
///     Each reference assembly's XML documentation file is parsed at most once, the first time any
///     of its members is requested — reference assembly lists can be large (e.g. hundreds of
///     transitive NuGet dependencies) and most of their documentation is never needed, so eagerly
///     parsing every configured path up front would waste time and memory. Both per-file parse
///     results (including "no doc file found" / "failed to parse") and lookup results keyed by a
///     composite of the caller-supplied declaring-assembly hint (or the empty string when none
///     was supplied) and the member ID (including misses) are cached for the lifetime of this
///     instance, so repeated lookups — successful or not — never re-touch disk.
///     </para>
///     <para>
///     Known limitation: the <c>ref/</c>&#8596;<c>lib/</c> swap only handles a single matching path
///     segment named exactly <c>ref</c> or <c>lib</c> — specifically, the one nearest the assembly
///     file (searched from the end of the path backwards, so an unrelated earlier segment that
///     happens to share the name is never matched instead); it does not attempt to reconcile
///     differing target-framework sub-folders (e.g. <c>ref/net8.0/</c> vs <c>lib/netstandard2.0/</c>)
///     beyond that single segment swap, and it does not search arbitrary additional locations. A
///     NuGet package that ships its XML documentation in neither the sibling location nor the
///     swapped <c>ref/</c>/<c>lib/</c> location will simply not have its external members resolved.
///     </para>
///     Instances are not safe for concurrent use from multiple threads because both caches are
///     backed by plain, non-thread-safe dictionaries; ApiMark's generation pipeline only ever
///     accesses a single instance from a single thread.
/// </remarks>
public sealed class ExternalXmlDocResolver
{
    /// <summary>The configured reference assembly paths, searched in order for each lookup.</summary>
    private readonly IReadOnlyList<string> _referenceAssemblyPaths;

    /// <summary>
    ///     Reference assembly paths grouped by their simple file name (no extension, compared
    ///     case-insensitively), precomputed once in the constructor so that a declaring-assembly
    ///     hint can be resolved to its candidate path(s) in O(1) instead of scanning
    ///     <see cref="_referenceAssemblyPaths"/> on every <see cref="TryGetMember(string, string?)"/>
    ///     call. A list is kept per name (rather than a single path) because two configured
    ///     reference paths can share the same simple file name (e.g. the same assembly resolved
    ///     from two different target-framework sub-folders); every path sharing the hinted name is
    ///     probed, in configured order, before falling back to the full scan.
    /// </summary>
    private readonly Dictionary<string, List<string>> _referencePathsByAssemblyName = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Cache of parsed member indexes keyed by reference assembly path. A <c>null</c> value
    ///     means "no XML documentation file could be found or parsed for this reference assembly
    ///     path", cached so repeated misses do not re-probe the file system.
    /// </summary>
    private readonly Dictionary<string, Dictionary<string, XElement>?> _docsByReferencePath = new(PathHelpers.Comparer);

    /// <summary>
    ///     Cache of resolved member elements keyed by a composite of the declaring-assembly hint and
    ///     loaded declaring-assembly path supplied to <see cref="TryGetMember(string, string?, string?)"/>
    ///     (each the empty string when none was supplied) and the member ID, spanning all configured
    ///     reference assembly paths. A
    ///     <c>null</c> value means "not found in any configured reference assembly's XML
    ///     documentation", cached so repeated misses do not re-scan every path.
    /// </summary>
    /// <remarks>
    ///     XML documentation member IDs do not carry assembly identity, so in the extremely rare
    ///     case where two unrelated configured assemblies both declare a member with an identical
    ///     ID, two calls for that same member ID but different (correct) hints must not share a
    ///     cache entry — otherwise the result resolved for the first hint would be incorrectly
    ///     served to the second. Including the hint in the cache key keeps such calls independent.
    /// </remarks>
    private readonly Dictionary<(string Hint, string Path, string MemberId), XElement?> _memberCache = new();

    /// <summary>
    ///     Directory listings shared by every <see cref="PathHelpers.NormalizeCase"/> call that
    ///     normalizes a loaded declaring-assembly path (see
    ///     <see cref="TryGetMember(string, string?, string?)"/>), so the same folder is listed once
    ///     for this instance.
    /// </summary>
    private readonly Dictionary<string, string[]> _directoryEntryCache = new(PathHelpers.Comparer);

    /// <summary>Initializes a new instance of <see cref="ExternalXmlDocResolver"/>.</summary>
    /// <param name="referenceAssemblyPaths">
    ///     Paths to referenced assembly DLLs (e.g. NuGet package assemblies) whose sibling XML
    ///     documentation files should be searched, in order, for <c>&lt;inheritdoc /&gt;</c>
    ///     resolution targets not found in the assembly currently being documented.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="referenceAssemblyPaths"/> is <c>null</c>.</exception>
    public ExternalXmlDocResolver(IReadOnlyList<string> referenceAssemblyPaths)
    {
        ArgumentNullException.ThrowIfNull(referenceAssemblyPaths);

        // Snapshot the input rather than holding a reference to the caller's list: if the caller
        // later mutates the same mutable list instance (e.g. adds a path), this resolver must not
        // silently observe the change, because doing so would leave already-cached "not found"
        // member lookups (see _memberCache) stale — they would never be re-searched against the
        // newly added path.
        //
        // Each path is also normalized with Path.GetFullPath (matching the convention used by
        // DotNetGenerator.ResolveReferenceSearchDirectory) and then with
        // PathHelpers.NormalizeCase, so that two different string forms of the same
        // underlying file — e.g. a relative path vs. its absolute form, paths that differ only in
        // directory-separator style, or paths that differ only in case on a case-insensitive file
        // system — all collapse to the same _docsByReferencePath cache key, preserving the "parsed
        // at most once" guarantee documented on this class. This is deliberately not an
        // operating-system-based guess (see PathHelpers.Comparer's remarks): resolving the
        // actual on-disk casing and then comparing case-sensitively is correct regardless of
        // whether the current platform or file system happens to be case-sensitive. A genuinely
        // malformed path is allowed to throw here, same as DotNetGenerator's equivalent
        // normalization.
        // Blank (null/empty/whitespace-only) entries are filtered out before normalization,
        // because Path.GetFullPath("") resolves to the current working directory — silently
        // turning a blank entry into a bogus, legitimate-looking reference search path that could
        // spuriously match an unrelated XML doc file sitting in the process's CWD.
        //
        // A single directoryEntryCache dictionary, scoped to this constructor call, is shared
        // across every NormalizeCase call below. Reference assembly paths commonly share common
        // ancestor directories (e.g. many NuGet package assemblies live under the same package
        // cache root), so without this cache, every configured path would independently
        // re-enumerate those same shared directories. Scoping the cache to a single constructor
        // call (rather than a static/process-wide cache) means results can never become stale
        // across independent ExternalXmlDocResolver instances created at different times.
        var directoryEntryCache = new Dictionary<string, string[]>(PathHelpers.Comparer);
        _referenceAssemblyPaths = referenceAssemblyPaths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => PathHelpers.NormalizeCase(Path.GetFullPath(path), directoryEntryCache))
            .ToArray();

        // Precompute the assembly-simple-name -> path(s) lookup used by the declaring-assembly
        // hint fast path below, so a hinted lookup never needs to scan _referenceAssemblyPaths.
        foreach (var path in _referenceAssemblyPaths)
        {
            var name = Path.GetFileNameWithoutExtension(path);
            if (!_referencePathsByAssemblyName.TryGetValue(name, out var paths))
            {
                paths = [];
                _referencePathsByAssemblyName[name] = paths;
            }

            paths.Add(path);
        }
    }

    /// <summary>
    ///     Attempts to resolve <paramref name="memberId"/> against the XML documentation files of
    ///     the configured reference assembly paths.
    /// </summary>
    /// <remarks>
    ///     Reference assembly paths are searched in the order supplied to the constructor; the
    ///     first path whose XML documentation file contains <paramref name="memberId"/> wins.
    ///     Results (including misses) are cached, so repeated calls with the same
    ///     <paramref name="memberId"/> never re-parse or re-search. Equivalent to calling
    ///     <see cref="TryGetMember(string, string?)"/> with no declaring-assembly hint.
    /// </remarks>
    /// <param name="memberId">The XML doc member identifier (e.g. <c>T:MyNamespace.MyClass</c>) to resolve.</param>
    /// <returns>The matching <c>&lt;member&gt;</c> element, or <c>null</c> when not found in any configured reference assembly.</returns>
    public XElement? TryGetMember(string memberId) => TryGetMember(memberId, declaringAssemblyHint: null);

    /// <summary>
    ///     Attempts to resolve <paramref name="memberId"/> against the XML documentation files of
    ///     the configured reference assembly paths, using <paramref name="declaringAssemblyHint"/>
    ///     (when supplied) to probe the single reference path expected to declare it before
    ///     falling back to a full search.
    /// </summary>
    /// <remarks>
    ///     With MSBuild's auto-harvested <c>ReferencePaths</c> default, the configured reference
    ///     assembly list can contain every resolved dependency of a project — often hundreds of
    ///     transitive NuGet packages, the vast majority of which are unrelated to any given
    ///     <c>&lt;inheritdoc /&gt;</c> target. Searching every configured path in order (as the
    ///     parameterless <see cref="TryGetMember(string)"/> overload always does) means a single
    ///     miss forces every one of those XML documentation files to be located and parsed, even
    ///     though at most one of them could ever actually contain the target.
    ///     <para>
    ///     When <paramref name="declaringAssemblyHint"/> names an assembly whose simple file name
    ///     (i.e. <see cref="Path.GetFileNameWithoutExtension(string)"/> of one or more configured
    ///     reference paths, compared case-insensitively since assembly file names are conventionally
    ///     stable but not guaranteed to match a strong name's casing exactly) matches one or more
    ///     configured reference paths — resolved via <see cref="_referencePathsByAssemblyName"/>,
    ///     precomputed once in the constructor for O(1) lookup — those path(s) are tried first, in
    ///     configured order. If the member is found in any of them, no other reference path is
    ///     ever touched — this is the common case, since the hint (built from Mono.Cecil metadata
    ///     in <c>DotNetGenerator.BuildInheritanceChain</c>) identifies the actual assembly that
    ///     declares the candidate member.
    ///     </para>
    ///     <para>
    ///     If the hint is absent, does not match any configured reference path, or the member is
    ///     not found there (for example because the hinted assembly does not ship its documentation
    ///     in either the sibling or the <c>ref/</c>&#8596;<c>lib/</c>-swapped location — see
    ///     <see cref="ResolveXmlDocPath"/> — or the hint is stale), resolution falls back to the
    ///     same full, in-order search across every configured reference path as before, so a wrong
    ///     or missing hint never causes a real match to be missed.
    ///     </para>
    ///     Results (including misses) are cached per (hint, <paramref name="memberId"/>) pair —
    ///     not per <paramref name="memberId"/> alone — so that in the extremely rare case where
    ///     two unrelated configured assemblies declare a member with an identical XML doc ID (IDs
    ///     do not carry assembly identity), a lookup for one hint can never be served the other
    ///     hint's cached result. See <see cref="_memberCache"/>.
    /// </remarks>
    /// <param name="memberId">The XML doc member identifier (e.g. <c>T:MyNamespace.MyClass</c>) to resolve.</param>
    /// <param name="declaringAssemblyHint">
    ///     The simple name (no extension) of the assembly expected to declare
    ///     <paramref name="memberId"/>, or <c>null</c>/empty when unknown.
    /// </param>
    /// <returns>The matching <c>&lt;member&gt;</c> element, or <c>null</c> when not found in any configured reference assembly.</returns>
    public XElement? TryGetMember(string memberId, string? declaringAssemblyHint) =>
        TryGetMember(memberId, declaringAssemblyHint, declaringAssemblyPath: null);

    /// <summary>
    ///     Attempts to resolve <paramref name="memberId"/> like <see cref="TryGetMember(string, string?)"/>,
    ///     additionally probing the XML documentation beside the declaring assembly file that was
    ///     actually loaded, <paramref name="declaringAssemblyPath"/>, before the full search.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The base types and interfaces of the documented assembly are loaded from the folders of
    ///         the configured reference paths, so a declaring assembly can be one that is not itself
    ///         configured: with <c>--reference-paths .../ref/net10.0/System.Runtime.dll</c>,
    ///         <c>INotifyPropertyChanged</c> is loaded from <c>System.ObjectModel.dll</c> in the same
    ///         folder. Its documentation (<c>System.ObjectModel.xml</c>) is found here, by the same
    ///         sibling-then-<c>ref/</c>&#8596;<c>lib/</c> rule (see <see cref="ResolveXmlDocPath"/>) as
    ///         for a configured path, and parsed at most once like any configured path.
    ///     </para>
    ///     <para>
    ///         The order is: the hinted configured paths, then the loaded file, then every configured
    ///         path in order. Results are cached per (hint, path, <paramref name="memberId"/>).
    ///     </para>
    /// </remarks>
    /// <param name="memberId">The XML doc member identifier to resolve.</param>
    /// <param name="declaringAssemblyHint">
    ///     The simple name (no extension) of the assembly expected to declare
    ///     <paramref name="memberId"/>, or <c>null</c>/empty when unknown.
    /// </param>
    /// <param name="declaringAssemblyPath">
    ///     The path of the assembly file the declaring type was loaded from, or <c>null</c>/empty when
    ///     unknown.
    /// </param>
    /// <returns>The matching <c>&lt;member&gt;</c> element, or <c>null</c> when not found.</returns>
    public XElement? TryGetMember(string memberId, string? declaringAssemblyHint, string? declaringAssemblyPath)
    {
        var cacheKey = (Hint: declaringAssemblyHint ?? string.Empty, Path: declaringAssemblyPath ?? string.Empty, MemberId: memberId);
        if (_memberCache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        XElement? result = null;

        // Try the hinted reference path(s) first, when a hint is supplied and matches one or
        // more configured paths (precomputed in the constructor) — this is the fast path that
        // avoids probing the entire auto-harvested dependency set for the common case where the
        // declaring assembly is already known.
        if (!string.IsNullOrEmpty(declaringAssemblyHint)
            && _referencePathsByAssemblyName.TryGetValue(declaringAssemblyHint, out var hintedPaths))
        {
            result = FindMember(hintedPaths, memberId);
        }

        // Then the documentation beside the assembly file actually loaded, which need not be a
        // configured path (another assembly in a configured path's folder)
        if (result == null && !string.IsNullOrWhiteSpace(declaringAssemblyPath))
        {
            var loadedPath = PathHelpers.NormalizeCase(Path.GetFullPath(declaringAssemblyPath), _directoryEntryCache);
            result = FindMember([loadedPath], memberId);
        }

        // Fall back to searching every configured reference path in order — either no usable
        // hint was supplied, or the hinted path did not actually contain the member.
        result ??= FindMember(_referenceAssemblyPaths, memberId);

        _memberCache[cacheKey] = result;
        return result;
    }

    /// <summary>
    ///     Searches the given reference assemblies, in order, for a member.
    /// </summary>
    /// <param name="paths">The reference assembly paths to search.</param>
    /// <param name="memberId">The XML doc member identifier to find.</param>
    /// <returns>The first matching element, or <c>null</c> when none of the paths contains it.</returns>
    private XElement? FindMember(IEnumerable<string> paths, string memberId)
    {
        foreach (var members in paths.Select(GetOrLoadMembers))
        {
            if (members != null && members.TryGetValue(memberId, out var member))
            {
                return member;
            }
        }

        return null;
    }

    /// <summary>
    ///     Returns the cached member index for <paramref name="referenceAssemblyPath"/>, parsing
    ///     and caching it on first access.
    /// </summary>
    /// <param name="referenceAssemblyPath">Path to the reference assembly DLL.</param>
    /// <returns>
    ///     A dictionary of member elements keyed by member ID, or <c>null</c> when no XML
    ///     documentation file could be located or parsed for this reference assembly.
    /// </returns>
    private Dictionary<string, XElement>? GetOrLoadMembers(string referenceAssemblyPath)
    {
        if (_docsByReferencePath.TryGetValue(referenceAssemblyPath, out var cached))
        {
            return cached;
        }

        var members = LoadMembers(referenceAssemblyPath);
        _docsByReferencePath[referenceAssemblyPath] = members;
        return members;
    }

    /// <summary>
    ///     Locates and parses the XML documentation file for <paramref name="referenceAssemblyPath"/>.
    /// </summary>
    /// <param name="referenceAssemblyPath">Path to the reference assembly DLL.</param>
    /// <returns>
    ///     A dictionary of member elements keyed by member ID, or <c>null</c> when no XML
    ///     documentation file could be located, or it could not be parsed.
    /// </returns>
    private static Dictionary<string, XElement>? LoadMembers(string referenceAssemblyPath)
    {
        var xmlDocPath = ResolveXmlDocPath(referenceAssemblyPath);
        if (xmlDocPath == null)
        {
            return null;
        }

        try
        {
            // Index member elements keyed by their 'name' attribute, using the same
            // first-wins duplicate handling as XmlDocReader's own constructor so that a
            // malformed external XML doc file with repeated name attributes does not throw.
            // Whitespace is preserved, as XmlDocReader does, so the space between two inline
            // elements of inherited documentation is kept.
            var doc = XDocument.Load(xmlDocPath, LoadOptions.PreserveWhitespace);
            return doc.Descendants("member")
                .Where(m => m.Attribute("name") != null)
                .GroupBy(m => m.Attribute("name")!.Value)
                .ToDictionary(g => g.Key, g => g.First());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            // An unreadable or corrupt external XML doc file must not fail the whole
            // generation run — degrade to "no external documentation available" instead.
            return null;
        }
    }

    /// <summary>
    ///     Determines the path to the XML documentation file for a reference assembly, trying the
    ///     conventional sibling <c>.xml</c> file first, then a <c>ref/</c>&#8596;<c>lib/</c>
    ///     folder-segment swap fallback.
    /// </summary>
    /// <param name="referenceAssemblyPath">Path to the reference assembly DLL.</param>
    /// <returns>The path to an existing XML documentation file, or <c>null</c> if none was found.</returns>
    private static string? ResolveXmlDocPath(string referenceAssemblyPath)
    {
        var siblingPath = Path.ChangeExtension(referenceAssemblyPath, ".xml");
        if (File.Exists(siblingPath))
        {
            return siblingPath;
        }

        var swappedPath = SwapRefLibSegment(referenceAssemblyPath);
        if (swappedPath != null)
        {
            var swappedXmlPath = Path.ChangeExtension(swappedPath, ".xml");
            if (File.Exists(swappedXmlPath))
            {
                return swappedXmlPath;
            }
        }

        return null;
    }

    /// <summary>
    ///     Swaps the LAST path segment named exactly <c>ref</c> or <c>lib</c> for the other,
    ///     mimicking the folder layout convention used by many NuGet packages where compile-time
    ///     reference assemblies live under <c>ref/</c> and runtime assemblies (often bundled with
    ///     the actual XML documentation) live under <c>lib/</c>, or vice versa.
    /// </summary>
    /// <remarks>
    ///     Scans from the end of the path (nearest the assembly file) backwards so that an
    ///     unrelated, earlier path segment that happens to be named <c>ref</c> or <c>lib</c> (for
    ///     example a user or drive folder such as <c>/home/lib/.nuget/packages/Pkg/ref/net8.0</c>)
    ///     is never matched in preference to the actual NuGet package-layout segment, which is
    ///     always the one closest to the assembly file itself.
    ///     <para>
    ///     The segment comparison here is always case-insensitive, regardless of platform or file
    ///     system, and deliberately does not use <see cref="PathHelpers"/>: this check
    ///     recognizes a known NuGet layout convention token (packages always publish these folders
    ///     as lowercase <c>ref</c>/<c>lib</c>) rather than deciding whether two real, independently
    ///     supplied paths name the same on-disk file, so there is no ambiguity to resolve by
    ///     consulting the file system — and the swapped path being constructed does not necessarily
    ///     exist yet, so there is nothing for <see cref="PathHelpers.NormalizeCase"/> to
    ///     resolve against even if it were used here.
    ///     </para>
    /// </remarks>
    /// <param name="path">The original assembly path.</param>
    /// <returns>The path with the swapped segment, or <c>null</c> when no <c>ref</c>/<c>lib</c> segment is present.</returns>
    private static string? SwapRefLibSegment(string path)
    {
        var separators = new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar };
        var segments = path.Split(separators);

        for (var i = segments.Length - 1; i >= 0; i--)
        {
            if (string.Equals(segments[i], "ref", StringComparison.OrdinalIgnoreCase))
            {
                segments[i] = "lib";
                return string.Join(Path.DirectorySeparatorChar, segments);
            }

            if (string.Equals(segments[i], "lib", StringComparison.OrdinalIgnoreCase))
            {
                segments[i] = "ref";
                return string.Join(Path.DirectorySeparatorChar, segments);
            }
        }

        return null;
    }
}

