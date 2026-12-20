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
///         <c>&lt;a id="{id}"&gt;&lt;/a&gt;**{text}**</c>. The emitters stay unchanged: they keep
///         calling <see cref="WriteHeading"/>, and only the rendering differs.
///     </para>
///     <para>
///         Every id on the page is unique. A renderer numbers only the headings it sees, not the
///         explicit anchors, so an anchor must avoid the id of every heading of the page, including
///         the headings written after it. The decorator therefore holds the page until
///         <see cref="Complete"/>: each heading that stays a heading is recorded at once with
///         <see cref="PageAnchorAllocator.AddHeading"/> (its id is the one the renderer gives it), and
///         at <see cref="Complete"/> each entry receives its id from
///         <see cref="PageAnchorAllocator.AddAnchor"/>, in page order, before the page is written
///         through. An entry's id is the GitHub slug of its text (see
///         <see cref="PageAnchorAllocator.Slug"/>), numbered <c>-1</c>, <c>-2</c>, and so on past every
///         heading id and every earlier entry id. A member <c>baz()</c> followed later by a type
///         <c>Baz</c> gives the type heading <c>baz</c> and the member entry <c>baz-1</c>. Text whose
///         id is empty gets no anchor. Single-file output writes no links to its own headings or
///         entries, so deciding the ids at completion breaks no link.
///     </para>
///     <para>
///         The entry text is the heading text, stripped of leading and trailing spaces and tabs as
///         heading content is, with every <c>*</c> and <c>_</c> that is not already
///         backslash-escaped escaped, so that the text renders literally between the <c>**</c>
///         delimiters, as it does in a heading (for example the C++ member <c>set(const char *)</c>).
///         The escapes do not change the id, because the slug of escaped text equals the slug of the
///         text it renders. This escaping is not
///         <see cref="MarkdownEscaper.Escape"/> or <see cref="MarkdownEscaper.EscapeCompact"/>: it
///         applies to heading text that is already
///         Markdown, keeps the escapes the emitters wrote, and adds only the ones the bold delimiters
///         need.
///     </para>
///     <para>
///         The page is held in memory until <see cref="Complete"/>, so null arguments and heading
///         arguments are checked when a method is called, while the other argument checks of the
///         inner writer surface at <see cref="Complete"/>. The instance owns <c>inner</c>: completing
///         the decorator writes the held page to it and completes it, and disposing the decorator
///         disposes it; disposing without <see cref="Complete"/> discards the held page, so nothing is
///         published. Not thread-safe; like every <see cref="IMarkdownWriter"/>, an instance is used
///         by one emitter for one file.
///     </para>
/// </remarks>
public sealed class CompactHeadingMarkdownWriter : IMarkdownWriter
{
    /// <summary>
    ///     The largest maximum heading level accepted: Markdown has heading levels 1 to 6, so a
    ///     deeper maximum could never be written as a heading.
    /// </summary>
    public const int MaxHeadingLevelLimit = 6;

    /// <summary>The wrapped writer that receives the held page when this decorator is completed.</summary>
    private readonly IMarkdownWriter _inner;

    /// <summary>The deepest heading level written as a heading; deeper levels become compact entries.</summary>
    private readonly int _maxHeadingLevel;

    /// <summary>
    ///     The page's id allocator: every passed-through heading is added when it is written, and
    ///     every entry anchor is allocated at <see cref="Complete"/>.
    /// </summary>
    private readonly PageAnchorAllocator _anchors = new();

    /// <summary>
    ///     The held page: one write to the inner writer per call, in page order, replayed at
    ///     <see cref="Complete"/>.
    /// </summary>
    private readonly List<Action> _pending = [];

    /// <summary>
    ///     Whether this decorator accepts no more writes and no <see cref="Complete"/>: set when
    ///     <see cref="Complete"/> starts (whether or not it succeeds) and by <see cref="Dispose"/>.
    /// </summary>
    private bool _closed;

    /// <summary>Whether the inner writer has been completed or disposed, so it needs no more disposal.</summary>
    private bool _innerReleased;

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
    /// <remarks>
    ///     A heading up to the maximum level is recorded at once in the page's id table, so that every
    ///     entry anchor allocated at <see cref="Complete"/> avoids its id; a compacted heading is
    ///     held, and its anchor id is decided at <see cref="Complete"/>.
    /// </remarks>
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
    /// <exception cref="ObjectDisposedException">Thrown if this writer has been completed or disposed.</exception>
    public void WriteHeading(int level, string text)
    {
        // Apply the IMarkdownWriter heading contract here, because compacted levels never reach
        // the inner writer that would otherwise check it
        ObjectDisposedException.ThrowIf(_closed, this);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0)
        {
            throw new ArgumentException("Heading text must not be empty.", nameof(text));
        }

