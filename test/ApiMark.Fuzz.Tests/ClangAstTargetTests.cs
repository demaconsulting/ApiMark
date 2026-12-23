using System.Text;
using System.Text.Json;
using ApiMark.Fuzz.Targets;
using Xunit;

namespace ApiMark.Fuzz.Tests;

/// <summary>
///     Tests of the clang AST fuzz target itself: its input format, the documented outcomes it accepts and the
///     defects it reports, that the header bytes of the input reach the conversion, and that its oracle reports a
///     result that breaks a promise of the conversion.
/// </summary>
/// <remarks>
///     A target that never fails proves nothing, so the acceptance rule and the oracle are fed fabricated defects
///     here, and the violation of the oracle is put on the last record it visits, so an unchecked trailing record
///     would be seen.
/// </remarks>
public class ClangAstTargetTests
{
    /// <summary>The header text of <see cref="DefaultArgumentAst"/>.</summary>
    private const string DefaultArgumentHeader = "void f(int x = 1 + 2);\n";

    /// <summary>The start of a translation unit, up to its <c>inner</c> array.</summary>
    private const string Unit = "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"loc\":{},\"range\":{\"begin\":{},\"end\":{}},\"inner\":[";

    /// <summary>
    ///     Verifies that an input without a NUL byte is all JSON, and its header has no source.
    /// </summary>
    [Fact]
    public void ClangAstTarget_Split_InputWithoutSeparator_HasNoHeaderSource()
    {
        // Act
        var (json, header) = ClangAstTarget.Split("{\"a\":1}"u8);

        // Assert
        Assert.Equal("{\"a\":1}", json);
        Assert.Null(header);
    }

    /// <summary>
    ///     Verifies that an input is split at its first NUL byte, and that the header keeps every byte after it,
    ///     later NUL bytes and the last byte included.
    /// </summary>
    [Fact]
    public void ClangAstTarget_Split_SeveralSeparators_SplitsAtFirstNul()
    {
        // Act
        var (json, header) = ClangAstTarget.Split("{}\0a\0b\0"u8);
        var (emptyJson, emptyHeader) = ClangAstTarget.Split("\0"u8);

        // Assert
        Assert.Equal("{}", json);
        Assert.Equal("a\0b\0"u8.ToArray(), header);
        Assert.Equal(string.Empty, emptyJson);
        Assert.Empty(Assert.IsType<byte[]>(emptyHeader));
    }

    /// <summary>
    ///     Verifies that an input whose JSON is cut short is handled: the documented error is not a defect.
    /// </summary>
    [Fact]
    public void ClangAstTarget_Run_InvalidJson_ReturnsNormally()
    {
        // Arrange - an object that is cut short, then a header
        var data = Frame("{\"id\":\"0x1\",\"kind\":", DefaultArgumentHeader);

        // Act and Assert - no exception escapes
        ClangAstTarget.Run(data);
    }

    /// <summary>
    ///     Verifies that a property name that holds an escaped lone surrogate, which the parser cannot decode, is
    ///     handled: the documented error is not a defect.
    /// </summary>
    [Fact]
    public void ClangAstTarget_Run_PropertyNameWithLoneSurrogate_ReturnsNormally()
    {
        // Arrange - a root whose only property name is an escaped lone surrogate
        var data = "{\"\\ud800\":0}"u8.ToArray();

        // Act and Assert - no exception escapes
        ClangAstTarget.Run(data);
    }

    /// <summary>
    ///     Verifies that a string that the walk (not the streaming reader) cannot decode is handled, because the
    ///     exception that the walk's reader throws has the same message as the one the validity check records.
    /// </summary>
    [Fact]
    public void ClangAstTarget_Run_StringWithLoneSurrogateReadByWalk_ReturnsNormally()
    {
        // Arrange - an owned class whose field name, which only the walk decodes, is an escaped lone surrogate
        var json = Unit +
            $"{{\"id\":\"0x10\",\"kind\":\"CXXRecordDecl\",\"loc\":{{\"offset\":7,\"file\":\"{ClangJsonTarget.SelectedHeader}\",\"line\":1,\"col\":8,\"tokLen\":1}}," +
            "\"name\":\"A\",\"tagUsed\":\"struct\",\"completeDefinition\":true,\"inner\":[" +
            "{\"id\":\"0x11\",\"kind\":\"FieldDecl\",\"loc\":{\"offset\":15,\"col\":16,\"tokLen\":1},\"name\":\"\\ud800\",\"type\":{\"qualType\":\"int\"}}]}]}";
        ClangJsonTarget.TryReadFirstValue(Encoding.UTF8.GetBytes(json), out var decodeFailures);

        // Act - the conversion alone, and the whole target
        var exception = Assert.Throws<InvalidOperationException>(() => ClangAstTarget.Parse(json, null));
        ClangAstTarget.Run(Encoding.UTF8.GetBytes(json));

        // Assert - the walk's decode failure is correlated with the input by its message and its thrower
        Assert.Contains(exception.Message, decodeFailures);
        Assert.True(ClangAstTarget.IsDocumentedFailure(exception, inputIsJson: true, decodeFailures));
    }

