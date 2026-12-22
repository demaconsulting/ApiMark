// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using System.Collections;

namespace ApiMark.DotNet.Fixtures;

// Explicit interface implementations listed among ordinary members: each is shown under its C#
// name (IOrderLineInfo.LineNumber), whose metadata name (ApiMark.DotNet.Fixtures.IOrderLineInfo.LineNumber,
// System.Collections.IEnumerable.GetEnumerator) sorts somewhere else entirely, so the listing order
// shows whether members are ordered by the names they are shown with.

/// <summary>Reports a position in a source text.</summary>
public interface IOrderLineInfo
{
    /// <summary>Gets the line number.</summary>
    int LineNumber { get; }

    /// <summary>Moves to the first line.</summary>
    void Seek();

    /// <summary>Moves to a line.</summary>
    /// <param name="line">The line number.</param>
    void Seek(int line);
}

/// <summary>A sequence whose explicitly implemented members are listed among its own members.</summary>
public class ExplicitOrderShapes : IOrderLineInfo, IEnumerable<int>
{
    /// <summary>Gets the first value.</summary>
    public int First => 0;

    /// <summary>Gets the last value.</summary>
    public int Last => 0;

    /// <summary>Gets the next value.</summary>
    public int Next => 0;

    /// <summary>Gets the line of the current value.</summary>
    int IOrderLineInfo.LineNumber => 0;

    /// <summary>Adds a value.</summary>
    /// <param name="value">The value.</param>
    public void Add(int value)
    {
    }

    /// <summary>Removes every value.</summary>
    public void Zap()
    {
    }

    /// <summary>Moves to the first value.</summary>
    void IOrderLineInfo.Seek()
    {
    }

    /// <summary>Moves to the value of a line.</summary>
    /// <param name="line">The line number.</param>
    void IOrderLineInfo.Seek(int line)
    {
    }

    /// <summary>Enumerates the values.</summary>
    /// <returns>An empty enumerator.</returns>
    IEnumerator<int> IEnumerable<int>.GetEnumerator() => Enumerable.Empty<int>().GetEnumerator();

    /// <summary>Enumerates the values without a type.</summary>
    /// <returns>An empty enumerator.</returns>
    IEnumerator IEnumerable.GetEnumerator() => Enumerable.Empty<int>().GetEnumerator();
}
