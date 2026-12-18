namespace ApiMark.Core;

/// <summary>
///     Per-file Markdown writing interface used by language generators to emit
///     structured documentation content.
/// </summary>
/// <remarks>
///     Each instance is scoped to a single output file. Callers write sections
///     in declaration order, call <see cref="Complete"/> once the page is finished,
///     and dispose the writer (typically with a <c>using</c> declaration). Only a
///     completed page is published: disposing a writer without <see cref="Complete"/>,
///     for example while an exception unwinds out of a generator, discards what was
///     written and leaves any earlier file at that path as it was. After
///     <see cref="Complete"/> or disposal the writer MUST NOT be used again;
///     implementations are free to throw <see cref="ObjectDisposedException"/> on any
///     subsequent call.
/// </remarks>
public interface IMarkdownWriter : IDisposable
{
    /// <summary>
    ///     Marks the page as finished and publishes everything written to it.
    /// </summary>
    /// <remarks>
    ///     Call once, after the last write and on every path that finishes the page, including early
    ///     returns. The writer is released by this call, so later write or <see cref="Complete"/> calls
    ///     throw <see cref="ObjectDisposedException"/>, and the following <see cref="IDisposable.Dispose"/>
    ///     does nothing. A writer that is disposed without this call publishes nothing. File-backed
    ///     implementations publish here, so this call can also throw the I/O exceptions of the
    ///     implementation (for example <see cref="IOException"/>, <see cref="UnauthorizedAccessException"/>,
    ///     or FileScope's <c>PathException</c>); the writer is released even then.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">Thrown if the writer was already completed or disposed.</exception>
    void Complete();

    /// <summary>
    ///     Writes a Markdown heading at the specified depth.
    /// </summary>
    /// <param name="level">
    ///     Heading depth. Valid values are 1–6 (corresponding to # through ######).
    ///     Callers must pass a value in this range; implementations throw
    ///     <see cref="ArgumentOutOfRangeException"/> for out-of-range values.
    /// </param>
    /// <param name="text">
    ///     Heading text. Must not be null or empty. Inline Markdown within the
    ///     text is passed through unchanged.
    /// </param>
    void WriteHeading(int level, string text);

    /// <summary>
    ///     Writes a fenced code block representing the API signature of a member.
    /// </summary>
    /// <param name="language">
    ///     Language identifier for syntax highlighting (e.g. "csharp", "cpp").
    ///     Must not be null. An empty string produces a plain fence with no hint.
    /// </param>
    /// <param name="code">
    ///     The signature text to display. Must not be null. Multi-line content
    ///     is passed through as-is inside the fence.
    /// </param>
    /// <remarks>
    ///     Distinct from <see cref="WriteCodeBlock"/> at the API level only. The current
    ///     file-based implementation renders both identically as a fenced code block.
    ///     The separation is retained for potential future differentiation by post-processors.
    /// </remarks>
    void WriteSignature(string language, string code);

    /// <summary>
    ///     Writes a prose paragraph of documentation text.
    /// </summary>
    /// <param name="text">
    ///     Paragraph body. Must not be null. Inline Markdown (bold, links, etc.)
    ///     within the text is passed through unchanged.
    /// </param>
    void WriteParagraph(string text);

    /// <summary>
    ///     Writes a pipe-delimited Markdown table.
    /// </summary>
    /// <param name="headers">
    ///     Column header labels. Must not be null and must contain at least one
    ///     element. The length of this array determines the expected column count.
    /// </param>
    /// <param name="rows">
    ///     Sequence of data rows. Each row must contain the same number of
    ///     elements as <paramref name="headers"/>. Must not be null; may be empty.
    /// </param>
    void WriteTable(string[] headers, IEnumerable<string[]> rows);

    /// <summary>
    ///     Writes a fenced code block containing a usage example.
    /// </summary>
    /// <param name="language">
    ///     Language identifier for syntax highlighting. Must not be null.
    ///     An empty string produces a plain fence with no hint.
    /// </param>
    /// <param name="code">
    ///     Example code. Must not be null. Multi-line content is passed through
    ///     as-is inside the fence.
    /// </param>
    /// <remarks>
    ///     Distinct from <see cref="WriteSignature"/> at the API level only. The current
    ///     file-based implementation renders both identically as a fenced code block.
    ///     The separation is retained for potential future differentiation by post-processors.
    /// </remarks>
    void WriteCodeBlock(string language, string code);

    /// <summary>
    ///     Writes a relative navigation link to another documentation file.
    /// </summary>
    /// <param name="text">
    ///     Visible link label. Must not be null or empty.
    /// </param>
    /// <param name="relativePath">
    ///     Relative path to the target Markdown file, using forward slashes.
    ///     Must not be null. The path is written verbatim into the link href;
    ///     callers are responsible for correct relative addressing.
    /// </param>
    void WriteLink(string text, string relativePath);
}
