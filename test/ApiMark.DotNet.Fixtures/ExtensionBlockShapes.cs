// C# 14 extension blocks need the .NET targets' language version; the netstandard2.0 target keeps C# 12
#if NET10_0_OR_GREATER
namespace ApiMark.DotNet.Fixtures.ExtensionBlocks;

/// <summary>A receiver type that the extension blocks of <see cref="ExtensionBlockShapes"/> extend.</summary>
public class ExtensionReceiver
{
    /// <summary>Gets or sets the stored value.</summary>
    public int Value { get; set; }
}

/// <summary>
///     Extension members declared in C# 14 extension blocks, next to classic extension methods, covering
///     every block shape: properties, methods, static members, operators, generic and constrained blocks,
///     nullable, unnamed, and <c>ref</c> receivers, two blocks that share a receiver type, and same-named
///     members in blocks with different receivers.
/// </summary>
public static class ExtensionBlockShapes
{
    /// <summary>Members for an <see cref="ExtensionReceiver"/>.</summary>
    /// <param name="receiver">The extended receiver.</param>
    extension(ExtensionReceiver receiver)
    {
        /// <summary>Gets twice the receiver's value.</summary>
        public int Doubled => receiver.Value * 2;

        /// <summary>Gets or sets the receiver's value through an extension property.</summary>
        public int Stored
        {
            get => receiver.Value;
            set => receiver.Value = value;
        }

        /// <summary>Gets an empty receiver.</summary>
        public static ExtensionReceiver Empty => new();

        /// <summary>Adds an amount to the receiver's value.</summary>
        /// <param name="amount">The amount to add.</param>
        /// <returns>The new value.</returns>
        public int Add(int amount) => receiver.Value += amount;

        /// <summary>Creates a receiver with a value.</summary>
        /// <param name="value">The initial value.</param>
        /// <returns>The new receiver.</returns>
        public static ExtensionReceiver Create(int value) => new() { Value = value };

        /// <summary>Describes the receiver; see <see cref="extension(ExtensionReceiver).Doubled"/>.</summary>
        /// <returns>A description of the receiver.</returns>
        public string Describe() => $"Receiver {receiver.Value}";

        /// <summary>Adds two receivers.</summary>
        /// <param name="left">The first receiver.</param>
        /// <param name="right">The second receiver.</param>
        /// <returns>A receiver holding the sum of both values.</returns>
        public static ExtensionReceiver operator +(ExtensionReceiver left, ExtensionReceiver right) =>
            new() { Value = left.Value + right.Value };

        /// <summary>Adds an amount to the receiver in place.</summary>
        /// <param name="amount">The amount to add.</param>
        public void operator +=(int amount) => receiver.Value += amount;

        /// <summary>An internal extension method, documented only at the All visibility tier.</summary>
        /// <returns>The receiver's value.</returns>
        internal int Hidden() => receiver.Value;
    }

    /// <summary>Members for any sequence.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="source">The extended sequence.</param>
    extension<T>(IEnumerable<T> source)
    {
        /// <summary>Gets whether the sequence has no elements.</summary>
        public bool IsEmpty => !source.Any();

        /// <summary>Gets an empty sequence.</summary>
        public static IEnumerable<T> Nothing => [];

        /// <summary>Projects every element of the sequence.</summary>
        /// <typeparam name="TResult">The result type.</typeparam>
        /// <param name="selector">The projection.</param>
        /// <returns>The projected sequence.</returns>
        public IEnumerable<TResult> Project<TResult>(Func<T, TResult> selector) => source.Select(selector);

        /// <summary>Returns the first element, or a fallback of a derived type.</summary>
        /// <typeparam name="TOther">The fallback type, derived from the element type.</typeparam>
        /// <param name="fallback">The value used when the sequence is empty.</param>
        /// <returns>The first element or <paramref name="fallback"/>.</returns>
        public T FirstOr<TOther>(TOther fallback)
            where TOther : T => source.Any() ? source.First() : fallback;
    }

