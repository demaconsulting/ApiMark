// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using System.Text;
using ApiMark.Core;
using ApiMark.Cpp.CppAst;

namespace ApiMark.Cpp;

/// <summary>
///     Resolves C++ type strings to Markdown text suitable for table cells and paragraphs in
///     the generated API documentation.
/// </summary>
/// <remarks>
///     Linkification is applied only in table cells and paragraphs — never inside fenced code
///     blocks, because Markdown links do not render inside fences. The result is Markdown: the
///     type text is escaped with <see cref="MarkdownEscaper.Escape"/>, so a <c>*</c>, <c>&lt;</c>,
///     or <c>&gt;</c> of the type renders literally, and only the link that
///     <see cref="Linkify"/> splices in is Markdown syntax. Three outcomes are possible for each
///     type string:
///     <list type="bullet">
///       <item>
///         <term>Intra-library type</term>
///         <description>
///             When the stripped base name names a key in <see cref="_knownTypes"/>, looked up from the scope
///             the type is written in outward and the global namespace last (as C++ looks names up), or
///             else by a short name only one known type has, a relative Markdown link to the type's page is
///             emitted.
///         </description>
///       </item>
///       <item>
///         <term>Primitive or <c>std::</c> type</term>
///         <description>
///             Emitted as plain text and NOT tracked as an external type.
///         </description>
///       </item>
///       <item>
///         <term>Non-std external type</term>
///         <description>
///             Emitted as plain text and added to the caller-supplied
///             <see cref="CppExternalTypeInfo"/> set for later emission in the
///             "External Types" section.
///         </description>
///       </item>
///     </list>
///     In a member pointer (<c>int Widget::*</c>, <c>void (Widget::*)(int)</c>), the class written before
///     each <c>::*</c> is linked when it is a known type and is never tracked as an external type.
///     Stateless with respect to type-link resolution itself; mutable state is
///     carried only via the caller-supplied <see cref="ISet{T}"/> parameter.
///     Thread-safe for concurrent resolution when each caller supplies its own
///     <see cref="ISet{T}"/> instance.
/// </remarks>
internal sealed class CppTypeLinkResolver
{
    /// <summary>
    ///     C++ primitive type names that are always rendered as plain text and never
    ///     tracked as external dependencies.
    /// </summary>
    private static readonly HashSet<string> Primitives = new(StringComparer.Ordinal)
    {
        "void", "bool", "int", "short", "long", "unsigned", "float", "double",
        "char", "wchar_t", "size_t", "ptrdiff_t", "auto", "nullptr_t",
        "int8_t", "int16_t", "int32_t", "int64_t",
        "uint8_t", "uint16_t", "uint32_t", "uint64_t",
    };

    /// <summary>
    ///     Maps fully-qualified C++ type names (using <c>::</c> separators) to their
    ///     documentation page keys (using <c>/</c> separators).
    ///     For example, <c>"fixtures::SampleClass"</c> maps to <c>"fixtures/SampleClass"</c>.
    /// </summary>
    private readonly IReadOnlyDictionary<string, string> _knownTypes;

    /// <summary>
    ///     Initializes a new instance of <see cref="CppTypeLinkResolver"/> with the
    ///     map of known intra-library types.
    /// </summary>
    /// <param name="knownTypes">
    ///     Dictionary mapping fully-qualified C++ type names (<c>::</c> separators) to
    ///     page keys (<c>/</c> separators). Must not be null.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="knownTypes"/> is null.</exception>
    public CppTypeLinkResolver(IReadOnlyDictionary<string, string> knownTypes)
    {
        ArgumentNullException.ThrowIfNull(knownTypes);
        _knownTypes = knownTypes;
    }

