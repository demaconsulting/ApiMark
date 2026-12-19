namespace ApiMark.DotNet.Fixtures;

/// <summary>Static fixture class for testing the static modifier in generated signatures.</summary>
/// <remarks>
///     Used by <c>DotNetEmitter_BuildTypeSignature_StaticClass_ContainsStaticModifier</c> to verify
///     that <c>BuildTypeSignature</c> emits the <c>static</c> keyword for static classes, and by
///     <c>DotNetEmitter_BuildPropertySignature_StaticProperty_ContainsStaticModifier</c> to verify
///     that <c>BuildPropertySignature</c> emits the <c>static</c> keyword for static properties.
///     Its documented static constructor is used by
///     <c>DotNetEmitter_BuildMemberId_StaticConstructor_MatchesCompilerXmlDocId</c> and
///     <c>DotNetGenerator_BuildMethodIdFromReference_StaticConstructor_MatchesCompilerXmlDocId</c> to
///     verify that each builds the compiler's <c>#cctor</c> member ID.
/// </remarks>
public static class StaticFixtureClass
{
    /// <summary>Initializes the fixture label.</summary>
    static StaticFixtureClass() => Label = "StaticFixtureClass";

    /// <summary>Returns the formatted value as a string.</summary>
    /// <param name="value">The value to format.</param>
    /// <returns>A formatted string representation of the value.</returns>
    public static string Format(int value) => $"StaticFixtureClass({value})";

    /// <summary>Gets the fixture label.</summary>
    public static string Label { get; }
}
