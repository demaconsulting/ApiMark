// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

#pragma warning disable CS0067 // Fixture-only events are never raised.

#if NET7_0_OR_GREATER
using System.Numerics;
#endif

namespace ApiMark.DotNet.Fixtures;

// Explicit interface implementations whose XML documentation IDs the compiler derives from the
// metadata name ("Ns.IFoo<System.Int32>.M" becomes "Ns#IFoo{System#Int32}#M"): nested generic
// interfaces, by-reference, array, pointer, and generic-method parameters, interface arguments written as
// nullable value types, native integers, jagged arrays, and tuples, a generic implementing type
// (whose name keeps the type-parameter name), explicit operators, and an explicit conversion.

/// <summary>A generic type hosting a generic nested type with a nested generic interface.</summary>
/// <typeparam name="T">The host type parameter.</typeparam>
public class NestedInterfaceHost<T>
{
    /// <summary>A generic type nested in a generic type.</summary>
    /// <typeparam name="U">The inner type parameter.</typeparam>
    public class Inner<U>
    {
        /// <summary>A generic interface nested in two generic types.</summary>
        /// <typeparam name="W">The result type.</typeparam>
        public interface INested<W>
        {
            /// <summary>Combines a host value and an inner value.</summary>
            /// <param name="first">The host value.</param>
            /// <param name="second">The inner value.</param>
            /// <returns>The combined result.</returns>
            W Combine(T first, U second);

            /// <summary>Gets the current result.</summary>
            W Value { get; }

            /// <summary>Gets a result by index.</summary>
            /// <param name="index">The index.</param>
            W this[int index] { get; }

            /// <summary>Raised when the result changes.</summary>
            event EventHandler Changed;
        }
    }
}

/// <summary>Explicitly implements an interface nested in two generic types.</summary>
public class ExplicitNestedImpl : NestedInterfaceHost<string>.Inner<int>.INested<long>
{
    /// <summary>Combines a name and a count into a total.</summary>
    /// <param name="first">The name.</param>
    /// <param name="second">The count.</param>
    /// <returns>The total.</returns>
    long NestedInterfaceHost<string>.Inner<int>.INested<long>.Combine(string first, int second) => first.Length + second;

    /// <summary>Gets the current total.</summary>
    long NestedInterfaceHost<string>.Inner<int>.INested<long>.Value => 0;

    /// <summary>Gets the total at an index.</summary>
    /// <param name="index">The index.</param>
    long NestedInterfaceHost<string>.Inner<int>.INested<long>.this[int index] => index;

    /// <summary>Raised when the total changes.</summary>
    event EventHandler NestedInterfaceHost<string>.Inner<int>.INested<long>.Changed { add { } remove { } }

    /// <summary>Uses a constructed nested generic type.</summary>
    /// <param name="inner">The nested value.</param>
    /// <returns>The same value.</returns>
    public NestedInterfaceHost<string>.Inner<int> Use(NestedInterfaceHost<string>.Inner<int> inner) => inner;

    /// <summary>Picks a constructed nested generic type whose enclosing type argument is nullable.</summary>
    /// <param name="inner">The nested value.</param>
    /// <returns>The same value.</returns>
    public NestedInterfaceHost<string?>.Inner<string> Pick(NestedInterfaceHost<string?>.Inner<string> inner) => inner;
}

/// <summary>A generic interface with by-reference, array, and generic-method parameters.</summary>
/// <typeparam name="T">The element type.</typeparam>
public interface IShapeSource<T>
{
    /// <summary>Fills values.</summary>
    /// <param name="target">The value to update.</param>
    /// <param name="result">The value produced.</param>
    /// <param name="source">The value read.</param>
    /// <param name="items">The items.</param>
    /// <param name="grid">The grid.</param>
    void Fill(ref T target, out T result, in T source, T[] items, T[,] grid);

    /// <summary>Maps a value.</summary>
    /// <typeparam name="V">The value type.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="values">The values.</param>
    /// <returns>The mapped value.</returns>
    V Map<V>(V value, List<V> values);
}

/// <summary>Explicitly implements a closed generic interface with by-reference, array, and generic-method parameters.</summary>
public class ExplicitShapeImpl : IShapeSource<int>
{
    /// <summary>Fills integers.</summary>
    /// <param name="target">The integer to update.</param>
    /// <param name="result">The integer produced.</param>
    /// <param name="source">The integer read.</param>
    /// <param name="items">The integers.</param>
    /// <param name="grid">The integer grid.</param>
    void IShapeSource<int>.Fill(ref int target, out int result, in int source, int[] items, int[,] grid) => result = target + source;

