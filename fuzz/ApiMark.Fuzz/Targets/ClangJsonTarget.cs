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
///         that type when the parser fails to decode a string or property name of the input (an escaped lone
///         surrogate, which clang never prints; the validity check records the failure of the same reader for each
///         such string, even in an input it then rejects, and only an exception thrown by the reader with one of
///         those messages is accepted), or
///         when the temporary file or scratch folder cannot be used (the exception then wraps the
///         <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> of the file system). Any other
///         <see cref="InvalidOperationException"/>, including a subtype such as <see cref="ObjectDisposedException"/>,
///         is a defect: the parser must tolerate a value of an unexpected JSON type. Every other exception escapes and
///         is a defect.
///     </para>
///     <para>
///         Oracles: when pruning succeeds, <see cref="CheckPruned"/> compares the pruned document with the input,
///         node by node at every depth, and allows only what pruning promises to change: leaving out the
///         <c>inner</c> property of a namespace-scope node that it can leave out. Idempotence (pruning the pruned document again gives the same document) is deliberately not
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
        var input = TryReadFirstValue(bytes, out var decodeFailures);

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
        catch (InvalidOperationException ex) when (IsDocumentedFailure(ex, decodeFailures))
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
    ///     <para>
    ///         These are the only sources of the exception that pruning documents: <see cref="Utf8JsonReader"/> throws
    ///         it when the parser decodes a string or property name that holds an escaped lone surrogate, and the parser
    ///         throws it, wrapping the cause, when the scratch folder or the temporary file cannot be created or read.
    ///         Only the exact type is accepted, so a subtype such as <see cref="ObjectDisposedException"/> is a defect
    ///         too.
    ///     </para>
    ///     <para>
    ///         A decode failure is accepted only when it is correlated with the input: it has no inner exception, it was
    ///         thrown by System.Text.Json (its <see cref="Exception.TargetSite"/> is a method of that assembly), and its
    ///         message is one that the validity check itself got from the same reader for a string of this input (see
    ///         <see cref="TryReadFirstValue"/>). The message is the correlation because System.Text.Json raises the
    ///         decode failure from one unescaping routine for both <see cref="Utf8JsonReader.GetString"/> and
    ///         <see cref="Utf8JsonReader.ValueTextEquals(ReadOnlySpan{byte})"/>, with a message that depends only on the
    ///         escaped text; and it is checked in the same process, so the runtime and the culture of the message are
    ///         the same. A merely input-wide flag would accept every <see cref="InvalidOperationException"/> of an
    ///         input that holds an undecodable string, such as the one System.Text.Json throws when the parser reads a
    ///         number as a string, which is a defect. Matching stack frames was not chosen: the frame names are
    ///         internal to System.Text.Json and can change with any runtime, while the message match needs no knowledge
    ///         of them. Handling the failure in the parser was not chosen either: the parser documents this exception,
    ///         and the oracle can tell it apart without a change to the code under test.
    ///     </para>
    /// </remarks>
    /// <param name="exception">The exception that pruning threw.</param>
    /// <param name="decodeFailures">
    ///     The messages of the decode failures that the validity check got for the strings and property names of the
    ///     input, before the end of its first value or before the point where it rejected the input.
    /// </param>
    /// <returns>True when the exception is documented for the input; false when it is a defect.</returns>
    internal static bool IsDocumentedFailure(InvalidOperationException exception, IReadOnlySet<string> decodeFailures) =>
        exception.GetType() == typeof(InvalidOperationException) &&
        (IsDecodeFailure(exception, decodeFailures) || exception.InnerException is IOException or UnauthorizedAccessException);

    /// <summary>
    ///     Tells whether an <see cref="InvalidOperationException"/> is the failure of System.Text.Json to decode a
    ///     string or property name of the input.
    /// </summary>
    /// <param name="exception">The exception that pruning threw.</param>
    /// <param name="decodeFailures">The messages of the decode failures that the validity check got for the input.</param>
    /// <returns>True when the exception is one of the input's decode failures.</returns>
    private static bool IsDecodeFailure(InvalidOperationException exception, IReadOnlySet<string> decodeFailures) =>
        exception.InnerException == null &&
        exception.TargetSite?.DeclaringType?.Assembly == typeof(Utf8JsonReader).Assembly &&
        decodeFailures.Contains(exception.Message);

    /// <summary>
    ///     Checks a pruned document against the promises of pruning, and throws for the first one it breaks.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The promises, which hold by design for every valid input (the design of <c>ClangAstParser</c>, section
    ///         <i>Streaming input</i>, and the <c>AstPruner</c> and <c>PrunedJsonWriter</c> classes): pruning only
    ///         leaves out <c>inner</c> properties of namespace-scope nodes, each with its whole value, and copies every
    ///         other token with its original bytes, adding only structure and commas. It never removes, adds, or
    ///         reorders an array element or any other property, and it never rewrites a value: it does not inject or
    ///         rewrite a location's <c>file</c>, although clang prints a file only when it changes and a dropped part
    ///         can hold the location that printed it.
    ///     </para>
    ///     <para>
    ///         So: the pruned text is one valid JSON value (O1); it is no larger than the input (O2); a root that is not
    ///         an object is copied whole, and an object root keeps every property in order, with every value other than
    ///         an <c>inner</c> array unchanged (O3). Every <c>inner</c> array of the root, and every kept <c>inner</c>
    ///         array of a namespace-scope node that can hold namespace-scope nodes, keeps every element in order; an
    ///         element that is not an object is unchanged, and an object element is a namespace-scope node (O4). A
    ///         namespace-scope node keeps every property other than <c>inner</c>, in order and unchanged; a kept
    ///         <c>inner</c> value is unchanged unless it is an array that can hold namespace-scope nodes, which is
    ///         checked in turn by O4; and an <c>inner</c> property is left out only where pruning can leave it out (O5).
    ///         Values are compared token by token with their raw bytes, so whitespace is ignored and no value is
    ///         compared decoded; names and kinds are classified after unescaping, as the pruner classifies them.
    ///     </para>
    ///     <para>
    ///         Limits: whether a node is owned depends on the location replay, which this oracle does not repeat, so it
    ///         checks necessary conditions only (see <see cref="ScopedNodeState"/>): a node that pruning could reduce
    ///         or leave out by its properties is accepted whether or not it was, and a node that the replay takes for a
    ///         bare location (an object whose first property is a numeric <c>offset</c>) is held to the rules of its
    ///         properties although the pruner copies it whole. The oracle never rejects what pruning can write; a
    ///         defect that only removes or keeps the <c>inner</c> of a node that could be reduced or dropped is not
    ///         seen.
    ///     </para>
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
            RequireEqual(input, output, DocumentPath.Root);
            return;
        }

        // O3: an object root keeps every property, in order, and every value other than an inner array
        RequireSameNames(input.Properties, output.Properties, includeInner: true, DocumentPath.Root);
        var pending = new Stack<ScopedArray>();
        for (var index = 0; index < input.Properties.Count; index++)
        {
            var property = input.Properties[index];
            if (property.IsInner && property.Value.Token == JsonTokenType.StartArray)
            {
                pending.Push(new ScopedArray(property.Value, output.Properties[index].Value, DocumentPath.Root.Property(property.Name)));
            }
            else
            {
                RequireEqualProperty(property, output.Properties[index], DocumentPath.Root);
            }
        }

        // O4 and O5, without recursion: namespaces can nest as deep as the reader allows
        while (pending.Count > 0)
        {
            CheckScopedElements(pending.Pop(), pending);
        }
    }

    /// <summary>
    ///     Checks an <c>inner</c> array whose object elements are namespace-scope nodes (O4), and the nodes in it (O5).
    /// </summary>
    /// <param name="array">The array in the input and in the pruned document, with its place.</param>
    /// <param name="pending">Receives the kept <c>inner</c> arrays of the nodes that hold namespace-scope nodes in turn.</param>
    /// <exception cref="FuzzCrashException">Thrown when an element was lost, moved, or changed beyond what pruning allows.</exception>
    private static void CheckScopedElements(ScopedArray array, Stack<ScopedArray> pending)
    {
        var (input, output, path) = array;
        if (output.Token != JsonTokenType.StartArray || output.Items.Count != input.Items.Count)
        {
            throw new FuzzCrashException(
                $"The inner array {path} of {input.Items.Count} elements became {output.Token} with {output.Items.Count} elements.");
        }

        // Elements are matched by position: pruning never removes, adds, or reorders one
        for (var index = 0; index < input.Items.Count; index++)
        {
            var node = input.Items[index];
            var elementPath = path.Element(index);
            if (node.Token == JsonTokenType.StartObject)
            {
                CheckScopedNode(node, output.Items[index], elementPath, pending);
            }
            else
            {
                RequireEqual(node, output.Items[index], elementPath);
            }
        }
    }

    /// <summary>
    ///     Checks a namespace-scope node (O5): every property other than <c>inner</c> is kept unchanged and in order,
    ///     and each <c>inner</c> property is kept unchanged, kept and reduced, or left out, as its node allows.
    /// </summary>
    /// <param name="node">The node in the input.</param>
    /// <param name="prunedNode">The node in the pruned document.</param>
    /// <param name="path">The place of the node, for the message.</param>
    /// <param name="pending">Receives the kept <c>inner</c> arrays that hold namespace-scope nodes in turn.</param>
    /// <exception cref="FuzzCrashException">Thrown when the node changed beyond what pruning allows.</exception>
    private static void CheckScopedNode(JsonNodeTree node, JsonNodeTree prunedNode, DocumentPath path, Stack<ScopedArray> pending)
    {
        if (prunedNode.Token != JsonTokenType.StartObject)
        {
            throw new FuzzCrashException($"The node {path} changed from an object to {prunedNode.Token}.");
        }

        // Every property other than inner stays, in order; so the pruned properties split into the same runs
        RequireSameNames(
            [.. node.Properties.Where(property => !property.IsInner)],
            [.. prunedNode.Properties.Where(property => !property.IsInner)],
            includeInner: false,
            path);

        // Walk the runs of inner properties and the property other than inner that ends each run, updating what the
        // pruner knows of the node as it reaches each inner property
        var state = new ScopedNodeState();
        var inputIndex = 0;
        var outputIndex = 0;
        while (true)
        {
            var runStart = inputIndex;
            while (inputIndex < node.Properties.Count && node.Properties[inputIndex].IsInner)
            {
                inputIndex++;
            }

            outputIndex = CheckInnerRun(node, runStart, inputIndex - runStart, prunedNode, outputIndex, state, path, pending);
            if (inputIndex == node.Properties.Count)
            {
                // Both nodes must end here: a pruned property after the last run of the input (an inner moved to the
                // end, or one added) would otherwise go unchecked. The names check above and the run check make this
                // unreachable today; it is kept so that this walk does not depend on them to see the end
                if (outputIndex != prunedNode.Properties.Count)
                {
                    throw new FuzzCrashException(
                        $"The node {path} has {prunedNode.Properties.Count - outputIndex} properties after the last property of the input: " +
                        $"[{DescribeNames(prunedNode.Properties.Skip(outputIndex))}].");
                }

                return;
            }

            var property = node.Properties[inputIndex];
            RequireEqualProperty(property, prunedNode.Properties[outputIndex], path);
            state.Observe(property);
            inputIndex++;
            outputIndex++;
        }
    }

    /// <summary>
    ///     Checks one run of consecutive <c>inner</c> properties of a namespace-scope node against the run of
    ///     <c>inner</c> properties at the same place in the pruned node.
    /// </summary>
    /// <remarks>
    ///     All properties of a run are decided with the same properties read before them, so they share
    ///     <paramref name="state"/>. The only thing that changes between them is the set of origins that the replay
    ///     has recorded, which only grows (an origin recorded inside one of them, for a node with the same id, keeps
    ///     the later ones); so when some are left out, they are the first ones of the run, and the kept ones are
    ///     matched with the last ones. clang prints at most one <c>inner</c> per node; a run longer than one comes
    ///     only from a mutated input.
    /// </remarks>
    /// <param name="node">The node in the input.</param>
    /// <param name="runStart">The index of the first property of the run in <paramref name="node"/>.</param>
    /// <param name="runLength">The number of properties of the run; zero for a run that is empty.</param>
    /// <param name="prunedNode">The node in the pruned document.</param>
    /// <param name="outputIndex">The index of the first property of the pruned run in <paramref name="prunedNode"/>.</param>
    /// <param name="state">What the pruner knows of the node when it reaches the run.</param>
    /// <param name="path">The place of the node, for the message.</param>
    /// <param name="pending">Receives the kept <c>inner</c> arrays that hold namespace-scope nodes in turn.</param>
    /// <returns>The index of the first property after the pruned run.</returns>
    /// <exception cref="FuzzCrashException">Thrown when the run changed beyond what pruning allows.</exception>
    private static int CheckInnerRun(
        JsonNodeTree node,
        int runStart,
        int runLength,
        JsonNodeTree prunedNode,
        int outputIndex,
        ScopedNodeState state,
        DocumentPath path,
        Stack<ScopedArray> pending)
    {
        // The pruned run ends at the next property other than inner, or at the end of the node
        var kept = 0;
        while (outputIndex + kept < prunedNode.Properties.Count && prunedNode.Properties[outputIndex + kept].IsInner)
        {
            kept++;
        }

        if (kept > runLength)
        {
            throw new FuzzCrashException(
                $"The node {path} has {kept} inner properties where the input has {runLength}.");
        }

        if (kept < runLength && !state.CanDrop)
        {
            throw new FuzzCrashException(
                $"The node {path} lost {runLength - kept} inner properties, which pruning keeps for {state.Describe()}.");
        }

        // The kept properties are the last ones of the run; each is unchanged, or reduced when it holds namespace-scope
        // nodes
        var first = runStart + runLength - kept;
        for (var index = 0; index < kept; index++)
        {
            var property = node.Properties[first + index];
            var prunedProperty = prunedNode.Properties[outputIndex + index];
            if (state.CanReduce && property.Value.Token == JsonTokenType.StartArray)
            {
                RequireSameName(property, prunedProperty, path);
                pending.Push(new ScopedArray(property.Value, prunedProperty.Value, path.Property(property.Name)));
            }
            else
            {
                RequireEqualProperty(property, prunedProperty, path);
            }
        }

        return outputIndex + kept;
    }

    /// <summary>
    ///     Requires two property lists to have the same raw names in the same order.
    /// </summary>
    /// <param name="input">The properties in the input.</param>
    /// <param name="output">The properties in the pruned document.</param>
    /// <param name="includeInner">Whether the lists include the inner properties (only for the message).</param>
    /// <param name="path">The place of the object that holds the properties, for the message.</param>
    /// <exception cref="FuzzCrashException">Thrown when the names differ.</exception>
    private static void RequireSameNames(
        IReadOnlyList<JsonNodeProperty> input,
        IReadOnlyList<JsonNodeProperty> output,
        bool includeInner,
        DocumentPath path)
    {
        var same = input.Count == output.Count &&
            input.Zip(output).All(pair => pair.First.Name.AsSpan().SequenceEqual(pair.Second.Name));
        if (!same)
        {
            var scope = includeInner ? "properties" : "properties other than inner";
            throw new FuzzCrashException(
                $"The {scope} of {path} changed from [{DescribeNames(input)}] to [{DescribeNames(output)}].");
        }
    }

    /// <summary>
    ///     Requires a property to keep its raw name.
    /// </summary>
    /// <param name="input">The property in the input.</param>
    /// <param name="output">The property at the same place in the pruned document.</param>
    /// <param name="owner">The place of the object that holds the property, for the message.</param>
    /// <exception cref="FuzzCrashException">Thrown when the names differ.</exception>
    private static void RequireSameName(JsonNodeProperty input, JsonNodeProperty output, DocumentPath owner)
    {
        if (!input.Name.AsSpan().SequenceEqual(output.Name))
        {
            throw new FuzzCrashException(
                $"The property '{Encoding.UTF8.GetString(input.Name)}' of {owner} became '{Encoding.UTF8.GetString(output.Name)}'.");
        }
    }

    /// <summary>
    ///     Requires a property to keep its raw name and its value, token by token.
    /// </summary>
    /// <param name="input">The property in the input.</param>
    /// <param name="output">The property at the same place in the pruned document.</param>
    /// <param name="owner">The place of the object that holds the property, for the message.</param>
    /// <exception cref="FuzzCrashException">Thrown when the name or the value differs.</exception>
    private static void RequireEqualProperty(JsonNodeProperty input, JsonNodeProperty output, DocumentPath owner)
    {
        RequireSameName(input, output, owner);
        if (!JsonNodeTree.ValueEquals(input.Value, output.Value))
        {
            throw new FuzzCrashException(
                $"The value of {owner}, property '{Encoding.UTF8.GetString(input.Name)}' changed during pruning.");
        }
    }

    /// <summary>
    ///     Requires two values to be the same token by token, comparing the raw bytes of every name and scalar.
    /// </summary>
    /// <param name="input">The value in the input.</param>
    /// <param name="output">The value in the pruned document.</param>
    /// <param name="path">The place of the value, for the message.</param>
    /// <exception cref="FuzzCrashException">Thrown when the values differ.</exception>
    private static void RequireEqual(JsonNodeTree input, JsonNodeTree output, DocumentPath path)
    {
        if (!JsonNodeTree.ValueEquals(input, output))
        {
            throw new FuzzCrashException($"The value of {path} changed during pruning.");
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
    ///     An <c>inner</c> array whose object elements are namespace-scope nodes, in the input and in the pruned
    ///     document, waiting to be checked.
    /// </summary>
    /// <param name="Input">The array in the input.</param>
    /// <param name="Output">The value at the same place in the pruned document.</param>
    /// <param name="Path">The place of the array, for the message.</param>
    private readonly record struct ScopedArray(JsonNodeTree Input, JsonNodeTree Output, DocumentPath Path);

    /// <summary>
    ///     What the pruner can know of a namespace-scope node when it reaches one of its <c>inner</c> properties, from
    ///     the properties before it, and the necessary conditions it gives for leaving out or reducing that property.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The pruner decides an <c>inner</c> property when it reaches its name (<c>AstPruner.DecideInner</c>), from
    ///         the node's last <c>kind</c> (null when it is not a string), its last <c>id</c>, whether one of its
    ///         <c>loc</c> values is a non-empty object, and its last <c>name</c> string. It leaves the property out only
    ///         for a <c>NamespaceDecl</c> whose name is reserved, or for a declaration the walk enters (a kind that ends
    ///         with <c>Decl</c>, other than <c>ParmVarDecl</c>) that is not a <c>LinkageSpecDecl</c>,
    ///         <c>NamespaceDecl</c>, or template, has a string id and a non-empty location, and is known not to be owned.
    ///         It treats the elements of a kept <c>inner</c> array as namespace-scope nodes only for a
    ///         <c>NamespaceDecl</c> (whose name is not reserved), a <c>LinkageSpecDecl</c>, and a
    ///         <c>ClassTemplateDecl</c>, <c>FunctionTemplateDecl</c>, or <c>VarTemplateDecl</c> known not to be owned
    ///         (which needs the same id and location). Anything else is copied whole.
    ///     </para>
    ///     <para>
    ///         The conditions here are necessary, not sufficient: ownership comes from the location replay, which is not
    ///         repeated, and the pruner reads no <c>kind</c> or <c>id</c> of a node that the replay ignores (one shaped
    ///         like a bare location) and so copies it whole; both cases only make the oracle accept more.
    ///     </para>
    /// </remarks>
    private sealed class ScopedNodeState
    {
        /// <summary>The kind of a namespace, whose namespace-scope nodes are in its <c>inner</c>.</summary>
        private const string NamespaceKind = "NamespaceDecl";

        /// <summary>The kind of an <c>extern "C"</c> block, whose namespace-scope nodes are in its <c>inner</c>.</summary>
        private const string LinkageKind = "LinkageSpecDecl";

        /// <summary>The decoded value of the last <c>kind</c> so far; null when it is missing, not a string, or cannot be decoded.</summary>
        private string? _kind;

        /// <summary>Whether the last <c>id</c> so far is a string that can be decoded.</summary>
        private bool _hasStringId;

        /// <summary>Whether a <c>loc</c> so far is an object with at least one property.</summary>
        private bool _hasNonEmptyLocation;

        /// <summary>The decoded value of the last <c>name</c> string so far; a value of another type leaves it unchanged.</summary>
        private string? _name;

        /// <summary>Gets a value indicating whether pruning can leave out an <c>inner</c> property reached now.</summary>
        internal bool CanDrop => _kind switch
        {
            NamespaceKind => IsReservedName,
            LinkageKind => false,
            _ => !IsTemplateKind && IsWalkedDeclarationKind && _hasStringId && _hasNonEmptyLocation,
        };

        /// <summary>
        ///     Gets a value indicating whether pruning can keep an <c>inner</c> array reached now with its object
        ///     elements reduced as namespace-scope nodes, rather than copied whole.
        /// </summary>
        internal bool CanReduce => _kind switch
        {
            NamespaceKind => !IsReservedName,
            LinkageKind => true,
            _ => IsTemplateKind && _hasStringId && _hasNonEmptyLocation,
        };

        /// <summary>Gets a value indicating whether the kind is a template that wraps a declaration.</summary>
        private bool IsTemplateKind => _kind is "ClassTemplateDecl" or "FunctionTemplateDecl" or "VarTemplateDecl";

        /// <summary>Gets a value indicating whether the kind is a declaration the walk enters: it ends with <c>Decl</c> and is not <c>ParmVarDecl</c>.</summary>
        private bool IsWalkedDeclarationKind =>
            _kind != null && _kind != "ParmVarDecl" && _kind.EndsWith("Decl", StringComparison.Ordinal);

        /// <summary>Gets a value indicating whether a <c>name</c> string was read and is reserved.</summary>
        private bool IsReservedName => _name != null && IsReservedIdentifier(_name);

        /// <summary>
        ///     Updates the state with a property other than <c>inner</c>, in document order.
        /// </summary>
        /// <param name="property">The property.</param>
        internal void Observe(JsonNodeProperty property)
        {
            var value = property.Value;
            var isString = value.Token == JsonTokenType.String;
            switch (property.Text)
            {
                case "kind":
                    _kind = isString ? value.Text : null;
                    break;

                case "id":
                    _hasStringId = isString && value.Text != null;
                    break;

                case "loc":
                    _hasNonEmptyLocation |= value.Token == JsonTokenType.StartObject && value.Properties.Count > 0;
                    break;

                case "name" when isString && value.Text != null:
                    _name = value.Text;
                    break;
            }
        }

        /// <summary>
        ///     Tells whether an identifier is reserved for the C++ implementation, as the C++ standard defines it: it
        ///     begins with two underscores, or with an underscore and an uppercase letter.
        /// </summary>
        /// <remarks>Pruning leaves out the <c>inner</c> of a <c>NamespaceDecl</c> with such a name, because the walk skips it.</remarks>
        /// <param name="name">The identifier.</param>
        /// <returns>True for a reserved identifier.</returns>
        private static bool IsReservedIdentifier(string name) =>
            name.StartsWith("__", StringComparison.Ordinal) ||
            (name.Length > 1 && name[0] == '_' && char.IsAsciiLetterUpper(name[1]));

        /// <summary>
        ///     Describes the node for a message.
        /// </summary>
        /// <returns>The kind of the node, or a note that it has none.</returns>
        internal string Describe() => _kind == null ? "a node without a string kind" : $"a node of kind '{_kind}'";
    }

    /// <summary>
    ///     The place of a value in a document, such as <c>root.inner[2].inner[0]</c>, built step by step and rendered
    ///     only for a message.
    /// </summary>
    private sealed class DocumentPath
    {
        /// <summary>The place of the root value.</summary>
        internal static readonly DocumentPath Root = new(null, null, 0);

        /// <summary>The place that holds this one; null for the root.</summary>
        private readonly DocumentPath? _parent;

        /// <summary>The raw name of the property this place is the value of; null for an element or the root.</summary>
        private readonly byte[]? _name;

        /// <summary>The index of the element this place is; used only when <see cref="_name"/> is null.</summary>
        private readonly int _index;

        /// <summary>
        ///     Initializes a new instance of the <see cref="DocumentPath"/> class.
        /// </summary>
        /// <param name="parent">The place that holds this one; null for the root.</param>
        /// <param name="name">The raw name of the property; null for an element.</param>
        /// <param name="index">The index of the element.</param>
        private DocumentPath(DocumentPath? parent, byte[]? name, int index)
        {
            _parent = parent;
            _name = name;
            _index = index;
        }

        /// <summary>
        ///     Gets the place of a property of the object at this place.
        /// </summary>
        /// <param name="name">The raw name of the property.</param>
        /// <returns>The place of the property's value.</returns>
        internal DocumentPath Property(byte[] name) => new(this, name, 0);

        /// <summary>
        ///     Gets the place of an element of the array at this place.
        /// </summary>
        /// <param name="index">The index of the element.</param>
        /// <returns>The place of the element.</returns>
        internal DocumentPath Element(int index) => new(this, null, index);

        /// <inheritdoc/>
        public override string ToString()
        {
            // Walk up without recursion: the path can be as deep as the reader allows
            var steps = new List<string>();
            for (var place = this; place._parent != null; place = place._parent)
            {
                steps.Add(place._name != null ? $".{Encoding.UTF8.GetString(place._name)}" : $"[{place._index}]");
            }

            steps.Add("root");
            steps.Reverse();
            return string.Concat(steps);
        }
    }

    /// <summary>
    ///     Reads the first JSON value of the input as the parser's reader does, ignoring anything after it.
    /// </summary>
    /// <remarks>
    ///     This is the validity check of the target: it accepts exactly the inputs that the streaming reader of the
    ///     parser accepts, because both use <see cref="Utf8JsonReader"/> with the same options and both stop at the end of
    ///     the first value.
    /// </remarks>
    /// <param name="bytes">The UTF-8 bytes of the input.</param>
    /// <param name="decodeFailures">
    ///     Receives the messages of the exceptions that the reader threw for strings and property names that cannot be
    ///     decoded, before the end of the first value or before the point where the input was rejected; the parser
    ///     reads the same tokens up to there. Empty when every string decodes.
    /// </param>
    /// <returns>The value, or null when the input does not start with one valid JSON value.</returns>
    internal static JsonNodeTree? TryReadFirstValue(byte[] bytes, out IReadOnlySet<string> decodeFailures)
    {
        var failures = new HashSet<string>(StringComparer.Ordinal);
        decodeFailures = failures;
        try
        {
            var reader = new Utf8JsonReader(bytes, ReaderOptions);
            return reader.Read() ? JsonNodeTree.Read(ref reader, failures) : null;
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

            // Only the input's decode failures decide an outcome; the pruned document's are not needed
            var value = JsonNodeTree.Read(ref reader, new HashSet<string>(StringComparer.Ordinal));
            return reader.Read() ? null : value;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
