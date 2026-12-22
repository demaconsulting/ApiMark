using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using DemaConsulting.FileScope;
using Xunit;

namespace ApiMark.Core.Tests;

/// <summary>
///     Verifies <see cref="SingleFilePage"/>, which opens the single <c>api.md</c> page of
///     single-file output the same way for every language.
/// </summary>
public sealed class SingleFilePageTests
{
    /// <summary>
    ///     Verifies that the page is <c>api.md</c> at the output root and that its first block is the
    ///     directive that turns off the duplicate-heading lint rule.
    /// </summary>
    [Fact]
    public void SingleFilePage_Open_Default_StartsApiPageWithDuplicateHeadingsDirective()
    {
        // Arrange: an in-memory factory and the default configuration
        var factory = new InMemoryMarkdownWriterFactory();

        // Act: open the page, write a heading, and complete it
        using (var writer = SingleFilePage.Open(factory, new EmitConfig(), 3))
        {
            writer.WriteHeading(1, "Lib API Reference");
            writer.Complete();
        }

        // Assert: api.md at the root holds the directive first, then the heading
        var page = factory.GetWriter("", "api");
        MarkdownOperation[] expected =
            [new ParagraphOperation("<!-- markdownlint-disable MD024 -->"), new HeadingOperation(1, "Lib API Reference")];
        Assert.Equal(expected, page.Operations);
        Assert.True(page.IsCompleted);
    }

    /// <summary>
    ///     Verifies that, with compact members, headings deeper than the given level become anchored
    ///     bold entries while the directive stays the first block.
    /// </summary>
    [Fact]
    public void SingleFilePage_Open_CompactMembers_WritesDeeperHeadingsAsEntries()
    {
        // Arrange: compact members with the type level at 3
        var factory = new InMemoryMarkdownWriterFactory();
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true };

        // Act: write a type heading and a member heading, then complete the page
        using (var writer = SingleFilePage.Open(factory, config, 3))
        {
            writer.WriteHeading(3, "Widget");
            writer.WriteHeading(4, "Run()");
            writer.Complete();
        }

        // Assert: the directive, the type heading, and the member as an anchored bold entry
        MarkdownOperation[] expected =
        [
            new ParagraphOperation(SingleFilePage.DuplicateHeadingsDirective),
            new HeadingOperation(3, "Widget"),
            new ParagraphOperation("<a id=\"run\"></a>**Run()**"),
        ];
        Assert.Equal(expected, factory.GetWriter("", "api").Operations);
    }

    /// <summary>
    ///     Verifies that, with compact members, a level deeper than H6 is rejected before the page is
    ///     created.
    /// </summary>
    [Fact]
    public void SingleFilePage_Open_CompactMembersLevelTooDeep_ThrowsBeforeCreatingPage()
    {
        // Arrange: compact members with the type level beyond H6
        var factory = new InMemoryMarkdownWriterFactory();
        var config = new EmitConfig { CompactMembers = true };

        // Act / Assert: the level is rejected and no page exists
        Assert.Throws<ArgumentOutOfRangeException>(() => SingleFilePage.Open(factory, config, 7));
        Assert.False(factory.HasWriter("", "api"));
    }

    /// <summary>
    ///     Verifies that without compact members the level is not used, so the page opens whatever
    ///     the level is.
    /// </summary>
    [Fact]
    public void SingleFilePage_Open_NoCompactMembers_IgnoresLevel()
    {
        // Arrange: the default configuration and a level that compact members would reject
        var factory = new InMemoryMarkdownWriterFactory();

        // Act: open the page with that level
        using var writer = SingleFilePage.Open(factory, new EmitConfig(), 7);

        // Assert: the page was created with the directive
        MarkdownOperation[] expected = [new ParagraphOperation(SingleFilePage.DuplicateHeadingsDirective)];
        Assert.Equal(expected, factory.GetWriter("", "api").Operations);
    }

    /// <summary>
    ///     Verifies that a single-file page written through the file writer starts with the directive,
    ///     has <c>\n</c> line endings only, writes empty table cells as <c>| |</c>, and ends with one
    ///     line ending.
    /// </summary>
    [Fact]
    public void ApiMarkCore_SingleFilePage_ThroughFileWriter_WritesLintCleanPage()
    {
        // Arrange: a scratch output folder with compact members
        using var scratch = ScratchDirectory.Create("ApiMarkSingleFilePage_");
        var factory = new FileMarkdownWriterFactory(scratch.Path);
        var config = new EmitConfig { Format = OutputFormat.SingleFile, CompactMembers = true };

        // Act: write a page with Windows line endings in its text and an empty table cell
        using (var writer = SingleFilePage.Open(factory, config, 3))
        {
            writer.WriteHeading(1, "Lib API Reference");
            writer.WriteHeading(3, "Widget");
            writer.WriteParagraph("Line one.\r\nLine two.");
            writer.WriteHeading(4, "Run()");
            writer.WriteTable(["Exception", "Condition"], [["IOException", ""]]);
            writer.Complete();
        }

        // Assert: the exact bytes of the page
        Assert.Equal(
            "<!-- markdownlint-disable MD024 -->\n\n" +
            "# Lib API Reference\n\n" +
            "### Widget\n\n" +
            "Line one.\nLine two.\n\n" +
            "<a id=\"run\"></a>**Run()**\n\n" +
            "| Exception | Condition |\n| --- | --- |\n| IOException | |\n",
            File.ReadAllText(Path.Join(scratch.Path, "api.md")));
    }

    /// <summary>
    ///     Verifies that a null factory or configuration is rejected.
    /// </summary>
    [Fact]
    public void SingleFilePage_Open_NullArguments_ThrowArgumentNullException()
    {
        // Arrange: a valid factory and configuration to pair with each null
        var factory = new InMemoryMarkdownWriterFactory();
        var config = new EmitConfig();

        // Act / Assert: each null argument is rejected
        Assert.Throws<ArgumentNullException>(() => SingleFilePage.Open(null!, config, 3));
        Assert.Throws<ArgumentNullException>(() => SingleFilePage.Open(factory, null!, 3));
    }
}
