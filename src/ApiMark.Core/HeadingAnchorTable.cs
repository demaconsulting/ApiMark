namespace ApiMark.Core;

/// <summary>
///     Allocates the anchor ids of one Markdown page the way GitHub numbers repeated heading ids,
///     so every heading id and every explicit <c>&lt;a id&gt;</c> anchor of the page is unique.
/// </summary>
/// <remarks>
///     <para>
///         GitHub (and pandoc with <c>gfm_auto_identifiers</c>) gives each heading the slug of its
///         text (see <see cref="MarkdownText.BuildHeadingAnchor"/>); the first heading with a slug keeps
///         it, and each repeat gets <c>{slug}-1</c>, <c>{slug}-2</c>, and so on, skipping every id
///         already taken. An emitter that links to its own headings, or writes explicit anchors next
///         to them, must reproduce that numbering exactly, and must never write an explicit anchor
///         whose id a heading of the same page also gets. One table per page, shared by every heading
///         and explicit anchor of the page, guarantees both.
///     </para>
///     <para>
///         A renderer numbers headings only, never raw <c>&lt;a id&gt;</c> anchors. To keep an
///         explicit anchor from taking an id that the renderer gives a heading, register every
///         heading of the page first, in page order, and then the explicit anchors: an explicit
///         anchor is then numbered past every heading id, and no heading id can change.
///     </para>
///     <para>
///         Not thread-safe: an instance belongs to one page being written or indexed by one caller.
///     </para>
/// </remarks>
public sealed class HeadingAnchorTable
{
    /// <summary>
    ///     Every id taken so far. A base id maps to the number of repeats numbered from it so far; a
    ///     generated id (such as <c>get-1</c>) maps to 0, so a later base id equal to it is numbered
    ///     past it, as GitHub does.
    /// </summary>
    private readonly Dictionary<string, int> _occurrences = new(StringComparer.Ordinal);

    /// <summary>
    ///     Registers a heading of the page and returns the id GitHub gives it.
    /// </summary>
    /// <param name="headingText">The heading text as written to the page (Markdown). Must not be null.</param>
    /// <returns>
    ///     The heading's id, without the leading <c>#</c>: its slug, numbered when an earlier heading
    ///     or anchor of the page already took that id; empty when the slug is empty.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="headingText"/> is null.</exception>
    /// <remarks>Records the returned id; see <see cref="Register"/>.</remarks>
    public string RegisterHeading(string headingText) => Register(MarkdownText.BuildHeadingAnchor(headingText));

    /// <summary>
    ///     Returns the unique id for <paramref name="baseAnchor"/> on the page and records it,
    ///     numbering repeats the way GitHub numbers repeated heading ids.
    /// </summary>
    /// <param name="baseAnchor">
    ///     The base id, usually a slug from <see cref="MarkdownText.BuildHeadingAnchor"/>. Must not be null.
    /// </param>
    /// <returns>
    ///     <paramref name="baseAnchor"/> the first time; then <c>{base}-1</c>, <c>{base}-2</c>, and so
    ///     on, skipping every id already taken. An empty base id is returned unchanged and not
    ///     recorded, because no anchor is written for it.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="baseAnchor"/> is null.</exception>
    /// <remarks>
    ///     Mutates the table: the returned id is taken for the rest of the page.
    /// </remarks>
    public string Register(string baseAnchor)
    {
        ArgumentNullException.ThrowIfNull(baseAnchor);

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
