namespace ApiMark.Core;

/// <summary>
///     Configuration shared across all language emitters when producing output.
/// </summary>
/// <remarks>
///     <see cref="EmitConfig"/> carries only the cross-language output concerns
///     (<see cref="Format"/>, <see cref="HeadingDepth"/>, <see cref="Title"/>,
///     <see cref="OmitTitle"/>, and <see cref="CompactMembers"/>); language-specific concerns
///     such as visibility filtering remain on each generator's own options type.
/// </remarks>
public sealed class EmitConfig
{
    /// <summary>
    ///     Gets the output format to produce. Defaults to <see cref="OutputFormat.GradualDisclosure"/>.
    /// </summary>
    public OutputFormat Format { get; init; } = OutputFormat.GradualDisclosure;

    /// <summary>The backing field for <see cref="HeadingDepth"/>.</summary>
    private int _headingDepth = 1;

    /// <summary>The backing field for <see cref="Title"/>.</summary>
    private string? _title;

    /// <summary>
    ///     Gets or inits the level of the first heading in
    ///     <see cref="OutputFormat.SingleFile"/> output. A value of 1 (the default)
    ///     produces an H1 first heading; a value of 2 produces H2, and so on. Every other
    ///     heading moves with it, so the value is not a limit on how deep the output goes.
    ///     Only used when <see cref="Format"/> is <see cref="OutputFormat.SingleFile"/>;
    ///     gradual-disclosure pages always start at H1.
    ///     Valid range: 1–6. The caller is responsible for ensuring that the chosen
    ///     depth is compatible with the number of heading levels the emitter will
    ///     nest below the first heading (e.g. single-file emitters that add up
    ///     to three additional levels must restrict the caller-supplied value to 1–3
    ///     to stay within the H1–H6 range supported by CommonMark).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when the supplied value is less than 1 or greater than 6.
    /// </exception>
    public int HeadingDepth
    {
        get => _headingDepth;
        init
        {
            // Enforce the 1–6 range: values outside this range cannot produce valid
            // ATX Markdown headings (H1–H6), regardless of downstream nesting depth
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 6);
            _headingDepth = value;
        }
    }

    /// <summary>
    ///     Gets or inits the text of the top heading, replacing the default
    ///     <c>{library name} API Reference</c> text in both output formats (the top heading
    ///     of single-file output and the heading of the gradual-disclosure index page).
    /// </summary>
    /// <remarks>
    ///     <see langword="null"/> (the default) keeps the default text, so existing callers
    ///     produce unchanged output. The text is written as given, so inline Markdown in it
    ///     is passed through.
    /// </remarks>
    /// <exception cref="ArgumentException">
    ///     Thrown when the supplied value is empty or consists only of white space; a heading
    ///     needs visible text, and <see cref="OmitTitle"/> is the way to leave the heading out.
    /// </exception>
    public string? Title
    {
        get => _title;
        init
        {
            // Reject blank text: an empty heading is not valid Markdown, and leaving the
            // heading out is a separate, explicit choice (OmitTitle)
            if (value is not null && string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("Title must not be empty or white space.", nameof(value));
            }

            _title = value;
        }
    }

    /// <summary>
    ///     Gets or inits a value indicating whether the top heading of
    ///     <see cref="OutputFormat.SingleFile"/> output is left out. Defaults to
    ///     <see langword="false"/>.
    /// </summary>
    /// <remarks>
    ///     When <see langword="true"/>, single-file emitters skip the top heading and promote
    ///     every heading below it by one level, so the first heading they write (for example
    ///     a namespace) is at <see cref="HeadingDepth"/>. This lets callers embed the output
    ///     under a chapter heading of their own. Gradual-disclosure output ignores this
    ///     value: its index page always keeps its heading.
    /// </remarks>
    public bool OmitTitle { get; init; }

    /// <summary>
    ///     Gets or inits a value indicating whether members in <see cref="OutputFormat.SingleFile"/>
    ///     output are written as compact entries instead of headings. Defaults to <see langword="false"/>.
    /// </summary>
    /// <remarks>
    ///     When <see langword="true"/>, single-file emitters keep namespaces and types as headings and
    ///     write every heading below the type level (members, and the sections of VHDL entities and
    ///     packages) as an anchored bold entry, using <see cref="CompactHeadingMarkdownWriter"/>, so a
    ///     table of contents built from the headings lists namespaces and types only. Each anchor id is
    ///     the GitHub slug of the entry text, numbered so that every heading and anchor id of the page is
    ///     unique, so members stay addressable by link. Gradual-disclosure
    ///     output ignores this value: its pages list members in tables, not headings. When
    ///     <see langword="false"/>, the output is unchanged.
    /// </remarks>
    public bool CompactMembers { get; init; }
}
