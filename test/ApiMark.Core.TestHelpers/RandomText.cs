using System.Globalization;
using System.Text;

namespace ApiMark.Core.TestHelpers;

/// <summary>
///     A seeded, deterministic generator of hostile text for the property tests of the Core units.
/// </summary>
/// <remarks>
///     <para>
///         Property tests check an invariant over many generated inputs instead of a few hand-picked ones. The
///         inputs must be reproducible, so every instance is built from a fixed seed: <see cref="Random(int)"/>
///         with a seed uses the same legacy algorithm on every .NET version, so a failure reported with its seed
///         and iteration (see <see cref="Describe"/>) reproduces exactly. No property-testing package is used:
///         the invariants are about strings, which this class builds from fragment pools that hit the edge cases
///         of the unit under test and from random Unicode scalar values.
///     </para>
///     <para>
///         Every string it returns is well-formed UTF-16 (it is built from whole <see cref="Rune"/> values and
///         whole fragments, and is never cut inside a surrogate pair), because the units under test document
///         their behavior for well-formed text. Not thread-safe; use one instance per test.
///     </para>
/// </remarks>
public sealed class RandomText
{
    /// <summary>The largest Unicode scalar value.</summary>
    private const int MaxCodePoint = 0x10FFFF;

    /// <summary>The first code point after the Basic Multilingual Plane.</summary>
    private const int FirstSupplementaryCodePoint = 0x10000;

    /// <summary>The percentage of random runes that are printable ASCII.</summary>
    private const int PrintableAsciiPercent = 55;

    /// <summary>The percentage of random runes that are ASCII control or whitespace characters.</summary>
    private const int ControlPercent = 10;

    /// <summary>The percentage of random runes that are Latin-1 Supplement characters.</summary>
    private const int Latin1Percent = 10;

    /// <summary>The percentage of random runes from the rest of the Basic Multilingual Plane.</summary>
    private const int BmpPercent = 15;

    /// <summary>The percentage of the filler of a long string that is plain letters rather than fragments.</summary>
    private const int FillerLetterPercent = 70;

    /// <summary>The largest number of parts in the tail after the piece of a long string.</summary>
    private const int MaxTailParts = 3;

    /// <summary>The generator all choices come from.</summary>
    private readonly Random _random;

    /// <summary>
    ///     Initializes a new instance of the <see cref="RandomText"/> class.
    /// </summary>
    /// <param name="seed">The seed; the same seed always gives the same sequence of values.</param>
    public RandomText(int seed)
    {
        Seed = seed;
        _random = new Random(seed);
    }

    /// <summary>Gets the seed the instance was built from, for failure messages.</summary>
    public int Seed { get; }

    /// <summary>
    ///     Returns a random integer in a range.
    /// </summary>
    /// <param name="minInclusive">The smallest value.</param>
    /// <param name="maxExclusive">One past the largest value; greater than <paramref name="minInclusive"/>.</param>
    /// <returns>The value.</returns>
    public int Next(int minInclusive, int maxExclusive) => _random.Next(minInclusive, maxExclusive);

    /// <summary>
    ///     Returns true with a given probability.
    /// </summary>
    /// <param name="percent">The probability, in percent (0 to 100).</param>
    /// <returns>True <paramref name="percent"/> times in a hundred, on average.</returns>
    public bool Chance(int percent) => _random.Next(100) < percent;

    /// <summary>
    ///     Picks one item of a list.
    /// </summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The items; not empty.</param>
    /// <returns>A random item.</returns>
    public T Pick<T>(IReadOnlyList<T> items) => items[_random.Next(items.Count)];

    /// <summary>
    ///     Returns a random line ending: <c>\n</c>, <c>\r\n</c>, or <c>\r</c>.
    /// </summary>
    /// <returns>The line ending.</returns>
    public string NextLineEnding() => Pick(LineEndings);

