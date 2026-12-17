// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

namespace ApiMark.DotNet.Fixtures;

/// <summary>Fixture file produced by <see cref="CrefSignatureClass"/>.</summary>
public sealed class ExportedFile
{
    /// <summary>Gets or sets the file name.</summary>
    public string Name { get; set; } = string.Empty;
}

/// <summary>
///     Fixture that exports with <see cref="TryExport(out ExportedFile, out string, CancellationToken)"/>
///     and then renders with <see cref="Run"/>.
/// </summary>
/// <remarks>
///     Used to verify that the label of a <c>&lt;see cref&gt;</c> to a method shows the same
///     parameter list as that method's own heading: by-reference kinds (<see cref="Swap"/>,
///     <see cref="Measure"/>, <see cref="Peek"/>, <see cref="Fill"/>), <c>params</c>
///     (<see cref="Sum"/>), nullable value and reference types (<see cref="Run"/>), and generic
///     names (<see cref="Map{TSource}"/>, <see cref="Buffer{TItem}.TryTake"/>), including
///     parameterless methods (<see cref="Create{TResult}"/>, <see cref="Buffer{TItem}.Clear"/>).
/// </remarks>
public class CrefSignatureClass
{
    /// <summary>Attempts to export the current content.</summary>
    /// <param name="file">The exported file, or <see langword="null"/> on failure.</param>
    /// <param name="reason">The failure reason, or <see langword="null"/> on success.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns><see langword="true"/> when the content was exported.</returns>
    public bool TryExport(out ExportedFile? file, out string? reason, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        file = null;
        reason = "Nothing to export.";
        return false;
    }

    /// <summary>Attempts to export the current content to a path.</summary>
    /// <param name="path">The destination path.</param>
    /// <param name="reason">The failure reason, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when the content was exported.</returns>
    public bool TryExport(string path, out string? reason)
    {
        reason = path.Length == 0 ? "No path." : null;
        return reason == null;
    }

    /// <summary>Renders a page.</summary>
    /// <param name="page">The page to render.</param>
    /// <param name="transform">The optional transform event.</param>
    /// <param name="scale">The optional scale.</param>
    /// <param name="cancellationToken">Cancels the rendering.</param>
    public void Run(ExportedFile page, InParameterEvent? transform = null, int? scale = null, CancellationToken cancellationToken = default)
    {
        _ = page;
        _ = transform;
        _ = scale;
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Swaps the value in place.</summary>
    /// <param name="value">The value to swap.</param>
    public void Swap(ref int value)
    {
        value = -value;
    }

    /// <summary>Measures an event without copying it.</summary>
    /// <param name="e">The event to measure.</param>
    /// <returns>The event depth.</returns>
    public int Measure(in InParameterEvent e) => e.Depth;

    /// <summary>Peeks at an event without copying it.</summary>
    /// <param name="e">The event to peek at.</param>
    /// <returns>The event depth.</returns>
    public int Peek(ref readonly InParameterEvent e) => e.Depth;

    /// <summary>Replaces the buffer.</summary>
    /// <param name="buffer">The buffer to replace.</param>
    public void Fill(ref int[] buffer)
    {
        buffer = new int[buffer.Length];
    }

    /// <summary>Adds the values.</summary>
    /// <param name="values">The values to add.</param>
    /// <returns>The sum.</returns>
    public int Sum(params int[] values) => values.Sum();

    /// <summary>Returns the number of items and the first one.</summary>
    /// <typeparam name="TSource">The item type.</typeparam>
    /// <param name="items">The items.</param>
    /// <param name="first">The first item, or the default value when there are none.</param>
    /// <returns>The number of items.</returns>
    public int Map<TSource>(TSource[] items, out TSource? first)
    {
        first = items.Length > 0 ? items[0] : default;
        return items.Length;
    }

    /// <summary>Creates a new instance of the requested type.</summary>
    /// <typeparam name="TResult">The type to create.</typeparam>
    /// <returns>The new instance.</returns>
    public TResult Create<TResult>()
        where TResult : new() => new();

    /// <summary>A nested generic buffer.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    public class Buffer<TItem>
    {
        /// <summary>Attempts to take an item.</summary>
        /// <param name="item">The item taken, or the default value.</param>
        /// <returns><see langword="true"/> when an item was taken.</returns>
        public bool TryTake(out TItem? item)
        {
            item = default;
            return false;
        }

        /// <summary>Removes every item.</summary>
        public void Clear()
        {
        }
    }
}
