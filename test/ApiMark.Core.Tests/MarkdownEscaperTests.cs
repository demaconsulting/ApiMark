using ApiMark.Core;
using DemaConsulting.FileScope;
using Xunit;

namespace ApiMark.Core.Tests;

/// <summary>
///     Verifies <see cref="MarkdownEscaper"/>: code-derived text is escaped so it renders literally
///     without changing its GitHub slug, pipes are left to the table writer, line breaks are joined,
///     and code spans use a fence the code cannot close.
/// </summary>
public sealed class MarkdownEscaperTests
{
    /// <summary>Validates that the asterisks of a C++ pointer operator signature are escaped.</summary>
    [Fact]
    public void MarkdownEscaper_Escape_PointerOperatorSignature_EscapesAsterisks()
    {
        // Act
        var escaped = MarkdownEscaper.Escape("int* operator*(int* a, int* b);");

        // Assert
        Assert.Equal(@"int\* operator\*(int\* a, int\* b);", escaped);
    }

    /// <summary>
    ///     Validates that a pipe is left unescaped, because the table writer escapes the pipes of
    ///     table cells and a pipe outside a table is literal.
    /// </summary>
    [Fact]
    public void MarkdownEscaper_Escape_PipeOperator_LeavesPipeForTableWriter()
    {
        // Act
        var escaped = MarkdownEscaper.Escape("bool operator|(flags, flags);");

        // Assert
        Assert.Equal("bool operator|(flags, flags);", escaped);
    }

    /// <summary>
    ///     Validates that backticks, brackets, angle brackets, tildes, and dollar signs are
    ///     backslash-escaped, while other punctuation is kept as it is.
    /// </summary>
    [Fact]
    public void MarkdownEscaper_Escape_MarkdownPunctuation_IsBackslashEscaped()
    {
        // Act
        var escaped = MarkdownEscaper.Escape("`a`[0]<T>~X()$1 (b, c);");

        // Assert
        Assert.Equal(@"\`a\`\[0\]\<T\>\~X()\$1 (b, c);", escaped);
    }

