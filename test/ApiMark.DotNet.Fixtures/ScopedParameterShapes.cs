// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

namespace ApiMark.DotNet.Fixtures;

// Parameters declared scoped (C# 11), by reference and by value, next to an unscoped control. Each
// signature and parameter Type cell must keep the scoped keyword, and the documentation IDs must not change.
// The compiler's ScopedRefAttribute needs .NET 7 or later, so the type is left out of the netstandard2.0 build.
// A C# 13 params span is implicitly scoped and carries ScopedRefAttribute too, but must render as plain params,
// because scoped params is not valid C#; params collections need .NET 9 or later.

#if NET7_0_OR_GREATER

/// <summary>Methods whose parameters are declared <c>scoped</c>.</summary>
public static class ScopedParameterShapes
{
    /// <summary>Takes a scoped reference.</summary>
    /// <param name="value">The value.</param>
    public static void TakeScopedRef(scoped ref int value) => value++;

    /// <summary>Takes a scoped span.</summary>
    /// <param name="values">The values.</param>
    public static void TakeScopedSpan(scoped Span<int> values) => values.Clear();

    /// <summary>Takes a scoped read-only reference.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The value.</returns>
    public static int TakeScopedIn(scoped in int value) => value;

    /// <summary>Takes an unscoped reference, which shows no scoped keyword.</summary>
    /// <param name="value">The value.</param>
    public static void TakeRef(ref int value) => value++;

#if NET9_0_OR_GREATER
    /// <summary>Takes a params read-only span, which is implicitly scoped and shows no scoped keyword.</summary>
    /// <param name="values">The values.</param>
    /// <returns>The number of values.</returns>
    public static int TakeParamsSpan(params ReadOnlySpan<int> values) => values.Length;

    /// <summary>Takes a params span, which is implicitly scoped and shows no scoped keyword.</summary>
    /// <param name="values">The values.</param>
    public static void TakeParamsMutableSpan(params Span<int> values) => values.Clear();
#endif
}

#endif
