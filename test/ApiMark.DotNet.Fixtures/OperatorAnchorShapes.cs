// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

namespace ApiMark.DotNet.Fixtures;

// Operators whose headings differ only in their symbol (and so would share a heading slug), unary
// and binary forms of the same symbol, and two operators whose parameter types differ only in
// punctuation (int and int[]), whose anchors must still differ.

/// <summary>A struct with operators that share their operand types.</summary>
/// <remarks>
///     Adds with <see cref="operator +(SameOperandOperatorsStruct, SameOperandOperatorsStruct)"/> and
///     multiplies with <see cref="operator *(SameOperandOperatorsStruct, SameOperandOperatorsStruct)"/>;
///     offsets with <see cref="operator +(SameOperandOperatorsStruct, int)"/> or
///     <see cref="operator +(SameOperandOperatorsStruct, int[])"/>.
/// </remarks>
public readonly struct SameOperandOperatorsStruct
{
    /// <summary>Initializes a new instance with the specified value.</summary>
    /// <param name="value">The wrapped value.</param>
    public SameOperandOperatorsStruct(int value)
    {
        Value = value;
    }

    /// <summary>Gets the wrapped value.</summary>
    public int Value { get; }

    /// <summary>Adds two instances.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>The sum.</returns>
    public static SameOperandOperatorsStruct operator +(SameOperandOperatorsStruct left, SameOperandOperatorsStruct right) =>
        new(left.Value + right.Value);

    /// <summary>Subtracts one instance from another.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>The difference.</returns>
    public static SameOperandOperatorsStruct operator -(SameOperandOperatorsStruct left, SameOperandOperatorsStruct right) =>
        new(left.Value - right.Value);

    /// <summary>Multiplies two instances.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>The product.</returns>
    public static SameOperandOperatorsStruct operator *(SameOperandOperatorsStruct left, SameOperandOperatorsStruct right) =>
        new(left.Value * right.Value);

    /// <summary>Divides one instance by another.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>The quotient.</returns>
    public static SameOperandOperatorsStruct operator /(SameOperandOperatorsStruct left, SameOperandOperatorsStruct right) =>
        new(left.Value / right.Value);

    /// <summary>Computes the remainder of one instance divided by another.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>The remainder.</returns>
    public static SameOperandOperatorsStruct operator %(SameOperandOperatorsStruct left, SameOperandOperatorsStruct right) =>
        new(left.Value % right.Value);

    /// <summary>Negates an instance.</summary>
    /// <param name="value">The operand.</param>
    /// <returns>The negation.</returns>
    public static SameOperandOperatorsStruct operator -(SameOperandOperatorsStruct value) => new(-value.Value);

    /// <summary>Returns an instance unchanged.</summary>
    /// <param name="value">The operand.</param>
    /// <returns>The operand.</returns>
    public static SameOperandOperatorsStruct operator +(SameOperandOperatorsStruct value) => value;

    /// <summary>Offsets an instance by a number.</summary>
    /// <param name="left">The instance.</param>
    /// <param name="right">The offset.</param>
    /// <returns>The offset instance.</returns>
    public static SameOperandOperatorsStruct operator +(SameOperandOperatorsStruct left, int right) => new(left.Value + right);

    /// <summary>Offsets an instance by the sum of several numbers.</summary>
    /// <param name="left">The instance.</param>
    /// <param name="right">The offsets.</param>
    /// <returns>The offset instance.</returns>
    public static SameOperandOperatorsStruct operator +(SameOperandOperatorsStruct left, int[] right) => new(left.Value + right.Sum());
}