    /// <summary>
    ///     Verifies that offsets that point past the end of the header bytes are handled: the text is not sliced, and
    ///     no exception escapes.
    /// </summary>
    [Fact]
    public void ClangAstTarget_Run_OffsetsPastEndOfHeader_ReturnsNormally()
    {
        // Arrange - the default argument's offsets, with a header of only its first 16 bytes, and an empty header
        var json = DefaultArgumentAst();

        // Act - the whole target for both, and the conversion for the assertion
        ClangAstTarget.Run(Frame(json, DefaultArgumentHeader[..16]));
        ClangAstTarget.Run(Frame(json, string.Empty));
        var result = ClangAstTarget.Parse(json, Encoding.UTF8.GetBytes(DefaultArgumentHeader[..16]));

        // Assert - the function is still converted, without the text that is not in the header
        var parameter = Assert.Single(Assert.Single(result.Namespaces.SelectMany(ns => ns.FreeFunctions)).Parameters);
        Assert.NotEqual("1 + 2", parameter.DefaultValue);
    }

    /// <summary>
    ///     Verifies that the header part of the input reaches the conversion: the default argument is shown as written
    ///     in it.
    /// </summary>
    [Fact]
    public void ClangAstTarget_Parse_HeaderFromInput_RecoversDefaultArgumentAsWritten()
    {
        // Arrange - the input as the fuzzer gives it
        var (json, header) = ClangAstTarget.Split(Frame(DefaultArgumentAst(), DefaultArgumentHeader));

        // Act
        var result = ClangAstTarget.Parse(json, header);
        ClangAstTarget.CheckResult(result);

        // Assert - the default argument was sliced from the header bytes of the input
        var parameter = Assert.Single(Assert.Single(result.Namespaces.SelectMany(ns => ns.FreeFunctions)).Parameters);
        Assert.Equal("1 + 2", parameter.DefaultValue);
    }

    /// <summary>
    ///     Verifies that the acceptance rule accepts the wrapped JSON error of the conversion for an input that the
    ///     validity check rejects.
    /// </summary>
    [Fact]
    public void ClangAstTarget_IsDocumentedFailure_WrappedJsonExceptionOnInvalidInput_IsAccepted()
    {
        // Arrange - the real error of the conversion for JSON cut short
        const string Json = "{\"id\":\"0x1\",\"inner\":[";
        var input = ClangJsonTarget.TryReadFirstValue(Encoding.UTF8.GetBytes(Json), out var decodeFailures);
        var exception = Assert.Throws<InvalidOperationException>(() => ClangAstTarget.Parse(Json, null));

        // Act
        var accepted = ClangAstTarget.IsDocumentedFailure(exception, input != null, decodeFailures);

        // Assert
        Assert.Null(input);
        Assert.IsType<JsonException>(exception.InnerException, exactMatch: false);
        Assert.True(accepted);
    }

    /// <summary>
    ///     Verifies that the acceptance rule reports the wrapped JSON error of the conversion as a defect for an input
    ///     that the validity check accepts.
    /// </summary>
    [Fact]
    public void ClangAstTarget_IsDocumentedFailure_WrappedJsonExceptionOnValidInput_IsDefect()
    {
        // Arrange - a real wrapped JSON error of the conversion
        var exception = Assert.Throws<InvalidOperationException>(() => ClangAstTarget.Parse("[", null));
        ClangJsonTarget.TryReadFirstValue("{}"u8.ToArray(), out var none);

        // Act
        var accepted = ClangAstTarget.IsDocumentedFailure(exception, inputIsJson: true, none);

        // Assert
        Assert.False(accepted);
    }