    /// <summary>Members for any sequence, with another type-parameter name.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <param name="items">The extended items.</param>
    extension<TItem>(IEnumerable<TItem> items)
    {
        /// <summary>Returns the first item, or the default value.</summary>
        /// <returns>The first item, or the default value when there is none.</returns>
        public TItem? FirstOrNone() => items.FirstOrDefault();
    }

    /// <summary>Members for lists of reference types.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="list">The extended list.</param>
    extension<T>(List<T> list)
        where T : class
    {
        /// <summary>Returns the last element, or <see langword="null"/> when the list is empty.</summary>
        /// <returns>The last element, or <see langword="null"/>.</returns>
        public T? LastOrNull() => list.Count == 0 ? null : list[^1];
    }

    /// <summary>Members for a string that may be <see langword="null"/>.</summary>
    /// <param name="text">The extended text.</param>
    extension(string? text)
    {
        /// <summary>Gets whether the text is <see langword="null"/> or empty.</summary>
        public bool IsBlank => string.IsNullOrEmpty(text);

        /// <summary>Gets the length of the text, or zero when it is <see langword="null"/>.</summary>
        public int Size => text?.Length ?? 0;

        /// <summary>Repeats the text twice.</summary>
        /// <returns>The text followed by itself.</returns>
        public string Twice() => text + text;
    }

    /// <summary>Static members for <see cref="ExtensionReceiver"/>.</summary>
    extension(ExtensionReceiver)
    {
        /// <summary>Creates a receiver with the default value.</summary>
        /// <returns>The new receiver.</returns>
        public static ExtensionReceiver CreateDefault() => new();
    }

    /// <summary>More members for an <see cref="ExtensionReceiver"/>.</summary>
    /// <param name="other">The extended receiver.</param>
    extension(ExtensionReceiver other)
    {
        /// <summary>Resets the receiver's value to zero.</summary>
        public void Reset() => other.Value = 0;

#pragma warning disable CS1591 // Intentionally undocumented: the coverage check must report it.
        public int Undocumented() => other.Value;
#pragma warning restore CS1591
    }

    /// <summary>Members for an integer variable.</summary>
    /// <param name="number">The extended variable.</param>
    extension(ref int number)
    {
        /// <summary>Increments the variable.</summary>
        public void Increment() => number++;

        /// <summary>Gets the variable's value, as a size named like the text's size.</summary>
        public int Size => number;

        /// <summary>Doubles the variable's value.</summary>
        /// <returns>Twice the variable's value.</returns>
        public int Twice() => number * 2;
    }

    /// <summary>Returns the receiver's value; a classic extension method.</summary>
    /// <param name="receiver">The receiver.</param>
    /// <returns>The receiver's value.</returns>
    public static int Classic(this ExtensionReceiver receiver) => receiver.Value;

    /// <summary>Describes the receiver with a prefix; a classic extension method named like a block member.</summary>
    /// <param name="receiver">The receiver.</param>
    /// <param name="prefix">The text placed before the description.</param>
    /// <returns>The prefixed description.</returns>
    public static string Describe(this ExtensionReceiver receiver, string prefix) => $"{prefix} {receiver.Value}";
}

/// <summary>
///     Refers to the extension members of <see cref="ExtensionBlockShapes"/>: the method
///     <see cref="ExtensionBlockShapes.extension(ExtensionReceiver).Add(int)"/>, the property
///     <see cref="ExtensionBlockShapes.extension(ExtensionReceiver).Doubled"/>, and the implementation methods
///     <see cref="ExtensionBlockShapes.Add(ExtensionReceiver, int)"/> and
///     <see cref="ExtensionBlockShapes.get_Doubled(ExtensionReceiver)"/>; and the same-named properties
///     <see cref="ExtensionBlockShapes.extension(string).Size"/> and
///     <see cref="ExtensionBlockShapes.extension(ref int).Size"/>.
/// </summary>
public class ExtensionCrefConsumer
{
}
#endif
