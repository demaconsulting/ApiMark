using System.Text.Json;

namespace ApiMark.Fuzz.Targets;

/// <summary>
///     One JSON value read token by token, keeping the raw bytes of every property name and scalar.
/// </summary>
/// <remarks>
///     The oracles compare an input with what the code under test wrote from it. That code copies tokens with their
///     original bytes, escapes included, so the oracles compare raw bytes and never decode a string: a decoded
///     comparison would throw for a string that holds an escaped lone surrogate, which is valid JSON, and would
///     report a false defect. The tree is built and compared without recursion, so a value nested as deep as the
///     reader allows cannot exhaust the stack.
/// </remarks>
internal sealed class JsonNodeTree
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="JsonNodeTree"/> class.
    /// </summary>
    /// <param name="token">The token that starts the value.</param>
    /// <param name="raw">The raw bytes of a scalar (between the quotes for a string); empty for a container.</param>
    private JsonNodeTree(JsonTokenType token, byte[] raw)
    {
        Token = token;
        Raw = raw;
    }

    /// <summary>
    ///     Gets the token that starts the value: <see cref="JsonTokenType.StartObject"/>,
    ///     <see cref="JsonTokenType.StartArray"/>, or the scalar token.
    /// </summary>
    internal JsonTokenType Token { get; }

    /// <summary>Gets the raw bytes of a scalar (between the quotes for a string); empty for a container.</summary>
    internal byte[] Raw { get; }

    /// <summary>Gets the properties of an object, in document order; empty for any other value.</summary>
    internal List<JsonNodeProperty> Properties { get; } = [];

    /// <summary>Gets the elements of an array, in document order; empty for any other value.</summary>
    internal List<JsonNodeTree> Items { get; } = [];

    /// <summary>
    ///     Reads one value from a reader positioned on its first token.
    /// </summary>
    /// <param name="reader">The reader, on the first token of the value; left on its last token.</param>
    /// <param name="innerName">
    ///     The name that marks a property as <see cref="JsonNodeProperty.IsInner"/>, compared after unescaping, as
    ///     the code under test compares it.
    /// </param>
    /// <param name="hasUndecodableString">
    ///     Set to <see langword="true"/> as soon as a string or property name is read that cannot be decoded (an escaped
    ///     lone surrogate); left unchanged otherwise. It is set even when the read fails later with a
    ///     <see cref="JsonException"/>, because it is written as the tokens are read.
    /// </param>
    /// <returns>The value.</returns>
    /// <exception cref="JsonException">Thrown when the reader finds the JSON invalid or cut short.</exception>
    internal static JsonNodeTree Read(ref Utf8JsonReader reader, ReadOnlySpan<byte> innerName, ref bool hasUndecodableString)
    {
        var root = Create(ref reader, ref hasUndecodableString);
        if (!IsContainer(root.Token))
        {
            return root;
        }

        // Read the tokens of the containers, keeping the open containers and the name of the pending property
        var open = new Stack<JsonNodeTree>();
        open.Push(root);
        byte[]? pendingName = null;
        var pendingIsInner = false;
        while (open.Count > 0)
        {
            if (!reader.Read())
            {
                throw new JsonException("The JSON value is cut short.");
            }

            var token = reader.TokenType;
            if (token is JsonTokenType.EndObject or JsonTokenType.EndArray)
            {
                open.Pop();
                continue;
            }

            if (token == JsonTokenType.PropertyName)
            {
                pendingName = reader.ValueSpan.ToArray();
                pendingIsInner = NameEquals(ref reader, innerName, ref hasUndecodableString);
                continue;
            }

            // A value: attach it to the open container, and open it in turn when it is a container
            var value = Create(ref reader, ref hasUndecodableString);
            var parent = open.Peek();
            if (parent.Token == JsonTokenType.StartObject)
            {
                parent.Properties.Add(new JsonNodeProperty(pendingName!, pendingIsInner, value));
            }
            else
            {
                parent.Items.Add(value);
            }

            if (IsContainer(value.Token))
            {
                open.Push(value);
            }
        }

        return root;
    }

    /// <summary>
    ///     Compares two values token by token: the same tokens, the same raw bytes of every name and scalar, and the
    ///     same order of properties and elements.
    /// </summary>
    /// <param name="first">The first value.</param>
    /// <param name="second">The second value.</param>
    /// <returns>True when the values are the same token by token.</returns>
    internal static bool ValueEquals(JsonNodeTree first, JsonNodeTree second)
    {
        var pending = new Stack<(JsonNodeTree First, JsonNodeTree Second)>();
        pending.Push((first, second));
        while (pending.Count > 0)
        {
            var (a, b) = pending.Pop();
            if (a.Token != b.Token ||
                !a.Raw.AsSpan().SequenceEqual(b.Raw) ||
                a.Properties.Count != b.Properties.Count ||
                a.Items.Count != b.Items.Count)
            {
                return false;
            }

            for (var index = 0; index < a.Properties.Count; index++)
            {
                if (!a.Properties[index].Name.AsSpan().SequenceEqual(b.Properties[index].Name))
                {
                    return false;
                }

                pending.Push((a.Properties[index].Value, b.Properties[index].Value));
            }

            for (var index = 0; index < a.Items.Count; index++)
            {
                pending.Push((a.Items[index], b.Items[index]));
            }
        }

        return true;
    }

    /// <summary>
    ///     Compares the property name the reader is on with a name, after unescaping, without failing on a name
    ///     that cannot be unescaped.
    /// </summary>
    /// <remarks>
    ///     A property name that holds an escaped lone surrogate is valid JSON, but
    ///     <see cref="Utf8JsonReader.ValueTextEquals(ReadOnlySpan{byte})"/> throws
    ///     <see cref="InvalidOperationException"/> when it unescapes it. Such a name is recorded in
    ///     <paramref name="hasUndecodableString"/> and is simply not the name compared with. The code under test
    ///     makes the same comparison on every property name of the root and of its top-level nodes, the only names
    ///     whose <see cref="JsonNodeProperty.IsInner"/> an oracle reads, so it fails on such a name there with that
    ///     documented exception and no oracle runs.
    /// </remarks>
    /// <param name="reader">The reader, on a property name.</param>
    /// <param name="name">The name to compare with.</param>
    /// <param name="hasUndecodableString">Set to <see langword="true"/> when the property name cannot be decoded.</param>
    /// <returns>True when the unescaped property name equals <paramref name="name"/>.</returns>
    private static bool NameEquals(ref Utf8JsonReader reader, ReadOnlySpan<byte> name, ref bool hasUndecodableString)
    {
        if (!CanDecode(ref reader))
        {
            hasUndecodableString = true;
            return false;
        }

        return reader.ValueTextEquals(name);
    }

    /// <summary>
    ///     Tells whether the string or property name the reader is on can be decoded: an unescaped one always can,
    ///     because the reader has validated its UTF-8, and an escaped one can unless it holds a lone surrogate.
    /// </summary>
    /// <param name="reader">The reader, on a string or property name.</param>
    /// <returns>True when the value can be decoded.</returns>
    private static bool CanDecode(ref Utf8JsonReader reader)
    {
        if (!reader.ValueIsEscaped)
        {
            return true;
        }

        try
        {
            reader.GetString();
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    ///     Creates the node of the value token the reader is on.
    /// </summary>
    /// <param name="reader">The reader, on a value token.</param>
    /// <param name="hasUndecodableString">Set to <see langword="true"/> when the value is a string that cannot be decoded.</param>
    /// <returns>The node, without children.</returns>
    private static JsonNodeTree Create(ref Utf8JsonReader reader, ref bool hasUndecodableString)
    {
        if (reader.TokenType == JsonTokenType.String && !CanDecode(ref reader))
        {
            hasUndecodableString = true;
        }

        return new(reader.TokenType, IsContainer(reader.TokenType) ? [] : reader.ValueSpan.ToArray());
    }

    /// <summary>
    ///     Tells whether a token starts a container.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>True for the start of an object or an array.</returns>
    private static bool IsContainer(JsonTokenType token) =>
        token is JsonTokenType.StartObject or JsonTokenType.StartArray;
}

/// <summary>
///     One property of a <see cref="JsonNodeTree"/> object.
/// </summary>
/// <param name="Name">The raw bytes of the property name, between the quotes.</param>
/// <param name="IsInner">Whether the name, unescaped, is the name of the property that holds child nodes.</param>
/// <param name="Value">The value of the property.</param>
internal readonly record struct JsonNodeProperty(byte[] Name, bool IsInner, JsonNodeTree Value);