    /// <summary>
    ///     Resolves <paramref name="cppTypeString"/> to Markdown: escaped text with a link when it
    ///     names an intra-library type, escaped text when it is a primitive or <c>std::</c> type,
    ///     or escaped text with external tracking when it names a non-std external type.
    /// </summary>
    /// <param name="cppTypeString">
    ///     The simplified C++ type string to resolve (e.g. <c>"const fixtures::SampleClass &amp;"</c>).
    ///     When null or whitespace, the value is returned unchanged.
    /// </param>
    /// <param name="currentFolder">
    ///     The folder path of the Markdown file that will contain the link, relative to the
    ///     documentation output root (e.g. <c>"fixtures/SampleClass"</c>), exactly as the emitter
    ///     writes it: it must already be an approved registry path and is used as is.
    ///     The linked type's page key is likewise an approved path, so nothing is mapped here.
    ///     Used to compute relative path hrefs. Pass an empty string or <see langword="null"/>
    ///     for root-level files; a <see langword="null"/> value is treated as an empty string.
    /// </param>
    /// <param name="externalTypes">
    ///     Mutable set that accumulates non-std external type references found during
    ///     resolution. The caller creates this set per output file and emits the "External
    ///     Types" section after all table rows have been written. Must not be null.
    /// </param>
    /// <param name="scope">
    ///     The C++ scope the type is written in: the qualified name of the enclosing class or namespace
    ///     (<c>ns::Widget</c>), empty for the global namespace. An unqualified or relatively qualified name is
    ///     looked up from this scope outward, the global namespace last, the way C++ looks it up, so
    ///     <c>Widget</c> written in <c>namespace global</c> names <c>global::Widget</c> even when a global
    ///     <c>Widget</c> is known too. Template arguments of the scope's components are ignored.
    /// </param>
    /// <returns>
    ///     Returns the Markdown-escaped type text with the base type token replaced by a link if the
    ///     type is a known intra-library type; otherwise returns the Markdown-escaped value, which is
    ///     also what a type written with a declarator group (a function pointer or array reference)
    ///     gets, without external tracking. In a member pointer (<c>int Widget::*</c>,
    ///     <c>void (Widget::*)(int)</c>) the class is linked when it is a known type and is never tracked
    ///     as an external type (see <see cref="LinkifyMemberPointer"/>). The result is ready for a table cell or
    ///     paragraph and must not be escaped again. Returns null, empty, or whitespace input unchanged.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="externalTypes"/> is null.</exception>
    public string? Linkify(
        string? cppTypeString,
        string currentFolder,
        ISet<CppExternalTypeInfo> externalTypes,
        string scope = "")
    {
        ArgumentNullException.ThrowIfNull(externalTypes);

        if (string.IsNullOrWhiteSpace(cppTypeString))
        {
            return cppTypeString;
        }

        // Treat null currentFolder and scope as empty strings (root-level file, global namespace)
        currentFolder ??= string.Empty;
        scope ??= string.Empty;

        // A member pointer (int Widget::*, void (Widget::*)(int)) names its class before a ::* outside template
        // arguments; that class is linked in place, and the rest is never split at its last ::, which gave an External
        // Types row with no type and the namespace "int Widget"
        var masked = CppSpellingScanner.MaskNestedText(cppTypeString);
        if (masked.Contains("::*", StringComparison.Ordinal))
        {
            return LinkifyMemberPointer(cppTypeString, masked, currentFolder, externalTypes, scope);
        }

        // A type written with a declarator group, such as a function pointer (void (*)(int)) or an array
        // reference (int (&)[3]), has no single base name
        // to strip down to, so it is shown as written and never tracked as an external type. The check
        // runs on the whole spelling, because stripping cuts at the first '<' and would hide the group
        // of Box<int> (*)(int)
        if (HasDeclaratorGroup(cppTypeString))
        {
            return MarkdownEscaper.Escape(cppTypeString);
        }

        // Strip qualifiers to isolate the base type name for lookup; a name written with a global qualifier
        // (::std::string, ::acme::Widget, as clang 22 keeps it) is fully qualified, so it is looked up and tracked
        // without the leading ::, which would otherwise give an External Types row in the namespace "::acme"
        var stripped = StripQualifiers(cppTypeString);
        var isGlobal = stripped.StartsWith("::", StringComparison.Ordinal);
        if (isGlobal)
        {
            stripped = stripped[2..];
        }

        if (string.IsNullOrEmpty(stripped))
        {
            return MarkdownEscaper.Escape(cppTypeString);
        }

        // Primitives are always rendered as plain text
        if (Primitives.Contains(stripped))
        {
            return MarkdownEscaper.Escape(cppTypeString);
        }

        // std:: types are always rendered as plain text and never tracked as external;
        // only the stripped base name is checked so that intra-library types whose
        // signatures contain std:: template arguments (e.g. Foo<std::string>) are
        // still linkified correctly
        if (stripped.StartsWith("std::", StringComparison.Ordinal))
        {
            return MarkdownEscaper.Escape(cppTypeString);
        }

        // Look the name up from the scope it is written in outward, then fall back to short-name matching; a globally
        // qualified name is fully qualified, so only an exact match is the type
        var pageKey = isGlobal ? _knownTypes.GetValueOrDefault(stripped) : FindPageKey(stripped, scope);
        if (pageKey != null)
        {
            // Intra-library type: replace only the base type token in the original string,
            // preserving qualifiers (const, *, &, etc.) around the link
            return BuildIntraLibraryLink(cppTypeString, currentFolder, stripped, pageKey);
        }

        // External type with a namespace: track for the External Types section
        TrackExternalType(stripped, externalTypes);
        return MarkdownEscaper.Escape(cppTypeString);
    }

