// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

namespace ApiMark.DotNet.Fixtures;

// Members that return by reference: ref and ref readonly properties and methods, an overload group
// whose overloads differ in their ref kind, and two members whose names differ only in case, so
// they share one combined page. Each one's Type or Returns cell must keep its ref keyword.

#pragma warning disable IDE1006 // The lower-case method name is needed for the case collision.

/// <summary>A holder whose members return references to its value.</summary>
public class RefReturnShapes
{
    /// <summary>The stored value.</summary>
    private int _value;

    /// <summary>Gets a writable reference to the value.</summary>
    public ref int Value => ref _value;

    /// <summary>Gets a read-only reference to the value.</summary>
    public ref readonly int ReadOnlyValue => ref _value;

    /// <summary>Gets a writable reference to the value, named like the method <see cref="slot"/>.</summary>
    public ref int Slot => ref _value;

    /// <summary>Returns a writable reference to the value.</summary>
    /// <returns>The reference.</returns>
    public ref int GetValueRef() => ref _value;

    /// <summary>Returns a read-only reference to the value.</summary>
    /// <returns>The reference.</returns>
    public ref readonly int GetReadOnlyRef() => ref _value;

    /// <summary>Picks a writable reference.</summary>
    /// <returns>The reference.</returns>
    public ref int Pick() => ref _value;

    /// <summary>Picks a read-only reference.</summary>
    /// <param name="readOnly">Unused; distinguishes the overload.</param>
    /// <returns>The reference.</returns>
    public ref readonly int Pick(bool readOnly) => ref _value;

    /// <summary>Returns a read-only reference, named like the property <see cref="Slot"/>.</summary>
    /// <returns>The reference.</returns>
    public ref readonly int slot() => ref _value;
}

#pragma warning restore IDE1006
