using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using Xunit;

namespace ApiMark.Core.Tests;

/// <summary>
///     Verifies <see cref="PageAnchorAllocator"/>: GitHub (github-slugger) slugs, renderer numbering of
///     repeated headings, anchors numbered past every heading and earlier anchor, the empty-slug rules,
///     and the heading-before-anchor usage rule.
/// </summary>
public sealed class PageAnchorAllocatorTests
{
    /// <summary>
    ///     Validates the basic slug rules: upper case is folded, punctuation is removed, and hyphens,
    ///     underscores, and inner spaces are kept as hyphens, underscores, and hyphens.
    /// </summary>
    [Fact]
    public void PageAnchorAllocator_Slug_MixedCaseAndPunctuation_ReturnsGitHubSlug()
    {
        // Act
        var slug = PageAnchorAllocator.Slug("Try-Parse Is_Valid?");

        // Assert: the case is folded, the question mark dropped, and the inner space made a hyphen
        Assert.Equal("try-parse-is_valid", slug);
    }

    /// <summary>
    ///     Validates that the slug of Markdown-escaped text equals the slug of the raw text it renders,
    ///     because the backslashes and the escaped punctuation are removed and an escaped underscore is
    ///     kept.
    /// </summary>
    [Fact]
    public void PageAnchorAllocator_Slug_BackslashEscapedText_EqualsSlugOfRawText()
    {
        // Act: the raw and escaped spellings of the same C++ heading
        var raw = PageAnchorAllocator.Slug(@"int* operator*(int* a, Box<T> _b) \x");
        var escaped = PageAnchorAllocator.Slug(@"int\* operator\*(int\* a, Box\<T\> \_b) \\x");

        // Assert
        // textlint:disable-next-line
        Assert.Equal("int-operatorint-a-boxt-_b-x", raw);
        Assert.Equal(raw, escaped);
    }

    /// <summary>
    ///     Validates that the spaces and tabs around the text are stripped, as CommonMark strips them from
    ///     heading content, so the slug has no leading or trailing hyphen, while an inner tab is removed.
    /// </summary>
    [Fact]
    public void PageAnchorAllocator_Slug_SurroundingSpacesAndTabs_AreStripped()
    {
        // Act
        var slug = PageAnchorAllocator.Slug(" \tget\tvalue() \t");

        // Assert: no hyphen at either end; the inner tab is a control character and is removed
        // textlint:disable-next-line
        Assert.Equal("getvalue", slug);
    }

    /// <summary>
    ///     Validates the Unicode character classes of github-slugger: letters (including non-Latin
    ///     letters), combining marks, letter numbers, and connector punctuation are kept; symbols,
    ///     other numbers, and non-breaking spaces are removed.
    /// </summary>
    [Fact]
    public void PageAnchorAllocator_Slug_UnicodeMarksAndSymbols_KeepsLettersMarksAndDigits()
    {
        // Act: Greek letters, e + combining acute, Roman numeral two (letter number), U+203F
        // (connector punctuation), superscript two (other number), copyright (symbol), and a
        // non-breaking space (separator)
        var slug = PageAnchorAllocator.Slug("\u0391\u03b2 e\u0301\u2161\u203f\u00b2\u00a9\u00a0x");

        // Assert: lower-cased Greek, the mark, the lower-cased numeral, and U+203F are kept
        Assert.Equal("\u03b1\u03b2-e\u0301\u2171\u203fx", slug);
    }

    /// <summary>
    ///     Validates that the symbols with the Unicode Alphabetic property (circled, squared, negative
    ///     circled, and negative squared Latin letters), which github-slugger keeps, are kept, while a
    ///     neighboring symbol without it is removed.
    /// </summary>
    [Fact]
    public void PageAnchorAllocator_Slug_AlphabeticSymbols_AreKept()
    {
        // Act: circled capital A (lower-cased to circled small a), circled small z, squared A,
        // negative circled Z, negative squared A, and circled digit one (other number, not Alphabetic)
        var slug = PageAnchorAllocator.Slug("\u24b6\u24e9\U0001F130\U0001F169\U0001F170\u2460");

        // Assert: every Alphabetic symbol is kept and the circled digit is removed
        Assert.Equal("\u24d0\u24e9\U0001F130\U0001F169\U0001F170", slug);
    }

