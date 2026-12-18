using System.Text;

namespace ApiMark.Core;

/// <summary>
///     Decorator for <see cref="IMarkdownWriter"/> that writes headings deeper than a maximum level
///     as compact, anchored bold entries instead of headings.
/// </summary>
/// <remarks>
///     <para>
///         Single-file output for a large library has one heading per member, so a table of contents
///         built from the headings grows with the member count. Wrapping the single-file writer in this
///         decorator, with the maximum set to the type level, keeps namespaces and types as headings and
///         turns every member-level heading into a paragraph of the form
///         <c>&lt;a id="{slug}"&gt;&lt;/a&gt;**{text}**</c>. The emitters stay unchanged: they keep
///         calling <see cref="WriteHeading"/>, and only the rendering differs.
///     </para>
///     <para>
///         The anchor id is the one a renderer would give the heading in the default output, so a link
///         written against the default output still reaches the entry. Ids follow the GitHub algorithm
///         (also used by pandoc with <c>gfm_auto_identifiers</c>): the leading and trailing spaces
///         and tabs that the renderer strips from heading content are removed, the text is
///         lower-cased, every
///         character other than letters, digits, spaces, hyphens, and underscores is removed, spaces
///         become hyphens, and a repeated id gets <c>-1</c>, <c>-2</c>, and so on. Every heading text,
///         passed through or compacted, is counted in one document-wide table in writing order, exactly
///         as the renderer counts the headings of the default output, so each anchor carries the id of
///         its heading in the default output and no two anchors written by this decorator share an id.
///         Text whose id is empty gets no anchor.
///     </para>
///     <para>
///         A renderer numbers only the headings it sees, so the ids of passed-through headings can
///         differ from the default output: when a heading that stays a heading repeats the text of an
///         earlier compacted entry (a member <c>baz()</c> followed later by a type <c>Baz</c>), the
///         renderer gives the heading the base id <c>baz</c>, which the entry's anchor already carries,
///         and the default-output id <c>baz-1</c> no longer exists. A link to the member still reaches
///         the member, because it comes first. Single-file output writes no links to its own headings,
///         so only links written by hand against the default output are affected.
///     </para>
///     <para>
///         The entry text is the heading text, stripped of leading and trailing spaces and tabs as
///         heading content is, with every <c>*</c> and <c>_</c> that is not already
///         backslash-escaped escaped, so that the text renders literally between the <c>**</c>
///         delimiters, as it does in a heading (for example the C++ member <c>set(const char *)</c>).
///         The anchor id is built from the unescaped text, so it is the id of the heading.
///     </para>
///     <para>
///         The instance owns <c>inner</c>: completing the decorator completes it, and disposing the
///         decorator disposes it. Not thread-safe; like
///         every <see cref="IMarkdownWriter"/>, an instance is used by one emitter for one file.
///     </para>
/// </remarks>
public sealed class CompactHeadingMarkdownWriter : IMarkdownWriter
{
    /// <summary>
    ///     The largest maximum heading level accepted: Markdown has heading levels 1 to 6, so a
    ///     deeper maximum could never be written as a heading.
    /// </summary>
    public const int MaxHeadingLevelLimit = 6;

    /// <summary>The wrapped writer that receives every call, with deep headings rewritten.</summary>
    private readonly IMarkdownWriter _inner;

    /// <summary>The deepest heading level written as a heading; deeper levels become compact entries.</summary>
    private readonly int _maxHeadingLevel;

    /// <summary>
    ///     Document-wide anchor table: each base id mapped to the number of times it has been seen
    ///     less one, and each generated id (for example <c>get-1</c>) registered so a later heading
    ///     whose own text produces that id is numbered past it.
    /// </summary>
    private readonly Dictionary<string, int> _occurrences = new(StringComparer.Ordinal);

    /// <summary>Whether this instance has been disposed.</summary>
    private bool _disposed;

