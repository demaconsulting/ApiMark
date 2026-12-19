using System.Globalization;
using System.Text;

namespace ApiMark.Core;

/// <summary>
///     Allocates the ids of the headings and explicit anchors of one Markdown page, so that no two
///     of them share an id.
/// </summary>
/// <remarks>
///     <para>
///         A renderer such as GitHub (and pandoc with <c>gfm_auto_identifiers</c>) gives every heading
///         an id built from its rendered text and numbers a repeated id <c>-1</c>, <c>-2</c>, and so on.
///         It numbers only the headings it sees: an explicit anchor such as <c>&lt;a id="baz"&gt;</c> is
///         not counted, so an anchor that takes the id of a heading, earlier or later on the page,
///         makes that id ambiguous. This class keeps one occurrence table per page: every heading is
///         recorded first, in page order, and receives the id the renderer gives it; every explicit
///         anchor is allocated afterwards and is numbered past every heading id and every earlier
///         anchor id.
///     </para>
///     <para>
///         Usage rule: add every heading of the page with <see cref="AddHeading"/> before the first
///         <see cref="AddAnchor"/>. A heading added after an anchor could receive, from the renderer,
///         an id the anchor already holds, so <see cref="AddHeading"/> rejects it.
///     </para>
///     <para>
///         Ids follow github-slugger: GitHub's own server-side numbering does not skip a literal heading
///         id (such as a heading <c>baz-1</c>) that equals a generated one, while github-slugger and
///         pandoc do; this class follows github-slugger and pandoc. It is the one id allocator of
///         ApiMark: <see cref="CompactHeadingMarkdownWriter"/> uses it for the headings and entries of
///         every single-file page, and the .NET gradual-disclosure emitter for the overload,
///         combined-member, and operator anchors it links to. <see cref="Slug"/> is idempotent on its
///         own output, so an id can be passed back as anchor text unchanged. Not thread-safe; use one
///         instance per page.
///     </para>
/// </remarks>
public sealed class PageAnchorAllocator
{
    /// <summary>LATIN CAPITAL LETTER I WITH DOT ABOVE (U+0130), whose full lower-case mapping is two characters.</summary>
    private const int CapitalIWithDotAbove = 0x130;

    /// <summary>
    ///     Page-wide id table: each base id mapped to the number of times it has been seen less one,
    ///     and each generated id (for example <c>get-1</c>) registered so that a later heading or
    ///     anchor whose own text produces that id is numbered past it.
    /// </summary>
    private readonly Dictionary<string, int> _occurrences = new(StringComparer.Ordinal);

    /// <summary>Whether <see cref="AddAnchor"/> has been called, after which no heading may be added.</summary>
    private bool _anchorAdded;