    /// <summary>
    ///     Verifies that the acceptance rule reports every other <see cref="InvalidOperationException"/> as a defect:
    ///     the one System.Text.Json throws when a value of an unexpected JSON type is read, a subtype, a wrapped JSON
    ///     error thrown outside the C++ library, and one without the message prefix.
    /// </summary>
    [Fact]
    public void ClangAstTarget_IsDocumentedFailure_UndocumentedInvalidOperation_IsDefect()
    {
        // Arrange - an input whose strings all decode, which the validity check rejects
        ClangJsonTarget.TryReadFirstValue("{\"a\":"u8.ToArray(), out var none);
        var message = ClangAstTarget.JsonFailurePrefix + "cut short";

        // Act and Assert - a number read from a string by the walk, as a missing type check would
        Assert.False(ClangAstTarget.IsDocumentedFailure(WrongTypeFailure(), inputIsJson: false, none));

        // Act and Assert - a subtype, with the right message and inner exception
        Assert.False(ClangAstTarget.IsDocumentedFailure(
            ThrowAndCatch(() => new ObjectDisposedException(message, new JsonException())),
            inputIsJson: false,
            none));

        // Act and Assert - the right message and inner exception, thrown by another assembly
        Assert.False(ClangAstTarget.IsDocumentedFailure(
            ThrowAndCatch(() => new InvalidOperationException(message, new JsonException())),
            inputIsJson: false,
            none));

        // Act and Assert - without the prefix, and without the inner JSON exception
        Assert.False(ClangAstTarget.IsDocumentedFailure(
            new InvalidOperationException("cut short", new JsonException()),
            inputIsJson: false,
            none));
        Assert.False(ClangAstTarget.IsDocumentedFailure(new InvalidOperationException(message), inputIsJson: false, none));
    }

    /// <summary>
    ///     Verifies that the oracle accepts the real result of a conversion with nested classes.
    /// </summary>
    [Fact]
    public void ClangAstTarget_CheckResult_RealParseOutput_DoesNotThrow()
    {
        // Arrange - the real result of a class with a nested class and a member
        var result = ClangAstTarget.Parse(NestedClassAst(), null);

        // Act
        ClangAstTarget.CheckResult(result);

        // Assert - the result has the nested member, so the oracle visited a real location
        var outer = Assert.Single(result.Namespaces.SelectMany(ns => ns.Classes));
        var inner = Assert.Single(outer.NestedClasses);
        Assert.NotNull(Assert.Single(inner.Members).Location);
    }

