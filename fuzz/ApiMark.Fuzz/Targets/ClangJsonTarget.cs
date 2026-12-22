using System.Text;
using System.Text.Json;
using ApiMark.Cpp;
using ApiMark.Cpp.CppAst;

namespace ApiMark.Fuzz.Targets;

/// <summary>
///     Fuzz target for the streaming reader and pruner of clang's JSON AST output: prunes the input as the C++
///     generator prunes the output of clang, and checks the pruned document against what pruning promises.
/// </summary>
/// <remarks>
///     <para>
///         The target calls <see cref="ClangAstParser.PruneAstForTests"/>, which spools the input to a temporary
///         file, reads it once with the streaming reader, replays every location to decide which declarations are
///         in the selected header, writes the pruned document, and parses it back. The layout is fixed: one public
///         include root (<see cref="IncludeRoot"/>) and one selected header (<see cref="SelectedHeader"/>). Both are
///         rooted Unix-style paths that do not exist; on Windows they resolve onto the current drive, and the input
///         paths that spell them resolve the same way, so ownership is decided identically on every operating
///         system.
///     </para>
///     <para>
///         Documented outcomes for an input, which return normally: a <see cref="JsonException"/> (or a subtype)
///         when the input is not one valid JSON value, and an <see cref="InvalidOperationException"/> of exactly
///         that type when the input holds a string or property name that cannot be decoded (an escaped lone
///         surrogate, which clang never prints; the validity check records it, even in an input it then rejects), or
///         when the temporary file or scratch folder cannot be used (the exception then wraps the
///         <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> of the file system). Any other
///         <see cref="InvalidOperationException"/>, including a subtype such as <see cref="ObjectDisposedException"/>,
///         is a defect: the parser must tolerate a value of an unexpected JSON type. Every other exception escapes and
///         is a defect.
///     </para>
///     <para>
///         Oracles: when pruning succeeds, <see cref="CheckPruned"/> checks the structural promises that hold by
///         design. Idempotence (pruning the pruned document again gives the same document) is deliberately not
///         checked: the ownership of a node can depend on a location printed inside a part that pruning drops,
///         because clang prints a location's file only when it changes, so a second pass can attribute a node to a
///         different file than the first one did.
///     </para>
///     <para>
///         Coverage limits: the inputs are at most 64 KiB, so the growth of the 1 MiB read buffer and the shift
///         of an incomplete token across reads are never reached, and the path that re-reads a location from the
///         spooled file is reached only for small documents; the unit tests of the parser cover those paths with
///         large outputs. Each input creates a scratch folder and a temporary file, and the file paths in the
///         input are resolved against the real file system.
///     </para>
/// </remarks>
internal static class ClangJsonTarget
{
    /// <summary>The public include root of the fixed layout.</summary>
    internal const string IncludeRoot = "/apimark-fuzz/include";

    /// <summary>The selected header of the fixed layout: declarations in this file are owned.</summary>
    internal const string SelectedHeader = "/apimark-fuzz/include/api.h";

    /// <summary>
    ///     The maximum JSON nesting depth of the validity check and of the oracle's reader. It must equal the depth
    ///     that the parser accepts from clang (<c>ClangAstParser.MaxJsonDepth</c>); a smaller value would only make the
    ///     oracle check fewer inputs, never report a false defect.
    /// </summary>
    private const int ParserMaxDepth = 2048;

    /// <summary>The name of the property that holds the child nodes of a clang node.</summary>
    private static readonly byte[] InnerName = "inner"u8.ToArray();

    /// <summary>The reader options of the validity check and the oracle: the depth limit of the parser's reader.</summary>
    private static readonly JsonReaderOptions ReaderOptions = new() { MaxDepth = ParserMaxDepth };

    /// <summary>The generator options of the fixed layout; only the public include roots are read by pruning.</summary>
    private static readonly CppGeneratorOptions Options = new()
    {
        LibraryName = "Fuzz",
        PublicIncludeRoots = [IncludeRoot]
    };

