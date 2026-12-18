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
