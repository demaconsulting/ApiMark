// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

namespace ApiMark.DotNet.Fixtures;

// Overloads whose headings share a heading slug: a parameterless overload, whose slug equals the
// overload page's H1, and overloads whose parameter types differ only in punctuation (int, int[],
// and int?). Cross-reference links to each must reach its own section.

/// <summary>A class whose overload headings share heading slugs.</summary>
/// <remarks>
///     Resets with <see cref="Reset()"/>, <see cref="Reset(int)"/>, <see cref="Reset(int[])"/>, or
///     <see cref="Reset(int?)"/>.
/// </remarks>
public static class OverloadAnchorClass
{
    /// <summary>Resets to the default.</summary>
    public static void Reset()
    {
        // Fixture: intentional empty implementation — exercises the overload anchor of a parameterless overload
    }

    /// <summary>Resets to a value.</summary>
    /// <param name="value">The value.</param>
    public static void Reset(int value)
    {
        // Fixture: intentional empty implementation — exercises overload anchors that share a slug
    }

    /// <summary>Resets to several values.</summary>
    /// <param name="values">The values.</param>
    public static void Reset(int[] values)
    {
        // Fixture: intentional empty implementation — exercises overload anchors that share a slug
    }

    /// <summary>Resets to an optional value.</summary>
    /// <param name="value">The value, or <see langword="null"/> for the default.</param>
    public static void Reset(int? value)
    {
        // Fixture: intentional empty implementation — exercises overload anchors that share a slug
    }
}
