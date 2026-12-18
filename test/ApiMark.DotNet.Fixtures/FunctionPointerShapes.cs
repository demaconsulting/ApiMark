// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

namespace ApiMark.DotNet.Fixtures;

// Function pointer types in every position a signature can hold one: fields, a property, method
// parameters (by value, by reference, as an array, and as a pointer), a by-reference return, a
// conversion operator, and nested inside another function pointer. The parameters and returns of
// the function pointers themselves cover ref, out, in, and ref readonly, nullable annotations in
// generic arguments and arrays, a type of this assembly (linked), and the managed and unmanaged
// calling conventions. Only declarations: nothing is invoked and nothing calls native code.

/// <summary>A type of this assembly that a function pointer takes, so its name is linked.</summary>
public sealed class FunctionPointerHandle
{
}

/// <summary>A class whose members use function pointer types.</summary>
public unsafe class FunctionPointerShapes
{
    /// <summary>A managed callback that takes an integer.</summary>
    public delegate*<int, void> Callback;

    /// <summary>A managed function with every parameter reference kind and a nullable parameter.</summary>
    public delegate*<string?, ref int, out int, in int, string> Full;

    /// <summary>A managed function that returns by reference.</summary>
    public delegate*<ref int> RefReturn;

    /// <summary>A managed function that returns by read-only reference.</summary>
    public delegate*<ref readonly int> RefReadonlyReturn;

    /// <summary>An unmanaged function with the C calling convention that takes a handle.</summary>
    public delegate* unmanaged[Cdecl]<FunctionPointerHandle, int> Cdecl;

    /// <summary>An unmanaged function with the standard calling convention.</summary>
    public delegate* unmanaged[Stdcall]<void> Stdcall;

    /// <summary>An array of managed callbacks.</summary>
    public delegate*<int, void>[] Callbacks = [];

    /// <summary>A managed function that takes another function pointer.</summary>
    public delegate*<delegate*<int, void>, void> Nested;

    /// <summary>A pointer to a managed callback.</summary>
    public delegate*<int, void>* PointerToCallback;

    /// <summary>A managed function with nullable annotations inside a generic argument and an array.</summary>
    public delegate*<List<string?>, string?[]?> Annotated;

#if NET5_0_OR_GREATER
    /// <summary>An unmanaged function with the platform default calling convention.</summary>
    public delegate* unmanaged<void> Bare;

    /// <summary>An unmanaged function with two calling convention modifiers.</summary>
    public delegate* unmanaged[Cdecl, SuppressGCTransition]<int, int> Multi;
#endif

#if NET8_0_OR_GREATER
    /// <summary>A managed function that takes a read-only reference.</summary>
    public delegate*<ref readonly int, void> RefReadonlyParameter;
#endif

    /// <summary>Gets or sets a managed converter whose result is nullable.</summary>
    public delegate*<int, string?> Converter { get; set; }

    /// <summary>Invokes nothing; takes three function pointers.</summary>
    /// <param name="f">A managed callback.</param>
    /// <param name="g">An unmanaged function with the C calling convention.</param>
    /// <param name="h">A managed function with reference parameters.</param>
    public void Invoke(delegate*<int, void> f, delegate* unmanaged[Cdecl]<int, int> g, delegate*<ref int, out string?, in int, void> h)
    {
    }

    /// <summary>Maps nothing; takes a function pointer over the method's type parameter.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="f">A managed function over the element type.</param>
    public void Map<T>(delegate*<T, T[], List<T>, void> f)
    {
    }

    /// <summary>Stores nothing; takes function pointers as an array, by reference, and as a pointer.</summary>
    /// <param name="a">An array of callbacks.</param>
    /// <param name="r">A callback by reference.</param>
    /// <param name="p">A pointer to a callback.</param>
    /// <param name="x">A count.</param>
    public void Store(delegate*<int, void>[] a, ref delegate*<int, void> r, delegate*<int, void>* p, int x)
    {
    }

    /// <summary>Gets the callback.</summary>
    /// <returns>The callback.</returns>
    public delegate*<int, void> Get() => Callback;

    /// <summary>Gets a reference to the callback.</summary>
    /// <returns>A reference to the callback field.</returns>
    public ref delegate*<int, void> GetCallbackRef() => ref Callback;

    /// <summary>Combines a value with a callback.</summary>
    /// <param name="left">The value.</param>
    /// <param name="right">The callback.</param>
    /// <returns>The value.</returns>
    public static FunctionPointerShapes operator +(FunctionPointerShapes left, delegate*<int, void> right) => left;

    /// <summary>Converts a value to its callback.</summary>
    /// <param name="value">The value.</param>
    public static explicit operator delegate*<int, void>(FunctionPointerShapes value) => value.Callback;
}
