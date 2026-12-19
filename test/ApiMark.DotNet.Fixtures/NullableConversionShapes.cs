namespace ApiMark.DotNet.Fixtures;

/// <summary>
///     A type whose conversion operators return nullable reference types, so the operator headings, anchors,
///     and cref labels must keep the <c>?</c> that the signature shows.
/// </summary>
public sealed class NullableConversionShapes
{
    /// <summary>Converts the shape to its optional label.</summary>
    /// <param name="shape">The shape to convert.</param>
    /// <returns>The label, or <see langword="null"/> when the shape is <see langword="null"/>.</returns>
    public static implicit operator string?(NullableConversionShapes? shape) => shape?.GetType().Name;

    /// <summary>Converts the shape to a list of optional names.</summary>
    /// <param name="shape">The shape to convert.</param>
    /// <returns>A list with one optional name.</returns>
    public static explicit operator List<string?>(NullableConversionShapes shape) => [shape.GetType().Name];
}
