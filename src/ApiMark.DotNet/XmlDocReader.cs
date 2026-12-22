// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using System.Xml.XPath;
using ApiMark.Core;
using Mono.Cecil;

namespace ApiMark.DotNet;

/// <summary>Reads and indexes a .NET XML documentation file for fast member-level lookups.</summary>
/// <remarks>
///     Safe for concurrent reads after construction when no external member lookup is
///     configured; all of this class's own fields are set once during the constructor and
///     are never subsequently mutated. When <c>externalMemberLookup</c> is supplied (typically
///     backed by <see cref="ExternalXmlDocResolver.TryGetMember(string)"/>), concurrent calls into this
///     reader are only as safe as the supplied delegate: <see cref="ExternalXmlDocResolver"/>
///     itself is documented as not safe for concurrent use because its internal caches are
///     plain, non-thread-safe dictionaries. ApiMark's current generation pipeline only ever
///     accesses a single <see cref="XmlDocReader"/> instance from a single thread (each MSBuild
///     task invocation spawns an isolated <c>ApiMark.Tool</c> child process), so this is not a
///     practical limitation today.
///     <para>
///     A bare (<c>cref</c>-less) <c>&lt;inheritdoc /&gt;</c> is resolved purely by looking up its
///     member ID in <c>_inheritanceChain</c>; this class does not itself walk assembly metadata or
///     distinguish primary-assembly members from externally-resolved ones. Whether resolution can
///     continue across multiple external hops therefore depends entirely on how completely the
///     supplied <c>_inheritanceChain</c> was populated by its caller: <c>DotNetGenerator</c>
///     recursively walks resolvable external base types/interfaces (see
///     <c>DotNetGenerator.RecurseBaseTypeInheritanceEntries</c>) when building the chain it passes in,
///     so a chain entry commonly does exist for an externally-resolved member whose own base type
///     is itself resolvable via Mono.Cecil — allowing a bare <c>&lt;inheritdoc /&gt;</c> to resolve
///     across more than one external hop in that case. If the chain has no entry for a given
///     member ID (for example because an external base type could not be resolved, such as when it
///     lives in an assembly outside the configured reference paths), resolution stops there and
///     returns no content for that hop. An explicit <c>cref</c> at any hop is unaffected either way
///     and resolves correctly across any number of hops, because <c>cref</c> targets recurse
///     directly through <see cref="ResolveMemberElement"/> rather than through
///     <c>_inheritanceChain</c>.
///     </para>
///     <para>
///     A <c>&lt;see cref&gt;</c> to a method is labeled <c>Type.Name(parameter types)</c>; the
///     parenthesized list is omitted for a parameterless method. When the reader knows the
///     documented assembly (internal constructor taking a <see cref="CrefTargetResolver"/>) and the
///     cref names one of its methods, the part after <c>Type.</c> is the method's own heading
///     (<see cref="DotNetEmitter.BuildMethodDisplayName"/>): operator names such as
///     <c>operator +</c> and <c>implicit operator double</c>, explicit interface names, real
///     type-parameter names, and the same <c>out</c>/<c>ref</c>/<c>in</c>/<c>ref readonly</c>,
///     <c>params</c>, and nullable spelling of each parameter. Any other method cref is labeled from
///     its identifier alone: a by-reference parameter shows as <c>ref T</c>,
///     <c>System.Nullable{T}</c> as <c>T?</c>, generic names as <c>T</c> or <c>T1..Tn</c>, and an
///     operator by its C# name, with a conversion operator's target type taken from the
///     identifier's <c>~</c> return suffix. Property (including indexer), field, and event crefs
///     are labeled <c>Type.Name</c> without parameters, matching their headings.
///     </para>
///     <para>
///     Doc text is rendered as Markdown with two exceptions, so that it shows what the author wrote
///     and never adds a heading to the page it is written on (whose heading ids the emitters
///     number themselves, see <see cref="PageAnchorAllocator"/>): a line that would render as a
///     heading (<c># Usage</c>, or a <c>---</c> or <c>===</c> line under text) gets a backslash
///     and shows as text (<see cref="MarkdownEscaper.EscapeHeadingSyntax"/>), and the
///     <c>&lt;</c>, <c>&gt;</c>, and reference-starting <c>&amp;</c> characters of text nodes and
///     explicit <c>&lt;see&gt;</c> labels are backslash-escaped (see <see cref="EscapeXmlText"/>),
///     so <c>List&amp;lt;T&amp;gt;</c> shows as <c>List&lt;T&gt;</c> and an escaped
///     <c>&amp;lt;h2&amp;gt;</c> cannot become an HTML heading. Code is never escaped.
///     </para>
/// </remarks>
public sealed partial class XmlDocReader
{
    /// <summary>The fenced-code language used when a <c>&lt;code&gt;</c> element has no valid <c>lang</c> attribute.</summary>
    private const string DefaultCodeLanguage = "csharp";

    /// <summary>
    ///     The largest generic arity an unresolved <c>cref</c> label honors, for one type or method
    ///     and for the total over a declaring-type chain.
    /// </summary>
    /// <remarks>
    ///     Far above any arity real code declares, it only bounds a malformed, hand-written
    ///     identifier (<c>T:Ns.A`2147483647.B`1</c>) so the placeholder arithmetic cannot overflow
    ///     and the label cannot grow without limit.
    /// </remarks>
    private const int MaxCrefArity = 64;

    /// <summary>
    ///     The label of a function pointer parameter or conversion target in an unresolved
    ///     <c>cref</c>, whose identifier writes such a type as nothing (<c>M:T.Invoke(,)</c>).
    /// </summary>
    /// <remarks>
    ///     The compiler keeps no part of a function pointer's signature in the identifier, so the
    ///     label names the kind of type rather than leaving an empty slot such as <c>Invoke(, )</c>.
    /// </remarks>
    private const string FunctionPointerCrefLabel = "delegate*";

    /// <summary>Index of documentation members keyed by their XML doc identifier.</summary>
    private readonly Dictionary<string, XElement> _members;

    /// <summary>
    ///     Optional inheritance chain mapping member IDs to ordered candidate base member IDs.
    ///     Used to resolve bare <c>&lt;inheritdoc /&gt;</c> elements that carry no <c>cref</c>
    ///     attribute. When <c>null</c>, bare inheritdoc elements that reference no explicit target
    ///     produce <c>null</c> or empty results rather than throwing.
    /// </summary>
    private readonly IReadOnlyDictionary<string, IReadOnlyList<string>>? _inheritanceChain;

    /// <summary>
    ///     Optional fallback delegate used to resolve a member ID against externally referenced
    ///     assemblies' XML documentation (e.g. NuGet package dependencies) when the member ID is
    ///     not present in this reader's own index. Typically backed by
    ///     <see cref="ExternalXmlDocResolver.TryGetMember(string)"/>. When <c>null</c>, unresolved member
    ///     IDs simply produce <c>null</c>, matching prior behavior exactly.
    /// </summary>
    private readonly Func<string, XElement?>? _externalMemberLookup;

    /// <summary>
    ///     Display-only <c>cref</c> context used when a caller supplies no
    ///     <see cref="CrefLinkContext"/> of its own, or <see langword="null"/> when the reader was
    ///     built without a <see cref="CrefTargetResolver"/>. It resolves <c>cref</c> targets for
    ///     label text only and can never produce a link (its resolver has links disabled and it
    ///     reports nothing as emitted).
    /// </summary>
    private readonly CrefLinkContext? _displayContext;

    /// <summary>Initializes a new instance of <see cref="XmlDocReader"/> from the given path.</summary>
    /// <remarks>
    ///     When duplicate member names appear in the XML doc file, the first occurrence is used
    ///     and subsequent duplicates are silently discarded. This is a defensive policy for
    ///     malformed but real-world XML doc files where the compiler emits the same member ID
    ///     more than once (e.g., due to partial-class splits or tooling bugs).
    ///     <para>
    ///     This overload's signature is preserved exactly as originally published (before external
    ///     member lookup support was added) to remain binary-compatible with callers compiled
    ///     against earlier releases. It delegates to the external-lookup-capable overload with a
    ///     <c>null</c> lookup, which is equivalent to prior behavior.
    ///     </para>
    /// </remarks>
    /// <param name="xmlDocPath">Path to the XML documentation file.</param>
    /// <param name="inheritanceChain">
    ///     Optional map of member ID to ordered list of base member IDs. Used to resolve
    ///     bare <c>&lt;inheritdoc /&gt;</c> elements that carry no <c>cref</c> attribute.
    ///     When <c>null</c>, bare inheritdoc resolution returns <c>null</c> or empty.
    /// </param>
    /// <exception cref="FileNotFoundException">Thrown when <paramref name="xmlDocPath"/> does not exist.</exception>
    public XmlDocReader(
        string xmlDocPath,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? inheritanceChain = null)
        : this(xmlDocPath, inheritanceChain, externalMemberLookup: null)
    {
    }

    /// <summary>
    ///     Initializes a new instance of <see cref="XmlDocReader"/> from the given path, with an
    ///     optional fallback delegate for resolving member IDs against externally referenced
    ///     assemblies' XML documentation.
    /// </summary>
    /// <remarks>
    ///     When duplicate member names appear in the XML doc file, the first occurrence is used
    ///     and subsequent duplicates are silently discarded. This is a defensive policy for
    ///     malformed but real-world XML doc files where the compiler emits the same member ID
    ///     more than once (e.g., due to partial-class splits or tooling bugs).
    ///     <para>
    ///     Both parameters are required (no defaults) on this overload so that it never overlaps
    ///     with, or creates ambiguity against, the original 2-parameter overload above — a caller
    ///     wanting the external lookup fallback must always supply both an inheritance chain
    ///     (or explicit <c>null</c>) and a lookup delegate.
    ///     </para>
    /// </remarks>
    /// <param name="xmlDocPath">Path to the XML documentation file.</param>
    /// <param name="inheritanceChain">
    ///     Optional map of member ID to ordered list of base member IDs. Used to resolve
    ///     bare <c>&lt;inheritdoc /&gt;</c> elements that carry no <c>cref</c> attribute.
    ///     When <c>null</c>, bare inheritdoc resolution returns <c>null</c> or empty.
    /// </param>
    /// <param name="externalMemberLookup">
    ///     Optional fallback delegate consulted only while resolving an <c>&lt;inheritdoc /&gt;</c>
    ///     resolution target that is not present in this reader's own index — never for a
    ///     top-level lookup (e.g. <c>GetSummary</c>/<c>GetRemarks</c>) of a member that is simply
    ///     undocumented locally. Used to resolve <c>&lt;inheritdoc /&gt;</c> references that target
    ///     base types or members defined in externally referenced assemblies. When <c>null</c>, no
    ///     external fallback is attempted and behavior is identical to prior releases.
    /// </param>
    /// <exception cref="FileNotFoundException">Thrown when <paramref name="xmlDocPath"/> does not exist.</exception>
    public XmlDocReader(
        string xmlDocPath,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? inheritanceChain,
        Func<string, XElement?>? externalMemberLookup)
        : this(xmlDocPath, inheritanceChain, externalMemberLookup, crefTargets: null)
    {
    }

    /// <summary>
    ///     Initializes a new instance of <see cref="XmlDocReader"/> that also resolves the
    ///     <c>cref</c> targets of the documented assembly for display, so the label of a
    ///     <c>&lt;see cref&gt;</c> to one of its methods reads like that method's own heading
    ///     (operator name and parameter list).
    /// </summary>
    /// <remarks>
    ///     Internal so that <see cref="CrefTargetResolver"/> stays out of the public API. The
    ///     resolver backs a display-only <see cref="CrefLinkContext"/> (links disabled, nothing
    ///     counted as emitted) that every reader method uses when its caller supplies no context
    ///     of its own: the single-file emitter and the public accessors therefore show the same
    ///     label text as gradual-disclosure output, but never a link. A caller-supplied context
    ///     always takes precedence. See the 3-parameter overload for duplicate-member handling.
    /// </remarks>
    /// <param name="xmlDocPath">Path to the XML documentation file.</param>
    /// <param name="inheritanceChain">See the 3-parameter overload.</param>
    /// <param name="externalMemberLookup">See the 3-parameter overload.</param>
    /// <param name="crefTargets">
    ///     The <c>cref</c>-target index over the documented assembly, or <see langword="null"/>
    ///     to format every <c>cref</c> from its identifier text alone (the behavior of the public
    ///     constructors).
    /// </param>
    /// <exception cref="FileNotFoundException">Thrown when <paramref name="xmlDocPath"/> does not exist.</exception>
    internal XmlDocReader(
        string xmlDocPath,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? inheritanceChain,
        Func<string, XElement?>? externalMemberLookup,
        CrefTargetResolver? crefTargets)
    {
        // Verify the file exists before attempting to parse — a missing doc file
        // is a configuration error that callers should handle explicitly
        if (!File.Exists(xmlDocPath))
        {
            throw new FileNotFoundException("XML documentation file not found.", xmlDocPath);
        }

        // Build an index of member elements keyed by their 'name' attribute so
        // individual lookups are O(1) rather than scanning all descendants each call.
        // GroupBy before ToDictionary provides first-wins duplicate handling so a
        // malformed XML doc file with repeated name attributes does not throw. Whitespace is
        // preserved: a whitespace-only text node between two inline elements (<c>a</c> <c>b</c>)
        // is the space the author wrote, and AppendTextNode decides what it contributes.
        var doc = XDocument.Load(xmlDocPath, LoadOptions.PreserveWhitespace);
        _members = doc.Descendants("member")
            .Where(m => m.Attribute("name") != null)
            .GroupBy(m => m.Attribute("name")!.Value)
            .ToDictionary(g => g.Key, g => g.First());
        _inheritanceChain = inheritanceChain;
        _externalMemberLookup = externalMemberLookup;

        // A display-only context: the resolver has links disabled and nothing counts as
        // emitted, so TryLinkifyCref always returns the plain code span, while FormatCref can
        // still read the resolved method's heading name and parameter list for the label
        _displayContext = crefTargets == null
            ? null
            : new CrefLinkContext(
                crefTargets,
                new TypeLinkResolver([], generateLinks: false),
                new Dictionary<string, string>(StringComparer.Ordinal),
                _ => false,
                _ => false,
                string.Empty);
    }

    /// <summary>Returns the trimmed summary text for <paramref name="memberId"/>, or <c>null</c> if absent.</summary>
    /// <remarks>
    ///     Summary text is always normalized to a single line because this accessor feeds compact
    ///     contexts (table cells and quick-index bullet lines) where real Markdown block structure
    ///     cannot render. A <c>&lt;list&gt;</c> inside the summary therefore renders as inline
    ///     numbered markers (e.g. <c>(1) item one (2) item two</c>) rather than a real list — see
    ///     <see cref="GetSummaryMarkdown(string)"/> for the full multi-line rendering used in member-detail
    ///     page bodies. When the member carries an <c>&lt;inheritdoc /&gt;</c> element, the summary
    ///     is resolved from the referenced or inherited base member recursively. When the entry holds
    ///     several <c>&lt;summary&gt;</c> elements (merged C# 14 extension blocks, partial types), their
    ///     texts are joined in document order, separated by one space.
    /// </remarks>
    /// <param name="memberId">The XML doc member identifier (e.g. <c>T:MyNamespace.MyClass</c>).</param>
    /// <returns>Single-line trimmed summary text, or <c>null</c>.</returns>
    public string? GetSummary(string memberId) => GetSummary(memberId, null);

    /// <summary>
    ///     Overload of <see cref="GetSummary(string)"/> accepting an optional
    ///     <see cref="CrefLinkContext"/>, used internally by the gradual-disclosure emitter to
    ///     enable <c>&lt;see cref&gt;</c>/<c>&lt;seealso cref&gt;</c> cross-reference linking.
    ///     Kept as a separate internal overload (rather than adding the parameter to the public
    ///     method) so the public API surface of <see cref="XmlDocReader"/> is completely
    ///     unaffected by this feature.
    /// </summary>
    /// <param name="memberId">The XML doc member identifier (e.g. <c>T:MyNamespace.MyClass</c>).</param>
    /// <param name="linkContext">
    ///     Optional context enabling <c>&lt;see cref&gt;</c>/<c>&lt;seealso cref&gt;</c> references
    ///     within the summary to render as real relative Markdown links instead of their default
    ///     code-span-only fallback. See <see cref="CrefLinkContext"/>. <see langword="null"/>
    ///     never produces a link — this is how single-file emitter output stays link-free — but,
    ///     when the reader was built with a <see cref="CrefTargetResolver"/>, still uses it to
    ///     label a <c>cref</c> to a method of the documented assembly with that method's real
    ///     parameter list.
    /// </param>
    /// <returns>Single-line trimmed summary text, or <c>null</c>.</returns>
    internal string? GetSummary(string memberId, CrefLinkContext? linkContext)
    {
        var member = ResolveMemberElement(memberId, new HashSet<string>(StringComparer.Ordinal));
        if (member == null)
        {
            return null;
        }

        // Use single-line normalization — summaries must fit on one line by convention; repeated
        // <summary> elements (merged extension blocks, partial types) are joined in order
        var context = linkContext ?? _displayContext;
        return JoinRepeatedTexts(
            member.Elements("summary").Select(e => GetSingleLineDocumentationText(e, context)),
            SingleLineSeparator);
    }

    /// <summary>The summary text rendered for a member whose <c>&lt;inheritdoc /&gt;</c> could not be resolved.</summary>
    internal const string InheritedDocumentationPlaceholder = "Inherits documentation from base member.";

    /// <summary>
    ///     Returns <see langword="true"/> when the member's own XML doc entry carries an
    ///     <c>&lt;inheritdoc /&gt;</c> element, whether or not that element can be resolved.
    /// </summary>
    /// <param name="memberId">The XML doc member identifier.</param>
    /// <returns><see langword="true"/> when the member declares <c>&lt;inheritdoc /&gt;</c>.</returns>
    internal bool HasInheritDoc(string memberId) =>
        _members.TryGetValue(memberId, out var member) && member.Element("inheritdoc") != null;

    /// <summary>
    ///     Like <see cref="GetSummary(string, CrefLinkContext?)"/>, but returns
    ///     <see cref="InheritedDocumentationPlaceholder"/> when no summary is available because the
    ///     member's <c>&lt;inheritdoc /&gt;</c> could not be resolved (e.g. the base member lives in
    ///     an assembly whose XML documentation was not supplied).
    /// </summary>
    /// <param name="memberId">The XML doc member identifier.</param>
    /// <param name="linkContext">Optional cref link context.</param>
    /// <returns>Single-line summary, the inheritdoc placeholder, or <see langword="null"/>.</returns>
    internal string? GetEffectiveSummary(string memberId, CrefLinkContext? linkContext = null)
    {
        var summary = GetSummary(memberId, linkContext);
        return string.IsNullOrEmpty(summary) && HasInheritDoc(memberId) ? InheritedDocumentationPlaceholder : summary;
    }

    /// <summary>
    ///     Like <see cref="GetSummaryMarkdown(string, CrefLinkContext?)"/>, with the same
    ///     unresolved-<c>&lt;inheritdoc /&gt;</c> placeholder behavior as <see cref="GetEffectiveSummary"/>.
    /// </summary>
    /// <param name="memberId">The XML doc member identifier.</param>
    /// <param name="linkContext">Optional cref link context.</param>
    /// <returns>Multi-line summary, the inheritdoc placeholder, or <see langword="null"/>.</returns>
    internal string? GetEffectiveSummaryMarkdown(string memberId, CrefLinkContext? linkContext = null)
    {
        var summary = GetSummaryMarkdown(memberId, linkContext);
        return string.IsNullOrEmpty(summary) && HasInheritDoc(memberId) ? InheritedDocumentationPlaceholder : summary;
    }

