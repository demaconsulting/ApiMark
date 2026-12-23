// cspell:ignore FEFF
using System.Text;

namespace ApiMark.Core;

/// <summary>
///     A user-written Markdown document, such as a package README, prepared to be embedded in a
///     generated page below the page's own headings.
/// </summary>
/// <remarks>
///     <para>
///         The landing text of <c>api.md</c> can be a whole Markdown document whose headings start at
///         <c>#</c>. Written as it is, its <c>#</c> heading would be a second page title and its
///         sections would swallow the generated tables. <see cref="Parse"/> splits the document into
///         headings and the text between them, and <see cref="Write"/> writes the headings at the depth
///         the page asks for, so the document nests below the page heading whatever level its own
///         headings start at.
///     </para>
///     <para>
///         The document's outline is its top-level ATX headings (<c>## Usage</c>) and setext headings
///         (a paragraph over <c>===</c> or <c>---</c>), found by the scanner that
///         <see cref="MarkdownEscaper.EscapeHeadingSyntax"/> uses, so fenced code blocks, indented
///         code, and raw HTML blocks are copied unchanged and never yield headings. Heading syntax
///         inside a block quote or a list item is not part of the outline: it gets the backslash of
///         <see cref="MarkdownEscaper.EscapeHeadingSyntax"/> and renders as text, because it would take
///         a heading id the page never registered. The headings are written through
///         <see cref="IMarkdownWriter.WriteHeading"/>, so a writer that numbers the page's ids (for
///         example <see cref="CompactHeadingMarkdownWriter"/>) sees them like every other heading.
///         Links and images are left as written.
///     </para>
///     <para>Instances are immutable and thread-safe.</para>
/// </remarks>
public sealed class MarkdownFragment
{
    /// <summary>The deepest Markdown heading level; deeper demoted headings are clamped to it.</summary>
    private const int MaxHeadingLevel = 6;

    /// <summary>The headings and text runs of the document, in document order.</summary>
    private readonly IReadOnlyList<Block> _blocks;

    /// <summary>The shallowest heading level of the document; 0 when it has no heading.</summary>
    private readonly int _shallowestLevel;

    /// <summary>
    ///     Initializes a new fragment from its parsed blocks.
    /// </summary>
    /// <param name="blocks">The headings and text runs, in document order. Not null.</param>
    private MarkdownFragment(IReadOnlyList<Block> blocks)
    {
        _blocks = blocks;
        _shallowestLevel = blocks.Where(b => b.Level > 0).Select(b => b.Level).DefaultIfEmpty(0).Min();
        Summary = FindSummary(blocks);
    }

    /// <summary>
    ///     Gets the first prose paragraph of the document on one line, or <see langword="null"/> when
    ///     the document has none.
    /// </summary>
    /// <remarks>
    ///     An index table shows it as the one-line description of the document, the way it shows the
    ///     summary of a documentation comment. The first prose paragraph is the first run of non-blank
    ///     text lines that is not a heading, a thematic break (<c>***</c>, <c>---</c>, or <c>___</c>),
    ///     a fenced or indented code block, or a block whose first line starts with <c>|</c> (a table)
    ///     or <c>&lt;</c> (raw HTML); a thematic break also ends a paragraph. Its lines are trimmed and
    ///     joined by single spaces; the inline Markdown in it is kept as written. YAML front matter is
    ///     not recognized: its <c>---</c> lines read as a thematic break and a setext underline, so
    ///     front matter of <c>key: value</c> lines without blank lines is a heading, not the summary.
    /// </remarks>
    public string? Summary { get; }

    /// <summary>
    ///     Gets a value indicating whether the document has no text: it was empty or held only white
    ///     space and headings without text.
    /// </summary>
    /// <remarks>
    ///     Callers treat an empty fragment as no landing text at all, the same as an empty description,
    ///     so nothing is written for it.
    /// </remarks>
    public bool IsEmpty => _blocks.Count == 0;

    /// <summary>
    ///     Gets a value indicating whether the document has at least one heading in its outline.
    /// </summary>
    /// <remarks>
    ///     A page that writes generated content after a headed document needs a heading of its own
    ///     first, or that content would read as part of the document's last section.
    /// </remarks>
    public bool HasHeadings => _shallowestLevel > 0;

