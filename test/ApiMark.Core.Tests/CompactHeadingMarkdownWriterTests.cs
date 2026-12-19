using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using Xunit;

namespace ApiMark.Core.Tests;

/// <summary>
///     Verifies <see cref="CompactHeadingMarkdownWriter"/>: headings up to the maximum level pass
///     through, deeper headings become anchored bold entries with GitHub-numbered ids, every other
///     call is forwarded, and disposal is passed to the wrapped writer.
/// </summary>
public sealed class CompactHeadingMarkdownWriterTests
{
    /// <summary>Validates that headings at or above the maximum level are passed through unchanged.</summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_WriteHeading_AtOrAboveMaxLevel_PassesThrough()
    {
        // Arrange: compact everything deeper than H3
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act: write headings at H1 and at the maximum level H3
        writer.WriteHeading(1, "Probe API Reference");
        writer.WriteHeading(3, "alpha");
        writer.Complete();

        // Assert: both are headings, unchanged
        MarkdownOperation[] expected = [new HeadingOperation(1, "Probe API Reference"), new HeadingOperation(3, "alpha")];
        Assert.Equal(expected, inner.Operations);
    }

    /// <summary>Validates that a heading deeper than the maximum level becomes an anchored bold entry.</summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_WriteHeading_BelowMaxLevel_WritesAnchoredBoldEntry()
    {
        // Arrange: compact everything deeper than H3
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act: write a member-level heading
        writer.WriteHeading(4, "set(int)");
        writer.Complete();

        // Assert: a paragraph with the heading's GitHub id as an explicit anchor, and no heading
        MarkdownOperation[] expected = [new ParagraphOperation("<a id=\"setint\"></a>**set(int)**")];
        Assert.Equal(expected, inner.Operations);
    }

    /// <summary>
    ///     Validates that repeated heading texts get the ids GitHub gives repeated headings:
    ///     the base id, then <c>-1</c>, then <c>-2</c>.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_WriteHeading_RepeatedText_NumbersAnchorsLikeGitHub()
    {
        // Arrange
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act: three members with the same display text, as in three classes with get()
        writer.WriteHeading(4, "get()");
        writer.WriteHeading(4, "get()");
        writer.WriteHeading(4, "get()");
        writer.Complete();

        // Assert: get, get-1, get-2
        MarkdownOperation[] expected =
        [
            new ParagraphOperation("<a id=\"get\"></a>**get()**"),
            new ParagraphOperation("<a id=\"get-1\"></a>**get()**"),
            new ParagraphOperation("<a id=\"get-2\"></a>**get()**"),
        ];
        Assert.Equal(expected, inner.Operations);
    }

    /// <summary>
    ///     Validates that a heading that is passed through still counts toward the numbering, as it
    ///     does for the renderer, so a later compacted entry with the same id is numbered past it.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_WriteHeading_PassThroughHeading_CountsTowardNumbering()
    {
        // Arrange
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act: a type heading, then its constructor whose text gives the same id
        writer.WriteHeading(3, "Widget");
        writer.WriteHeading(4, "Widget()");
        writer.Complete();

        // Assert: the constructor entry takes the next number
        Assert.Equal(new ParagraphOperation("<a id=\"widget-1\"></a>**Widget()**"), inner.Operations[1]);
    }

    /// <summary>
    ///     Validates that a heading whose own id equals one generated earlier for a repeat is numbered
    ///     past it, so the decorator never writes one id twice.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_WriteHeading_GeneratedIdTaken_SkipsToNextNumber()
    {
        // Arrange
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act: "get" twice (get, get-1), then a heading whose own id is "get-1"
        writer.WriteHeading(4, "get");
        writer.WriteHeading(4, "get");
        writer.WriteHeading(4, "get-1");
        writer.Complete();

        // Assert: the third entry is numbered past the taken id
        Assert.Equal(new ParagraphOperation("<a id=\"get-1-1\"></a>**get-1**"), inner.Operations[2]);
    }