    /// <summary>
    ///     Validates that a capital I with dot above is lower-cased as JavaScript does, to i followed
    ///     by a combining dot above, rather than kept upper-case.
    /// </summary>
    [Fact]
    public void PageAnchorAllocator_Slug_CapitalIWithDotAbove_LowerCasesLikeJavaScript()
    {
        // Act / Assert
        Assert.Equal("i\u0307d", PageAnchorAllocator.Slug("\u0130D"));
    }

    /// <summary>Validates that text with no id character gives an empty slug.</summary>
    [Fact]
    public void PageAnchorAllocator_Slug_NoIdCharacters_ReturnsEmpty()
    {
        // Act / Assert: an operator symbol keeps no character
        Assert.Equal(string.Empty, PageAnchorAllocator.Slug("+="));
    }

    /// <summary>
    ///     Validates that a heading is numbered by the id of the text it renders: an escaped heading takes
    ///     the id of its raw text (backslashes dropped, underscores and hyphens kept), so the raw text added
    ///     after it is numbered as a repeat.
    /// </summary>
    [Fact]
    public void PageAnchorAllocator_AddHeading_EscapedAndRawText_ShareIdAndNumber()
    {
        // Arrange
        var allocator = new PageAnchorAllocator();

        // Act: the escaped and the raw spelling of one .NET heading, then an escaped heading with a hyphen
        var escaped = allocator.AddHeading(@"\_\_Reset\_\_(List\<int\>)");
        var raw = allocator.AddHeading("__Reset__(List<int>)");
        var hyphen = allocator.AddHeading(@"\_\_init\_\_ - x");

        // Assert
        // textlint:disable-next-line
        Assert.Equal("__reset__listint", escaped);
        // textlint:disable-next-line
        Assert.Equal("__reset__listint-1", raw);
        Assert.Equal("__init__---x", hyphen);
    }

    /// <summary>
    ///     Validates that the slug is idempotent: the slug of an id is the id itself, so an id can be passed
    ///     back as anchor text unchanged.
    /// </summary>
    [Fact]
    public void PageAnchorAllocator_Slug_OfSlug_IsUnchanged()
    {
        // Arrange: a slug holding a hyphen, an underscore, a mark, and a lower-cased letter number
        var slug = PageAnchorAllocator.Slug("Get_Value - \u0130\u216B()");

        // Act
        var again = PageAnchorAllocator.Slug(slug);

        // Assert
        Assert.Equal(slug, again);
    }

    /// <summary>
    ///     Validates that repeated heading texts get the ids GitHub gives repeated headings:
    ///     the base id, then <c>-1</c>, then <c>-2</c>.
    /// </summary>
    [Fact]
    public void PageAnchorAllocator_AddHeading_RepeatedText_NumbersLikeGitHub()
    {
        // Arrange
        var allocator = new PageAnchorAllocator();

        // Act
        var first = allocator.AddHeading("get()");
        var second = allocator.AddHeading("Get");
        var third = allocator.AddHeading("get()");

        // Assert
        Assert.Equal(["get", "get-1", "get-2"], [first, second, third]);
    }

    /// <summary>
    ///     Validates that a heading whose own id equals one generated earlier for a repeat is numbered
    ///     past it, as github-slugger numbers it.
    /// </summary>
    [Fact]
    public void PageAnchorAllocator_AddHeading_GeneratedIdTaken_SkipsToNextNumber()
    {
        // Arrange
        var allocator = new PageAnchorAllocator();

        // Act: "get" twice (get, get-1), then a heading whose own id is "get-1"
        allocator.AddHeading("get");
        allocator.AddHeading("get");
        var third = allocator.AddHeading("get-1");

        // Assert
        Assert.Equal("get-1-1", third);
    }

    /// <summary>
    ///     Validates that a heading with an empty slug is numbered like any other, as github-slugger
    ///     does: the empty id first, then <c>-1</c>.
    /// </summary>
    [Fact]
    public void PageAnchorAllocator_AddHeading_EmptySlug_NumbersFromEmpty()
    {
        // Arrange
        var allocator = new PageAnchorAllocator();

        // Act
        var first = allocator.AddHeading("+=");
        var second = allocator.AddHeading("-=");

        // Assert: "-=" keeps its hyphen, so its slug is "-", distinct from the empty id
        Assert.Equal(string.Empty, first);
        Assert.Equal("-", second);
        Assert.Equal("-1", allocator.AddHeading("*"));
    }

