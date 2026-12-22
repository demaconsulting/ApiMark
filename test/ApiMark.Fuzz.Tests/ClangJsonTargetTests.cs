using System.Text;
using System.Text.Json;
using ApiMark.Fuzz.Targets;
using Xunit;

namespace ApiMark.Fuzz.Tests;

/// <summary>
///     Tests of the clang JSON fuzz target itself: that it accepts the documented outcomes, that its fixed layout
///     decides ownership on every operating system, and that its oracle reports a pruned document that breaks a
///     promise of pruning.
/// </summary>
/// <remarks>
///     A target that never fails proves nothing, so the oracle is fed fabricated violations here; and a layout whose
///     selected header is never owned would fuzz only the "not owned" paths, so ownership is checked through the real
///     pruning code.
/// </remarks>
public class ClangJsonTargetTests
{
    /// <summary>A translation unit with one record in the selected header and one in another header of the root.</summary>
    private static readonly string OwnershipAst =
        "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"loc\":{},\"range\":{\"begin\":{},\"end\":{}},\"inner\":[" +
        Record("0x10", "Owned", ClangJsonTarget.SelectedHeader) + "," +
        Record("0x20", "Other", "/apimark-fuzz/include/other.h") + "]}";

    /// <summary>
    ///     Verifies that an input that is not valid JSON is handled: the documented JSON error is not a defect.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_Run_InvalidJson_ReturnsNormally()
    {
        // Arrange - an object that is cut short
        var data = Encoding.UTF8.GetBytes("{\"id\":\"0x1\",\"kind\":");

        // Act and Assert - no exception escapes
        ClangJsonTarget.Run(data);
    }

    /// <summary>
    ///     Verifies that a location whose file has the wrong JSON type is handled: the documented error is not a
    ///     defect.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_Run_LocationFileOfWrongJsonType_ReturnsNormally()
    {
        // Arrange - a record whose location file is a number
        var data = Encoding.UTF8.GetBytes(
            "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"inner\":[{\"id\":\"0x2\",\"kind\":\"CXXRecordDecl\"," +
            "\"loc\":{\"offset\":1,\"file\":1,\"line\":1,\"col\":1,\"tokLen\":1},\"name\":\"A\"}]}");

        // Act and Assert - no exception escapes
        ClangJsonTarget.Run(data);
    }

    /// <summary>
    ///     Verifies that a property name holding an escaped lone surrogate, which is valid JSON that cannot be
    ///     unescaped, is handled: the oracle's reader does not fail on it, and the documented error of the parser
    ///     is not a defect.
    /// </summary>
    /// <remarks>
    ///     Regression test for a defect of the harness found by its first fuzz run
    ///     (<c>fuzz/corpus/clang-json/regression-escaped-lone-surrogate-name.seed</c>).
    /// </remarks>
    [Fact]
    public void ClangJsonTarget_Run_PropertyNameWithLoneSurrogate_ReturnsNormally()
    {
        // Arrange - a root whose only property name is an escaped lone surrogate
        var data = Encoding.UTF8.GetBytes("{\"\\ud800\":0}");

        // Act and Assert - no exception escapes
        ClangJsonTarget.Run(data);
    }