    /// <summary>
    ///     Validates the id of an escaped .NET generic heading: the backslash escapes and punctuation
    ///     are removed and spaces become hyphens, as GitHub does for the rendered heading.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_WriteHeading_EscapedGenericText_BuildsGitHubId()
    {
        // Arrange
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act
        writer.WriteHeading(4, @"Convert\<TOut\>(Func\<T, TOut\> map)");
        writer.Complete();

        // Assert: the run-together words of the id are not dictionary words, so spell checking skips that line
        Assert.Equal(
            // textlint:disable-next-line
            new ParagraphOperation(@"<a id=""converttoutfunct-tout-map""></a>**Convert\<TOut\>(Func\<T, TOut\> map)**"),
            Assert.Single(inner.Operations));
    }

    /// <summary>
    ///     Validates that the spaces around the heading text are stripped before the id is built, as
    ///     GitHub and pandoc strip them from heading content, so the id has no leading or trailing
    ///     hyphen and the bold delimiters touch the text.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_WriteHeading_SurroundingSpaces_StrippedFromIdAndEntry()
    {
        // Arrange
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act: the same member with and without surrounding spaces and tabs
        writer.WriteHeading(4, " \tget() ");
        writer.WriteHeading(4, "get()");
        writer.Complete();

        // Assert: both count as the heading "get()", so the second is the first repeat
        MarkdownOperation[] expected =
        [
            new ParagraphOperation("<a id=\"get\"></a>**get()**"),
            new ParagraphOperation("<a id=\"get-1\"></a>**get()**"),
        ];
        Assert.Equal(expected, inner.Operations);
    }

    /// <summary>
    ///     Validates that a compacted heading of only spaces writes nothing, because the empty bold
    ///     entry would render as a thematic break.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_WriteHeading_OnlySpaces_WritesNothing()
    {
        // Arrange
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act
        writer.WriteHeading(4, "   ");
        writer.Complete();

        // Assert
        Assert.Empty(inner.Operations);
    }

    /// <summary>
    ///     Validates the id rules shared with GitHub: upper case is folded, punctuation is removed,
    ///     and hyphens, underscores, and inner spaces are kept as hyphens, underscores, and hyphens.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_WriteHeading_MixedCaseAndPunctuation_BuildsGitHubId()
    {
        // Arrange
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act
        writer.WriteHeading(4, "Try-Parse Is_Valid?");
        writer.Complete();

        // Assert: the case is folded, the question mark dropped, and the inner space made a hyphen
        Assert.Equal(
            new ParagraphOperation(@"<a id=""try-parse-is_valid""></a>**Try-Parse Is\_Valid?**"),
            Assert.Single(inner.Operations));
    }

    /// <summary>Validates that text with no id characters is written as a bold entry without an anchor.</summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_WriteHeading_NoIdCharacters_WritesBoldWithoutAnchor()
    {
        // Arrange
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act: an operator symbol keeps no character in the id
        writer.WriteHeading(4, "+=");
        writer.Complete();

        // Assert
        MarkdownOperation[] expected = [new ParagraphOperation("**+=**")];
        Assert.Equal(expected, inner.Operations);
    }

    /// <summary>
    ///     Validates that the <c>*</c> of a C++ pointer parameter is escaped in the entry text, so it
    ///     does not end the bold text, while the anchor keeps the id of the unescaped heading.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_WriteHeading_PointerParameter_EscapesAsterisk()
    {
        // Arrange
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act: the clang spelling of a pointer parameter
        writer.WriteHeading(4, "set(const char *)");
        writer.Complete();

        // Assert: the asterisk is escaped, and the id is the GitHub id of the heading
        // textlint:disable-next-line
        MarkdownOperation[] expected = [new ParagraphOperation(@"<a id=""setconst-char-""></a>**set(const char \*)**")];
        Assert.Equal(expected, inner.Operations);
    }