    /// <summary>
    ///     Validates that an anchor whose slug equals the id of a heading is numbered past it, even when
    ///     the anchor stands before the heading on the page.
    /// </summary>
    [Fact]
    public void PageAnchorAllocator_AddAnchor_SlugOfHeading_NumberedPastHeading()
    {
        // Arrange: the page has a heading Baz (added first, as the usage rule requires)
        var allocator = new PageAnchorAllocator();
        var heading = allocator.AddHeading("Baz");

        // Act: an anchor for the member baz()
        var anchor = allocator.AddAnchor("baz()");

        // Assert
        Assert.Equal("baz", heading);
        Assert.Equal("baz-1", anchor);
    }

    /// <summary>
    ///     Validates that repeated anchors are numbered past every heading id and every earlier anchor id.
    /// </summary>
    [Fact]
    public void PageAnchorAllocator_AddAnchor_RepeatedText_NumberedPastHeadingsAndEarlierAnchors()
    {
        // Arrange: two headings take get and get-1
        var allocator = new PageAnchorAllocator();
        allocator.AddHeading("Get");
        allocator.AddHeading("Get");

        // Act: three anchors for get()
        var anchors = new[] { allocator.AddAnchor("get()"), allocator.AddAnchor("get()"), allocator.AddAnchor("Get") };

        // Assert
        Assert.Equal(["get-2", "get-3", "get-4"], anchors);
    }

    /// <summary>
    ///     Validates that an anchor with an empty slug returns the empty id, which means that no anchor is
    ///     written, and takes no part in the numbering.
    /// </summary>
    [Fact]
    public void PageAnchorAllocator_AddAnchor_EmptySlug_ReturnsEmptyAndRecordsNothing()
    {
        // Arrange
        var allocator = new PageAnchorAllocator();

        // Act: two anchors with empty slugs
        var first = allocator.AddAnchor("+=");
        var second = allocator.AddAnchor("*");

        // Assert: both are empty, not numbered
        Assert.Equal(string.Empty, first);
        Assert.Equal(string.Empty, second);
    }

    /// <summary>
    ///     Validates that a heading added after an anchor is rejected, because the renderer could give it
    ///     an id the anchor already holds.
    /// </summary>
    [Fact]
    public void PageAnchorAllocator_AddHeading_AfterAddAnchor_ThrowsInvalidOperationException()
    {
        // Arrange
        var allocator = new PageAnchorAllocator();
        allocator.AddHeading("Alpha");
        allocator.AddAnchor("beta()");

        // Act / Assert
        Assert.Throws<InvalidOperationException>(() => allocator.AddHeading("Beta"));
    }

