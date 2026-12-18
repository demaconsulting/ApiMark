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

/// <summary>Fixture generic host whose nested types are themselves generic.</summary>
/// <remarks>
///     Used to verify that documentation identifiers and cref labels number the type parameters of
///     every enclosing type: the members of <see cref="Slot{TInner}"/> and
///     <see cref="Slot{TInner}.Cell{TLeaf}"/> take parameters and convert to type parameters
///     declared at each nesting level (<see cref="Slot{TInner}.Put(TOuter, TInner)"/>), and take
///     constructed nested types such as <see cref="Tag"/>, a non-generic type nested in this
///     generic one.
/// </remarks>
/// <typeparam name="TOuter">The type parameter of the outermost type.</typeparam>
public class CrefNestedHost<TOuter>
{
    /// <summary>A non-generic type nested in a generic one.</summary>
    public class Tag
    {
    }

    /// <summary>A generic type nested in a generic one.</summary>
    /// <typeparam name="TInner">The type parameter of the nested type.</typeparam>
    public class Slot<TInner>
    {
        /// <summary>Gets the element at the position of another slot.</summary>
        /// <param name="other">The slot giving the position.</param>
        /// <returns>Always zero.</returns>
        public int this[Slot<TInner> other]
        {
            get
            {
                _ = other;
                return 0;
            }
        }

        /// <summary>Converts a slot to its inner value.</summary>
        /// <param name="slot">The slot to convert.</param>
        public static implicit operator TInner(Slot<TInner> slot)
        {
            _ = slot;
            return default!;
        }

        /// <summary>Converts a slot to its outer value.</summary>
        /// <param name="slot">The slot to convert.</param>
        public static explicit operator TOuter(Slot<TInner> slot)
        {
            _ = slot;
            return default!;
        }

        /// <summary>Puts an outer and an inner value.</summary>
        /// <param name="outer">The outer value.</param>
        /// <param name="inner">The inner value.</param>
        public void Put(TOuter outer, TInner inner)
        {
            _ = outer;
            _ = inner;
        }

        /// <summary>Maps an outer and an inner value to a result.</summary>
        /// <typeparam name="TResult">The result type.</typeparam>
        /// <param name="result">The result to return.</param>
        /// <param name="inner">The inner value.</param>
        /// <param name="outer">The outer value.</param>
        /// <returns><paramref name="result"/>.</returns>
        public TResult Map<TResult>(TResult result, TInner inner, TOuter outer)
        {
            _ = inner;
            _ = outer;
            return result;
        }

        /// <summary>Copies a slot of a closed construction.</summary>
        /// <param name="other">The slot to copy.</param>
        public void CopyFrom(CrefNestedHost<int>.Slot<string> other)
        {
            _ = other;
        }

        /// <summary>Attaches a tag.</summary>
        /// <param name="tag">The tag to attach.</param>
        public void Attach(Tag tag)
        {
            _ = tag;
        }

        /// <summary>A generic type nested two levels deep.</summary>
        /// <typeparam name="TLeaf">The type parameter of the innermost type.</typeparam>
        public class Cell<TLeaf>
        {
            /// <summary>Converts a cell to its leaf value.</summary>
            /// <param name="cell">The cell to convert.</param>
            public static implicit operator TLeaf(Cell<TLeaf> cell)
            {
                _ = cell;
                return default!;
            }

            /// <summary>Fills the cell with a value of every type parameter.</summary>
            /// <typeparam name="TExtra">The type parameter of the method.</typeparam>
            /// <param name="outer">The outer value.</param>
            /// <param name="inner">The inner value.</param>
            /// <param name="leaf">The leaf value.</param>
            /// <param name="extra">The extra value.</param>
            public void Fill<TExtra>(TOuter outer, TInner inner, TLeaf leaf, TExtra extra)
            {
                _ = outer;
                _ = inner;
                _ = leaf;
                _ = extra;
            }
        }

        /// <summary>A non-generic type nested in a generic nested type, taking arrays and references of its host.</summary>
        public class Rack
        {
            /// <summary>Stores an array of slots.</summary>
            /// <param name="slots">The slots to store.</param>
            public void Store(Slot<TInner>[] slots)
            {
                _ = slots;
            }

            /// <summary>Swaps a slot in place.</summary>
            /// <param name="slot">The slot to swap.</param>
            public void Swap(ref Slot<TInner> slot)
            {
                _ = slot;
            }
        }
    }
}