    /// <summary>
    ///     Validates that the <c>*</c> of an operator name and the <c>_</c> of a member name are
    ///     escaped in the entry text, while the anchor keeps the id of the unescaped heading.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_WriteHeading_OperatorAndUnderscore_EscapesDelimiters()
    {
        // Arrange
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act
        writer.WriteHeading(4, "operator*(int)");
        writer.WriteHeading(4, "operator*=(int)");
        writer.WriteHeading(4, "set_value(int)");
        writer.Complete();

        // Assert: every delimiter is escaped; the ids keep the underscore and drop the asterisk
        MarkdownOperation[] expected =
        [
            // textlint:disable-next-line
            new ParagraphOperation(@"<a id=""operatorint""></a>**operator\*(int)**"),
            // textlint:disable-next-line
            new ParagraphOperation(@"<a id=""operatorint-1""></a>**operator\*=(int)**"),
            // textlint:disable-next-line
            new ParagraphOperation(@"<a id=""set_valueint""></a>**set\_value(int)**"),
        ];
        Assert.Equal(expected, inner.Operations);
    }

    /// <summary>
    ///     Validates that text that is already escaped (generic brackets, as the .NET emitter writes
    ///     them, and an escaped asterisk) is not escaped a second time.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_WriteHeading_AlreadyEscapedText_IsNotEscapedAgain()
    {
        // Arrange
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act: the backslash escapes are part of the heading text
        writer.WriteHeading(4, @"Get\<T\>(Byte\*)");
        writer.Complete();

        // Assert: the text is written unchanged inside the delimiters
        // textlint:disable-next-line
        MarkdownOperation[] expected = [new ParagraphOperation(@"<a id=""gettbyte""></a>**Get\<T\>(Byte\*)**")];
        Assert.Equal(expected, inner.Operations);
    }

    /// <summary>
    ///     Validates that a trailing lone backslash is doubled, so it cannot escape the closing
    ///     delimiter.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_WriteHeading_TrailingBackslash_IsEscaped()
    {
        // Arrange
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act
        writer.WriteHeading(4, @"path\");
        writer.Complete();

        // Assert
        MarkdownOperation[] expected = [new ParagraphOperation(@"<a id=""path""></a>**path\\**")];
        Assert.Equal(expected, inner.Operations);
    }

    /// <summary>
    ///     Validates that a compacted level may exceed H6, because it is never written as a heading.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_WriteHeading_LevelAboveSix_IsCompacted()
    {
        // Arrange: the deepest pass-through level
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 6);

        // Act: H7, which no writer accepts as a heading
        writer.WriteHeading(7, "get()");
        writer.Complete();

        // Assert: written as an entry, without an exception
        MarkdownOperation[] expected = [new ParagraphOperation("<a id=\"get\"></a>**get()**")];
        Assert.Equal(expected, inner.Operations);
    }

    /// <summary>Validates that invalid heading arguments are rejected as by every Markdown writer.</summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_WriteHeading_InvalidArguments_Throw()
    {
        // Arrange
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act / Assert: level 0, null text, and empty text (for a compacted level) all throw
        Assert.Throws<ArgumentOutOfRangeException>(() => writer.WriteHeading(0, "get()"));
        Assert.Throws<ArgumentNullException>(() => writer.WriteHeading(4, null!));
        Assert.Throws<ArgumentException>(() => writer.WriteHeading(4, string.Empty));
        Assert.Empty(inner.Operations);
    }

    /// <summary>Validates that every other write is forwarded to the wrapped writer unchanged and in order.</summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_OtherWrites_ForwardToInner()
    {
        // Arrange
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act
        writer.WriteSignature("cpp", "int get() const;");
        writer.WriteParagraph("Gets the value.");
        writer.WriteTable(["Parameter", "Type"], [["value", "int"]]);
        writer.WriteCodeBlock("cpp", "auto v = a.get();");
        writer.WriteLink("Index", "api.md");
        writer.Complete();

        // Assert
        MarkdownOperation[] expected =
        [
            new SignatureOperation("cpp", "int get() const;"),
            new ParagraphOperation("Gets the value."),
            new TableOperation(["Parameter", "Type"], [["value", "int"]]),
            new CodeBlockOperation("cpp", "auto v = a.get();"),
            new LinkOperation("Index", "api.md"),
        ];
        Assert.Equal(expected, inner.Operations, OperationComparer.Instance);
    }