        // Headings up to the maximum level are unchanged; their ids are recorded now, in page
        // order, exactly as the renderer will number them
        if (level <= _maxHeadingLevel)
        {
            _anchors.AddHeading(text);
            _pending.Add(() => _inner.WriteHeading(level, text));
            return;
        }

        // A renderer strips the spaces around heading content, and ** next to a space does not open
        // or close bold text, so the entry uses the stripped text; with nothing left, **** alone
        // would be a thematic break, so nothing is written
        var content = PageAnchorAllocator.TrimHeadingContent(text);
        if (content.Length == 0)
        {
            return;
        }

        // Deeper headings become a bold entry with an explicit anchor whose id is allocated at
        // completion, after every heading of the page is known
        _pending.Add(() => WriteEntry(content));
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="language"/> or <paramref name="code"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">Thrown if this writer has been completed or disposed.</exception>
    public void WriteSignature(string language, string code)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(code);
        _pending.Add(() => _inner.WriteSignature(language, code));
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">Thrown if this writer has been completed or disposed.</exception>
    public void WriteParagraph(string text)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        ArgumentNullException.ThrowIfNull(text);
        _pending.Add(() => _inner.WriteParagraph(text));
    }

    /// <inheritdoc/>
    /// <remarks>
    ///     The headers and rows are copied when this method is called, so later changes by the caller
    ///     do not reach the held page.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="headers"/> or <paramref name="rows"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">Thrown if this writer has been completed or disposed.</exception>
    public void WriteTable(string[] headers, IEnumerable<string[]> rows)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(rows);

        // Snapshot the table now: the caller may reuse or change its arrays after the call, and a
        // lazy sequence must be enumerated while its source is still as the caller left it; a null
        // row is kept so that the inner writer rejects it at completion
        var headerCopy = (string[])headers.Clone();
        var rowCopy = rows.Select(row => row is null ? row! : (string[])row.Clone()).ToList();
        _pending.Add(() => _inner.WriteTable(headerCopy, rowCopy));
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="language"/> or <paramref name="code"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">Thrown if this writer has been completed or disposed.</exception>
    public void WriteCodeBlock(string language, string code)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(code);
        _pending.Add(() => _inner.WriteCodeBlock(language, code));
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> or <paramref name="relativePath"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">Thrown if this writer has been completed or disposed.</exception>
    public void WriteLink(string text, string relativePath)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(relativePath);
        _pending.Add(() => _inner.WriteLink(text, relativePath));
    }

    /// <summary>
    ///     Allocates the entry anchors, writes the held page to the inner writer, and completes the
    ///     inner writer, which publishes the page.
    /// </summary>
    /// <remarks>
    ///     The entry anchors are allocated in page order, after every heading of the page has been
    ///     recorded, so each is numbered past every heading id and every earlier anchor id. The
    ///     decorator accepts no further writes or completion once this method starts, whether or not
    ///     it succeeds. When writing the held page or completing the inner writer throws (for example
    ///     an argument of a held write that the inner writer rejects, or an I/O error), the exception
    ///     propagates, nothing is published, and the following <see cref="Dispose"/> disposes the
    ///     inner writer.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">Thrown if this writer was already completed or disposed.</exception>
    public void Complete()
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        _closed = true;

        // Replay the held page in order; each entry takes its anchor id as it is reached, so the
        // ids are allocated in page order after all headings
        foreach (var write in _pending)
        {
            write();
        }

        _pending.Clear();

        // Publish the page; the inner writer is released by its own completion
        _inner.Complete();
        _innerReleased = true;
    }

    /// <summary>
    ///     Disposes the inner writer; without an earlier successful <see cref="Complete"/>, the held
    ///     page is discarded and the inner writer publishes nothing.
    /// </summary>
    /// <remarks>Safe to call multiple times, and after <see cref="Complete"/>; subsequent calls are no-ops.</remarks>
    public void Dispose()
    {
        _closed = true;
        _pending.Clear();
        if (_innerReleased)
        {
            return;
        }

        _innerReleased = true;
        _inner.Dispose();
    }

    /// <summary>
    ///     Writes one compact entry to the inner writer, with an anchor id allocated now.
    /// </summary>
    /// <param name="content">The heading text, stripped of surrounding spaces and tabs; not empty.</param>
    /// <remarks>
    ///     Called only while <see cref="Complete"/> replays the held page, after every heading of the
    ///     page has been recorded in the id table. The text is escaped so that a <c>*</c> or <c>_</c>
    ///     in it does not end or start emphasis inside the bold delimiters.
    /// </remarks>
    private void WriteEntry(string content)
    {
        var anchor = _anchors.AddAnchor(content);
        var entry = EscapeEmphasisDelimiters(content);
        _inner.WriteParagraph(anchor.Length == 0 ? $"**{entry}**" : $"<a id=\"{anchor}\"></a>**{entry}**");
    }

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
}
