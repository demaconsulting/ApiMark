// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

namespace ApiMark.DotNet.Fixtures;

// Base classes and base interfaces whose type arguments carry nullable annotations, named by
// types that inherit their members: the "Inherited from" headings must show the annotations as
// declared. The compiler writes a base class's flags on the type that names it (for the base of
// the base, on the intermediate type) and a base interface's flags on the interface entry of the
// interface that names it.

#nullable enable

/// <summary>A generic base class with a member that derived types inherit.</summary>
/// <typeparam name="T">The value type.</typeparam>
public class NullableInheritedBase<T>
{
    /// <summary>Resets the instance.</summary>
    public void Reset()
    {
    }
}

/// <summary>A class that derives from the base with a nullable type argument.</summary>
public class NullableInheritedMiddle : NullableInheritedBase<string?>
{
    /// <summary>Runs the middle step.</summary>
    public void RunMiddle()
    {
    }
}

/// <summary>A class two levels below the annotated base, which it names only through its own base.</summary>
public class NullableInheritedLeaf : NullableInheritedMiddle
{
}

/// <summary>A generic interface with a member that derived interfaces inherit.</summary>
/// <typeparam name="T">The value type.</typeparam>
public interface INullableSource<T>
{
    /// <summary>Reads a value.</summary>
    /// <returns>The value.</returns>
    T Read();
}

/// <summary>An interface that extends the source interface with a nullable type argument.</summary>
public interface INullableNameSource : INullableSource<string?>
{
}

#nullable restore
