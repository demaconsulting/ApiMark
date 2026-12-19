// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using System.Collections;

namespace ApiMark.DotNet.Fixtures;

// Nullable annotations on the type arguments of a base class and of implemented interfaces,
// including interfaces implemented explicitly: the compiler writes those flags on the type and on
// each interface implementation entry, never in the explicit member's name or member ID. An
// oblivious twin checks that no annotation is invented outside a nullable context.

#nullable enable

/// <summary>A generic base class whose type argument a derived type annotates.</summary>
/// <typeparam name="T">The value type.</typeparam>
public class NullableBase<T>
{
}

/// <summary>A type that compares itself with a nullable instance of itself.</summary>
public sealed class NullableEquatable : NullableBase<string?>, IEquatable<NullableEquatable?>, IComparable<NullableEquatable>
{
    /// <summary>Compares with another instance, which may be null.</summary>
    /// <param name="other">The other instance.</param>
    /// <returns><see langword="true"/> when both are the same instance.</returns>
    bool IEquatable<NullableEquatable?>.Equals(NullableEquatable? other) => ReferenceEquals(this, other);

    /// <summary>Orders this instance before or after another one.</summary>
    /// <param name="other">The other instance.</param>
    /// <returns>Always zero.</returns>
    int IComparable<NullableEquatable>.CompareTo(NullableEquatable? other) => 0;

    /// <summary>Compares with an object.</summary>
    /// <param name="obj">The object.</param>
    /// <returns><see langword="true"/> when both are the same instance.</returns>
    public override bool Equals(object? obj) => ReferenceEquals(this, obj);

    /// <summary>Returns a hash code.</summary>
    /// <returns>Zero.</returns>
    public override int GetHashCode() => 0;
}

/// <summary>A read-only list of nullable strings with explicitly implemented members.</summary>
public sealed class NullableListHost : IReadOnlyList<string?>
{
    /// <summary>Gets the number of items.</summary>
    public int Count => 0;

    /// <summary>Gets an item by index.</summary>
    /// <param name="index">The index.</param>
    string? IReadOnlyList<string?>.this[int index] => null;

    /// <summary>Enumerates the items.</summary>
    /// <returns>An empty enumerator.</returns>
    IEnumerator<string?> IEnumerable<string?>.GetEnumerator() => Enumerable.Empty<string?>().GetEnumerator();

    /// <summary>Enumerates the items without a type.</summary>
    /// <returns>An empty enumerator.</returns>
    IEnumerator IEnumerable.GetEnumerator() => Enumerable.Empty<string?>().GetEnumerator();
}

#nullable disable

/// <summary>A type compiled without nullable annotations that compares itself with itself.</summary>
public sealed class ObliviousEquatable : NullableBase<string>, IEquatable<ObliviousEquatable>
{
    /// <summary>Compares with another instance.</summary>
    /// <param name="other">The other instance.</param>
    /// <returns><see langword="true"/> when both are the same instance.</returns>
    bool IEquatable<ObliviousEquatable>.Equals(ObliviousEquatable other) => ReferenceEquals(this, other);
}

#nullable restore