    /// <summary>
    ///     Verifies that the oracle reports a location in another file than the selected header, put on the last
    ///     member of the last nested class, and a result with errors.
    /// </summary>
    [Fact]
    public void ClangAstTarget_CheckResult_DeclarationOfOtherFile_ThrowsFuzzCrashException()
    {
        // Arrange - the real result, with the nested member moved to another header, and with an error line
        var result = ClangAstTarget.Parse(NestedClassAst(), null);
        var ns = Assert.Single(result.Namespaces);
        var outer = Assert.Single(ns.Classes);
        var inner = Assert.Single(outer.NestedClasses);
        var member = Assert.Single(inner.Members);
        var moved = member with { Location = member.Location! with { File = "/apimark-fuzz/include/other.h" } };
        var corrupted = result with
        {
            Namespaces = [ns with { Classes = [outer with { NestedClasses = [inner with { Members = [moved] }] }] }]
        };
        var withErrors = result with { Errors = ["error: unexpected"] };

        // Act
        var locationException = Assert.Throws<FuzzCrashException>(() => ClangAstTarget.CheckResult(corrupted));
        var errorException = Assert.Throws<FuzzCrashException>(() => ClangAstTarget.CheckResult(withErrors));

        // Assert - the message names the member and its class, and the errors
        Assert.Contains("member 'run' of class 'Inner'", locationException.Message, StringComparison.Ordinal);
        Assert.Contains("1 errors", errorException.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Builds clang JSON AST output for <see cref="DefaultArgumentHeader"/> in the selected header, as clang prints
    ///     it: the function's name at offset 5 and the default argument from offset 15 to 19.
    /// </summary>
    /// <returns>The JSON text.</returns>
    private static string DefaultArgumentAst() =>
        Unit +
        $"{{\"id\":\"0x10\",\"kind\":\"FunctionDecl\",\"loc\":{{\"offset\":5,\"file\":\"{ClangJsonTarget.SelectedHeader}\",\"line\":1,\"col\":6,\"tokLen\":1}}," +
        "\"range\":{\"begin\":{\"offset\":0,\"col\":1,\"tokLen\":4},\"end\":{\"offset\":20,\"col\":21,\"tokLen\":1}}," +
        "\"name\":\"f\",\"type\":{\"qualType\":\"void (int)\"},\"inner\":[" +
        "{\"id\":\"0x11\",\"kind\":\"ParmVarDecl\",\"loc\":{\"offset\":11,\"col\":12,\"tokLen\":1}," +
        "\"range\":{\"begin\":{\"offset\":7,\"col\":8,\"tokLen\":3},\"end\":{\"offset\":19,\"col\":20,\"tokLen\":1}}," +
        "\"name\":\"x\",\"type\":{\"qualType\":\"int\"},\"init\":\"c\",\"inner\":[" +
        "{\"id\":\"0x12\",\"kind\":\"BinaryOperator\",\"range\":{\"begin\":{\"offset\":15,\"col\":16,\"tokLen\":1}," +
        // textlint:disable-next-line
        "\"end\":{\"offset\":19,\"col\":20,\"tokLen\":1}},\"type\":{\"qualType\":\"int\"},\"valueCategory\":\"prvalue\",\"opcode\":\"+\"," +
        "\"inner\":[{\"id\":\"0x13\",\"kind\":\"IntegerLiteral\",\"range\":{\"begin\":{\"offset\":15,\"col\":16,\"tokLen\":1}," +
        // textlint:disable-next-line
        "\"end\":{\"offset\":15,\"col\":16,\"tokLen\":1}},\"type\":{\"qualType\":\"int\"},\"valueCategory\":\"prvalue\",\"value\":\"1\"}," +
        "{\"id\":\"0x14\",\"kind\":\"IntegerLiteral\",\"range\":{\"begin\":{\"offset\":19,\"col\":20,\"tokLen\":1}," +
        // textlint:disable-next-line
        "\"end\":{\"offset\":19,\"col\":20,\"tokLen\":1}},\"type\":{\"qualType\":\"int\"},\"valueCategory\":\"prvalue\",\"value\":\"2\"}]}]}]}]}";

    /// <summary>
    ///     Builds clang JSON AST output of a struct <c>Outer</c> in the selected header that holds a struct
    ///     <c>Inner</c> with a member function <c>run</c>.
    /// </summary>
    /// <returns>The JSON text.</returns>
    private static string NestedClassAst() =>
        Unit +
        $"{{\"id\":\"0x10\",\"kind\":\"CXXRecordDecl\",\"loc\":{{\"offset\":7,\"file\":\"{ClangJsonTarget.SelectedHeader}\",\"line\":1,\"col\":8,\"tokLen\":5}}," +
        "\"range\":{\"begin\":{\"offset\":0,\"col\":1,\"tokLen\":6},\"end\":{\"offset\":60,\"line\":4,\"col\":1,\"tokLen\":1}}," +
        "\"name\":\"Outer\",\"tagUsed\":\"struct\",\"completeDefinition\":true,\"inner\":[" +
        "{\"id\":\"0x20\",\"kind\":\"CXXRecordDecl\",\"loc\":{\"offset\":22,\"line\":2,\"col\":12,\"tokLen\":5}," +
        "\"range\":{\"begin\":{\"offset\":15,\"col\":5,\"tokLen\":6},\"end\":{\"offset\":56,\"col\":34,\"tokLen\":1}}," +
        "\"name\":\"Inner\",\"tagUsed\":\"struct\",\"completeDefinition\":true,\"inner\":[" +
        "{\"id\":\"0x30\",\"kind\":\"CXXMethodDecl\",\"loc\":{\"offset\":35,\"line\":3,\"col\":14,\"tokLen\":3}," +
        "\"range\":{\"begin\":{\"offset\":30,\"col\":9,\"tokLen\":4},\"end\":{\"offset\":40,\"col\":19,\"tokLen\":1}}," +
        "\"name\":\"run\",\"type\":{\"qualType\":\"void ()\"}}]}]}]}";

    /// <summary>
    ///     Frames an input of the target: the JSON as UTF-8, the separator, and the header as UTF-8.
    /// </summary>
    /// <param name="json">The JSON text.</param>
    /// <param name="header">The header text.</param>
    /// <returns>The bytes of the input.</returns>
    private static byte[] Frame(string json, string header) =>
        [.. Encoding.UTF8.GetBytes(json), ClangAstTarget.Separator, .. Encoding.UTF8.GetBytes(header)];

    /// <summary>
    ///     Gets the exception that System.Text.Json throws when a string is read as a number, the kind of
    ///     <see cref="InvalidOperationException"/> that a missing type check in the walk raises.
    /// </summary>
    /// <returns>The exception System.Text.Json threw.</returns>
    private static InvalidOperationException WrongTypeFailure()
    {
        using var document = JsonDocument.Parse("\"7\"");
        try
        {
            _ = document.RootElement.GetInt32();
        }
        catch (InvalidOperationException ex)
        {
            return ex;
        }

        throw new InvalidOperationException("A string was read as a number.");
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