    /// <summary>
    ///     Returns the full multi-line Markdown rendering of the summary for
    ///     <paramref name="memberId"/>, or <c>null</c> if absent.
    /// </summary>
    /// <remarks>
    ///     Unlike <see cref="GetSummary(string)"/> (always collapsed to a single line for compact
    ///     contexts), this preserves real multi-line Markdown structure — a <c>&lt;list&gt;</c>
    ///     renders as a blank-line-separated block with each item on its own line, and any prose
    ///     following the list renders as a separate paragraph — matching how <see cref="GetRemarks(string)"/>
    ///     already renders lists. Intended for member-detail-page bodies, where the summary is the
    ///     primary prose rather than a compact table cell. When the member carries an
    ///     <c>&lt;inheritdoc /&gt;</c> element, the summary is resolved from the referenced or
    ///     inherited base member recursively, matching <see cref="GetSummary(string)"/>. Several
    ///     <c>&lt;summary&gt;</c> elements are joined in document order as separate paragraphs.
    /// </remarks>
    /// <param name="memberId">The XML doc member identifier (e.g. <c>T:MyNamespace.MyClass</c>).</param>
    /// <returns>Multi-line Markdown summary text, or <c>null</c>.</returns>
    public string? GetSummaryMarkdown(string memberId) => GetSummaryMarkdown(memberId, null);

    /// <summary>
    ///     Overload of <see cref="GetSummaryMarkdown(string)"/> accepting an optional
    ///     <see cref="CrefLinkContext"/>. See <see cref="GetSummary(string, CrefLinkContext?)"/>.
    /// </summary>
    /// <param name="memberId">The XML doc member identifier (e.g. <c>T:MyNamespace.MyClass</c>).</param>
    /// <param name="linkContext">See <see cref="GetSummary(string, CrefLinkContext?)"/>.</param>
    /// <returns>Multi-line Markdown summary text, or <c>null</c>.</returns>
    internal string? GetSummaryMarkdown(string memberId, CrefLinkContext? linkContext)
    {
        var member = ResolveMemberElement(memberId, new HashSet<string>(StringComparer.Ordinal));
        if (member == null)
        {
            return null;
        }

        // Repeated <summary> elements become separate paragraphs, in document order
        var context = linkContext ?? _displayContext;
        return JoinRepeatedTexts(
            member.Elements("summary").Select(e => GetDocumentationText(e, context)),
            ParagraphSeparator);
    }

    /// <summary>Returns the trimmed remarks text for <paramref name="memberId"/>, or <c>null</c> if absent.</summary>
    /// <remarks>
    ///     When the member carries an <c>&lt;inheritdoc /&gt;</c> element, the remarks are
    ///     resolved from the referenced or inherited base member recursively. Several
    ///     <c>&lt;remarks&gt;</c> elements (merged C# 14 extension blocks, partial types) are joined
    ///     in document order as separate paragraphs.
    /// </remarks>
    /// <param name="memberId">The XML doc member identifier.</param>
    /// <returns>Trimmed remarks text, or <c>null</c>.</returns>
    public string? GetRemarks(string memberId) => GetRemarks(memberId, null);

    /// <summary>
    ///     Overload of <see cref="GetRemarks(string)"/> accepting an optional
    ///     <see cref="CrefLinkContext"/>. See <see cref="GetSummary(string, CrefLinkContext?)"/>.
    /// </summary>
    /// <param name="memberId">The XML doc member identifier.</param>
    /// <param name="linkContext">See <see cref="GetSummary(string, CrefLinkContext?)"/>.</param>
    /// <returns>Trimmed remarks text, or <c>null</c>.</returns>
    internal string? GetRemarks(string memberId, CrefLinkContext? linkContext)
    {
        var member = ResolveMemberElement(memberId, new HashSet<string>(StringComparer.Ordinal));
        if (member == null)
        {
            return null;
        }

        // Repeated <remarks> elements become separate paragraphs, in document order
        var context = linkContext ?? _displayContext;
        return JoinRepeatedTexts(
            member.Elements("remarks").Select(e => GetDocumentationText(e, context)),
            ParagraphSeparator);
    }

    /// <summary>
    ///     The separator between the texts of repeated elements, and between <c>&lt;para&gt;</c>
    ///     paragraphs, rendered on one line.
    /// </summary>
    private const string SingleLineSeparator = " ";

    /// <summary>
    ///     The separator between the texts of repeated elements, and around each <c>&lt;para&gt;</c>,
    ///     rendered as Markdown blocks: a blank line, so each text is its own paragraph.
    /// </summary>
    private const string ParagraphSeparator = "\n\n";

    /// <summary>
    ///     Joins the rendered texts of every occurrence of a repeated documentation element, in
    ///     document order, leaving out the occurrences that render empty.
    /// </summary>
    /// <remarks>
    ///     A member's XML entry can hold the same element more than once: the compiler merges the
    ///     doc comments of C# 14 extension blocks with identical declarations (which share one marker
    ///     type) and of the parts of a partial type, an <c>&lt;inheritdoc path&gt;</c> filter can
    ///     match several elements, and an author can write an element such as <c>&lt;example&gt;</c>
    ///     more than once. Each occurrence is part of the author's documentation, so all are
    ///     shown: as separate paragraphs (<see cref="ParagraphSeparator"/>) where Markdown blocks can
    ///     be written, and separated by one space (<see cref="SingleLineSeparator"/>) in single-line
    ///     contexts such as table cells and list entries.
    /// </remarks>
    /// <param name="texts">The rendered text of each occurrence, <see langword="null"/> when empty.</param>
    /// <param name="separator">The separator written between two texts.</param>
    /// <returns>The joined text, or <see langword="null"/> when every occurrence is empty or there is none.</returns>
    private static string? JoinRepeatedTexts(IEnumerable<string?> texts, string separator)
    {
        var parts = texts.Where(text => !string.IsNullOrEmpty(text)).ToList();
        return parts.Count == 0 ? null : string.Join(separator, parts);
    }

    /// <summary>Returns all <c>cref</c> attribute values from <c>&lt;exception&gt;</c> elements for <paramref name="memberId"/>.</summary>
    /// <remarks>
    ///     When the member carries an <c>&lt;inheritdoc /&gt;</c> element, exceptions are
    ///     resolved from the referenced or inherited base member recursively.
    /// </remarks>
    /// <param name="memberId">The XML doc member identifier.</param>
    /// <returns>A read-only list of exception cref strings.</returns>
    public IReadOnlyList<string> GetExceptions(string memberId)
    {
        var member = ResolveMemberElement(memberId, new HashSet<string>(StringComparer.Ordinal));
        if (member == null)
        {
            return Array.Empty<string>();
        }

        return member.Elements("exception")
            .Select(e => e.Attribute("cref")?.Value ?? string.Empty)
            .Where(v => v.Length > 0)
            .ToList();
    }

    /// <summary>Returns exception types and descriptions from <c>&lt;exception&gt;</c> elements for <paramref name="memberId"/>.</summary>
    /// <remarks>
    ///     When the member carries an <c>&lt;inheritdoc /&gt;</c> element, exception details are
    ///     resolved from the referenced or inherited base member recursively. The description uses
    ///     the single-line rendering (<see cref="GetSingleLineDocumentationText"/>), not the
    ///     multi-line <see cref="GetDocumentationText"/> used by <see cref="GetRemarks(string)"/> and
    ///     <see cref="GetSummaryMarkdown(string)"/>: every caller of this method writes the description into a
    ///     raw pipe-delimited Markdown table row (see <c>FileMarkdownWriter.WriteTable</c>), which
    ///     does not escape embedded newlines — a fenced code block or <c>&lt;br/&gt;</c>-driven
    ///     paragraph break in the description would otherwise inject extra rows and corrupt the
    ///     table.
    /// </remarks>
    /// <param name="memberId">The XML doc member identifier.</param>
    /// <returns>A read-only list of (Type, Description) tuples.</returns>
    public IReadOnlyList<(string Type, string? Description)> GetExceptionDetails(string memberId)
    {
        var member = ResolveMemberElement(memberId, new HashSet<string>(StringComparer.Ordinal));
        if (member == null)
        {
            return Array.Empty<(string, string?)>();
        }

        return member.Elements("exception")
            .Select<XElement, (string Type, string? Description)>(e =>
            {
                var cref = e.Attribute("cref")?.Value;
                var type = string.IsNullOrWhiteSpace(cref) ? string.Empty : FormatCrefForCell(cref, _displayContext?.Targets);
                var description = GetSingleLineDocumentationText(e, _displayContext);
                return (type, description);
            })
            .Where(e => e.Type.Length > 0)
            .ToList();
    }

    /// <summary>Returns parameter names and descriptions for <paramref name="memberId"/>.</summary>
    /// <remarks>
    ///     When the member carries an <c>&lt;inheritdoc /&gt;</c> element, parameters are resolved
    ///     from the referenced or inherited base member recursively. The description uses the
    ///     single-line rendering (<see cref="GetSingleLineDocumentationText"/>) for the same reason
    ///     as <see cref="GetExceptionDetails"/>: every caller writes the description into a raw
    ///     pipe-delimited Markdown table row, which cannot safely contain an embedded literal
    ///     newline.
    /// </remarks>
    /// <param name="memberId">The XML doc member identifier.</param>
    /// <returns>A read-only list of (Name, Description) tuples.</returns>
    public IReadOnlyList<(string Name, string? Description)> GetParams(string memberId) => GetParams(memberId, null);

    /// <summary>
    ///     Overload of <see cref="GetParams(string)"/> accepting an optional
    ///     <see cref="CrefLinkContext"/>. See <see cref="GetSummary(string, CrefLinkContext?)"/>.
    /// </summary>
    /// <param name="memberId">The XML doc member identifier.</param>
    /// <param name="linkContext">See <see cref="GetSummary(string, CrefLinkContext?)"/>.</param>
    /// <returns>A read-only list of (Name, Description) tuples.</returns>
    internal IReadOnlyList<(string Name, string? Description)> GetParams(string memberId, CrefLinkContext? linkContext)
    {
        var member = ResolveMemberElement(memberId, new HashSet<string>(StringComparer.Ordinal));
        if (member == null)
        {
            return Array.Empty<(string, string?)>();
        }

        return member.Elements("param")
            .Select<XElement, (string Name, string? Description)>(p => (
                p.Attribute("name")?.Value ?? string.Empty,
                GetSingleLineDocumentationText(p, linkContext ?? _displayContext)))
            .Where(p => p.Name.Length > 0)
            .ToList();
    }

    /// <summary>
    ///     Returns generic type-parameter names and descriptions (from <c>&lt;typeparam&gt;</c>
    ///     elements) for <paramref name="memberId"/>.
    /// </summary>
    /// <remarks>
    ///     Mirrors <see cref="GetParams(string, CrefLinkContext?)"/>: the description uses the
    ///     single-line rendering because callers write it into a pipe-delimited table row.
    /// </remarks>
    /// <param name="memberId">The XML doc member identifier of a generic type or method.</param>
    /// <param name="linkContext">See <see cref="GetSummary(string, CrefLinkContext?)"/>.</param>
    /// <returns>A read-only list of (Name, Description) tuples in documentation order.</returns>
    internal IReadOnlyList<(string Name, string? Description)> GetTypeParameters(string memberId, CrefLinkContext? linkContext = null)
    {
        var member = ResolveMemberElement(memberId, new HashSet<string>(StringComparer.Ordinal));
        if (member == null)
        {
            return Array.Empty<(string, string?)>();
        }

        return member.Elements("typeparam")
            .Select<XElement, (string Name, string? Description)>(p => (
                p.Attribute("name")?.Value ?? string.Empty,
                GetSingleLineDocumentationText(p, linkContext ?? _displayContext)))
            .Where(p => p.Name.Length > 0)
            .ToList();
    }

    /// <summary>Returns the trimmed returns text for <paramref name="memberId"/>, or <c>null</c> if absent.</summary>
    /// <remarks>
    ///     When the member carries an <c>&lt;inheritdoc /&gt;</c> element, the returns text is
    ///     resolved from the referenced or inherited base member recursively. Several
    ///     <c>&lt;returns&gt;</c> elements are joined in document order as separate paragraphs,
    ///     like <see cref="GetRemarks(string)"/>.
    /// </remarks>
    /// <param name="memberId">The XML doc member identifier.</param>
    /// <returns>Trimmed returns text, or <c>null</c>.</returns>
    public string? GetReturns(string memberId) => GetReturns(memberId, null);

    /// <summary>
    ///     Overload of <see cref="GetReturns(string)"/> accepting an optional
    ///     <see cref="CrefLinkContext"/>. See <see cref="GetSummary(string, CrefLinkContext?)"/>.
    /// </summary>
    /// <param name="memberId">The XML doc member identifier.</param>
    /// <param name="linkContext">See <see cref="GetSummary(string, CrefLinkContext?)"/>.</param>
    /// <returns>Trimmed returns text, or <c>null</c>.</returns>
    internal string? GetReturns(string memberId, CrefLinkContext? linkContext)
    {
        var member = ResolveMemberElement(memberId, new HashSet<string>(StringComparer.Ordinal));
        if (member == null)
        {
            return null;
        }

        // Repeated <returns> elements become separate paragraphs, in document order
        var context = linkContext ?? _displayContext;
        return JoinRepeatedTexts(
            member.Elements("returns").Select(e => GetDocumentationText(e, context)),
            ParagraphSeparator);
    }

    /// <summary>
    ///     Returns the trimmed <c>&lt;value&gt;</c> text (the value a property or indexer represents)
    ///     for <paramref name="memberId"/>, or <c>null</c> if absent.
    /// </summary>
    /// <remarks>
    ///     Rendered like <see cref="GetReturns(string)"/> (multi-line Markdown, several
    ///     <c>&lt;value&gt;</c> elements joined in document order as separate paragraphs), and
    ///     resolved through <c>&lt;inheritdoc /&gt;</c> the same way.
    /// </remarks>
    /// <param name="memberId">The XML doc member identifier.</param>
    /// <returns>Trimmed value text, or <c>null</c>.</returns>
    public string? GetValue(string memberId) => GetValue(memberId, null);

    /// <summary>
    ///     Overload of <see cref="GetValue(string)"/> accepting an optional
    ///     <see cref="CrefLinkContext"/>. See <see cref="GetSummary(string, CrefLinkContext?)"/>.
    /// </summary>
    /// <param name="memberId">The XML doc member identifier.</param>
    /// <param name="linkContext">See <see cref="GetSummary(string, CrefLinkContext?)"/>.</param>
    /// <returns>Trimmed value text, or <c>null</c>.</returns>
    internal string? GetValue(string memberId, CrefLinkContext? linkContext)
    {
        var member = ResolveMemberElement(memberId, new HashSet<string>(StringComparer.Ordinal));
        if (member == null)
        {
            return null;
        }

        // Repeated <value> elements become separate paragraphs, in document order
        var context = linkContext ?? _displayContext;
        return JoinRepeatedTexts(
            member.Elements("value").Select(e => GetDocumentationText(e, context)),
            ParagraphSeparator);
    }

    /// <summary>
    ///     Returns the rendered references of the top-level <c>&lt;seealso&gt;</c> elements of
    ///     <paramref name="memberId"/>, in document order.
    /// </summary>
    /// <remarks>
    ///     A <c>&lt;seealso&gt;</c> written beside <c>&lt;summary&gt;</c> (not inside it) names related
    ///     documentation. Each one renders exactly as an inline <c>&lt;see&gt;</c> would: a
    ///     <c>cref</c> becomes the code-span label of the referenced symbol (a link in gradual-disclosure
    ///     output when it resolves), and an <c>href</c> becomes a Markdown link <c>[text](url)</c>, with
    ///     the URL as its label when the element has no text. References that render empty are left
    ///     out. Resolved through <c>&lt;inheritdoc /&gt;</c> like the other accessors.
    /// </remarks>
    /// <param name="memberId">The XML doc member identifier.</param>
    /// <returns>The single-line Markdown references; empty when there are none.</returns>
    public IReadOnlyList<string> GetSeeAlso(string memberId) => GetSeeAlso(memberId, null);

    /// <summary>
    ///     Overload of <see cref="GetSeeAlso(string)"/> accepting an optional
    ///     <see cref="CrefLinkContext"/>. See <see cref="GetSummary(string, CrefLinkContext?)"/>.
    /// </summary>
    /// <param name="memberId">The XML doc member identifier.</param>
    /// <param name="linkContext">See <see cref="GetSummary(string, CrefLinkContext?)"/>.</param>
    /// <returns>The single-line Markdown references; empty when there are none.</returns>
    internal IReadOnlyList<string> GetSeeAlso(string memberId, CrefLinkContext? linkContext)
    {
        var member = ResolveMemberElement(memberId, new HashSet<string>(StringComparer.Ordinal));
        if (member == null)
        {
            return Array.Empty<string>();
        }

        var context = linkContext ?? _displayContext;
        return member.Elements("seealso")
            .Select(e => NormalizeSingleLine(GetInlineReferenceText(e, context)))
            .Where(text => text.Length > 0)
            .ToList();
    }

    /// <summary>Returns the trimmed example text for <paramref name="memberId"/>, or <c>null</c> if absent.</summary>
    /// <remarks>
    ///     Returns <c>null</c> when the <c>&lt;example&gt;</c> element is absent or contains only
    ///     whitespace, matching the null-for-missing contract of <see cref="GetSummary(string)"/>,
    ///     <see cref="GetRemarks(string)"/>, and <see cref="GetReturns(string)"/>. Several
    ///     <c>&lt;example&gt;</c> elements are joined in document order, separated by a blank line,
    ///     and whitespace-only ones are left out.
    ///     When the member carries an <c>&lt;inheritdoc /&gt;</c> element, the example is
    ///     resolved from the referenced or inherited base member recursively.
    ///     <para>
    ///     This method has no <see cref="CrefLinkContext"/> overload: it returns the raw,
    ///     untransformed element value rather than routing through
    ///     <see cref="AppendElementText"/>/<see cref="GetInlineReferenceText"/>, so a
    ///     <c>&lt;see cref&gt;</c> inside an <c>&lt;example&gt;</c> element is never linkified
    ///     here. Use <see cref="GetExampleParts(string)"/> for structured example rendering that
    ///     does honor a <see cref="CrefLinkContext"/>.
    ///     </para>
    /// </remarks>
    /// <param name="memberId">The XML doc member identifier.</param>
    /// <returns>Trimmed example text, or <c>null</c> when the element is absent or whitespace-only.</returns>
    public string? GetExample(string memberId)
    {
        var member = ResolveMemberElement(memberId, new HashSet<string>(StringComparer.Ordinal));
        if (member == null)
        {
            return null;
        }

        // Treat whitespace-only content the same as a missing element — callers rely on
        // null to indicate no example is present, so an empty-after-trim value must not
        // be returned as an empty string; repeated <example> elements are joined in order
        return JoinRepeatedTexts(
            member.Elements("example").Select(e => e.Value.Trim()),
            ParagraphSeparator);
    }

    /// <summary>
    ///     Returns the structured example content for <paramref name="memberId"/> as a list of
    ///     (IsCode, Content) parts. <c>IsCode = true</c> indicates a fenced code block; <c>false</c>
    ///     indicates a prose paragraph.
    /// </summary>
    /// <remarks>
    ///     When the <c>&lt;example&gt;</c> element contains no <c>&lt;code&gt;</c> children, its text is
    ///     returned as prose only (no code part). Consecutive non-<c>&lt;code&gt;</c> nodes (text and inline elements such as
    ///     <c>&lt;see cref="..." /&gt;</c>, <c>&lt;c&gt;</c>, <c>&lt;paramref&gt;</c>) are
    ///     accumulated and rendered together into a single prose part via the same
    ///     <c>AppendNodeText</c> / <c>AppendElementText</c> pipeline used by other documentation
    ///     accessors. This preserves inline references and inline code within a prose run rather
    ///     than emitting them as isolated, broken fragments.
    ///     When the member carries an <c>&lt;inheritdoc /&gt;</c> element, the example parts are
    ///     resolved from the referenced or inherited base member recursively. Several
    ///     <c>&lt;example&gt;</c> elements contribute their parts in document order, so each prose
    ///     part stays its own paragraph.
    /// </remarks>
    /// <param name="memberId">The XML doc member identifier.</param>
    /// <returns>
    ///     A list of (IsCode, Content) pairs, or an empty list when the member is absent or has
    ///     no <c>&lt;example&gt;</c> element.
    /// </returns>
    public IReadOnlyList<(bool IsCode, string Content)> GetExampleParts(string memberId) => GetExampleParts(memberId, null);

