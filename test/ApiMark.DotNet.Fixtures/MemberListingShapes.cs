// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

// Member listings: the public API the compiler synthesizes for records, [Obsolete] markers on included
// obsolete types and members, and indexer overloads that share the metadata name Item. Only declarations:
// nothing here is meant to be called.

using System.Text;

namespace ApiMark.DotNet.Fixtures.Listing;

/// <summary>A positional record whose synthesized Deconstruct, Equals, and equality operators are listed.</summary>
/// <param name="X">The horizontal coordinate.</param>
/// <param name="Y">The vertical coordinate.</param>
public record ListedPoint(int X, int Y);

/// <summary>A sealed record derived from <see cref="ListedPoint"/>, whose Equals(ListedPoint) override stays hidden.</summary>
/// <param name="X">The horizontal coordinate.</param>
/// <param name="Y">The vertical coordinate.</param>
/// <param name="Z">The depth coordinate.</param>
public sealed record ListedPoint3(int X, int Y, int Z) : ListedPoint(X, Y);

/// <summary>A generic positional record, named with its type parameter in the standard summaries.</summary>
/// <typeparam name="T">The element type.</typeparam>
/// <param name="First">The first element.</param>
/// <param name="Second">The second element.</param>
public record ListedPair<T>(T First, T Second);

/// <summary>A readonly positional record struct.</summary>
/// <param name="A">The value.</param>
public readonly record struct ListedValue(int A);

/// <summary>A mutable positional record struct.</summary>
/// <param name="B">The value.</param>
public record struct ListedMutable(int B);

/// <summary>A positional record whose positional parameter is backed by a user-declared field.</summary>
/// <param name="Value">The value.</param>
public record FieldBackedRecord(int Value)
{
    /// <summary>The value, a field rather than the usual synthesized property.</summary>
    public readonly int Value = Value;
}

/// <summary>A record that declares its own Deconstruct overload, PrintMembers, and EqualityContract.</summary>
/// <param name="Value">The value.</param>
public record HandWrittenRecord(int Value)
{
    /// <summary>Deconstructs the record into its value and the doubled value.</summary>
    /// <param name="value">Receives the value.</param>
    /// <param name="doubled">Receives the doubled value.</param>
    public void Deconstruct(out int value, out int doubled)
    {
        value = Value;
        doubled = Value * 2;
    }

    /// <summary>Gets the hand-written equality contract.</summary>
    protected virtual Type EqualityContract => typeof(HandWrittenRecord);

    /// <summary>Prints the hand-written members.</summary>
    /// <param name="builder">The builder to print to.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    protected virtual bool PrintMembers(StringBuilder builder)
    {
        builder.Append(Value);
        return true;
    }
}

/// <summary>
///     A base record that declares overloads with the names of the record pattern's synthesized members, which a
///     derived record lists as inherited.
/// </summary>
/// <param name="Value">The value.</param>
public record OverloadingBaseRecord(int Value)
{
    /// <summary>Returns whether the value's text equals <paramref name="text"/>.</summary>
    /// <param name="text">The text to compare with.</param>
    /// <returns><see langword="true"/> when the texts are equal.</returns>
    public virtual bool Equals(string? text) => string.Equals($"{Value}", text, StringComparison.Ordinal);

    /// <summary>Prints the members with an indent.</summary>
    /// <param name="builder">The builder to print to.</param>
    /// <param name="indent">The number of spaces before the members.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    protected virtual bool PrintMembers(StringBuilder builder, int indent)
    {
        builder.Append(' ', indent).Append(Value);
        return true;
    }

    /// <summary>Deconstructs the record into its value and the value's text.</summary>
    /// <param name="value">Receives the value.</param>
    /// <param name="text">Receives the value's text.</param>
    public void Deconstruct(out int value, out string text)
    {
        value = Value;
        text = $"{Value}";
    }

    /// <summary>Formats the value with a prefix.</summary>
    /// <param name="format">The prefix.</param>
    /// <returns>The prefixed value.</returns>
    public string ToString(string format) => $"{format}{Value}";

    /// <summary>Returns a hash code of the value mixed with a seed.</summary>
    /// <param name="seed">The seed.</param>
    /// <returns>The hash code.</returns>
    public int GetHashCode(int seed) => unchecked((seed * 31) + Value);
}

/// <summary>A record derived from <see cref="OverloadingBaseRecord"/>, which inherits its overloads.</summary>
/// <param name="Value">The value.</param>
/// <param name="Extra">The extra value.</param>
public record OverloadingDerivedRecord(int Value, int Extra) : OverloadingBaseRecord(Value);

/// <summary>A base record whose sealed ToString override stops derived records from synthesizing their own.</summary>
/// <param name="Value">The value.</param>
public record SealedToStringBaseRecord(int Value)
{
    /// <summary>Returns the value's text.</summary>
    /// <returns>The value's text.</returns>
    public sealed override string ToString() => $"{Value}";
}

/// <summary>A record derived from <see cref="SealedToStringBaseRecord"/>, which inherits its sealed ToString.</summary>
/// <param name="Value">The value.</param>
/// <param name="Extra">The extra value.</param>
public record SealedToStringDerivedRecord(int Value, int Extra) : SealedToStringBaseRecord(Value);

