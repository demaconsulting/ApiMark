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

    /// <summary>Validates that every method rejects null text.</summary>
    [Fact]
    public void MarkdownEscaper_Methods_Null_ThrowArgumentNullException()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => MarkdownEscaper.Escape(null!));
        Assert.Throws<ArgumentNullException>(() => MarkdownEscaper.EscapeCompact(null!));
        Assert.Throws<ArgumentNullException>(() => MarkdownEscaper.CodeSpan(null!));
        Assert.Throws<ArgumentNullException>(() => MarkdownEscaper.EscapeHeadingSyntax(null!));
    }

    /// <summary>
    ///     Validates that the compact form leaves balanced brackets that are not directly followed by
    ///     <c>(</c> unescaped, so array and calling-convention brackets stay compact, and that empty text
    ///     stays empty.
    /// </summary>
    /// <param name="raw">The raw text, which needs no escape.</param>
    [Theory]
    [InlineData("int[]")]
    [InlineData("int[,][]")]
    [InlineData("unmanaged[Cdecl]")]
    [InlineData("[[a]] (b)")]
    [InlineData("")]
    public void MarkdownEscaper_EscapeCompact_BalancedBrackets_AreKept(string raw)
    {
        // Act / Assert
        Assert.Equal(raw, MarkdownEscaper.EscapeCompact(raw));
    }

    /// <summary>
    ///     Validates that the compact form escapes every bracket without a partner, so the text cannot end
    ///     a link label early or start a new one when an emitter writes it inside a link.
    /// </summary>
    /// <param name="raw">The raw text.</param>
    /// <param name="expected">The expected escaped text.</param>
    [Theory]
    [InlineData("\"[\"", "\"\\[\"")]
    [InlineData("Foo(string s = \"]\")", "Foo(string s = \"\\]\")")]
    [InlineData("a]b[c", "a\\]b\\[c")]
    [InlineData("[[a]", "\\[[a]")]
    [InlineData("[a]]", "[a]\\]")]
    public void MarkdownEscaper_EscapeCompact_UnpairedBrackets_AreEscaped(string raw, string expected)
    {
        // Act / Assert
        Assert.Equal(expected, MarkdownEscaper.EscapeCompact(raw));
    }

    /// <summary>
    ///     Validates that the compact form escapes both brackets of every pair whose <c>]</c> is directly
    ///     followed by <c>(</c>, the only shape that forms an inline link or image, and leaves the other
    ///     pairs of the same text unescaped.
    /// </summary>
    /// <param name="raw">The raw text.</param>
    /// <param name="expected">The expected escaped text.</param>
    [Theory]
    [InlineData("\"[a](b)\"", "\"\\[a\\](b)\"")]
    [InlineData("![a](b)", "!\\[a\\](b)")]
    [InlineData("[[a](b)]", "[\\[a\\](b)]")]
    [InlineData("[[a]](b)", "\\[[a]\\](b)")]
    [InlineData("[a](b) [", "\\[a\\](b) \\[")]
    public void MarkdownEscaper_EscapeCompact_LinkShapedPair_IsEscaped(string raw, string expected)
    {
        // Act / Assert
        Assert.Equal(expected, MarkdownEscaper.EscapeCompact(raw));
    }

    /// <summary>
    ///     Validates that the compact form applies every rule of <see cref="MarkdownEscaper.Escape"/> other
    ///     than the bracket rule: syntax characters, the dollar sign, underscore runs at word edges, an
    ///     ampersand before a letter or <c>#</c>, the first <c>#</c> of a trailing closing run, and line
    ///     breaks, while in-word underscores, pipes, and other ampersands are kept.
    /// </summary>
    /// <param name="raw">The raw text, without square brackets.</param>
    /// <param name="expected">The expected escaped text.</param>
    [Theory]
    [InlineData("operator *(Pair<int>*, V)", @"operator \*(Pair\<int\>\*, V)")]
    [InlineData(@"a`b~c\d", @"a\`b\~c\\d")]
    [InlineData("__init__(my_field)", @"\_\_init\_\_(my_field)")]
    [InlineData("Price(string s = \"$1\")", "Price(string s = \"\\$1\")")]
    [InlineData("&amp; &x operator &(A, B)", @"\&amp; \&x operator &(A, B)")]
    [InlineData("a|b #", @"a|b \#")]
    [InlineData("C#", "C#")]
    [InlineData("Join(int a,\r\n    int b)", "Join(int a, int b)")]
    public void MarkdownEscaper_EscapeCompact_OtherCharacters_EscapedAsEscape(string raw, string expected)
    {
        // Act
        var compact = MarkdownEscaper.EscapeCompact(raw);

        // Assert: the expected text, and the same text Escape writes when there is no bracket
        Assert.Equal(expected, compact);
        Assert.Equal(MarkdownEscaper.Escape(raw), compact);
    }

    /// <summary>
    ///     Validates that the compact form, like <see cref="MarkdownEscaper.Escape"/>, never changes the
    ///     GitHub slug of a heading: the slug of the escaped text equals the slug of the raw text.
    /// </summary>
    /// <param name="raw">A raw .NET name, signature, or default value.</param>
    [Theory]
    [InlineData("Process(int[], int[,])")]
    [InlineData("Close(string bracket = \"]\")")]
    [InlineData("Link(string s = \"[a](b)\")")]
    [InlineData("__Reset__(List<int>)")]
    [InlineData("Price(string s = \"$1 &amp;\") #")]
    public void MarkdownEscaper_EscapeCompact_EscapedHeading_KeepsSlugOfRawText(string raw)
    {
        // Act
        var escaped = MarkdownEscaper.EscapeCompact(raw);

        // Assert
        Assert.Equal(PageAnchorAllocator.Slug(raw), PageAnchorAllocator.Slug(escaped));
    }

    /// <summary>
    ///     Validates that an ATX heading line of doc prose gets a backslash before its first number
    ///     sign, for one to six number signs followed by a space, a tab, or the end of the line, after
    ///     up to three spaces of indentation, and that the other lines are kept.
    /// </summary>
    /// <param name="raw">The prose.</param>
    /// <param name="expected">The expected prose.</param>
    [Theory]
    [InlineData("# Usage", @"\# Usage")]
    [InlineData("Intro\n## Process\nMore", "Intro\n\\## Process\nMore")]
    [InlineData("   ###### Six", @"   \###### Six")]
    [InlineData("#\tTabbed", "\\#\tTabbed")]
    [InlineData("#", @"\#")]
    [InlineData("## Closed ##", @"\## Closed ##")]
    [InlineData("a\r\n# b\r\nc", "a\r\n\\# b\r\nc")]
    [InlineData("a\r# b", "a\r\\# b")]
    public void MarkdownEscaper_EscapeHeadingSyntax_AtxHeadingLine_IsEscaped(string raw, string expected)
    {
        // Act
        var escaped = MarkdownEscaper.EscapeHeadingSyntax(raw);

        // Assert
        Assert.Equal(expected, escaped);
    }

    /// <summary>
    ///     Validates that a line of only equals signs or only hyphens directly under paragraph text
    ///     (including a heading line just escaped, an escaped underline, and quoted text) gets a
    ///     backslash before its first character, so it cannot turn that text into a heading.
    /// </summary>
    /// <param name="raw">The prose.</param>
    /// <param name="expected">The expected prose.</param>
    [Theory]
    [InlineData("Title\n---", "Title\n\\---")]
    [InlineData("Title\n=", "Title\n\\=")]
    [InlineData("Title\n  ===  ", "Title\n  \\===  ")]
    [InlineData("# Title\n---", "\\# Title\n\\---")]
    [InlineData("Title\n---\n---", "Title\n\\---\n\\---")]
    [InlineData("> Title\n> ---", "> Title\n> \\---")]
    [InlineData("- item\n---", "- item\n\\---")]
    public void MarkdownEscaper_EscapeHeadingSyntax_SetextUnderline_IsEscaped(string raw, string expected)
    {
        // Act
        var escaped = MarkdownEscaper.EscapeHeadingSyntax(raw);

        // Assert
        Assert.Equal(expected, escaped);
    }

    /// <summary>
    ///     Validates that heading syntax inside a fenced code block (backtick or tilde fence, closed or
    ///     running to the end of the text) is kept, and that lines after the closing fence are escaped
    ///     again.
    /// </summary>
    [Fact]
    public void MarkdownEscaper_EscapeHeadingSyntax_HeadingInsideFence_IsKept()
    {
        // Arrange: a backtick fence with a heading and an underline, a heading after it, and an
        // unclosed tilde fence
        const string raw = "```csharp\n# comment\nx\n---\n```\n# After\n~~~~\n# code\n~~~\n# still code";

        // Act
        var escaped = MarkdownEscaper.EscapeHeadingSyntax(raw);

        // Assert: only the heading between the two fences is escaped
        Assert.Equal("```csharp\n# comment\nx\n---\n```\n\\# After\n~~~~\n# code\n~~~\n# still code", escaped);
    }

    /// <summary>
    ///     Validates that heading syntax inside a fenced code block in a list item is kept — a fence
    ///     right after the list markers, or on a later line at the content column of the innermost list
    ///     item (also four or more columns from the margin) — and that the line after the closing fence,
    ///     or the first line indented less than the item's content (which ends the item and the fence),
    ///     is escaped again.
    /// </summary>
    /// <param name="raw">The prose.</param>
    /// <param name="expected">The expected prose.</param>
    [Theory]
    [InlineData("- ```\n  # x\n  ```\n# After", "- ```\n  # x\n  ```\n\\# After")]
    [InlineData("1. ~~~\n   # x\n   ---\n   ~~~\n# After", "1. ~~~\n   # x\n   ---\n   ~~~\n\\# After")]
    [InlineData("- a\n  - ```\n    # x\n    ```\n# After", "- a\n  - ```\n    # x\n    ```\n\\# After")]
    [InlineData("- item\n  ```\n  # x\n  ```\n# After", "- item\n  ```\n  # x\n  ```\n\\# After")]
    [InlineData("10. item\n    ```\n    # x\n    ```\n# After", "10. item\n    ```\n    # x\n    ```\n\\# After")]
    [InlineData("- a\n  ```\n  # x\n# After", "- a\n  ```\n  # x\n\\# After")]
    public void MarkdownEscaper_EscapeHeadingSyntax_HeadingInsideListItemFence_IsKept(string raw, string expected)
    {
        // Act
        var escaped = MarkdownEscaper.EscapeHeadingSyntax(raw);

        // Assert
        Assert.Equal(expected, escaped);
    }

    /// <summary>
    ///     Validates that text that cannot form a heading is returned unchanged: a number sign not
    ///     followed by a space, seven number signs, a line indented by four columns (indented code or a
    ///     continuation line), a backtick run with a backtick in its info string (not a fence), and
    ///     prose without a number sign, equals sign, or hyphen.
    /// </summary>
    /// <param name="raw">The prose, which needs no escape.</param>
    [Theory]
    [InlineData("#1 issue")]
    [InlineData("#region Setup")]
    [InlineData("####### Seven")]
    [InlineData("    # indented code")]
    [InlineData("\t# tabbed code")]
    [InlineData("Text\n    ---")]
    [InlineData("C# and F#")]
    [InlineData("a = b - c")]
    [InlineData("Plain prose.")]
    [InlineData("")]
    public void MarkdownEscaper_EscapeHeadingSyntax_HashWithoutSpaceAndIndentedCode_AreKept(string raw)
    {
        // Act
        var escaped = MarkdownEscaper.EscapeHeadingSyntax(raw);

        // Assert
        Assert.Equal(raw, escaped);
    }

    /// <summary>
    ///     Validates that a heading that starts a block quote or a list item is escaped after the
    ///     container markers, and that a heading in indented code inside a list item is kept.
    /// </summary>
    /// <param name="raw">The prose.</param>
    /// <param name="expected">The expected prose.</param>
    [Theory]
    [InlineData("> # Quoted", @"> \# Quoted")]
    [InlineData(">> ## Nested", @">> \## Nested")]
    [InlineData("- # Item", @"- \# Item")]
    [InlineData("* > ## Mixed", @"* > \## Mixed")]
    [InlineData("1. # First", @"1. \# First")]
    [InlineData("2) # Second", @"2) \# Second")]
    [InlineData("-      # code in item", "-      # code in item")]
    [InlineData("-# not an item", "-# not an item")]
    public void MarkdownEscaper_EscapeHeadingSyntax_BlockQuoteAndListItemHeadings_AreEscaped(string raw, string expected)
    {
        // Act
        var escaped = MarkdownEscaper.EscapeHeadingSyntax(raw);

        // Assert
        Assert.Equal(expected, escaped);
    }

    /// <summary>
    ///     Validates that a line of hyphens or equals signs that follows a blank line, a thematic
    ///     break, a fence, or indented code (no paragraph text above it) is kept, so a thematic break
    ///     stays a thematic break.
    /// </summary>
    /// <param name="raw">The prose, which needs no escape.</param>
    [Theory]
    [InlineData("Text\n\n---")]
    [InlineData("---\nText")]
    [InlineData("***\n---")]
    [InlineData("```\ncode\n```\n---")]
    [InlineData("    code\n---")]
    [InlineData("Text\n\n===")]
    public void MarkdownEscaper_EscapeHeadingSyntax_ThematicBreakAfterBlankLine_IsKept(string raw)
    {
        // Act
        var escaped = MarkdownEscaper.EscapeHeadingSyntax(raw);

        // Assert
        Assert.Equal(raw, escaped);
    }

    /// <summary>
    ///     Validates that escaping heading syntax twice gives the result of escaping it once, so a
    ///     caller can apply it to text that may already be escaped.
    /// </summary>
    [Fact]
    public void MarkdownEscaper_EscapeHeadingSyntax_AppliedTwice_SameAsOnce()
    {
        // Arrange
        const string raw = "# A\nB\n---\n---\n> C\n> ===\n\n- ## D\n```\n# E\n```";

        // Act
        var once = MarkdownEscaper.EscapeHeadingSyntax(raw);
        var twice = MarkdownEscaper.EscapeHeadingSyntax(once);

        // Assert
        Assert.Equal(once, twice);
    }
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