    /// <summary>Maps an integer source value.</summary>
    /// <typeparam name="V">The value type.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="values">The values.</param>
    /// <returns>The value.</returns>
    V IShapeSource<int>.Map<V>(V value, List<V> values) => value;
}

/// <summary>Explicitly implements a generic interface over its own type parameter.</summary>
/// <typeparam name="T">The element type.</typeparam>
public class ExplicitGenericHost<T> : IShapeSource<T>
{
    /// <summary>Fills elements.</summary>
    /// <param name="target">The element to update.</param>
    /// <param name="result">The element produced.</param>
    /// <param name="source">The element read.</param>
    /// <param name="items">The elements.</param>
    /// <param name="grid">The element grid.</param>
    void IShapeSource<T>.Fill(ref T target, out T result, in T source, T[] items, T[,] grid) => result = source;

    /// <summary>Maps an element source value.</summary>
    /// <typeparam name="V">The value type.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="values">The values.</param>
    /// <returns>The value.</returns>
    V IShapeSource<T>.Map<V>(V value, List<V> values) => value;
}

/// <summary>A generic interface with a single method.</summary>
/// <typeparam name="T">The value type.</typeparam>
public interface IValueSource<T>
{
    /// <summary>Gets a value.</summary>
    /// <returns>The value.</returns>
    T Get();
}

/// <summary>Explicitly implements a generic interface over type arguments the compiler writes specially.</summary>
public class ExplicitValueImpl : IValueSource<int?>, IValueSource<nint>, IValueSource<int[][,]>, IValueSource<(int A, string B)>
{
    /// <summary>Gets a nullable value.</summary>
    /// <returns>No value.</returns>
    int? IValueSource<int?>.Get() => null;

    /// <summary>Gets a native integer.</summary>
    /// <returns>Zero.</returns>
    nint IValueSource<nint>.Get() => 0;

    /// <summary>Gets a jagged array.</summary>
    /// <returns>An empty array.</returns>
    int[][,] IValueSource<int[][,]>.Get() => [];

    /// <summary>Gets a tuple.</summary>
    /// <returns>A default tuple.</returns>
    (int A, string B) IValueSource<(int A, string B)>.Get() => (0, string.Empty);
}

/// <summary>A generic interface with pointer, pointer-array, and by-reference pointer parameters.</summary>
/// <typeparam name="T">The pointed-at type.</typeparam>
public unsafe interface IPointerSource<T>
    where T : unmanaged
{
    /// <summary>Reads values through pointers.</summary>
    /// <param name="pointer">The pointer to read.</param>
    /// <param name="pointers">The pointers to read.</param>
    /// <param name="cursor">The pointer to advance.</param>
    void Read(T* pointer, T*[] pointers, ref T* cursor);
}

/// <summary>Explicitly implements a closed generic interface with pointer parameters.</summary>
public unsafe class ExplicitPointerImpl : IPointerSource<int>
{
    /// <summary>Reads integers through pointers.</summary>
    /// <param name="pointer">The integer pointer to read.</param>
    /// <param name="pointers">The integer pointers to read.</param>
    /// <param name="cursor">The integer pointer to advance.</param>
    void IPointerSource<int>.Read(int* pointer, int*[] pointers, ref int* cursor) => cursor = pointer;
}

/// <summary>Explicitly implements a pointer interface over its own type parameter.</summary>
/// <typeparam name="T">The pointed-at type.</typeparam>
public unsafe class ExplicitPointerHost<T> : IPointerSource<T>
    where T : unmanaged
{
    /// <summary>Reads elements through pointers.</summary>
    /// <param name="pointer">The element pointer to read.</param>
    /// <param name="pointers">The element pointers to read.</param>
    /// <param name="cursor">The element pointer to advance.</param>
    void IPointerSource<T>.Read(T* pointer, T*[] pointers, ref T* cursor) => cursor = pointer;
}

/// <summary>Implements an interface indexer implicitly and inherits its documentation.</summary>
public class ImplicitIndexerClass : IIndexerSource
{
    /// <inheritdoc/>
    public int this[int index]
    {
        get => index;
        set { }
    }
}