    /// <summary>
    ///     Parses a Markdown document into its outline headings and the text between them.
    /// </summary>
    /// <remarks>
    ///     <list type="bullet">
    ///         <item>A leading byte order mark (U+FEFF) is removed.</item>
    ///         <item>Every <c>\r\n</c> and every lone <c>\r</c> becomes <c>\n</c>.</item>
    ///         <item>
    ///             A top-level ATX heading keeps its text without the opening <c>#</c> run, the closing
    ///             <c>#</c> sequence, and the surrounding spaces; an ATX heading with no text is dropped.
    ///         </item>
    ///         <item>
    ///             A top-level setext heading (<c>===</c> is level 1, <c>---</c> is level 2) keeps the
    ///             lines of its paragraph joined by single spaces, each line trimmed; a trailing
    ///             <c>#</c> run that ATX syntax would strip as a closing sequence gets a backslash.
    ///         </item>
    ///         <item>
    ///             Each run of other lines is one text block, without the blank lines at its start and
    ///             end; its other lines are kept as written, apart from the backslash added to the
    ///             heading syntax inside block quotes and list items.
    ///         </item>
    ///     </list>
    ///     <para>
    ///         A document without headings is therefore one text block equal to the document with
    ///         <c>\n</c> line endings and without surrounding blank lines. Pure; runs in time linear in
    ///         the length of the document.
    ///     </para>
    /// </remarks>
    /// <param name="markdown">The Markdown document. Must not be null; may be empty.</param>
    /// <returns>The parsed fragment.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="markdown"/> is null.</exception>
    public static MarkdownFragment Parse(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);

        // Remove the byte order mark and use the \n line endings of CommonMark
        var text = markdown.StartsWith('\uFEFF') ? markdown[1..] : markdown;
        text = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var lines = text.Split('\n');

        // Walk the lines with the heading syntax the shared scanner found, collecting text lines
        // until the next outline heading
        var blocks = new List<Block>();
        var pending = new List<string>();
        var pendingStart = 0;
        var headings = MarkdownEscaper.FindHeadingSyntax(lines);
        var next = 0;
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            if (next >= headings.Count || headings[next].LineIndex != index)
            {
                pending.Add(line);
                continue;
            }

