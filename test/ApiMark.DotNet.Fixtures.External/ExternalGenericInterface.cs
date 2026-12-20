namespace ApiMark.DotNet.Fixtures.External;

/// <summary>
///     A generic interface in the external ("NuGet-like") assembly, implemented through a constructed
///     type (<c>IExternalGenericInterface&lt;int&gt;</c>) to verify that a bare <c>&lt;inheritdoc/&gt;</c>
///     on an implicit implementation resolves to the open interface member.
/// </summary>
/// <typeparam name="T">The value type.</typeparam>
public interface IExternalGenericInterface<T>
{
    /// <summary>Transforms a value of the external generic interface.</summary>
    /// <param name="value">The value to transform.</param>
    /// <returns>The transformed value.</returns>
    T Transform(T value);
}
