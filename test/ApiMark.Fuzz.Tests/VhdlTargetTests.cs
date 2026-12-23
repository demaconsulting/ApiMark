using System.Text;
using ApiMark.Fuzz.Targets;
using ApiMark.Vhdl.VhdlAst;
using Xunit;

namespace ApiMark.Fuzz.Tests;

/// <summary>
///     Tests of the VHDL fuzz target itself: that it accepts the documented syntax error of the parser and nothing
///     else, that it handles the nesting limits as documented errors, and that its oracle reports a model that breaks
///     a promise of the parser.
/// </summary>
/// <remarks>
///     A target that never fails proves nothing, so the acceptance rule and the oracle are fed fabricated defects
///     here, and each violation of the oracle is put on the last item it checks, so an unchecked trailing item would
///     be seen.
/// </remarks>
public class VhdlTargetTests
{
    /// <summary>A valid source with an entity, its generics and ports, an architecture, and a generic package.</summary>
    private const string ValidSource =
        """
        --! @brief A counter.
        entity counter is
            generic (WIDTH : natural := 8; \max count\ : natural := 255);
            port (clk, rst : in bit; count : out bit_vector(WIDTH - 1 downto 0));
        end entity counter;

        architecture rtl of counter is
            signal s : bit;
        begin
        end architecture rtl;

        package gen_pkg is
            generic (N : positive := 4);
            constant SIZE : positive := N;
        end package gen_pkg;
        """;

    /// <summary>
    ///     Verifies that a valid source is parsed and its model passes the oracles.
    /// </summary>
    [Fact]
    public void VhdlTarget_Run_FixtureEntity_ReturnsNormally()
    {
        // Arrange
        var data = Encoding.UTF8.GetBytes(ValidSource);

        // Act - the whole target, with its oracles, and the parser alone for the assertion
        VhdlTarget.Run(data);
        var model = VhdlAstParser.Parse(VhdlTarget.DisplayName, ValidSource);

        // Assert - the source was parsed, so the oracles saw a real model
        var entity = Assert.Single(model.Entities);
        Assert.Equal("counter", entity.Name);
        Assert.Equal(2, entity.Generics.Count);
        Assert.Equal(3, entity.Ports.Count);
        Assert.Equal("gen_pkg", Assert.Single(model.Packages).Name);
    }

    /// <summary>
    ///     Verifies that a source with a syntax error is handled: the documented error of the parser is not a defect.
    /// </summary>
    [Fact]
    public void VhdlTarget_Run_SyntaxError_ReturnsNormally()
    {
        // Arrange - a port clause without its closing parenthesis
        var data = Encoding.UTF8.GetBytes("entity e is port (a : in bit; end entity;");

        // Act and Assert - no exception escapes
        VhdlTarget.Run(data);
    }

    /// <summary>
    ///     Verifies that parentheses nested one level deeper than the limit of the body skipper are a documented
    ///     error, and that parentheses at the limit are parsed.
    /// </summary>
    [Fact]
    public void VhdlTarget_Run_ParenthesesDeeperThanLimit_ReturnsNormally()
    {
        // Arrange - a constant whose value is nested 257 levels deep, and one nested 256 levels deep
        static string Package(int depth) =>
            $"package p is constant k : integer := {new string('(', depth)}1{new string(')', depth)}; end package;";
        var over = Package(257);
        var atLimit = Package(256);

        // Act - the whole target for both, and the parser alone for the assertions
        VhdlTarget.Run(Encoding.UTF8.GetBytes(over));
        VhdlTarget.Run(Encoding.UTF8.GetBytes(atLimit));
        var error = Assert.Throws<InvalidOperationException>(() => VhdlAstParser.Parse(VhdlTarget.DisplayName, over));
        var model = VhdlAstParser.Parse(VhdlTarget.DisplayName, atLimit);

        // Assert - the deeper source is the documented error; the other one is parsed
        Assert.True(VhdlTarget.IsDocumentedFailure(error));
        Assert.Equal("p", Assert.Single(model.Packages).Name);
    }