    /// <summary>
    ///     Initializes a new decorator over <paramref name="inner"/>.
    /// </summary>
    /// <param name="inner">
    ///     The writer to forward to. Must not be null. Ownership is transferred: it is disposed when
    ///     this decorator is disposed.
    /// </param>
    /// <param name="maxHeadingLevel">
    ///     The deepest heading level still written as a heading, 0 to
    ///     <see cref="MaxHeadingLevelLimit"/>. A heading at a deeper level is written as a compact
    ///     entry; 0 compacts every heading.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="inner"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="maxHeadingLevel"/> is less than 0 or greater than
    ///     <see cref="MaxHeadingLevelLimit"/>.
    /// </exception>
    public CompactHeadingMarkdownWriter(IMarkdownWriter inner, int maxHeadingLevel)
    {
        // Validate before storing anything so a misconfigured decorator is never created
        ArgumentNullException.ThrowIfNull(inner);
        ValidateMaxHeadingLevel(maxHeadingLevel);

        _inner = inner;
        _maxHeadingLevel = maxHeadingLevel;
    }

    /// <summary>
    ///     Checks that <paramref name="maxHeadingLevel"/> is a maximum heading level the constructor
    ///     accepts.
    /// </summary>
    /// <param name="maxHeadingLevel">The maximum heading level to check.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="maxHeadingLevel"/> is less than 0 or greater than
    ///     <see cref="MaxHeadingLevelLimit"/>.
    /// </exception>
    /// <remarks>
    ///     The constructor applies this check, and callers that open the inner writer themselves call
    ///     it before opening, so an invalid level throws before any writer exists and nothing has to
    ///     be disposed. Pure and thread-safe.
    /// </remarks>
    public static void ValidateMaxHeadingLevel(int maxHeadingLevel)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxHeadingLevel);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxHeadingLevel, MaxHeadingLevelLimit);
    }

    /// <summary>
    ///     Writes a heading, or a compact anchored bold entry when <paramref name="level"/> is deeper
    ///     than the maximum heading level.
    /// </summary>
    /// <param name="level">
    ///     Heading level, at least 1. Levels up to the maximum are passed to the inner writer, which
    ///     accepts 1–6; deeper levels are never written as headings, so they may exceed 6.
    /// </param>
    /// <param name="text">
    ///     Heading text. Must not be null or empty. A compacted heading whose text is only spaces and
    ///     tabs writes nothing, because the empty bold entry <c>****</c> would render as a thematic break.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="level"/> is less than 1.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="text"/> is empty.</exception>
    /// <exception cref="ObjectDisposedException">Thrown if this writer has been disposed.</exception>
    public void WriteHeading(int level, string text)
    {
        // Apply the IMarkdownWriter heading contract here, because compacted levels never reach
        // the inner writer that would otherwise check it
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0)
        {
            throw new ArgumentException("Heading text must not be empty.", nameof(text));
        }

        // Count every heading in writing order so the ids match those of the default output
        var anchor = RegisterAnchor(BuildHeadingAnchor(text));

        // Headings up to the maximum level are unchanged
        if (level <= _maxHeadingLevel)
        {
            _inner.WriteHeading(level, text);
            return;
        }

        // A renderer strips the spaces around heading content, and ** next to a space does not open
        // or close bold text, so the entry uses the stripped text; with nothing left, **** alone
        // would be a thematic break, so nothing is written
        var content = TrimHeadingContent(text);
        if (content.Length == 0)
        {
            return;
        }

        // Deeper headings become a bold entry with an explicit anchor carrying the heading's id; the
        // text is escaped so that a * or _ in it does not end or start emphasis inside the bold
        var entry = EscapeEmphasisDelimiters(content);
        _inner.WriteParagraph(anchor.Length == 0 ? $"**{entry}**" : $"<a id=\"{anchor}\"></a>**{entry}**");
    }

    /// <inheritdoc/>
    /// <exception cref="ObjectDisposedException">Thrown if this writer has been disposed.</exception>
    public void WriteSignature(string language, string code)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _inner.WriteSignature(language, code);
    }

    /// <inheritdoc/>
    /// <exception cref="ObjectDisposedException">Thrown if this writer has been disposed.</exception>
    public void WriteParagraph(string text)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _inner.WriteParagraph(text);
    }

    /// <inheritdoc/>
    /// <exception cref="ObjectDisposedException">Thrown if this writer has been disposed.</exception>
    public void WriteTable(string[] headers, IEnumerable<string[]> rows)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _inner.WriteTable(headers, rows);
    }

    /// <inheritdoc/>
    /// <exception cref="ObjectDisposedException">Thrown if this writer has been disposed.</exception>
    public void WriteCodeBlock(string language, string code)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _inner.WriteCodeBlock(language, code);
    }

    /// <inheritdoc/>
    /// <exception cref="ObjectDisposedException">Thrown if this writer has been disposed.</exception>
    public void WriteLink(string text, string relativePath)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _inner.WriteLink(text, relativePath);
    }

    /// <summary>
    ///     Completes the inner writer, which publishes its page, and releases this decorator.
    /// </summary>
    /// <remarks>
    ///     When the inner writer fails to complete, this decorator stays open, so the following
    ///     <see cref="Dispose"/> still disposes the inner writer.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">Thrown if this writer was already completed or disposed.</exception>
    public void Complete()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _inner.Complete();
        _disposed = true;
    }

    /// <summary>
    ///     Disposes the inner writer; without an earlier <see cref="Complete"/>, the inner writer
    ///     discards its page.
    /// </summary>
    /// <remarks>Safe to call multiple times, and after <see cref="Complete"/>; subsequent calls are no-ops.</remarks>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _inner.Dispose();
    }

    /// <summary>
    ///     Builds the GitHub-style base id of a heading: the leading and trailing spaces and tabs a
    ///     renderer strips from heading content removed, then lower-case, every character other than
    ///     letters, digits, spaces, hyphens, and underscores removed (including Markdown escapes such
    ///     as the backslash of <c>\&lt;</c>), and spaces replaced by hyphens.
    /// </summary>
    /// <param name="heading">The heading text as written. Must not be null.</param>
    /// <returns>The base id without the leading <c>#</c>; empty when no character is kept.</returns>
    /// <remarks>
    ///     The strip comes first because GitHub and pandoc build the id from the parsed heading
    ///     content, which never starts or ends with a space; replacing those spaces would add a
    ///     leading or trailing hyphen the rendered id does not have. Pure and thread-safe.
    /// </remarks>
    internal static string BuildHeadingAnchor(string heading)
    {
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
    ///     is kept as content. Pure and thread-safe.
    /// </remarks>
    private static string TrimHeadingContent(string heading) => heading.Trim(' ', '\t');

    /// <summary>
    ///     Backslash-escapes every <c>*</c> and <c>_</c> of <paramref name="text"/> that is not
    ///     already escaped, so the text renders literally inside <c>**</c> delimiters.
    /// </summary>
    /// <param name="text">The heading text as written. Must not be null.</param>
    /// <returns>
    ///     The text with each unescaped <c>*</c> and <c>_</c> preceded by a backslash. An existing
    ///     escape (a backslash and the character after it, such as <c>\&lt;</c> or <c>\*</c>) is
    ///     kept unchanged, and a trailing lone backslash is doubled so that it cannot escape the
    ///     closing delimiter.
    /// </returns>
    /// <remarks>Pure and thread-safe.</remarks>
    internal static string EscapeEmphasisDelimiters(string text)
    {
        var builder = new StringBuilder(text.Length + 4);
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '\\')
            {
                // Keep an existing escape with the character it escapes; a lone trailing
                // backslash would escape the closing ** and is therefore escaped itself
                builder.Append(i + 1 < text.Length ? text.AsSpan(i, 2) : @"\\");
                i += 2;
                continue;
            }

            // Escape the emphasis delimiters, which would otherwise end or nest the bold text
            if (c is '*' or '_')
            {
                builder.Append('\\');
            }

            builder.Append(c);
            i++;
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Returns the unique id for <paramref name="baseAnchor"/> and records it, numbering repeats
    ///     the way GitHub does.
    /// </summary>
    /// <param name="baseAnchor">The base id from <see cref="BuildHeadingAnchor"/>.</param>
    /// <returns>
    ///     <paramref name="baseAnchor"/> the first time; then <c>{base}-1</c>, <c>{base}-2</c>, and so
    ///     on, skipping any id already taken. An empty base id is not recorded and stays empty.
    /// </returns>
    private string RegisterAnchor(string baseAnchor)
    {
        // An empty id has no anchor to write, so it takes no part in the numbering
        if (baseAnchor.Length == 0)
        {
            return baseAnchor;
        }

        // Number past every id already taken, including ids generated for earlier repeats
        var anchor = baseAnchor;
        while (_occurrences.ContainsKey(anchor))
        {
            var count = _occurrences[baseAnchor] + 1;
            _occurrences[baseAnchor] = count;
            anchor = $"{baseAnchor}-{count}";
        }

        _occurrences[anchor] = 0;
        return anchor;
    }
}