    /// <summary>
    ///     Overload of <see cref="GetExampleParts(string)"/> accepting an optional
    ///     <see cref="CrefLinkContext"/>. See <see cref="GetSummary(string, CrefLinkContext?)"/>.
    /// </summary>
    /// <param name="memberId">The XML doc member identifier.</param>
    /// <param name="linkContext">See <see cref="GetSummary(string, CrefLinkContext?)"/>.</param>
    /// <returns>
    ///     A list of (IsCode, Content) pairs, or an empty list when the member is absent or has
    ///     no <c>&lt;example&gt;</c> element.
    /// </returns>
    internal IReadOnlyList<(bool IsCode, string Content)> GetExampleParts(string memberId, CrefLinkContext? linkContext) =>
        GetExampleBlocks(memberId, linkContext).Select(b => (b.IsCode, b.Content)).ToList();

    /// <summary>
    ///     Returns the ordered example parts for a member, including the fenced-code language of
    ///     each code part.
    /// </summary>
    /// <remarks>
    ///     The language comes from the optional <c>lang</c> attribute on a <c>&lt;code&gt;</c> element
    ///     (for example <c>&lt;code lang="xml"&gt;</c>). It is sanitized to the characters
    ///     <c>[A-Za-z0-9_+#-]</c>; a missing, empty, or invalid value falls back to
    ///     <c>csharp</c>. Prose parts carry an empty language, which consumers must ignore. The parts
    ///     of several <c>&lt;example&gt;</c> elements follow each other in document order.
    ///     <para>
    ///     Limitations: <c>lang</c> is honored for a <c>&lt;code&gt;</c> element that is a direct
    ///     child of <c>&lt;example&gt;</c> or is nested in a <c>&lt;para&gt;</c> within it. It is
    ///     not honored for <c>&lt;code&gt;</c> blocks inside <c>&lt;summary&gt;</c>,
    ///     <c>&lt;remarks&gt;</c> and other sections (those fenced blocks carry no language), and
    ///     an <c>&lt;example&gt;</c> without any <c>&lt;code&gt;</c> child is returned as prose only.
    ///     </para>
    /// </remarks>
    /// <param name="memberId">The XML doc member identifier.</param>
    /// <param name="linkContext">See <see cref="GetSummary(string, CrefLinkContext?)"/>.</param>
    /// <returns>A list of (IsCode, Content, Language) triples, or an empty list when there is no example.</returns>
    internal IReadOnlyList<(bool IsCode, string Content, string Language)> GetExampleBlocks(string memberId, CrefLinkContext? linkContext = null)
    {
        var member = ResolveMemberElement(memberId, new HashSet<string>(StringComparer.Ordinal));
        if (member == null)
        {
            return Array.Empty<(bool, string, string)>();
        }

        // An <example> without any <code> child is prose (for example a sentence describing usage),
        // so it flows through the same mixed pipeline and is rendered as a paragraph rather than
        // being mislabeled as a csharp code fence. Repeated <example> elements contribute their
        // parts in document order; an empty one contributes none
        var context = linkContext ?? _displayContext;
        return member.Elements("example")
            .SelectMany(example => BuildMixedExampleParts(example, context))
            .ToList();
    }