    /// <summary>
    ///     Builds the Markdown-linked replacement for <paramref name="cppTypeString"/> once
    ///     <paramref name="stripped"/> has been resolved to <paramref name="pageKey"/>, replacing
    ///     only the base type token and preserving surrounding qualifiers (const, *, &amp;, etc.).
    /// </summary>
    /// <param name="cppTypeString">The original, unstripped C++ type string.</param>
    /// <param name="currentFolder">The folder path of the Markdown file that will contain the link.</param>
    /// <param name="stripped">The base type name after qualifier removal.</param>
    /// <param name="pageKey">The resolved documentation page key for <paramref name="stripped"/>.</param>
    /// <returns>
    ///     The Markdown-escaped type string with the base type token replaced by a Markdown link whose
    ///     text is the escaped short name; the text before and after the token is escaped on its own.
    /// </returns>
    private static string BuildIntraLibraryLink(string cppTypeString, string currentFolder, string stripped, string pageKey)
    {
        // Both the current folder and the page key are approved registry paths; no mapping happens here
        var shortName = stripped.Contains("::", StringComparison.Ordinal)
            ? stripped[(stripped.LastIndexOf("::", StringComparison.Ordinal) + 2)..]
            : stripped;
        var linked = FormatLink(shortName, currentFolder, pageKey);

        // Position-aware single-site replacement: search for shortName only in the
        // portion of cppTypeString before the first '<'. This prevents looking inside
        // template arguments — which may contain qualified names sharing a prefix with
        // shortName (e.g. ns::Foo<ns::FooBar> must not linkify FooBar instead of Foo).
        // LastIndexOf within that slice naturally lands on the correct token site.
        var ltPos = cppTypeString.IndexOf('<', StringComparison.Ordinal);
        var searchRange = ltPos >= 0 ? cppTypeString[..ltPos] : cppTypeString;
        var idx = searchRange.LastIndexOf(shortName, StringComparison.Ordinal);
        if (idx < 0)
        {
            // Fallback: should never happen in practice, but avoid silent corruption
            return MarkdownEscaper.Escape(cppTypeString);
        }

        // Escape the text around the link, so qualifiers and template arguments render literally
        return MarkdownEscaper.Escape(cppTypeString[..idx]) + linked + MarkdownEscaper.Escape(cppTypeString[(idx + shortName.Length)..]);
    }

    /// <summary>
    ///     Formats the Markdown link to the page of a known type: the escaped short name as the link text and the
    ///     path of the page relative to <paramref name="currentFolder"/> as the target.
    /// </summary>
    /// <param name="shortName">The unqualified name of the type, without template arguments.</param>
    /// <param name="currentFolder">The folder path of the Markdown file that will contain the link.</param>
    /// <param name="pageKey">The documentation page key of the type.</param>
    /// <returns>The Markdown link, such as <c>[Widget](../Widget.md)</c>.</returns>
    private static string FormatLink(string shortName, string currentFolder, string pageKey) =>
        $"[{MarkdownEscaper.Escape(shortName)}]({LinkPath.Relative(currentFolder, pageKey + ".md")})";

