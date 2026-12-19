// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using System.Runtime.CompilerServices;

namespace ApiMark.DotNet.Fixtures;

/// <summary>
///     A public top-level class explicitly marked with <see cref="CompilerGeneratedAttribute"/>, used to
///     verify ApiMark skips types that carry the attribute even when they are otherwise visible.
/// </summary>
[CompilerGenerated]
public class CompilerGeneratedMarkedClass
{
    /// <summary>Gets a sample value.</summary>
    public int Value { get; } = 1;
}

/// <summary>A public class derived from a type marked as generated, which has no page of its own.</summary>
public class CompilerGeneratedMarkedDerived : CompilerGeneratedMarkedClass
{
}
