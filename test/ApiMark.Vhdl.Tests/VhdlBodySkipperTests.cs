// Copyright (c) DEMA Consulting
// SPDX-License-Identifier: MIT

using Antlr4.Runtime;
using ApiMark.Vhdl.VhdlAst;
using ApiMark.Vhdl.VhdlAst.Grammar;
using Xunit;

namespace ApiMark.Vhdl.Tests;

/// <summary>Unit tests for <see cref="VhdlBodySkipper"/>.</summary>
public class VhdlBodySkipperTests
{
    /// <summary>Reads of <see cref="IToken.Type"/> allowed per input token by the bounded-read tests.</summary>
    private const int TypeReadsPerToken = 16;

    /// <summary>Lexes a text with <see cref="VhdlLexer"/> and collapses its bodies.</summary>
    /// <param name="text">The VHDL text.</param>
    /// <returns>The collapse result.</returns>
    private static VhdlBodySkipResult Collapse(string text) =>
        VhdlBodySkipper.Collapse(new VhdlLexer(new AntlrInputStream(text)).GetAllTokens());

    /// <summary>
    ///     Renders the default-channel tokens of a result as text, each collapsed body shown as its source
    ///     text in square brackets, so a test can compare the structure with one string.
    /// </summary>
    /// <param name="text">The VHDL text that was collapsed.</param>
    /// <param name="result">The collapse result.</param>
    /// <returns>The tokens joined with single spaces.</returns>
    private static string Shape(string text, VhdlBodySkipResult result) =>
        string.Join(
            " ",
            result.Tokens
                .Where(t => t.Channel == TokenConstants.DefaultChannel)
                .Select(t => t.Type == VhdlLexer.BODY_BLOB
                    ? "[" + text[t.StartIndex..(t.StopIndex + 1)] + "]"
                    : t.Text));

    /// <summary>Gets the number of body tokens in a result.</summary>
    /// <param name="result">The collapse result.</param>
    /// <returns>The number of body tokens.</returns>
    private static int BodyCount(VhdlBodySkipResult result) =>
        result.Tokens.Count(t => t.Type == VhdlLexer.BODY_BLOB);

    /// <summary>Asserts that a text collapses without errors into the given number of bodies and returns the result.</summary>
    /// <param name="text">The VHDL text.</param>
    /// <param name="bodies">The expected number of bodies.</param>
    /// <returns>The collapse result.</returns>
    private static VhdlBodySkipResult AssertCollapsed(string text, int bodies)
    {
        var result = Collapse(text);
        Assert.Empty(result.Errors);
        Assert.Equal(bodies, BodyCount(result));
        return result;
    }

    /// <summary>Gets the source text of an architecture item from its first to its last token.</summary>
    /// <param name="text">The VHDL text that was collapsed.</param>
    /// <param name="tokens">The input tokens, which the item indexes.</param>
    /// <param name="item">The architecture item.</param>
    /// <returns>The source text of the item.</returns>
    private static string ItemText(string text, IList<IToken> tokens, VhdlArchitectureItemSpan item) =>
        text[tokens[item.FirstTokenIndex].StartIndex..(tokens[item.LastTokenIndex].StopIndex + 1)];

    /// <summary>Validates that an architecture full of nested statements becomes one body token ending at its final end.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_ArchitectureWithStatements_CollapsesToOneBodyToken()
    {
        // Arrange
        const string text = """
            architecture rtl of e is
              signal s : bit;
            begin
              p : postponed process (clk) is
              begin
                if rising_edge(clk) then
                  case sel is
                    when "00" => s <= '0';
                    when others => null;
                  end case;
                elsif clk'event then
                  case? sel is when "1-" => null; when others => null; end case?;
                end if;
                for i in 0 to 3 loop
                  while c loop exit; end loop;
                end loop;
              end postponed process p;
              b : block is begin end block b;
            end architecture rtl;
            """;

        // Act
        var result = AssertCollapsed(text, 1);

        // Assert: only the header remains outside the body, and the body runs to the last semicolon
        Assert.StartsWith("architecture rtl of e is [signal s", Shape(text, result), StringComparison.Ordinal);
        Assert.EndsWith("end architecture rtl;]", Shape(text, result), StringComparison.Ordinal);
    }

