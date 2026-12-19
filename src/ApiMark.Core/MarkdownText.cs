using System.Text;

namespace ApiMark.Core;

/// <summary>
///     Turns raw API text (type, member, parameter, and namespace names, rendered default values)
///     into inline Markdown that renders exactly as written, and builds the id GitHub gives a heading.
/// </summary>
/// <remarks>
///     <para>
///         Every language emitter writes API names into headings, link labels, table cells, and
///         prose. Those names can contain characters that Markdown treats as syntax: the
///         <c>*</c> of a pointer type or of <c>operator *</c>, the <c>_</c> of <c>__init__</c>, the
///         <c>&lt;</c> and <c>&gt;</c> of a generic type, and so on. Unescaped, a renderer turns them
///         into emphasis, HTML tags, or strikethrough, so the reader sees a different name than the
///         API declares and the heading id no longer matches the anchor the emitter computed.
///         <see cref="EscapeInline"/> is the one place that decides which characters need a
///         backslash, so every emitter escapes names the same way, and
///         <see cref="BuildHeadingAnchor"/> is the one place that computes a heading's id (numbered
///         per page by <see cref="HeadingAnchorTable"/>).
///     </para>
///     <para>
///         The class is stateless; every member is pure and thread-safe.
///     </para>
/// </remarks>
public static class MarkdownText
{
    /// <summary>
    ///     Backslash-escapes the characters of <paramref name="text"/> that inline Markdown would
    ///     otherwise read as syntax, so the text renders literally in a heading, link label, table
    ///     cell, or paragraph.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The escapes are the ones needed, not every ASCII punctuation character, so the raw
    ///         Markdown stays compact for AI readers:
    ///     </para>
    ///     <list type="bullet">
    ///         <item>
    ///             <description>
    ///                 <c>\</c>, <c>`</c>, <c>*</c>, <c>&lt;</c>, <c>&gt;</c>, and <c>~</c> are always
    ///                 escaped: they start an escape, a code span, emphasis, an HTML tag or autolink,
    ///                 or GFM strikethrough.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 A run of <c>_</c> is escaped unless the characters on both sides of the run are
    ///                 letters or digits: CommonMark never lets such an in-word run open or close
    ///                 emphasis, so <c>my_field</c> and <c>a__b</c> stay unchanged, while
    ///                 <c>_value</c>, <c>__init__</c>, and <c>T_</c> are escaped.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 <c>&amp;</c> is escaped only when it starts an entity or numeric character
    ///                 reference (<c>&amp;amp;</c>, <c>&amp;#35;</c>, <c>&amp;#x23;</c>), which a
    ///                 renderer would replace by the character it names; <c>operator &amp;</c> stays
    ///                 unchanged.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 <c>[</c> and <c>]</c> are paired as nested brackets, and a bracket is escaped
    ///                 when it has no partner (<c>"["</c>, <c>"]"</c>), and both brackets of a pair are
    ///                 escaped when <c>(</c> follows the <c>]</c> (<c>"[a](b)"</c>), which is the only
    ///                 way an inline link or image can form, since ApiMark writes no link reference
    ///                 definitions. The brackets left unescaped are therefore balanced and never
    ///                 followed by <c>(</c>, so the text stays intact as the label of a link
    ///                 (<c>[Foo(string s = "]")](Foo.md)</c>), where an unbalanced bracket would end
    ///                 the label early or start another one. API names never need this; a rendered
    ///                 string default value can.
    ///             </description>
    ///         </item>
    ///     </list>
    ///     <para>
    ///         Not escaped: balanced brackets not followed by <c>(</c> (as in <c>int[]</c>,
    ///         <c>int[,]</c>, and <c>unmanaged[Cdecl]</c>), and <c>|</c>, which the table writer
    ///         already escapes in every cell and which is ordinary text in headings and paragraphs.
    ///         Escaping it here would double the backslash in a table cell.
    ///     </para>
    ///     <para>
    ///         The escapes add only backslashes, and a GitHub heading id drops every backslash, so the
    ///         id of an escaped heading is the id of its raw text. Apply the method exactly once, to
    ///         raw text: text that is already Markdown (a link or a code span) would have its syntax
    ///         escaped too, and text inside a code span must stay raw, because a backslash is literal
    ///         there.
    ///     </para>
    /// </remarks>
    /// <param name="text">The raw text. Must not be null; may be empty.</param>
    /// <returns>The inline Markdown that renders as <paramref name="text"/>; empty for empty input.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is null.</exception>
    public static string EscapeInline(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // Brackets depend on their partners, so they are paired before the copy
        var escapedBrackets = FindBracketsToEscape(text);

        // Copy each character, preceded by a backslash when it would be syntax
        var builder = new StringBuilder(text.Length + 8);
        for (var i = 0; i < text.Length; i++)
        {
            if (escapedBrackets.Contains(i) || NeedsEscape(text, i))
            {
                builder.Append('\\');
            }

            builder.Append(text[i]);
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Decides whether the character at <paramref name="index"/> needs a backslash to render
    ///     literally, applying the rules of <see cref="EscapeInline"/> other than the bracket rule.
    /// </summary>
    /// <param name="text">The raw text being escaped.</param>
    /// <param name="index">The position of the character to check, within <paramref name="text"/>.</param>
    /// <returns><see langword="true"/> when the character must be preceded by a backslash.</returns>
    /// <remarks>
    ///     Kept separate from the copy loop so each rule reads on its own line. Brackets are decided
    ///     by <see cref="FindBracketsToEscape"/>, because whether one needs a backslash depends on its
    ///     partner, not only on its neighbors. Pure and thread-safe.
    /// </remarks>
    private static bool NeedsEscape(string text, int index) =>
        text[index] switch
        {
            '\\' or '`' or '*' or '<' or '>' or '~' => true,
            '_' => !IsInWordUnderscoreRun(text, index),
            '&' => StartsCharacterReference(text, index),
            _ => false,
        };

    /// <summary>
    ///     Finds the positions of the <c>[</c> and <c>]</c> characters of <paramref name="text"/> that
    ///     need a backslash, so the brackets left unescaped can never form or break a link.
    /// </summary>
    /// <param name="text">The raw text being escaped.</param>
    /// <returns>
    ///     The positions to escape: every bracket without a partner, and both brackets of every pair
    ///     whose <c>]</c> is directly followed by <c>(</c>. Empty when the text has no such bracket.
    /// </returns>
    /// <remarks>
    ///     Brackets are paired as nested brackets with a stack: a <c>]</c> closes the latest open
    ///     <c>[</c>. A link's label may contain brackets only when they are balanced, and a pair whose
    ///     <c>]</c> is followed by <c>(</c> would itself be read as a link, so escaping exactly these
    ///     brackets keeps the text one piece of literal text wherever it is written, including inside
    ///     the label of a link the emitter writes around it. Pure and thread-safe.
    /// </remarks>
    private static HashSet<int> FindBracketsToEscape(string text)
    {
        var escaped = new HashSet<int>();
        var open = new Stack<int>();
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '[')
            {
                open.Push(i);
                continue;
            }

            if (text[i] != ']')
            {
                continue;
            }

            if (!open.TryPop(out var start))
            {
                // A closing bracket without an open partner
                escaped.Add(i);
            }
            else if (i + 1 < text.Length && text[i + 1] == '(')
            {
                // A pair that would read as a link: escape both of its brackets
                escaped.Add(start);
                escaped.Add(i);
            }
        }

        // Opening brackets left without a closing partner
        escaped.UnionWith(open);
        return escaped;
    }

