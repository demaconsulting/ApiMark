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
    /// <summary>A header under the include root of the fixed layout that is not the selected header.</summary>
    private const string OtherHeader = "/apimark-fuzz/include/other.h";

    /// <summary>A translation unit with one record in the selected header and one in another header of the root.</summary>
    private static readonly string OwnershipAst =
        "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"loc\":{},\"range\":{\"begin\":{},\"end\":{}},\"inner\":[" +
        Record("0x10", "Owned", ClangJsonTarget.SelectedHeader) + "," +
        Record("0x20", "Other", OtherHeader) + "]}";

    /// <summary>
    ///     A translation unit whose namespace holds a record of the selected header and one of another header, followed
    ///     by a namespace with a reserved name: pruning reduces the first namespace and leaves out the second one's
    ///     children.
    /// </summary>
    private static readonly string NamespaceAst =
        "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"loc\":{},\"range\":{\"begin\":{},\"end\":{}},\"inner\":[" +
        Namespace("0x2", "ns", Record("0x10", "Owned", ClangJsonTarget.SelectedHeader) + "," + Record("0x20", "Other", OtherHeader)) + "," +
        Namespace("0x3", "__detail", Record("0x30", "Hidden", ClangJsonTarget.SelectedHeader)) + "]}";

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
    ///     Verifies that a location whose file has an unexpected JSON type is tolerated: pruning ignores the file and
    ///     succeeds, and the target accepts the pruned document.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_Prune_LocationFileOfUnexpectedJsonType_IsIgnored()
    {
        // Arrange - a record whose location file is a number
        var text =
            "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"inner\":[{\"id\":\"0x2\",\"kind\":\"CXXRecordDecl\"," +
            "\"loc\":{\"offset\":1,\"file\":1,\"line\":1,\"col\":1,\"tokLen\":1},\"name\":\"A\"}]}";

        // Act - prune with the fixed layout, then run the whole target with its oracles
        var pruned = ClangJsonTarget.Prune(text);
        ClangJsonTarget.Run(Encoding.UTF8.GetBytes(text));

        // Assert - pruning succeeded and kept the record
        Assert.Contains("\"name\":\"A\"", pruned, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that the target reports as a defect an <see cref="InvalidOperationException"/> that pruning does not
    ///     document for the input: one with no file-system cause from an input whose strings all decode, a decode failure
    ///     of a string that the input does not hold, and any subtype.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_IsDocumentedFailure_UndocumentedInvalidOperation_IsDefect()
    {
        // Arrange - an input whose strings all decode, and one with a lone high surrogate
        ClangJsonTarget.TryReadFirstValue(Encoding.UTF8.GetBytes("{\"id\":\"0x1\"}"), out var none);
        ClangJsonTarget.TryReadFirstValue(Encoding.UTF8.GetBytes("{\"id\":\"\\ud800\"}"), out var highSurrogate);

        // Act and Assert - the exception of a value of an unexpected JSON type, on an input whose strings decode
        Assert.False(ClangJsonTarget.IsDocumentedFailure(
            new InvalidOperationException("Cannot get the value of a token type 'String' as a number."),
            none));
        Assert.False(ClangJsonTarget.IsDocumentedFailure(
            new InvalidOperationException("Wrapped.", new FormatException()),
            none));

        // Act and Assert - a genuine decode failure is a defect for an input that holds no such string, or only
        // strings that fail differently (a lone low surrogate fails with another message than a lone high one)
        Assert.False(ClangJsonTarget.IsDocumentedFailure(DecodeFailure("\"\\ud800\""), none));
        Assert.False(ClangJsonTarget.IsDocumentedFailure(DecodeFailure("\"\\udc00\""), highSurrogate));

        // Act and Assert - a subtype is a defect even when its cause would be documented
        Assert.False(ClangJsonTarget.IsDocumentedFailure(new ObjectDisposedException("spool"), highSurrogate));
    }

    /// <summary>
    ///     Verifies that, for an input that holds a string that cannot be decoded, the target still reports as a
    ///     defect an <see cref="InvalidOperationException"/> that does not come from decoding a string: such an input
    ///     does not make every exception documented.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_IsDocumentedFailure_InvalidOperationOutsideDecodePath_IsDefect()
    {
        // Arrange - an input with a lone surrogate, whose decode failure the validity check records
        ClangJsonTarget.TryReadFirstValue(Encoding.UTF8.GetBytes("{\"id\":\"\\ud800\",\"line\":1}"), out var decodeFailures);
        var decodeMessage = Assert.Single(decodeFailures);

        // Act and Assert - System.Text.Json reading a number as a string, as a parser defect would: not a decode failure
        Assert.False(ClangJsonTarget.IsDocumentedFailure(NumberReadAsStringFailure(), decodeFailures));

        // Act and Assert - an exception with the decode message that System.Text.Json did not throw
        Assert.False(ClangJsonTarget.IsDocumentedFailure(new InvalidOperationException(decodeMessage), decodeFailures));
        Assert.False(ClangJsonTarget.IsDocumentedFailure(ThrowAndCatch(decodeMessage), decodeFailures));

        // Act and Assert - a decode failure wrapped with another cause is not the reader's exception
        Assert.False(ClangJsonTarget.IsDocumentedFailure(
            new InvalidOperationException(decodeMessage, new FormatException()),
            decodeFailures));
    }

    /// <summary>
    ///     Verifies that the target accepts the documented <see cref="InvalidOperationException"/> outcomes: the
    ///     failure of System.Text.Json to decode a string of the input, through both reading paths of the parser, and a
    ///     scratch folder or temporary file that cannot be used.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_IsDocumentedFailure_DocumentedInvalidOperation_IsAccepted()
    {
        // Arrange - an input with a lone high surrogate in a value and a lone low surrogate in a property name
        ClangJsonTarget.TryReadFirstValue(Encoding.UTF8.GetBytes("{\"id\":\"\\ud800\",\"a\\udc00\":1}"), out var decodeFailures);
        ClangJsonTarget.TryReadFirstValue(Encoding.UTF8.GetBytes("{\"id\":\"0x1\"}"), out var none);

        // Act and Assert - the decode failures of GetString and of ValueTextEquals, as the parser meets them
        Assert.True(ClangJsonTarget.IsDocumentedFailure(DecodeFailure("\"\\ud800\""), decodeFailures));
        Assert.True(ClangJsonTarget.IsDocumentedFailure(DecodeFailure("\"a\\udc00\""), decodeFailures));
        Assert.True(ClangJsonTarget.IsDocumentedFailure(CompareFailure("{\"\\ud800\":1}"), decodeFailures));

        // Act and Assert - the file-system failures, whatever the input
        Assert.True(ClangJsonTarget.IsDocumentedFailure(
            new InvalidOperationException("Failed to read the temporary file.", new IOException("disk")),
            none));
        Assert.True(ClangJsonTarget.IsDocumentedFailure(
            new InvalidOperationException("Failed to create the temporary file.", new UnauthorizedAccessException("denied")),
            none));
    }

    /// <summary>
    ///     Verifies that the validity check records the decode failure of a string that cannot be decoded, with the
    ///     message of the reader, also in an input that it rejects after that string, and records nothing for strings
    ///     that decode.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_TryReadFirstValue_UndecodableString_IsRecorded()
    {
        // Act
        var value = ClangJsonTarget.TryReadFirstValue(Encoding.UTF8.GetBytes("[\"\\ud800\"]"), out var valueFailures);
        var name = ClangJsonTarget.TryReadFirstValue(Encoding.UTF8.GetBytes("{\"a\\udc00\":1}"), out var nameFailures);
        var rejected = ClangJsonTarget.TryReadFirstValue(Encoding.UTF8.GetBytes("{\"id\":\"\\ud800\","), out var rejectedFailures);
        var decodable = ClangJsonTarget.TryReadFirstValue(
            Encoding.UTF8.GetBytes("{\"\\u0041\":\"\\u00e9\\ud83d\\ude00\"}"),
            out var decodableFailures);

        // Assert
        Assert.NotNull(value);
        Assert.Equal(DecodeFailure("\"\\ud800\"").Message, Assert.Single(valueFailures));
        Assert.NotNull(name);
        Assert.Equal(DecodeFailure("\"a\\udc00\"").Message, Assert.Single(nameFailures));
        Assert.Null(rejected);
        Assert.Single(rejectedFailures);
        Assert.NotNull(decodable);
        Assert.Empty(decodableFailures);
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
        var input = ClangJsonTarget.TryReadFirstValue(bytes, out _)!;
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
        var input = ClangJsonTarget.TryReadFirstValue(bytes, out _)!;

        // Act
        var exception = Assert.Throws<FuzzCrashException>(() =>
            ClangJsonTarget.CheckPruned(input, "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"inner\":[]}", bytes.Length));

        // Assert - the message names the root
        Assert.Contains("properties of root", exception.Message, StringComparison.Ordinal);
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
        var input = ClangJsonTarget.TryReadFirstValue(bytes, out _)!;

        // Act
        var exception = Assert.Throws<FuzzCrashException>(() =>
            ClangJsonTarget.CheckPruned(input, "{\"id\":\"0x1\",\"inner\":[{\"id\":\"0x2\"}]}", bytes.Length));

        // Assert - the message names the root inner array
        Assert.Contains("inner array root.inner ", exception.Message, StringComparison.Ordinal);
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
        var input = ClangJsonTarget.TryReadFirstValue(bytes, out _)!;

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
        var input = ClangJsonTarget.TryReadFirstValue(bytes, out _)!;

        // Act
        var exception = Assert.Throws<FuzzCrashException>(() =>
            ClangJsonTarget.CheckPruned(input, "{\"inner\":[{\"id\":\"0x2\",\"name\":\"B\"}]}", bytes.Length));

        // Assert - the message names the property
        Assert.Contains("property 'name'", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that the oracle accepts the real output of pruning for nested namespaces, where pruning reduces a
    ///     namespace's children and leaves out the children of a namespace with a reserved name.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_CheckPruned_RealPruneOutputWithNamespaces_DoesNotThrow()
    {
        // Arrange - the real pruned document
        var bytes = Encoding.UTF8.GetBytes(NamespaceAst);
        var input = ClangJsonTarget.TryReadFirstValue(bytes, out _)!;
        var pruned = ClangJsonTarget.Prune(NamespaceAst);

        // Act
        ClangJsonTarget.CheckPruned(input, pruned, bytes.Length);

        // Assert - pruning did reduce the document as described, so the oracle accepted real reductions
        Assert.Contains("\"OwnedField\"", pruned, StringComparison.Ordinal);
        Assert.DoesNotContain("\"OtherField\"", pruned, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Hidden\"", pruned, StringComparison.Ordinal);
        Assert.Contains("\"__detail\"", pruned, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that the oracle reports a pruned document in which a kept child of a namespace was replaced by an
    ///     empty object.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_CheckPruned_RetainedChildReplacedByEmptyObject_ThrowsFuzzCrashException()
    {
        // Arrange - the real pruned document, with the owned record in the namespace replaced by {}
        var (input, pruned, byteCount) = PruneNamespaceAst();
        var corrupted = ReplaceOnce(pruned, Record("0x10", "Owned", ClangJsonTarget.SelectedHeader), "{}");

        // Act
        var exception = Assert.Throws<FuzzCrashException>(() => ClangJsonTarget.CheckPruned(input, corrupted, byteCount));

        // Assert - the message names the record inside the namespace
        Assert.Contains("properties other than inner of root.inner[0].inner[0]", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that the oracle reports a pruned document in which a kept child of a namespace changed its name.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_CheckPruned_RetainedChildNameChanged_ThrowsFuzzCrashException()
    {
        // Arrange - the real pruned document, with the owned record renamed
        var (input, pruned, byteCount) = PruneNamespaceAst();
        var corrupted = ReplaceOnce(pruned, "\"name\":\"Owned\",", "\"name\":\"Owner\",");

        // Act
        var exception = Assert.Throws<FuzzCrashException>(() => ClangJsonTarget.CheckPruned(input, corrupted, byteCount));

        // Assert - the message names the record and the property
        Assert.Contains("root.inner[0].inner[0], property 'name'", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that the oracle reports a pruned document in which a kept child of a namespace changed its kind,
    ///     and one in which a node inside a kept record changed its kind.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_CheckPruned_RetainedChildKindChanged_ThrowsFuzzCrashException()
    {
        // Arrange - the real pruned document, with the kind of the owned record, or of its field, changed
        var (input, pruned, byteCount) = PruneNamespaceAst();
        var recordKind = ReplaceOnce(pruned, "\"id\":\"0x10\",\"kind\":\"CXXRecordDecl\"", "\"id\":\"0x10\",\"kind\":\"EnumDecl\"");
        var fieldKind = ReplaceOnce(pruned, "\"kind\":\"FieldDecl\",\"name\":\"OwnedField\"", "\"kind\":\"VarDecl\",\"name\":\"OwnedField\"");

        // Act
        var recordException = Assert.Throws<FuzzCrashException>(() => ClangJsonTarget.CheckPruned(input, recordKind, byteCount));
        var fieldException = Assert.Throws<FuzzCrashException>(() => ClangJsonTarget.CheckPruned(input, fieldKind, byteCount));

        // Assert - the record's kind is named; the record's children are copied whole, so its inner is named
        Assert.Contains("root.inner[0].inner[0], property 'kind'", recordException.Message, StringComparison.Ordinal);
        Assert.Contains("root.inner[0].inner[0], property 'inner'", fieldException.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that the oracle reports a pruned document in which two kept children of a namespace changed places.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_CheckPruned_RetainedChildrenReordered_ThrowsFuzzCrashException()
    {
        // Arrange - the real pruned document, with the owned record and the reduced record swapped
        var (input, pruned, byteCount) = PruneNamespaceAst();
        var owned = Record("0x10", "Owned", ClangJsonTarget.SelectedHeader);
        var other = RecordHead("0x20", "Other", OtherHeader) + "}";
        var corrupted = ReplaceOnce(pruned, owned + "," + other, other + "," + owned);

        // Act
        var exception = Assert.Throws<FuzzCrashException>(() => ClangJsonTarget.CheckPruned(input, corrupted, byteCount));

        // Assert - the first element of the namespace is named
        Assert.Contains("root.inner[0].inner[0]", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that the oracle reports a pruned document that left out the children of a namespace whose name is
    ///     not reserved, which pruning always keeps.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_CheckPruned_NamespaceInnerDropped_ThrowsFuzzCrashException()
    {
        // Arrange - the real pruned document, without the children of the first namespace
        var (input, pruned, byteCount) = PruneNamespaceAst();
        var children = Record("0x10", "Owned", ClangJsonTarget.SelectedHeader) + "," + RecordHead("0x20", "Other", OtherHeader) + "}";
        var corrupted = ReplaceOnce(pruned, ",\"inner\":[" + children + "]", string.Empty);

        // Act
        var exception = Assert.Throws<FuzzCrashException>(() => ClangJsonTarget.CheckPruned(input, corrupted, byteCount));

        // Assert - the namespace and its kind are named
        Assert.Contains("root.inner[0] lost 1 inner properties", exception.Message, StringComparison.Ordinal);
        Assert.Contains("'NamespaceDecl'", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that, of repeated <c>inner</c> properties of a node that pruning can reduce, the oracle accepts
    ///     leaving out the first ones and keeping the last, but not keeping an earlier one in place of the last.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_CheckPruned_RepeatedInnerPartlyDropped_AcceptsOnlyLastKept()
    {
        // Arrange - a record that pruning could leave out, with two inner properties
        var text = "{\"inner\":[{\"id\":\"0x2\",\"kind\":\"CXXRecordDecl\",\"loc\":{\"offset\":1},\"inner\":[1],\"inner\":[2]}]}";
        var bytes = Encoding.UTF8.GetBytes(text);
        var input = ClangJsonTarget.TryReadFirstValue(bytes, out _)!;
        const string prefix = "{\"inner\":[{\"id\":\"0x2\",\"kind\":\"CXXRecordDecl\",\"loc\":{\"offset\":1}";

        // Act
        ClangJsonTarget.CheckPruned(input, prefix + ",\"inner\":[2]}]}", bytes.Length);
        ClangJsonTarget.CheckPruned(input, prefix + "}]}", bytes.Length);
        var exception = Assert.Throws<FuzzCrashException>(() =>
            ClangJsonTarget.CheckPruned(input, prefix + ",\"inner\":[1]}]}", bytes.Length));

        // Assert - the kept property is compared with the last one of the run
        Assert.Contains("root.inner[0], property 'inner'", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that the oracle reports a pruned node that moved an <c>inner</c> that pruning can leave out to after
    ///     a later property, and one that gained a trailing property: a node must end where the input's node ends.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_CheckPruned_TrailingPropertyMovedOrAdded_ThrowsFuzzCrashException()
    {
        // Arrange - a record that pruning could leave out, with its inner before its name
        var text = "{\"inner\":[{\"id\":\"0x2\",\"kind\":\"CXXRecordDecl\",\"loc\":{\"offset\":1},\"inner\":[1],\"name\":\"A\"}]}";
        var bytes = Encoding.UTF8.GetBytes(text);
        var input = ClangJsonTarget.TryReadFirstValue(bytes, out _)!;
        const string prefix = "{\"inner\":[{\"id\":\"0x2\",\"kind\":\"CXXRecordDecl\",\"loc\":{\"offset\":1}";

        // Act - leaving the inner out is accepted; moving it to the end, or adding a trailing property, is not
        ClangJsonTarget.CheckPruned(input, prefix + ",\"name\":\"A\"}]}", bytes.Length);
        var moved = Assert.Throws<FuzzCrashException>(() =>
            ClangJsonTarget.CheckPruned(input, prefix + ",\"name\":\"A\",\"inner\":[1]}]}", bytes.Length));
        var addedInner = Assert.Throws<FuzzCrashException>(() =>
            ClangJsonTarget.CheckPruned(input, prefix + ",\"name\":\"A\",\"inner\":[]}]}", bytes.Length));
        var addedOther = Assert.Throws<FuzzCrashException>(() =>
            ClangJsonTarget.CheckPruned(input, prefix + ",\"name\":\"A\",\"x\":1}]}", bytes.Length));

        // Assert - each message names the record
        Assert.Contains("root.inner[0]", moved.Message, StringComparison.Ordinal);
        Assert.Contains("root.inner[0]", addedInner.Message, StringComparison.Ordinal);
        Assert.Contains("root.inner[0]", addedOther.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that the validity check reads only the first JSON value and rejects a value that is not valid.
    /// </summary>
    [Fact]
    public void ClangJsonTarget_TryReadFirstValue_TrailingContentAndInvalidJson_ReadsFirstValueOnly()
    {
        // Act
        var withTrailing = ClangJsonTarget.TryReadFirstValue(Encoding.UTF8.GetBytes("{\"a\":1} not json"), out _);
        var invalid = ClangJsonTarget.TryReadFirstValue(Encoding.UTF8.GetBytes("{\"a\":"), out _);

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
        RecordHead(id, name, file) +
        $",\"inner\":[{{\"id\":\"{id}1\",\"kind\":\"FieldDecl\",\"name\":\"{name}Field\",\"type\":{{\"qualType\":\"int\"}}}}]}}";

    /// <summary>
    ///     Builds the properties of a record before its <c>inner</c>, without the closing brace: the record as pruning
    ///     writes it when it leaves out the record's children, once the brace is added.
    /// </summary>
    /// <param name="id">The id of the record.</param>
    /// <param name="name">The name of the record.</param>
    /// <param name="file">The file of the record's location.</param>
    /// <returns>The JSON text of the record's start.</returns>
    private static string RecordHead(string id, string name, string file) =>
        $"{{\"id\":\"{id}\",\"kind\":\"CXXRecordDecl\",\"loc\":{{\"offset\":7,\"file\":\"{file}\",\"line\":1,\"col\":8,\"tokLen\":5}}," +
        $"\"name\":\"{name}\",\"tagUsed\":\"struct\",\"completeDefinition\":true";

    /// <summary>
    ///     Builds a namespace located in the selected header.
    /// </summary>
    /// <param name="id">The id of the namespace.</param>
    /// <param name="name">The name of the namespace.</param>
    /// <param name="children">The JSON text of the children, separated by commas.</param>
    /// <returns>The JSON text of the namespace.</returns>
    private static string Namespace(string id, string name, string children) =>
        $"{{\"id\":\"{id}\",\"kind\":\"NamespaceDecl\",\"loc\":{{\"offset\":10,\"file\":\"{ClangJsonTarget.SelectedHeader}\",\"line\":1,\"col\":11,\"tokLen\":2}}," +
        $"\"name\":\"{name}\",\"inner\":[{children}]}}";

    /// <summary>
    ///     Prunes <see cref="NamespaceAst"/> with the fixed layout and reads it as the oracle reads an input.
    /// </summary>
    /// <returns>The input as read by the validity check, the real pruned text, and the input's byte count.</returns>
    private static (JsonNodeTree Input, string Pruned, int ByteCount) PruneNamespaceAst()
    {
        var bytes = Encoding.UTF8.GetBytes(NamespaceAst);
        return (ClangJsonTarget.TryReadFirstValue(bytes, out _)!, ClangJsonTarget.Prune(NamespaceAst), bytes.Length);
    }

    /// <summary>
    ///     Gets the exception that <see cref="Utf8JsonReader.GetString"/> throws for a JSON string that cannot be
    ///     decoded, as the parser meets it.
    /// </summary>
    /// <param name="json">A JSON string literal, quotes included, holding an escaped lone surrogate.</param>
    /// <returns>The exception System.Text.Json threw.</returns>
    private static InvalidOperationException DecodeFailure(string json)
    {
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json));
        Assert.True(reader.Read());
        try
        {
            _ = reader.GetString();
        }
        catch (InvalidOperationException ex)
        {
            return ex;
        }

        throw new InvalidOperationException($"The string {json} was decoded.");
    }

    /// <summary>
    ///     Gets the exception that <see cref="Utf8JsonReader.ValueTextEquals(ReadOnlySpan{byte})"/> throws for a
    ///     property name that cannot be decoded, as the parser meets it when it classifies a property.
    /// </summary>
    /// <param name="json">A JSON object whose first property name holds an escaped lone surrogate.</param>
    /// <returns>The exception System.Text.Json threw.</returns>
    private static InvalidOperationException CompareFailure(string json)
    {
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json));
        Assert.True(reader.Read() && reader.Read());
        try
        {
            _ = reader.ValueTextEquals("id"u8);
        }
        catch (InvalidOperationException ex)
        {
            return ex;
        }

        throw new InvalidOperationException($"The first property name of {json} was decoded.");
    }

    /// <summary>
    ///     Gets the exception that System.Text.Json throws when a number is read as a string, the kind of
    ///     <see cref="InvalidOperationException"/> that a parser defect raises.
    /// </summary>
    /// <returns>The exception System.Text.Json threw.</returns>
    private static InvalidOperationException NumberReadAsStringFailure()
    {
        var reader = new Utf8JsonReader("1"u8);
        Assert.True(reader.Read());
        try
        {
            _ = reader.GetString();
        }
        catch (InvalidOperationException ex)
        {
            return ex;
        }

        throw new InvalidOperationException("A number was read as a string.");
    }

    /// <summary>
    ///     Throws an <see cref="InvalidOperationException"/> from this assembly and returns it, so that it has a stack
    ///     trace and a throwing method as a thrown exception has.
    /// </summary>
    /// <param name="message">The message of the exception.</param>
    /// <returns>The thrown exception.</returns>
    private static InvalidOperationException ThrowAndCatch(string message)
    {
        try
        {
            throw new InvalidOperationException(message);
        }
        catch (InvalidOperationException ex)
        {
            return ex;
        }
    }

    /// <summary>
    ///     Replaces the only occurrence of a fragment, so that a corruption of a pruned document cannot silently miss.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="fragment">The fragment, which must occur exactly once.</param>
    /// <param name="replacement">The replacement.</param>
    /// <returns>The text with the fragment replaced.</returns>
    private static string ReplaceOnce(string text, string fragment, string replacement)
    {
        var index = text.IndexOf(fragment, StringComparison.Ordinal);
        Assert.True(index >= 0 && text.IndexOf(fragment, index + 1, StringComparison.Ordinal) < 0, $"Fragment not found exactly once: {fragment}");
        return string.Concat(text.AsSpan(0, index), replacement, text.AsSpan(index + fragment.Length));
    }
}
