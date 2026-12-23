// cspell:ignore FEFF Überblick Grüße Zürich
using System.Text;
using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using DemaConsulting.FileScope;
using Xunit;

namespace ApiMark.Core.Tests;

/// <summary>
///     Verifies <see cref="MarkdownFragment"/>: a user-written Markdown document is split into its
///     outline headings and text, its headings are written below the page heading with their relative
///     levels kept and clamped at level 6, and code blocks, raw HTML, and container text are kept.
/// </summary>
public sealed class MarkdownFragmentTests
{
    /// <summary>Parses <paramref name="markdown"/> and writes it at <paramref name="top"/> into an in-memory writer.</summary>
    /// <param name="markdown">The document to write.</param>
    /// <param name="top">The level of the shallowest heading.</param>
    /// <returns>The operations written.</returns>
    private static IReadOnlyList<MarkdownOperation> WriteFragment(string markdown, int top)
    {
        var writer = new InMemoryMarkdownWriter();
        MarkdownFragment.Parse(markdown).Write(writer, top);
        return writer.Operations;
    }

    /// <summary>Validates that ATX headings move to the target level and keep their offsets.</summary>
    [Fact]
    public void MarkdownFragment_Write_AtxHeadings_DemotedRelativeToTopLevel()
    {
        // Arrange: a README-style document starting at #
        const string markdown = "# Widgets\n\nIntro.\n\n## Usage\n\nCall it.\n\n### Details\n\nMore.";

        // Act: write it with its top heading at level 2
        var operations = WriteFragment(markdown, 2);

        // Assert: # → ##, ## → ###, ### → ####, text kept between them
        MarkdownOperation[] expected =
        [
            new HeadingOperation(2, "Widgets"),
            new ParagraphOperation("Intro."),
            new HeadingOperation(3, "Usage"),
            new ParagraphOperation("Call it."),
            new HeadingOperation(4, "Details"),
            new ParagraphOperation("More."),
        ];
        Assert.Equal(expected, operations);
    }

    /// <summary>Validates that a document whose shallowest heading is ## maps that heading to the target.</summary>
    [Fact]
    public void MarkdownFragment_Write_ShallowestIsH2_MapsToTarget()
    {
        // Arrange: a document that starts at ## and skips a level
        const string markdown = "## Overview\n\n#### Deep";

        // Act: write it with its top heading at level 3
        var operations = WriteFragment(markdown, 3);

        // Assert: ## → ###, #### → ##### (the skipped level is kept as an offset)
        MarkdownOperation[] expected = [new HeadingOperation(3, "Overview"), new HeadingOperation(5, "Deep")];
        Assert.Equal(expected, operations);
    }

    /// <summary>Validates that headings that would pass level 6 are clamped at level 6.</summary>
    [Fact]
    public void MarkdownFragment_Write_DeepHeadings_ClampedAtSix()
    {
        // Arrange: every heading level 1 to 6
        const string markdown = "# a\n## b\n### c\n#### d\n##### e\n###### f";

        // Act: write it with its top heading at level 2
        var operations = WriteFragment(markdown, 2);

        // Assert: 2, 3, 4, 5, 6, 6
        Assert.Equal(new[] { 2, 3, 4, 5, 6, 6 }, operations.Cast<HeadingOperation>().Select(h => h.Level));
    }

    /// <summary>Validates that a target level past 6 writes every heading at level 6.</summary>
    [Fact]
    public void MarkdownFragment_Write_TopLevelPastSix_ClampedAtSix()
    {
        // Arrange / Act: two headings written with a target past the deepest level
        var operations = WriteFragment("# a\n## b", 7);

        // Assert: both clamped at 6
        Assert.Equal(new[] { 6, 6 }, operations.Cast<HeadingOperation>().Select(h => h.Level));
    }

    /// <summary>Validates that a target level below 1 is rejected.</summary>
    [Fact]
    public void MarkdownFragment_Write_TopLevelBelowOne_Throws()
    {
        // Arrange
        var fragment = MarkdownFragment.Parse("# a");

        // Act / Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => fragment.Write(new InMemoryMarkdownWriter(), 0));
    }