    /// <summary>
    ///     Resolves a type spelling that holds a member pointer (a <c>::*</c> outside template arguments) to Markdown,
    ///     linking the class of each member pointer when it names a known type.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         For each <c>::*</c> of <paramref name="masked"/>, <see cref="CppSpellingScanner.ReadQualifierChain"/>
    ///         reads the class written before it (<c>Widget</c>, <c>Outer::Inner</c>, <c>Box&lt;T&gt;</c>,
    ///         <c>ns::Widget</c>). A global qualifier before it (<c>::ns::Widget::*</c>, which clang 22 keeps as written)
    ///         belongs to the class: it is escaped with it, never passed on as part of the pointee type, and the class is
    ///         looked up without it. The class's name without template arguments is looked up from the page's scope
    ///         (<see cref="FindMemberPointerClassPageKey"/>), because the parser writes the class relative to the
    ///         enclosing namespaces and classes (<c>Inner::*</c> inside <c>ns::Outer</c>). A known class has its last
    ///         component replaced by a link and keeps its qualifiers and template arguments as written.
    ///     </para>
    ///     <para>
    ///         The class is never tracked as an external type: the chain may be relative to the enclosing scopes, so
    ///         the text before its last <c>::</c> is not a reliable namespace. A <c>std::</c> class is not linked.
    ///         When the spelling has no declarator group (<c>acme::Widget Statics::*</c>), the text before the first
    ///         class is the pointee type and is resolved by <see cref="Linkify"/> like any type; inside a declarator
    ///         group (<c>void (Widget::*)(int)</c>) everything but the classes is escaped as written, as for any type
    ///         with a declarator group.
    ///     </para>
    /// </remarks>
    /// <param name="cppTypeString">The type spelling.</param>
    /// <param name="masked">The spelling masked by <see cref="CppSpellingScanner.MaskNestedText"/>.</param>
    /// <param name="currentFolder">The folder path of the Markdown file that will contain the link.</param>
    /// <param name="externalTypes">Mutable set that accumulates external type references of the pointee type.</param>
    /// <param name="scope">The C++ scope the type is written in; empty for the global namespace.</param>
    /// <returns>The Markdown-escaped spelling with each known member-pointer class linked.</returns>
    private string LinkifyMemberPointer(
        string cppTypeString,
        string masked,
        string currentFolder,
        ISet<CppExternalTypeInfo> externalTypes,
        string scope)
    {
        var hasDeclaratorGroup = masked.Contains('(');
        var result = new StringBuilder();
        var written = 0;
        var star = masked.IndexOf("::*", StringComparison.Ordinal);
        var isFirst = true;
        while (star >= 0)
        {
            var components = CppSpellingScanner.ReadQualifierChain(masked, star, out var chainStart);

            // A global qualifier (int ::Thing::*) belongs to the class, so it is never part of the pointee type
            var classStart = CppSpellingScanner.HasGlobalQualifier(masked, chainStart) ? chainStart - 2 : chainStart;
            if (components.Count > 0 && classStart >= written)
            {
                // The text before the first class of a member pointer without a declarator group is its pointee type
                var before = cppTypeString[written..classStart];
                result.Append(isFirst && !hasDeclaratorGroup && !string.IsNullOrWhiteSpace(before)
                    ? Linkify(before, currentFolder, externalTypes, scope)
                    : MarkdownEscaper.Escape(before));
                var isGlobal = classStart < chainStart;
                result.Append(MarkdownEscaper.Escape(cppTypeString[classStart..chainStart]));
                result.Append(LinkMemberPointerClass(cppTypeString, masked, components, isGlobal, currentFolder, scope));
                written = star;
            }

            isFirst = false;
            star = masked.IndexOf("::*", star + 3, StringComparison.Ordinal);
        }

        result.Append(MarkdownEscaper.Escape(cppTypeString[written..]));
        return result.ToString();
    }

