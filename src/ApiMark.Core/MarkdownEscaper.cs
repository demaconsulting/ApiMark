using System.Text;

namespace ApiMark.Core;

/// <summary>
///     Makes code-derived text (names, signatures, types, identifiers) render literally in Markdown.
/// </summary>
/// <remarks>
///     <para>
///         Emitters write names such as the C++ <c>int* operator*(int* a, int* b)</c>,
///         <c>std::vector&lt;int&gt;</c>, the .NET <c>List&lt;T&gt;</c> and <c>__Reset__()</c>, or the VHDL
///         extended identifier <c>\my*name\</c> into headings, bold entries, link text, paragraphs, and
///         table cells. Written raw, the <c>*</c> starts emphasis, <c>&lt;int&gt;</c> is swallowed as an
///         HTML tag, and the backslash escapes the next character. <see cref="Escape"/> backslash-escapes
///         the characters that would change the rendering, and <see cref="CodeSpan"/> wraps code in a
///         code span whose fence cannot be closed by the code. Neither is for doc-comment text, which is
///         Markdown and is written as it is.
///     </para>
///     <para>
///         There are two bracket policies. <see cref="Escape"/> (C++ and VHDL) escapes every square
///         bracket. <see cref="EscapeCompact"/> (.NET, whose array and calling-convention brackets
///         appear in almost every signature) applies every other rule of <see cref="Escape"/> but
///         leaves the balanced brackets that cannot form a link unescaped, so <c>int[]</c> stays as it
///         is while the text still renders literally inside a link label.
///     </para>
///     <para>
///         Only ASCII punctuation is ever backslash-escaped, so the GitHub slug of escaped text equals
///         the slug of the raw text (see <see cref="PageAnchorAllocator.Slug"/>): escaping never changes
///         a heading id. The pipe <c>|</c> is never escaped: <see cref="FileMarkdownWriter"/> escapes the
///         pipes of table cells itself, and outside a table a pipe is literal, so escaping it here would
///         write <c>\\|</c> into a cell. All members are pure and thread-safe.
///     </para>
/// </remarks>
public static class MarkdownEscaper
{
    /// <summary>
    ///     Returns <paramref name="text"/> escaped so that it renders literally in a heading, paragraph,
    ///     bold entry, link text, or table cell written through <see cref="IMarkdownWriter.WriteTable"/>.
    /// </summary>
    /// <remarks>
    ///     <list type="bullet">
    ///         <item>
    ///             Every <c>\</c>, <c>`</c>, <c>*</c>, <c>[</c>, <c>]</c>, <c>&lt;</c>, <c>&gt;</c>,
    ///             <c>~</c>, and <c>$</c> gets a backslash (the <c>$</c> because GitHub renders math).
    ///         </item>
    ///         <item>
    ///             <c>&amp;</c> gets a backslash only before an ASCII letter or <c>#</c>, where it could
    ///             start a character reference, so <c>const T &amp;</c> and <c>operator&amp;&amp;</c> stay
    ///             readable.
    ///         </item>
    ///         <item>
    ///             A run of <c>_</c> gets backslashes unless both neighbors of the run are letters or
    ///             digits: an in-word <c>_</c> can neither open nor close emphasis, so
    ///             <c>set_value</c> and <c>std_logic_vector</c> stay unchanged, while <c>_M_impl</c>
    ///             and <c>__init__</c> are escaped at their edges.
    ///         </item>
    ///         <item>The pipe <c>|</c> is left for the table writer, which escapes it in cells.</item>
    ///         <item>
    ///             A trailing run of <c>#</c> (followed only by spaces or tabs) that starts the text or
    ///             follows a space or tab gets a backslash before its first <c>#</c>, because a heading
    ///             would strip it as its closing sequence: <c>a #</c> becomes <c>a \#</c>. Every other
    ///             <c>#</c> is written as it is.
    ///         </item>
    ///         <item>
    ///             Every whitespace run that contains a carriage return or line feed becomes one space,
    ///             because headings and table cells are single lines.
    ///         </item>
    ///     </list>
    /// </remarks>
    /// <param name="text">Code-derived text. Must not be null; may be empty.</param>
    /// <returns>The escaped text, on one line.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is null.</exception>
    public static string Escape(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // Work on one line first, so the neighbor checks below see the text as it renders; every
        // square bracket is escaped
        return EscapeLine(JoinLines(text), bracketsToEscape: null);
    }