            var heading = headings[next++];
            switch (heading.Kind)
            {
                case MarkdownEscaper.HeadingSyntaxKind.Atx:
                    {
                        // The heading ends the text before it; a heading without text is dropped
                        FlushText(blocks, pending);
                        pendingStart = index + 1;
                        var headingText = GetAtxHeadingText(line, heading.Index, heading.Level);
                        if (headingText.Length > 0)
                        {
                            blocks.Add(new Block(heading.Level, headingText));
                        }

                        break;
                    }

                case MarkdownEscaper.HeadingSyntaxKind.SetextUnderline:
                    {
                        // The paragraph over the underline is the heading's text, not text of its own
                        pending.RemoveRange(heading.ParagraphStart - pendingStart, index - heading.ParagraphStart);
                        FlushText(blocks, pending);
                        pendingStart = index + 1;
                        var headingText = GetSetextHeadingText(lines, heading.ParagraphStart, index);
                        if (headingText.Length > 0)
                        {
                            blocks.Add(new Block(heading.Level, headingText));
                        }

                        break;
                    }

                default:
                    // Heading syntax in a block quote or list item renders as text once escaped
                    pending.Add(line.Insert(heading.Index, "\\"));
                    break;
            }
        }

        FlushText(blocks, pending);
        return new MarkdownFragment(blocks);
    }

    /// <summary>
    ///     Writes the document, with its shallowest heading at <paramref name="topHeadingLevel"/> and
    ///     every other heading the same number of levels below it as in the document.
    /// </summary>
    /// <remarks>
    ///     Headings are written with <see cref="IMarkdownWriter.WriteHeading"/> and text blocks with
    ///     <see cref="IMarkdownWriter.WriteParagraph"/>, in document order. A heading that would be
    ///     deeper than level 6 is written at level 6, so very deep documents keep every heading. A
    ///     document without headings is written as one paragraph, as a plain description is. Nothing
    ///     is written for an empty fragment.
    /// </remarks>
    /// <param name="writer">The page writer. Must not be null.</param>
    /// <param name="topHeadingLevel">
    ///     The level of the document's shallowest heading, at least 1: the level below the page heading
    ///     the document sits under. A value past 6 writes every heading at level 6.
    /// </param>
    /// <returns>The number of headings written, so the caller knows whether the page needs a heading before its next generated block.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="writer"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="topHeadingLevel"/> is less than 1.</exception>
    /// <exception cref="ObjectDisposedException">Thrown by the writer when it was already completed or disposed.</exception>
    public int Write(IMarkdownWriter writer, int topHeadingLevel)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentOutOfRangeException.ThrowIfLessThan(topHeadingLevel, 1);

        var headingCount = 0;
        foreach (var block in _blocks)
        {
            if (block.Level == 0)
            {
                writer.WriteParagraph(block.Text);
                continue;
            }

            // Keep the heading's offset from the shallowest heading, clamped to the deepest level
            var level = Math.Min(MaxHeadingLevel, topHeadingLevel + (block.Level - _shallowestLevel));
            writer.WriteHeading(level, block.Text);
            headingCount++;
        }

        return headingCount;
    }

    /// <summary>
    ///     Adds the collected text lines to <paramref name="blocks"/> as one text block, without the
    ///     blank lines at their start and end, and clears them.
    /// </summary>
    /// <param name="blocks">The blocks being built.</param>
    /// <param name="pending">The text lines since the last heading; cleared.</param>
    private static void FlushText(List<Block> blocks, List<string> pending)
    {
        var first = 0;
        var last = pending.Count - 1;
        while (first <= last && string.IsNullOrWhiteSpace(pending[first]))
        {
            first++;
        }

        while (last >= first && string.IsNullOrWhiteSpace(pending[last]))
        {
            last--;
        }

        if (first <= last)
        {
            blocks.Add(new Block(0, string.Join('\n', pending.Skip(first).Take(last - first + 1))));
        }

        pending.Clear();
    }

    /// <summary>
    ///     Finds the first prose paragraph of the text blocks (see <see cref="Summary"/>).
    /// </summary>
    /// <param name="blocks">The headings and text runs of the document, in document order.</param>
    /// <returns>The paragraph's lines, trimmed and joined by single spaces; <see langword="null"/> when there is none.</returns>
    private static string? FindSummary(IReadOnlyList<Block> blocks)
    {
        foreach (var block in blocks.Where(b => b.Level == 0))
        {
            var paragraph = new List<string>();
            string? fence = null;
            var skipRun = false;
            foreach (var line in block.Text.Split('\n'))
            {
                // Lines inside a fenced code block are code, up to the closing fence
                if (fence is not null)
                {
                    fence = IsClosingFence(line, fence) ? null : fence;
                    continue;
                }

                // A blank line ends a run; a run that is a paragraph is the summary
                if (string.IsNullOrWhiteSpace(line))
                {
                    if (paragraph.Count > 0)
                    {
                        return string.Join(' ', paragraph);
                    }

                    skipRun = false;
                    continue;
                }

                // An opening fence ends a paragraph, like a blank line
                if (GetOpeningFence(line) is { } opening)
                {
                    if (paragraph.Count > 0)
                    {
                        return string.Join(' ', paragraph);
                    }

                    fence = opening;
                    continue;
                }

                // A thematic break (***, ---, ___) ends a paragraph and is not prose itself
                if (!skipRun && MarkdownEscaper.IsTopLevelThematicBreak(line))
                {
                    if (paragraph.Count > 0)
                    {
                        return string.Join(' ', paragraph);
                    }

                    continue;
                }

                // A run that starts as indented code, a table, or raw HTML is not prose
                if (paragraph.Count == 0 && !skipRun)
                {
                    var trimmed = line.TrimStart(' ');
                    skipRun = line.StartsWith('\t') || line.Length - trimmed.Length >= 4 ||
                        trimmed.StartsWith('|') || trimmed.StartsWith('<');
                }

                if (!skipRun)
                {
                    paragraph.Add(line.Trim());
                }
            }

            if (paragraph.Count > 0)
            {
                return string.Join(' ', paragraph);
            }
        }

        return null;
    }

    /// <summary>
    ///     Returns the fence of a line that opens a fenced code block: its run of at least three
    ///     backticks or tildes after at most three spaces.
    /// </summary>
    /// <param name="line">The text line.</param>
    /// <returns>The opening run, or <see langword="null"/> when the line opens no fenced code block.</returns>
    private static string? GetOpeningFence(string line)
    {
        var trimmed = line.TrimStart(' ');
        if (line.Length - trimmed.Length > 3 || trimmed.Length < 3 || trimmed[0] is not ('`' or '~'))
        {
            return null;
        }

        var length = 0;
        while (length < trimmed.Length && trimmed[length] == trimmed[0])
        {
            length++;
        }

        // A backtick fence's info string may not hold a backtick (that line is inline code)
        return length >= 3 && !(trimmed[0] == '`' && trimmed.AsSpan(length).Contains('`'))
            ? trimmed[..length]
            : null;
    }

    /// <summary>
    ///     Returns whether a line closes the fenced code block <paramref name="fence"/> opened: a run of
    ///     the same character at least as long, after at most three spaces, with only white space after it.
    /// </summary>
    /// <param name="line">The text line.</param>
    /// <param name="fence">The opening run of the block.</param>
    /// <returns><see langword="true"/> when the line closes the block.</returns>
    private static bool IsClosingFence(string line, string fence)
    {
        var trimmed = line.TrimStart(' ');
        if (line.Length - trimmed.Length > 3)
        {
            return false;
        }

        var length = 0;
        while (length < trimmed.Length && trimmed[length] == fence[0])
        {
            length++;
        }

        return length >= fence.Length && string.IsNullOrWhiteSpace(trimmed[length..]);
    }

    /// <summary>
    ///     Returns the text of an ATX heading line: the content after the opening <c>#</c> run,
    ///     without the closing sequence and the surrounding spaces and tabs.
    /// </summary>
    /// <param name="line">The heading line.</param>
    /// <param name="hashIndex">The index of the first <c>#</c> of the opening run.</param>
    /// <param name="level">The length of the opening run.</param>
    /// <returns>The heading text; empty for a heading without text.</returns>
    /// <remarks>
    ///     By CommonMark, the closing sequence is a trailing run of <c>#</c> that is the whole content
    ///     or follows a space or tab; <c>C#</c> and <c>\#</c> keep their <c>#</c>.
    /// </remarks>
    private static string GetAtxHeadingText(string line, int hashIndex, int level)
    {
        var content = line.AsSpan(hashIndex + level).Trim(" \t");
        var runStart = content.Length;
        while (runStart > 0 && content[runStart - 1] == '#')
        {
            runStart--;
        }

        if (runStart == 0)
        {
            return string.Empty;
        }

        if (runStart < content.Length && content[runStart - 1] is ' ' or '\t')
        {
            content = content[..runStart].TrimEnd(" \t");
        }

        return content.ToString();
    }

    /// <summary>
    ///     Returns the text of a setext heading: its paragraph lines, each trimmed, joined by single
    ///     spaces so the heading fits on one ATX line.
    /// </summary>
    /// <param name="lines">The document lines.</param>
    /// <param name="start">The index of the first paragraph line.</param>
    /// <param name="underline">The index of the underline, just past the last paragraph line.</param>
    /// <returns>The heading text, with a backslash before a trailing <c>#</c> run ATX syntax would strip.</returns>
    /// <remarks>
    ///     A backslash that ends a paragraph line is a hard line break, which a one-line heading cannot
    ///     hold, so it is dropped before the lines are joined.
    /// </remarks>
    private static string GetSetextHeadingText(string[] lines, int start, int underline)
    {
        var builder = new StringBuilder();
        for (var index = start; index < underline; index++)
        {
            var part = lines[index].AsSpan().Trim(" \t");
            if (index < underline - 1 && part.EndsWith('\\') && !part.EndsWith(@"\\"))
            {
                part = part[..^1].TrimEnd(" \t");
            }

            if (part.IsEmpty)
            {
                continue;
            }

            if (builder.Length > 0)
            {
                builder.Append(' ');
            }

            builder.Append(part);
        }

        // ATX syntax would strip a trailing # run that is the whole text or follows a space
        var text = builder.ToString();
        var runStart = text.Length;
        while (runStart > 0 && text[runStart - 1] == '#')
        {
            runStart--;
        }

        return runStart < text.Length && (runStart == 0 || text[runStart - 1] is ' ' or '\t')
            ? text.Insert(runStart, "\\")
            : text;
    }

    /// <summary>One block of the document: a heading, or a run of text.</summary>
    /// <param name="Level">The heading's level in the document, 1 to 6; 0 for a text block.</param>
    /// <param name="Text">The heading text, or the text block with <c>\n</c> line endings.</param>
    private sealed record Block(int Level, string Text);
}
