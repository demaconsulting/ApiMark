// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

namespace ApiMark.DotNet.Fixtures.RecordConstructors;

// A non-positional record derived from a positional one, whose hand-written constructor's parameter
// names match the base record's properties; it is not a primary constructor and keeps its own summary.
// The derived type shares the constructor's summary text, so a constructor misclassified as primary would
// lose it to the standard sentence. The fixture has its own namespace so the counts and listings of the
// other fixture namespaces stay unchanged.

/// <summary>A positional base record.</summary>
/// <param name="X">The value.</param>
public record Base(int X);

/// <summary>Own summary.</summary>
public record Derived : Base
{
    /// <summary>Own summary.</summary>
    /// <param name="X">The value passed to the base record.</param>
    public Derived(int X)
        : base(X)
    {
    }
}
