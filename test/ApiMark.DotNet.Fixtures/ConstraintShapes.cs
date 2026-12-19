namespace ApiMark.DotNet.Fixtures.Modifiers;

/// <summary>Methods exercising every recoverable generic constraint shape.</summary>
public class ConstraintShapes
{
    /// <summary>A notnull constraint.</summary>
    /// <typeparam name="T">The type.</typeparam>
    /// <param name="value">The value.</param>
    public void NotNullOnly<T>(T value)
        where T : notnull
    {
    }

    /// <summary>An unmanaged constraint.</summary>
    /// <typeparam name="T">The type.</typeparam>
    /// <param name="value">The value.</param>
    public void UnmanagedOnly<T>(T value)
        where T : unmanaged
    {
    }

    /// <summary>A struct constraint.</summary>
    /// <typeparam name="T">The type.</typeparam>
    /// <param name="value">The value.</param>
    public void StructOnly<T>(T value)
        where T : struct
    {
    }

    /// <summary>A class constraint.</summary>
    /// <typeparam name="T">The type.</typeparam>
    /// <param name="value">The value.</param>
    public void ClassOnly<T>(T value)
        where T : class
    {
    }

    /// <summary>A nullable class constraint.</summary>
    /// <typeparam name="T">The type.</typeparam>
    /// <param name="value">The value.</param>
    public void NullableClassOnly<T>(T value)
        where T : class?
    {
    }

    /// <summary>A class plus new() constraint.</summary>
    /// <typeparam name="T">The type.</typeparam>
    public void ClassAndNew<T>()
        where T : class, new()
    {
    }

    /// <summary>A notnull plus new() constraint.</summary>
    /// <typeparam name="T">The type.</typeparam>
    public void NotNullAndNew<T>()
        where T : notnull, new()
    {
    }

    /// <summary>Independent constraints on two parameters.</summary>
    /// <typeparam name="TKey">The key.</typeparam>
    /// <typeparam name="TValue">The value.</typeparam>
    public void TwoParameters<TKey, TValue>()
        where TKey : notnull
        where TValue : struct
    {
    }

    /// <summary>A class plus interface constraint.</summary>
    /// <typeparam name="T">The type.</typeparam>
    public void ClassAndInterface<T>()
        where T : class, IDisposable
    {
    }

    /// <summary>A nullable interface constraint.</summary>
    /// <typeparam name="T">The type.</typeparam>
    public void NullableInterface<T>()
        where T : IDisposable?
    {
    }

    /// <summary>An unconstrained parameter, which must produce no where clause.</summary>
    /// <typeparam name="T">The type.</typeparam>
    /// <param name="value">The value.</param>
    public void Unconstrained<T>(T value)
    {
    }

#if NET9_0_OR_GREATER
    /// <summary>The allows ref struct anti-constraint alone (C# 13).</summary>
    /// <typeparam name="T">The type, which may be a ref struct.</typeparam>
    /// <param name="value">The value.</param>
    public void AllowsRefStructOnly<T>(T value)
        where T : allows ref struct
    {
    }

    /// <summary>An interface constraint followed by the allows ref struct anti-constraint.</summary>
    /// <typeparam name="T">The type, which may be a ref struct.</typeparam>
    public void InterfaceAndAllowsRefStruct<T>()
        where T : IDisposable, allows ref struct
    {
    }

    /// <summary>A class, new(), and allows ref struct on separate parameters, in C# order.</summary>
    /// <typeparam name="TKey">The key.</typeparam>
    /// <typeparam name="TValue">The value, which may be a ref struct.</typeparam>
    public void NewAndAllowsRefStruct<TKey, TValue>()
        where TKey : class, new()
        where TValue : notnull, allows ref struct
    {
    }
#endif
}

#if NET9_0_OR_GREATER
/// <summary>A generic type whose type parameter allows ref struct type arguments.</summary>
/// <typeparam name="T">The type, which may be a ref struct.</typeparam>
public class AllowsRefStructBox<T>
    where T : allows ref struct
{
    /// <summary>Returns whether a value is given.</summary>
    /// <param name="value">The value.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    public bool Accept(T value) => true;
}
#endif