    /// <summary>
    ///     Determines whether the run of <c>_</c> containing <paramref name="index"/> sits between two
    ///     letters or digits, where CommonMark never lets it open or close emphasis.
    /// </summary>
    /// <param name="text">The raw text being escaped.</param>
    /// <param name="index">The position of a <c>_</c> within <paramref name="text"/>.</param>
    /// <returns>
    ///     <see langword="true"/> when the characters directly before and after the whole run are both
    ///     letters or digits; <see langword="false"/> when the run touches either end of the text or
    ///     any other character.
    /// </returns>
    /// <remarks>
    ///     A <c>_</c> run can open emphasis only when it is not preceded by a letter or digit, and close
    ///     it only when it is not followed by one, so a run with a letter or digit on both sides is
    ///     inert. The whole run is checked, not just the neighbors of one <c>_</c>, because CommonMark
    ///     treats a run as one delimiter. Pure and thread-safe.
    /// </remarks>
    private static bool IsInWordUnderscoreRun(string text, int index)
    {
        // Find the ends of the run that contains this underscore
        var start = index;
        while (start > 0 && text[start - 1] == '_')
        {
            start--;
        }

        var end = index;
        while (end + 1 < text.Length && text[end + 1] == '_')
        {
            end++;
        }

        // The run is inert only with a letter or digit on both sides
        return start > 0 && char.IsLetterOrDigit(text[start - 1]) &&
               end + 1 < text.Length && char.IsLetterOrDigit(text[end + 1]);
    }