    /// <summary>Validates that a null writer is rejected.</summary>
    [Fact]
    public void MarkdownFragment_Write_NullWriter_Throws()
    {
        // Arrange
        var fragment = MarkdownFragment.Parse("text");

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => fragment.Write(null!, 2));
    }

    /// <summary>Validates that a null document is rejected.</summary>
    [Fact]
    public void MarkdownFragment_Parse_Null_Throws()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => MarkdownFragment.Parse(null!));
    }

    /// <summary>Validates that setext headings are level 1 (===) and level 2 (---).</summary>
    [Fact]
    public void MarkdownFragment_Write_SetextEqualsAndDash_BecomeLevels1And2()
    {
        // Arrange
        const string markdown = "Title\n=====\n\nIntro.\n\nSection\n-------\n\nBody.";

        // Act
        var operations = WriteFragment(markdown, 2);

        // Assert: === → 2, --- → 3, as ATX headings with the paragraph text
        MarkdownOperation[] expected =
        [
            new HeadingOperation(2, "Title"),
            new ParagraphOperation("Intro."),
            new HeadingOperation(3, "Section"),
            new ParagraphOperation("Body."),
        ];
        Assert.Equal(expected, operations);
    }

    /// <summary>Validates that a multi-line setext heading is joined with single spaces.</summary>
    [Fact]
    public void MarkdownFragment_Write_MultiLineSetext_JoinedWithSpaces()
    {
        // Arrange: a two-line paragraph over ===, after some text and a blank line
        const string markdown = "Before.\n\nFirst line\n  second line\n===";

        // Act
        var operations = WriteFragment(markdown, 2);

        // Assert
        MarkdownOperation[] expected = [new ParagraphOperation("Before."), new HeadingOperation(2, "First line second line")];
        Assert.Equal(expected, operations);
    }

    /// <summary>Validates that a setext heading ending in a # run keeps the run as text.</summary>
    [Fact]
    public void MarkdownFragment_Write_SetextTextEndingWithHash_KeepsHash()
    {
        // Act: "Issue #" would lose its # as an ATX closing sequence
        var operations = WriteFragment("Issue #\n---", 2);

        // Assert: the run gets a backslash, so it renders
        Assert.Equal(new MarkdownOperation[] { new HeadingOperation(2, @"Issue \#") }, operations);
    }

    /// <summary>Validates that --- after a blank line is a thematic break, not a heading.</summary>
    [Fact]
    public void MarkdownFragment_Write_DashesAfterBlankLine_ThematicBreakKept()
    {
        // Act
        var operations = WriteFragment("Text.\n\n---\n\nMore.", 2);

        // Assert: one text block, unchanged
        Assert.Equal(new MarkdownOperation[] { new ParagraphOperation("Text.\n\n---\n\nMore.") }, operations);
    }

    /// <summary>Validates that --- right after an ATX heading is a thematic break.</summary>
    [Fact]
    public void MarkdownFragment_Write_DashesAfterAtxHeading_ThematicBreakKept()
    {
        // Act
        var operations = WriteFragment("# Title\n---\nText.", 2);

        // Assert: the heading, then the break and the text unchanged
        Assert.Equal(new MarkdownOperation[] { new HeadingOperation(2, "Title"), new ParagraphOperation("---\nText.") }, operations);
    }

    /// <summary>Validates that # lines inside backtick and tilde fences are not headings.</summary>
    [Fact]
    public void MarkdownFragment_Write_HashLinesInBacktickAndTildeFences_Unchanged()
    {
        // Arrange
        const string markdown = "# Usage\n\n```bash\n# install\ndotnet add package X\n```\n\n~~~\n## not a heading\n~~~";

        // Act
        var operations = WriteFragment(markdown, 2);

        // Assert: only the real heading; both fences kept exactly
        MarkdownOperation[] expected =
        [
            new HeadingOperation(2, "Usage"),
            new ParagraphOperation("```bash\n# install\ndotnet add package X\n```\n\n~~~\n## not a heading\n~~~"),
        ];
        Assert.Equal(expected, operations);
    }

    /// <summary>Validates that an unclosed fence runs to the end of the document.</summary>
    [Fact]
    public void MarkdownFragment_Write_UnclosedFence_RestIsCode()
    {
        // Act
        var operations = WriteFragment("```\n# code\n## more code", 2);

        // Assert: no heading
        Assert.Equal(new MarkdownOperation[] { new ParagraphOperation("```\n# code\n## more code") }, operations);
    }

    /// <summary>Validates that a fence in a list item hides its # lines.</summary>
    [Fact]
    public void MarkdownFragment_Write_FenceInListItem_Unchanged()
    {
        // Arrange
        const string markdown = "- Step one:\n\n  ```sh\n  # comment\n  ```";

        // Act
        var operations = WriteFragment(markdown, 2);

        // Assert
        Assert.Equal(new MarkdownOperation[] { new ParagraphOperation(markdown) }, operations);
    }

    /// <summary>Validates that indented code is never a heading.</summary>
    [Fact]
    public void MarkdownFragment_Write_IndentedCode_Unchanged()
    {
        // Arrange
        const string markdown = "Text.\n\n    # not a heading\n    ===";

        // Act
        var operations = WriteFragment(markdown, 2);

        // Assert
        Assert.Equal(new MarkdownOperation[] { new ParagraphOperation(markdown) }, operations);
    }

    /// <summary>Validates that heading syntax in a block quote or a list item is escaped to text.</summary>
    [Fact]
    public void MarkdownFragment_Write_HeadingInBlockQuoteOrListItem_EscapedToText()
    {
        // Arrange
        const string markdown = "> # Quoted\n\n- ## Listed\n\n- item\n---";

        // Act
        var operations = WriteFragment(markdown, 2);

        // Assert: no headings; each gets the backslash, including --- under the list item
        Assert.Equal(new MarkdownOperation[] { new ParagraphOperation("> \\# Quoted\n\n- \\## Listed\n\n- item\n\\---") }, operations);
    }

    /// <summary>Validates that a raw HTML block is copied unchanged, even when it holds # lines.</summary>
    [Fact]
    public void MarkdownFragment_Write_RawHtmlBlock_Unchanged()
    {
        // Arrange: a centered banner block with a # line inside, then a real heading
        const string markdown = "<p align=\"center\">\n# raw\n</p>\n\n<!--\n## comment\n-->\n\n# Real";

        // Act
        var operations = WriteFragment(markdown, 2);

        // Assert: the HTML lines are kept, and only the real heading is a heading
        MarkdownOperation[] expected =
        [
            new ParagraphOperation("<p align=\"center\">\n# raw\n</p>\n\n<!--\n## comment\n-->"),
            new HeadingOperation(2, "Real"),
        ];
        Assert.Equal(expected, operations);
    }

    /// <summary>Validates that the ATX closing sequence is removed, but # inside the text is kept.</summary>
    [Fact]
    public void MarkdownFragment_Write_ClosingSequence_Removed()
    {
        // Act
        var operations = WriteFragment("# Title ##\n## C#\n## Escaped \\#", 2);

        // Assert
        MarkdownOperation[] expected =
        [
            new HeadingOperation(2, "Title"),
            new HeadingOperation(3, "C#"),
            new HeadingOperation(3, "Escaped \\#"),
        ];
        Assert.Equal(expected, operations);
    }

    /// <summary>Validates that an ATX heading with no text is dropped.</summary>
    [Fact]
    public void MarkdownFragment_Write_EmptyAtxHeading_Dropped()
    {
        // Act
        var operations = WriteFragment("Before.\n#\n## ##\nAfter.", 2);

        // Assert: both empty headings are gone, the text around them stays
        Assert.Equal(new MarkdownOperation[] { new ParagraphOperation("Before."), new ParagraphOperation("After.") }, operations);
    }

    /// <summary>Validates that plain text without headings is written as one unchanged paragraph.</summary>
    [Fact]
    public void MarkdownFragment_Write_NoHeadings_SingleParagraphIdenticalToInput()
    {
        // Arrange: inline Markdown, a list, and a table, as an inline description might hold
        const string markdown = "A *fast* library for `Widget` work.\n\n- one\n- two\n\n| a | b |\n| - | - |\n| 1 | 2 |";

        // Act
        var fragment = MarkdownFragment.Parse(markdown);
        var writer = new InMemoryMarkdownWriter();
        var count = fragment.Write(writer, 2);

        // Assert: one paragraph equal to the input, no headings
        Assert.Equal(new MarkdownOperation[] { new ParagraphOperation(markdown) }, writer.Operations);
        Assert.Equal(0, count);
        Assert.False(fragment.HasHeadings);
        Assert.False(fragment.IsEmpty);
    }

    /// <summary>Validates that Write returns the number of headings written.</summary>
    [Fact]
    public void MarkdownFragment_Write_ReturnsHeadingCount()
    {
        // Arrange
        var fragment = MarkdownFragment.Parse("# a\ntext\n## b\nSetext\n---");

        // Act
        var count = fragment.Write(new InMemoryMarkdownWriter(), 2);

        // Assert
        Assert.Equal(3, count);
        Assert.True(fragment.HasHeadings);
    }

    /// <summary>Validates that CRLF and lone CR line endings become LF.</summary>
    [Fact]
    public void MarkdownFragment_Write_CrLfAndCr_NormalizedToLf()
    {
        // Act
        var operations = WriteFragment("# Title\r\n\r\nLine one\r\nLine two\rLine three\r\n", 2);

        // Assert
        Assert.Equal(new MarkdownOperation[] { new HeadingOperation(2, "Title"), new ParagraphOperation("Line one\nLine two\nLine three") }, operations);
    }

    /// <summary>Validates that a leading byte order mark is removed.</summary>
    [Fact]
    public void MarkdownFragment_Write_LeadingBom_Removed()
    {
        // Act: the BOM would otherwise hide the heading syntax of the first line
        var operations = WriteFragment("\uFEFF# Title\n\nText.", 2);

        // Assert
        Assert.Equal(new MarkdownOperation[] { new HeadingOperation(2, "Title"), new ParagraphOperation("Text.") }, operations);
    }

    /// <summary>Validates that empty and white-space-only documents are empty and write nothing.</summary>
    /// <param name="markdown">The document.</param>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\n\r\n\t\n")]
    [InlineData("\uFEFF")]
    [InlineData("#\n\n##")]
    public void MarkdownFragment_Parse_EmptyOrWhitespace_IsEmpty(string markdown)
    {
        // Act
        var fragment = MarkdownFragment.Parse(markdown);
        var writer = new InMemoryMarkdownWriter();
        fragment.Write(writer, 2);

        // Assert
        Assert.True(fragment.IsEmpty);
        Assert.False(fragment.HasHeadings);
        Assert.Empty(writer.Operations);
    }

    /// <summary>Validates that blank lines around text blocks are trimmed but inner blank lines are kept.</summary>
    [Fact]
    public void MarkdownFragment_Write_BlankLinesAroundText_Trimmed()
    {
        // Act
        var operations = WriteFragment("\n\n  \nOne.\n\n\nTwo.\n \n\n# H\n\n\nThree.\n\n", 2);

        // Assert
        MarkdownOperation[] expected =
        [
            new ParagraphOperation("One.\n\n\nTwo."),
            new HeadingOperation(2, "H"),
            new ParagraphOperation("Three."),
        ];
        Assert.Equal(expected, operations);
    }

    /// <summary>Validates that non-ASCII text is preserved exactly in headings and text.</summary>
    [Fact]
    public void MarkdownFragment_Write_NonAscii_PreservedExactly()
    {
        // Act
        var operations = WriteFragment("# Überblick 🚀\n\nGrüße, 世界 — «test».", 2);

        // Assert
        Assert.Equal(new MarkdownOperation[] { new HeadingOperation(2, "Überblick 🚀"), new ParagraphOperation("Grüße, 世界 — «test».") }, operations);
    }

    /// <summary>Validates that a very long document keeps every heading and every text line.</summary>
    [Fact]
    public void MarkdownFragment_Write_LargeText_10000Lines_AllHeadingsAndTextWritten()
    {
        // Arrange: 2,500 sections of a heading, a blank line, a text line, and a blank line
        var builder = new StringBuilder();
        for (var i = 0; i < 2500; i++)
        {
            builder.Append("## Section ").Append(i).Append("\n\nText ").Append(i).Append(".\n\n");
        }

        // Act
        var fragment = MarkdownFragment.Parse(builder.ToString());
        var writer = new InMemoryMarkdownWriter();
        var count = fragment.Write(writer, 3);

        // Assert: every heading at level 3, every text line kept in order
        Assert.Equal(2500, count);
        Assert.Equal(5000, writer.Operations.Count);
        Assert.Equal(new HeadingOperation(3, "Section 2499"), writer.Operations[4998]);
        Assert.Equal(new ParagraphOperation("Text 2499."), writer.Operations[4999]);
    }

    /// <summary>
    ///     Validates that a document heading written through a compacting writer reaches the page's
    ///     anchor allocator, so a compact entry with the same text gets a different id.
    /// </summary>
    [Fact]
    public void MarkdownFragment_Write_WithCompactHeadingWriter_HeadingCollidingWithEntry_AnchorsUnique()
    {
        // Arrange: a single page compacting everything deeper than level 3, with a member entry
        // "Usage" that the page writes after the document
        var inner = new InMemoryMarkdownWriter();
        using var writer = new CompactHeadingMarkdownWriter(inner, 3);
        var fragment = MarkdownFragment.Parse("# Usage\n\nText.\n\n## Deep usage");

        // Act: the document at level 2 (its ## becomes a level-3 heading), then the member entry
        fragment.Write(writer, 2);
        writer.WriteHeading(4, "Usage");
        writer.Complete();

        // Assert: the document heading keeps id "usage"; the entry is numbered past it
        Assert.Contains(new HeadingOperation(2, "Usage"), inner.Operations);
        Assert.Contains(new HeadingOperation(3, "Deep usage"), inner.Operations);
        Assert.Contains(new ParagraphOperation("<a id=\"usage-1\"></a>**Usage**"), inner.Operations);
    }

    /// <summary>Validates that relative links and images are written as they are.</summary>
    [Fact]
    public void MarkdownFragment_Write_RelativeLinksAndImages_LeftAsWritten()
    {
        // Arrange
        const string markdown = "See [the guide](docs/guide.md) and ![logo](Icon.png).";

        // Act
        var operations = WriteFragment(markdown, 2);

        // Assert
        Assert.Equal(new MarkdownOperation[] { new ParagraphOperation(markdown) }, operations);
    }

    /// <summary>
    ///     Validates the system-level guarantee that a README-style document written through the file
    ///     writer below a page heading leaves the page with one top heading, the document's headings
    ///     nested below it, its code block unchanged, and LF line endings only.
    /// </summary>
    [Fact]
    public void ApiMarkCore_EmbeddedMarkdown_ReadmeThroughFileWriter_NestsBelowPageHeading()
    {
        // Arrange: a scratch output folder and a README with a BOM, CRLF line endings, and a fence
        using var scratch = ScratchDirectory.Create("ApiMarkFragmentTests_");
        var factory = new FileMarkdownWriterFactory(scratch.Path);
        var readme = "\uFEFF# Widgets\r\n\r\nIntro.\r\n\r\n## Usage\r\n\r\n```sh\r\n# install\r\n```\r\n";

        // Act: the page title, then the document at level 2
        using (var writer = factory.CreateMarkdown(string.Empty, "api"))
        {
            writer.WriteHeading(1, "Widgets API Reference");
            MarkdownFragment.Parse(readme).Write(writer, 2);
            writer.Complete();
        }

        // Assert: the page text exactly
        Assert.Equal(
            "# Widgets API Reference\n\n## Widgets\n\nIntro.\n\n### Usage\n\n```sh\n# install\n```\n",
            File.ReadAllText(Path.Join(scratch.Path, "api.md")));
    }

    /// <summary>
    ///     Validates that the summary is the first prose paragraph after the headings, on one line with
    ///     its inline Markdown kept.
    /// </summary>
    [Fact]
    public void MarkdownFragment_Summary_FirstProseParagraph_OnOneLine()
    {
        // Arrange: a heading, then a two-line paragraph, then a second paragraph
        var fragment = MarkdownFragment.Parse("# Widgets\n\nThe *widget*   types\n  for `Draw`.\n\nMore text.");

        // Act
        var summary = fragment.Summary;

        // Assert
        Assert.Equal("The *widget*   types for `Draw`.", summary);
    }

    /// <summary>
    ///     Validates that fenced and indented code, tables, and raw HTML before the first prose
    ///     paragraph are skipped, including a fence with a heading-like line inside.
    /// </summary>
    [Fact]
    public void MarkdownFragment_Summary_SkipsFencesIndentedCodeTablesAndHtml()
    {
        // Arrange: every kind of non-prose block, then the prose
        const string markdown =
            "## Usage\n\n```sh\n# build\n\nmake\n```\n\n~~~~\ntext\n~~~~\n\n    indented code\n\n" +
            "| A | B |\n| --- | --- |\n| 1 | 2 |\n\n<p align=\"center\">logo</p>\n\nDraws widgets.";
        var fragment = MarkdownFragment.Parse(markdown);

        // Act
        var summary = fragment.Summary;

        // Assert
        Assert.Equal("Draws widgets.", summary);
    }

    /// <summary>Validates that a paragraph ends at an opening fence that directly follows it.</summary>
    [Fact]
    public void MarkdownFragment_Summary_ParagraphFollowedByFence_EndsAtFence()
    {
        // Arrange
        var fragment = MarkdownFragment.Parse("Run it:\n```sh\nwidgets\n```");

        // Act
        var summary = fragment.Summary;

        // Assert
        Assert.Equal("Run it:", summary);
    }

    /// <summary>
    ///     Validates that a thematic break before the first prose paragraph is skipped, whatever its
    ///     marker and spacing, so it never becomes the summary.
    /// </summary>
    /// <param name="markdown">The document starting with a thematic break.</param>
    [Theory]
    [InlineData("***\n\nReal intro.")]
    [InlineData("___\n\nReal intro.")]
    [InlineData("- - -\n\nReal intro.")]
    [InlineData("# Title\n\n---\n\nReal intro.")]
    [InlineData("  * * * *\nReal intro.")]
    public void MarkdownFragment_Summary_ThematicBreakBeforeProse_Skipped(string markdown)
    {
        // Arrange
        var fragment = MarkdownFragment.Parse(markdown);

        // Act
        var summary = fragment.Summary;

        // Assert
        Assert.Equal("Real intro.", summary);
    }

    /// <summary>Validates that a thematic break directly after a paragraph ends the paragraph.</summary>
    [Fact]
    public void MarkdownFragment_Summary_ParagraphFollowedByThematicBreak_EndsAtBreak()
    {
        // Arrange
        var fragment = MarkdownFragment.Parse("First part\n***\nSecond part.");

        // Act
        var summary = fragment.Summary;

        // Assert
        Assert.Equal("First part", summary);
    }

    /// <summary>
    ///     Validates that YAML front matter of key-value lines, which reads as a thematic break and a
    ///     setext heading, does not become the summary.
    /// </summary>
    [Fact]
    public void MarkdownFragment_Summary_FrontMatterBeforeProse_Skipped()
    {
        // Arrange
        var fragment = MarkdownFragment.Parse("---\ntitle: Widgets\n---\n\nReal intro.");

        // Act
        var summary = fragment.Summary;

        // Assert
        Assert.Equal("Real intro.", summary);
    }

    /// <summary>
    ///     Validates that a document with only headings, code, and tables, or no text at all, has no
    ///     summary.
    /// </summary>
    /// <param name="markdown">The document without prose.</param>
    [Theory]
    [InlineData("")]
    [InlineData("# Only a heading")]
    [InlineData("# Code\n\n```\nx\n```\n\n| A |\n| - |")]
    [InlineData("```\nunclosed fence\n\nstill code")]
    [InlineData("***\n\n___")]
    public void MarkdownFragment_Summary_NoProse_ReturnsNull(string markdown)
    {
        // Arrange
        var fragment = MarkdownFragment.Parse(markdown);

        // Act
        var summary = fragment.Summary;

        // Assert
        Assert.Null(summary);
    }

    /// <summary>Validates that the summary keeps non-ASCII text exactly and ignores CRLF line endings and a BOM.</summary>
    [Fact]
    public void MarkdownFragment_Summary_NonAsciiWithBomAndCrLf_Preserved()
    {
        // Arrange
        var fragment = MarkdownFragment.Parse("\uFEFF# Überblick\r\n\r\nGrüße aus\r\nZürich.\r\n");

        // Act
        var summary = fragment.Summary;

        // Assert
        Assert.Equal("Grüße aus Zürich.", summary);
    }
}