    /// <summary>
    ///     Verifies that package declarations nested beyond the rule-depth limit of the parser are a documented error,
    ///     not a stack overflow.
    /// </summary>
    [Fact]
    public void VhdlTarget_Run_PackagesNestedBeyondParserLimit_ReturnsNormally()
    {
        // Arrange - 2,000 nested package declarations
        var source = string.Concat(Enumerable.Repeat("package p is ", 2000)) + string.Concat(Enumerable.Repeat("end;", 2000));

        // Act - the whole target, and the parser alone for the assertion
        VhdlTarget.Run(Encoding.UTF8.GetBytes(source));
        var error = Assert.Throws<InvalidOperationException>(() => VhdlAstParser.Parse(VhdlTarget.DisplayName, source));

        // Assert - the nesting error is the documented error
        Assert.True(VhdlTarget.IsDocumentedFailure(error));
        Assert.Contains("nested too deeply", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that bytes that are not valid UTF-8 are handled: they decode to replacement characters, which the
    ///     lexer reports as invalid characters.
    /// </summary>
    [Fact]
    public void VhdlTarget_Run_InvalidUtf8_ReturnsNormally()
    {
        // Arrange - an entity with a lone continuation byte and a truncated sequence in it
        byte[] data = [.. Encoding.UTF8.GetBytes("entity e is "), 0x80, 0xE2, 0x82, .. Encoding.UTF8.GetBytes(" end;")];

        // Act and Assert - no exception escapes
        VhdlTarget.Run(data);
    }

    /// <summary>
    ///     Verifies that the acceptance rule accepts a real syntax error of the parser.
    /// </summary>
    [Fact]
    public void VhdlTarget_IsDocumentedFailure_ParserSyntaxError_IsAccepted()
    {
        // Arrange - the error the parser throws for an invalid character
        var error = Assert.Throws<InvalidOperationException>(() => VhdlAstParser.Parse(VhdlTarget.DisplayName, "entity e is $ end;"));

        // Act
        var accepted = VhdlTarget.IsDocumentedFailure(error);

        // Assert
        Assert.True(accepted);
    }

    /// <summary>
    ///     Verifies that the acceptance rule rejects every <see cref="InvalidOperationException"/> that is not the
    ///     parser's syntax error: one thrown elsewhere with the right message, one with another message or another
    ///     file name, one with an inner exception, and a subtype.
    /// </summary>
    [Fact]
    public void VhdlTarget_IsDocumentedFailure_UndocumentedInvalidOperation_IsDefect()
    {
        // Arrange - a real error of the parser for an input that the parser names by another file name
        var otherFile = Assert.Throws<InvalidOperationException>(() => VhdlAstParser.Parse("/other.vhd", "entity e is $ end;"));
        var message = VhdlTarget.SyntaxErrorPrefix + "line 1:12 unexpected character '$'";

        // Act and Assert - the right message thrown by the test assembly, not by the VHDL library
        Assert.False(VhdlTarget.IsDocumentedFailure(ThrowAndCatch(() => new InvalidOperationException(message))));

        // Act and Assert - the right thrower, but another file name in the prefix
        Assert.False(VhdlTarget.IsDocumentedFailure(otherFile));

        // Act and Assert - an inner exception, and a subtype
        Assert.False(VhdlTarget.IsDocumentedFailure(new InvalidOperationException(message, new FormatException())));
        Assert.False(VhdlTarget.IsDocumentedFailure(ThrowAndCatch(() => new ObjectDisposedException(message))));
    }

    /// <summary>
    ///     Verifies that the oracle reports a name that is not written in the source, put on the last port of the
    ///     last entity so that an unchecked trailing item would be seen, and on the last generic of the last package.
    /// </summary>
    [Fact]
    public void VhdlTarget_CheckModel_NameNotInSource_ThrowsFuzzCrashException()
    {
        // Arrange - the real model, with the last port, or the last package generic, renamed to a name not in the source
        var model = VhdlAstParser.Parse(VhdlTarget.DisplayName, ValidSource);
        var entity = model.Entities[^1];
        var ports = entity.Ports.ToList();
        ports[^1] = ports[^1] with { Name = "missing_port" };
        var badPort = model with { Entities = [.. model.Entities.SkipLast(1), entity with { Ports = ports }] };
        var package = model.Packages[^1];
        var generics = package.Generics.ToList();
        generics[^1] = generics[^1] with { Name = string.Empty };
        var badGeneric = model with { Packages = [.. model.Packages.SkipLast(1), package with { Generics = generics }] };

        // Act
        VhdlTarget.CheckModel(model, ValidSource);
        var portException = Assert.Throws<FuzzCrashException>(() => VhdlTarget.CheckModel(badPort, ValidSource));
        var genericException = Assert.Throws<FuzzCrashException>(() => VhdlTarget.CheckModel(badGeneric, ValidSource));

        // Assert - each message names the item
        Assert.Contains("'missing_port' of a port of entity 'counter'", portException.Message, StringComparison.Ordinal);
        Assert.Contains("generic of package 'gen_pkg'", genericException.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that the oracle reports a model that names the file by another path than the one it was given.
    /// </summary>
    [Fact]
    public void VhdlTarget_CheckModel_OtherFilePath_ThrowsFuzzCrashException()
    {
        // Arrange - the real model with another file path
        var model = VhdlAstParser.Parse(VhdlTarget.DisplayName, ValidSource) with { FilePath = "/elsewhere.vhd" };

        // Act
        var exception = Assert.Throws<FuzzCrashException>(() => VhdlTarget.CheckModel(model, ValidSource));

        // Assert - the message names both paths
        Assert.Contains("'/elsewhere.vhd'", exception.Message, StringComparison.Ordinal);
        Assert.Contains(VhdlTarget.DisplayName, exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Throws an exception from this assembly and returns it, so that it has a stack trace and a throwing method
    ///     as a thrown exception has.
    /// </summary>
    /// <param name="create">Creates the exception.</param>
    /// <returns>The thrown exception.</returns>
    private static InvalidOperationException ThrowAndCatch(Func<InvalidOperationException> create)
    {
        try
        {
            throw create();
        }
        catch (InvalidOperationException ex)
        {
            return ex;
        }
    }
}
