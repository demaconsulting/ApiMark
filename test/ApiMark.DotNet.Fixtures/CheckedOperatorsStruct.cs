// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

namespace ApiMark.DotNet.Fixtures;

// Each checked operator is paired with its unchecked counterpart, as C# requires. Multiplication
// and division are left out on purpose: a heading anchor drops the operator symbol, so their
// headings would share an anchor with the addition operator's heading.

/// <summary>A struct with C# 11 checked operators and an unsigned right shift operator.</summary>
/// <remarks>
///     Adds with <see cref="operator checked +(CheckedOperatorsStruct, CheckedOperatorsStruct)"/>,
///     narrows with <see cref="explicit operator checked byte(CheckedOperatorsStruct)"/>, and shifts with
///     <see cref="operator >>>(CheckedOperatorsStruct, int)"/>.
/// </remarks>
public readonly struct CheckedOperatorsStruct
{
    /// <summary>Gets the wrapped value.</summary>
    public int Value { get; }

    /// <summary>Initializes a new instance with the specified value.</summary>
    /// <param name="value">The wrapped value.</param>
    public CheckedOperatorsStruct(int value)
    {
        Value = value;
    }

    /// <summary>Adds two instances without overflow checking.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>The wrapped sum.</returns>
    public static CheckedOperatorsStruct operator +(CheckedOperatorsStruct left, CheckedOperatorsStruct right) =>
        new(unchecked(left.Value + right.Value));

    /// <summary>Adds two instances with overflow checking.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>The sum.</returns>
    public static CheckedOperatorsStruct operator checked +(CheckedOperatorsStruct left, CheckedOperatorsStruct right) =>
        new(checked(left.Value + right.Value));

    /// <summary>Subtracts one instance from another without overflow checking.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>The wrapped difference.</returns>
    public static CheckedOperatorsStruct operator -(CheckedOperatorsStruct left, CheckedOperatorsStruct right) =>
        new(unchecked(left.Value - right.Value));

    /// <summary>Subtracts one instance from another with overflow checking.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>The difference.</returns>
    public static CheckedOperatorsStruct operator checked -(CheckedOperatorsStruct left, CheckedOperatorsStruct right) =>
        new(checked(left.Value - right.Value));

    /// <summary>Negates an instance without overflow checking.</summary>
    /// <param name="value">The operand.</param>
    /// <returns>The wrapped negation.</returns>
    public static CheckedOperatorsStruct operator -(CheckedOperatorsStruct value) =>
        new(unchecked(-value.Value));

    /// <summary>Negates an instance with overflow checking.</summary>
    /// <param name="value">The operand.</param>
    /// <returns>The negation.</returns>
    public static CheckedOperatorsStruct operator checked -(CheckedOperatorsStruct value) =>
        new(checked(-value.Value));

    /// <summary>Increments an instance without overflow checking.</summary>
    /// <param name="value">The operand.</param>
    /// <returns>The wrapped successor.</returns>
    public static CheckedOperatorsStruct operator ++(CheckedOperatorsStruct value) =>
        new(unchecked(value.Value + 1));

    /// <summary>Increments an instance with overflow checking.</summary>
    /// <param name="value">The operand.</param>
    /// <returns>The successor.</returns>
    public static CheckedOperatorsStruct operator checked ++(CheckedOperatorsStruct value) =>
        new(checked(value.Value + 1));

    /// <summary>Decrements an instance without overflow checking.</summary>
    /// <param name="value">The operand.</param>
    /// <returns>The wrapped predecessor.</returns>
    public static CheckedOperatorsStruct operator --(CheckedOperatorsStruct value) =>
        new(unchecked(value.Value - 1));

    /// <summary>Decrements an instance with overflow checking.</summary>
    /// <param name="value">The operand.</param>
    /// <returns>The predecessor.</returns>
    public static CheckedOperatorsStruct operator checked --(CheckedOperatorsStruct value) =>
        new(checked(value.Value - 1));

    /// <summary>Narrows an instance to a byte without overflow checking.</summary>
    /// <param name="value">The instance to convert.</param>
    /// <returns>The low byte of the value.</returns>
    public static explicit operator byte(CheckedOperatorsStruct value) => unchecked((byte)value.Value);

    /// <summary>Narrows an instance to a byte with overflow checking.</summary>
    /// <param name="value">The instance to convert.</param>
    /// <returns>The value as a byte.</returns>
    public static explicit operator checked byte(CheckedOperatorsStruct value) => checked((byte)value.Value);

    /// <summary>Shifts the value right, filling with zero bits.</summary>
    /// <param name="value">The value to shift.</param>
    /// <param name="count">The number of bits to shift by.</param>
    /// <returns>The shifted value.</returns>
    public static CheckedOperatorsStruct operator >>>(CheckedOperatorsStruct value, int count) =>
        new(value.Value >>> count);
}