    /// <summary>
    ///     Returns <paramref name="text"/> escaped exactly as <see cref="Escape"/> escapes it, except that
    ///     square brackets that can neither form nor break a link are left unescaped, so names such as
    ///     <c>int[]</c>, <c>int[,]</c>, and <c>unmanaged[Cdecl]</c> stay compact.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         .NET names and rendered default values contain array and calling-convention brackets in
    ///         almost every signature; escaping each one would roughly double the brackets an AI reader
    ///         has to skip. The brackets are paired as nested brackets (a <c>]</c> closes the latest open
    ///         <c>[</c>), and a bracket gets a backslash when it has no partner (<c>"["</c>, <c>"]"</c>),
    ///         and both brackets of a pair get one when <c>(</c> directly follows the <c>]</c>
    ///         (<c>"[a](b)"</c>), which is the only way an inline link or image can form, since ApiMark
    ///         writes no link reference definitions. The brackets left unescaped are therefore balanced
    ///         and never followed by <c>(</c>, so the text stays intact as the label of a link the
    ///         emitter writes around it (<c>[Foo(string s = "]")](Foo.md)</c>).
    ///     </para>
    ///     <para>
    ///         Every other rule of <see cref="Escape"/> applies unchanged: backslash, backtick, asterisk,
    ///         angle brackets, tilde, and dollar sign; an ampersand before an ASCII letter or <c>#</c>;
    ///         underscore runs that are not in-word; the first <c>#</c> of a trailing closing run; and
    ///         line breaks joined to one space. Only backslashes are added, so the GitHub slug of the
    ///         result equals the slug of the raw text. Pure and thread-safe.
    ///     </para>
    /// </remarks>
    /// <param name="text">Code-derived text. Must not be null; may be empty.</param>
    /// <returns>The escaped text, on one line.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is null.</exception>
    public static string EscapeCompact(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // Brackets depend on their partners, so they are paired on the joined line before the copy
        var line = JoinLines(text);
        return EscapeLine(line, FindBracketsToEscape(line));
    }

