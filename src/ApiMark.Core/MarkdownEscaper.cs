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
///         Markdown and is written as Markdown.
///     </para>
///     <para>
///         Doc-comment text gets <see cref="EscapeHeadingSyntax"/> instead: it keeps the text Markdown
///         (emphasis, lists, links, and code stay as written) but turns every line that would render
///         as a heading into paragraph text. The emitters number heading ids per page from the
///         headings they write (see <see cref="PageAnchorAllocator"/>); a heading inside doc prose
///         would take an id the allocator never saw and could shift the ids of the headings after it.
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
    ///     Returns the Markdown prose <paramref name="markdown"/> with a backslash added to every line
    ///     that would otherwise render as a heading, so it renders as paragraph text and every other
    ///     Markdown construct stays as written.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Doc comments are Markdown, but a heading inside them takes a heading id on the page the
    ///         emitter writes, an id that the emitter's anchor allocator (see
    ///         <see cref="PageAnchorAllocator"/>) never registered: links computed before the page is
    ///         written could land on the wrong section, and the page outline would gain sections the
    ///         emitter did not write. Escaping the heading syntax keeps every id unique by
    ///         construction, and the words are kept.
    ///     </para>
    ///     <para>
    ///         Lines are scanned in order, outside fenced code blocks (a run of at least three
    ///         <c>`</c> or <c>~</c> after at most three spaces, closed by a run of the same character
    ///         at least as long; an unclosed fence runs to the end), which are copied unchanged.
    ///         A fence may also open inside a list item: right after the item's list markers
    ///         (<c>- ```</c>, <c>1. ~~~</c>), or on a later line indented at most three columns past
    ///         the content column of the innermost open list item (the column of the text after its
    ///         marker), even when that puts it four or more columns from the margin. Such a fence
    ///         closes at a closing run at most three columns past that content column, or at the
    ///         first non-blank line indented less than the content column, which ends the list item
    ///         and is scanned as usual. A line indented less than an open item's content column
    ///         closes that item. Fences inside block quotes (<c>&gt; ```</c>) are not recognized, so
    ///         heading syntax on their lines is escaped like quoted text. Outside fences:
    ///     </para>
    ///     <list type="bullet">
    ///         <item>
    ///             An ATX heading line gets a backslash before its first <c>#</c>: after at most three
    ///             spaces and any block-quote (<c>&gt;</c>) and list-item (<c>-</c>, <c>+</c>,
    ///             <c>*</c>, <c>1.</c>, <c>1)</c>) markers, a run of one to six <c>#</c> followed by a
    ///             space, a tab, or the end of the line. <c># Usage</c> becomes <c>\# Usage</c> and
    ///             <c>- ## Step</c> becomes <c>- \## Step</c>; <c>#1</c>, <c>#region</c>, and
    ///             <c>#######</c> are not headings and stay unchanged.
    ///         </item>
    ///         <item>
    ///             A setext underline gets a backslash before its first character: a line of only
    ///             <c>=</c> or only <c>-</c> characters (after at most three spaces and any
    ///             block-quote markers, followed only by spaces or tabs) directly under a line of
    ///             paragraph text, which it would turn into a heading. <c>Title</c> over <c>---</c>
    ///             becomes <c>Title</c> over <c>\---</c>. Every non-blank line that is not a fence, a
    ///             thematic break, or indented code counts as paragraph text, including an escaped
    ///             heading or underline and a list-item or block-quote line; so a <c>---</c> directly
    ///             under a list item, which would have been a thematic break, also shows as text. A
    ///             <c>---</c> after a blank line stays a thematic break.
    ///         </item>
    ///         <item>
    ///             A line indented by four or more columns can be neither (it is indented code or
    ///             paragraph continuation) and stays unchanged, as do raw HTML heading tags such as
    ///             <c>&lt;h2&gt;</c>: a caller that must keep them from rendering escapes <c>&lt;</c>
    ///             in its text (doc text in XML has its angle brackets XML-escaped).
    ///         </item>
    ///     </list>
    ///     <para>
    ///         Only backslashes are added, each before an ASCII punctuation character, so the text
    ///         renders with the same characters. Line endings (<c>\n</c>, <c>\r\n</c>, <c>\r</c>) are
    ///         kept. Applying the method twice gives the same result as applying it once. Pure and
    ///         thread-safe.
    ///     </para>
    /// </remarks>
    /// <param name="markdown">Markdown prose, on one or more lines. Must not be null; may be empty.</param>
    /// <returns>
    ///     The prose with its heading syntax escaped; the same instance when no line needs a backslash.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="markdown"/> is null.</exception>
    public static string EscapeHeadingSyntax(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);

        // Prose without a number sign, equals sign, or hyphen cannot hold heading syntax
        if (markdown.AsSpan().IndexOfAny('#', '=', '-') < 0)
        {
            return markdown;
        }

        StringBuilder? builder = null;
        var state = new HeadingScanState();
        var position = 0;
        while (position < markdown.Length)
        {
            // Split off the next line and its line ending
            var end = markdown.AsSpan(position).IndexOfAny('\r', '\n');
            end = end < 0 ? markdown.Length : position + end;
            var next = end;
            if (next < markdown.Length)
            {
                next += markdown[next] == '\r' && next + 1 < markdown.Length && markdown[next + 1] == '\n' ? 2 : 1;
            }

            var insertAt = ScanHeadingLine(state, markdown.AsSpan(position, end - position));
            if (insertAt >= 0)
            {
                builder ??= new StringBuilder(markdown.Length + 8).Append(markdown, 0, position);
                builder.Append(markdown, position, insertAt).Append('\\');
                builder.Append(markdown, position + insertAt, next - position - insertAt);
            }
            else
            {
                builder?.Append(markdown, position, next - position);
            }

            position = next;
        }

        return builder?.ToString() ?? markdown;
    }

    /// <summary>
    ///     Finds every line of a Markdown document that has heading syntax, and tells the headings of
    ///     the document's own outline apart from the heading syntax inside block quotes and list items.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This is the scanner of <see cref="EscapeHeadingSyntax"/>, run over a whole document that
    ///         is embedded in a page (see <see cref="MarkdownFragment"/>), so the two agree on what is
    ///         heading syntax: lines in fenced code blocks (also fences in list items) and indented
    ///         code are never headings. On top of that scan:
    ///     </para>
    ///     <list type="bullet">
    ///         <item>
    ///             An ATX heading with nothing before its <c>#</c> run but at most three spaces, outside
    ///             any list item, is <see cref="HeadingSyntaxKind.Atx"/>. A setext underline under a
    ///             paragraph that is outside block quotes and list items on all of its lines, with
    ///             nothing before the underline but at most three spaces, is
    ///             <see cref="HeadingSyntaxKind.SetextUnderline"/>. Both end the paragraph, so a
    ///             <c>---</c> right after such a heading is a thematic break.
    ///         </item>
    ///         <item>
    ///             All other heading syntax (in block quotes, in list items, or an underline under a
    ///             quoted or listed paragraph) is <see cref="HeadingSyntaxKind.Nested"/>, at the index
    ///             <see cref="EscapeHeadingSyntax"/> puts its backslash.
    ///         </item>
    ///         <item>
    ///             A raw HTML block outside list items, by the CommonMark start and end conditions (a
    ///             comment, processing instruction, declaration, or CDATA section; a <c>pre</c>,
    ///             <c>script</c>, <c>style</c>, or <c>textarea</c> element; a block-level tag; or a lone
    ///             tag that starts a block), is skipped: its lines are raw HTML, whatever they contain.
    ///             <see cref="EscapeHeadingSyntax"/> does not do this, because doc comments hold no
    ///             HTML blocks.
    ///         </item>
    ///     </list>
    ///     <para>Pure and thread-safe: each call has its own scan state.</para>
    /// </remarks>
    /// <param name="lines">The lines of the document, without line endings. Must not be null.</param>
    /// <returns>The lines with heading syntax, in line order.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="lines"/> is null.</exception>
    internal static List<HeadingSyntaxLine> FindHeadingSyntax(IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var found = new List<HeadingSyntaxLine>();
        var state = new HeadingScanState();
        var paragraphStart = -1;
        var paragraphTopLevel = false;
        string? htmlEnd = null;
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index].AsSpan();

            // Inside a raw HTML block every line is HTML until the block's end condition
            if (htmlEnd != null)
            {
                if (IsHtmlBlockEnd(line, htmlEnd))
                {
                    htmlEnd = null;
                }

                continue;
            }

            // A raw HTML block may start at the top level, outside fences and list items
            if (TryStartTopLevelHtmlBlock(state, line, out var end))
            {
                htmlEnd = IsHtmlBlockEnd(line, end) && end.Length > 0 ? null : end;
                state.InParagraph = false;
                paragraphStart = -1;
                continue;
            }

            // Scan the line as EscapeHeadingSyntax does, then decide whether its heading syntax is
            // part of the document's own outline
            var wasInParagraph = state.InParagraph;
            var insertAt = ScanHeadingLine(state, line);
            var inContainer = state.ListColumns is { Count: > 0 } || line[CountBlanks(line)..].StartsWith('>');
            if (insertAt >= 0)
            {
                var unprefixed = !inContainer && insertAt == CountBlanks(line);
                if (line[insertAt] == '#' && unprefixed)
                {
                    // A top-level ATX heading; the next line starts a new block
                    found.Add(new HeadingSyntaxLine(index, HeadingSyntaxKind.Atx, insertAt, CountRun(line[insertAt..], '#'), -1));
                    state.InParagraph = false;
                    paragraphStart = -1;
                    continue;
                }

                if (line[insertAt] != '#' && unprefixed && paragraphTopLevel && paragraphStart >= 0)
                {
                    // A top-level setext underline under a top-level paragraph, which becomes the heading
                    var level = line[insertAt] == '=' ? 1 : 2;
                    found.Add(new HeadingSyntaxLine(index, HeadingSyntaxKind.SetextUnderline, insertAt, level, paragraphStart));
                    state.InParagraph = false;
                    paragraphStart = -1;
                    continue;
                }

                found.Add(new HeadingSyntaxLine(index, HeadingSyntaxKind.Nested, insertAt, 0, -1));
            }

            // Track the paragraph that a later underline would raise: where it starts, and whether
            // every line of it so far is outside block quotes and list items
            if (!state.InParagraph)
            {
                paragraphStart = -1;
            }
            else if (!wasInParagraph || paragraphStart < 0)
            {
                paragraphStart = index;
                paragraphTopLevel = !inContainer;
            }
            else if (inContainer)
            {
                paragraphTopLevel = false;
            }
        }

        return found;
    }

    /// <summary>
    ///     Determines whether <paramref name="line"/> starts a raw HTML block at the top level of a
    ///     document scanned by <see cref="FindHeadingSyntax"/>, and returns the block's end condition.
    /// </summary>
    /// <param name="state">The block context; list items the line is not inside are closed.</param>
    /// <param name="line">The line to test.</param>
    /// <param name="end">
    ///     The text whose occurrence on a line ends the block (<c>--&gt;</c>, <c>?&gt;</c>,
    ///     <c>&gt;</c>, <c>]]&gt;</c>, or a closing tag such as <c>&lt;/pre&gt;</c>), or an empty
    ///     string when a blank line ends it.
    /// </param>
    /// <returns><see langword="true"/> when the line starts an HTML block.</returns>
    /// <remarks>
    ///     Follows the seven CommonMark start conditions. A lone open or closing tag of any other name
    ///     (condition 7) cannot interrupt a paragraph; the others can.
    /// </remarks>
    private static bool TryStartTopLevelHtmlBlock(HeadingScanState state, ReadOnlySpan<char> line, out string end)
    {
        end = string.Empty;
        if (state.FenceCharacter != '\0' || line.IsWhiteSpace())
        {
            return false;
        }

        var indent = IndentColumns(line);
        if (indent >= 4 || CloseListItems(state, indent) != 0)
        {
            return false;
        }

        var rest = line[CountBlanks(line)..];
        if (rest.Length < 2 || rest[0] != '<')
        {
            return false;
        }

        // Conditions 2 to 5: comment, processing instruction, CDATA section, declaration
        if (rest.StartsWith("<!--"))
        {
            end = "-->";
            return true;
        }

        if (rest.StartsWith("<?"))
        {
            end = "?>";
            return true;
        }

        if (rest.StartsWith("<![CDATA["))
        {
            end = "]]>";
            return true;
        }

        if (rest[1] == '!' && rest.Length > 2 && char.IsAsciiLetter(rest[2]))
        {
            end = ">";
            return true;
        }

        // Conditions 1, 6, and 7 start with a tag name
        var closing = rest[1] == '/';
        var nameStart = closing ? 2 : 1;
        var nameEnd = nameStart;
        while (nameEnd < rest.Length && (char.IsAsciiLetterOrDigit(rest[nameEnd]) || rest[nameEnd] == '-'))
        {
            nameEnd++;
        }

        if (nameEnd == nameStart || !char.IsAsciiLetter(rest[nameStart]))
        {
            return false;
        }

        var name = rest[nameStart..nameEnd].ToString().ToLowerInvariant();
        var after = rest[nameEnd..];
        if (!closing && RawHtmlElements.Contains(name) && (after.IsEmpty || after[0] is ' ' or '\t' or '>'))
        {
            end = $"</{name}>";
            return true;
        }

        if (BlockHtmlElements.Contains(name) && (after.IsEmpty || after[0] is ' ' or '\t' or '>' || after.StartsWith("/>")))
        {
            return true;
        }

        // Condition 7: a lone complete tag on the line, which cannot interrupt a paragraph
        var trimmed = after.TrimEnd(" \t");
        return !state.InParagraph && trimmed.EndsWith('>') && trimmed.IndexOf('>') == trimmed.Length - 1 &&
               (trimmed.Length == 1 || trimmed[0] is ' ' or '\t' or '/' or '>');
    }

    /// <summary>Determines whether <paramref name="line"/> ends the HTML block whose end condition is <paramref name="end"/>.</summary>
    /// <param name="line">A line of the HTML block.</param>
    /// <param name="end">The end condition from <see cref="TryStartTopLevelHtmlBlock"/>.</param>
    /// <returns><see langword="true"/> when the block ends with this line, or before it for a blank line.</returns>
    private static bool IsHtmlBlockEnd(ReadOnlySpan<char> line, string end) =>
        end.Length == 0 ? line.IsWhiteSpace() : line.Contains(end, StringComparison.OrdinalIgnoreCase);

    /// <summary>The elements whose HTML block ends at their closing tag (CommonMark condition 1).</summary>
    private static readonly HashSet<string> RawHtmlElements = new(StringComparer.Ordinal)
    {
        "pre", "script", "style", "textarea",
    };

    /// <summary>The block-level elements whose HTML block ends at a blank line (CommonMark condition 6).</summary>
    private static readonly HashSet<string> BlockHtmlElements = new(StringComparer.Ordinal)
    {
        "address", "article", "aside", "base", "basefont", "blockquote", "body", "caption", "center", "col",
        "colgroup", "dd", "details", "dialog", "dir", "div", "dl", "dt", "fieldset", "figcaption", "figure",
        "footer", "form", "frame", "frameset", "h1", "h2", "h3", "h4", "h5", "h6", "head", "header", "hr",
        "html", "iframe", "legend", "li", "link", "main", "menu", "menuitem", "nav", "noframes", "ol",
        "optgroup", "option", "p", "param", "search", "section", "summary", "table", "tbody", "td", "tfoot",
        "th", "thead", "title", "tr", "track", "ul",
    };

    /// <summary>
    ///     Scans the next line of the text <see cref="EscapeHeadingSyntax"/> escapes and returns the
    ///     index to insert a backslash at, or -1 when the line needs none.
    /// </summary>
    /// <param name="state">The block context left by the previous lines; updated for this line.</param>
    /// <param name="line">The line, without its line ending.</param>
    /// <returns>The index of the first <c>#</c>, <c>=</c>, or <c>-</c> to escape, or -1.</returns>
    private static int ScanHeadingLine(HeadingScanState state, ReadOnlySpan<char> line)
    {
        if (state.FenceCharacter != '\0')
        {
            if (state.FenceContentColumn == 0 || line.IsWhiteSpace() || IndentColumns(line) >= state.FenceContentColumn)
            {
                // Inside a fenced code block every line is code; only the closing fence ends it
                if (IsClosingFence(line, state.FenceCharacter, state.FenceLength, state.FenceContentColumn))
                {
                    state.FenceCharacter = '\0';
                }

                state.InParagraph = false;
                return -1;
            }

            // A line indented less than the list item's content ends the item, and the fence in it
            state.FenceCharacter = '\0';
        }

        if (line.IsWhiteSpace())
        {
            // A blank line ends the paragraph, so a following underline is a thematic break
            state.InParagraph = false;
            return -1;
        }

        // Indented code, or a continuation line of the paragraph, in the innermost list item or at
        // the top level: never a fence or a heading
        var indent = IndentColumns(line);
        var contentColumn = CloseListItems(state, indent);
        if (indent - contentColumn >= 4)
        {
            return -1;
        }

        if (TryOpenFenceInListItem(state, line, indent, contentColumn))
        {
            state.InParagraph = false;
            return -1;
        }

        if (indent >= 4)
        {
            // A line of a list item, four or more columns from the margin: never a heading
            return -1;
        }

        // An underline only matters under paragraph text; an ATX heading needs no context.
        // Either way the escaped line is paragraph text, which a next underline would raise.
        var insertAt = state.InParagraph ? FindSetextUnderline(line) : -1;
        if (insertAt < 0)
        {
            insertAt = FindAtxHeading(line);
        }

        state.InParagraph = insertAt >= 0 || !IsThematicBreak(line);
        return insertAt;
    }

    /// <summary>
    ///     Closes the open list items whose content column is past <paramref name="indent"/>, and
    ///     returns the content column of the innermost item still open.
    /// </summary>
    /// <param name="state">The block context holding the open list items.</param>
    /// <param name="indent">The indentation of a non-blank line, in columns.</param>
    /// <returns>The content column of the innermost open list item; 0 when none is open.</returns>
    private static int CloseListItems(HeadingScanState state, int indent)
    {
        var columns = state.ListColumns;
        if (columns == null)
        {
            return 0;
        }

        while (columns.Count > 0 && indent < columns[^1])
        {
            columns.RemoveAt(columns.Count - 1);
        }

        return columns.Count > 0 ? columns[^1] : 0;
    }

    /// <summary>
    ///     Records the list items <paramref name="line"/> opens and opens the fenced code block that
    ///     starts the line or the content of its innermost new list item, if any.
    /// </summary>
    /// <param name="state">The block context; receives the new list items and the open fence.</param>
    /// <param name="line">A non-blank line outside a fence, at most three columns past <paramref name="contentColumn"/>.</param>
    /// <param name="indent">The indentation of <paramref name="line"/>, in columns.</param>
    /// <param name="contentColumn">The content column of the innermost open list item; 0 when none is open.</param>
    /// <returns><see langword="true"/> when the line opens a fence.</returns>
    /// <remarks>
    ///     Each list marker (see <see cref="FindListMarkerEnd"/>) opens an item whose content
    ///     column is the column of the first character after the marker and its spaces; an empty
    ///     item, or one whose text is indented five or more columns past the marker (indented code),
    ///     has its content column one past the marker and cannot start with a fence. A thematic
    ///     break (<c>- - -</c>) and a setext underline under paragraph text open no list item.
    /// </remarks>
    private static bool TryOpenFenceInListItem(HeadingScanState state, ReadOnlySpan<char> line, int indent, int contentColumn)
    {
        var position = CountBlanks(line);
        var column = indent;
        var opensListItems = !IsThematicBreak(line) && !(state.InParagraph && indent < 4 && FindSetextUnderline(line) >= 0);
        while (opensListItems && position < line.Length)
        {
            var markerEnd = FindListMarkerEnd(line, position);
            if (markerEnd < 0)
            {
                break;
            }

            var markerEndColumn = column + (markerEnd - position);
            var blanks = CountBlanks(line[markerEnd..]);
            var textColumn = ColumnAfterBlanks(line[markerEnd..], markerEndColumn);
            state.ListColumns ??= [];
            if (markerEnd + blanks == line.Length || textColumn - markerEndColumn >= 5)
            {
                // An empty item, or one starting with indented code: no fence can start it
                state.ListColumns.Add(markerEndColumn + 1);
                return false;
            }

            state.ListColumns.Add(textColumn);
            contentColumn = textColumn;
            column = textColumn;
            position = markerEnd + blanks;
        }

        if (!TryOpenFence(line[position..], out var fenceCharacter, out var fenceLength))
        {
            return false;
        }

        state.FenceCharacter = fenceCharacter;
        state.FenceLength = fenceLength;
        state.FenceContentColumn = contentColumn;
        return true;
    }

    /// <summary>
    ///     The block context of the lines <see cref="EscapeHeadingSyntax"/> has scanned so far — the
    ///     open fenced code block, whether the previous line is paragraph text, and the content columns
    ///     of the open list items.
    /// </summary>
    /// <remarks>
    ///     Each call of <see cref="EscapeHeadingSyntax"/> or <see cref="FindHeadingSyntax"/> creates its
    ///     own instance, so both methods stay thread-safe.
    /// </remarks>
    private sealed class HeadingScanState
    {
        /// <summary>Gets or sets the open fence's character, or <c>\0</c> outside a fenced code block.</summary>
        public char FenceCharacter { get; set; }

        /// <summary>Gets or sets the open fence's length.</summary>
        public int FenceLength { get; set; }

        /// <summary>Gets or sets the content column of the list item holding the open fence; 0 outside list items.</summary>
        public int FenceContentColumn { get; set; }

        /// <summary>Gets or sets whether the previous line is paragraph text, which an underline would raise to a heading.</summary>
        public bool InParagraph { get; set; }

        /// <summary>Gets or sets the content columns of the open list items, outermost first; null until a list item is seen.</summary>
        public List<int>? ListColumns { get; set; }
    }

    /// <summary>The kinds of heading syntax <see cref="FindHeadingSyntax"/> reports.</summary>
    internal enum HeadingSyntaxKind
    {
        /// <summary>Heading syntax inside a block quote or list item, which renders as text once escaped.</summary>
        Nested,

        /// <summary>A top-level ATX heading line.</summary>
        Atx,

        /// <summary>The underline of a top-level setext heading.</summary>
        SetextUnderline,
    }

    /// <summary>One line with heading syntax, found by <see cref="FindHeadingSyntax"/>.</summary>
    /// <param name="LineIndex">The index of the line in the scanned lines.</param>
    /// <param name="Kind">What the heading syntax is.</param>
    /// <param name="Index">
    ///     The index in the line of the first <c>#</c>, <c>=</c>, or <c>-</c> of the syntax; for
    ///     <see cref="HeadingSyntaxKind.Nested"/>, where a backslash makes the line text.
    /// </param>
    /// <param name="Level">
    ///     The heading level: the length of the <c>#</c> run of an ATX heading, 1 for a <c>=</c> and 2
    ///     for a <c>-</c> underline; 0 for <see cref="HeadingSyntaxKind.Nested"/>.
    /// </param>
    /// <param name="ParagraphStart">
    ///     For <see cref="HeadingSyntaxKind.SetextUnderline"/>, the index of the first line of the
    ///     paragraph that is the heading's text (the paragraph runs up to the underline); otherwise -1.
    /// </param>
    internal readonly record struct HeadingSyntaxLine(int LineIndex, HeadingSyntaxKind Kind, int Index, int Level, int ParagraphStart);

    /// <summary>
    ///     Returns the indentation of <paramref name="line"/> in columns, with tab stops every four
    ///     columns.
    /// </summary>
    /// <param name="line">The line to measure.</param>
    /// <returns>The number of columns before the first character that is not a space or tab.</returns>
    /// <remarks>Four or more columns make the line indented code or a continuation line.</remarks>
    private static int IndentColumns(ReadOnlySpan<char> line) => ColumnAfterBlanks(line, 0);

    /// <summary>
    ///     Returns the column reached after the leading spaces and tabs of <paramref name="text"/>, which
    ///     starts at <paramref name="column"/>, with tab stops every four columns.
    /// </summary>
    /// <param name="text">The text to measure.</param>
    /// <param name="column">The column of the first character of <paramref name="text"/>.</param>
    /// <returns>The column of the first character that is not a space or tab.</returns>
    private static int ColumnAfterBlanks(ReadOnlySpan<char> text, int column)
    {
        foreach (var c in text)
        {
            if (c == ' ')
            {
                column++;
            }
            else if (c == '\t')
            {
                column += 4 - (column % 4);
            }
            else
            {
                break;
            }
        }

        return column;
    }

    /// <summary>Counts the spaces and tabs at the start of <paramref name="text"/>.</summary>
    /// <param name="text">The text to scan.</param>
    /// <returns>The number of leading space and tab characters.</returns>
    private static int CountBlanks(ReadOnlySpan<char> text)
    {
        var count = 0;
        while (count < text.Length && text[count] is ' ' or '\t')
        {
            count++;
        }

        return count;
    }

    /// <summary>
    ///     Determines whether <paramref name="line"/> opens a fenced code block, and with which fence.
    /// </summary>
    /// <param name="line">
    ///     A line, or the rest of one after its list markers, whose indentation the caller has checked
    ///     allows a fence.
    /// </param>
    /// <param name="fenceCharacter">The fence character (<c>`</c> or <c>~</c>), or <c>\0</c>.</param>
    /// <param name="fenceLength">The length of the opening fence run, or 0.</param>
    /// <returns><see langword="true"/> when the line opens a fence.</returns>
    /// <remarks>
    ///     By the CommonMark rules a fence is a run of at least three backticks or tildes; the info
    ///     string after a backtick fence must not contain a backtick (it would be an inline code span).
    /// </remarks>
    private static bool TryOpenFence(ReadOnlySpan<char> line, out char fenceCharacter, out int fenceLength)
    {
        var rest = line[CountBlanks(line)..];
        var length = rest.Length > 0 && rest[0] is '`' or '~' ? CountRun(rest, rest[0]) : 0;
        if (length >= 3 && (rest[0] == '~' || !rest[length..].Contains('`')))
        {
            fenceCharacter = rest[0];
            fenceLength = length;
            return true;
        }

        fenceCharacter = '\0';
        fenceLength = 0;
        return false;
    }

    /// <summary>
    ///     Determines whether <paramref name="line"/> closes the open fence of
    ///     <paramref name="fenceCharacter"/> characters.
    /// </summary>
    /// <param name="line">A line inside the fenced code block.</param>
    /// <param name="fenceCharacter">The open fence's character.</param>
    /// <param name="fenceLength">The open fence's length.</param>
    /// <param name="contentColumn">
    ///     The content column of the list item the fence is in, or 0 for a fence outside list items.
    /// </param>
    /// <returns>
    ///     <see langword="true"/> when the line is, after at most three columns of indentation past
    ///     <paramref name="contentColumn"/>, a run of the fence character at least as long as the open
    ///     fence, followed only by spaces or tabs.
    /// </returns>
    private static bool IsClosingFence(ReadOnlySpan<char> line, char fenceCharacter, int fenceLength, int contentColumn)
    {
        if (IndentColumns(line) - contentColumn >= 4)
        {
            return false;
        }

        var rest = line[CountBlanks(line)..];
        var length = CountRun(rest, fenceCharacter);
        return length >= fenceLength && rest[length..].IsWhiteSpace();
    }

    /// <summary>Counts the leading run of <paramref name="character"/> in <paramref name="text"/>.</summary>
    /// <param name="text">The text to scan.</param>
    /// <param name="character">The character of the run.</param>
    /// <returns>The length of the run; 0 when the text does not start with the character.</returns>
    private static int CountRun(ReadOnlySpan<char> text, char character)
    {
        var length = 0;
        while (length < text.Length && text[length] == character)
        {
            length++;
        }

        return length;
    }

    /// <summary>
    ///     Returns the index of the first <c>#</c> of the ATX heading opening of <paramref name="line"/>,
    ///     or -1 when the line is not an ATX heading.
    /// </summary>
    /// <param name="line">A line indented by fewer than four columns, outside a fence.</param>
    /// <returns>The index of the first <c>#</c>, or -1.</returns>
    /// <remarks>
    ///     Block-quote markers (<c>&gt;</c> and one optional space or tab) and list-item markers
    ///     (<c>-</c>, <c>+</c>, <c>*</c>, or one to nine digits and <c>.</c> or <c>)</c>, followed by a
    ///     space or tab) are skipped first, because a heading can start a block quote or a list item.
    ///     Content indented by four or more columns after a block-quote marker, or five or more after a
    ///     list marker, is indented code inside the container and never a heading.
    /// </remarks>
    private static int FindAtxHeading(ReadOnlySpan<char> line)
    {
        var position = CountBlanks(line);
        while (position < line.Length)
        {
            if (line[position] == '>')
            {
                // A block-quote marker, its optional space, and the quoted line's indentation
                position++;
                if (position < line.Length && line[position] is ' ' or '\t')
                {
                    position++;
                }

                if (IndentColumns(line[position..]) >= 4)
                {
                    return -1;
                }

                position += CountBlanks(line[position..]);
                continue;
            }

            var markerEnd = FindListMarkerEnd(line, position);
            if (markerEnd < 0)
            {
                break;
            }

            // An empty list item holds no heading; five columns or more after the marker is code
            if (markerEnd == line.Length || IndentColumns(line[markerEnd..]) >= 5)
            {
                return -1;
            }

            position = markerEnd + CountBlanks(line[markerEnd..]);
        }

        // One to six number signs, followed by a space, a tab, or the end of the line
        var run = CountRun(line[position..], '#');
        var after = position + run;
        return run is >= 1 and <= 6 && (after == line.Length || line[after] is ' ' or '\t') ? position : -1;
    }

    /// <summary>
    ///     Returns the index just past the list-item marker at <paramref name="position"/>, or -1 when
    ///     no marker starts there.
    /// </summary>
    /// <param name="line">The line being scanned.</param>
    /// <param name="position">The index where a marker may start.</param>
    /// <returns>
    ///     The index after a <c>-</c>, <c>+</c>, or <c>*</c> bullet or after the <c>.</c> or <c>)</c> of
    ///     one to nine digits, when that index is the end of the line or holds a space or tab; else -1.
    /// </returns>
    private static int FindListMarkerEnd(ReadOnlySpan<char> line, int position)
    {
        var end = position;
        if (line[end] is '-' or '+' or '*')
        {
            end++;
        }
        else
        {
            // An ordered-list marker: one to nine digits and a period or closing parenthesis
            while (end < line.Length && end - position < 10 && char.IsAsciiDigit(line[end]))
            {
                end++;
            }

            var digits = end - position;
            if (digits is < 1 or > 9 || end >= line.Length || line[end] is not ('.' or ')'))
            {
                return -1;
            }

            end++;
        }

        return end == line.Length || line[end] is ' ' or '\t' ? end : -1;
    }

    /// <summary>
    ///     Returns the index of the first character of the setext underline of
    ///     <paramref name="line"/>, or -1 when the line is not an underline.
    /// </summary>
    /// <param name="line">A line indented by fewer than four columns, under paragraph text.</param>
    /// <returns>The index of the first <c>=</c> or <c>-</c>, or -1.</returns>
    /// <remarks>
    ///     Block-quote markers are skipped first, because the paragraph may be quoted; list markers
    ///     are not, because a list item starts a new block that no underline can follow.
    /// </remarks>
    private static int FindSetextUnderline(ReadOnlySpan<char> line)
    {
        var position = CountBlanks(line);
        while (position < line.Length && line[position] == '>')
        {
            position++;
            position += CountBlanks(line[position..]);
        }

        if (position == line.Length || line[position] is not ('=' or '-'))
        {
            return -1;
        }

        var run = CountRun(line[position..], line[position]);
        return line[(position + run)..].IsWhiteSpace() ? position : -1;
    }

    /// <summary>
    ///     Determines whether a line outside any container block is a thematic break: indented by
    ///     fewer than four columns and holding three or more of one of <c>*</c>, <c>-</c>, or
    ///     <c>_</c>, with only spaces or tabs between and around them.
    /// </summary>
    /// <param name="line">The text line.</param>
    /// <returns><see langword="true"/> when the line is a thematic break.</returns>
    internal static bool IsTopLevelThematicBreak(string line) =>
        IndentColumns(line) < 4 && IsThematicBreak(line);

    /// <summary>Determines whether <paramref name="line"/> is a thematic break.</summary>
    /// <param name="line">A line indented by fewer than four columns.</param>
    /// <returns>
    ///     <see langword="true"/> when the line holds three or more of one of <c>*</c>, <c>-</c>, or
    ///     <c>_</c>, with only spaces or tabs between and around them.
    /// </returns>
    /// <remarks>A thematic break ends a paragraph, so an underline after it is another break.</remarks>
    private static bool IsThematicBreak(ReadOnlySpan<char> line)
    {
        var rest = line[CountBlanks(line)..];
        if (rest.IsEmpty || rest[0] is not ('*' or '-' or '_'))
        {
            return false;
        }

        var count = 0;
        foreach (var c in rest)
        {
            if (c == rest[0])
            {
                count++;
            }
            else if (c is not (' ' or '\t'))
            {
                return false;
            }
        }

        return count >= 3;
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
