namespace ApiMark.DotNet.Fixtures;

#pragma warning disable CS0612, CS0618 // Obsolete attribute is intentional for testing obsolete member filtering
/// <summary>An obsolete class for testing obsolete member filtering.</summary>
[Obsolete("This class is obsolete.")]
public class ObsoleteClass
{
    /// <summary>An old method that should no longer be used.</summary>
    public void OldMethod()
    {
        // Intentionally empty for testing purposes
    }
}

/// <summary>A current class derived from an obsolete class, which has no page unless obsolete APIs are included.</summary>
public class ObsoleteClassDerived : ObsoleteClass
{
}

/// <summary>An obsolete generic class, which has no page unless obsolete APIs are included.</summary>
/// <typeparam name="T">The element type.</typeparam>
[Obsolete("This generic class is obsolete.")]
public class ObsoleteGenericClass<T>
{
    /// <summary>Gets the element.</summary>
    public T? Value { get; }
}

/// <summary>A current class whose members name obsolete types, which a member table must not link to a missing page.</summary>
public class ObsoleteTypeConsumer
{
    /// <summary>Returns an instance of the obsolete class, or none.</summary>
    /// <returns>Always <see langword="null"/>.</returns>
    public ObsoleteClass? GetObsolete() => null;

    /// <summary>Returns an instance of the obsolete generic class.</summary>
    /// <returns>A new instance.</returns>
    public ObsoleteGenericClass<SampleClass> GetObsoleteGeneric() => new();

    /// <summary>Returns a current class, which keeps its link.</summary>
    /// <returns>A new instance.</returns>
    public SampleClass GetSample() => new();
}
#pragma warning restore CS0612, CS0618