    /// <summary>Validates that subprogram bodies closed in every end form are skipped.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_NestedSubprogramBodies_Collapsed()
    {
        // Arrange
        const string text = """
            package body p is
              function f1 return integer is begin return 1; end;
              function f2 (a : integer) return integer is begin return a; end f2;
              impure function f3 return integer is begin return 3; end function f3;
              procedure q is
                procedure inner is begin null; end procedure;
              begin
                inner;
              end procedure q;
            end package body p;
            entity e is end;
            """;

        // Act
        var result = AssertCollapsed(text, 2);

        // Assert
        Assert.EndsWith("end package body p;] entity e is [end;]", Shape(text, result), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that subprogram bodies and declarations whose return subtype has a constraint (with or without
    ///     parameters, over several lines) are told apart in a package body and an architecture.
    /// </summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_ConstrainedReturnSubprograms_Collapsed()
    {
        // Arrange
        const string text = """
            package body p is
              function f1 return t(7 downto 0) is begin return x"00"; end;
              function f2 (a : integer) return integer range 0 to 7 is begin return a; end function f2;
              function "+" (l, r : t) return t(0 to 1) is begin return l; end "+";
            end package body p;
            architecture a of e is
              function g1 return bit_vector(7 downto 0);
              impure function g1 return bit_vector(
                7 downto 0) is
              begin
                return x"00";
              end function g1;
            begin
            end architecture a;
            entity e2 is end;
            """;

        // Act
        var result = AssertCollapsed(text, 3);

        // Assert: each unit ends at its own final end clause
        var shape = Shape(text, result);
        Assert.Contains("end package body p;] architecture a of e is [function g1", shape, StringComparison.Ordinal);
        Assert.EndsWith("end architecture a;] entity e2 is [end;]", shape, StringComparison.Ordinal);
    }

    /// <summary>Validates that subprogram declarations, instantiations and attribute specifications do not open constructs.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_SubprogramDeclarationsAndInstantiations_DoNotOpenScopes()
    {
        // Arrange
        const string text = """
            architecture a of e is
              function f (x : integer) return integer;
              procedure p;
              function g is new work.gen generic map (t => integer);
              attribute foreign of f : function is "f";
              attribute foreign of p : procedure is "p";
            begin
            end;
            entity e2 is end;
            """;

        // Act
        var result = AssertCollapsed(text, 2);

        // Assert
        Assert.EndsWith("begin\nend;] entity e2 is [end;]", Shape(text, result), StringComparison.Ordinal);
    }

    /// <summary>Validates that a protected type declaration and body inside a package body are skipped.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_ProtectedTypeBody_Collapsed()
    {
        // Arrange
        const string text = """
            package body p is
              type t is protected
                procedure inc;
              end protected t;
              type t is protected body
                variable n : integer := 0;
                procedure inc is begin n := n + 1; end procedure;
              end protected body t;
            end;
            entity e is end;
            """;

        // Act / Assert
        AssertCollapsed(text, 2);
    }

    /// <summary>Validates that a VHDL-2008 if-generate with labeled alternatives ending in 'end;' is skipped.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_IfGenerateWithAlternativeEnds_Collapsed()
    {
        // Arrange
        const string text = """
            architecture a of e is
            begin
              g : if a1 : (w = 8) generate
                signal s : bit;
              begin
                s <= '1';
              end a1;
              elsif a2 : w = 16 generate
                process begin if c then null; end if; wait; end process;
              end;
              else a3 : generate
              end;
              end generate g;
            end architecture;
            entity e2 is end;
            """;

        // Act / Assert
        AssertCollapsed(text, 2);
    }

    /// <summary>Validates that a VHDL-2008 case-generate with alternatives ending in 'end;' is skipped.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_CaseGenerateWithAlternativeEnds_Collapsed()
    {
        // Arrange
        const string text = """
            architecture a of e is
            begin
              g : case sel generate
                when c1 : "00" =>
                  signal s : bit;
                begin
                  s <= '0';
                end c1;
                when others =>
                  x <= '1';
              end generate g;
            end;
            entity e2 is end;
            """;

        // Act / Assert
        AssertCollapsed(text, 2);
    }

    /// <summary>Validates that a for-generate with a VHDL-2008 body end is skipped.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_ForGenerateWithBodyEnd_Collapsed()
    {
        // Arrange
        const string text = """
            architecture a of e is
            begin
              g : for i in 0 to 3 generate
                signal s : bit;
              begin
                s <= x(i);
              end;
              end generate;
              h : for i in x'range generate
                y(i) <= x(i);
              end generate h;
            end;
            entity e2 is end;
            """;

        // Act / Assert
        AssertCollapsed(text, 2);
    }

    /// <summary>Validates that component declarations open a construct while component instantiations do not.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_ComponentDeclarationAndInstantiation_Collapsed()
    {
        // Arrange
        const string text = """
            architecture a of e is
              component c is
                port (x : in bit);
              end component c;
            begin
              u1 : component c port map (x => s);
              u2 : c port map (x => s);
              u3 : entity work.c port map (x => s);
            end;
            entity e2 is end;
            """;

        // Act / Assert
        AssertCollapsed(text, 2);
    }

    /// <summary>Validates that record and physical types and a nested package in a body are skipped.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_RecordPhysicalTypeAndNestedPackage_Collapsed()
    {
        // Arrange
        const string text = """
            architecture a of e is
              type r is record
                f : bit;
              end record;
              type dist is range 0 to 1000 units
                mm;
                cm = 10 mm;
              end units dist;
              package inner is
                constant k : integer := 1;
              end package inner;
              package body inner is
              end package body;
              package inst is new work.g;
            begin
            end;
            entity e2 is end;
            """;

        // Act / Assert
        AssertCollapsed(text, 2);
    }

    /// <summary>Validates that a package body becomes one body token.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_PackageBody_Collapsed()
    {
        // Arrange
        const string text = "package body p is\n  constant k : integer := 1;\nend package body;\n";

        // Act
        var result = AssertCollapsed(text, 1);

        // Assert
        Assert.Equal("package body p is [constant k : integer := 1;\nend package body;]", Shape(text, result));
    }

    /// <summary>Validates that a configuration with nested block and component configurations is skipped.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_ConfigurationWithBlockConfigurations_Collapsed()
    {
        // Arrange
        const string text = """
            configuration cfg of e is
              for rtl
                for g(0)
                  for u1 : c use entity work.c(rtl);
                  end for;
                end for;
                for all : c
                  use configuration work.c_cfg;
                end for;
              end for;
            end configuration cfg;
            entity e2 is end;
            """;

        // Act / Assert
        AssertCollapsed(text, 2);
    }

    /// <summary>Validates that a VHDL-2008 configuration specification ending in 'end for;' inside an architecture is skipped.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_ConfigurationSpecificationEndFor_Collapsed()
    {
        // Arrange
        const string text = """
            architecture a of e is
              for all : c use entity work.c;
              end for;
              for u2 : c use entity work.c;
            begin
            end;
            entity e2 is end;
            """;

        // Act / Assert
        AssertCollapsed(text, 2);
    }

    /// <summary>Validates that a context declaration body is collapsed while a context reference is passed through.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_ContextDeclaration_Collapsed()
    {
        // Arrange
        const string text = "context ctx is library ieee; use ieee.std_logic_1164.all; end context;\ncontext work.ctx;\nentity e is end;";

        // Act
        var result = AssertCollapsed(text, 2);

        // Assert
        Assert.Equal(
            "context ctx is [library ieee; use ieee.std_logic_1164.all; end context;] context work . ctx ; entity e is [end;]",
            Shape(text, result));
    }

    /// <summary>Validates that the generic and port clauses of an entity stay visible and only the rest is collapsed.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_EntityHeader_PassedThroughRestCollapsed()
    {
        // Arrange
        const string text = "entity e is generic (n : integer := 4); port (a : in bit); begin assert true; end entity;";

        // Act
        var result = AssertCollapsed(text, 1);

        // Assert
        Assert.Equal(
            "entity e is generic ( n : integer := 4 ) ; port ( a : in bit ) ; [begin assert true; end entity;]",
            Shape(text, result));
    }

    /// <summary>
    ///     Validates that every combination of present and absent entity header clauses is passed through and only
    ///     the rest of the entity is collapsed, without errors.
    /// </summary>
    /// <param name="text">The VHDL text.</param>
    /// <param name="expectedShape">The expected rendering of the output.</param>
    [Theory]
    [InlineData("entity e is end;", "entity e is [end;]")]
    [InlineData("entity e is begin end;", "entity e is [begin end;]")]
    [InlineData("entity e is generic (g : integer); end;", "entity e is generic ( g : integer ) ; [end;]")]
    [InlineData("entity e is port (a : bit); signal s : bit; end;", "entity e is port ( a : bit ) ; [signal s : bit; end;]")]
    [InlineData(
        "entity e is GENERIC (g : integer); PORT (a : bit); end;",
        "entity e is GENERIC ( g : integer ) ; PORT ( a : bit ) ; [end;]")]
    public void VhdlBodySkipper_Collapse_EntityHeaderOptionalClauses_PassedThrough(string text, string expectedShape)
    {
        // Act
        var result = AssertCollapsed(text, 1);

        // Assert
        Assert.Equal(expectedShape, Shape(text, result));
    }

    /// <summary>
    ///     Validates that a generic or port clause in an entity header that is not followed by <c>(</c>, or is
    ///     repeated or out of order, is reported instead of being collapsed and accepted as the start of the
    ///     entity body, and that the design units after it are still collapsed.
    /// </summary>
    /// <param name="header">The entity header up to the start of its body.</param>
    /// <param name="expectedError">The expected error.</param>
    [Theory]
    [InlineData(
        "entity e is port a : bit; ",
        "line 1:12 'port' clause in the header of design unit 'entity e' is not followed by '('")]
    [InlineData(
        "entity e is generic g : integer; port (a : bit); ",
        "line 1:12 'generic' clause in the header of design unit 'entity e' is not followed by '('")]
    [InlineData(
        "entity e is generic (g : integer); port; ",
        "line 1:35 'port' clause in the header of design unit 'entity e' is not followed by '('")]
    [InlineData(
        "entity e is port (a : bit); generic (g : integer); ",
        "line 1:28 'generic' clause in the header of design unit 'entity e' is repeated or follows the port clause")]
    [InlineData(
        "entity e is generic (g : integer); generic (h : integer); ",
        "line 1:35 'generic' clause in the header of design unit 'entity e' is repeated or follows the port clause")]
    [InlineData(
        "entity e is port (a : bit); port (b : bit); ",
        "line 1:28 'port' clause in the header of design unit 'entity e' is repeated")]
    public void VhdlBodySkipper_Collapse_MalformedEntityHeaderClause_ReportsError(string header, string expectedError)
    {
        // Arrange
        var text = header + "end; entity e2 is end;";

        // Act
        var result = Collapse(text);

        // Assert: the error is reported at the clause, and the following entity is collapsed separately
        var error = Assert.Single(result.Errors);
        Assert.Equal(expectedError, error);
        Assert.Equal(2, BodyCount(result));
        Assert.EndsWith("end;] entity e2 is [end;]", Shape(text, result), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that an entity header clause without its semicolon stays visible to the parser (which reports
    ///     the missing semicolon), and that a clause whose parentheses are not balanced is reported as an entity
    ///     that is not closed.
    /// </summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_EntityHeaderClauseWithoutSemicolonOrParenthesis_NotAccepted()
    {
        // Arrange
        const string noSemicolon = "entity e is generic (g : integer) port (a : bit) end;";
        const string unbalanced = "entity e is port (a : bit; end; architecture a of e is begin end;";

        // Act
        var noSemicolonResult = AssertCollapsed(noSemicolon, 1);
        var unbalancedResult = Collapse(unbalanced);

        // Assert
        Assert.Equal("entity e is generic ( g : integer ) port ( a : bit ) [end;]", Shape(noSemicolon, noSemicolonResult));
        var error = Assert.Single(unbalancedResult.Errors);
        Assert.Equal("line 1:0 design unit 'entity e' is not closed before end of file", error);
        Assert.Equal(0, BodyCount(unbalancedResult));
    }

    /// <summary>Validates that package declarations and instantiations are passed through token by token.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_PackageDeclarationAndInstantiation_PassedThrough()
    {
        // Arrange
        const string text = "library ieee;\npackage p is\n  function f return bit;\nend package;\npackage q is new work.g;\n";

        // Act
        var result = AssertCollapsed(text, 0);

        // Assert
        Assert.Equal(
            "library ieee ; package p is function f return bit ; end package ; package q is new work . g ;",
            Shape(text, result));
    }

    /// <summary>Validates that a body token carries the exact source range, line and column of the collapsed text.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_BodyToken_CoversExactSourceRange()
    {
        // Arrange
        const string text = "architecture a of e is -- c\n  signal s : bit;\nbegin\nend a; -- tail\n";

        // Act
        var result = AssertCollapsed(text, 1);

        // Assert: the comment in front of the body and the trailing comment are kept, the body spans its text
        var body = Assert.Single(result.Tokens, t => t.Type == VhdlLexer.BODY_BLOB);
        Assert.Equal("signal s : bit;\nbegin\nend a;", text[body.StartIndex..(body.StopIndex + 1)]);
        Assert.Equal(2, body.Line);
        Assert.Equal(2, body.Column);
        Assert.Equal(VhdlBodySkipper.BodyTokenText, body.Text);
        Assert.Contains(result.Tokens, t => t.Text == "-- c");
        Assert.Contains(result.Tokens, t => t.Text == "-- tail");
    }

    /// <summary>Validates that several design units in one file are each collapsed.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_MultipleUnits_EachCollapsed()
    {
        // Arrange
        const string text = """
            entity e is end;
            architecture a of e is begin end;
            architecture b of work.e is begin end architecture;
            package body p is end;
            configuration c of e is for a end for; end;
            """;

        // Act
        var result = AssertCollapsed(text, 5);

        // Assert
        Assert.Contains("architecture b of work . e is [begin end architecture;]", Shape(text, result), StringComparison.Ordinal);
    }

    /// <summary>Validates that reserved words inside parentheses (group templates, interface subprograms) do not open constructs.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_KeywordsInsideParentheses_DoNotOpenScopes()
    {
        // Arrange
        const string text = """
            architecture a of e is
              group pair is (signal, function <>);
              component c is
                generic (function f (x : integer) return integer is <>; package p is new work.g generic map (<>));
              end component;
            begin
              u : block (guard_cond) is begin end block;
            end;
            entity e2 is end;
            """;

        // Act / Assert
        AssertCollapsed(text, 2);
    }

    /// <summary>Validates that an architecture that is not closed before the end of the file is reported with its line.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_UnclosedArchitecture_ReportsErrorWithLine()
    {
        // Arrange
        const string text = "entity e is end;\narchitecture rtl of e is\nbegin\n  process begin wait; end process;\n";

        // Act
        var result = Collapse(text);

        // Assert
        var error = Assert.Single(result.Errors);
        Assert.Equal("line 2:0 design unit 'architecture rtl' is not closed before end of file", error);
    }

    /// <summary>Validates that a design-unit end clause arriving while a construct is still open is reported.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_UnitEndWithOpenConstruct_ReportsError()
    {
        // Arrange
        const string text = "architecture rtl of e is\nbegin\n  process begin\n    wait;\nend architecture;\n";

        // Act
        var result = Collapse(text);

        // Assert
        var error = Assert.Single(result.Errors);
        Assert.Equal(
            "line 5:0 'end architecture' closes design unit 'architecture rtl' while 'process' opened at line 3 is still open",
            error);
    }

    /// <summary>Validates that an invalid character inside a collapsed body is reported.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_InvalidCharacterInBody_ReportsError()
    {
        // Arrange
        const string text = "architecture rtl of e is\nbegin\n  y <= $x;\nend;\n";

        // Act
        var result = Collapse(text);

        // Assert
        var error = Assert.Single(result.Errors);
        Assert.Equal("line 3:7 unexpected character '$'", error);
    }

    /// <summary>
    ///     Validates that an invalid character outside a body (in a package declaration or an entity header,
    ///     including the opening quote of an unterminated string) is reported with its line and column.
    /// </summary>
    /// <param name="text">The VHDL text.</param>
    /// <param name="expected">The expected error.</param>
    [Theory]
    [InlineData("package p is\n  constant c : integer := 1 $ 2;\nend package p;\n", "line 2:28 unexpected character '$'")]
    [InlineData("entity e is\n  generic (g : integer := 1 $ 2);\nend entity e;\n", "line 2:28 unexpected character '$'")]
    [InlineData("entity e is\n  port (a : in bit$);\nend entity e;\n", "line 2:18 unexpected character '$'")]
    [InlineData("package p is\n  constant s : string := \"abc;\nend package p;\n", "line 2:25 unexpected character '\"'")]
    public void VhdlBodySkipper_Collapse_InvalidCharacterOutsideBody_ReportsError(string text, string expected)
    {
        // Arrange: inputs from InlineData

        // Act
        var result = Collapse(text);

        // Assert
        var error = Assert.Single(result.Errors);
        Assert.Equal(expected, error);
    }

    /// <summary>Validates that a block comment that is not closed before the end of the file is reported.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_UnterminatedBlockComment_ReportsError()
    {
        // Arrange
        const string text = "package p is\n  /* open\n  constant c : integer := 1;\nend package p;\n";

        // Act
        var result = Collapse(text);

        // Assert
        var error = Assert.Single(result.Errors);
        Assert.Equal("line 2:2 unterminated block comment", error);
    }

    /// <summary>
    ///     Validates that an unterminated block comment inside a body is reported first, followed by the
    ///     error for the body that the comment leaves unclosed.
    /// </summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_UnterminatedBlockCommentInBody_ReportsError()
    {
        // Arrange
        const string text = "architecture rtl of e is\nbegin\n  /* x\nend;\n";

        // Act
        var result = Collapse(text);

        // Assert
        Assert.Equal(
            [
                "line 3:2 unterminated block comment",
                "line 1:0 design unit 'architecture rtl' is not closed before end of file",
            ],
            result.Errors);
    }

    /// <summary>Validates that invalid characters are reported before the structural errors they may cause.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_ErrorsListInvalidCharactersFirst()
    {
        // Arrange
        const string text = "architecture rtl of e is\nbegin\n  process begin wait; end process;\n  y <= $x;\n";

        // Act
        var result = Collapse(text);

        // Assert
        Assert.Equal(
            [
                "line 4:7 unexpected character '$'",
                "line 1:0 design unit 'architecture rtl' is not closed before end of file",
            ],
            result.Errors);
    }

    /// <summary>
    ///     Validates that parentheses nested deeper than the limit in any text passed to the parser are reported
    ///     once.
    /// </summary>
    /// <param name="template">VHDL text in which <c>NESTED</c> is replaced by the nested parentheses.</param>
    [Theory]
    [InlineData("package p is constant k : integer := NESTED; end;")]
    [InlineData("entity e is generic (g : integer := NESTED); end;")]
    [InlineData("architecture a of NESTED is begin end;")]
    public void VhdlBodySkipper_Collapse_ExcessiveParenthesisNesting_ReportsError(string template)
    {
        // Arrange
        var depth = VhdlBodySkipper.MaxParenthesisDepth + 10;
        var nested = new string('(', depth) + "1" + new string(')', depth);
        var text = template.Replace("NESTED", nested, StringComparison.Ordinal);

        // Act
        var result = Collapse(text);

        // Assert
        var error = Assert.Single(result.Errors);
        Assert.Contains($"parentheses are nested deeper than {VhdlBodySkipper.MaxParenthesisDepth} levels", error, StringComparison.Ordinal);
    }

    /// <summary>Validates that deep nesting inside a collapsed body is not limited, because the parser never sees it.</summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_DeepNestingInsideBody_NotReported()
    {
        // Arrange
        const int depth = 1000;
        var text = "architecture a of e is begin y <= " + new string('(', depth) + "x" + new string(')', depth) +
                   "; end;";

        // Act / Assert
        AssertCollapsed(text, 1);
    }

    /// <summary>
    ///     Validates that an architecture declaration that nests parentheses deeper than the parser limit is
    ///     collapsed without an error but not reported as an item, while a declaration at the limit is.
    /// </summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_DeeplyNestedArchitectureDeclaration_NotReported()
    {
        // Arrange
        static string Nested(int depth) => new string('(', depth) + "0" + new string(')', depth);
        var text = $"architecture a of e is constant deep : t := {Nested(VhdlBodySkipper.MaxParenthesisDepth + 1)}; " +
                   $"constant ok : t := {Nested(VhdlBodySkipper.MaxParenthesisDepth)}; begin end;";
        var tokens = new VhdlLexer(new AntlrInputStream(text)).GetAllTokens();

        // Act
        var result = VhdlBodySkipper.Collapse(tokens);

        // Assert
        Assert.Empty(result.Errors);
        var item = Assert.Single(result.ArchitectureItems);
        Assert.StartsWith("constant ok", ItemText(text, tokens, item), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that an architecture header with something other than a name between <c>of</c> and
    ///     <c>is</c> is not recognized and is passed through for the parser to report.
    /// </summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_ArchitectureHeaderWithoutEntityName_PassedThrough()
    {
        // Arrange
        const string text = "architecture a of (e) is begin end;";

        // Act
        var result = AssertCollapsed(text, 0);

        // Assert
        Assert.Equal("architecture a of ( e ) is begin end ;", Shape(text, result));
    }

    /// <summary>
    ///     Validates that end clauses that do not match the open constructs are tolerated: a typed end closes the
    ///     nearest matching construct and discards the constructs opened after it, a typed end with no matching
    ///     construct is ignored, and a bare end closes the innermost construct. The body still ends at the
    ///     unit's end clause, without errors.
    /// </summary>
    /// <param name="body">Statements of the architecture body, ending with the unit's end clause.</param>
    [Theory]
    [InlineData("process begin if c then null; end process; end architecture;")]
    [InlineData("end process; end loop; end architecture;")]
    [InlineData("process begin if c then null; end; end; end;")]
    public void VhdlBodySkipper_Collapse_MismatchedNestedEnd_Tolerated(string body)
    {
        // Arrange
        var text = "architecture a of e is begin " + body + " entity e2 is end;";

        // Act
        var result = AssertCollapsed(text, 2);

        // Assert: the architecture body ends exactly at its own end clause
        Assert.Equal("architecture a of e is [begin " + body + "] entity e2 is [end;]", Shape(text, result));
    }

    /// <summary>
    ///     Validates that a body holding 100,000 <c>end</c> reserved words before one semicolon (or before the
    ///     end of the file) is collapsed with a bounded number of reads of each token's type, and that the first
    ///     <c>end</c>, which is not terminated by a semicolon, is reported.
    /// </summary>
    /// <remarks>
    ///     The tokens are wrapped so that every read of <see cref="IToken.Type"/> is counted against a budget
    ///     of a fixed number of reads per token; a scan that revisits the tokens after every <c>end</c>
    ///     exceeds the budget and fails quickly instead of running for minutes.
    /// </remarks>
    /// <param name="closed">Whether a semicolon follows the <c>end</c> words.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void VhdlBodySkipper_Collapse_ManyEndsBeforeSemicolon_ReadsEachTokenBoundedTimes(bool closed)
    {
        // Arrange
        const int ends = 100_000;
        const string head = "architecture a of e is begin ";
        var text = head + string.Join(" ", Enumerable.Repeat("end", ends)) +
                   (closed ? " ; entity e2 is end;" : string.Empty);
        var lexed = new VhdlLexer(new AntlrInputStream(text)).GetAllTokens();
        var budget = new TypeReadBudget(TypeReadsPerToken * lexed.Count);
        var tokens = lexed.Select(t => (IToken)new CountingToken(t, budget)).ToList();

        // Act
        var result = VhdlBodySkipper.Collapse(tokens);

        // Assert: the first end clause stops at the second 'end', so the body is only 'begin end'
        Assert.InRange(budget.Reads, 1, budget.Limit);
        var error = Assert.Single(result.Errors);
        Assert.Equal($"line 1:{head.Length} end clause is not terminated by ';' (found 'end')", error);
        Assert.Equal(closed ? 2 : 1, BodyCount(result));
        Assert.StartsWith("architecture a of e is [begin end] end end", Shape(text, result), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that 100,000 open constructs followed by 100,000 typed end clauses that match none of them
    ///     are collapsed into one body token, and that the unit end reports the construct still open.
    /// </summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_ManyUnmatchedTypedEnds_ReportsOpenConstruct()
    {
        // Arrange
        const int count = 100_000;
        var text = "architecture a of e is begin " + string.Concat(Enumerable.Repeat("process ", count)) +
                   string.Concat(Enumerable.Repeat("end loop; ", count)) + "end architecture;";
        var column = text.LastIndexOf("end architecture", StringComparison.Ordinal);

        // Act
        var result = Collapse(text);

        // Assert
        var error = Assert.Single(result.Errors);
        Assert.Equal(
            $"line 1:{column} 'end architecture' closes design unit 'architecture a' while 'process' opened at line 1 is still open",
            error);
        Assert.Equal(1, BodyCount(result));
    }

    /// <summary>
    ///     Validates that a <c>function</c> directly followed by another subprogram keyword does not open a
    ///     subprogram construct.
    /// </summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_SubprogramKeywordWithoutSpecification_DoesNotOpenScope()
    {
        // Arrange
        const string text = "architecture a of e is function function f return t is begin end; begin end;";

        // Act
        var result = AssertCollapsed(text, 1);

        // Assert
        Assert.Equal(
            "architecture a of e is [function function f return t is begin end; begin end;]",
            Shape(text, result));
    }

    /// <summary>
    ///     Validates that 100,000 end clauses that each lack their semicolon are each counted, with a bounded
    ///     number of reads of each token's type.
    /// </summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_ManyUnterminatedEndClauses_ReadsEachTokenBoundedTimes()
    {
        // Arrange
        const int count = 100_000;
        var text = "architecture a of e is begin " + string.Concat(Enumerable.Repeat("if c then end if x ", count)) +
                   "end architecture;";
        var lexed = new VhdlLexer(new AntlrInputStream(text)).GetAllTokens();
        var budget = new TypeReadBudget(TypeReadsPerToken * lexed.Count);
        var tokens = lexed.Select(t => (IToken)new CountingToken(t, budget)).ToList();

        // Act
        var result = VhdlBodySkipper.Collapse(tokens);

        // Assert: every 'end if x' is counted (the kept ones are reported at the next 'if'), and the unit still
        // ends at its own end clause
        Assert.InRange(budget.Reads, 1, budget.Limit);
        Assert.Equal(count, result.ErrorCount);
        Assert.Equal(VhdlAstParser.MaxReportedErrors, result.Errors.Count);
        Assert.All(result.Errors, e => Assert.EndsWith("(found 'if')", e, StringComparison.Ordinal));
        Assert.Equal(1, BodyCount(result));
    }

    /// <summary>
    ///     Validates that the last of several end clauses without their semicolon, which runs into the unit's own
    ///     end clause, is reported at that <c>end</c>.
    /// </summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_UnterminatedEndClauseBeforeUnitEnd_ReportsFoundEnd()
    {
        // Arrange
        const string text = "architecture a of e is begin if c then end if x if c then end if x end architecture;";

        // Act
        var result = Collapse(text);

        // Assert
        Assert.Equal(2, result.ErrorCount);
        Assert.EndsWith("(found 'if')", result.Errors[0], StringComparison.Ordinal);
        Assert.EndsWith("(found 'end')", result.Errors[^1], StringComparison.Ordinal);
        Assert.Equal(1, BodyCount(result));
    }

    /// <summary>
    ///     Validates that, for 20,000 invalid characters, only the first
    ///     <see cref="VhdlAstParser.MaxReportedErrors"/> errors are kept, in the order found, while all of them are
    ///     counted.
    /// </summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_ExcessiveInvalidCharacters_KeepsBoundedErrorList()
    {
        // Arrange
        const int count = 20_000;
        var text = "architecture a of e is begin " + new string('$', count) + " end architecture;";

        // Act
        var result = Collapse(text);

        // Assert
        Assert.Equal(count, result.ErrorCount);
        Assert.Equal(VhdlAstParser.MaxReportedErrors, result.Errors.Count);
        Assert.Equal("line 1:29 unexpected character '$'", result.Errors[0]);
        Assert.Equal($"line 1:{29 + VhdlAstParser.MaxReportedErrors - 1} unexpected character '$'", result.Errors[^1]);
    }

    /// <summary>
    ///     Validates that every valid end-clause form (closing reserved words, labels and names, operator symbols,
    ///     extended identifiers, and the VHDL-2008 generate alternative ends) ends exactly where its semicolon is.
    /// </summary>
    /// <param name="unit">A design unit whose body uses the end-clause forms.</param>
    [Theory]
    [InlineData("architecture a of e is begin p : postponed process begin wait; end postponed process p; end architecture a;")]
    [InlineData("package body p is type t is protected body end protected body t; end package body p;")]
    [InlineData("package body p is function \"+\" (l, r : t) return t is begin return l; end \"+\"; end package body;")]
    [InlineData("package body p is function \"and\" (l, r : t) return t is begin return l; end function \"and\"; end;")]
    [InlineData("architecture \\a b\\ of e is begin end \\a b\\;")]
    [InlineData("architecture a of e is type r is record f : bit; end record r; type d is range 0 to 9 units u; end units d; begin end;")]
    [InlineData("architecture a of e is component c is end component c; begin b : block begin end block b; end a;")]
    [InlineData("architecture a of e is begin process begin case? s is when others => null; end case? l; wait; end process; end;")]
    [InlineData("architecture a of e is begin g : if a1 : c generate end a1; elsif d generate end; else generate end; end generate g; end;")]
    [InlineData("configuration c of e is for a for u : c use entity work.c; end for; end for; end configuration c;")]
    [InlineData("context c is library ieee; end context c;")]
    [InlineData("entity e is end entity e;")]
    public void VhdlBodySkipper_Collapse_ValidEndClauseForms_Collapsed(string unit)
    {
        // Arrange
        var text = unit + " entity e2 is end;";

        // Act
        var result = AssertCollapsed(text, 2);

        // Assert: the unit's body ends at its own final end clause
        var lastEnd = unit[(unit.LastIndexOf(" end", StringComparison.Ordinal) + 1)..];
        Assert.EndsWith(lastEnd + "] entity e2 is [end;]", Shape(text, result), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that an end clause without its semicolon is reported at its <c>end</c> and stops in front of
    ///     the first token that does not fit the end-clause shape, so it does not swallow what follows.
    /// </summary>
    /// <param name="text">The VHDL text.</param>
    /// <param name="expectedError">The expected single error.</param>
    /// <param name="expectedShape">The expected rendering of the collapsed output.</param>
    [Theory]
    [InlineData(
        "architecture a of e is end architecture\nentity b is end;",
        "line 1:23 end clause is not terminated by ';' (found 'entity')",
        "architecture a of e is [end architecture] entity b is [end;]")]
    [InlineData(
        "architecture a of e is begin end\nlibrary ieee; entity b is end;",
        "line 1:29 end clause is not terminated by ';' (found 'library')",
        "architecture a of e is [begin end] library ieee ; entity b is [end;]")]
    [InlineData(
        "architecture a of e is begin end architecture a b; entity e2 is end;",
        "line 1:29 end clause is not terminated by ';' (found 'b')",
        "architecture a of e is [begin end architecture a] b ; entity e2 is [end;]")]
    [InlineData(
        "architecture a of e is begin end architecture a",
        "line 1:29 end clause is not terminated by ';' (found end of file)",
        "architecture a of e is [begin end architecture a]")]
    [InlineData(
        "architecture a of e is begin process begin if c then end if s <= '1'; wait; end process; end; entity e2 is end;",
        "line 1:53 end clause is not terminated by ';' (found '<=')",
        "architecture a of e is [begin process begin if c then end if s <= '1'; wait; end process; end;] entity e2 is [end;]")]
    [InlineData(
        "architecture a of e is begin end /* x\n",
        "line 1:29 end clause is not terminated by ';' (found '/* x...')",
        "architecture a of e is [begin end] /* x\n")]
    public void VhdlBodySkipper_Collapse_EndClauseWithoutSemicolon_ReportsError(
        string text,
        string expectedError,
        string expectedShape)
    {
        // Act
        var result = Collapse(text);

        // Assert
        Assert.Equal(expectedError, result.Errors[^1]);
        Assert.Equal(expectedShape, Shape(text, result));
    }

    /// <summary>
    ///     Validates that a stray closing parenthesis in a body does not change the parenthesis depth of the tokens
    ///     after it: the constructs that follow are still opened and matched, and an unclosed one is reported.
    /// </summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_StrayClosingParenthesis_ConstructsAfterItMatched()
    {
        // Arrange
        const string closed = "architecture a of e is begin y <= ); process begin wait; end process; end architecture;";
        const string open = "architecture a of e is begin y <= ); process begin wait; end architecture;";
        const string text = closed + " entity e2 is end;";

        // Act
        var closedResult = AssertCollapsed(text, 2);
        var openResult = Collapse(open);

        // Assert
        Assert.EndsWith("end process; end architecture;] entity e2 is [end;]", Shape(text, closedResult), StringComparison.Ordinal);
        var error = Assert.Single(openResult.Errors);
        Assert.Equal(
            "line 1:57 'end architecture' closes design unit 'architecture a' while 'process' opened at line 1 is still open",
            error);
    }

    /// <summary>
    ///     Validates that the kind of a generate is decided with the same parenthesis depth as the rest of the
    ///     scan: a stray closing parenthesis in an if-generate condition leaves the if-generate recognized, so its
    ///     <c>end generate</c> closes it.
    /// </summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_StrayClosingParenthesisInGenerateCondition_IfGenerateMatched()
    {
        // Arrange
        const string text = "architecture a of e is begin g : if c) generate s <= '1'; end generate g; end architecture; entity e2 is end;";

        // Act
        var result = AssertCollapsed(text, 2);

        // Assert
        Assert.EndsWith("end generate g; end architecture;] entity e2 is [end;]", Shape(text, result), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the type, subtype, constant and signal declarations of an architecture's declarative
    ///     part and its labeled processes (plain and postponed) are reported in source order with their token
    ///     ranges.
    /// </summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_ArchitectureDeclarationsAndProcesses_ItemsReported()
    {
        // Arrange
        const string text = """
            architecture rtl of e is
              type state_t is (idle, running);
              type rec_t is record a : bit; b : bit; end record rec_t;
              subtype byte_t is bit_vector(7 downto 0);
              constant K : natural := 0;
              signal s, t : bit := '0';
              shared variable v : integer;
            begin
              s <= t;
              p1 : process (s) begin end process p1;
              p2 : postponed process (s) begin end postponed process p2;
              process (s) begin end process;
            end architecture rtl;
            """;
        var tokens = new VhdlLexer(new AntlrInputStream(text)).GetAllTokens();

        // Act
        var result = VhdlBodySkipper.Collapse(tokens);

        // Assert: each declaration runs from its reserved word to its semicolon; a process is reported at its label
        Assert.Empty(result.Errors);
        var body = Assert.Single(result.Tokens, t => t.Type == VhdlLexer.BODY_BLOB);
        Assert.All(result.ArchitectureItems, item => Assert.Equal(body.StartIndex, item.BodyStartIndex));
        Assert.Equal(
            new[]
            {
                "type state_t is (idle, running);",
                "type rec_t is record a : bit; b : bit; end record rec_t;",
                "subtype byte_t is bit_vector(7 downto 0);",
                "constant K : natural := 0;",
                "signal s, t : bit := '0';",
            },
            result.ArchitectureItems
                .Where(i => i.Kind == VhdlArchitectureItemKind.Declaration)
                .Select(i => ItemText(text, tokens, i)));
        Assert.Equal(
            new[] { "p1", "p2" },
            result.ArchitectureItems
                .Where(i => i.Kind == VhdlArchitectureItemKind.Process)
                .Select(i => ItemText(text, tokens, i)));
    }

    /// <summary>
    ///     Validates that declarations and processes nested in subprogram bodies, protected bodies, blocks,
    ///     generates and processes, an entity class after a colon, and items outside architectures are not
    ///     reported.
    /// </summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_NestedDeclarationsAndProcesses_NotReported()
    {
        // Arrange
        const string text = """
            entity e is
              signal entity_signal : bit;
            end entity e;
            package body pb is
              constant PB_CONSTANT : natural := 1;
            end package body pb;
            architecture rtl of e is
              function f return bit is
                constant LOCAL : bit := '0';
              begin
                return LOCAL;
              end function f;
              type pt is protected body
                variable count : natural;
              end protected body pt;
              attribute keep of top : signal is true;
              signal top : bit;
            begin
              b : block is
                signal block_signal : bit;
              begin
                bp : process begin wait; end process bp;
              end block b;
              g : for i in 0 to 1 generate
                gp : process begin wait; end process gp;
              end generate g;
              outer : process
                constant PROCESS_CONSTANT : bit := '1';
              begin
                wait;
              end process outer;
            end architecture rtl;
            """;
        var tokens = new VhdlLexer(new AntlrInputStream(text)).GetAllTokens();

        // Act
        var result = VhdlBodySkipper.Collapse(tokens);

        // Assert: only the protected type body, the top-level signal and the outer process are directly in the body
        Assert.Empty(result.Errors);
        Assert.Equal(
            new[]
            {
                (VhdlArchitectureItemKind.Declaration, "type pt is protected body\n    variable count : natural;\n  end protected body pt;"),
                (VhdlArchitectureItemKind.Declaration, "signal top : bit;"),
                (VhdlArchitectureItemKind.Process, "outer"),
            },
            result.ArchitectureItems.Select(i => (i.Kind, ItemText(text, tokens, i).ReplaceLineEndings("\n"))));
    }

    /// <summary>
    ///     Validates that recording architecture items leaves the collapsed body as one token with the same
    ///     shape as before.
    /// </summary>
    [Fact]
    public void VhdlBodySkipper_Collapse_ArchitectureItems_BodyStillOneToken()
    {
        // Arrange
        const string text = "architecture a of e is signal s : bit; begin p : process begin end process p; end architecture a;";

        // Act
        var result = AssertCollapsed(text, 1);

        // Assert
        Assert.Equal(2, result.ArchitectureItems.Count);
        Assert.Equal(
            "architecture a of e is [signal s : bit; begin p : process begin end process p; end architecture a;]",
            Shape(text, result));
    }

    /// <summary>Shared counter of token type reads that fails once a limit is exceeded.</summary>
    /// <param name="limit">The number of reads allowed.</param>
    private sealed class TypeReadBudget(long limit)
    {
        /// <summary>Gets the number of reads allowed.</summary>
        public long Limit { get; } = limit;

        /// <summary>Gets the number of reads so far.</summary>
        public long Reads { get; private set; }

        /// <summary>Counts one read.</summary>
        /// <exception cref="InvalidOperationException">Thrown when the read exceeds the limit.</exception>
        public void Read()
        {
            if (++Reads > Limit)
            {
                throw new InvalidOperationException($"token types were read more than {Limit} times");
            }
        }
    }

    /// <summary>Token wrapper that counts the reads of its type.</summary>
    /// <param name="inner">The wrapped token.</param>
    /// <param name="budget">The shared read counter.</param>
    private sealed class CountingToken(IToken inner, TypeReadBudget budget) : IToken
    {
        /// <inheritdoc/>
        public string Text => inner.Text;

        /// <inheritdoc/>
        public int Type
        {
            get
            {
                budget.Read();
                return inner.Type;
            }
        }

        /// <inheritdoc/>
        public int Line => inner.Line;

        /// <inheritdoc/>
        public int Column => inner.Column;

        /// <inheritdoc/>
        public int Channel => inner.Channel;

        /// <inheritdoc/>
        public int TokenIndex => inner.TokenIndex;

        /// <inheritdoc/>
        public int StartIndex => inner.StartIndex;

        /// <inheritdoc/>
        public int StopIndex => inner.StopIndex;

        /// <inheritdoc/>
        public ITokenSource TokenSource => inner.TokenSource;

        /// <inheritdoc/>
        public ICharStream InputStream => inner.InputStream;
    }
}