    /// <summary>
    ///     Validates that a backslash, such as those of a VHDL extended identifier, is doubled so it
    ///     renders and does not escape the next character.
    /// </summary>
    [Fact]
    public void MarkdownEscaper_Escape_Backslash_IsDoubled()
    {
        // Act
        var escaped = MarkdownEscaper.Escape(@"\my*name\");

        // Assert
        Assert.Equal(@"\\my\*name\\", escaped);
    }

    /// <summary>
    ///     Validates that underscores between letters or digits are kept, because an in-word
    ///     underscore can neither open nor close emphasis.
    /// </summary>
    [Fact]
    public void MarkdownEscaper_Escape_InWordUnderscore_IsKept()
    {
        // Act / Assert
        Assert.Equal("set_value", MarkdownEscaper.Escape("set_value"));
        Assert.Equal("std_logic_vector", MarkdownEscaper.Escape("std_logic_vector"));
        Assert.Equal("a__1", MarkdownEscaper.Escape("a__1"));
    }

    /// <summary>
    ///     Validates that an underscore run at the start or end of a word, or next to punctuation, is
    ///     escaped, while an in-word run in the same text is kept.
    /// </summary>
    [Fact]
    public void MarkdownEscaper_Escape_EdgeUnderscores_AreEscaped()
    {
        // Act / Assert
        Assert.Equal(@"\_M_impl", MarkdownEscaper.Escape("_M_impl"));
        Assert.Equal(@"\_\_init\_\_", MarkdownEscaper.Escape("__init__"));
        Assert.Equal(@"f(\_)", MarkdownEscaper.Escape("f(_)"));
    }

    /// <summary>
    ///     Validates that an ampersand before an ASCII letter or <c>#</c>, which could start a
    ///     character reference, is escaped.
    /// </summary>
    [Fact]
    public void MarkdownEscaper_Escape_AmpersandBeforeLetterOrHash_IsEscaped()
    {
        // Act / Assert
        Assert.Equal(@"\&amp;", MarkdownEscaper.Escape("&amp;"));
        Assert.Equal(@"\&#42;", MarkdownEscaper.Escape("&#42;"));
    }

    /// <summary>
    ///     Validates that the ampersands of C++ references and operators, which cannot start a
    ///     character reference, are kept as they are.
    /// </summary>
    [Fact]
    public void MarkdownEscaper_Escape_ReferenceAmpersand_IsKept()
    {
        // Act / Assert
        Assert.Equal("const T &", MarkdownEscaper.Escape("const T &"));
        Assert.Equal("operator&&(T &&)", MarkdownEscaper.Escape("operator&&(T &&)"));
    }

    /// <summary>
    ///     Validates that each whitespace run that contains a line break becomes one space, while a
    ///     run without a line break is kept.
    /// </summary>
    [Fact]
    public void MarkdownEscaper_Escape_LineBreaks_BecomeOneSpace()
    {
        // Act
        var escaped = MarkdownEscaper.Escape("std_logic_vector(7 downto 0) :=\r\n    (others =>  '0')");

        // Assert
        Assert.Equal("std_logic_vector(7 downto 0) := (others =\\>  '0')", escaped);
    }

    /// <summary>
    ///     Validates that a trailing run of <c>#</c> that a heading would strip as its closing sequence
    ///     gets a backslash before its first <c>#</c>, including text made only of <c>#</c>.
    /// </summary>
    [Fact]
    public void MarkdownEscaper_Escape_TrailingHashRun_IsEscaped()
    {
        // Act / Assert
        Assert.Equal(@"a \#", MarkdownEscaper.Escape("a #"));
        Assert.Equal("a \\##  ", MarkdownEscaper.Escape("a ##  "));
        Assert.Equal("a\t\\#", MarkdownEscaper.Escape("a\t#"));
        Assert.Equal(@"\#", MarkdownEscaper.Escape("#"));
        Assert.Equal(@"\###", MarkdownEscaper.Escape("###"));
    }

    /// <summary>
    ///     Validates that a <c>#</c> that cannot close a heading is left as it is: inside a word, at the
    ///     end of a word, or followed by other text.
    /// </summary>
    [Fact]
    public void MarkdownEscaper_Escape_HashThatCannotCloseHeading_IsKept()
    {
        // Act / Assert
        Assert.Equal("C#", MarkdownEscaper.Escape("C#"));
        Assert.Equal("a ## b", MarkdownEscaper.Escape("a ## b"));
        Assert.Equal("#define X", MarkdownEscaper.Escape("#define X"));
        Assert.Equal("x#y #z", MarkdownEscaper.Escape("x#y #z"));
    }

    /// <summary>Validates that code without backticks is fenced with single backticks.</summary>
    [Fact]
    public void MarkdownEscaper_CodeSpan_PlainCode_UsesSingleBackticks()
    {
        // Act / Assert
        Assert.Equal("`std::vector<int>`", MarkdownEscaper.CodeSpan("std::vector<int>"));
    }

    /// <summary>
    ///     Validates that code with backticks gets a fence longer than its longest backtick run, and
    ///     padding when it starts or ends with a backtick or both starts and ends with a space.
    /// </summary>
    [Fact]
    public void MarkdownEscaper_CodeSpan_BacktickRun_UsesLongerFenceAndPadding()
    {
        // Act / Assert
        Assert.Equal("``using a`b;``", MarkdownEscaper.CodeSpan("using a`b;"));
        Assert.Equal("``` ``x ```", MarkdownEscaper.CodeSpan("``x"));
        Assert.Equal("`  x  `", MarkdownEscaper.CodeSpan(" x "));
        Assert.Equal("`   `", MarkdownEscaper.CodeSpan("   "));
    }

    /// <summary>
    ///     Validates that backslashes and Markdown punctuation are not escaped inside a code span, where
    ///     a backslash is literal.
    /// </summary>
    [Fact]
    public void MarkdownEscaper_CodeSpan_BackslashesAndAsterisks_AreNotEscaped()
    {
        // Act / Assert
        Assert.Equal(@"`\my*name\`", MarkdownEscaper.CodeSpan(@"\my*name\"));
        Assert.Equal("`a|b`", MarkdownEscaper.CodeSpan("a|b"));
    }

    /// <summary>Validates that each whitespace run that contains a line break becomes one space.</summary>
    [Fact]
    public void MarkdownEscaper_CodeSpan_LineBreaks_BecomeOneSpace()
    {
        // Act / Assert
        Assert.Equal("`(idle, running)`", MarkdownEscaper.CodeSpan("(idle,\n    running)"));
    }

    /// <summary>Validates that empty code gives an empty string rather than an empty code span.</summary>
    [Fact]
    public void MarkdownEscaper_CodeSpan_Empty_ReturnsEmpty()
    {
        // Act / Assert
        Assert.Equal(string.Empty, MarkdownEscaper.CodeSpan(string.Empty));
    }

    /// <summary>Validates that both methods reject null text.</summary>
    [Fact]
    public void MarkdownEscaper_Methods_Null_ThrowArgumentNullException()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => MarkdownEscaper.Escape(null!));
        Assert.Throws<ArgumentNullException>(() => MarkdownEscaper.CodeSpan(null!));
    }

    /// <summary>
    ///     Validates the system-level guarantee that escaping never changes a heading id: the GitHub
    ///     slug of each escaped heading equals the slug of the raw text it renders.
    /// </summary>
    /// <param name="raw">A raw C++ or VHDL name or signature.</param>
    [Theory]
    [InlineData("int* operator*(int* a, int* b);")]
    [InlineData("bool operator|(flags, flags);")]
    [InlineData("Stack<T>")]
    [InlineData("_M_impl::__init__")]
    [InlineData(@"\my*name\")]
    [InlineData(@"\a|b\")]
    [InlineData("operator<<(std::ostream &, const Box<int> &)")]
    [InlineData("`tick` [x] ~y $z &amp;")]
    [InlineData("a #")]
    public void ApiMarkCore_MarkdownEscaping_EscapedHeading_KeepsSlugOfRawText(string raw)
    {
        // Act
        var escaped = MarkdownEscaper.Escape(raw);

        // Assert
        Assert.Equal(PageAnchorAllocator.Slug(raw), PageAnchorAllocator.Slug(escaped));
    }

    /// <summary>
    ///     Validates the system-level guarantee that escaped cells and code spans containing pipes,
    ///     written through the file writer, stay one cell per column: the pipe is escaped once, by the
    ///     table writer.
    /// </summary>
    [Fact]
    public void ApiMarkCore_MarkdownEscaping_TableThroughFileWriter_WritesOneCellPerColumn()
    {
        // Arrange: a scratch output folder for the file writer, deleted without following links
        using var scratch = ScratchDirectory.Create("ApiMarkEscaperTests_");
        var factory = new FileMarkdownWriterFactory(scratch.Path);

        // Act: write a table whose cells hold an escaped VHDL extended identifier and a code span
        using (var writer = factory.CreateMarkdown(string.Empty, "page"))
        {
            writer.WriteTable(
                ["Name", "Type"],
                [[MarkdownEscaper.Escape(@"\a|b\"), MarkdownEscaper.CodeSpan("a|b")]]);
            writer.Complete();
        }

        // Assert: each pipe of the content is escaped once, so the row has exactly two cells
        var lines = File.ReadAllLines(Path.Join(scratch.Path, "page.md"));
        Assert.Equal(@"| \\a\|b\\ | `a\|b` |", lines[2]);
    }
}
