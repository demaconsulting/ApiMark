// cspell:ignore gett foobarint ünïcode
using ApiMark.Core;
using Xunit;

namespace ApiMark.Core.Tests;

/// <summary>
///     Verifies <see cref="MarkdownText"/> escapes raw API text so it renders literally in Markdown,
///     and builds the heading ids GitHub gives headings.
/// </summary>
public class MarkdownTextTests
{
    /// <summary>Validates that the characters that always form inline syntax are backslash-escaped.</summary>
    /// <param name="raw">The raw text.</param>
    /// <param name="expected">The expected inline Markdown.</param>
    [Theory]
    [InlineData("operator *(Pair<int>*, V)", @"operator \*(Pair\<int\>\*, V)")]
    [InlineData("a`b", @"a\`b")]
    [InlineData("~Foo", @"\~Foo")]
    [InlineData(@"C:\x", @"C:\\x")]
    [InlineData("List<T>", @"List\<T\>")]
    public void MarkdownText_EscapeInline_EmphasisAndCodeDelimiters_AreEscaped(string raw, string expected)
    {
        // Arrange / Act / Assert
        Assert.Equal(expected, MarkdownText.EscapeInline(raw));
    }

    /// <summary>Validates that a run of underscores between two letters or digits is left unchanged.</summary>
    /// <param name="raw">The raw text, which needs no escape.</param>
    [Theory]
    [InlineData("my_field")]
    [InlineData("a__b")]
    [InlineData("x1_2y")]
    [InlineData("é_ü")]
    public void MarkdownText_EscapeInline_InWordUnderscores_AreKept(string raw)
    {
        // Arrange / Act / Assert
        Assert.Equal(raw, MarkdownText.EscapeInline(raw));
    }

    /// <summary>Validates that every underscore of a run that touches a word edge is escaped.</summary>
    /// <param name="raw">The raw text.</param>
    /// <param name="expected">The expected inline Markdown.</param>
    [Theory]
    [InlineData("_value", @"\_value")]
    [InlineData("__init__", @"\_\_init\_\_")]
    [InlineData("T_", @"T\_")]
    [InlineData("<_T>", @"\<\_T\>")]
    [InlineData("a_ b", @"a\_ b")]
    [InlineData("_", @"\_")]
    public void MarkdownText_EscapeInline_BoundaryUnderscoreRuns_AreEscaped(string raw, string expected)
    {
        // Arrange / Act / Assert
        Assert.Equal(expected, MarkdownText.EscapeInline(raw));
    }

    /// <summary>
    ///     Validates that balanced brackets not followed by <c>(</c>, pipes (escaped by the table
    ///     writer, not here), ampersands that cannot start a character reference, and empty text are
    ///     left unchanged.
    /// </summary>
    /// <param name="raw">The raw text, which needs no escape.</param>
    [Theory]
    [InlineData("int[]")]
    [InlineData("int[,][]")]
    [InlineData("unmanaged[Cdecl]")]
    [InlineData("[[a]] (b)")]
    [InlineData("a|b")]
    [InlineData("operator &(A, B)")]
    [InlineData("a & b;")]
    [InlineData("&#;")]
    [InlineData("&#x;")]
    [InlineData("&name")]
    [InlineData("")]
    public void MarkdownText_EscapeInline_BracketsPipesAndAmpersands_AreUnchanged(string raw)
    {
        // Arrange / Act / Assert
        Assert.Equal(raw, MarkdownText.EscapeInline(raw));
    }

    /// <summary>
    ///     Validates that both brackets of a pair whose <c>]</c> is directly followed by <c>(</c>, and
    ///     an <c>&amp;</c> that starts a character reference, are escaped, so neither a link nor an
    ///     entity can form.
    /// </summary>
    /// <param name="raw">The raw text.</param>
    /// <param name="expected">The expected inline Markdown.</param>
    [Theory]
    [InlineData("\"[a](b)\"", "\"\\[a\\](b)\"")]
    [InlineData("![a](b)", "!\\[a\\](b)")]
    [InlineData("[[a](b)]", "[\\[a\\](b)]")]
    [InlineData("[[a]](b)", "\\[[a]\\](b)")]
    [InlineData("&amp;", @"\&amp;")]
    [InlineData("&#35;", @"\&#35;")]
    [InlineData("&#x2A;", @"\&#x2A;")]
    [InlineData("&X9;", @"\&X9;")]
    public void MarkdownText_EscapeInline_LinkAndCharacterReferenceStarts_AreEscaped(string raw, string expected)
    {
        // Arrange / Act / Assert
        Assert.Equal(expected, MarkdownText.EscapeInline(raw));
    }

    /// <summary>
    ///     Validates that every bracket without a partner is escaped, so the text cannot end a link
    ///     label early or start a new one when an emitter writes it inside a link.
    /// </summary>
    /// <param name="raw">The raw text.</param>
    /// <param name="expected">The expected inline Markdown.</param>
    [Theory]
    [InlineData("\"[\"", "\"\\[\"")]
    [InlineData("\"]\"", "\"\\]\"")]
    [InlineData("a]b[c", "a\\]b\\[c")]
    [InlineData("[[a]", "\\[[a]")]
    [InlineData("[a]]", "[a]\\]")]
    [InlineData("[a](b) [", "\\[a\\](b) \\[")]
    public void MarkdownText_EscapeInline_UnpairedBrackets_AreEscaped(string raw, string expected)
    {
        // Arrange / Act / Assert
        Assert.Equal(expected, MarkdownText.EscapeInline(raw));
    }

    /// <summary>Validates that null text is rejected.</summary>
    [Fact]
    public void MarkdownText_EscapeInline_Null_ThrowsArgumentNullException()
    {
        // Arrange / Act / Assert
        Assert.Throws<ArgumentNullException>(() => MarkdownText.EscapeInline(null!));
    }

    /// <summary>
    ///     Validates the GitHub heading id: surrounding spaces and tabs stripped, lower-cased, letters,
    ///     digits, hyphens, and underscores kept, spaces turned into hyphens, and everything else,
    ///     including Markdown escape backslashes, removed.
    /// </summary>
    /// <param name="heading">The heading text as written.</param>
    /// <param name="expected">The expected base id.</param>
    [Theory]
    [InlineData(@"Get\<T\>()", "gett")]
    [InlineData(" \tSpaced Heading\t ", "spaced-heading")]
    [InlineData("Foo.Bar(int, string)", "foobarint-string")]
    [InlineData(@"\_\_init\_\_ - x", "__init__---x")]
    [InlineData("Ünïcode É1", "ünïcode-é1")]
    [InlineData("***", "")]
    [InlineData("", "")]
    public void MarkdownText_BuildHeadingAnchor_PaddedOrPunctuatedHeading_MatchesGitHubId(string heading, string expected)
    {
        // Arrange / Act / Assert
        Assert.Equal(expected, MarkdownText.BuildHeadingAnchor(heading));
    }

    /// <summary>Validates that a null heading is rejected.</summary>
    [Fact]
    public void MarkdownText_BuildHeadingAnchor_Null_ThrowsArgumentNullException()
    {
        // Arrange / Act / Assert
        Assert.Throws<ArgumentNullException>(() => MarkdownText.BuildHeadingAnchor(null!));
    }
}
