// Copyright (c) DEMA Consulting
// SPDX-License-Identifier: MIT

using Antlr4.Runtime;
using ApiMark.Vhdl.VhdlAst.Grammar;
using Xunit;

namespace ApiMark.Vhdl.Tests;

/// <summary>Unit tests for the generated <see cref="VhdlLexer"/> and its base <see cref="VhdlLexerBase"/>.</summary>
public class VhdlLexerTests
{
    /// <summary>Lexes a text and returns all tokens of all channels (without the end-of-file token).</summary>
    /// <param name="text">The VHDL text.</param>
    /// <returns>The tokens.</returns>
    private static IList<IToken> Lex(string text) =>
        new VhdlLexer(new AntlrInputStream(text)).GetAllTokens();

    /// <summary>Lexes a text and returns the default-channel tokens.</summary>
    /// <param name="text">The VHDL text.</param>
    /// <returns>The default-channel tokens.</returns>
    private static List<IToken> LexCode(string text) =>
        Lex(text).Where(t => t.Channel == TokenConstants.DefaultChannel).ToList();

    /// <summary>Validates that reserved words are recognized in any letter case.</summary>
    [Fact]
    public void VhdlLexer_GetAllTokens_MixedCaseKeywords_ReturnsKeywordTokens()
    {
        // Arrange
        const string text = "ENTITY Entity entity eNtItY Is END";

        // Act
        var types = LexCode(text).Select(t => t.Type).ToList();

        // Assert
        Assert.Equal(
            [VhdlLexer.ENTITY, VhdlLexer.ENTITY, VhdlLexer.ENTITY, VhdlLexer.ENTITY, VhdlLexer.IS, VhdlLexer.END],
            types);
    }