    /// <summary>
    ///     Verifies that the fixed layout of the target makes a declaration of the selected header owned and one of
    ///     another header not owned, so that both pruning paths are fuzzed on every operating system.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_Run_SelectedHeaderDeclaration_KeepsInner()
    {
        // Act - prune with the fixed layout of the target
        var pruned = ClangJsonTarget.Prune(OwnershipAst);

        // Assert - the record of the selected header keeps its field; the other record loses it but stays
        Assert.Contains("\"OwnedField\"", pruned, StringComparison.Ordinal);
        Assert.DoesNotContain("\"OtherField\"", pruned, StringComparison.Ordinal);
        Assert.Contains("\"Other\"", pruned, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that the oracle accepts the real output of pruning.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_CheckPruned_RealPruneOutput_DoesNotThrow()
    {
        // Arrange - the real pruned document of a document whose pruning drops a child array
        var bytes = Encoding.UTF8.GetBytes(OwnershipAst);
        var input = ClangJsonTarget.TryReadFirstValue(bytes)!;
        var pruned = ClangJsonTarget.Prune(OwnershipAst);

        // Act and Assert - no exception
        ClangJsonTarget.CheckPruned(input, pruned, bytes.Length);
    }

    /// <summary>
    ///     Verifies that the oracle reports a pruned document that lost a property of the root.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_CheckPruned_RootPropertyDropped_ThrowsFuzzCrashException()
    {
        // Arrange - a fabricated pruned document without the root's range
        var text = "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"range\":{},\"inner\":[]}";
        var bytes = Encoding.UTF8.GetBytes(text);
        var input = ClangJsonTarget.TryReadFirstValue(bytes)!;

        // Act
        var exception = Assert.Throws<FuzzCrashException>(() =>
            ClangJsonTarget.CheckPruned(input, "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"inner\":[]}", bytes.Length));

        // Assert - the message names the root
        Assert.Contains("the root", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that the oracle reports a pruned document that lost a top-level node.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_CheckPruned_TopLevelNodeDropped_ThrowsFuzzCrashException()
    {
        // Arrange - a fabricated pruned document with one of two top-level nodes
        var text = "{\"id\":\"0x1\",\"inner\":[{\"id\":\"0x2\"},{\"id\":\"0x3\"}]}";
        var bytes = Encoding.UTF8.GetBytes(text);
        var input = ClangJsonTarget.TryReadFirstValue(bytes)!;

        // Act
        var exception = Assert.Throws<FuzzCrashException>(() =>
            ClangJsonTarget.CheckPruned(input, "{\"id\":\"0x1\",\"inner\":[{\"id\":\"0x2\"}]}", bytes.Length));

        // Assert - the message names the root inner array
        Assert.Contains("root inner array", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that the oracle reports a pruned document that is larger than the input.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_CheckPruned_OutputLargerThanInput_ThrowsFuzzCrashException()
    {
        // Arrange - the same document, claimed to come from a smaller input
        var text = "{\"id\":\"0x1\",\"inner\":[]}";
        var bytes = Encoding.UTF8.GetBytes(text);
        var input = ClangJsonTarget.TryReadFirstValue(bytes)!;

        // Act
        var exception = Assert.Throws<FuzzCrashException>(() => ClangJsonTarget.CheckPruned(input, text, bytes.Length - 1));

        // Assert - the message names both sizes
        Assert.Contains($"{bytes.Length} bytes", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that the oracle reports a pruned top-level node whose property other than <c>inner</c> changed.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_CheckPruned_TopLevelPropertyChanged_ThrowsFuzzCrashException()
    {
        // Arrange - a fabricated pruned document whose node changed its name
        var text = "{\"inner\":[{\"id\":\"0x2\",\"name\":\"A\",\"inner\":[1]}]}";
        var bytes = Encoding.UTF8.GetBytes(text);
        var input = ClangJsonTarget.TryReadFirstValue(bytes)!;

        // Act
        var exception = Assert.Throws<FuzzCrashException>(() =>
            ClangJsonTarget.CheckPruned(input, "{\"inner\":[{\"id\":\"0x2\",\"name\":\"B\"}]}", bytes.Length));

        // Assert - the message names the property
        Assert.Contains("property 'name'", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that the validity check reads only the first JSON value and rejects a value that is not valid.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_TryReadFirstValue_TrailingContentAndInvalidJson_ReadsFirstValueOnly()
    {
        // Act
        var withTrailing = ClangJsonTarget.TryReadFirstValue(Encoding.UTF8.GetBytes("{\"a\":1} not json"));
        var invalid = ClangJsonTarget.TryReadFirstValue(Encoding.UTF8.GetBytes("{\"a\":"));

        // Assert
        Assert.NotNull(withTrailing);
        Assert.Equal(JsonTokenType.StartObject, withTrailing.Token);
        Assert.Null(invalid);
    }

    /// <summary>
    ///     Builds a record with one field, located in a given file.
    /// </summary>
    /// <param name="id">The id of the record.</param>
    /// <param name="name">The name of the record; the field is named after it.</param>
    /// <param name="file">The file of the record's location.</param>
    /// <returns>The JSON text of the record.</returns>
    private static string Record(string id, string name, string file) =>
        $"{{\"id\":\"{id}\",\"kind\":\"CXXRecordDecl\",\"loc\":{{\"offset\":7,\"file\":\"{file}\",\"line\":1,\"col\":8,\"tokLen\":5}}," +
        $"\"name\":\"{name}\",\"tagUsed\":\"struct\",\"completeDefinition\":true," +
        $"\"inner\":[{{\"id\":\"{id}1\",\"kind\":\"FieldDecl\",\"name\":\"{name}Field\",\"type\":{{\"qualType\":\"int\"}}}}]}}";
}