    /// <summary>
    ///     Runs the target.
    /// </summary>
    /// <param name="data">The bytes of the clang JSON AST output, read as UTF-8.</param>
    /// <exception cref="FuzzCrashException">Thrown when the pruned document breaks a promise of pruning.</exception>
    internal static void Run(ReadOnlySpan<byte> data)
    {
        // The parser reads the text as UTF-8 bytes, so the validity check and the size oracle use the same bytes
        var text = TargetSupport.Decode(data);
        var bytes = Encoding.UTF8.GetBytes(text);
        var input = TryReadFirstValue(bytes, out var hasUndecodableString);

        string pruned;
        try
        {
            pruned = Prune(text);
        }
        catch (JsonException) when (input == null)
        {
            // Not one valid JSON value: the documented outcome. A JSON error on a valid value escapes, because then
            // the pruned document that the parser wrote was not valid JSON
            return;
        }
        catch (InvalidOperationException ex) when (IsDocumentedFailure(ex, hasUndecodableString))
        {
            // A string that cannot be decoded, or a temporary file that cannot be used: the documented outcome. Any
            // other InvalidOperationException escapes and is a defect
            return;
        }

        if (input == null)
        {
            throw new FuzzCrashException("Pruning accepted an input that is not one valid JSON value.");
        }

        CheckPruned(input, pruned, bytes.Length);
    }

    /// <summary>
    ///     Prunes the text with the fixed layout, as the C++ generator prunes the output of clang.
    /// </summary>
    /// <param name="text">The clang JSON AST output.</param>
    /// <returns>The text of the pruned document.</returns>
    /// <exception cref="JsonException">Thrown when the text is not one valid JSON value.</exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when a string or property name the parser reads cannot be decoded, or the temporary file or scratch
    ///     folder cannot be used.
    /// </exception>
    internal static string Prune(string text) => ClangAstParser.PruneAstForTests(text, [SelectedHeader], Options);

    /// <summary>
    ///     Tells whether an <see cref="InvalidOperationException"/> from pruning is a documented outcome for the input
    ///     rather than a defect.
    /// </summary>
    /// <remarks>
    ///     These are the only sources of the exception that pruning documents: <see cref="Utf8JsonReader"/> throws it
    ///     when the parser decodes a string or property name that holds an escaped lone surrogate, and the parser throws
    ///     it, wrapping the cause, when the scratch folder or the temporary file cannot be created or read. Only the exact
    ///     type is accepted, so a subtype such as <see cref="ObjectDisposedException"/> is a defect too.
    /// </remarks>
    /// <param name="exception">The exception that pruning threw.</param>
    /// <param name="hasUndecodableString">
    ///     Whether the validity check read a string or property name that cannot be decoded, before the end of the
    ///     input's first value or before the point where it rejected the input.
    /// </param>
    /// <returns>True when the exception is documented for the input; false when it is a defect.</returns>
    internal static bool IsDocumentedFailure(InvalidOperationException exception, bool hasUndecodableString) =>
        exception.GetType() == typeof(InvalidOperationException) &&
        (hasUndecodableString || exception.InnerException is IOException or UnauthorizedAccessException);