    /// <summary>
    ///     Validates that null arguments of the other writes are rejected when the write is made, not
    ///     only when the held page is written at completion.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_OtherWrites_NullArguments_Throw()
    {
        // Arrange
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act / Assert: each null argument throws at once
        Assert.Throws<ArgumentNullException>(() => writer.WriteSignature(null!, "code"));
        Assert.Throws<ArgumentNullException>(() => writer.WriteSignature("cpp", null!));
        Assert.Throws<ArgumentNullException>(() => writer.WriteParagraph(null!));
        Assert.Throws<ArgumentNullException>(() => writer.WriteTable(null!, []));
        Assert.Throws<ArgumentNullException>(() => writer.WriteTable(["Name"], null!));
        Assert.Throws<ArgumentNullException>(() => writer.WriteCodeBlock(null!, "code"));
        Assert.Throws<ArgumentNullException>(() => writer.WriteCodeBlock("cpp", null!));
        Assert.Throws<ArgumentNullException>(() => writer.WriteLink(null!, "api.md"));
        Assert.Throws<ArgumentNullException>(() => writer.WriteLink("Index", null!));
    }

    /// <summary>
    ///     Validates that disposing the decorator disposes the wrapped writer once and that later
    ///     writes throw <see cref="ObjectDisposedException"/>.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_Dispose_DisposesInnerAndRejectsFurtherWrites()
    {
        // Arrange
        var inner = new InMemoryMarkdownWriter();
        var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act: dispose twice (the second call is a no-op)
        writer.Dispose();
        writer.Dispose();

        // Assert
        Assert.True(inner.IsDisposed);
        Assert.Throws<ObjectDisposedException>(() => writer.WriteHeading(4, "get()"));
        Assert.Throws<ObjectDisposedException>(() => writer.WriteParagraph("text"));
    }

    /// <summary>
    ///     Validates that completing the decorator completes the wrapped writer, which publishes the
    ///     page, that later writes and completions throw <see cref="ObjectDisposedException"/>, and
    ///     that disposing afterwards does nothing more.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_Complete_CompletesInnerAndRejectsFurtherWrites()
    {
        // Arrange: the using declaration only guards an early failure; disposing twice is harmless
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);
        writer.WriteHeading(4, "get()");

        // Act: complete, then dispose as a using block would
        writer.Complete();
        writer.Dispose();

