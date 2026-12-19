// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.
// cspell:ignore anchorclash

namespace ApiMark.DotNet.Fixtures;

// An operator whose explicit anchor text equals the heading slug of another operator on the same
// page: the anchor of operator -(AnchorClash) is "operator negate AnchorClash", whose slug
// operator-negate-anchorclash is also the id the renderer gives the heading
// "operator +(Negate, AnchorClash)", so the explicit anchor must be numbered past that heading.

/// <summary>A type whose name is also the word that names the unary minus operator in anchors.</summary>
public sealed class Negate
{
}

/// <summary>A struct whose operator anchor would repeat the heading id of another of its operators.</summary>
/// <remarks>
///     Negates with <see cref="operator -(AnchorClash)"/> and adds a <see cref="Negate"/> with
///     <see cref="operator +(Negate, AnchorClash)"/>.
/// </remarks>
public readonly struct AnchorClash
{
    /// <summary>Negates an instance.</summary>
    /// <param name="value">The operand.</param>
    /// <returns>The operand.</returns>
    public static AnchorClash operator -(AnchorClash value) => value;

    /// <summary>Adds a <see cref="Negate"/> to an instance.</summary>
    /// <param name="left">The negate operand.</param>
    /// <param name="right">The instance.</param>
    /// <returns>The instance.</returns>
    public static AnchorClash operator +(Negate left, AnchorClash right) => right;
}