    /// <summary>
    ///     Checks a pruned document against the promises of pruning, and throws for the first one it breaks.
    /// </summary>
    /// <remarks>
    ///     The promises, which hold by design for every valid input: the pruned text is one valid JSON value
    ///     (O1); it is no larger than the input, because pruning only leaves out properties and whitespace and
    ///     copies every token with its original bytes (O2); a root that is not an object is copied whole, and an
    ///     object root keeps every property in order, with every value other than <c>inner</c> unchanged (O3); a
    ///     root <c>inner</c> array keeps every element, and each object element (a namespace-scope node) keeps
    ///     every property other than <c>inner</c> unchanged and in order, and has no more <c>inner</c> properties
    ///     than before (O4). Values are compared token by token with their raw bytes, so whitespace is ignored and
    ///     no string is decoded.
    /// </remarks>
    /// <param name="input">The first JSON value of the input, as read by <see cref="TryReadFirstValue"/>.</param>
    /// <param name="pruned">The text that pruning returned.</param>
    /// <param name="inputByteCount">The number of UTF-8 bytes of the input text.</param>
    /// <exception cref="FuzzCrashException">Thrown when the pruned document breaks a promise.</exception>
    internal static void CheckPruned(JsonNodeTree input, string pruned, int inputByteCount)
    {
        // O1: the pruned text is exactly one valid JSON value
        var prunedBytes = Encoding.UTF8.GetBytes(pruned);
        var output = TryReadSingleValue(prunedBytes)
            ?? throw new FuzzCrashException("The pruned document is not one valid JSON value.");

        // O2: pruning never adds bytes
        if (prunedBytes.Length > inputByteCount)
        {
            throw new FuzzCrashException(
                $"The pruned document has {prunedBytes.Length} bytes, more than the {inputByteCount} bytes of the input.");
        }

        // O3: the root keeps its kind; a root that is not an object is copied whole
        if (input.Token != output.Token)
        {
            throw new FuzzCrashException($"The root changed from {input.Token} to {output.Token}.");
        }

        if (input.Token != JsonTokenType.StartObject)
        {
            RequireEqual(input, output, "the root");
            return;
        }

        // O3: an object root keeps every property, in order, and every value other than inner
        RequireSameNames(input.Properties, output.Properties, includeInner: true, "the root");
        for (var index = 0; index < input.Properties.Count; index++)
        {
            var (name, isInner, value) = input.Properties[index];
            var prunedValue = output.Properties[index].Value;
            if (!isInner || value.Token != JsonTokenType.StartArray)
            {
                RequireEqual(value, prunedValue, $"root property '{Encoding.UTF8.GetString(name)}'");
                continue;
            }

            // O4: a root inner array keeps every element; its nodes lose at most their inner properties
            CheckScopedElements(value, prunedValue);
        }
    }

    /// <summary>
    ///     Checks the elements of a root <c>inner</c> array: the namespace-scope nodes.
    /// </summary>
    /// <param name="input">The array in the input.</param>
    /// <param name="output">The array in the pruned document.</param>
    /// <exception cref="FuzzCrashException">Thrown when an element was lost or changed beyond its inner properties.</exception>
    private static void CheckScopedElements(JsonNodeTree input, JsonNodeTree output)
    {
        if (output.Token != JsonTokenType.StartArray || output.Items.Count != input.Items.Count)
        {
            throw new FuzzCrashException(
                $"The root inner array of {input.Items.Count} elements became {output.Token} with {output.Items.Count} elements.");
        }

        for (var index = 0; index < input.Items.Count; index++)
        {
            var node = input.Items[index];
            var prunedNode = output.Items[index];
            var where = $"top-level node {index}";
            if (node.Token != JsonTokenType.StartObject)
            {
                RequireEqual(node, prunedNode, where);
                continue;
            }

            if (prunedNode.Token != JsonTokenType.StartObject)
            {
                throw new FuzzCrashException($"{where} changed from an object to {prunedNode.Token}.");
            }

            // Every property other than inner stays, in order and unchanged
            var kept = node.Properties.Where(property => !property.IsInner).ToList();
            var prunedKept = prunedNode.Properties.Where(property => !property.IsInner).ToList();
            RequireSameNames(kept, prunedKept, includeInner: false, where);
            for (var property = 0; property < kept.Count; property++)
            {
                RequireEqual(kept[property].Value, prunedKept[property].Value, $"{where}, property '{Encoding.UTF8.GetString(kept[property].Name)}'");
            }

            // The inner properties can only be left out
            var innerCount = node.Properties.Count - kept.Count;
            var prunedInnerCount = prunedNode.Properties.Count - prunedKept.Count;
            if (prunedInnerCount > innerCount)
            {
                throw new FuzzCrashException($"{where} has {prunedInnerCount} inner properties, more than its {innerCount} before pruning.");
            }
        }
    }