        // Assert
        Assert.True(inner.IsCompleted);
        Assert.Throws<ObjectDisposedException>(() => writer.WriteParagraph("text"));
        Assert.Throws<ObjectDisposedException>(writer.Complete);
    }

    /// <summary>Validates that the constructor rejects a null writer and a maximum level outside 0–6.</summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_Constructor_InvalidArguments_Throw()
    {
        // Arrange
        var inner = new InMemoryMarkdownWriter();

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => new CompactHeadingMarkdownWriter(null!, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CompactHeadingMarkdownWriter(inner, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CompactHeadingMarkdownWriter(inner, 7));
    }

    /// <summary>
    ///     Validates that the maximum-level check rejects levels outside 0 to
    ///     <see cref="CompactHeadingMarkdownWriter.MaxHeadingLevelLimit"/> and accepts both bounds.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_ValidateMaxHeadingLevel_OutOfRange_Throws()
    {
        // Act / Assert: just outside each bound throws
        Assert.Throws<ArgumentOutOfRangeException>(() => CompactHeadingMarkdownWriter.ValidateMaxHeadingLevel(-1));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CompactHeadingMarkdownWriter.ValidateMaxHeadingLevel(CompactHeadingMarkdownWriter.MaxHeadingLevelLimit + 1));

        // Act / Assert: both bounds are accepted
        CompactHeadingMarkdownWriter.ValidateMaxHeadingLevel(0);
        CompactHeadingMarkdownWriter.ValidateMaxHeadingLevel(CompactHeadingMarkdownWriter.MaxHeadingLevelLimit);
        Assert.Equal(6, CompactHeadingMarkdownWriter.MaxHeadingLevelLimit);
    }

    /// <summary>
    ///     Validates that an entry written before a heading whose text has the same slug is numbered
    ///     past that heading, because the renderer gives the heading the base id even though it comes
    ///     later on the page.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_Complete_EntryBeforeHeadingWithSameSlug_NumbersEntryPastHeading()
    {
        // Arrange: compact everything deeper than H3
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act: a member baz() of one type, then a later type Baz
        writer.WriteHeading(3, "Alpha");
        writer.WriteHeading(4, "baz()");
        writer.WriteHeading(3, "Baz");
        writer.Complete();

        // Assert: the type heading keeps the base id baz, so the earlier entry takes baz-1
        MarkdownOperation[] expected =
        [
            new HeadingOperation(3, "Alpha"),
            new ParagraphOperation("<a id=\"baz-1\"></a>**baz()**"),
            new HeadingOperation(3, "Baz"),
        ];
        Assert.Equal(expected, inner.Operations);
    }

    /// <summary>
    ///     Validates that disposing the decorator without completing it writes nothing to the wrapped
    ///     writer, does not complete it, and disposes it, so no page is published.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_Dispose_WithoutComplete_PublishesNothing()
    {
        // Arrange
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);
        writer.WriteHeading(3, "Widget");
        writer.WriteHeading(4, "get()");
        writer.WriteParagraph("Gets the value.");

        // Act: dispose as an exception unwinding out of an emitter would
        writer.Dispose();

        // Assert: the held page is discarded and the wrapped writer is disposed, not completed
        Assert.Empty(inner.Operations);
        Assert.False(inner.IsCompleted);
        Assert.True(inner.IsDisposed);
    }

    /// <summary>
    ///     Validates that a held write the wrapped writer rejects surfaces at completion, that the page
    ///     is not published, that the decorator then accepts no further writes, and that disposing it
    ///     disposes the wrapped writer.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_Complete_InnerRejectsQueuedWrite_ThrowsAndDisposeDisposesInner()
    {
        // Arrange: a table whose row has fewer cells than headers, which only the wrapped writer checks
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);
        writer.WriteHeading(4, "get()");
        writer.WriteTable(["Parameter", "Type"], [["value"]]);

        // Act / Assert: completion throws the wrapped writer's argument exception
        Assert.Throws<ArgumentException>(writer.Complete);

        // Assert: nothing is published, the decorator is closed, and disposal reaches the wrapped writer
        Assert.False(inner.IsCompleted);
        Assert.Throws<ObjectDisposedException>(() => writer.WriteParagraph("text"));
        Assert.Throws<ObjectDisposedException>(writer.Complete);
        writer.Dispose();
        Assert.True(inner.IsDisposed);
    }

    /// <summary>
    ///     Validates that a table is copied when it is written, so changes the caller makes to its
    ///     arrays before completion do not reach the page.
    /// </summary>
    [Fact]
    public void CompactHeadingMarkdownWriter_WriteTable_ArraysChangedAfterCall_WritesTableAsPassed()
    {
        // Arrange
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);
        string[] headers = ["Parameter", "Type"];
        string[] row = ["value", "int"];

        // Act: write the table, then change both arrays before completing
        writer.WriteTable(headers, [row]);
        headers[0] = "Changed";
        row[1] = "long";
        writer.Complete();

        // Assert: the table is written as it was passed
        MarkdownOperation[] expected = [new TableOperation(["Parameter", "Type"], [["value", "int"]])];
        Assert.Equal(expected, inner.Operations, OperationComparer.Instance);
    }

    /// <summary>
    ///     Validates the system-level guarantee of a compact page: every heading id a renderer assigns
    ///     and every explicit anchor id on the page are distinct, and each anchor id is the slug of its
    ///     entry text, numbered when taken. An independent GitHub slugger in this test is the oracle.
    /// </summary>
    [Fact]
    public void ApiMarkCore_CompactPage_HeadingsAndAnchors_AllIdsUnique()
    {
        // Arrange: a page whose member names repeat each other and later type and namespace names
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);

        // Act: write the page as a single-file emitter does, then complete it
        writer.WriteHeading(1, "Probe API Reference");
        writer.WriteHeading(2, "probe");
        writer.WriteHeading(3, "Alpha");
        writer.WriteHeading(4, "beta()");
        writer.WriteHeading(4, "get()");
        writer.WriteHeading(4, "Probe");
        writer.WriteHeading(3, "Beta");
        writer.WriteHeading(4, "get()");
        writer.WriteHeading(3, "Get");
        writer.WriteHeading(3, "Beta");
        writer.Complete();

        // Assert: number the headings as a renderer does (headings only, page order), then check that
        // no anchor takes a heading id or another anchor's id, and that each anchor derives from its text
        var rendererCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var ids = new List<string>();
        var anchors = new List<(string Id, string Text)>();
        foreach (var operation in inner.Operations)
        {
            switch (operation)
            {
                case HeadingOperation heading:
                    ids.Add(OracleNumber(rendererCounts, OracleSlug(heading.Text)));
                    break;

                case ParagraphOperation paragraph when paragraph.Text.StartsWith("<a id=\"", StringComparison.Ordinal):
                    var idEnd = paragraph.Text.IndexOf('"', 7);
                    var anchorId = paragraph.Text[7..idEnd];
                    var entryText = paragraph.Text[(paragraph.Text.IndexOf("**", StringComparison.Ordinal) + 2)..^2];
                    anchors.Add((anchorId, entryText));
                    break;
            }
        }

        Assert.Equal(4, anchors.Count);
        ids.AddRange(anchors.Select(a => a.Id));
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.All(anchors, a => Assert.Matches($"^{OracleSlug(a.Text)}(-[0-9]+)?$", a.Id));
    }

    /// <summary>
    ///     Test oracle: the GitHub slug of ASCII heading text, written independently of the code under test.
    /// </summary>
    /// <param name="text">Heading or entry text.</param>
    /// <returns>The lower-cased text with letters, digits, <c>-</c>, and <c>_</c> kept and spaces as hyphens.</returns>
    private static string OracleSlug(string text) =>
        string.Concat(text.Trim().ToLowerInvariant()
            .Where(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ')
            .Select(c => c == ' ' ? '-' : c));

    /// <summary>
    ///     Test oracle: numbers a repeated slug the way a renderer numbers repeated headings.
    /// </summary>
    /// <param name="counts">The renderer's table of ids seen so far.</param>
    /// <param name="slug">The base id.</param>
    /// <returns>The base id the first time, then <c>-1</c>, <c>-2</c>, and so on, skipping taken ids.</returns>
    private static string OracleNumber(Dictionary<string, int> counts, string slug)
    {
        var id = slug;
        while (counts.ContainsKey(id))
        {
            counts[slug]++;
            id = $"{slug}-{counts[slug]}";
        }

        counts[id] = 0;
        return id;
    }

    /// <summary>
    ///     Compares recorded operations by value, including the contents of table rows, which record
    ///     equality compares by reference.
    /// </summary>
    private sealed class OperationComparer : IEqualityComparer<MarkdownOperation>
    {
        /// <summary>The shared instance.</summary>
        public static readonly OperationComparer Instance = new();

        /// <inheritdoc/>
        public bool Equals(MarkdownOperation? x, MarkdownOperation? y) => (x, y) switch
        {
            (TableOperation a, TableOperation b) =>
                a.Headers.SequenceEqual(b.Headers) &&
                a.Rows.Count == b.Rows.Count &&
                a.Rows.Zip(b.Rows).All(pair => pair.First.SequenceEqual(pair.Second)),
            _ => object.Equals(x, y),
        };

        /// <inheritdoc/>
        public int GetHashCode(MarkdownOperation obj) => obj.GetType().GetHashCode();
    }
}