/// <summary>
///     A record derived from the constructed generic record <see cref="ListedPair{T}"/>, whose synthesized
///     Equals(ListedPair&lt;int&gt;) override the base's Equals(ListedPair&lt;T&gt;) signature does not match.
/// </summary>
/// <param name="First">The first element.</param>
/// <param name="Second">The second element.</param>
public record ListedIntPair(int First, int Second) : ListedPair<int>(First, Second);

#pragma warning disable CS0612, CS0618 // Obsolete attributes are intentional fixtures for the [Obsolete] markers

/// <summary>An obsolete type whose use is an error.</summary>
[Obsolete("gone", true)]
public class GoneType
{
}

/// <summary>An obsolete delegate.</summary>
[Obsolete("Use Action.")]
public delegate void OldCallback();

/// <summary>An enum with an obsolete member.</summary>
public enum ListedStatus
{
    /// <summary>The current value.</summary>
    Current,

    /// <summary>The legacy value.</summary>
    [Obsolete("Use Current.")]
    Legacy,
}

/// <summary>A class with obsolete members of every kind.</summary>
public class ObsoleteMembers
{
    /// <summary>An obsolete field.</summary>
    [Obsolete("field")]
    public int OldField;

    /// <summary>An obsolete method with a message.</summary>
    [Obsolete("old")]
    public void OldStuff()
    {
    }

    /// <summary>Gets or sets an obsolete property without a message.</summary>
    [Obsolete]
    public int Bare { get; set; }

    /// <summary>An obsolete event whose message needs C# string escapes.</summary>
    [Obsolete("Use \"Next\" \\ later.\nSee the guide.")]
    public event EventHandler? Escaped;

#if NET5_0_OR_GREATER
    /// <summary>An obsolete method with a diagnostic ID and a URL format.</summary>
    [Obsolete("Use Next.", DiagnosticId = "AM0001", UrlFormat = "https://example.com/{0}")]
    public void Diagnosed()
    {
    }
#endif

    /// <summary>A current method.</summary>
    public void Current() => Escaped?.Invoke(this, EventArgs.Empty);
}

/// <summary>A type with a required member, whose constructor carries the compiler's obsolete marker.</summary>
public class RequiredHolder
{
    /// <summary>Initializes a new instance of the <see cref="RequiredHolder"/> class.</summary>
    public RequiredHolder()
    {
    }

    /// <summary>Gets the required value.</summary>
    public required int Value { get; init; }
}

/// <summary>A ref struct, which carries the compiler's obsolete marker.</summary>
public ref struct ListedSpanHolder
{
    /// <summary>The value.</summary>
    public int Value;
}

#if NET10_0_OR_GREATER
/// <summary>The receiver of the obsolete extension members.</summary>
public class ListingReceiver
{
    /// <summary>Gets the value.</summary>
    public int Value { get; init; }
}

/// <summary>Extension members marked obsolete.</summary>
public static class ObsoleteExtensions
{
    /// <summary>Members for a listing receiver.</summary>
    /// <param name="receiver">The receiver.</param>
    extension(ListingReceiver receiver)
    {
        /// <summary>Gets the doubled value.</summary>
        [Obsolete("Use Twice.")]
        public int Doubled => receiver.Value * 2;

        /// <summary>Resets the receiver.</summary>
        [Obsolete]
        public void Reset()
        {
        }
    }
}
#endif

#pragma warning restore CS0612, CS0618

/// <summary>A class with indexer overloads that share the metadata name Item.</summary>
public class IndexerOverloads
{
    /// <summary>The text most recently stored through the key-and-position indexer.</summary>
    private string? _text;

    /// <summary>Gets the value at an index.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The index.</returns>
    public int this[int index] => index;

    /// <summary>Gets the number of indexes, a parameter type that differs from int only in punctuation.</summary>
    /// <param name="indexes">The indexes.</param>
    /// <returns>The count.</returns>
    public int this[int[] indexes] => indexes.Length;

    /// <summary>Gets or sets the text at a key and position.</summary>
    /// <param name="key">The key.</param>
    /// <param name="position">The position.</param>
    /// <returns>The stored text, or the key when no text was stored.</returns>
    public string this[string key, int position]
    {
        get => _text ?? key;
        set => _text = value;
    }
}

/// <summary>A class with a single indexer.</summary>
public class SingleIndexer
{
    /// <summary>Gets the value at a nullable key.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The key length.</returns>
    public int this[string? key] => key?.Length ?? 0;
}

/// <summary>
///     Links to <see cref="IndexerOverloads.this[int]"/>, <see cref="IndexerOverloads.this[int[]]"/>,
///     <see cref="IndexerOverloads.this[string, int]"/>, <see cref="SingleIndexer.this[string]"/>,
///     <see cref="ListedPoint.Deconstruct(out int, out int)"/>, and <see cref="ListedPoint.operator ==(ListedPoint, ListedPoint)"/>.
/// </summary>
public class ListingCrefHost
{
}