    /// <summary>
    ///     Requires two property lists to have the same raw names in the same order.
    /// </summary>
    /// <param name="input">The properties in the input.</param>
    /// <param name="output">The properties in the pruned document.</param>
    /// <param name="includeInner">Whether the lists include the inner properties (only for the message).</param>
    /// <param name="where">The place in the document, for the message.</param>
    /// <exception cref="FuzzCrashException">Thrown when the names differ.</exception>
    private static void RequireSameNames(
        IReadOnlyList<JsonNodeProperty> input,
        IReadOnlyList<JsonNodeProperty> output,
        bool includeInner,
        string where)
    {
        var same = input.Count == output.Count &&
            input.Zip(output).All(pair => pair.First.Name.AsSpan().SequenceEqual(pair.Second.Name));
        if (!same)
        {
            var scope = includeInner ? "properties" : "properties other than inner";
            throw new FuzzCrashException(
                $"The {scope} of {where} changed from [{DescribeNames(input)}] to [{DescribeNames(output)}].");
        }
    }

    /// <summary>
    ///     Requires two values to be the same token by token, comparing the raw bytes of every name and scalar.
    /// </summary>
    /// <param name="input">The value in the input.</param>
    /// <param name="output">The value in the pruned document.</param>
    /// <param name="where">The place in the document, for the message.</param>
    /// <exception cref="FuzzCrashException">Thrown when the values differ.</exception>
    private static void RequireEqual(JsonNodeTree input, JsonNodeTree output, string where)
    {
        if (!JsonNodeTree.ValueEquals(input, output))
        {
            throw new FuzzCrashException($"The value of {where} changed during pruning.");
        }
    }

    /// <summary>
    ///     Lists raw property names for a message.
    /// </summary>
    /// <param name="properties">The properties.</param>
    /// <returns>The names, separated by commas.</returns>
    private static string DescribeNames(IEnumerable<JsonNodeProperty> properties) =>
        string.Join(", ", properties.Select(property => Encoding.UTF8.GetString(property.Name)));

    /// <summary>
    ///     Reads the first JSON value of the input as the parser's reader does, ignoring anything after it.
    /// </summary>
    /// <remarks>
    ///     This is the validity check of the target: it accepts exactly the inputs that the streaming reader of the
    ///     parser accepts, because both use <see cref="Utf8JsonReader"/> with the same options and both stop at the end of
    ///     the first value.
    /// </remarks>
    /// <param name="bytes">The UTF-8 bytes of the input.</param>
    /// <param name="hasUndecodableString">
    ///     Receives whether a string or property name that cannot be decoded was read, before the end of the first
    ///     value or before the point where the input was rejected; the parser reads the same tokens up to there.
    /// </param>
    /// <returns>The value, or null when the input does not start with one valid JSON value.</returns>
    internal static JsonNodeTree? TryReadFirstValue(byte[] bytes, out bool hasUndecodableString)
    {
        hasUndecodableString = false;
        try
        {
            var reader = new Utf8JsonReader(bytes, ReaderOptions);
            return reader.Read() ? JsonNodeTree.Read(ref reader, InnerName, ref hasUndecodableString) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Reads a text that must hold exactly one JSON value and nothing after it but whitespace.
    /// </summary>
    /// <param name="bytes">The UTF-8 bytes of the text.</param>
    /// <returns>The value, or null when the text is not exactly one valid JSON value.</returns>
    private static JsonNodeTree? TryReadSingleValue(byte[] bytes)
    {
        try
        {
            var reader = new Utf8JsonReader(bytes, ReaderOptions);
            if (!reader.Read())
            {
                return null;
            }

            // Only the input's flag decides an outcome; the pruned document's is not needed
            var hasUndecodableString = false;
            var value = JsonNodeTree.Read(ref reader, InnerName, ref hasUndecodableString);
            return reader.Read() ? null : value;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
