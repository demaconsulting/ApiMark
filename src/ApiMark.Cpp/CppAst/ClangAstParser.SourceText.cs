using System.Text.Json;

namespace ApiMark.Cpp.CppAst;

/// <summary>
///     Readers that recover parts of a declaration as written in the header from the source ranges clang reports,
///     where the JSON AST holds only a normalized or computed form: enumerator initializers and the fixed underlying
///     type of an enumeration.
/// </summary>
/// <remarks>
///     clang reports a node's <c>range</c> and <c>loc</c> as byte offsets into the file as stored (see
///     <see cref="TryGetEndpoint"/>), the same in clang 18 and 22, while the values it computes differ between
///     versions (an enumerator initializer is a <c>ConstantExpr</c> with the computed <c>value</c> in clang 22, and an
///     <c>ImplicitCastExpr</c> without one in clang 18 for some initializers). Reading the text through the range
///     therefore gives the same spelling with every clang version, and the AST value is only the fallback when the
///     header cannot be read or the text comes from a macro. Like the rest of the parser, not thread-safe.
/// </remarks>
internal sealed partial class ClangAstParser
{
    /// <summary>
    ///     Reads the initializer of an enumerator as written in the header, on one line (<c>0x10</c> for
    ///     <c>On = 0x10</c>, <c>1u &lt;&lt; 0</c> for <c>F1 = 1u &lt;&lt; 0</c>).
    /// </summary>
    /// <remarks>
    ///     The initializer is the expression child of the <c>EnumConstantDecl</c> (any child that is not the doc
    ///     comment or an attribute), whatever its kind: the range covers the expression exactly in clang 18 and 22,
    ///     so the text is read with <see cref="ReadDefaultArgumentText"/>, which also checks that a lone <c>=</c>
    ///     precedes it. When the text cannot be read, the value clang computed (<c>ConstantExpr.value</c>) or a simple
    ///     literal of the expression is shown; when none is available, or the text is longer than 64 characters,
    ///     <c>/* ... */</c> stands for it so readers still see that the enumerator has an explicit value.
    /// </remarks>
    /// <param name="enumerator">The <c>EnumConstantDecl</c> JSON node.</param>
    /// <returns>The initializer, or <see langword="null"/> when the enumerator has none.</returns>
    private string? ReadEnumeratorInitializer(JsonElement enumerator)
    {
        if (!enumerator.TryGetProperty(InnerProperty, out var inner) || inner.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        // The initializer is the one child that is neither the doc comment nor an attribute
        var expression = inner.EnumerateArray().FirstOrDefault(IsInitializerExpression);
        if (expression.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        // Prefer the text as written; fall back to the computed value, then to a literal of the expression
        var text = ReadDefaultArgumentText(expression) ??
            ReadConstantExpressionValue(expression) ??
            ExtractDefaultValue(expression) ??
            ElidedDefaultArgument;
        return text.Length > MaxDefaultArgumentLength ? ElidedDefaultArgument : text;
    }

    /// <summary>
    ///     Returns whether a child node of a declaration is its initializer expression rather than its doc comment or
    ///     an attribute (<c>[[deprecated]]</c> on an enumerator).
    /// </summary>
    /// <param name="child">The child JSON node.</param>
    /// <returns><see langword="true"/> when the child is an expression.</returns>
    private static bool IsInitializerExpression(JsonElement child)
    {
        var kind = GetKind(child);
        return kind.Length > 0 &&
            kind != FullCommentKind &&
            !kind.EndsWith("Attr", StringComparison.Ordinal);
    }

    /// <summary>
    ///     Returns the value clang computed for a constant expression (the <c>value</c> of a <c>ConstantExpr</c>),
    ///     used when its text cannot be read from the header.
    /// </summary>
    /// <param name="expression">The expression JSON node.</param>
    /// <returns>The computed value, or <see langword="null"/> when the node is not a <c>ConstantExpr</c> with a value.</returns>
    private static string? ReadConstantExpressionValue(JsonElement expression) =>
        GetKind(expression) == "ConstantExpr" &&
        expression.TryGetProperty(ValueProperty, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>
    ///     Reads the fixed underlying type of an enumeration as written in the header (<c>unsigned</c> for
    ///     <c>enum Flags : unsigned</c>), else as clang reports it (<c>unsigned int</c>).
    /// </summary>
    /// <remarks>
    ///     clang reports the fixed underlying type in <c>fixedUnderlyingType.qualType</c>, keeping an alias as
    ///     written (<c>std::uint8_t</c>) but spelling a builtin type in full (<c>unsigned int</c> for
    ///     <c>unsigned</c>), and reports <c>int</c> for every scoped enumeration, whose underlying type is fixed even
    ///     when none is written. So the header decides when it can be read: the text between the <c>:</c> after the
    ///     enumeration name and the <c>{</c> or <c>;</c> that follows is the type, and no <c>:</c> after the name means
    ///     none is written. The name must be spelled in this header (not by a macro), only whitespace may separate it
    ///     from the <c>:</c>, and the type text must hold no comment or preprocessor line. Otherwise the reported type is
    ///     used.
    /// </remarks>
    /// <param name="node">The <c>EnumDecl</c> JSON node.</param>
    /// <returns>The underlying type, or <see langword="null"/> when the enumeration declares none.</returns>
    private string? ReadEnumUnderlyingType(JsonElement node)
    {
        if (!node.TryGetProperty("fixedUnderlyingType", out var fixedType) ||
            fixedType.ValueKind != JsonValueKind.Object ||
            !fixedType.TryGetProperty("qualType", out var qualType) ||
            qualType.GetString() is not { Length: > 0 } reported)
        {
            return null;
        }

        var (readable, written) = ReadEnumBaseText(node);
        return readable ? written : reported;
    }

    /// <summary>
    ///     Reads the enum-base (the type after <c>:</c>) of an enumeration from the header, on one line.
    /// </summary>
    /// <param name="node">The <c>EnumDecl</c> JSON node, whose <c>loc</c> is the enumeration name.</param>
    /// <returns>
    ///     Whether the header could be read after the name, and the type as written, or <see langword="null"/> when no
    ///     <c>:</c> follows the name (no type is written).
    /// </returns>
    private (bool Readable, string? Text) ReadEnumBaseText(JsonElement node)
    {
        if (!node.TryGetProperty("loc", out var loc) ||
            !TryGetEndpoint(loc, out var nameOffset, out var nameLength, out var nameFromMacro) ||
            nameFromMacro ||
            ReadSourceBytes(_currentFile) is not { } source)
        {
            return (false, null);
        }

        // Only whitespace may separate the name from a lone ':' (not the start of '::'); a '{' or ';' there means
        // no type is written
        var colon = SkipWhitespace(source, nameOffset + nameLength);
        if (colon < source.Length && source[colon] is (byte)'{' or (byte)';')
        {
            return (true, null);
        }

        if (colon >= source.Length - 1 || source[colon] != (byte)':' || source[colon + 1] == (byte)':')
        {
            return (false, null);
        }

        // The type runs to the '{' of the body or the ';' of an opaque declaration
        var start = colon + 1;
        var end = source.AsSpan(start).IndexOfAny((byte)'{', (byte)';');
        var text = end < 0 ? null : SliceSource(source, start, start + end);
        return string.IsNullOrWhiteSpace(text) || text.Contains('/', StringComparison.Ordinal) || text.Contains('#', StringComparison.Ordinal)
            ? (false, null)
            : (true, WhitespaceRunRegex().Replace(text.Trim(), " "));
    }

    /// <summary>Returns the offset of the first byte at or after <paramref name="start"/> that is not whitespace.</summary>
    /// <param name="source">The header bytes.</param>
    /// <param name="start">The offset to start from.</param>
    /// <returns>The offset of the first non-whitespace byte, or the length of <paramref name="source"/> when there is none.</returns>
    private static int SkipWhitespace(byte[] source, int start)
    {
        var index = Math.Max(start, 0);
        while (index < source.Length && source[index] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or (byte)'\f' or (byte)'\v')
        {
            index++;
        }

        return index;
    }
}
