// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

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
///             When the stripped base name matches a key in <see cref="_knownTypes"/>,
///             a relative Markdown link to the type's page is emitted.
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
    /// <returns>
    ///     Returns the Markdown-escaped type text with the base type token replaced by a link if the
    ///     type is a known intra-library type; otherwise returns the Markdown-escaped value, which is
    ///     also what a type written with a declarator group (a function pointer, member pointer, or
    ///     array reference) gets, without external tracking. The result is ready for a table cell or
    ///     paragraph and must not be escaped again. Returns null, empty, or whitespace input unchanged.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="externalTypes"/> is null.</exception>
    public string? Linkify(
        string? cppTypeString,
        string currentFolder,
        ISet<CppExternalTypeInfo> externalTypes)
    {
        ArgumentNullException.ThrowIfNull(externalTypes);

        if (string.IsNullOrWhiteSpace(cppTypeString))
        {
            return cppTypeString;
        }

        // Treat null currentFolder as an empty string (root-level file)
        currentFolder ??= string.Empty;

        // A type written with a declarator group, such as a function pointer (void (*)(int)), a member
        // pointer (void (Widget::*)(int)), or an array reference (int (&)[3]), has no single base name
        // to strip down to, so it is shown as written and never tracked as an external type. The check
        // runs on the whole spelling, because stripping cuts at the first '<' and would hide the group
        // of Box<int> (*)(int)
        if (HasDeclaratorGroup(cppTypeString))
        {
            return MarkdownEscaper.Escape(cppTypeString);
        }

        // Strip qualifiers to isolate the base type name for lookup
        var stripped = StripQualifiers(cppTypeString);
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

        // Check for an exact qualified-name match first, then fall back to short-name matching
        var pageKey = FindPageKey(stripped);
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
        var relativePath = LinkPath.Relative(currentFolder, pageKey + ".md");
        var shortName = stripped.Contains("::", StringComparison.Ordinal)
            ? stripped[(stripped.LastIndexOf("::", StringComparison.Ordinal) + 2)..]
            : stripped;
        var linked = $"[{MarkdownEscaper.Escape(shortName)}]({relativePath})";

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
    ///     Looks up the page key for <paramref name="stripped"/> in <see cref="_knownTypes"/>.
    ///     First tries an exact qualified match; falls back to matching by short (unqualified) name.
    /// </summary>
    /// <param name="stripped">The base type name after qualifier removal.</param>
    /// <returns>The page key when found; <see langword="null"/> otherwise.</returns>
    private string? FindPageKey(string stripped)
    {
        // Exact match on the fully-qualified name
        if (_knownTypes.TryGetValue(stripped, out var key))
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
