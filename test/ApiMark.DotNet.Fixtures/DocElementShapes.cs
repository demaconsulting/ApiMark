// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using ApiMark.DotNet.Fixtures.External;

namespace ApiMark.DotNet.Fixtures.DocElements;

// Doc comment elements issue #161 found dropped: a delegate's <param>, <returns>, and <exception>;
// a static constructor's documentation; <seealso>, <see href>, and <a href>; <value>; framework and
// base-chain <inheritdoc/>; and the primary constructor of a derived positional record. The fixture
// has its own namespace so the counts and listings of the other fixture namespaces stay unchanged.

/// <summary>Handles a value.</summary>
/// <typeparam name="T">The value type.</typeparam>
/// <param name="value">The value to handle.</param>
/// <returns><see langword="true"/> when the value was handled.</returns>
/// <exception cref="ArgumentNullException">Thrown when <paramref name="value"/> is null.</exception>
/// <seealso cref="DocWidget"/>
public delegate bool DocHandler<in T>(T value);

/// <summary>Reads a slot by reference.</summary>
/// <param name="slot">The slot to read.</param>
/// <param name="rest">Additional arguments.</param>
/// <returns>A reference to the slot.</returns>
public delegate ref int DocRefDelegate(ref int slot, params object?[] rest);

/// <summary>Receives a value from the external assembly.</summary>
/// <param name="source">The external source.</param>
public delegate void DocExternalCallback(ExternalBaseClass source);

/// <summary>A widget with see-also references, value documentation, and a static constructor.</summary>
/// <seealso cref="DocHandler{T}"/>
/// <seealso href="https://example.com/docs">Online docs</seealso>
/// <seealso href="https://example.com/a(b) c"/>
public class DocWidget
{
    /// <summary>A value the static constructor computes.</summary>
    public static readonly int Shared;

    /// <summary>Initializes the shared state of the widget type.</summary>
    static DocWidget()
    {
        Shared = Environment.ProcessorCount;
    }

    /// <summary>Initializes a new widget.</summary>
    public DocWidget()
    {
    }

    /// <summary>Gets or sets the count.</summary>
    /// <value>The number of items; see <see href="https://example.com/count">the count docs</see>.</value>
    /// <seealso cref="Run"/>
    public int Count { get; set; }

    /// <summary>Gets the item at an index.</summary>
    /// <param name="index">The index.</param>
    /// <value>The item at <paramref name="index"/>.</value>
    public string this[int index] => index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Runs the widget; see <a href="https://example.com/run">the run guide</a>.</summary>
    /// <seealso cref="Count"/>
    /// <seealso href="https://example.com/run"/>
    public void Run()
    {
    }
}

/// <summary>A class whose static constructor has no documentation.</summary>
public class DocUndocumentedStatic
{
    /// <summary>A value the static constructor computes.</summary>
    public static readonly int Computed;

    static DocUndocumentedStatic()
    {
        Computed = Environment.ProcessorCount;
    }
}

/// <summary>A class with a static field initializer and no static constructor.</summary>
public class DocImplicitStatic
{
    /// <summary>A value a field initializer computes.</summary>
    public static readonly int Computed = Environment.ProcessorCount;
}

/// <summary>A two-dimensional point.</summary>
/// <param name="X">The horizontal coordinate.</param>
/// <param name="Y">The vertical coordinate.</param>
public record DocPoint(int X, int Y);

/// <summary>A three-dimensional point.</summary>
public sealed record DocPoint3(int X, int Y, int Z) : DocPoint(X, Y);

/// <summary>The root of a three-level inheritance chain.</summary>
public abstract class DocChainRoot
{
    /// <summary>Gets the name of the chain root.</summary>
    public abstract string Name { get; }

    /// <summary>Raised when the chain changes.</summary>
    public virtual event EventHandler? Changed
    {
        add { }
        remove { }
    }

    /// <summary>Describes the chain root.</summary>
    /// <returns>The description of the chain root.</returns>
    public virtual string Describe() => "root";
}

/// <summary>The middle of the chain, which overrides nothing.</summary>
public abstract class DocChainMiddle : DocChainRoot
{
}

/// <summary>The leaf of the chain, which inherits every member's documentation.</summary>
public class DocChainLeaf : DocChainMiddle
{
    /// <inheritdoc/>
    public override string Name => "leaf";

    /// <inheritdoc/>
    public override event EventHandler? Changed
    {
        add { }
        remove { }
    }

    /// <inheritdoc/>
    public override string Describe() => "leaf";

    /// <inheritdoc/>
    public override string ToString() => "leaf";
}

/// <summary>A generic base whose method takes its type parameter.</summary>
/// <typeparam name="T">The item type.</typeparam>
public abstract class DocGenericBase<T>
{
    /// <summary>Accepts an item of the generic base.</summary>
    /// <param name="item">The item to accept.</param>
    public abstract void Accept(T item);
}

/// <summary>Closes the generic base over <see cref="string"/>.</summary>
public class DocStringAcceptor : DocGenericBase<string>
{
    /// <inheritdoc/>
    public override void Accept(string item)
    {
    }
}

/// <summary>Compares two documented items.</summary>
/// <typeparam name="T">The item type.</typeparam>
public interface IDocComparer<in T>
{
    /// <summary>Compares two items of the documented comparer.</summary>
    /// <param name="x">The first item.</param>
    /// <param name="y">The second item.</param>
    /// <returns>The comparison result.</returns>
    int CompareItems(T x, T y);
}

/// <summary>Implements generic interfaces of this and the external assembly, and a framework one.</summary>
public class DocStringComparer : IDocComparer<string>, IExternalGenericInterface<int>, IComparer<string>
{
    /// <inheritdoc/>
    public int CompareItems(string x, string y) => string.CompareOrdinal(x, y);

    /// <inheritdoc/>
    public int Transform(int value) => value;

    /// <inheritdoc/>
    public int Compare(string? x, string? y) => string.CompareOrdinal(x, y);
}

/// <summary>The root of a generic interface hierarchy declaring documented members.</summary>
/// <typeparam name="T">The value type.</typeparam>
public interface IDocHierarchyBase<T>
{
    /// <summary>Handles a value of the hierarchy root interface.</summary>
    /// <param name="value">The value to handle.</param>
    void HandleValue(T value);

    /// <summary>Gets the latest value of the hierarchy root interface.</summary>
    T LatestValue { get; }

    /// <summary>Occurs when the hierarchy root interface receives a value.</summary>
    event EventHandler<T>? ValueReceived;
}

/// <summary>Inherits the hierarchy root interface without declaring members of its own.</summary>
/// <typeparam name="T">The value type.</typeparam>
public interface IDocHierarchyDerived<T> : IDocHierarchyBase<T>
{
}

/// <summary>Implements the root interface only through the derived interface, closed over <see cref="string"/>.</summary>
public class DocHierarchyImplementation : IDocHierarchyDerived<string>
{
    /// <inheritdoc/>
    public void HandleValue(string value)
    {
    }

    /// <inheritdoc/>
    public string LatestValue => string.Empty;

    /// <inheritdoc/>
    public event EventHandler<string>? ValueReceived
    {
        add { }
        remove { }
    }
}