    /// <summary>
    ///     Returns the Markdown for the class of a member pointer: its last component linked when the class is a known
    ///     type, and the rest escaped as written.
    /// </summary>
    /// <param name="cppTypeString">The type spelling.</param>
    /// <param name="masked">The spelling masked by <see cref="CppSpellingScanner.MaskNestedText"/>.</param>
    /// <param name="components">The class's components, outermost first, as offsets into the spelling.</param>
    /// <param name="isGlobal">
    ///     Whether the class is written with a global qualifier (<c>::ns::Widget::*</c>), so it is fully qualified and
    ///     only an exact match is the class.
    /// </param>
    /// <param name="currentFolder">The folder path of the Markdown file that will contain the link.</param>
    /// <param name="scope">The C++ scope the type is written in; empty for the global namespace.</param>
    /// <returns>The Markdown for the class, from its first component to the end of its last.</returns>
    private string LinkMemberPointerClass(
        string cppTypeString,
        string masked,
        List<(int Start, int End)> components,
        bool isGlobal,
        string currentFolder,
        string scope)
    {
        // The name of each component ends at its template arguments, which are masked, so the first < is theirs
        var nameEnds = components
            .Select(c =>
            {
                var lt = masked.IndexOf('<', c.Start, c.End - c.Start);
                return lt >= 0 ? lt : c.End;
            })
            .ToList();
        var name = string.Join("::", components.Select((c, i) => cppTypeString[c.Start..nameEnds[i]]));
        var classStart = components[0].Start;
        var classEnd = components[^1].End;

        // A globally qualified class is written fully qualified, so it is never resolved relative to the page's scope
        string? pageKey;
        if (name.StartsWith("std::", StringComparison.Ordinal))
        {
            pageKey = null;
        }
        else if (isGlobal)
        {
            pageKey = _knownTypes.GetValueOrDefault(name);
        }
        else
        {
            pageKey = FindMemberPointerClassPageKey(name, currentFolder, scope);
        }

        if (pageKey == null)
        {
            return MarkdownEscaper.Escape(cppTypeString[classStart..classEnd]);
        }

        var last = components[^1];
        var lastNameEnd = nameEnds[^1];
        return MarkdownEscaper.Escape(cppTypeString[classStart..last.Start])
            + FormatLink(cppTypeString[last.Start..lastNameEnd], currentFolder, pageKey)
            + MarkdownEscaper.Escape(cppTypeString[lastNameEnd..classEnd]);
    }

    /// <summary>
    ///     Looks up the page key of the class of a member pointer, written relative to the enclosing namespaces and
    ///     classes (<c>Inner</c> or <c>Outer::Inner</c> for <c>ns::Outer::Inner</c>), the way C++ looks a name up from
    ///     the scope it is written in.
    /// </summary>
    /// <remarks>
    ///     The name is first looked up from <paramref name="scope"/> outward (see <see cref="FindInEnclosingScopes"/>),
    ///     the global namespace last. Otherwise the candidates are the known types whose qualified name ends with
    ///     <c>::</c> and <paramref name="name"/>; one candidate is the class. Among several, the one whose page key
    ///     shares the most leading folders with <paramref name="currentFolder"/> is the class, because the page that
    ///     shows the member pointer is in or next to the scope it is declared in (<c>Inner::*</c> on the page of
    ///     <c>ns::Statics::Inner</c> names <c>ns::Statics::Inner</c>, not <c>other::Outer::Inner</c>). A tie is
    ///     ambiguous and gives no link.
    /// </remarks>
    /// <param name="name">The class name without template arguments, its components joined by <c>::</c>.</param>
    /// <param name="currentFolder">The folder path of the Markdown file that will contain the link.</param>
    /// <param name="scope">The C++ scope the type is written in; empty for the global namespace.</param>
    /// <returns>The page key when one known type is the class; <see langword="null"/> otherwise.</returns>
    private string? FindMemberPointerClassPageKey(string name, string currentFolder, string scope)
    {
        // The name as C++ looks it up from the scope it is written in, the global namespace last
        if (FindInEnclosingScopes(name, scope) is { } key)
        {
            return key;
        }

        // Every known type whose trailing scopes are the name, ranked by the folders its page shares with this page
        var suffix = "::" + name;
        var folders = currentFolder.Split('/', StringSplitOptions.RemoveEmptyEntries);
        string? bestKey = null;
        var bestShared = -1;
        var tied = false;
        foreach (var (knownQualified, knownKey) in _knownTypes)
        {
            if (!knownQualified.EndsWith(suffix, StringComparison.Ordinal))
            {
                continue;
            }

            var shared = knownKey.Split('/').Zip(folders).TakeWhile(pair => pair.First == pair.Second).Count();
            if (shared > bestShared)
            {
                bestKey = knownKey;
                bestShared = shared;
                tied = false;
            }
            else if (shared == bestShared)
            {
                tied = true;
            }
        }

        return tied ? null : bestKey;
    }