    /// <summary>
    ///     Escapes text that is already on one line, applying the rules shared by <see cref="Escape"/>
    ///     and <see cref="EscapeCompact"/>.
    /// </summary>
    /// <param name="line">The text to escape, with its line breaks already joined. Not null.</param>
    /// <param name="bracketsToEscape">
    ///     The positions of the square brackets to escape, or <see langword="null"/> to escape every
    ///     square bracket.
    /// </param>
    /// <returns>The escaped text.</returns>
    /// <remarks>
    ///     One copy loop serves both public methods, so the two differ only in their bracket policy and
    ///     can never drift apart on any other character. Pure and thread-safe.
    /// </remarks>
    private static string EscapeLine(string line, HashSet<int>? bracketsToEscape)
    {
        var closingStart = FindClosingSequenceStart(line);
        var builder = new StringBuilder(line.Length + 8);
        var i = 0;
        while (i < line.Length)
        {
            var c = line[i];
            switch (c)
            {
                case '\\' or '`' or '*' or '<' or '>' or '~' or '$':
                case '[' or ']' when bracketsToEscape == null || bracketsToEscape.Contains(i):
                case '#' when i == closingStart:
                    // Characters that start or end Markdown constructs anywhere in a line, the square
                    // brackets the bracket policy selects, and the first # of a trailing run that a
                    // heading would strip as its closing sequence
                    builder.Append('\\').Append(c);
                    i++;
                    break;

                case '&':
                    // Only an ampersand followed by a letter or # can start a character reference
                    if (i + 1 < line.Length && (char.IsAsciiLetter(line[i + 1]) || line[i + 1] == '#'))
                    {
                        builder.Append('\\');
                    }

                    builder.Append(c);
                    i++;
                    break;

                case '_':
                    // Escape a whole run of underscores unless it is in-word
                    i = AppendUnderscoreRun(line, i, builder);
                    break;

                default:
                    builder.Append(c);
                    i++;
                    break;
            }
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Returns <paramref name="code"/> as an inline code span that renders the code literally.
    /// </summary>
    /// <remarks>
    ///     Backslashes are literal inside a code span, so nothing is backslash-escaped. The fence is
    ///     one backtick longer than the longest run of backticks in the code, so the code cannot close
    ///     it. One space of padding goes on each side when the code starts or ends with a backtick
    ///     (which would otherwise join the fence) or when it starts and ends with a space and is not
    ///     all spaces (a renderer strips one space from each side of such content). Every whitespace
    ///     run that contains a carriage return or line feed becomes one space. The pipe is left for
    ///     the table writer: in a table cell GitHub renders <c>\|</c> inside a code span as <c>|</c>.
    /// </remarks>
    /// <param name="code">The code to show. Must not be null; may be empty.</param>
    /// <returns>The code span, or an empty string when <paramref name="code"/> is empty.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="code"/> is null.</exception>
    public static string CodeSpan(string code)
    {
        ArgumentNullException.ThrowIfNull(code);

        // An empty code span would render as literal backticks, so empty code writes nothing
        var line = JoinLines(code);
        if (line.Length == 0)
        {
            return string.Empty;
        }

        // Choose a fence longer than every backtick run in the code
        var fence = new string('`', LongestBacktickRun(line) + 1);

        // Pad when the code would join the fence or lose a space to the renderer's stripping
        var allSpaces = line.AsSpan().TrimStart(' ').IsEmpty;
        var pad = line[0] == '`' || line[^1] == '`' || (line[0] == ' ' && line[^1] == ' ' && !allSpaces);
        return pad ? $"{fence} {line} {fence}" : $"{fence}{line}{fence}";
    }

    /// <summary>
    ///     Replaces every whitespace run that contains a carriage return or line feed with one space.
    /// </summary>
    /// <param name="text">The text to join. Not null.</param>
    /// <returns>The text on one line; unchanged when it has no line break.</returns>
    /// <remarks>Whitespace runs without a line break are kept as they are. Pure and thread-safe.</remarks>
    private static string JoinLines(string text)
    {
        // Most names have no line break, so they are returned without copying
        if (text.AsSpan().IndexOfAny('\r', '\n') < 0)
        {
            return text;
        }

        var builder = new StringBuilder(text.Length);
        var i = 0;
        while (i < text.Length)
        {
            if (!char.IsWhiteSpace(text[i]))
            {
                builder.Append(text[i]);
                i++;
                continue;
            }

            // Measure the whole whitespace run and note whether it breaks the line
            var start = i;
            var breaksLine = false;
            while (i < text.Length && char.IsWhiteSpace(text[i]))
            {
                breaksLine |= text[i] is '\r' or '\n';
                i++;
            }

            if (breaksLine)
            {
                builder.Append(' ');
            }
            else
            {
                builder.Append(text, start, i - start);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Finds the positions of the <c>[</c> and <c>]</c> characters of <paramref name="line"/> that
    ///     <see cref="EscapeCompact"/> escapes, so the brackets left unescaped can never form or break a
    ///     link.
    /// </summary>
    /// <param name="line">The text being escaped, on one line. Not null.</param>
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
    private static HashSet<int> FindBracketsToEscape(string line)
    {
        var escaped = new HashSet<int>();
        var open = new Stack<int>();
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '[')
            {
                open.Push(i);
                continue;
            }

            if (line[i] != ']')
            {
                continue;
            }

            if (!open.TryPop(out var start))
            {
                // A closing bracket without an open partner
                escaped.Add(i);
            }
            else if (i + 1 < line.Length && line[i + 1] == '(')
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
    ///     Returns the index of the first <c>#</c> of a trailing run of <c>#</c> characters that an ATX
    ///     heading would take as its optional closing sequence, or -1 when there is none.
    /// </summary>
    /// <param name="line">The text being escaped, on one line. Not null.</param>
    /// <returns>The index of the first <c>#</c> of the run, or -1.</returns>
    /// <remarks>
    ///     By the CommonMark rules a heading's closing sequence is a run of <c>#</c> that is followed
    ///     only by spaces or tabs and preceded by a space or tab; the text is written after the
    ///     heading's opening <c>#</c> run and a space, so a run at the start of the text counts too.
    ///     Pure and thread-safe.
    /// </remarks>
    private static int FindClosingSequenceStart(string line)
    {
        // Skip trailing spaces and tabs, which may follow a closing sequence
        var end = line.Length;
        while (end > 0 && line[end - 1] is ' ' or '\t')
        {
            end--;
        }

        // Measure the run of # that ends there
        var start = end;
        while (start > 0 && line[start - 1] == '#')
        {
            start--;
        }

        // A run that is empty, or that follows anything but a space or tab, is heading text
        if (start == end || (start > 0 && line[start - 1] is not (' ' or '\t')))
        {
            return -1;
        }

        return start;
    }

    /// <summary>
    ///     Appends the run of underscores that starts at <paramref name="start"/>, escaping each one
    ///     unless the run is in-word.
    /// </summary>
    /// <param name="line">The text being escaped, on one line.</param>
    /// <param name="start">Index of the first underscore of the run.</param>
    /// <param name="builder">The builder to append to.</param>
    /// <returns>The index just past the run.</returns>
    /// <remarks>
    ///     A run between two letters or digits is both left- and right-flanking and is neither
    ///     preceded nor followed by punctuation, so by the CommonMark rules it can neither open nor
    ///     close emphasis and stays as written.
    /// </remarks>
    private static int AppendUnderscoreRun(string line, int start, StringBuilder builder)
    {
        var end = start;
        while (end < line.Length && line[end] == '_')
        {
            end++;
        }

        var inWord = start > 0 && end < line.Length &&
                        char.IsLetterOrDigit(line[start - 1]) && char.IsLetterOrDigit(line[end]);
        for (var i = start; i < end; i++)
        {
            if (!inWord)
            {
                builder.Append('\\');
            }

            builder.Append('_');
        }

        return end;
    }

    /// <summary>Returns the length of the longest run of backticks in <paramref name="text"/>.</summary>
    /// <param name="text">The text to scan. Not null.</param>
    /// <returns>The longest run length; 0 when the text has no backtick.</returns>
    private static int LongestBacktickRun(string text)
    {
        var longest = 0;
        var current = 0;
        foreach (var c in text)
        {
            current = c == '`' ? current + 1 : 0;
            longest = Math.Max(longest, current);
        }

        return longest;
    }
}