    /// <summary>
    ///     Returns a random Unicode scalar value, weighted toward the characters that markup and file systems
    ///     treat specially: mostly printable ASCII, then controls and whitespace, Latin-1, the rest of the Basic
    ///     Multilingual Plane, and supplementary characters (which need a surrogate pair).
    /// </summary>
    /// <returns>The character.</returns>
    public Rune NextRune()
    {
        var roll = _random.Next(100);
        if (roll < PrintableAsciiPercent)
        {
            return new Rune(_random.Next(0x20, 0x7F));
        }

        roll -= PrintableAsciiPercent;
        if (roll < ControlPercent)
        {
            return new Rune(Pick(ControlCharacters));
        }

        roll -= ControlPercent;
        if (roll < Latin1Percent)
        {
            return new Rune(_random.Next(0x80, 0x100));
        }

        roll -= Latin1Percent;
        if (roll < BmpPercent)
        {
            // Any scalar value of the Basic Multilingual Plane; the surrogate code points are not scalar values
            int value;
            do
            {
                value = _random.Next(0x100, FirstSupplementaryCodePoint);
            }
            while (!Rune.IsValid(value));

            return new Rune(value);
        }

        return new Rune(_random.Next(FirstSupplementaryCodePoint, MaxCodePoint + 1));
    }

    /// <summary>
    ///     Returns a string of up to a number of parts, each a fragment of a pool or a random character.
    /// </summary>
    /// <param name="fragments">The fragments to draw from; not empty.</param>
    /// <param name="maxParts">The largest number of parts; the string may be empty.</param>
    /// <param name="fragmentPercent">How often a part is a fragment rather than a random character, in percent.</param>
    /// <returns>The string.</returns>
    public string NextString(IReadOnlyList<string> fragments, int maxParts, int fragmentPercent = 60)
    {
        var builder = new StringBuilder();
        var parts = _random.Next(maxParts + 1);
        for (var part = 0; part < parts; part++)
        {
            if (Chance(fragmentPercent))
            {
                builder.Append(Pick(fragments));
            }
            else
            {
                builder.Append(NextRune().ToString());
            }
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Returns a long string with a chosen piece at an exact position, for the boundary cases of length
    ///     limits: <paramref name="start"/>, then filler up to <paramref name="position"/> UTF-16 code units,
    ///     then <paramref name="piece"/>, then a short random tail.
    /// </summary>
    /// <param name="start">The text the string starts with; shorter than <paramref name="position"/>.</param>
    /// <param name="position">The UTF-16 index at which <paramref name="piece"/> starts.</param>
    /// <param name="piece">The piece to place, such as a dot or a surrogate pair.</param>
    /// <param name="fragments">The fragments the filler and the tail draw from.</param>
    /// <returns>The string; <paramref name="piece"/> starts exactly at <paramref name="position"/>.</returns>
    public string NextStringWithPieceAt(string start, int position, string piece, IReadOnlyList<string> fragments)
    {
        // Fill with random parts, then cut back to the position without splitting a surrogate pair, and pad
        // with a letter where the cut removed one half of a pair
        var builder = new StringBuilder(start);
        while (builder.Length < position)
        {
            builder.Append(Chance(FillerLetterPercent) ? Pick(FillerLetters) : NextString(fragments, 1));
        }

        builder.Length = position;
        if (position > 0 && char.IsHighSurrogate(builder[position - 1]))
        {
            builder[position - 1] = 'a';
        }

        return builder.Append(piece).Append(NextString(fragments, MaxTailParts)).ToString();
    }

    /// <summary>
    ///     Describes a failing input for an assertion message: the seed, the iteration, and the input with
    ///     every character outside printable ASCII written as <c>\uXXXX</c>.
    /// </summary>
    /// <param name="iteration">The iteration that failed.</param>
    /// <param name="input">The input.</param>
    /// <returns>The description.</returns>
    public string Describe(int iteration, string input) =>
        $"seed {Seed}, iteration {iteration}, input \"{Visible(input)}\"";

    /// <summary>
    ///     Writes a string with every character outside printable ASCII as <c>\uXXXX</c>, and the backslash and
    ///     quote escaped, so that it can be pasted back into a C# string literal.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The visible form.</returns>
    public static string Visible(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c is '\\' or '"')
            {
                builder.Append('\\').Append(c);
            }
            else if (c is >= ' ' and < '\u007F')
            {
                builder.Append(c);
            }
            else
            {
                builder.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    /// <summary>The line endings that Markdown recognizes.</summary>
    private static readonly string[] LineEndings = ["\n", "\r\n", "\r"];

    /// <summary>The ASCII control and whitespace characters, including the line breaks and DEL.</summary>
    private static readonly int[] ControlCharacters = [0x00, 0x01, 0x07, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x1B, 0x1F, 0x7F];

    /// <summary>Plain letters for the filler of long strings.</summary>
    private static readonly string[] FillerLetters = ["a", "b", "Z", "x", "\u00E9", "\u65E5"];
}