    /// <summary>
    ///     Records <paramref name="stripped"/> as a non-std external type reference in
    ///     <paramref name="externalTypes"/> when it is qualified by a non-<c>std</c> namespace.
    /// </summary>
    /// <param name="stripped">The base type name after qualifier removal.</param>
    /// <param name="externalTypes">Mutable set that accumulates external type references.</param>
    private static void TrackExternalType(string stripped, ISet<CppExternalTypeInfo> externalTypes)
    {
        var ns = ExtractNamespace(stripped);
        if (string.IsNullOrEmpty(ns) || ns == "std" || ns.StartsWith("std::", StringComparison.Ordinal))
        {
            return;
        }

        var lastSep = stripped.LastIndexOf("::", StringComparison.Ordinal);
        var shortName = lastSep >= 0 ? stripped[(lastSep + 2)..] : stripped;
        externalTypes.Add(new CppExternalTypeInfo(shortName, ns));
    }

    /// <summary>
    ///     Looks up the page key for <paramref name="stripped"/> in <see cref="_knownTypes"/>: first from
    ///     <paramref name="scope"/> outward (see <see cref="FindInEnclosingScopes"/>), the global namespace last; then
    ///     by short (unqualified) name.
    /// </summary>
    /// <param name="stripped">The base type name after qualifier removal.</param>
    /// <param name="scope">The C++ scope the type is written in; empty for the global namespace.</param>
    /// <returns>The page key when found; <see langword="null"/> otherwise.</returns>
    private string? FindPageKey(string stripped, string scope)
    {
        // The name as C++ looks it up from the scope it is written in, the global namespace last
        if (FindInEnclosingScopes(stripped, scope) is { } key)
        {
            return key;
        }

        // Short-name fallback: only used when exactly one known type has this unqualified name.
        // If multiple types share the same short name (e.g. Outer::size_type and Other::size_type),
        // the reference is ambiguous and we fall through to external-type tracking instead.
        string? matchKey = null;
        var ambiguous = false;
        foreach (var (knownQualified, knownKey) in _knownTypes)
        {
            var lastSep = knownQualified.LastIndexOf("::", StringComparison.Ordinal);
            var shortName = lastSep >= 0 ? knownQualified[(lastSep + 2)..] : knownQualified;
            if (shortName == stripped)
            {
                if (matchKey != null)
                {
                    ambiguous = true;
                    break;
                }

                matchKey = knownKey;
            }
        }

        return ambiguous ? null : matchKey;
    }

    /// <summary>
    ///     Looks a name up the way C++ looks up a name written in a scope: qualified with each enclosing scope from
    ///     the innermost outward, and in the global namespace (the name as written) last.
    /// </summary>
    /// <remarks>
    ///     In <c>ns::Outer</c>, <c>Inner</c> is tried as <c>ns::Outer::Inner</c>, <c>ns::Inner</c>, then
    ///     <c>Inner</c>, and the relatively qualified <c>Outer::Inner</c> as <c>ns::Outer::Outer::Inner</c>,
    ///     <c>ns::Outer::Inner</c>, then <c>Outer::Inner</c>. The known types hold a global type under its plain name,
    ///     so it is found only when no enclosing scope declares the name: <c>Widget</c> in <c>namespace global</c>
    ///     names <c>global::Widget</c>, not the global <c>Widget</c>.
    /// </remarks>
    /// <param name="name">The name without template arguments, its components joined by <c>::</c>.</param>
    /// <param name="scope">
    ///     The qualified name of the enclosing class or namespace, empty for the global namespace; template arguments
    ///     of its components are ignored.
    /// </param>
    /// <returns>The page key of the first known type found; <see langword="null"/> when none is.</returns>
    private string? FindInEnclosingScopes(string name, string scope)
    {
        var components = SplitScope(scope);
        for (var count = components.Count; count > 0; count--)
        {
            if (_knownTypes.TryGetValue($"{string.Join("::", components.Take(count))}::{name}", out var key))
            {
                return key;
            }
        }

        return _knownTypes.GetValueOrDefault(name);
    }