    /// <summary>Reads and sanitizes the <c>lang</c> attribute of a <c>&lt;code&gt;</c> element.</summary>
    /// <param name="codeElement">The code element.</param>
    /// <returns>The sanitized language identifier, or <c>csharp</c> when absent or invalid.</returns>
    private static string GetCodeLanguage(XElement codeElement)
    {
        var lang = ((string?)codeElement.Attribute("lang") ?? (string?)codeElement.Attribute("language"))?.Trim();
        return !string.IsNullOrEmpty(lang) && lang.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '+' or '#' or '-')
            ? lang
            : DefaultCodeLanguage;
    }

    /// <summary>
    ///     Builds ordered example parts from an <c>&lt;example&gt;</c> element containing a mix of
    ///     <c>&lt;code&gt;</c> blocks and prose (text nodes, <c>&lt;para&gt;</c>, and inline elements).
    /// </summary>
    /// <remarks>
    ///     Consecutive non-<c>&lt;code&gt;</c> nodes are accumulated and rendered together into a
    ///     single prose part via the same <c>AppendNodeText</c> / <c>AppendElementText</c> pipeline
    ///     used by other documentation accessors. This preserves inline references and inline code
    ///     within a prose run rather than emitting them as isolated, broken fragments.
    /// </remarks>
    /// <param name="el">The <c>&lt;example&gt;</c> element.</param>
    /// <param name="linkContext">See <see cref="GetSummary(string)"/>.</param>
    /// <returns>Ordered list of (IsCode, Content, Language) parts.</returns>
    private static List<(bool IsCode, string Content, string Language)> BuildMixedExampleParts(XElement el, CrefLinkContext? linkContext)
    {
        var parts = new List<(bool IsCode, string Content, string Language)>();
        var proseBuilder = new StringBuilder();

        // Flushes any accumulated prose content to the parts list and resets the builder; the
        // prose is written as a paragraph, so a leading heading opening is escaped
        void FlushProse()
        {
            var text = MarkdownEscaper.EscapeHeadingSyntax(NormalizeSingleLine(proseBuilder.ToString()));
            proseBuilder.Clear();
            if (text.Length > 0)
            {
                // Prose parts carry no language; consumers only use it for code parts
                parts.Add((false, text, string.Empty));
            }
        }

        // Processes sibling nodes; recurses into <para> so a <code lang> nested there is honored
        void ProcessNodes(IEnumerable<XNode> nodes)
        {
            foreach (var node in nodes)
            {
                if (node is XElement codeElement && codeElement.Name.LocalName == "code")
                {
                    // Emit any accumulated prose before this code block
                    FlushProse();

                    var code = DedentCode(codeElement.Value);
                    if (code.Length > 0)
                    {
                        parts.Add((true, code, GetCodeLanguage(codeElement)));
                    }
                }
                else if (node is XElement paraElement && paraElement.Name.LocalName == "para")
                {
                    // Flush before and after so each <para> is a distinct prose part rather than
                    // merging with the content before or after it
                    FlushProse();
                    ProcessNodes(paraElement.Nodes());
                    FlushProse();
                }
                else
                {
                    // Text nodes and inline elements — accumulate for combined prose rendering
                    AppendNodeText(proseBuilder, node, linkContext: linkContext);
                }
            }
        }

        ProcessNodes(el.Nodes());

        // Flush any remaining prose after the last node
        FlushProse();

        return parts;
    }

    /// <summary>
    ///     Resolves the effective member element for <paramref name="memberId"/>, following
    ///     <c>&lt;inheritdoc /&gt;</c> references recursively with cycle detection.
    /// </summary>
    /// <remarks>
    ///     Resolution proceeds as follows:
    ///     <list type="number">
    ///         <item>If <paramref name="memberId"/> is already in <paramref name="visited"/>, return
    ///               <c>null</c> to break cycles.</item>
    ///         <item>If the member is absent from the local index and <paramref name="allowExternalLookup"/>
    ///               is <c>true</c>, fall back to the injected external member lookup delegate (if any);
    ///               if that also misses (or <paramref name="allowExternalLookup"/> is <c>false</c>),
    ///               return <c>null</c>.</item>
    ///         <item>If the member has no <c>&lt;inheritdoc /&gt;</c> child, return the member element directly.</item>
    ///         <item>If a <c>cref</c> attribute is present, resolve the cref target recursively.</item>
    ///         <item>Otherwise, try each candidate in the injected inheritance chain in priority order.</item>
    ///         <item>When a <c>path</c> attribute is present, apply it as an XPath expression to the resolved
    ///               source element and return the matches wrapped in a synthetic <c>&lt;member&gt;</c> element.</item>
    ///     </list>
    ///     <para>
    ///     The external member lookup delegate is only ever consulted for <c>&lt;inheritdoc /&gt;</c>
    ///     target resolution — i.e. when <paramref name="allowExternalLookup"/> is passed as <c>true</c>
    ///     by <see cref="ResolveInheritdocSource"/>'s two recursive call sites. Every top-level entry
    ///     point (<c>GetSummary</c>, <c>GetRemarks</c>, etc.) calls this method with the default
    ///     <c>false</c>, so a member that is simply undocumented locally is never satisfied by an
    ///     incidentally-colliding member ID in an externally referenced assembly's XML doc file.
    ///     </para>
    /// </remarks>
    /// <param name="memberId">The XML doc member identifier to resolve.</param>
    /// <param name="visited">Set of member IDs visited on the current resolution path; updated in-place.</param>
    /// <param name="allowExternalLookup">
    ///     Whether a local miss may fall back to the injected external member lookup delegate.
    ///     Only <see cref="ResolveInheritdocSource"/>'s recursive calls (resolving an
    ///     <c>&lt;inheritdoc /&gt;</c> target) pass <c>true</c>; all top-level entry points use the
    ///     default <c>false</c> so external documentation is never attributed to an unrelated,
    ///     merely-undocumented local member.
    /// </param>
    /// <returns>
    ///     The resolved member element (possibly synthetic when a path filter is applied), or
    ///     <c>null</c> when the member is absent, a cycle is detected, or no valid target is found.
    /// </returns>
    private XElement? ResolveMemberElement(string memberId, HashSet<string> visited, bool allowExternalLookup = false)
    {
        // Cycle detection: stop if this ID has already been visited on the current resolution path
        if (!visited.Add(memberId))
        {
            return null;
        }

        if (!_members.TryGetValue(memberId, out var member))
        {
            // Not found locally — fall back to the external resolver (e.g. a referenced
            // NuGet assembly's own XML doc file) only when explicitly permitted (i.e. this
            // call is resolving an <inheritdoc/> target). Top-level lookups for a member
            // that is simply undocumented locally must not be satisfied by an incidentally
            // colliding external member ID.
            member = allowExternalLookup ? _externalMemberLookup?.Invoke(memberId) : null;
            if (member == null)
            {
                return null;
            }
        }

        var inheritdoc = member.Element("inheritdoc");
        if (inheritdoc == null)
        {
            // No inheritdoc — return the member element directly
            return member;
        }

        var source = ResolveInheritdocSource(memberId, inheritdoc, visited);
        if (source == null)
        {
            return null;
        }

        var path = inheritdoc.Attribute("path")?.Value;
        return string.IsNullOrWhiteSpace(path)
            // Absent or whitespace path — treat as no filter and return the full resolved source
            ? source
            : ApplyInheritdocPathFilter(source, path);
    }

    /// <summary>
    ///     Determines the source member for an <c>&lt;inheritdoc /&gt;</c> element: an explicit
    ///     <c>cref</c> target takes priority, otherwise each candidate in the injected inheritance
    ///     chain is tried in priority order.
    /// </summary>
    /// <remarks>
    ///     The bare (<c>cref</c>-less) branch below looks up <paramref name="memberId"/> directly
    ///     in <c>_inheritanceChain</c> and does not itself know or care whether that ID names a
    ///     primary-assembly or an externally-resolved member (see the class-level remarks): if the
    ///     chain has an entry, resolution continues; if not, this method returns <c>null</c> for
    ///     that hop. Because <c>DotNetGenerator</c> populates the chain recursively for resolvable
    ///     external base types/interfaces, a chain entry is commonly present even for an
    ///     externally-resolved member, so a bare <c>&lt;inheritdoc /&gt;</c> can continue across
    ///     more than one external hop when those further base types are themselves resolvable. An
    ///     explicit <c>cref</c> at any hop is unaffected either way, since the branch above
    ///     recurses directly. Both recursive calls below pass <c>allowExternalLookup: true</c>
    ///     because they are, by definition, resolving an <c>&lt;inheritdoc /&gt;</c> target rather
    ///     than performing a top-level lookup.
    /// </remarks>
    /// <param name="memberId">The member ID that carries the <c>&lt;inheritdoc /&gt;</c> element.</param>
    /// <param name="inheritdoc">The <c>&lt;inheritdoc /&gt;</c> element.</param>
    /// <param name="visited">Set of member IDs visited on the current resolution path.</param>
    /// <returns>The resolved source element, or <c>null</c> when no valid target is found.</returns>
    private XElement? ResolveInheritdocSource(string memberId, XElement inheritdoc, HashSet<string> visited)
    {
        var cref = inheritdoc.Attribute("cref")?.Value;
        if (string.IsNullOrWhiteSpace(cref))
        {
            cref = null;
        }

        if (cref != null)
        {
            // Explicit cref target — recurse in case the target itself also inherits. This is
            // resolving an inheritdoc target, so external lookup is permitted.
            return ResolveMemberElement(cref, visited, allowExternalLookup: true);
        }

        if (_inheritanceChain == null || !_inheritanceChain.TryGetValue(memberId, out var targets))
        {
            return null;
        }

        // Bare inheritdoc — try each candidate in priority order, stop at first hit.
        // Use a branch-local copy of visited for each candidate so that failed
        // traversals in one branch do not poison the visited set seen by sibling
        // candidates in the same priority list.
        foreach (var target in targets)
        {
            var branchVisited = new HashSet<string>(visited, StringComparer.Ordinal);
            var source = ResolveMemberElement(target, branchVisited, allowExternalLookup: true);
            if (source != null)
            {
                return source;
            }
        }

        return null;
    }

    /// <summary>
    ///     Applies an <c>&lt;inheritdoc path="..."/&gt;</c> XPath filter to <paramref name="source"/>
    ///     and wraps matching nodes in a synthetic <c>&lt;member&gt;</c> element.
    /// </summary>
    /// <param name="source">The resolved inheritdoc source element.</param>
    /// <param name="path">The XPath expression from the <c>path</c> attribute.</param>
    /// <returns>
    ///     A synthetic <c>&lt;member&gt;</c> element wrapping the matched nodes, or <c>null</c>
    ///     when the XPath expression is invalid or matches no nodes.
    /// </returns>
    private static XElement? ApplyInheritdocPathFilter(XElement source, string path)
    {
        // Guard against invalid XPath expressions in the XML doc file — degrade gracefully to null
        // rather than crashing documentation generation.
        List<XElement> matched;
        try
        {
            matched = source.XPathSelectElements(path).ToList();
        }
        catch (Exception ex) when (ex is System.Xml.XPath.XPathException or ArgumentException)
        {
            return null;
        }

        if (matched.Count == 0)
        {
            return null;
        }

        var synthetic = new XElement("member");
        foreach (var el in matched)
        {
            synthetic.Add(new XElement(el));
        }

        return synthetic;
    }

    /// <summary>
    ///     Extracts the full (potentially multi-line) text content from <paramref name="element"/>,
    ///     normalizes whitespace, and returns <c>null</c> when the result is empty.
    /// </summary>
    /// <remarks>
    ///     Creates a local <c>codeBlocks</c> placeholder map (see <see cref="RegisterCodeBlockPlaceholder"/>)
    ///     so that any fenced Markdown code block produced for a nested <c>&lt;code&gt;</c> element
    ///     survives <see cref="NormalizeDocumentationText"/>'s per-line whitespace collapsing and
    ///     blank-line-run collapsing intact, then restores the real content via
    ///     <see cref="RestoreCodeBlockPlaceholders"/> immediately before returning. This method and
    ///     <see cref="GetSingleLineDocumentationText"/> are the only two call sites that supply a
    ///     non-<see langword="null"/> map; every other caller of
    ///     <see cref="AppendNodeText(StringBuilder, IEnumerable{XNode}, bool, Dictionary{string, string}?, CrefLinkContext?)"/>
    ///     is eventually squashed through <see cref="NormalizeSingleLine"/> directly (not via
    ///     <see cref="GetSingleLineDocumentationText"/>'s protected path), where a fenced block would
    ///     never be valid, so those callers deliberately keep passing <see langword="null"/>.
    /// </remarks>
    /// <param name="element">The XML element whose text content to extract, or <c>null</c>.</param>
    /// <param name="linkContext">See <see cref="GetSummary(string)"/>.</param>
    /// <returns>Normalized text, or <c>null</c> when the element is absent or empty.</returns>
    private static string? GetDocumentationText(XElement? element, CrefLinkContext? linkContext = null)
    {
        if (element == null)
        {
            return null;
        }

        var codeBlocks = new Dictionary<string, string>(StringComparer.Ordinal);
        var builder = new StringBuilder();
        AppendNodeText(builder, element.Nodes(), singleLine: false, codeBlocks, linkContext);

        // Escape heading syntax while code blocks and code spans are still placeholders, so code
        // is never touched and no prose line becomes a heading the page's anchors do not know
        var prose = MarkdownEscaper.EscapeHeadingSyntax(NormalizeDocumentationText(builder.ToString()));
        var text = RestoreCodeBlockPlaceholders(prose, codeBlocks);
        return text.Length == 0 ? null : text;
    }

    /// <summary>
    ///     Builds documentation text from <paramref name="element"/> and normalizes it to a
    ///     single line by collapsing all non-empty trimmed lines into one space-separated string.
    /// </summary>
    /// <remarks>
    ///     An inline <c>&lt;code&gt;</c> span's content is protected from <see cref="NormalizeSingleLine"/>'s
    ///     whitespace collapsing via the same placeholder mechanism <see cref="GetDocumentationText"/>
    ///     uses for fenced blocks (see <see cref="RegisterCodeBlockPlaceholder"/>), so significant
    ///     internal spacing inside a code span survives this single-line rendering too.
    /// </remarks>
    /// <param name="element">The XML element whose text content to extract, or <c>null</c>.</param>
    /// <param name="linkContext">See <see cref="GetSummary(string)"/>.</param>
    /// <returns>Single-line trimmed text, or <c>null</c> when the element is absent or empty.</returns>
    private static string? GetSingleLineDocumentationText(XElement? element, CrefLinkContext? linkContext = null)
    {
        if (element == null)
        {
            return null;
        }

        var codeBlocks = new Dictionary<string, string>(StringComparer.Ordinal);
        var builder = new StringBuilder();
        AppendNodeText(builder, element.Nodes(), singleLine: true, codeBlocks, linkContext);

        // A single line can only be an ATX heading (a summary written as a paragraph, or a list
        // item); escape it before the code spans are restored, so code is never touched
        var prose = MarkdownEscaper.EscapeHeadingSyntax(NormalizeSingleLine(builder.ToString()));
        var text = RestoreCodeBlockPlaceholders(prose, codeBlocks);
        return text.Length == 0 ? null : text;
    }

    /// <summary>
    ///     Iterates <paramref name="nodes"/> and appends each node's text representation
    ///     to <paramref name="builder"/>, dispatching XML elements to
    ///     <see cref="AppendElementText"/>.
    /// </summary>
    /// <param name="builder">The string builder that accumulates the output text.</param>
    /// <param name="nodes">The sequence of XML nodes to process.</param>
    /// <param name="singleLine">
    ///     When <see langword="true"/>, block-level content such as <c>&lt;list&gt;</c> renders as
    ///     inline numbered markers suitable for a single-line summary/table-cell context instead
    ///     of real multi-line Markdown. Defaults to <see langword="false"/> so existing callers
    ///     (remarks, examples, nested list items) keep their current multi-line rendering.
    /// </param>
    /// <param name="codeBlocks">
    ///     Optional placeholder map used to protect fenced Markdown code blocks (produced for
    ///     multi-line <c>&lt;code&gt;</c> elements) and inline code spans from later whitespace
    ///     normalization. Only <see cref="GetDocumentationText"/> and
    ///     <see cref="GetSingleLineDocumentationText"/> supply a non-<see langword="null"/> map;
    ///     every other caller passes <see langword="null"/>, which forces <c>&lt;code&gt;</c>
    ///     elements to always render as an unprotected inline span instead of a fenced block (see
    ///     <see cref="AppendCodeElementText"/>).
    /// </param>
    /// <param name="linkContext">See <see cref="GetSummary(string)"/>.</param>
    private static void AppendNodeText(
        StringBuilder builder,
        IEnumerable<XNode> nodes,
        bool singleLine = false,
        Dictionary<string, string>? codeBlocks = null,
        CrefLinkContext? linkContext = null)
    {
        foreach (var node in nodes)
        {
            switch (node)
            {
                case XText text:
                    AppendTextNode(builder, text);
                    break;
                case XElement element:
                    AppendElementText(builder, element, singleLine, codeBlocks, linkContext);
                    break;
            }
        }
    }

    /// <summary>
    ///     Appends a single node's text representation to <paramref name="builder"/>,
    ///     dispatching XML elements to <see cref="AppendElementText"/>.
    ///     Avoids allocating an array when only one node needs to be processed.
    /// </summary>
    /// <param name="builder">The string builder that accumulates the output text.</param>
    /// <param name="node">The single XML node to process.</param>
    /// <param name="singleLine">See <see cref="AppendNodeText(StringBuilder, IEnumerable{XNode}, bool, Dictionary{string, string}?, CrefLinkContext?)"/>.</param>
    /// <param name="codeBlocks">See <see cref="AppendNodeText(StringBuilder, IEnumerable{XNode}, bool, Dictionary{string, string}?, CrefLinkContext?)"/>.</param>
    /// <param name="linkContext">See <see cref="GetSummary(string)"/>.</param>
    private static void AppendNodeText(
        StringBuilder builder,
        XNode node,
        bool singleLine = false,
        Dictionary<string, string>? codeBlocks = null,
        CrefLinkContext? linkContext = null)
    {
        switch (node)
        {
            case XText text:
                AppendTextNode(builder, text);
                break;
            case XElement element:
                AppendElementText(builder, element, singleLine, codeBlocks, linkContext);
                break;
        }
    }

    /// <summary>
    ///     Appends the text of an XML text node to <paramref name="builder"/>, escaped with
    ///     <see cref="EscapeXmlText"/>.
    /// </summary>
    /// <remarks>
    ///     The documentation file is loaded with whitespace preserved, so the space between two inline
    ///     elements (<c>&lt;c&gt;a&lt;/c&gt; &lt;c&gt;b&lt;/c&gt;</c>, two adjacent <c>&lt;see&gt;</c>
    ///     references) arrives as a whitespace-only text node and is kept: the normalizers then turn
    ///     it into one space, or into a line break when it holds one. Such a node adds nothing when the
    ///     output already ends a line — after a <c>&lt;para&gt;</c>, a list, a <c>&lt;br/&gt;</c>, or a
    ///     fenced code block — so the indentation between two paragraphs of the file never becomes an
    ///     extra blank line. Text with any other character is always appended in full.
    /// </remarks>
    /// <param name="builder">The string builder that accumulates the output text.</param>
    /// <param name="text">The text node to append.</param>
    private static void AppendTextNode(StringBuilder builder, XText text)
    {
        var value = text.Value;
        if (string.IsNullOrWhiteSpace(value) && builder.Length > 0 && builder[^1] == '\n')
        {
            return;
        }

        builder.Append(EscapeXmlText(value));
    }

    /// <summary>
    ///     Returns the text of an XML text node (or an explicit <c>&lt;see&gt;</c> label) with the
    ///     characters that would turn it into raw HTML or a character reference backslash-escaped,
    ///     so it renders as the characters the author wrote.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Doc text is Markdown, but an XML documentation file can only hold <c>&lt;</c> and
    ///         <c>&amp;</c> in text as the references <c>&amp;lt;</c> and <c>&amp;amp;</c>, so every
    ///         such character the parser returns was written by the author as a literal character:
    ///         <c>List&amp;lt;T&amp;gt;</c> means the text <c>List&lt;T&gt;</c>, which GitHub would
    ///         otherwise drop as an unknown HTML tag, and <c>&amp;lt;h2&amp;gt;</c> would become a raw
    ///         HTML heading that takes a heading id the emitter never registered. Every <c>&lt;</c>
    ///         and <c>&gt;</c> gets a backslash (as in names, see
    ///         <see cref="MarkdownEscaper.EscapeCompact"/>), and an <c>&amp;</c> gets one only when it
    ///         starts a character reference (<c>&amp;name;</c>, <c>&amp;#35;</c>, <c>&amp;#x23;</c>),
    ///         so <c>A &amp; B</c> and <c>&amp;&amp;</c> stay readable. Every other character, including
    ///         Markdown emphasis, links, and code spans written in the text, is kept as Markdown.
    ///     </para>
    ///     <para>
    ///         Applied once, to text nodes only: code (<c>&lt;c&gt;</c>, <c>&lt;code&gt;</c>), names in
    ///         code spans, and cref labels built from identifiers are rendered elsewhere and never pass
    ///         through here. Pure and thread-safe.
    ///     </para>
    /// </remarks>
    /// <param name="text">The decoded text of the node. Not null.</param>
    /// <returns>The text with its angle brackets and reference-starting ampersands escaped.</returns>
    private static string EscapeXmlText(string text)
    {
        // Most text has no angle bracket or ampersand, so it is returned without copying
        if (text.AsSpan().IndexOfAny('<', '>', '&') < 0)
        {
            return text;
        }

        var builder = new StringBuilder(text.Length + 8);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c is '<' or '>' || (c == '&' && StartsCharacterReference(text, i)))
            {
                builder.Append('\\');
            }

            builder.Append(c);
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Determines whether the <c>&amp;</c> at <paramref name="index"/> starts a Markdown character
    ///     reference: an entity name, a decimal reference, or a hexadecimal reference, closed by
    ///     <c>;</c>.
    /// </summary>
    /// <param name="text">The text being escaped.</param>
    /// <param name="index">The index of an <c>&amp;</c> in <paramref name="text"/>.</param>
    /// <returns>
    ///     <see langword="true"/> for <c>&amp;</c> followed by an ASCII letter and up to 31 more
    ///     letters or digits, by <c>#</c> and 1 to 7 digits, or by <c>#x</c> (or <c>#X</c>) and 1 to 6
    ///     hexadecimal digits, then <c>;</c>.
    /// </returns>
    /// <remarks>
    ///     The limits are the CommonMark reference lengths; a name that is not a real HTML entity is
    ///     still escaped, which only adds a backslash that does not show.
    /// </remarks>
    private static bool StartsCharacterReference(string text, int index)
    {
        var i = index + 1;
        if (i < text.Length && text[i] == '#')
        {
            // A numeric reference: decimal digits, or x and hexadecimal digits
            i++;
            var hex = i < text.Length && text[i] is 'x' or 'X';
            if (hex)
            {
                i++;
            }

            var digitsStart = i;
            while (i < text.Length && (hex ? char.IsAsciiHexDigit(text[i]) : char.IsAsciiDigit(text[i])))
            {
                i++;
            }

            var digits = i - digitsStart;
            return digits >= 1 && digits <= (hex ? 6 : 7) && i < text.Length && text[i] == ';';
        }

        // An entity name: an ASCII letter, then letters or digits
        if (i >= text.Length || !char.IsAsciiLetter(text[i]))
        {
            return false;
        }

        var nameStart = i;
        while (i < text.Length && char.IsAsciiLetterOrDigit(text[i]))
        {
            i++;
        }

        return i - nameStart <= 32 && i < text.Length && text[i] == ';';
    }

    /// <summary>
    ///     Appends the text representation of a single XML element to <paramref name="builder"/>,
    ///     applying element-specific rendering rules for inline references, parameter references,
    ///     inline code, paragraphs, and generic XML elements.
    /// </summary>
    /// <param name="builder">The string builder that accumulates the output text.</param>
    /// <param name="element">The XML element to render.</param>
    /// <param name="singleLine">See <see cref="AppendNodeText(StringBuilder, IEnumerable{XNode}, bool, Dictionary{string, string}?, CrefLinkContext?)"/>.</param>
    /// <param name="codeBlocks">See <see cref="AppendNodeText(StringBuilder, IEnumerable{XNode}, bool, Dictionary{string, string}?, CrefLinkContext?)"/>.</param>
    /// <param name="linkContext">See <see cref="GetSummary(string)"/>.</param>
    private static void AppendElementText(
        StringBuilder builder,
        XElement element,
        bool singleLine = false,
        Dictionary<string, string>? codeBlocks = null,
        CrefLinkContext? linkContext = null)
    {
        switch (element.Name.LocalName)
        {
            case "see":
            case "seealso":
                builder.Append(GetInlineReferenceText(element, linkContext));
                break;
            case "paramref":
            case "typeparamref":
                // Render parameter and type-parameter references as inline code, like <c>
                var referencedName = element.Attribute("name")?.Value;
                if (!string.IsNullOrWhiteSpace(referencedName))
                {
                    AppendMarkdownCodeSpan(builder, referencedName);
                }

                break;
            case "para":
                // A <para> is a paragraph of its own: a blank line on both sides keeps it apart from
                // the prose and the other paragraphs around it (NormalizeDocumentationText collapses
                // adjacent separators, so an empty <para/> or a <para> next to a list or code block
                // still leaves one blank line). A single line cannot hold a paragraph break, so there
                // the paragraphs are separated by one space, like repeated <summary> elements.
                var paragraphBreak = singleLine ? SingleLineSeparator : ParagraphSeparator;
                builder.Append(paragraphBreak);
                AppendNodeText(builder, element.Nodes(), singleLine, codeBlocks, linkContext);
                builder.Append(paragraphBreak);
                break;
            case "c":
                // Render inline code in backticks so markdown consumers display it as
                // monospace text — matches the intent of <c> in XML documentation.
                // Normalize to a single line to prevent stray whitespace or line breaks
                // inside the element from leaking into the backtick span. Skip empty or
                // whitespace-only elements entirely to avoid emitting stray backtick pairs.
                var inlineCode = NormalizeSingleLine(element.Value);
                if (inlineCode.Length > 0)
                {
                    AppendMarkdownCodeSpan(builder, inlineCode);
                }

                break;
            case "br":
                // A <br/> marks an explicit paragraph break. Emit a blank-line separator so
                // the surrounding text renders as two distinct Markdown paragraphs rather than
                // being silently dropped; NormalizeDocumentationText's blank-line-run collapsing
                // keeps runs of several <br/> tags from producing more than one blank line.
                builder.Append("\n\n");
                break;
            case "code":
                AppendCodeElementText(builder, element, singleLine, codeBlocks);
                break;
            case "list":
                AppendListText(builder, element, singleLine, linkContext);
                break;
            case "b":
            case "strong":
                AppendEmphasisElementText(builder, element, "**", singleLine, codeBlocks, linkContext);
                break;
            case "i":
            case "em":
                AppendEmphasisElementText(builder, element, "*", singleLine, codeBlocks, linkContext);
                break;
            case "a" when !string.IsNullOrWhiteSpace(element.Attribute("href")?.Value):
                // An HTML anchor becomes a Markdown link, like <see href>
                builder.Append(FormatHrefLink(element, element.Attribute("href")!.Value));
                break;
            default:
                AppendNodeText(builder, element.Nodes(), singleLine, codeBlocks, linkContext);
                break;
        }
    }

    /// <summary>
    ///     Appends the rendering of a bold (<c>&lt;b&gt;</c>/<c>&lt;strong&gt;</c>) or italic
    ///     (<c>&lt;i&gt;</c>/<c>&lt;em&gt;</c>) element wrapped in Markdown emphasis markers.
    /// </summary>
    /// <remarks>
    ///     Leading and trailing whitespace of the rendered content is moved outside the markers so
    ///     the output is valid Markdown. Markers are omitted when the content is empty, when the
    ///     element is nested inside an element of the same emphasis family, when the content
    ///     spans a paragraph break or contains a code-block placeholder, or when the content
    ///     starts or ends with an asterisk.
    /// </remarks>
    /// <param name="builder">The string builder that accumulates the output text.</param>
    /// <param name="element">The emphasis element to render.</param>
    /// <param name="marker">The Markdown emphasis marker (<c>**</c> or <c>*</c>).</param>
    /// <param name="singleLine">See <see cref="AppendNodeText(StringBuilder, IEnumerable{XNode}, bool, Dictionary{string, string}?, CrefLinkContext?)"/>.</param>
    /// <param name="codeBlocks">See <see cref="AppendNodeText(StringBuilder, IEnumerable{XNode}, bool, Dictionary{string, string}?, CrefLinkContext?)"/>.</param>
    /// <param name="linkContext">See <see cref="GetSummary(string)"/>.</param>
    private static void AppendEmphasisElementText(
        StringBuilder builder,
        XElement element,
        string marker,
        bool singleLine,
        Dictionary<string, string>? codeBlocks,
        CrefLinkContext? linkContext)
    {
        var inner = new StringBuilder();
        AppendNodeText(inner, element.Nodes(), singleLine, codeBlocks, linkContext);
        var rendered = inner.ToString();

        // Avoid nested markers of the same emphasis family (e.g. <b><strong>x</strong></b>)
        var family = marker.Length;
        var nested = element.Ancestors().Any(a => GetEmphasisMarkerLength(a.Name.LocalName) == family);
        var core = rendered.Trim();
        if (nested || core.Length == 0 || core.Contains('\u0001') || core.Contains("\n\n")
            || StartsOrEndsWithConflictingAsterisk(core, marker))
        {
            builder.Append(rendered);
            return;
        }

        var lead = rendered[..(rendered.Length - rendered.TrimStart().Length)];
        var trail = rendered[rendered.TrimEnd().Length..];
        builder.Append(lead).Append(marker).Append(core).Append(marker).Append(trail);
    }

    /// <summary>
    ///     Determines whether wrapping <paramref name="core"/> in <paramref name="marker"/> would be ambiguous.
    /// </summary>
    /// <remarks>
    ///     Content wrapped in exactly the other emphasis family (e.g. <c>*x*</c> inside bold, or
    ///     <c>**x**</c> inside italic) is safe to wrap, producing <c>***x***</c>. Any other leading or
    ///     trailing asterisk is treated as a conflict.
    /// </remarks>
    /// <param name="core">The trimmed rendered content.</param>
    /// <param name="marker">The marker about to be applied.</param>
    /// <returns><see langword="true"/> when the content must be left unwrapped.</returns>
    private static bool StartsOrEndsWithConflictingAsterisk(string core, string marker)
    {
        var otherLength = marker.Length == 2 ? 1 : 2;
        var other = new string('*', otherLength);
        var wrapped = core.Length > 2 * otherLength
            && core.StartsWith(other, StringComparison.Ordinal) && core.EndsWith(other, StringComparison.Ordinal)
            && core[otherLength] != '*' && core[^(otherLength + 1)] != '*';
        if (wrapped)
        {
            return false;
        }

        return core.StartsWith('*') || core.EndsWith('*');
    }

    /// <summary>Returns the emphasis marker length (2 for bold, 1 for italic) of an element name, or 0.</summary>
    /// <param name="name">The element local name.</param>
    /// <returns>The marker length, or 0 when the element is not an emphasis element.</returns>
    private static int GetEmphasisMarkerLength(string name) => name switch
    {
        "b" or "strong" => 2,
        "i" or "em" => 1,
        _ => 0
    };

    /// <summary>
    ///     Appends the rendering of a <c>&lt;code&gt;</c> element to <paramref name="builder"/>,
    ///     choosing between a fenced Markdown code block and an inline code span.
    /// </summary>
    /// <remarks>
    ///     The content is dedented via <see cref="DedentCode"/> first; whitespace-only content
    ///     contributes nothing, mirroring the empty-skip guard already used for <c>&lt;c&gt;</c>.
    ///     A fenced block is only ever produced when <paramref name="singleLine"/> is
    ///     <see langword="false"/>, <paramref name="codeBlocks"/> is non-<see langword="null"/>
    ///     (i.e. only from <see cref="GetDocumentationText"/>), <em>and</em> the dedented content
    ///     spans multiple lines; every other caller — including table-cell contexts
    ///     (<see cref="GetSingleLineDocumentationText"/>, whose callers such as
    ///     <see cref="GetParams(string)"/> and <see cref="GetExceptionDetails"/> feed raw Markdown table
    ///     rows where an embedded literal newline would corrupt the table), nested list items
    ///     (<see cref="RenderInlineElement"/>), and <c>&lt;example&gt;</c> mixed prose
    ///     (<see cref="BuildMixedExampleParts"/>) — always takes the inline-span branch instead,
    ///     because a fenced block's literal backtick fences and newlines would otherwise corrupt
    ///     that single-line/table-cell output. Whenever <paramref name="codeBlocks"/> is supplied
    ///     (fenced block or inline span alike), the rendered content is registered under a
    ///     placeholder token (see <see cref="RegisterCodeBlockPlaceholder"/>) so it survives the
    ///     caller's subsequent whitespace normalization (<see cref="NormalizeDocumentationText"/> or
    ///     <see cref="NormalizeSingleLine"/>) with its significant internal whitespace intact; when
    ///     no map is supplied (nested list items, mixed example prose), the span is appended
    ///     directly and remains subject to the same whitespace-collapsing limitation <c>&lt;c&gt;</c>
    ///     already has in those contexts.
    /// </remarks>
    /// <param name="builder">The string builder that accumulates the output text.</param>
    /// <param name="element">The <c>&lt;code&gt;</c> element to render.</param>
    /// <param name="singleLine">See <see cref="AppendNodeText(StringBuilder, IEnumerable{XNode}, bool, Dictionary{string, string}?, CrefLinkContext?)"/>.</param>
    /// <param name="codeBlocks">See <see cref="AppendNodeText(StringBuilder, IEnumerable{XNode}, bool, Dictionary{string, string}?, CrefLinkContext?)"/>.</param>
    private static void AppendCodeElementText(
        StringBuilder builder,
        XElement element,
        bool singleLine,
        Dictionary<string, string>? codeBlocks)
    {
        var dedented = DedentCode(element.Value);
        if (dedented.Length == 0)
        {
            return;
        }

        if (!singleLine && codeBlocks != null && dedented.Contains('\n'))
        {
            var fence = new string('`', Math.Max(3, ComputeFenceLength(dedented)));
            var fencedBlock = $"{fence}{GetCodeLanguage(element)}\n{dedented}\n{fence}";
            builder.Append("\n\n");
            builder.Append(RegisterCodeBlockPlaceholder(codeBlocks, fencedBlock));
            builder.Append("\n\n");
            return;
        }

        // Single-line context, or no embedded newline — always fall back to an inline code
        // span, flattening any embedded newlines first. Unlike NormalizeSingleLine (used for
        // surrounding prose), this must NOT collapse each line's internal whitespace runs: the
        // content is code, where significant spacing (alignment, multiple spaces, tabs) must
        // survive flattening into one line, with only line-boundary whitespace trimmed and lines
        // joined by a single space.
        var inline = dedented.Contains('\n') ? FlattenCodeToSingleLine(dedented) : dedented;
        if (inline.Length == 0)
        {
            return;
        }

        if (codeBlocks != null)
        {
            // Protect the span's significant internal whitespace from the caller's outer
            // whitespace-collapsing normalization by routing it through the same placeholder
            // mechanism used for fenced blocks.
            var spanBuilder = new StringBuilder();
            AppendMarkdownCodeSpan(spanBuilder, inline);
            builder.Append(RegisterCodeBlockPlaceholder(codeBlocks, spanBuilder.ToString()));
            return;
        }

        AppendMarkdownCodeSpan(builder, inline);
    }

    /// <summary>
    ///     Registers <paramref name="content"/> under a new unique placeholder token in
    ///     <paramref name="codeBlocks"/> and returns the token.
    /// </summary>
    /// <remarks>
    ///     The token is built from a non-whitespace control character (<c>\u0001</c>), a fixed
    ///     literal prefix, and a running counter, so it is immune to <see cref="CollapseWhitespace"/>
    ///     (which only touches whitespace runs) and to <c>Trim()</c> (it neither starts nor ends
    ///     with whitespace), and occupies a single line (contains no <c>\n</c>) so it passes through
    ///     <see cref="NormalizeDocumentationText"/>'s per-line pipeline and blank-line-run collapsing
    ///     completely unchanged. <see cref="RestoreCodeBlockPlaceholders"/> substitutes the real
    ///     content back in once normalization has completed.
    /// </remarks>
    /// <param name="codeBlocks">The placeholder map to register the content into.</param>
    /// <param name="content">The real (fenced code block) content the token stands in for.</param>
    /// <returns>The placeholder token to append in place of <paramref name="content"/>.</returns>
    private static string RegisterCodeBlockPlaceholder(Dictionary<string, string> codeBlocks, string content)
    {
        var token = $"\u0001codeblock{codeBlocks.Count}\u0001";
        codeBlocks[token] = content;
        return token;
    }

    /// <summary>
    ///     Substitutes every placeholder token registered via
    ///     <see cref="RegisterCodeBlockPlaceholder"/> back to its real content in
    ///     <paramref name="text"/>.
    /// </summary>
    /// <param name="text">The normalized text that may contain placeholder tokens.</param>
    /// <param name="codeBlocks">The placeholder map populated during rendering.</param>
    /// <returns><paramref name="text"/> with every placeholder token replaced by its real content.</returns>
    private static string RestoreCodeBlockPlaceholders(string text, Dictionary<string, string> codeBlocks)
    {
        if (codeBlocks.Count == 0)
        {
            return text;
        }

        foreach (var (token, content) in codeBlocks)
        {
            text = text.Replace(token, content, StringComparison.Ordinal);
        }

        return text;
    }

    /// <summary>
    ///     Appends a Markdown rendering of a <c>&lt;list&gt;</c> element to
    ///     <paramref name="builder"/>, dispatching on the <c>type</c> attribute
    ///     (<c>bullet</c>, <c>number</c>, or <c>table</c>; defaulting to <c>bullet</c>).
    /// </summary>
    /// <remarks>
    ///     In multi-line mode (<paramref name="singleLine"/> is <see langword="false"/>) the
    ///     rendered block is wrapped in blank lines so that, after
    ///     <see cref="NormalizeDocumentationText"/> trims the string boundaries and
    ///     <c>FileMarkdownWriter.WriteParagraph</c> writes it verbatim, the list is
    ///     separated from surrounding prose and renders as valid CommonMark. Nested
    ///     inline elements inside <c>&lt;term&gt;</c>/<c>&lt;description&gt;</c>/<c>&lt;item&gt;</c>
    ///     (such as <c>&lt;c&gt;</c>, <c>&lt;see&gt;</c>, and <c>&lt;paramref&gt;</c>) are rendered
    ///     via the existing <see cref="AppendNodeText(StringBuilder, IEnumerable{XNode}, bool, Dictionary{string, string}?, CrefLinkContext?)"/> dispatch.
    ///     In single-line mode (used for table cells and <see cref="GetSummary(string)"/>), a real
    ///     multi-line list would be collapsed into unreadable run-together text by
    ///     <see cref="NormalizeSingleLine"/>, so the list instead renders inline as numbered
    ///     markers — e.g. <c>(1) item one (2) item two</c> — for every list <c>type</c>
    ///     (<c>bullet</c>, <c>number</c>, and <c>table</c> alike).
    /// </remarks>
    /// <param name="builder">The string builder that accumulates the output text.</param>
    /// <param name="element">The <c>&lt;list&gt;</c> element to render.</param>
    /// <param name="singleLine">
    ///     When <see langword="true"/>, renders the list as inline numbered markers instead of a
    ///     real multi-line Markdown block.
    /// </param>
    /// <param name="linkContext">See <see cref="GetSummary(string, CrefLinkContext?)"/>.</param>
    private static void AppendListText(StringBuilder builder, XElement element, bool singleLine, CrefLinkContext? linkContext = null)
    {
        if (singleLine)
        {
            AppendInlineMarkerList(builder, element, linkContext);
            return;
        }

        var listType = element.Attribute("type")?.Value;

        // Separate the list block from any preceding prose so Markdown treats it as a
        // distinct block; NormalizeDocumentationText preserves the internal blank line.
        builder.Append("\n\n");

        switch (listType)
        {
            case "table":
                AppendTableList(builder, element, linkContext);
                break;
            case "number":
                AppendMarkerList(builder, element, ordered: true, linkContext);
                break;
            default:
                // "bullet", absent, or any unknown type renders as a bullet list
                AppendMarkerList(builder, element, ordered: false, linkContext);
                break;
        }

        // Separate the list block from any following prose
        builder.Append("\n\n");
    }

    /// <summary>
    ///     Appends an inline, single-line rendering of a <c>&lt;list&gt;</c> element's
    ///     <c>&lt;item&gt;</c> children to <paramref name="builder"/> as numbered markers, e.g.
    ///     <c>(1) item one (2) item two</c>.
    /// </summary>
    /// <remarks>
    ///     Used wherever a real multi-line Markdown list cannot be rendered — table cells and the
    ///     single-line <see cref="GetSummary(string)"/> path — because the surrounding normalizer collapses
    ///     newlines into spaces, which would otherwise run every item together with no separation.
    ///     Applied uniformly regardless of the list's <c>type</c> attribute (<c>bullet</c>,
    ///     <c>number</c>, or <c>table</c>) since none of them can express real block structure
    ///     inline; term/description items reuse <see cref="RenderTermDescription"/> and
    ///     <see cref="FormatTermDescription"/> so inline content (<c>&lt;c&gt;</c>, <c>&lt;see&gt;</c>,
    ///     <c>&lt;paramref&gt;</c>) and term/description pairing render identically to the
    ///     multi-line path. A <c>&lt;listheader&gt;</c>, when present, is rendered first (bolded,
    ///     matching the multi-line <see cref="AppendMarkerList"/> path) so a <c>type="table"</c>
    ///     list's column labels are not silently dropped in this compact representation.
    /// </remarks>
    /// <param name="builder">The string builder that accumulates the output text.</param>
    /// <param name="element">The <c>&lt;list&gt;</c> element whose items to render.</param>
    /// <param name="linkContext">See <see cref="GetSummary(string, CrefLinkContext?)"/>.</param>
    private static void AppendInlineMarkerList(StringBuilder builder, XElement element, CrefLinkContext? linkContext = null)
    {
        var itemTexts = element.Elements("item")
            .Select(item => FormatTermDescription(RenderTermDescription(item, linkContext)))
            .Where(text => text.Length > 0)
            .ToList();

        var header = element.Element("listheader");
        var headerText = header != null ? FormatListHeaderText(RenderTermDescription(header, linkContext)) : string.Empty;

        if (itemTexts.Count == 0 && headerText.Length == 0)
        {
            return;
        }

        // Surround with spaces so the inline list does not collide with adjacent prose once
        // the single-line normalizer collapses newlines
        builder.Append(' ');
        if (headerText.Length > 0)
        {
            // headerText is already fully bolded by FormatListHeaderText; wrapping it again in
            // "**...**" here would produce malformed Markdown.
            builder.Append(headerText);
            if (itemTexts.Count > 0)
            {
                builder.Append(' ');
            }
        }

        for (var i = 0; i < itemTexts.Count; i++)
        {
            if (i > 0)
            {
                builder.Append(' ');
            }

            builder.Append('(').Append(i + 1).Append(") ").Append(itemTexts[i]);
        }

        builder.Append(' ');
    }

    /// <summary>
    ///     Appends a bullet (<c>-</c>) or numbered (<c>1.</c>) Markdown list for the
    ///     <c>&lt;item&gt;</c> children of <paramref name="element"/>.
    /// </summary>
    /// <param name="builder">The string builder that accumulates the output text.</param>
    /// <param name="element">The <c>&lt;list&gt;</c> element whose items to render.</param>
    /// <param name="ordered"><see langword="true"/> for a numbered list; <see langword="false"/> for a bullet list.</param>
    /// <param name="linkContext">See <see cref="GetSummary(string, CrefLinkContext?)"/>.</param>
    private static void AppendMarkerList(StringBuilder builder, XElement element, bool ordered, CrefLinkContext? linkContext = null)
    {
        // A leading bold line is emitted for a <listheader> when present so header
        // context is not lost in a bullet/number list (which has no header row).
        var header = element.Element("listheader");
        if (header != null)
        {
            var headerText = FormatListHeaderText(RenderTermDescription(header, linkContext));
            if (headerText.Length > 0)
            {
                // headerText is already fully bolded by FormatListHeaderText; wrapping it again
                // in "**...**" here would produce malformed Markdown.
                builder.Append(headerText).Append("\n\n");
            }
        }

        var marker = ordered ? "1." : "-";
        foreach (var itemText in element.Elements("item").Select(item => FormatTermDescription(RenderTermDescription(item, linkContext))))
        {
            // Skip items that render to no text (for example an empty <description>) so no
            // stray "- "/"1. " marker line is emitted for an item with nothing to show
            if (string.IsNullOrWhiteSpace(itemText))
            {
                continue;
            }

            builder.Append(marker).Append(' ').Append(itemText).Append('\n');
        }
    }

    /// <summary>
    ///     Appends a Markdown table for the <c>&lt;item&gt;</c> children of
    ///     <paramref name="element"/>, using the <c>&lt;listheader&gt;</c> term/description as
    ///     column headers when present and <c>Term</c>/<c>Description</c> otherwise.
    /// </summary>
    /// <param name="builder">The string builder that accumulates the output text.</param>
    /// <param name="element">The <c>&lt;list&gt;</c> element whose items to render as table rows.</param>
    /// <param name="linkContext">See <see cref="GetSummary(string, CrefLinkContext?)"/>.</param>
    private static void AppendTableList(StringBuilder builder, XElement element, CrefLinkContext? linkContext = null)
    {
        var termHeader = "Term";
        var descriptionHeader = "Description";

        var header = element.Element("listheader");
        if (header != null)
        {
            var (headerTerm, headerDescription) = RenderTermDescription(header, linkContext);
            if (headerTerm.Length > 0)
            {
                termHeader = headerTerm;
            }

            if (headerDescription.Length > 0)
            {
                descriptionHeader = headerDescription;
            }
        }

        // Escape literal pipe characters in cell values so they do not break the table
        // structure in Markdown renderers. This mirrors FileMarkdownWriter.WriteTable and is
        // needed because rendered inline content (for example a <c>Flags.A | Flags.B</c> code
        // span or a nested table list) can legitimately contain pipe characters.
        builder.Append("| ").Append(EscapeTableCell(termHeader)).Append(" | ").Append(EscapeTableCell(descriptionHeader)).Append(" |\n");
        builder.Append("| --- | --- |\n");

        foreach (var item in element.Elements("item"))
        {
            var (term, description) = RenderTermDescription(item, linkContext);

            // Skip rows whose term and description both render empty so no blank table row is
            // emitted; the header row is always kept so the table structure remains valid
            if (string.IsNullOrWhiteSpace(term) && string.IsNullOrWhiteSpace(description))
            {
                continue;
            }

            builder.Append("| ").Append(EscapeTableCell(term)).Append(" | ").Append(EscapeTableCell(description)).Append(" |\n");
        }
    }

    /// <summary>
    ///     Escapes literal pipe (<c>|</c>) characters in a Markdown table cell value so they do
    ///     not break the table structure. Mirrors the escaping performed by
    ///     <c>FileMarkdownWriter.WriteTable</c>.
    /// </summary>
    /// <param name="cell">The rendered cell value to escape.</param>
    /// <returns>The cell value with every literal pipe replaced by <c>\|</c>.</returns>
    private static string EscapeTableCell(string cell)
    {
        return cell.Replace("|", @"\|", StringComparison.Ordinal);
    }

    /// <summary>
    ///     Renders the <c>&lt;term&gt;</c> and <c>&lt;description&gt;</c> of a list
    ///     <c>&lt;item&gt;</c> or <c>&lt;listheader&gt;</c> element to single-line text via the
    ///     inline-element dispatch. When neither child is present, the element's own inline
    ///     content is returned as the term.
    /// </summary>
    /// <param name="element">The <c>&lt;item&gt;</c> or <c>&lt;listheader&gt;</c> element.</param>
    /// <param name="linkContext">See <see cref="GetSummary(string, CrefLinkContext?)"/>.</param>
    /// <returns>A tuple of the rendered term and description; either may be empty.</returns>
    private static (string Term, string Description) RenderTermDescription(XElement element, CrefLinkContext? linkContext = null)
    {
        var term = element.Element("term");
        var description = element.Element("description");

        // A bare item (no <term>/<description>) contributes its inline content as the term
        if (term == null && description == null)
        {
            return (RenderInlineElement(element, linkContext), string.Empty);
        }

        return (
            term != null ? RenderInlineElement(term, linkContext) : string.Empty,
            description != null ? RenderInlineElement(description, linkContext) : string.Empty);
    }

    /// <summary>
    ///     Combines a rendered term and description into a single-line item string:
    ///     <c>**term** — description</c> when both are present, otherwise whichever is present.
    /// </summary>
    /// <param name="parts">The rendered term and description.</param>
    /// <returns>The combined single-line item text.</returns>
    private static string FormatTermDescription((string Term, string Description) parts)
    {
        var (term, description) = parts;
        if (term.Length > 0 && description.Length > 0)
        {
            return $"**{term}** — {description}";
        }

        return term.Length > 0 ? term : description;
    }

    /// <summary>
    ///     Formats a <c>&lt;listheader&gt;</c>'s rendered term and description as a fully bolded
    ///     label, e.g. <c>**Name** — **Detail**</c>, or just <c>**Name**</c> when only one part is
    ///     present. Unlike <see cref="FormatTermDescription"/> (which bolds only the term, for item
    ///     rows), the entire header label is bolded so it is distinguishable as a heading; callers
    ///     must not wrap the result in an additional <c>**...**</c> pair, since that would produce
    ///     malformed Markdown such as <c>****Name** — Detail**</c>.
    /// </summary>
    /// <param name="parts">The rendered header term and description.</param>
    /// <returns>The fully bolded header label text, or an empty string if both parts are empty.</returns>
    private static string FormatListHeaderText((string Term, string Description) parts)
    {
        var (term, description) = parts;
        if (term.Length > 0 && description.Length > 0)
        {
            return $"**{term}** — **{description}**";
        }

        if (term.Length > 0)
        {
            return $"**{term}**";
        }

        return description.Length > 0 ? $"**{description}**" : string.Empty;
    }

    /// <summary>
    ///     Renders the inline content of <paramref name="element"/> to a single line via the
    ///     shared <see cref="AppendNodeText(StringBuilder, IEnumerable{XNode}, bool, Dictionary{string, string}?, CrefLinkContext?)"/> dispatch, so
    ///     nested inline elements such as <c>&lt;c&gt;</c>, <c>&lt;see&gt;</c>, and
    ///     <c>&lt;paramref&gt;</c> render correctly inside list items.
    /// </summary>
    /// <param name="element">The element whose inline content to render.</param>
    /// <param name="linkContext">See <see cref="GetSummary(string, CrefLinkContext?)"/>.</param>
    /// <returns>The single-line rendered text.</returns>
    private static string RenderInlineElement(XElement element, CrefLinkContext? linkContext = null)
    {
        var builder = new StringBuilder();
        AppendNodeText(builder, element.Nodes(), linkContext: linkContext);
        return NormalizeSingleLine(builder.ToString());
    }

    /// <summary>
    ///     Appends a CommonMark-compliant inline code span for <paramref name="content"/> to
    ///     <paramref name="builder"/>.
    /// </summary>
    /// <remarks>
    ///     The fence length is chosen as one greater than the longest consecutive run of backticks
    ///     in <paramref name="content"/>, so the delimiter can never be confused with content.
    ///     When <paramref name="content"/> starts or ends with a backtick, a single space is
    ///     inserted on each side of the content inside the fence; CommonMark parsers strip exactly
    ///     one leading and one trailing space from a code span whose content both begins and ends
    ///     with a space and is not entirely spaces, preserving the intended text.
    /// </remarks>
    /// <param name="builder">The string builder to append to.</param>
    /// <param name="content">The non-empty, already-normalized code content.</param>
    private static void AppendMarkdownCodeSpan(StringBuilder builder, string content)
    {
        var fence = new string('`', ComputeFenceLength(content));

        // Pad with spaces when content starts or ends with a backtick so the fence
        // character is unambiguous to Markdown parsers (CommonMark §6.1)
        var needsPadding = content[0] == '`' || content[^1] == '`';

        builder.Append(fence);
        if (needsPadding)
        {
            builder.Append(' ');
        }

        builder.Append(content);

        if (needsPadding)
        {
            builder.Append(' ');
        }

        builder.Append(fence);
    }

    /// <summary>
    ///     Computes the minimum Markdown backtick fence length required to unambiguously delimit
    ///     <paramref name="content"/> — one greater than the longest consecutive run of backticks
    ///     found inside it (or <c>1</c> when <paramref name="content"/> contains no backticks).
    /// </summary>
    /// <param name="content">The code content the fence will delimit.</param>
    /// <returns>The number of backtick characters the fence must use.</returns>
    private static int ComputeFenceLength(string content)
    {
        var maxRun = 0;
        var currentRun = 0;
        foreach (var ch in content)
        {
            if (ch == '`')
            {
                currentRun++;
                if (currentRun > maxRun)
                {
                    maxRun = currentRun;
                }
            }
            else
            {
                currentRun = 0;
            }
        }

        return maxRun + 1;
    }

    /// <summary>
    ///     Returns the display text for a <c>&lt;see&gt;</c> or <c>&lt;seealso&gt;</c>
    ///     element, preferring the <c>langword</c> attribute, then an <c>href</c> without a <c>cref</c>
    ///     (a Markdown link, see <see cref="FormatHrefLink"/>), then explicit element text, then a
    ///     formatted <c>cref</c> attribute, and finally an empty string when none are present.
    /// </summary>
    /// <remarks>
    ///     When the display text is ultimately derived from a <c>cref</c> attribute that refers to
    ///     a type or type member (property, field, event, or method — see
    ///     <see cref="FormatCref"/>/<see cref="FormatMemberReference"/>), it is wrapped in an
    ///     inline Markdown code span via <see cref="FormatAsInlineCodeSpan"/> so it reads visually
    ///     distinct from surrounding prose, matching how <c>&lt;c&gt;</c> content is rendered. A
    ///     <c>langword</c> value is also wrapped; explicit inner text and a constructor cref are
    ///     left unwrapped.
    ///     <para>
    ///     When <paramref name="linkContext"/> is supplied and the <c>cref</c> resolves — via
    ///     <see cref="CrefTargetResolver.TryResolveType"/>/<see cref="CrefTargetResolver.TryResolveMember"/>
    ///     — to a symbol declared in the assembly being documented that will actually be emitted
    ///     (per <see cref="CrefLinkContext.IsTypeEmitted"/>/<see cref="CrefLinkContext.IsMemberEmitted"/>),
    ///     the code-span-wrapped text is itself wrapped in a real relative Markdown link (via
    ///     <see cref="TypeLinkResolver.LinkifyResolvedType"/>/<see cref="TypeLinkResolver.LinkifyResolvedMember"/>)
    ///     — the code span becomes the link's label (e.g. <c>[`Type.Member`](path.md)</c>), never
    ///     the other way around, since Markdown code span content is rendered literally and a link
    ///     nested inside one would show as inert <c>[...](...)</c> text rather than a clickable
    ///     link. In every other case — <paramref name="linkContext"/> is
    ///     <see langword="null"/>, the cref is external/malformed/unresolvable, or the resolved
    ///     symbol is filtered out of the generated documentation — rendering is completely
    ///     unchanged from the code-span-only fallback described above. A constructor cref (whose
    ///     <c>ShouldWrapInCodeSpan</c> result is always <see langword="false"/>) is never linked,
    ///     matching this existing precedent.
    ///     </para>
    ///     <para>
    ///     The label of a method cref comes from the method itself when
    ///     <paramref name="linkContext"/>'s targets resolve it (see <see cref="FormatMemberReference"/>),
    ///     whether or not a link is produced; a display-only context (see <see cref="_displayContext"/>)
    ///     therefore improves the label without ever adding a link.
    ///     </para>
    /// </remarks>
    /// <param name="element">The inline reference element to render.</param>
    /// <param name="linkContext">
    ///     Optional context enabling cross-reference linking for a resolvable intra-assembly
    ///     <c>cref</c>. See <see cref="CrefLinkContext"/>.
    /// </param>
    /// <returns>A non-null display string; may be empty when no renderable content is found.</returns>
    private static string GetInlineReferenceText(XElement element, CrefLinkContext? linkContext = null)
    {
        var langword = element.Attribute("langword")?.Value;
        if (!string.IsNullOrWhiteSpace(langword))
        {
            // A language keyword (null, true, ...) reads as code, like <c>
            return FormatAsInlineCodeSpan(langword);
        }

        // A web reference (<see href="url">text</see>) becomes a Markdown link; a cref, when both
        // are present, wins, as it does for the compiler
        var href = element.Attribute("href")?.Value;
        if (!string.IsNullOrWhiteSpace(href) && string.IsNullOrWhiteSpace(element.Attribute("cref")?.Value))
        {
            return FormatHrefLink(element, href);
        }

        // If the element provides explicit display text, prefer it over formatting the cref,
        // but still attempt to resolve and link the cref using that explicit text as the link's
        // label — otherwise a valid in-assembly reference with a custom label (e.g.
        // <see cref="ArgumentValidator">the validator</see>) would never become a clickable
        // link. TryLinkifyCref returns the label unchanged when there is no link context or the
        // cref does not resolve, preserving the existing fallback exactly. The label is author
        // text, so its angle brackets and references are escaped like any other text node; as a
        // link label its brackets and a trailing backslash are escaped too (EscapeLinkLabel).
        var explicitText = NormalizeDocumentationText(EscapeXmlText(element.Value));
        if (explicitText.Length > 0)
        {
            var explicitCref = element.Attribute("cref")?.Value;
            if (string.IsNullOrWhiteSpace(explicitCref))
            {
                return explicitText;
            }

            // A constructor cref is never linked, matching the no-label branch's precedent below
            // (ShouldWrapInCodeSpan is false for constructors) — only FormatCref's classification
            // is needed here, not its formatted text, since the explicit label is always used.
            var (_, shouldLink) = FormatCref(explicitCref, targets: null);
            if (!shouldLink)
            {
                return explicitText;
            }

            // A link always adds its brackets and destination, so a result equal to the label
            // means no link was made and the text is kept exactly as it reads in prose
            var label = EscapeLinkLabel(explicitText);
            var linked = TryLinkifyCref(explicitCref, label, linkContext);
            return string.Equals(linked, label, StringComparison.Ordinal) ? explicitText : linked;
        }

        var cref = element.Attribute("cref")?.Value;
        if (!string.IsNullOrWhiteSpace(cref))
        {
            // A label to be wrapped in backticks comes back raw, because escaped angle brackets
            // would show literal backslashes inside a code span; only the constructor-cref and
            // unresolved (!:) results, which are never wrapped, come back escaped for prose. The
            // context's targets (also present on a display-only context) let a method cref read
            // like the heading of the method it names.
            var (text, shouldWrapInCodeSpan) = FormatCref(cref, linkContext?.Targets);
            if (!shouldWrapInCodeSpan || text.Length == 0)
            {
                return text;
            }

            // The code span must be the link's label, not the other way around — Markdown code
            // span content is literal, so a link nested inside a code span would render as inert
            // text showing the raw "[...](...)" syntax rather than a clickable link.
            var codeSpanText = FormatAsInlineCodeSpan(text);
            return TryLinkifyCref(cref, codeSpanText, linkContext);
        }

        return string.Empty;
    }

    /// <summary>
    ///     Attempts to resolve <paramref name="cref"/> against <paramref name="linkContext"/> and,
    ///     when resolution succeeds and the target will actually be emitted, returns
    ///     <paramref name="codeSpanText"/> wrapped in a real relative Markdown link, with the code
    ///     span as the link's label. Returns <paramref name="codeSpanText"/> unchanged in every
    ///     other case (no context, external type, filtered-out member, or malformed cref).
    /// </summary>
    /// <param name="cref">The raw <c>cref</c> attribute value, including its kind prefix.</param>
    /// <param name="codeSpanText">The already backtick-wrapped display text to use as the link label when linking.</param>
    /// <param name="linkContext">Optional cross-reference linking context.</param>
    /// <returns><paramref name="codeSpanText"/>, or that text wrapped in a Markdown link.</returns>
    private static string TryLinkifyCref(string cref, string codeSpanText, CrefLinkContext? linkContext)
    {
        if (linkContext == null)
        {
            return codeSpanText;
        }

        if (linkContext.Targets.TryResolveType(cref, out var type) && linkContext.IsTypeEmitted(type))
        {
            return linkContext.Resolver.LinkifyResolvedType(type, codeSpanText, linkContext.CurrentFolder);
        }

        if (linkContext.Targets.TryResolveMember(cref, out var member) && linkContext.IsMemberEmitted(member))
        {
            return linkContext.Resolver.LinkifyResolvedMember(member, codeSpanText, linkContext.CurrentFolder, linkContext.MemberPageIndex);
        }

        // A cref into the documented assembly never leaves it, even when it is filtered out or not
        // indexed: a mapped assembly's namespaces may be a prefix of this assembly's own namespaces
        if (linkContext.Targets.DeclaresCrefType(cref))
        {
            return codeSpanText;
        }

        // Not documented by this assembly: link to another assembly's documentation when its
        // root namespaces are mapped via ExternalLinks; otherwise keep the plain code span
        return linkContext.Resolver.TryLinkifyExternalCref(cref, codeSpanText, linkContext.CurrentFolder) ?? codeSpanText;
    }

    /// <summary>
    ///     Wraps <paramref name="text"/> in an inline Markdown code span via
    ///     <see cref="AppendMarkdownCodeSpan"/>.
    /// </summary>
    /// <param name="text">The already-formatted, non-empty display text to wrap.</param>
    /// <returns>The text wrapped in backtick fences.</returns>
    private static string FormatAsInlineCodeSpan(string text)
    {
        var builder = new StringBuilder();
        AppendMarkdownCodeSpan(builder, text);
        return builder.ToString();
    }

    /// <summary>
    ///     Renders a web reference — <c>&lt;see href&gt;</c>, <c>&lt;seealso href&gt;</c>, or an HTML
    ///     <c>&lt;a href&gt;</c> — as a Markdown inline link <c>[label](destination)</c>.
    /// </summary>
    /// <remarks>
    ///     The label is the element's text, escaped like any text node (see <see cref="EscapeXmlText"/>)
    ///     and then as a link label (see <see cref="EscapeLinkLabel"/>), so it cannot close the link
    ///     early, hold a nested link, or escape its own closing bracket with a trailing backslash.
    ///     Without text the label is the URL itself, escaped as a name (see
    ///     <see cref="MarkdownEscaper.EscapeCompact"/>). The destination is the trimmed URL with the
    ///     characters that would end or break a Markdown link destination percent-encoded (see
    ///     <see cref="EncodeLinkDestination"/>), so the link stays valid in prose and in table cells.
    /// </remarks>
    /// <param name="element">The element carrying the reference.</param>
    /// <param name="href">The non-blank <c>href</c> attribute value.</param>
    /// <returns>The Markdown link.</returns>
    private static string FormatHrefLink(XElement element, string href)
    {
        var url = href.Trim();
        var text = NormalizeSingleLine(EscapeXmlText(element.Value));
        var label = text.Length > 0 ? EscapeLinkLabel(text) : MarkdownEscaper.EscapeCompact(url);
        return $"[{label}]({EncodeLinkDestination(url)})";
    }

    /// <summary>
    ///     Escapes already escaped Markdown text for use as the label of an inline link, so the label
    ///     ends exactly at the link's closing bracket.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Inside a label a square bracket would close the link early or open a nested link, and a
    ///         backslash written last (<c>a\</c>) would escape the closing bracket the link adds,
    ///         leaving <c>[a\](url)</c> as broken text. A backslash is counted as escaping the next
    ///         character only when it ends an odd run of backslashes, as in CommonMark. Each square
    ///         bracket that is not already escaped by such a run gets a backslash, and an odd run at the
    ///         end of the label gets one more, so it shows as the backslashes written and the closing
    ///         bracket stays unescaped.
    ///     </para>
    ///     <para>
    ///         Every other backslash is kept as it is: a backslash the author wrote as a Markdown escape
    ///         (<c>\[</c>, <c>\*</c>) still escapes its character, and the backslash
    ///         <see cref="EscapeXmlText"/> put before an angle bracket or a character reference still
    ///         escapes it, so nothing is escaped twice. Pure and thread-safe.
    ///     </para>
    /// </remarks>
    /// <param name="text">The label text, already escaped for prose. Not null.</param>
    /// <returns>The label text; the same instance when it holds no bracket or backslash.</returns>
    private static string EscapeLinkLabel(string text)
    {
        if (text.AsSpan().IndexOfAny('[', ']', '\\') < 0)
        {
            return text;
        }

        var builder = new StringBuilder(text.Length + 8);
        var backslashRun = 0;
        foreach (var c in text)
        {
            // An even run (none included) leaves the bracket unescaped, so escape it
            if (c is '[' or ']' && backslashRun % 2 == 0)
            {
                builder.Append('\\');
            }

            builder.Append(c);
            backslashRun = c == '\\' ? backslashRun + 1 : 0;
        }

        // An odd run at the end would escape the closing bracket of the link
        if (backslashRun % 2 == 1)
        {
            builder.Append('\\');
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Percent-encodes the characters of <paramref name="url"/> that a Markdown link destination
    ///     cannot hold as they are.
    /// </summary>
    /// <remarks>
    ///     Encoded are ASCII control characters and spaces (they end the destination), parentheses
    ///     (an unbalanced one ends it), angle brackets, backslashes (a backslash escapes the next
    ///     character), and the pipe (it splits a table cell). Each is written as its UTF-8 byte in
    ///     <c>%XX</c> form, which a browser decodes to the same URL. Every other character, including
    ///     non-ASCII letters and existing <c>%XX</c> sequences, is kept.
    /// </remarks>
    /// <param name="url">The trimmed URL.</param>
    /// <returns>The destination text.</returns>
    private static string EncodeLinkDestination(string url)
    {
        var builder = new StringBuilder(url.Length + 8);
        foreach (var c in url)
        {
            if (c <= ' ' || c == '\u007F' || c is '(' or ')' or '<' or '>' or '\\' or '|')
            {
                builder.Append('%').Append(((int)c).ToString("X2", CultureInfo.InvariantCulture));
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Formats a <c>cref</c> as the Markdown text of a table cell, such as the type cell of an
    ///     exception table.
    /// </summary>
    /// <remarks>
    ///     The cell is prose, not a code span, so the raw label <see cref="FormatCref"/> returns for a
    ///     code span is escaped once with the shared rule (see <see cref="MarkdownEscaper.EscapeCompact"/>),
    ///     and a name such as <c>_Fault</c> or <c>List&lt;T&gt;</c> renders literally. A result that is
    ///     never wrapped in a code span (a constructor, or an unresolved <c>!:</c> cref) is already
    ///     escaped by <see cref="FormatCref"/> and is used as it is.
    /// </remarks>
    /// <param name="cref">The raw <c>cref</c> attribute value, including its kind prefix.</param>
    /// <param name="targets">Optional <c>cref</c>-target index; see <see cref="FormatCref"/>.</param>
    /// <returns>The escaped display text of the reference.</returns>
    private static string FormatCrefForCell(string cref, CrefTargetResolver? targets)
    {
        var (text, isCodeLabel) = FormatCref(cref, targets);
        return isCodeLabel ? MarkdownEscaper.EscapeCompact(text) : text;
    }

    /// <summary>
    ///     Converts a raw XML-doc <c>cref</c> attribute value into a short, readable display string
    ///     by stripping the type-kind prefix and simplifying the qualified member name.
    /// </summary>
    /// <param name="cref">Raw cref string, e.g. <c>T:System.ArgumentNullException</c> or <c>M:Foo.Bar.Go(System.Int32)</c>.</param>
    /// <param name="targets">
    ///     Optional <c>cref</c>-target index over the documented assembly. When it resolves a
    ///     method cref, the label is built from the method's metadata (see
    ///     <see cref="FormatMemberReference"/>); when <see langword="null"/> or unresolved, the
    ///     label is built from the identifier text alone.
    /// </param>
    /// <returns>
    ///     A concise display name (e.g. <c>ArgumentNullException</c> or <c>Bar.Go()</c>) together with
    ///     <see langword="true"/> unless the cref refers to a constructor — the single source of
    ///     truth <see cref="GetInlineReferenceText"/> uses to decide whether to wrap the text in an
    ///     inline code span. A type-only cref (e.g. <c>ArgumentValidator</c>) is wrapped the same as a
    ///     member reference, so an inline reference always reads as code regardless of whether it
    ///     targets a type or one of its members. A name to be wrapped is raw, with unescaped generic
    ///     angle brackets (<c>List&lt;T&gt;</c>), because a code span shows its content literally; a
    ///     caller that writes it as prose escapes it once (see <see cref="FormatCrefForCell"/>). The
    ///     constructor branch and an unresolved or unknown-kind cref (<c>!:</c>) are never wrapped, so
    ///     they are returned already escaped for prose with <see cref="MarkdownEscaper.EscapeCompact"/>.
    /// </returns>
    private static (string Text, bool ShouldWrapInCodeSpan) FormatCref(string cref, CrefTargetResolver? targets)
    {
        var separatorIndex = cref.IndexOf(':');
        var kind = separatorIndex > 0 ? cref[0] : '\0';
        var target = separatorIndex > 0 ? cref[(separatorIndex + 1)..] : cref;

        var parameterIndex = target.IndexOf('(');
        var parameters = parameterIndex >= 0 ? target[parameterIndex..] : string.Empty;
        var memberTarget = parameterIndex >= 0 ? target[..parameterIndex] : target;

        // A conversion operator's identifier appends its return type after the parameter list
        // (M:T.op_Implicit(T)~System.Double). It is not a parameter, so it is split off here; it
        // names the operator instead (implicit operator double), which is what keeps two
        // conversions from the same source type apart. An empty suffix is a function pointer target
        string? returnType = null;
        var returnSuffix = parameters.IndexOf('~');
        if (returnSuffix >= 0)
        {
            returnType = parameters[(returnSuffix + 1)..];
            parameters = parameters[..returnSuffix];
        }

        // Any method cref of the documented assembly is labeled from its metadata: the identifier
        // cannot express by-reference kinds, nullability, type-parameter names, or operator names.
        // Constructors (instance and static) keep their identifier-based label. A property or
        // event that explicitly implements an interface member is labeled from metadata too, since
        // its identifier spells the interface in the escaped form (Ns#IFoo{System#Int32}#Item), and
        // so is a C# 14 extension property, whose identifier names the compiler's grouping type, and
        // an indexer, whose heading spells its parameter types with nullability (Item[string?])
        var resolvedMember = kind is 'M' or 'P' or 'E' && targets != null && targets.TryResolveMember(cref, out var member)
            ? member switch
            {
                MethodDefinition { IsConstructor: false } method => method,
                PropertyDefinition or EventDefinition when DotNetEmitter.GetExplicitInterface(member) != null => member,
                PropertyDefinition when DotNetEmitter.TryGetExtensionBlock(member, out _) => member,
                PropertyDefinition { HasParameters: true } => member,
                _ => null,
            }
            : null;

        return kind switch
        {
            'T' => (FormatTypeName(memberTarget), true),
            'M' or 'P' or 'F' or 'E' => FormatMemberReference(kind, memberTarget, parameters, returnType, resolvedMember),
            // An unresolved (!:) or unknown-kind cref is written as prose, so its raw text is escaped
            _ => (MarkdownEscaper.EscapeCompact(target), false),
        };
    }

    /// <summary>
    ///     Formats a fully-qualified member reference (method, property, field, or event) into a
    ///     concise display string by splitting on the last dot separator and simplifying the
    ///     type and member names. Constructors (<c>#ctor</c> and <c>#cctor</c>) are collapsed to the type name only.
    /// </summary>
    /// <remarks>
    ///     When <paramref name="resolvedMember"/> is a method, the label is built from metadata: the
    ///     declaring type's display name with its real type-parameter names
    ///     (<see cref="DotNetEmitter.BuildTypeDisplayName"/>), a dot, and the method's own overload
    ///     heading (<see cref="DotNetEmitter.BuildMethodDisplayName"/>) — so an operator reads as
    ///     <c>implicit operator double(OperatorsStruct)</c>, <c>operator +(…)</c>, or
    ///     <c>operator checked +(…)</c>, an explicit
    ///     interface implementation by its heading name, and each parameter with
    ///     <c>out</c>/<c>ref</c>/<c>in</c>/<c>ref readonly</c>, <c>params</c>, <c>int?</c>, and
    ///     <c>string?</c>. For a parameterless method the heading's empty <c>()</c> is left out,
    ///     matching the identifier-based label (Roslyn writes no parentheses for such a method).
    ///     Otherwise the label is built from the identifier text alone (see
    ///     <see cref="FormatCrefParameterType"/> for the parameter rules and
    ///     <see cref="FormatCrefOperatorName"/> for operators, and
    ///     <see cref="SplitCrefExplicitInterface"/> for the escaped interface of an explicit
    ///     implementation, which reads <c>Impl.IFoo&lt;int&gt;.Bar(int)</c>), and generic names fall back to
    ///     placeholders numbered in one sequence over every enclosing type's type parameters,
    ///     outermost first, and then the method's own — the order the identifier's <c>`N</c> and
    ///     <c>``N</c> positions count them — so a single parameter is <c>T</c> and several are
    ///     <c>T1..Tn</c>, and the declaring type shows only its own slice
    ///     (<c>Inner&lt;T2&gt;.implicit operator T2(Outer&lt;T1&gt;.Inner&lt;T2&gt;)</c>). Property, field, and
    ///     event references never list parameters, matching their headings, except an indexer, which lists
    ///     its parameter types in brackets like its heading: a resolved indexer is labeled from metadata
    ///     (<c>CrefLinkingClass.Item[int]</c>; see <see cref="DotNetEmitter.GetMemberDisplayName"/>), an
    ///     unresolved one from its identifier (<c>Lib.Item[int]</c>). A resolved property or event
    ///     that explicitly implements an interface member is labeled from metadata like its heading
    ///     (<c>ExplicitIndexerClass.IIndexerSource.Item[int]</c>). A resolved C# 14 extension member (method or
    ///     property) is labeled after the static class that declares its block and with its receiver
    ///     (<c>ExtensionBlockShapes.extension(ExtensionReceiver).Doubled</c>; see
    ///     <see cref="DotNetEmitter.GetDocumentingType"/>); an unresolved one, of another assembly, drops the
    ///     compiler's grouping-type segment from the label (see <see cref="DropExtensionArtifactSegments"/>),
    ///     and a method lists the grouping type's placeholders before its own, as the compiler's
    ///     implementation method declares them (<c>Exts.GetOr&lt;T1, T2, T3&gt;(T1, T3)</c>).
    /// </remarks>
    /// <param name="kind">The member kind character from the cref prefix: <c>M</c>, <c>P</c>, <c>F</c>, or <c>E</c>.</param>
    /// <param name="target">Fully-qualified member path without the kind prefix or parameter list.</param>
    /// <param name="parameters">
    ///     The raw parameter list substring (e.g. <c>(System.Int32)</c>) without any conversion
    ///     operator return suffix, or empty.
    /// </param>
    /// <param name="returnType">
    ///     The raw return type after a conversion operator identifier's <c>~</c> (e.g.
    ///     <c>System.Double</c>, or empty for a function pointer target), or <see langword="null"/>
    ///     when the identifier has no return suffix.
    /// </param>
    /// <param name="resolvedMember">
    ///     The method, explicitly implementing property or event, C# 14 extension property, or indexer of the
    ///     documented assembly that
    ///     the cref names, or <see langword="null"/> when the cref names a constructor, any other member,
    ///     or could not be resolved.
    /// </param>
    /// <returns>
    ///     A concise display string suitable for inline documentation text, together with
    ///     <see langword="true"/> unless <paramref name="kind"/> is <c>M</c> and
    ///     <paramref name="target"/> names an instance (<c>#ctor</c>) or static (<c>#cctor</c>)
    ///     constructor, in which case the type name alone is returned with <see langword="false"/>.
    ///     The member-reference result is raw, for a
    ///     code span; the constructor result is never wrapped in a code span, so it is escaped for
    ///     prose (see <see cref="FormatCref"/>).
    /// </returns>
    private static (string Text, bool ShouldWrapInCodeSpan) FormatMemberReference(
        char kind,
        string target,
        string parameters,
        string? returnType,
        IMemberDefinition? resolvedMember)
    {
        var lastDot = target.LastIndexOf('.');
        if (lastDot < 0)
        {
            return (target, true);
        }

        var typeName = target[..lastDot];
        var memberName = target[(lastDot + 1)..];

        if (kind == 'M' && memberName is "#ctor" or "#cctor")
        {
            // An instance (#ctor) or static (#cctor) constructor collapses to its type name. Never
            // wrapped in a code span (ShouldWrapInCodeSpan is false here), so the raw name is
            // escaped for prose with the shared rule, not only its angle brackets
            return (MarkdownEscaper.EscapeCompact(FormatTypeName(typeName)), false);
        }

        // A resolved method reads exactly like its own heading, so the reader sees the same
        // operator name and parameter spelling in the reference as on the page it points at.
        // A parameterless method keeps the bare name the identifier-based label has always had
        if (resolvedMember != null)
        {
            var name = resolvedMember is MethodDefinition resolvedMethod
                ? BuildResolvedMethodName(resolvedMethod)
                : DotNetEmitter.GetMemberDisplayName(resolvedMember);

            // An extension member is named after the static class that declares its block
            // (ExtensionBlockShapes.extension(ExtensionReceiver).Add(int)), never the grouping type
            var label = $"{DotNetEmitter.BuildTypeDisplayName(DotNetEmitter.GetDocumentingType(resolvedMember))}.{name}";
            return (label, true);
        }

        // Identifier positions count every enclosing type's type parameters (`0..`n-1, outermost
        // first) and then the method's own (``0..``m-1), so one placeholder sequence over all of
        // them gives each position exactly one name that the declaring type, the method's type
        // arguments, the parameters, and a conversion target all share
        var typeArity = GetTypeArity(typeName);
        var methodArity = GetMethodArity(memberName);
        var placeholderCount = typeArity + methodArity;

        // An extension member of another assembly is declared on a compiler-generated grouping type
        // (E.<G>$4AA5….M); the reader knows it as a member of the static class, so the grouping
        // segment is left out of the label. Its type parameters still count in the positions above,
        // so a method (not an operator, which C# never gives type arguments) lists them first in its
        // own type-argument list, as the compiler's implementation method declares them
        // (E.GetOr<T1, T2, T3>(T1, T3)), and every placeholder the label uses is declared in it
        typeName = DropExtensionArtifactSegments(typeName);

        // An explicit interface implementation's identifier spells the interface in the compiler's
        // escaped form (Ns#IFoo{System#Int32}#Bar). Reversing the escape ('#' to '.', '{}' to '<>'
        // by the parameter-type formatter) names the interface in C# syntax before the member, as
        // the member's own heading does
        var (explicitInterface, simpleMemberName) = SplitCrefExplicitInterface(memberName, typeArity, methodArity);

        // The declaring type name is always included for M/P/F/E member references — a bare
        // member name (e.g. "Go" instead of "Bar.Go") is ambiguous to a reader who does not
        // already know which type declares the referenced member.
        var formattedTypeName = FormatTypeName(typeName, placeholderCount);
        var operatorName = kind == 'M' ? FormatCrefOperatorName(simpleMemberName, returnType, typeArity, methodArity) : null;
        var droppedArity = kind == 'M' && operatorName == null ? typeArity - GetTypeArity(typeName) : 0;
        var formattedMemberName = PrefixExplicitInterface(
            explicitInterface,
            operatorName ?? StripArity(simpleMemberName),
            kind == 'M' && DotNetEmitter.GetConversionOperatorKeywords(simpleMemberName) != null && returnType != null);
        if (droppedArity + methodArity > 0)
        {
            formattedMemberName += FormatGenericArguments(
                Enumerable.Range(typeArity - droppedArity, droppedArity + methodArity).Select(i => GetTypeParameterPlaceholder(i, placeholderCount)));
        }

        var memberDisplay = $"{formattedTypeName}.{formattedMemberName}";

        // Keep the parameter types so a reader (and the link target) can tell overloads apart
        if (kind == 'M' && parameters.Length > 0)
        {
            return ($"{memberDisplay}({FormatCrefParameters(parameters, typeArity, methodArity)})", true);
        }

        // An indexer lists its parameter types in brackets, as its heading does (Item[int])
        if (kind == 'P' && parameters.Length > 0)
        {
            return ($"{memberDisplay}[{FormatCrefParameters(parameters, typeArity, methodArity)}]", true);
        }

        return (memberDisplay, true);
    }

    /// <summary>
    ///     Removes the trailing compiler-generated extension grouping and marker segments
    ///     (<c>&lt;G&gt;$…</c>, <c>&lt;M&gt;$…</c>) from the dotted type part of a documentation ID, leaving the
    ///     static class that declares the extension block (<c>Ns.E.&lt;G&gt;$4AA5…</c> becomes <c>Ns.E</c>).
    /// </summary>
    /// <remarks>
    ///     Only IDs of members declared in C# 14 extension blocks contain such segments, so every other type
    ///     name is returned unchanged; a name made of such segments alone is also kept. Pure and thread-safe.
    /// </remarks>
    /// <param name="typeName">The dotted type part of a member documentation ID.</param>
    /// <returns>The type name without trailing grouping and marker segments.</returns>
    private static string DropExtensionArtifactSegments(string typeName)
    {
        var segments = typeName.Split('.');
        var count = segments.Length;
        while (count > 1 && DotNetExtensionBlocks.IsExtensionArtifactSegment(segments[count - 1]))
        {
            count--;
        }

        return count == segments.Length ? typeName : string.Join('.', segments, 0, count);
    }

    /// <summary>
    ///     Splits the member name of an unresolved cref into the interface of an explicit
    ///     implementation, in C# syntax, and the simple member name.
    /// </summary>
    /// <remarks>
    ///     The compiler writes an explicit implementation's metadata name into the identifier with
    ///     <c>.</c>, <c>&lt;</c>, and <c>&gt;</c> escaped as <c>#</c>, <c>{</c>, and <c>}</c>
    ///     (<c>Ns#IG{System#Int32,System#String}#M</c>). The member name itself never contains
    ///     <c>#</c>, so the last <c>#</c> ends the interface; with <c>#</c> turned back into <c>.</c>,
    ///     the interface is a type in identifier syntax that <see cref="FormatCrefParameterType"/>
    ///     shortens like a parameter type (<c>IG&lt;int, string&gt;</c>, or
    ///     <c>Outer&lt;string&gt;.Inner&lt;int&gt;.INested&lt;long&gt;</c> for a nested generic
    ///     interface). An instance (<c>#ctor</c>) or static (<c>#cctor</c>) constructor, whose only
    ///     <c>#</c> comes first, and every other member are returned unchanged. Pure and thread-safe.
    /// </remarks>
    /// <param name="memberName">The raw member name from the cref, after the declaring type's dot.</param>
    /// <param name="typeArity">The total generic arity of every type in the declaring-type chain.</param>
    /// <param name="methodArity">The generic arity of the method.</param>
    /// <returns>
    ///     The interface display name (empty when the member is not an explicit implementation) and
    ///     the member name without the interface.
    /// </returns>
    private static (string Interface, string MemberName) SplitCrefExplicitInterface(string memberName, int typeArity, int methodArity)
    {
        var interfaceEnd = memberName.LastIndexOf('#');
        if (interfaceEnd <= 0)
        {
            return (string.Empty, memberName);
        }

        var interfaceName = FormatCrefParameterType(memberName[..interfaceEnd].Replace('#', '.'), typeArity, methodArity);
        return (interfaceName, memberName[(interfaceEnd + 1)..]);
    }

    /// <summary>
    ///     Puts the interface of an explicit implementation before a member name in a cref label, where
    ///     C# declares it: before the name (<c>IFoo.Bar</c>, <c>IFoo.operator +</c>), or after the
    ///     direction keyword of a conversion (<c>implicit IConv&lt;C&gt;.operator C</c>).
    /// </summary>
    /// <param name="explicitInterface">The interface display name, or empty for any other member.</param>
    /// <param name="memberName">The formatted member name.</param>
    /// <param name="isConversion">
    ///     Whether <paramref name="memberName"/> is a conversion operator's name (it starts with
    ///     <c>implicit</c> or <c>explicit</c> and a space).
    /// </param>
    /// <returns>The member name, prefixed or infixed with the interface and a dot.</returns>
    private static string PrefixExplicitInterface(string explicitInterface, string memberName, bool isConversion)
    {
        if (explicitInterface.Length == 0)
        {
            return memberName;
        }

        // The direction keyword of a conversion comes before the interface, as in its declaration
        if (isConversion)
        {
            var space = memberName.IndexOf(' ');
            return $"{memberName[..space]} {explicitInterface}.{memberName[(space + 1)..]}";
        }

        return $"{explicitInterface}.{memberName}";
    }

    /// <summary>
    ///     Returns a resolved method's overload heading for a cref label, without the empty
    ///     <c>()</c> of a parameterless method (Roslyn writes no parentheses in such an identifier).
    /// </summary>
    /// <param name="method">The resolved method.</param>
    /// <returns>The heading, for example <c>operator +(Vector, Vector)</c> or <c>Reset</c>.</returns>
    private static string BuildResolvedMethodName(MethodDefinition method)
    {
        var heading = DotNetEmitter.BuildMethodDisplayName(method);
        return method.HasParameters ? heading : heading[..^"()".Length];
    }

    /// <summary>
    ///     Returns the C# name of an operator method cref that could not be resolved, spelled as the
    ///     operator's heading spells it (<c>operator +</c>, <c>operator checked +</c>,
    ///     <c>implicit operator double</c>, <c>explicit operator checked byte</c>), or
    ///     <see langword="null"/> when <paramref name="memberName"/> is not an operator.
    /// </summary>
    /// <remarks>
    ///     Only names <see cref="DotNetEmitter.GetOperatorSymbol"/> or
    ///     <see cref="DotNetEmitter.GetConversionOperatorKeywords"/> map are treated as operators, so
    ///     an ordinary method that merely starts with <c>op_</c> keeps its name. A conversion
    ///     operator (<c>op_Implicit</c>/<c>op_Explicit</c>/<c>op_CheckedExplicit</c>) is named by the
    ///     target type the identifier's <c>~</c> suffix carries, formatted like a parameter type, so
    ///     two conversions from the same source type stay distinguishable; without that suffix it
    ///     keeps its IL name.
    /// </remarks>
    /// <param name="memberName">The raw member name from the cref (for example <c>op_Addition</c>).</param>
    /// <param name="returnType">
    ///     The raw <c>~</c> return type of the identifier (empty for a function pointer target), or
    ///     <see langword="null"/> when the identifier has no <c>~</c> suffix.
    /// </param>
    /// <param name="typeArity">
    ///     The total generic arity of every type in the declaring-type chain (see
    ///     <see cref="GetTypeArity"/>); names <c>`N</c> references.
    /// </param>
    /// <param name="methodArity">
    ///     The generic arity of the method (zero for any operator C# can declare); passed so the
    ///     target type is named by the same placeholder sequence as the rest of the label.
    /// </param>
    /// <returns>The operator's C# name, or <see langword="null"/> for any other method.</returns>
    private static string? FormatCrefOperatorName(string memberName, string? returnType, int typeArity, int methodArity)
    {
        // Conversion operators are named by their target type, like their headings
        var conversionKeywords = DotNetEmitter.GetConversionOperatorKeywords(memberName);
        if (conversionKeywords != null)
        {
            return returnType != null
                ? $"{conversionKeywords} {FormatCrefParameterType(returnType, typeArity, methodArity)}"
                : null;
        }

        // Every other operator is named by its C# symbol
        var symbol = DotNetEmitter.GetOperatorSymbol(memberName);
        return symbol == memberName ? null : $"operator {symbol}";
    }

    /// <summary>Returns the generic arity encoded in a method name such as <c>Go``2</c>, or zero.</summary>
    /// <param name="memberName">The raw member name from a cref.</param>
    /// <returns>The method's generic arity, at most <see cref="MaxCrefArity"/>.</returns>
    private static int GetMethodArity(string memberName)
    {
        var index = memberName.IndexOf("``", StringComparison.Ordinal);
        return index >= 0 ? ParseCrefArity(memberName[(index + 2)..]) : 0;
    }

    /// <summary>
    ///     Parses the arity text after a <c>`</c> or <c>``</c> arity marker, clamped to
    ///     <see cref="MaxCrefArity"/>.
    /// </summary>
    /// <remarks>
    ///     Only plain ASCII digits are an arity, as the compiler writes it; text with a sign,
    ///     white space, any other character, or a value too large for an <see cref="int"/> is
    ///     treated as no arity (zero), and an absurd value is clamped so it can never overflow
    ///     the placeholder arithmetic.
    /// </remarks>
    /// <param name="text">The text after the arity marker.</param>
    /// <returns>The arity, from zero to <see cref="MaxCrefArity"/>.</returns>
    private static int ParseCrefArity(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var arity)
            ? Math.Min(arity, MaxCrefArity)
            : 0;

    /// <summary>
    ///     Returns the total generic arity of every type in the declaring-type chain of a cref type
    ///     name, for example 2 for <c>Outer`1.Inner`1</c>, 1 for <c>Outer`1.Plain</c>, and 0 for a
    ///     non-generic name.
    /// </summary>
    /// <remarks>
    ///     A type parameter position (<c>`N</c>) in a documentation identifier counts the type
    ///     parameters of every enclosing type, outermost first, before those of the innermost type,
    ///     so the last segment's arity alone would map <c>`1</c> of <c>Outer`1.Inner`1</c> to the
    ///     wrong parameter. Namespace segments carry no arity and contribute nothing; a segment
    ///     whose arity text is not a plain number is treated as non-generic (see
    ///     <see cref="ParseCrefArity"/>). Each segment's arity and the running total are clamped to
    ///     <see cref="MaxCrefArity"/>, so a malformed identifier such as
    ///     <c>A`2147483647.B`2147483647</c> never overflows.
    /// </remarks>
    /// <param name="typeName">The raw (possibly qualified) type name from a cref, without generic arguments.</param>
    /// <returns>The sum of the <c>`N</c> arities of every dot-separated segment, at most <see cref="MaxCrefArity"/>.</returns>
    private static int GetTypeArity(string typeName)
    {
        var total = 0;
        foreach (var segment in typeName.Split('.'))
        {
            var tick = segment.IndexOf('`');
            if (tick >= 0)
            {
                // Both terms are at most MaxCrefArity, so the sum cannot overflow before the clamp
                total = Math.Min(total + ParseCrefArity(segment[(tick + 1)..]), MaxCrefArity);
            }
        }

        return total;
    }

    /// <summary>Returns the placeholder name used for a generic parameter whose declared name is not available in a cref.</summary>
    /// <remarks>
    ///     Every type parameter a label can mention — those of each enclosing type, outermost first,
    ///     then the method's own — is numbered in one sequence, so a doc-ID position always maps to
    ///     the same name and, for a well-formed identifier, two different positions never share one.
    ///     A label with a single type parameter keeps the conventional <c>T</c>. Never throws: a
    ///     position the identifier's arities do not declare (a malformed identifier) is still given
    ///     the numbered name of its place in the sequence (<c>T</c> followed by the position plus
    ///     one), which may then be the same name another position has.
    /// </remarks>
    /// <param name="index">
    ///     The zero-based position in the combined sequence (enclosing types first, then the
    ///     method); a <see cref="long"/> so that the position of a malformed identifier cannot
    ///     overflow.
    /// </param>
    /// <param name="count">
    ///     The number of type parameters in the combined sequence (a single parameter is <c>T</c>,
    ///     several are <c>T1</c>, <c>T2</c>, ...).
    /// </param>
    /// <returns>The placeholder name.</returns>
    private static string GetTypeParameterPlaceholder(long index, int count) =>
        count <= 1 && index == 0 ? "T" : $"T{(index + 1).ToString(CultureInfo.InvariantCulture)}";

    /// <summary>
    ///     Parses the position text after a <c>`</c> or <c>``</c> type-parameter marker of a
    ///     <c>cref</c> parameter type.
    /// </summary>
    /// <remarks>
    ///     Only plain ASCII digits are a position, as the compiler writes it, so a signed
    ///     (<c>``-1</c>), padded, or non-numeric position is never mistaken for a real one.
    /// </remarks>
    /// <param name="text">The text after the marker.</param>
    /// <param name="position">The zero-based position when the text is a plain number.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is a plain number that fits in an <see cref="int"/>.</returns>
    private static bool TryParseCrefPosition(string text, out int position) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out position);

    /// <summary>Formats generic arguments as <c>&lt;A, B&gt;</c>, with raw brackets for a code span.</summary>
    /// <param name="arguments">The already-formatted argument names.</param>
    /// <returns>The bracketed argument list.</returns>
    private static string FormatGenericArguments(IEnumerable<string> arguments) =>
        $"<{string.Join(", ", arguments)}>";

    /// <summary>
    ///     Formats the parameter list of a method cref (for example <c>(System.String,System.Func{``0})</c>)
    ///     as C# short type names (<c>string, Func&lt;T&gt;</c>).
    /// </summary>
    /// <param name="parameters">The raw parameter list including its parentheses.</param>
    /// <param name="typeArity">
    ///     The total generic arity of every type in the declaring-type chain (names <c>`N</c>
    ///     references; see <see cref="GetTypeArity"/>).
    /// </param>
    /// <param name="methodArity">The generic arity of the method (names <c>``N</c> references).</param>
    /// <returns>The comma-separated short parameter types.</returns>
    private static string FormatCrefParameters(string parameters, int typeArity, int methodArity)
    {
        var inner = parameters.Trim();
        if (inner.StartsWith('(') && inner.EndsWith(')'))
        {
            inner = inner[1..^1];
        }

        return string.Join(", ", SplitTopLevel(inner).Select(p => FormatCrefParameterType(p.Trim(), typeArity, methodArity)));
    }

    /// <summary>
    ///     Splits <paramref name="text"/> on <paramref name="separator"/> characters that are not
    ///     nested inside <c>{}</c> or <c>[]</c>.
    /// </summary>
    /// <remarks>
    ///     Commas separate parameters and generic arguments; dots separate the namespace and
    ///     type segments of a constructed nested type (<c>Ns.Outer{`0}.Inner{`1}</c>), where a dot
    ///     inside an argument list belongs to that argument rather than to the outer name.
    /// </remarks>
    /// <param name="text">The text to split.</param>
    /// <param name="separator">The separator character; a comma unless stated otherwise.</param>
    /// <returns>The top-level segments; empty when <paramref name="text"/> is empty.</returns>
    private static List<string> SplitTopLevel(string text, char separator = ',')
    {
        var parts = new List<string>();
        if (text.Length == 0)
        {
            return parts;
        }

        var depth = 0;
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '{':
                case '[':
                    depth++;
                    break;
                case '}':
                case ']':
                    depth--;
                    break;
                case var c when c == separator && depth == 0:
                    parts.Add(text[start..i]);
                    start = i + 1;
                    break;
            }
        }

        parts.Add(text[start..]);
        return parts;
    }

    /// <summary>Returns the index of the first <c>[</c> that is not nested inside <c>{}</c>, or -1.</summary>
    /// <param name="type">The raw type text.</param>
    /// <returns>The index of the array suffix start, or -1 when the type is not an array.</returns>
    private static int IndexOfTopLevelBracket(string type)
    {
        var depth = 0;
        for (var i = 0; i < type.Length; i++)
        {
            switch (type[i])
            {
                case '{':
                    depth++;
                    break;
                case '}':
                    depth--;
                    break;
                case '[' when depth == 0:
                    return i;
            }
        }

        return -1;
    }

    /// <summary>Matches the lower-bound prefix (for example <c>0:</c>) of an array-rank dimension.</summary>
    [GeneratedRegex(@"\d+:", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ArrayRankPrefixRegex();

    /// <summary>Formats one parameter type of a method cref as a C# short type name.</summary>
    /// <remarks>
    ///     Used only when the cref cannot be resolved against the documented assembly (an external
    ///     or framework member, or a reader built without a <see cref="CrefTargetResolver"/>), so the
    ///     identifier text is all there is. A by-reference parameter (trailing <c>@</c>) renders as
    ///     <c>ref T</c>: the identifier cannot tell <c>out</c>, <c>in</c>, <c>ref readonly</c> and
    ///     <c>ref</c> apart, and <c>ref</c> is the general by-reference spelling, so the reader is
    ///     never shown what looks like a by-value parameter. <c>System.Nullable{X}</c> renders as
    ///     <c>X?</c> at any nesting depth, matching the member signatures. A type-parameter
    ///     position (<c>`N</c> of the declaring types, <c>``N</c> of the method) is named from the
    ///     single placeholder sequence of <see cref="GetTypeParameterPlaceholder"/>, the method's
    ///     positions following all of the declaring types'; a position that is not a plain number
    ///     (such as <c>``-1</c>) keeps its raw identifier text.
    ///     A constructed nested type, which the
    ///     identifier writes with each type's own arguments (<c>Ns.Outer{`0}.Inner{`1}</c>), is
    ///     shown from its first generic type onward with every type's arguments in place
    ///     (<c>Outer&lt;T1&gt;.Inner&lt;T2&gt;</c>). An empty type, which is how the compiler writes a
    ///     function pointer, is labeled <c>delegate*</c> (see <see cref="FunctionPointerCrefLabel"/>).
    /// </remarks>
    /// <param name="type">The raw type text (for example <c>System.Func{``0}</c> or <c>System.Int32[]</c>).</param>
    /// <param name="typeArity">The total generic arity of every type in the declaring-type chain.</param>
    /// <param name="methodArity">The generic arity of the method.</param>
    /// <returns>The short type name, prefixed with <c>ref </c> for a by-reference parameter.</returns>
    private static string FormatCrefParameterType(string type, int typeArity, int methodArity)
    {
        // By-reference parameters carry a trailing '@'; the exact keyword is not recoverable from
        // the identifier, so show the general by-reference keyword rather than drop it
        var byRef = type.EndsWith('@');
        if (byRef)
        {
            type = type[..^1];
        }

        var refPrefix = byRef ? "ref " : string.Empty;

        // Array ranks: "[]" and "[0:,0:]" become "[]" and "[,]"; the identifier lists the rank
        // groups element-first ("[0:,0:][]" is an array of two-dimensional arrays), C# outermost first
        var bracket = IndexOfTopLevelBracket(type);
        var suffix = string.Empty;
        if (bracket >= 0)
        {
            suffix = ReverseRankGroups(ArrayRankPrefixRegex().Replace(type[bracket..], string.Empty));
            type = type[..bracket];
        }

        var pointerDepth = 0;
        while (type.EndsWith('*'))
        {
            pointerDepth++;
            type = type[..^1];
        }

        var pointer = new string('*', pointerDepth);

        // Type-parameter positions are numbered in one sequence: the declaring types' first,
        // then the method's own, so `N and ``N never collide on a name
        var placeholderCount = typeArity + methodArity;

        string name;
        var segments = SplitTopLevel(type, '.');
        var firstGenericSegment = segments.FindIndex(s => s.Contains('{'));
        var open = type.IndexOf('{');
        if (type.Length == 0)
        {
            // The compiler writes nothing for a function pointer type, so its signature is not
            // recoverable from the identifier; name the kind of type, as the reader would see it
            name = FunctionPointerCrefLabel;
        }
        else if (firstGenericSegment >= 0 && firstGenericSegment < segments.Count - 1)
        {
            // A constructed nested type carries each type's own arguments on its own segment
            // (Ns.Outer{`0}.Inner{`1}, Ns.Outer{`0}.Plain); show it from the first generic type
            // onward so no type's arguments are lost or merged into another's
            name = string.Join(
                ".",
                segments.Skip(firstGenericSegment).Select(s => FormatCrefTypeSegment(s, typeArity, methodArity)));
        }
        else if (open >= 0 && type.EndsWith('}'))
        {
            var arguments = SplitTopLevel(type[(open + 1)..^1]).Select(a => FormatCrefParameterType(a.Trim(), typeArity, methodArity)).ToList();

            // Nullable value types read as "X?", the spelling the member signatures use
            name = type[..open] == "System.Nullable" && arguments.Count == 1
                ? $"{arguments[0]}?"
                : FormatTypeName(type[..open]) + FormatGenericArguments(arguments);
        }
        else if (type.StartsWith('`'))
        {
            // A plain-number position is named from the placeholder sequence; anything else (a
            // signed, padded, or non-numeric position) is not a position, so it keeps its raw
            // identifier text rather than borrowing a real position's name
            var isMethodPosition = type.StartsWith("``", StringComparison.Ordinal);
            if (TryParseCrefPosition(type[(isMethodPosition ? 2 : 1)..], out var position))
            {
                var index = isMethodPosition ? (long)typeArity + position : position;
                name = GetTypeParameterPlaceholder(index, placeholderCount);
            }
            else
            {
                name = type;
            }
        }
        else
        {
            name = FormatTypeName(type);
        }

        return refPrefix + name + pointer + suffix;
    }

    /// <summary>
    ///     Reverses the order of the rank specifiers of an array suffix, turning the identifier's
    ///     element-first order (<c>[,][]</c>) into C#'s outermost-first order (<c>[][,]</c>).
    /// </summary>
    /// <remarks>
    ///     A suffix that is not a plain sequence of rank specifiers (<c>[]</c>, <c>[,]</c>, …) is
    ///     returned unchanged. Pure and thread-safe.
    /// </remarks>
    /// <param name="suffix">The array suffix with the lower bounds already removed.</param>
    /// <returns>The suffix in C# order.</returns>
    private static string ReverseRankGroups(string suffix)
    {
        var groups = new List<string>();
        var start = 0;
        while (start < suffix.Length)
        {
            var close = suffix.IndexOf(']', start);
            if (suffix[start] != '[' || close < 0 || suffix[(start + 1)..close].Any(c => c != ','))
            {
                return suffix;
            }

            groups.Add(suffix[start..(close + 1)]);
            start = close + 1;
        }

        groups.Reverse();
        return string.Concat(groups);
    }

    /// <summary>
    ///     Formats one type segment of a constructed nested type in a cref (for example
    ///     <c>Inner{`1}</c> of <c>Ns.Outer{`0}.Inner{`1}</c>) as <c>Inner&lt;T2&gt;</c>.
    /// </summary>
    /// <remarks>
    ///     Exists because the identifier attaches each nested type's own arguments to its own
    ///     segment, so each segment is formatted on its own and the segments are then rejoined with
    ///     dots by <see cref="FormatCrefParameterType"/>. A segment without an argument list (a
    ///     non-generic type nested in a generic one, such as <c>Plain</c> of
    ///     <c>Ns.Outer{`0}.Plain</c>) is returned without any arity marker.
    /// </remarks>
    /// <param name="segment">One dot-separated segment of the raw type text; never contains a top-level dot.</param>
    /// <param name="typeArity">The total generic arity of every type in the declaring-type chain.</param>
    /// <param name="methodArity">The generic arity of the method.</param>
    /// <returns>The segment's simple name followed by its formatted generic arguments, if any.</returns>
    private static string FormatCrefTypeSegment(string segment, int typeArity, int methodArity)
    {
        var open = segment.IndexOf('{');
        if (open < 0 || !segment.EndsWith('}'))
        {
            return StripArity(segment);
        }

        var arguments = SplitTopLevel(segment[(open + 1)..^1]).Select(a => FormatCrefParameterType(a.Trim(), typeArity, methodArity));
        return StripArity(segment[..open]) + FormatGenericArguments(arguments);
    }

    /// <summary>
    ///     Returns a short C# display name for a fully-qualified type name, applying primitive
    ///     aliases for well-known <c>System.*</c> types and stripping the namespace from all others.
    /// </summary>
    /// <param name="typeName">Fully-qualified CLR type name, e.g. <c>System.Int32</c> or <c>My.Namespace.Foo</c>.</param>
    /// <param name="placeholderCount">
    ///     The number of type parameters in the label's placeholder sequence (see
    ///     <see cref="GetTypeParameterPlaceholder"/>), forwarded to <see cref="FormatTypeArity"/>;
    ///     zero (the default) when the type name is the whole label, so only its own declaring-type
    ///     chain is counted.
    /// </param>
    /// <returns>A C# keyword alias (e.g. <c>int</c>) or the unqualified simple name (e.g. <c>Foo</c>).</returns>
    private static string FormatTypeName(string typeName, int placeholderCount = 0)
    {
        return typeName switch
        {
            "System.Boolean" => "bool",
            "System.Byte" => "byte",
            "System.Char" => "char",
            "System.Decimal" => "decimal",
            "System.Double" => "double",
            "System.Int16" => "short",
            "System.Int32" => "int",
            "System.Int64" => "long",
            "System.Object" => "object",
            "System.SByte" => "sbyte",
            "System.Single" => "float",
            "System.String" => "string",
            "System.UInt16" => "ushort",
            "System.UInt32" => "uint",
            "System.UInt64" => "ulong",
            "System.Void" => "void",
            _ => FormatTypeArity(typeName, placeholderCount),
        };
    }

    /// <summary>
    ///     Removes the generic arity backtick suffix from a member name, e.g. converting
    ///     <c>GetValue`1</c> to <c>GetValue</c>. Returns the original string unchanged when
    ///     no backtick is present. Use this for member name stripping only — for type display
    ///     names, use <see cref="FormatTypeArity"/> instead to produce angle-bracket notation.
    /// </summary>
    /// <param name="typeName">Raw member name that may contain a backtick arity suffix.</param>
    /// <returns>The name without the backtick and trailing digit(s).</returns>
    private static string StripArity(string typeName)
    {
        var tickIndex = typeName.IndexOf('`');
        return tickIndex >= 0 ? typeName[..tickIndex] : typeName;
    }

    /// <summary>
    ///     Converts a raw CLR type name with a generic arity backtick suffix into a
    ///     C# display form with angle-bracket type-parameter placeholders, keeping only the
    ///     simple name of the innermost type.
    ///     For example, <c>List`1</c> → <c>List&lt;T&gt;</c>,
    ///     <c>Dictionary`2</c> → <c>Dictionary&lt;T1, T2&gt;</c>, and
    ///     <c>Ns.Outer`1.Inner`1</c> → <c>Inner&lt;T2&gt;</c>.
    ///     Returns the simple name unchanged when it has no arity marker.
    /// </summary>
    /// <remarks>
    ///     The innermost type's own parameters are named by their positions in the label's single
    ///     placeholder sequence (see <see cref="GetTypeParameterPlaceholder"/>), which starts with
    ///     the type parameters of every enclosing type: <c>Inner</c> of <c>Outer`1.Inner`1</c>
    ///     owns position 1, so it reads <c>Inner&lt;T2&gt;</c>, the same name a <c>`1</c>
    ///     parameter of one of its members is given.
    /// </remarks>
    /// <param name="typeName">Raw (possibly qualified, possibly nested) type name that may contain backtick arity suffixes.</param>
    /// <param name="placeholderCount">
    ///     The number of type parameters in the label's placeholder sequence, or zero to count only
    ///     <paramref name="typeName"/>'s own declaring-type chain; the larger of the two is used.
    /// </param>
    /// <returns>The simple name with angle-bracket placeholder notation, or the simple name if no arity marker is present.</returns>
    private static string FormatTypeArity(string typeName, int placeholderCount = 0)
    {
        // Only the innermost type is shown; its enclosing types decide where its own parameters
        // start in the placeholder sequence
        var lastDot = typeName.LastIndexOf('.');
        var enclosingArity = lastDot >= 0 ? GetTypeArity(typeName[..lastDot]) : 0;
        var simpleName = typeName[(lastDot + 1)..];

        var tickIndex = simpleName.IndexOf('`');
        if (tickIndex < 0)
        {
            return simpleName;
        }

        var baseName = simpleName[..tickIndex];
        var arity = ParseCrefArity(simpleName[(tickIndex + 1)..]);
        if (arity <= 0)
        {
            return baseName;
        }

        var count = Math.Max(placeholderCount, enclosingArity + arity);
        var typeParams = string.Join(
            ", ",
            Enumerable.Range(enclosingArity, arity).Select(i => GetTypeParameterPlaceholder(i, count)));

        return $"{baseName}<{typeParams}>";
    }

    /// <summary>
    ///     Normalizes raw documentation text by collapsing runs of internal whitespace on each
    ///     line, trimming every line, collapsing runs of two or more consecutive blank lines down
    ///     to a single blank line, and preserving non-empty lines separated by newlines.
    /// </summary>
    /// <remarks>
    ///     The blank-line-run collapsing step guards against markdownlint MD012 violations that
    ///     would otherwise appear where adjacent block-level separators (a <c>&lt;list&gt;</c>, a
    ///     <c>&lt;br/&gt;</c>, or a fenced <c>&lt;code&gt;</c> block) each independently surround
    ///     themselves with a blank line — e.g. a list immediately followed by a fenced code block
    ///     would otherwise leave two blank lines between them. It runs after per-line collapsing
    ///     and trimming, and before the final <see cref="string.Trim()"/>, so a run of blank lines
    ///     at either boundary is first reduced to a single blank line and then removed entirely by
    ///     the trailing trim.
    /// </remarks>
    /// <param name="text">Raw text extracted from an XML documentation element.</param>
    /// <returns>Normalized multi-line text with no leading/trailing whitespace.</returns>
    private static string NormalizeDocumentationText(string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n')
            .Select(CollapseWhitespace)
            .Select(line => line.Trim());

        var collapsedLines = new List<string>();
        var previousWasBlank = false;
        foreach (var line in lines)
        {
            var isBlank = line.Length == 0;
            if (isBlank && previousWasBlank)
            {
                continue;
            }

            collapsedLines.Add(line);
            previousWasBlank = isBlank;
        }

        return string.Join("\n", collapsedLines).Trim();
    }

    /// <summary>
    ///     Joins all non-empty trimmed lines from <paramref name="text"/> into a single
    ///     space-separated string, collapsing all internal whitespace within each line.
    /// </summary>
    /// <param name="text">Raw text that may contain multiple lines and leading/trailing whitespace.</param>
    /// <returns>A single-line string with redundant whitespace removed.</returns>
    private static string NormalizeSingleLine(string text)
    {
        return string.Join(
            " ",
            text.Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace('\r', '\n')
                .Split('\n')
                .Select(CollapseWhitespace)
                .Select(line => line.Trim())
                .Where(line => line.Length > 0));
    }

    /// <summary>
    ///     Joins all non-empty trimmed lines from <paramref name="text"/> into a single
    ///     space-separated string, WITHOUT collapsing each line's internal whitespace runs.
    /// </summary>
    /// <remarks>
    ///     Used to flatten a multi-line <c>&lt;code&gt;</c> element into a single-line inline code
    ///     span (see <see cref="AppendCodeElementText"/>): unlike <see cref="NormalizeSingleLine"/>,
    ///     which is used for surrounding prose and deliberately collapses redundant whitespace, code
    ///     content may have significant internal spacing (alignment, multiple spaces, tabs) that
    ///     must survive being joined onto one line. Only leading/trailing whitespace on each line is
    ///     trimmed, and blank lines are dropped; everything else on a non-blank line is preserved
    ///     verbatim.
    /// </remarks>
    /// <param name="text">Raw multi-line code text (already dedented).</param>
    /// <returns>A single-line string with line boundaries collapsed to single spaces.</returns>
    private static string FlattenCodeToSingleLine(string text)
    {
        return string.Join(
            " ",
            text.Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace('\r', '\n')
                .Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.Length > 0));
    }

    /// <summary>
    ///     Collapses consecutive whitespace characters in <paramref name="text"/> to a single space,
    ///     preserving non-whitespace characters unchanged.
    /// </summary>
    /// <param name="text">The input text in which to collapse whitespace runs.</param>
    /// <returns>A string where every run of whitespace is replaced by a single space character.</returns>
    private static string CollapseWhitespace(string text)
    {
        var builder = new StringBuilder(text.Length);
        var previousWasWhitespace = false;

        foreach (var character in text)
        {
            if (char.IsWhiteSpace(character))
            {
                if (!previousWasWhitespace)
                {
                    builder.Append(' ');
                    previousWasWhitespace = true;
                }

                continue;
            }

            builder.Append(character);
            previousWasWhitespace = false;
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Removes common leading indentation from raw code text extracted from an XML doc
    ///     <c>&lt;code&gt;</c> element so the result renders flush-left in a fenced Markdown code block.
    /// </summary>
    /// <remarks>
    ///     The minimum indentation is computed from the leading whitespace of every non-blank line
    ///     (blank lines — lines that are entirely whitespace — are excluded from the calculation so
    ///     they do not artificially reduce the common prefix). That prefix is then stripped from every
    ///     line. Leading and trailing blank lines are removed from the final result.
    ///     Returns <see cref="string.Empty"/> for whitespace-only input so existing
    ///     <c>string.IsNullOrEmpty</c> guards remain effective.
    /// </remarks>
    /// <param name="text">Raw text content of a <c>&lt;code&gt;</c> element.</param>
    /// <returns>Dedented code text with no leading or trailing blank lines, or <see cref="string.Empty"/>.</returns>
    private static string DedentCode(string text)
    {
        // Normalize line endings to \n before splitting to handle \r\n and \r sources uniformly
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal)
                        .Replace('\r', '\n')
                        .Split('\n');

        // Compute minimum leading-whitespace count from non-blank lines only; blank lines must
        // not artificially reduce the common indent and will be preserved as empty in the output
        var minIndent = lines
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => line.TakeWhile(c => c == ' ' || c == '\t').Count())
            .DefaultIfEmpty(0)
            .Min();

        // Strip the common prefix from every line; lines shorter than minIndent become empty.
        // Normalize any remaining whitespace-only lines to string.Empty so lines that originally
        // carried only indentation (more than minIndent spaces) do not introduce trailing spaces
        // into the fenced code block output.
        var dedented = lines
            .Select(line => line.Length >= minIndent ? line[minIndent..] : string.Empty)
            .Select(line => string.IsNullOrWhiteSpace(line) ? string.Empty : line);

        // Remove leading and trailing blank lines so the output begins and ends with content
        var trimmed = dedented
            .SkipWhile(string.IsNullOrWhiteSpace)
            .Reverse()
            .SkipWhile(string.IsNullOrWhiteSpace)
            .Reverse()
            .ToList();

        return string.Join("\n", trimmed);
    }
}