    /// <summary>
    ///     Determines whether the <c>&amp;</c> at <paramref name="index"/> starts a sequence that a
    ///     renderer would read as an entity or numeric character reference.
    /// </summary>
    /// <param name="text">The raw text being escaped.</param>
    /// <param name="index">The position of a <c>&amp;</c> within <paramref name="text"/>.</param>
    /// <returns>
    ///     <see langword="true"/> when <c>&amp;</c> is followed by a name of ASCII letters and digits
    ///     starting with a letter, by <c>#</c> and decimal digits, or by <c>#x</c> or <c>#X</c> and
    ///     hexadecimal digits, and then by <c>;</c>.
    /// </returns>
    /// <remarks>
    ///     Any reference-shaped sequence is escaped, whether or not the name is a known entity, which
    ///     is simpler and never wrong: the backslash only makes the <c>&amp;</c> literal. Pure and
    ///     thread-safe.
    /// </remarks>
    private static bool StartsCharacterReference(string text, int index)
    {
        var i = index + 1;
        Func<char, bool> isBodyCharacter = char.IsAsciiLetterOrDigit;
        if (i < text.Length && text[i] == '#')
        {
            // Numeric reference: decimal (&#35;) or hexadecimal (&#x23;)
            i++;
            var isHex = i < text.Length && text[i] is 'x' or 'X';
            i += isHex ? 1 : 0;
            isBodyCharacter = isHex ? char.IsAsciiHexDigit : char.IsAsciiDigit;
        }
        else if (i >= text.Length || !char.IsAsciiLetter(text[i]))
        {
            // A named reference must start with a letter
            return false;
        }

        // The body must be non-empty and end with a semicolon
        var bodyStart = i;
        while (i < text.Length && isBodyCharacter(text[i]))
        {
            i++;
        }

        return i > bodyStart && i < text.Length && text[i] == ';';
    }

    /// <summary>
    ///     Builds the GitHub-style base id of a heading: the leading and trailing spaces and tabs a
    ///     renderer strips from heading content removed, then lower-case, every character other than
    ///     letters, digits, spaces, hyphens, and underscores removed (including the backslashes of
    ///     Markdown escapes such as <c>\&lt;</c>), and spaces replaced by hyphens.
    /// </summary>
    /// <param name="heading">The heading text as written to the page (Markdown). Must not be null.</param>
    /// <returns>
    ///     The base id without the leading <c>#</c> and without any repeat number; empty when no
    ///     character is kept. Number repeats with <see cref="HeadingAnchorTable"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="heading"/> is null.</exception>
    /// <remarks>
    ///     <para>
    ///         Every emitter that links to its own headings, or writes an anchor carrying a heading's
    ///         id, needs the id GitHub will give that heading; one shared function keeps all of them in
    ///         agreement. Pandoc produces the same ids with its <c>gfm_auto_identifiers</c> extension.
    ///     </para>
    ///     <para>
    ///         The strip comes first because GitHub and pandoc build the id from the parsed heading
    ///         content, which never starts or ends with a space; replacing those spaces would add a
    ///         leading or trailing hyphen the rendered id does not have. Because every escape that
    ///         <see cref="EscapeInline"/> adds is a backslash, which is removed here, the id of an
    ///         escaped heading equals the id of its raw text. The id is computed from the Markdown
    ///         text, not from the rendered text, so a heading that contains a link or inline markup
    ///         other than backslash escapes is outside its contract. Pure and thread-safe.
    ///     </para>
    /// </remarks>
    public static string BuildHeadingAnchor(string heading)
    {
        ArgumentNullException.ThrowIfNull(heading);

        var content = TrimHeadingContent(heading);
        var builder = new StringBuilder(content.Length);
        foreach (var c in content.ToLowerInvariant())
        {
            if (c == ' ')
            {
                builder.Append('-');
            }
            else if (char.IsLetterOrDigit(c) || c is '-' or '_')
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Removes the leading and trailing spaces and tabs that a CommonMark renderer strips from
    ///     the content of an ATX heading.
    /// </summary>
    /// <param name="heading">The heading text as written. Must not be null.</param>
    /// <returns>The heading content as the renderer parses it; empty when the text is only spaces and tabs.</returns>
    /// <remarks>
    ///     Only spaces and tabs are removed, as CommonMark specifies; any other whitespace character
    ///     is kept as content. Shared with <see cref="CompactHeadingMarkdownWriter"/>, which writes the
    ///     stripped content as its entry text. Pure and thread-safe.
    /// </remarks>
    internal static string TrimHeadingContent(string heading) => heading.Trim(' ', '\t');
}