    /// <summary>
    ///     Splits a qualified scope name into its components at the <c>::</c> outside template arguments, each without
    ///     its template arguments (<c>ns::Box&lt;std::pair&lt;int, int&gt;&gt;::Inner</c> gives <c>ns</c>,
    ///     <c>Box</c>, <c>Inner</c>); a leading global qualifier is ignored.
    /// </summary>
    /// <param name="scope">The qualified scope name; empty for the global namespace.</param>
    /// <returns>The components, outermost first; empty for the global namespace.</returns>
    private static List<string> SplitScope(string scope)
    {
        var components = new List<string>();
        var masked = CppSpellingScanner.MaskNestedText(scope);
        var start = 0;
        while (start <= scope.Length)
        {
            var separator = masked.IndexOf("::", start, StringComparison.Ordinal);
            var end = separator >= 0 ? separator : scope.Length;
            var lt = masked.IndexOf('<', start, end - start);
            var component = scope[start..(lt >= 0 ? lt : end)].Trim();
            if (component.Length > 0)
            {
                components.Add(component);
            }

            if (separator < 0)
            {
                break;
            }

            start = separator + 2;
        }

        return components;
    }

    /// <summary>
    ///     Returns whether a C++ type spelling holds a <c>(</c> outside template arguments: a declarator group, as in a
    ///     function pointer (<c>void (*)(int)</c>), a member pointer (<c>void (Box&lt;int&gt;::*)(int)</c>), or an array
    ///     reference (<c>int (&amp;)[3]</c>), or a type specifier such as <c>decltype(x)</c>.
    /// </summary>
    /// <remarks>
    ///     Such a type has no single base name to link or track, so <see cref="Linkify"/> shows it as written. The
    ///     spelling is searched in a copy in which the literals, the content of every template-argument list, and the
    ///     content of every expression are masked (see <see cref="CppSpellingScanner.MaskNestedText"/>), so a
    ///     <c>(</c> inside template arguments, as in <c>std::function&lt;void (int)&gt;</c> or
    ///     <c>Box&lt;(3 &gt; 2)&gt;</c>, belongs to an argument and does not count, and those types are still linked by
    ///     their base name. Template-argument depth is tracked apart from parenthesis, bracket, and brace depth, so a
    ///     comparison inside an argument, parenthesized or not (<c>Box&lt;1 &lt; 2&gt; (*)(int)</c>,
    ///     <c>TBox&lt;int[N &lt; 2 ? 1 : 2]&gt; (*)(int)</c>), neither opens nor closes template arguments, and
    ///     <c>Box&lt;'('&gt; (*)(int)</c> has a declarator group while <c>Box&lt;')'&gt;</c> has none. Pure and
    ///     thread-safe.
    /// </remarks>
    /// <param name="typeString">The C++ type spelling. Must not be null.</param>
    /// <returns><see langword="true"/> when a <c>(</c> appears outside template arguments.</returns>
    internal static bool HasDeclaratorGroup(string typeString) =>
        CppSpellingScanner.MaskNestedText(typeString).Contains('(');

