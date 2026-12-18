// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using System.Diagnostics.CodeAnalysis;

namespace ApiMark.DotNet.Fixtures;

// The compiler marks every instance constructor of a type with required members (and of types
// deriving from one) with [Obsolete("Constructors of types with required members are not
// supported in this version of your compiler.", true)] and [CompilerFeatureRequired("RequiredMembers")].
// When the source declares its own [Obsolete], the compiler keeps the user attribute and adds only
// the feature marker. [SetsRequiredMembers] constructors carry neither marker.

/// <summary>Export settings with required members and an implicit constructor.</summary>
public sealed class RequiredExportOptions
{
    /// <summary>Gets the target path.</summary>
    public required string Path { get; init; }

    /// <summary>The number of retries.</summary>
    public required int Retries;
}

/// <summary>A class with required members and explicit constructors.</summary>
public class RequiredConstructorsClass
{
    /// <summary>Initializes a new instance; the caller sets <see cref="Name"/>.</summary>
    public RequiredConstructorsClass()
    {
    }

    /// <summary>Initializes a new instance that sets every required member.</summary>
    /// <param name="name">The name.</param>
    [SetsRequiredMembers]
    public RequiredConstructorsClass(string name)
    {
        Name = name;
    }

    /// <summary>Initializes a new instance from a numeric identifier.</summary>
    /// <param name="id">The identifier.</param>
    [Obsolete("Use the name constructor.")]
    public RequiredConstructorsClass(int id)
    {
        Name = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Gets or sets the name.</summary>
    public required string Name { get; set; }
}

/// <summary>A class that inherits required members from its base class.</summary>
public class RequiredDerivedClass : RequiredConstructorsClass
{
    /// <summary>Initializes a new instance; the caller sets the inherited required members.</summary>
    public RequiredDerivedClass()
    {
    }
}

/// <summary>A positional record with an additional required member.</summary>
/// <param name="Id">The identifier.</param>
public sealed record RequiredRecord(int Id)
{
    /// <summary>Gets the label.</summary>
    public required string Label { get; init; }
}