    /// <summary>
    ///     Returns the GitHub base id (the slug) of heading or anchor text.
    /// </summary>
    /// <remarks>
    ///     The algorithm is that of github-slugger, which GitHub and pandoc (<c>gfm_auto_identifiers</c>)
    ///     follow: the leading and trailing spaces and tabs that CommonMark strips from heading content
    ///     are removed, the text is lower-cased, letters, marks, decimal digits, letter numbers,
    ///     connector punctuation (including <c>_</c>), the Alphabetic symbols (circled and squared Latin
    ///     letters such as <c>Ⓐ</c>), and <c>-</c> are kept, each space becomes
    ///     <c>-</c>, and every other character (punctuation, symbols, other numbers, controls such as
    ///     tab, format characters, other separators) is removed. Lower-casing is the invariant simple
    ///     mapping plus the one unconditional full mapping JavaScript applies (<c>İ</c> becomes <c>i</c>
    ///     followed by U+0307). Two rare differences from github-slugger remain: a final capital sigma
    ///     becomes <c>σ</c>, not <c>ς</c> (JavaScript applies the context-dependent Final_Sigma rule),
    ///     and characters assigned in Unicode versions after 13.0 follow the .NET Unicode data, not the
    ///     Unicode 13.0 data github-slugger was generated from. Removing punctuation also removes the
    ///     backslash of a Markdown backslash escape, and every character a backslash escape can protect
    ///     is either removed or kept on both sides, so the slug of escaped Markdown text equals the slug
    ///     of the text it renders, which is the text a renderer builds the id from. Pure and thread-safe.
    /// </remarks>
    /// <param name="text">The heading or anchor text, raw or Markdown-escaped. Must not be null.</param>
    /// <returns>The base id without a leading <c>#</c>; empty when no character is kept.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is null.</exception>
    public static string Slug(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // Build the id from the heading content as the renderer parses it, without the
        // surrounding spaces and tabs that would otherwise become leading or trailing hyphens
        var content = TrimHeadingContent(text);
        var builder = new StringBuilder(content.Length);
        Span<char> utf16 = stackalloc char[2];
        foreach (var rune in content.EnumerateRunes())
        {
            // JavaScript's toLowerCase applies the full (unconditional) mapping of U+0130, which
            // the invariant simple mapping leaves unchanged: İ becomes i followed by a combining dot
            if (rune.Value == CapitalIWithDotAbove)
            {
                builder.Append("i\u0307");
                continue;
            }

            // Lower-case first, as github-slugger does, then keep or drop the character
            var lower = Rune.ToLowerInvariant(rune);
            if (lower.Value == ' ')
            {
                builder.Append('-');
            }
            else if (lower.Value == '-' || IsIdRune(lower))
            {
                builder.Append(utf16[..lower.EncodeToUtf16(utf16)]);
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
    ///     is kept as content. <see cref="Slug"/> builds its id from this content, and
    ///     <see cref="CompactHeadingMarkdownWriter"/> writes it as the text of a bold entry, so the
    ///     entry text and its id always describe the same content. Pure and thread-safe.
    /// </remarks>
    internal static string TrimHeadingContent(string heading) => heading.Trim(' ', '\t');

    /// <summary>
    ///     Records a heading of the page, in page order, and returns the id a renderer gives it.
    /// </summary>
    /// <remarks>
    ///     The id is <see cref="Slug"/> of the text the first time, then <c>{slug}-1</c>,
    ///     <c>{slug}-2</c>, and so on, skipping any id already taken, exactly as github-slugger numbers
    ///     the headings of a page. A heading whose slug is empty is numbered like any other
    ///     (<c>""</c>, then <c>-1</c>), as github-slugger does. Mutates the page's id table.
    /// </remarks>
    /// <param name="text">The heading text as written, raw or Markdown-escaped. Must not be null.</param>
    /// <returns>The id of the heading on the rendered page.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is null.</exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <see cref="AddAnchor"/> has already been called on this instance; add every
    ///     heading of the page before the first anchor.
    /// </exception>
    public string AddHeading(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (_anchorAdded)
        {
            throw new InvalidOperationException(
                "Every heading of the page must be added before the first anchor is allocated.");
        }

        return Register(Slug(text));
    }

    /// <summary>
    ///     Allocates the id of an explicit anchor (such as <c>&lt;a id="..."&gt;</c>) on the page.
    /// </summary>
    /// <remarks>
    ///     The id is <see cref="Slug"/> of the text when that id is free, otherwise <c>{slug}-n</c> with
    ///     the same counter as the headings, so it is numbered past every heading id and every earlier
    ///     anchor id. Call it only after every heading of the page has been added. Mutates the page's
    ///     id table.
    /// </remarks>
    /// <param name="text">The anchor text, raw or Markdown-escaped. Must not be null.</param>
    /// <returns>
    ///     The unique anchor id; empty when the slug of the text is empty, which means that no anchor
    ///     is to be written. An empty result is not recorded.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is null.</exception>
    public string AddAnchor(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _anchorAdded = true;

        // An empty id has no anchor to write, so it takes no part in the numbering
        var slug = Slug(text);
        return slug.Length == 0 ? slug : Register(slug);
    }

    /// <summary>
    ///     Returns the unique id for <paramref name="slug"/> and records it, numbering repeats the way
    ///     github-slugger does.
    /// </summary>
    /// <param name="slug">The base id from <see cref="Slug"/>. May be empty.</param>
    /// <returns>
    ///     <paramref name="slug"/> the first time; then <c>{slug}-1</c>, <c>{slug}-2</c>, and so on,
    ///     skipping any id already taken.
    /// </returns>
    private string Register(string slug)
    {
        // Number past every id already taken, including ids generated for earlier repeats
        var id = slug;
        while (_occurrences.ContainsKey(id))
        {
            var count = _occurrences[slug] + 1;
            _occurrences[slug] = count;
            id = $"{slug}-{count}";
        }

        _occurrences[id] = 0;
        return id;
    }

    /// <summary>
    ///     Returns whether a lower-cased character is kept in an id.
    /// </summary>
    /// <param name="rune">The lower-cased character.</param>
    /// <returns>
    ///     <see langword="true"/> for letters, marks, decimal digits, letter numbers, and connector
    ///     punctuation, and for the symbols that Unicode gives the Alphabetic property (the circled,
    ///     squared, negative circled, and negative squared Latin letters), which github-slugger keeps;
    ///     <see langword="false"/> otherwise.
    /// </returns>
    /// <remarks>
    ///     github-slugger removes the symbol categories except the code points with the Alphabetic
    ///     property. Alphabetic is the letters, letter numbers, and Other_Alphabetic; the only
    ///     Other_Alphabetic code points outside the marks are the four symbol ranges below
    ///     (Unicode 13.0 PropList, the data github-slugger is generated from). Pure and thread-safe.
    /// </remarks>
    private static bool IsIdRune(Rune rune) =>
        IsIdCategory(Rune.GetUnicodeCategory(rune)) ||
        rune.Value is (>= 0x24B6 and <= 0x24E9) or
            (>= 0x1F130 and <= 0x1F149) or
            (>= 0x1F150 and <= 0x1F169) or
            (>= 0x1F170 and <= 0x1F189);

    /// <summary>
    ///     Returns whether a character of the given Unicode category is kept in an id.
    /// </summary>
    /// <param name="category">The Unicode general category of the lower-cased character.</param>
    /// <returns>
    ///     <see langword="true"/> for letters, marks, decimal digits, letter numbers, and connector
    ///     punctuation, which github-slugger keeps; <see langword="false"/> otherwise.
    /// </returns>
    /// <remarks>Pure and thread-safe.</remarks>
    private static bool IsIdCategory(UnicodeCategory category) => category switch
    {
        UnicodeCategory.UppercaseLetter or
        UnicodeCategory.LowercaseLetter or
        // textlint:disable-next-line
        UnicodeCategory.TitlecaseLetter or
        UnicodeCategory.ModifierLetter or
        UnicodeCategory.OtherLetter or
        UnicodeCategory.NonSpacingMark or
        UnicodeCategory.SpacingCombiningMark or
        UnicodeCategory.EnclosingMark or
        UnicodeCategory.DecimalDigitNumber or
        UnicodeCategory.LetterNumber or
        UnicodeCategory.ConnectorPunctuation => true,
        _ => false,
    };
}