    /// <summary>
    ///     Removes C++ cv-qualifiers (<c>const</c>, <c>volatile</c>), reference qualifiers
    ///     (<c>&amp;</c>, <c>&amp;&amp;</c>), pointer qualifiers (<c>*</c>), and generic
    ///     template arguments from a type string to isolate the base type name.
    /// </summary>
    /// <remarks>
    ///     Template arguments are removed because the base name is what identifies the type
    ///     in the documentation tree; e.g. <c>Stack&lt;T&gt;</c> resolves via <c>Stack</c>.
    /// </remarks>
    /// <param name="typeString">The raw C++ type string to strip.</param>
    /// <returns>The base type name without qualifiers or template arguments.</returns>
    internal static string StripQualifiers(string typeString)
    {
        var s = typeString.Trim();

        while (true)
        {
            var previous = s;

            s = TrimLeadingCvQualifiers(s).TrimEnd();

            // Remove one trailing reference/pointer/cv-qualifier per iteration; the loop
            // repeats so multiple trailing qualifiers (e.g. "* const") are fully stripped
            if (TryTrimOneTrailingQualifier(s, out var afterTrailingTrim))
            {
                s = afterTrailingTrim;
                continue;
            }

            if (s == previous)
            {
                break;
            }
        }

        // Remove template arguments — base name is everything before the first '<'
        var ltIdx = s.IndexOf('<');
        if (ltIdx >= 0)
        {
            s = s[..ltIdx].TrimEnd();
        }

        return s;
    }

    /// <summary>
    ///     Removes leading <c>const</c> and <c>volatile</c> cv-qualifiers from a type string,
    ///     regardless of order.
    /// </summary>
    /// <param name="s">The type string to strip leading qualifiers from.</param>
    /// <returns>The type string with leading cv-qualifiers removed.</returns>
    private static string TrimLeadingCvQualifiers(string s)
    {
        // Remove leading cv-qualifiers until no more remain, regardless of order
        if (s.StartsWith("const ", StringComparison.Ordinal))
        {
            s = s[6..].TrimStart();
        }

        if (s.StartsWith("volatile ", StringComparison.Ordinal))
        {
            s = s[9..].TrimStart();
        }

        return s;
    }

    /// <summary>
    ///     Attempts to remove a single trailing reference, pointer, or cv-qualifier token
    ///     (<c>&amp;&amp;</c>, <c>&amp;</c>, <c>*</c>, <c>const</c>, <c>volatile</c>) from
    ///     the end of a type string.
    /// </summary>
    /// <param name="s">The type string to strip a trailing qualifier from.</param>
    /// <param name="trimmed">The type string with the matched trailing qualifier removed.</param>
    /// <returns><see langword="true"/> when a trailing qualifier was matched and removed.</returns>
    private static bool TryTrimOneTrailingQualifier(string s, out string trimmed)
    {
        if (s.EndsWith(" &&", StringComparison.Ordinal)) { trimmed = s[..^3].TrimEnd(); return true; }
        if (s.EndsWith("&&", StringComparison.Ordinal)) { trimmed = s[..^2].TrimEnd(); return true; }
        if (s.EndsWith(" &", StringComparison.Ordinal)) { trimmed = s[..^2].TrimEnd(); return true; }
        if (s.EndsWith('&')) { trimmed = s[..^1].TrimEnd(); return true; }
        if (s.EndsWith(" *", StringComparison.Ordinal)) { trimmed = s[..^2].TrimEnd(); return true; }
        if (s.EndsWith('*')) { trimmed = s[..^1].TrimEnd(); return true; }
        if (s.EndsWith(" const", StringComparison.OrdinalIgnoreCase)) { trimmed = s[..^6].TrimEnd(); return true; }
        if (s.EndsWith(" volatile", StringComparison.OrdinalIgnoreCase)) { trimmed = s[..^9].TrimEnd(); return true; }

        trimmed = s;
        return false;
    }

    /// <summary>
    ///     Extracts the namespace portion from a qualified C++ name by taking everything
    ///     before the last <c>::</c> separator.
    /// </summary>
    /// <param name="qualifiedName">The qualified C++ name (e.g. <c>"acme::io::Logger"</c>).</param>
    /// <returns>
    ///     The namespace (e.g. <c>"acme::io"</c>), or an empty string when the name is
    ///     unqualified.
    /// </returns>
    private static string ExtractNamespace(string qualifiedName)
    {
        var lastSep = qualifiedName.LastIndexOf("::", StringComparison.Ordinal);
        return lastSep >= 0 ? qualifiedName[..lastSep] : string.Empty;
    }
}