    /// <summary>Validates that an extended identifier with an escaped backslash is one token that keeps its backslashes.</summary>
    [Fact]
    public void VhdlLexer_GetAllTokens_ExtendedIdentifier_ReturnsSingleTokenWithBackslashes()
    {
        // Arrange
        const string text = @"\a\\b c\ x";

        // Act
        var tokens = LexCode(text);

        // Assert
        Assert.Equal(2, tokens.Count);
        Assert.Equal(VhdlLexer.EXTENDED_IDENTIFIER, tokens[0].Type);
        Assert.Equal(@"\a\\b c\", tokens[0].Text);
        Assert.Equal(VhdlLexer.IDENTIFIER, tokens[1].Type);
    }

    /// <summary>Validates that decimal and based abstract literals are recognized with underscores and exponents.</summary>
    [Fact]
    public void VhdlLexer_GetAllTokens_AbstractLiterals_ReturnsIntegerRealAndBasedTokens()
    {
        // Arrange
        const string text = "1_000 1.0e-3 1E6 16#FF# 16#F.8#E2 2#1010_1010#";

        // Act
        var types = LexCode(text).Select(t => t.Type).ToList();

        // Assert
        Assert.Equal(
            [
                VhdlLexer.INTEGER, VhdlLexer.REAL, VhdlLexer.INTEGER, VhdlLexer.BASED_INTEGER,
                VhdlLexer.BASED_REAL, VhdlLexer.BASED_INTEGER,
            ],
            types);
    }

    /// <summary>Validates that VHDL-2008 bit-string literals (with length and signed/unsigned bases) are single tokens.</summary>
    [Fact]
    public void VhdlLexer_GetAllTokens_BitStringLiterals_ReturnsBitStringTokens()
    {
        // Arrange
        const string text = "x\"FF\" 12UX\"F_F\" 8sb\"1010\" o\"7\" d\"12\" B\"0\"";

        // Act
        var tokens = LexCode(text);

        // Assert
        Assert.All(tokens, t => Assert.Equal(VhdlLexer.BIT_STRING, t.Type));
        Assert.Equal(["x\"FF\"", "12UX\"F_F\"", "8sb\"1010\"", "o\"7\"", "d\"12\"", "B\"0\""], tokens.Select(t => t.Text));
    }

    /// <summary>Validates that an apostrophe after something that ends a name is an attribute or qualification tick.</summary>
    [Theory]
    [InlineData("sig'event", 1)]
    [InlineData("a(3)'length", 4)]
    [InlineData("p.all'path_name", 3)]
    [InlineData("std_logic'('1')", 1)]
    [InlineData("t'('(')", 1)]
    [InlineData("\"and\"'path_name", 1)]
    public void VhdlLexer_GetAllTokens_ApostropheAfterName_ReturnsTick(string text, int tickIndex)
    {
        // Act
        var tokens = LexCode(text);

        // Assert: the apostrophe is a tick, and the parenthesized character (if any) is a character literal
        Assert.Equal(VhdlLexer.TICK, tokens[tickIndex].Type);
        Assert.DoesNotContain(tokens, t => t.Type == VhdlLexer.ERROR_CHAR);
        if (text.EndsWith("')", StringComparison.Ordinal))
        {
            Assert.Equal(VhdlLexer.CHARACTER, tokens[^2].Type);
        }
    }

    /// <summary>Validates that an apostrophe after an operator or delimiter starts a character literal.</summary>
    [Theory]
    [InlineData(":= '0'", "'0'")]
    [InlineData("('0','1')", "'0'")]
    [InlineData("when ''' =>", "'''")]
    [InlineData("a & ' '", "' '")]
    public void VhdlLexer_GetAllTokens_ApostropheAfterOperator_ReturnsCharacterLiteral(string text, string literal)
    {
        // Act
        var tokens = LexCode(text);

        // Assert
        var character = Assert.Single(tokens, t => t.Text == literal);
        Assert.Equal(VhdlLexer.CHARACTER, character.Type);
        Assert.DoesNotContain(tokens, t => t.Type == VhdlLexer.TICK);
    }

    /// <summary>Validates that the VHDL-2008 delimiters and the PSL braces are recognized as single tokens.</summary>
    [Fact]
    public void VhdlLexer_GetAllTokens_Vhdl2008Delimiters_ReturnsOperatorTokens()
    {
        // Arrange
        const string text = "?? ?= ?/= ?< ?<= ?> ?>= << >> @ ^ ? ! { }";

        // Act
        var types = LexCode(text).Select(t => t.Type).ToList();

        // Assert
        Assert.Equal(
            [
                VhdlLexer.COND_OP, VhdlLexer.MATCH_EQ, VhdlLexer.MATCH_NEQ, VhdlLexer.MATCH_LT, VhdlLexer.MATCH_LE,
                VhdlLexer.MATCH_GT, VhdlLexer.MATCH_GE, VhdlLexer.DOUBLE_LT, VhdlLexer.DOUBLE_GT, VhdlLexer.AT,
                VhdlLexer.CARET, VhdlLexer.QUESTION, VhdlLexer.BAR, VhdlLexer.LBRACE, VhdlLexer.RBRACE,
            ],
            types);
    }

    /// <summary>Validates that line and block comments are on the comments channel and not seen by the parser.</summary>
    [Fact]
    public void VhdlLexer_GetAllTokens_LineAndBlockComments_UseCommentsChannel()
    {
        // Arrange
        const string text = "a -- line\n/* block\n comment */ b --! doc";

        // Act
        var tokens = Lex(text);

        // Assert
        var comments = tokens.Where(t => t.Channel == VhdlLexer.COMMENTS).ToList();
        Assert.Equal(["-- line", "/* block\n comment */", "--! doc"], comments.Select(t => t.Text));
        Assert.Equal(["a", "b"], LexCode(text).Select(t => t.Text));
    }

    /// <summary>Validates that a tool directive is on the hidden channel.</summary>
    [Fact]
    public void VhdlLexer_GetAllTokens_ToolDirective_UsesHiddenChannel()
    {
        // Arrange
        const string text = "`protect begin\nentity";

        // Act
        var tokens = Lex(text);

        // Assert
        var directive = Assert.Single(tokens, t => t.Type == VhdlLexer.TOOL_DIRECTIVE);
        Assert.Equal(TokenConstants.HiddenChannel, directive.Channel);
        Assert.Equal("`protect begin", directive.Text);
        Assert.Equal(VhdlLexer.ENTITY, Assert.Single(LexCode(text)).Type);
    }

    /// <summary>Validates that a character that is not valid VHDL becomes an error token instead of a lexer error.</summary>
    [Fact]
    public void VhdlLexer_GetAllTokens_InvalidCharacter_ReturnsErrorCharToken()
    {
        // Arrange
        const string text = "a $ b";

        // Act
        var tokens = LexCode(text);

        // Assert
        Assert.Equal([VhdlLexer.IDENTIFIER, VhdlLexer.ERROR_CHAR, VhdlLexer.IDENTIFIER], tokens.Select(t => t.Type));
        Assert.Equal("$", tokens[1].Text);
    }

    /// <summary>
    ///     Validates that a block comment that is not closed before the end of the file becomes one
    ///     unterminated-comment token on the default channel and that the stream stays lossless.
    /// </summary>
    [Fact]
    public void VhdlLexer_GetAllTokens_UnterminatedBlockComment_ReturnsUnterminatedCommentToken()
    {
        // Arrange
        const string text = "a /* c\n d";

        // Act
        var tokens = Lex(text);

        // Assert
        var code = LexCode(text);
        Assert.Equal([VhdlLexer.IDENTIFIER, VhdlLexer.UNTERMINATED_COMMENT], code.Select(t => t.Type));
        Assert.Equal("/* c\n d", code[1].Text);
        Assert.Equal(text, string.Concat(tokens.Select(t => t.Text)));
    }

    /// <summary>
    ///     Validates that a closed block comment stays a comment and only the unclosed comment that follows it
    ///     becomes an unterminated-comment token.
    /// </summary>
    [Fact]
    public void VhdlLexer_GetAllTokens_ClosedThenUnclosedBlockComment_ReturnsCommentThenUnterminated()
    {
        // Arrange
        const string text = "a /* x ** / */ b /* y";

        // Act
        var tokens = Lex(text);

        // Assert
        var comment = Assert.Single(tokens, t => t.Type == VhdlLexer.BLOCK_COMMENT);
        Assert.Equal(VhdlLexer.COMMENTS, comment.Channel);
        Assert.Equal("/* x ** / */", comment.Text);
        var code = LexCode(text);
        Assert.Equal(
            [VhdlLexer.IDENTIFIER, VhdlLexer.IDENTIFIER, VhdlLexer.UNTERMINATED_COMMENT],
            code.Select(t => t.Type));
        Assert.Equal("b", code[1].Text);
        Assert.Equal("/* y", code[2].Text);
        Assert.Equal(text, string.Concat(tokens.Select(t => t.Text)));
    }

    /// <summary>Validates that an unterminated string leaves an error token at its opening quote.</summary>
    [Fact]
    public void VhdlLexer_GetAllTokens_UnterminatedString_ReturnsErrorCharAtQuote()
    {
        // Arrange
        const string text = "s := \"abc;";

        // Act
        var tokens = LexCode(text);

        // Assert
        Assert.Equal(
            [VhdlLexer.IDENTIFIER, VhdlLexer.VAR_ASSIGN, VhdlLexer.ERROR_CHAR, VhdlLexer.IDENTIFIER, VhdlLexer.SEMI],
            tokens.Select(t => t.Type));
        Assert.Equal("\"", tokens[2].Text);
        Assert.Equal(5, tokens[2].Column);
        Assert.Equal("abc", tokens[3].Text);
    }

    /// <summary>Validates that words reserved only by VHDL-2019 are still identifiers.</summary>
    [Fact]
    public void VhdlLexer_GetAllTokens_Vhdl2019Words_ReturnsIdentifiers()
    {
        // Arrange
        const string text = "private view";

        // Act
        var tokens = LexCode(text);

        // Assert
        Assert.All(tokens, t => Assert.Equal(VhdlLexer.IDENTIFIER, t.Type));
    }

    /// <summary>Validates that the token stream is lossless: the token texts concatenate to the original file.</summary>
    [Theory]
    [InlineData("counter.vhd")]
    [InlineData("mux.vhd")]
    [InlineData("common_types.vhd")]
    [InlineData("undocumented.vhd")]
    public void VhdlLexer_GetAllTokens_FixtureFiles_ReproducesSourceText(string fixture)
    {
        // Arrange
        var text = File.ReadAllText(FixturePaths.GetFixtureFilePath(fixture));

        // Act
        var tokens = Lex(text);

        // Assert
        Assert.Equal(text, string.Concat(tokens.Select(t => t.Text)));
        Assert.DoesNotContain(tokens, t => t.Type == VhdlLexer.ERROR_CHAR);
    }
}