    /// <summary>Validates that every method rejects null text.</summary>
    [Fact]
    public void PageAnchorAllocator_Methods_NullText_ThrowArgumentNullException()
    {
        // Arrange
        var allocator = new PageAnchorAllocator();

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => PageAnchorAllocator.Slug(null!));
        Assert.Throws<ArgumentNullException>(() => allocator.AddHeading(null!));
        Assert.Throws<ArgumentNullException>(() => allocator.AddAnchor(null!));
    }

    // =========================================================================
    // Property tests: invariants checked over many generated inputs
    // =========================================================================

    /// <summary>The number of generated inputs each property test checks.</summary>
    private const int PropertyIterations = 1000;

    /// <summary>The number of generated pages the numbering property tests check.</summary>
    private const int PageIterations = 300;

    /// <summary>
    ///     The fragments of generated heading text: case pairs, spaces and tabs, hyphens and underscores,
    ///     characters with unusual lower-case mappings or categories, and punctuation that slugs remove.
    /// </summary>
    private static readonly string[] HeadingFragments =
    [
        "Get", "get", "A B", "a  b", " ", "\t", "-", "_", "--", "\u0130", "\u03A3", "\u03C2", "\u24B6", "\U0001F130",
        "\U0001F600", "1", "\u216B", "\u00B9", "e\u0301", "\u200B", "\u00A0", "&", "#", "\\", ".", "(", ")", "<T>",
        "operator()", "\u65E5\u672C", "\u01C5", "ABC", "-1", "-2",
    ];

    /// <summary>A small pool of heading and anchor texts whose slugs collide, so that the numbering is exercised.</summary>
    private static readonly string[] CollidingTexts =
    [
        "Get", "get", "GET", "Get 1", "get-1", "Get-1", "Get-2", "", " ", "#", "a", "a-1", "a-2", "A", "-1", "-", "a b",
    ];

    /// <summary>
    ///     Validates, over generated text, that a slug keeps only hyphens and the characters github-slugger keeps
    ///     (letters, marks, decimal digits, letter numbers, connector punctuation, and the Alphabetic symbols),
    ///     that it is idempotent, and that it ignores surrounding spaces and tabs.
    /// </summary>
    [Fact]
    public void PageAnchorAllocator_Slug_RandomText_KeepsOnlyIdCharactersAndIsIdempotent()
    {
        // Arrange
        var random = new RandomText(181_006);

        for (var iteration = 0; iteration < PropertyIterations; iteration++)
        {
            var text = random.NextString(HeadingFragments, 12);
            var padded = random.Pick(Padding) + text + random.Pick(Padding);

            // Act
            var slug = PageAnchorAllocator.Slug(text);

            // Assert
            var input = random.Describe(iteration, text);
            foreach (var rune in slug.EnumerateRunes())
            {
                Assert.True(IsDocumentedIdRune(rune), $"Character U+{rune.Value:X4} kept in the slug for {input}");
                Assert.False(rune.IsAscii && char.IsAsciiLetterUpper((char)rune.Value), $"Upper case in the slug for {input}");
            }

            Assert.True(PageAnchorAllocator.Slug(slug) == slug, $"The slug is not idempotent for {input}");
            Assert.True(PageAnchorAllocator.Slug(padded) == slug, $"Padding changed the slug for {input}");
        }
    }

    /// <summary>
    ///     Validates, over generated pages, that every heading id and every non-empty anchor id is unique; that
    ///     each id is the slug of its text or the slug followed by <c>-</c> and a positive number; that an anchor
    ///     id is empty exactly when its slug is; and that the same sequence on a new page gives the same ids.
    /// </summary>
    [Fact]
    public void PageAnchorAllocator_AddHeadingThenAnchor_RandomSequence_IdsAreUniqueNumberedAndDeterministic()
    {
        // Arrange
        var random = new RandomText(181_007);

        for (var iteration = 0; iteration < PageIterations; iteration++)
        {
            var headings = Enumerable.Range(0, random.Next(0, 13)).Select(_ => NextPageText(random)).ToList();
            var anchors = Enumerable.Range(0, random.Next(0, 9)).Select(_ => NextPageText(random)).ToList();

            // Act: allocate the page twice
            var ids = AllocatePage(headings, anchors);
            var again = AllocatePage(headings, anchors);

            // Assert
            var input = random.Describe(iteration, string.Join(" | ", headings) + " || " + string.Join(" | ", anchors));
            var taken = new HashSet<string>(StringComparer.Ordinal);
            var texts = headings.Concat(anchors).ToList();
            for (var index = 0; index < ids.Count; index++)
            {
                var id = ids[index];
                var slug = PageAnchorAllocator.Slug(texts[index]);
                var isAnchor = index >= headings.Count;
                Assert.True(IsSlugOrNumberedSlug(id, slug), $"Id '{id}' is not built from slug '{slug}' for {input}");
                if (isAnchor && id.Length == 0)
                {
                    Assert.True(slug.Length == 0, $"An empty anchor id for a non-empty slug for {input}");
                    continue;
                }

                Assert.True(!isAnchor || slug.Length > 0, $"A non-empty anchor id for an empty slug for {input}");
                Assert.True(taken.Add(id), $"Id '{id}' is given twice for {input}");
            }

            Assert.True(ids.SequenceEqual(again), $"A new page gave different ids for {input}");
        }
    }

    /// <summary>
    ///     Validates, over generated pages, that adding a heading after any anchor, including an anchor whose id
    ///     is empty, throws <see cref="InvalidOperationException"/>.
    /// </summary>
    [Fact]
    public void PageAnchorAllocator_AddHeading_AfterRandomAnchor_ThrowsInvalidOperationException()
    {
        // Arrange
        var random = new RandomText(181_008);

        for (var iteration = 0; iteration < PageIterations; iteration++)
        {
            var allocator = new PageAnchorAllocator();
            for (var heading = random.Next(0, 4); heading > 0; heading--)
            {
                allocator.AddHeading(NextPageText(random));
            }

            allocator.AddAnchor(NextPageText(random));

            // Act / Assert
            var text = NextPageText(random);
            Assert.Throws<InvalidOperationException>(() => allocator.AddHeading(text));
        }
    }

    /// <summary>The padding the slug ignores: spaces and tabs around the heading content.</summary>
    private static readonly string[] Padding = ["", " ", "\t", "  \t ", "\t\t"];

    /// <summary>
    ///     Builds the text of a generated heading or anchor: usually one that collides with others, sometimes a
    ///     random one.
    /// </summary>
    /// <param name="random">The generator.</param>
    /// <returns>The text.</returns>
    private static string NextPageText(RandomText random) =>
        random.Chance(75) ? random.Pick(CollidingTexts) : random.NextString(HeadingFragments, 4);

    /// <summary>
    ///     Allocates the ids of one page: every heading first, then every anchor, as the usage rule requires.
    /// </summary>
    /// <param name="headings">The heading texts, in page order.</param>
    /// <param name="anchors">The anchor texts, in page order.</param>
    /// <returns>The heading ids followed by the anchor ids.</returns>
    private static List<string> AllocatePage(List<string> headings, List<string> anchors)
    {
        var allocator = new PageAnchorAllocator();
        var ids = headings.Select(allocator.AddHeading).ToList();
        ids.AddRange(anchors.Select(allocator.AddAnchor));
        return ids;
    }

    /// <summary>
    ///     Determines whether an id is a slug, or the slug followed by <c>-</c> and a positive decimal number.
    /// </summary>
    /// <param name="id">The id.</param>
    /// <param name="slug">The slug of the text the id was given for.</param>
    /// <returns>True when the id is built from the slug as the numbering rule states.</returns>
    private static bool IsSlugOrNumberedSlug(string id, string slug)
    {
        if (id == slug)
        {
            return true;
        }

        if (!id.StartsWith(slug + "-", StringComparison.Ordinal))
        {
            return false;
        }

        var number = id[(slug.Length + 1)..];
        return number.Length > 0 && number[0] != '0' && number.All(char.IsAsciiDigit);
    }

    /// <summary>
    ///     The documented set of characters a slug keeps, written independently of the allocator: the hyphen,
    ///     letters, marks, decimal digits, letter numbers, connector punctuation, and the circled, squared,
    ///     negative circled, and negative squared Latin letters.
    /// </summary>
    /// <param name="rune">A character of a slug.</param>
    /// <returns>True when the character may appear in a slug.</returns>
    private static bool IsDocumentedIdRune(System.Text.Rune rune)
    {
        if (rune.Value == '-')
        {
            return true;
        }

        var category = System.Text.Rune.GetUnicodeCategory(rune);
        var kept = category is System.Globalization.UnicodeCategory.UppercaseLetter
            or System.Globalization.UnicodeCategory.LowercaseLetter
            // textlint:disable-next-line
            or System.Globalization.UnicodeCategory.TitlecaseLetter
            or System.Globalization.UnicodeCategory.ModifierLetter
            or System.Globalization.UnicodeCategory.OtherLetter
            or System.Globalization.UnicodeCategory.NonSpacingMark
            or System.Globalization.UnicodeCategory.SpacingCombiningMark
            or System.Globalization.UnicodeCategory.EnclosingMark
            or System.Globalization.UnicodeCategory.DecimalDigitNumber
            or System.Globalization.UnicodeCategory.LetterNumber
            or System.Globalization.UnicodeCategory.ConnectorPunctuation;
        return kept || rune.Value is (>= 0x24B6 and <= 0x24E9) or (>= 0x1F130 and <= 0x1F149)
            or (>= 0x1F150 and <= 0x1F169) or (>= 0x1F170 and <= 0x1F189);
    }
}
