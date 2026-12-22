using System.Text.Json;

namespace ApiMark.Fuzz.Targets;

/// <summary>
///     One JSON value read token by token, keeping the raw bytes of every property name and scalar.
/// </summary>
/// <remarks>
///     The oracles compare an input with what the code under test wrote from it. That code copies tokens with their
///     original bytes, escapes included, so the oracles compare raw bytes and never compare decoded strings. The
///     decoded text of every string and property name is kept as well, but only to classify a value as the code under
///     test classifies it (a property named <c>inner</c> or <c>kind</c>, a kind name): the code under test compares
///     names and kinds after unescaping. A string that holds an escaped lone surrogate, which is valid JSON, cannot be
///     decoded; it has no text instead of failing the read, which would report a false defect. The tree is built and
///     compared without recursion, so a value nested as deep as the reader allows cannot exhaust the stack.
/// </remarks>
internal sealed class JsonNodeTree
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="JsonNodeTree"/> class.
    /// </summary>
    /// <param name="token">The token that starts the value.</param>
    /// <param name="raw">The raw bytes of a scalar (between the quotes for a string); empty for a container.</param>
    /// <param name="text">The decoded text of a string; null for any other value and for a string that cannot be decoded.</param>
    private JsonNodeTree(JsonTokenType token, byte[] raw, string? text)
    {
        Token = token;
        Raw = raw;
        Text = text;
    }

    /// <summary>
    ///     Gets the token that starts the value: <see cref="JsonTokenType.StartObject"/>,
    ///     <see cref="JsonTokenType.StartArray"/>, or the scalar token.
    /// </summary>
    internal JsonTokenType Token { get; }

    /// <summary>Gets the raw bytes of a scalar (between the quotes for a string); empty for a container.</summary>
    internal byte[] Raw { get; }

    /// <summary>
    ///     Gets the decoded text of a string, for classification only; null for any other value and for a string that
    ///     cannot be decoded (an escaped lone surrogate).
    /// </summary>
    internal string? Text { get; }

    /// <summary>Gets the properties of an object, in document order; empty for any other value.</summary>
    internal List<JsonNodeProperty> Properties { get; } = [];

    /// <summary>Gets the elements of an array, in document order; empty for any other value.</summary>
    internal List<JsonNodeTree> Items { get; } = [];

    /// <summary>
    ///     Reads one value from a reader positioned on its first token.
    /// </summary>
    /// <param name="reader">The reader, on the first token of the value; left on its last token.</param>
    /// <param name="decodeFailures">
    ///     Receives the message of the <see cref="InvalidOperationException"/> that <see cref="Utf8JsonReader"/> throws
    ///     for each string or property name that cannot be decoded (an escaped lone surrogate). The messages are added
    ///     as the tokens are read, so they are kept even when the read fails later with a <see cref="JsonException"/>.
    /// </param>
    /// <returns>The value.</returns>
    /// <exception cref="JsonException">Thrown when the reader finds the JSON invalid or cut short.</exception>
    internal static JsonNodeTree Read(ref Utf8JsonReader reader, ISet<string> decodeFailures)
    {
        var root = Create(ref reader, decodeFailures);
        if (!IsContainer(root.Token))
        {
            return root;
        }

        // Read the tokens of the containers, keeping the open containers and the name of the pending property
        var open = new Stack<JsonNodeTree>();
        open.Push(root);
        byte[]? pendingName = null;
        string? pendingText = null;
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
                pendingText = Decode(ref reader, decodeFailures);
                continue;
            }

            // A value: attach it to the open container, and open it in turn when it is a container
            var value = Create(ref reader, decodeFailures);
            var parent = open.Peek();
            if (parent.Token == JsonTokenType.StartObject)
            {
                parent.Properties.Add(new JsonNodeProperty(pendingName!, pendingText, value));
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
    ///     Decodes the string or property name the reader is on, without failing on one that cannot be decoded.
    /// </summary>
    /// <remarks>
    ///     A string or property name that holds an escaped lone surrogate is valid JSON, but
    ///     <see cref="Utf8JsonReader.GetString"/> throws <see cref="InvalidOperationException"/> when it unescapes it.
    ///     The message of that exception is added to <paramref name="decodeFailures"/>, and the value has no text. The
    ///     code under test decodes every property name of the root and of its namespace-scope nodes, and every
    ///     <c>id</c>, <c>kind</c>, and <c>name</c> it reads, so it fails there with that documented exception, which
    ///     has the same message because the same unescaping code of the same runtime throws it, and no oracle runs;
    ///     a value it does not read has no text here and is simply not classified.
    /// </remarks>
    /// <param name="reader">The reader, on a string or property name.</param>
    /// <param name="decodeFailures">Receives the message of the exception when the value cannot be decoded.</param>
    /// <returns>The decoded text, or null when the value cannot be decoded.</returns>
    private static string? Decode(ref Utf8JsonReader reader, ISet<string> decodeFailures)
    {
        try
        {
            return reader.GetString();
        }
        catch (InvalidOperationException ex)
        {
            decodeFailures.Add(ex.Message);
            return null;
        }
    }

    /// <summary>
    ///     Creates the node of the value token the reader is on.
    /// </summary>
    /// <param name="reader">The reader, on a value token.</param>
    /// <param name="decodeFailures">Receives the message of the exception when the value is a string that cannot be decoded.</param>
    /// <returns>The node, without children.</returns>
    private static JsonNodeTree Create(ref Utf8JsonReader reader, ISet<string> decodeFailures)
    {
        var token = reader.TokenType;
        var text = token == JsonTokenType.String ? Decode(ref reader, decodeFailures) : null;
        return new(token, IsContainer(token) ? [] : reader.ValueSpan.ToArray(), text);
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
/// <param name="Text">
///     The decoded property name, for classification only; null when it cannot be decoded (an escaped lone
///     surrogate).
/// </param>
/// <param name="Value">The value of the property.</param>
internal readonly record struct JsonNodeProperty(byte[] Name, string? Text, JsonNodeTree Value)
{
    /// <summary>
    ///     Gets a value indicating whether the decoded name is <c>inner</c>, the property that holds the child nodes
    ///     of a clang node, compared after unescaping as the code under test compares it.
    /// </summary>
    internal bool IsInner => Text == "inner";
}