#pragma warning disable IDE1006 // The operator-like method name is intentional.

/// <summary>An interface with an ordinary method that is named like an operator.</summary>
public interface IOperatorNamedMethods
{
    /// <summary>Adds two integers; an ordinary method, not an operator.</summary>
    /// <param name="left">The left value.</param>
    /// <param name="right">The right value.</param>
    /// <returns>The sum.</returns>
    int op_Addition(int left, int right);
}

/// <summary>Explicitly implements an ordinary interface method that is named like an operator.</summary>
public class ExplicitOperatorNamedMethodImpl : IOperatorNamedMethods
{
    /// <summary>Adds two integers.</summary>
    /// <param name="left">The left value.</param>
    /// <param name="right">The right value.</param>
    /// <returns>The sum.</returns>
    int IOperatorNamedMethods.op_Addition(int left, int right) => left + right;
}

#pragma warning restore IDE1006

#if NET7_0_OR_GREATER

/// <summary>An interface with a static abstract conversion operator.</summary>
/// <typeparam name="TSelf">The implementing type.</typeparam>
public interface IConvertibleShape<TSelf>
    where TSelf : IConvertibleShape<TSelf>
{
    /// <summary>Converts an integer.</summary>
    /// <param name="value">The integer.</param>
    static abstract implicit operator TSelf(int value);
}

/// <summary>Explicitly implements a static abstract conversion operator.</summary>
public sealed class ConvertibleShape : IConvertibleShape<ConvertibleShape>
{
    /// <summary>Converts an integer to a shape.</summary>
    /// <param name="value">The integer.</param>
    static implicit IConvertibleShape<ConvertibleShape>.operator ConvertibleShape(int value) => new();
}

/// <summary>A vector that implements generic-math operators, some of them explicitly.</summary>
public readonly struct GenericMathVector :
    IAdditionOperators<GenericMathVector, GenericMathVector, GenericMathVector>,
    IMultiplyOperators<GenericMathVector, GenericMathVector, GenericMathVector>,
    IUnaryNegationOperators<GenericMathVector, GenericMathVector>,
    IEqualityOperators<GenericMathVector, GenericMathVector, bool>
{
    /// <summary>Initializes a new instance with the specified value.</summary>
    /// <param name="value">The wrapped value.</param>
    public GenericMathVector(int value)
    {
        Value = value;
    }

    /// <summary>Gets the wrapped value.</summary>
    public int Value { get; }

    /// <summary>Adds two vectors.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>The sum.</returns>
    public static GenericMathVector operator +(GenericMathVector left, GenericMathVector right) =>
        new(unchecked(left.Value + right.Value));

    /// <summary>Adds two vectors with overflow checking.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>The sum.</returns>
    static GenericMathVector IAdditionOperators<GenericMathVector, GenericMathVector, GenericMathVector>.operator checked +(GenericMathVector left, GenericMathVector right) =>
        new(checked(left.Value + right.Value));

    /// <summary>Multiplies two vectors.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>The product.</returns>
    public static GenericMathVector operator *(GenericMathVector left, GenericMathVector right) =>
        new(unchecked(left.Value * right.Value));

    /// <summary>Multiplies two vectors with overflow checking.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>The product.</returns>
    static GenericMathVector IMultiplyOperators<GenericMathVector, GenericMathVector, GenericMathVector>.operator checked *(GenericMathVector left, GenericMathVector right) =>
        new(checked(left.Value * right.Value));

    /// <summary>Negates a vector.</summary>
    /// <param name="value">The operand.</param>
    /// <returns>The negation.</returns>
    static GenericMathVector IUnaryNegationOperators<GenericMathVector, GenericMathVector>.operator -(GenericMathVector value) =>
        new(-value.Value);

    /// <summary>Compares two vectors for equality.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true"/> when the values are equal.</returns>
    static bool IEqualityOperators<GenericMathVector, GenericMathVector, bool>.operator ==(GenericMathVector left, GenericMathVector right) =>
        left.Value == right.Value;

    /// <summary>Compares two vectors for inequality.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true"/> when the values differ.</returns>
    static bool IEqualityOperators<GenericMathVector, GenericMathVector, bool>.operator !=(GenericMathVector left, GenericMathVector right) =>
        left.Value != right.Value;
}

#endif
