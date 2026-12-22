using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using Xunit;

namespace ApiMark.Core.Tests;

/// <summary>Verifies <see cref="FileNameRules"/> escapes names exactly as the numbered naming rules state.</summary>
public class FileNameRulesTests
{
    /// <summary>Validates that a plain identifier is unchanged and reported as an identity name.</summary>
    /// <param name="name">The legal name.</param>
    [Theory]
    [InlineData("MyClass")]
    [InlineData("Foo-2")]
    [InlineData("Ns.Sub.Type")]
    [InlineData("caf\u00e9")]
    [InlineData(".ctor")]
    public void FileNameRules_Escape_LegalName_IsUnchangedAndNotTransformed(string name)
    {
        // Arrange / Act
        var result = FileNameRules.Escape(name, out var transformed);

        // Assert
        Assert.Equal(name, result);
        Assert.False(transformed);
    }

    /// <summary>Validates that structural braces are kept and mark the name as transformed.</summary>
    [Fact]
    public void FileNameRules_Escape_StructuralBraces_AreKeptAndTransformed()
    {
        // Arrange / Act
        var result = FileNameRules.Escape("IPair{int-string}.Get", out var transformed);

        // Assert
        Assert.Equal("IPair{int-string}.Get", result);
        Assert.True(transformed);
    }

    /// <summary>Validates that every illegal character becomes an underscore, without a hash.</summary>
    /// <param name="name">The raw name containing an illegal character.</param>
    /// <param name="expected">The expected escaped name.</param>
    [Theory]
    [InlineData("a:b", "a_b")]
    [InlineData("a\"b", "a_b")]
    [InlineData("a|b", "a_b")]
    [InlineData("a?b", "a_b")]
    [InlineData("a*b", "a_b")]
    [InlineData("a/b", "a_b")]
    [InlineData("a\\b", "a_b")]
    [InlineData("a\tb", "a_b")]
    [InlineData("a\u007Fb", "a_b")]
    [InlineData("int[]", "int__")]
    [InlineData("a b", "a_b")]
    [InlineData("a<b>", "a_b_")]
    [InlineData("a#b%c^d`e(f)", "a_b_c_d_e_f_")]
    public void FileNameRules_Escape_IllegalCharacter_BecomesUnderscore(string name, string expected)
    {
        // Arrange / Act
        var result = FileNameRules.Escape(name, out var transformed);

        // Assert
        Assert.Equal(expected, result);
        Assert.True(transformed);
        Assert.True(FileNameRules.IsLegalSegment(result));
    }

    /// <summary>Validates that a trailing dot is replaced.</summary>
    [Fact]
    public void FileNameRules_Escape_TrailingDot_IsReplaced()
    {
        // Arrange / Act
        var result = FileNameRules.Escape("Name.", out var transformed);

        // Assert
        Assert.Equal("Name_", result);
        Assert.True(transformed);
    }

    /// <summary>Validates that Windows reserved device names get an underscore suffix before the first dot.</summary>
    /// <param name="name">The reserved name.</param>
    /// <param name="expected">The expected escaped name.</param>
    [Theory]
    [InlineData("CON", "CON_")]
    [InlineData("aux", "aux_")]
    [InlineData("Com1", "Com1_")]
    [InlineData("LPT9", "LPT9_")]
    [InlineData("Con.Foo", "Con_.Foo")]
    [InlineData("COM\u00B2", "COM\u00B2_")]
    public void FileNameRules_Escape_ReservedDeviceName_GetsUnderscoreSuffix(string name, string expected)
    {
        // Arrange / Act
        var result = FileNameRules.Escape(name, out var transformed);

        // Assert
        Assert.Equal(expected, result);
        Assert.True(transformed);
        Assert.True(FileNameRules.IsLegalSegment(result));
    }

    /// <summary>Validates that an empty name becomes an underscore.</summary>
    [Fact]
    public void FileNameRules_Escape_EmptyName_ReturnsUnderscore()
    {
        // Arrange / Act
        var result = FileNameRules.Escape(string.Empty, out var transformed);

        // Assert
        Assert.Equal("_", result);
        Assert.True(transformed);
    }

    /// <summary>Validates that a name is normalized to Unicode form C.</summary>
    [Fact]
    public void FileNameRules_Escape_DecomposedName_IsNormalizedToFormC()
    {
        // Arrange
        var decomposed = "cafe\u0301";

        // Act
        var result = FileNameRules.Escape(decomposed, out var transformed);

        // Assert
        Assert.Equal("caf\u00e9", result);
        Assert.True(transformed);
    }

    /// <summary>Validates that an over-long name is truncated without splitting a surrogate pair.</summary>
    [Fact]
    public void FileNameRules_Escape_OverLongName_IsTruncated()
    {
        // Arrange
        var name = new string('a', FileNameRules.MaxNameLength - 1) + "\U0001F600" + "tail";

        // Act
        var result = FileNameRules.Escape(name, out var transformed);

        // Assert
        Assert.True(result.Length <= FileNameRules.MaxNameLength);
        Assert.Equal(new string('a', FileNameRules.MaxNameLength - 1), result);
        Assert.True(transformed);
    }

    /// <summary>
    ///     Validates that an over-long name whose truncation ends at a dot is still a legal segment: the dot
    ///     that truncation leaves at the end is replaced.
    /// </summary>
    /// <remarks>Regression test for a defect found by the property tests of this class.</remarks>
    [Fact]
    public void FileNameRules_Escape_DotAtTruncationBoundary_ReplacesTrailingDot()
    {
        // Arrange: a name whose last character after truncation is a dot
        var name = new string('a', FileNameRules.MaxNameLength - 1) + ".tail";

        // Act
        var result = FileNameRules.Escape(name, out var transformed);

        // Assert
        Assert.Equal(new string('a', FileNameRules.MaxNameLength - 1) + "_", result);
        Assert.True(FileNameRules.IsLegalSegment(result));
        Assert.True(transformed);
    }

    /// <summary>
    ///     Validates that a reserved device name of the longest length stays within the longest length after
    ///     its base name gets the underscore suffix, and stays a legal segment.
    /// </summary>
    /// <remarks>Regression test for a defect found by the property tests of this class.</remarks>
    [Fact]
    public void FileNameRules_Escape_LongestReservedName_StaysWithinMaxLength()
    {
        // Arrange: a reserved base name followed by a dot, filled to the longest length, ending in a dot once
        // the suffix pushes its last character out
        var name = "CON." + new string('x', FileNameRules.MaxNameLength - 6) + ".y";

        // Act
        var result = FileNameRules.Escape(name, out var transformed);

        // Assert
        Assert.Equal(FileNameRules.MaxNameLength, result.Length);
        Assert.Equal("CON_." + new string('x', FileNameRules.MaxNameLength - 6) + "_", result);
        Assert.True(FileNameRules.IsLegalSegment(result));
        Assert.True(transformed);
    }

    /// <summary>Validates that a null name is rejected.</summary>
    [Fact]
    public void FileNameRules_Escape_NullName_ThrowsArgumentNullException()
    {
        // Arrange / Act / Assert
        Assert.Throws<ArgumentNullException>(() => FileNameRules.Escape(null!, out _));
    }

    /// <summary>Validates that illegal names are reported as illegal.</summary>
    /// <param name="name">The illegal name.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("a<b")]
    [InlineData("a:b")]
    [InlineData("CON")]
    [InlineData("con.txt")]
    [InlineData("trailing.")]
    [InlineData("trailing ")]
    [InlineData("a\tb")]
    [InlineData("a b")]
    [InlineData("a[b")]
    [InlineData("a]b")]
    [InlineData("a(b")]
    [InlineData("a)b")]
    [InlineData("a#b")]
    [InlineData("a%b")]
    [InlineData("a^b")]
    [InlineData("a`b")]
    [InlineData("a>b")]
    [InlineData("a|b")]
    [InlineData("a?b")]
    [InlineData("a*b")]
    [InlineData("a\"b")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("a\u007Fb")]
    public void FileNameRules_IsLegalSegment_IllegalName_ReturnsFalse(string? name)
    {
        // Arrange / Act / Assert
        Assert.False(FileNameRules.IsLegalSegment(name));
    }

    /// <summary>
    ///     Validates that <see cref="FileNameRules.IsLegalSegment"/> and <see cref="FileNameRules.Escape"/>
    ///     share one character set: every character Escape replaces is illegal, and Escape output is legal.
    /// </summary>
    [Fact]
    public void FileNameRules_IsLegalSegment_EveryEscapedCharacter_IsIllegalAndEscapeOutputIsLegal()
    {
        for (var code = 0; code < 0x80; code++)
        {
            var c = (char)code;
            var name = "a" + c + "b";
            var escaped = FileNameRules.Escape(name, out _);

            Assert.True(FileNameRules.IsLegalSegment(escaped), $"Escape output for U+{code:X4} is not legal");
            if (c is not '{' and not '}' && escaped != name)
            {
                Assert.False(FileNameRules.IsLegalSegment(name), $"U+{code:X4} is replaced by Escape but legal");
            }
        }
    }

    /// <summary>Validates that legal names are reported as legal.</summary>
    /// <param name="name">The legal name.</param>
    [Theory]
    [InlineData("Foo")]
    [InlineData("Foo{2}")]
    [InlineData("IFoo{int}.Get")]
    [InlineData("CON_")]
    [InlineData("Console")]
    public void FileNameRules_IsLegalSegment_LegalName_ReturnsTrue(string name)
    {
        // Arrange / Act / Assert
        Assert.True(FileNameRules.IsLegalSegment(name));
    }

    // =========================================================================
    // Property tests: invariants checked over many generated inputs
    // =========================================================================

    /// <summary>The number of generated names each property test checks.</summary>
    private const int PropertyIterations = 1000;

    /// <summary>The number of generated names at the length limit each property test checks.</summary>
    private const int LongNameIterations = 300;

    /// <summary>
    ///     The fragments of generated raw names: reserved device names, dots, braces, every replaced character,
    ///     controls, and characters that Unicode normalization changes.
    /// </summary>
    private static readonly string[] NameFragments =
    [
        "CON", "con", "Prn", "aux", "NUL", "COM1", "com9", "LPT1", "COM\u00B9", "LPT\u00B3", "COM0", ".", "..", "...",
        " ", "{", "}", "{2}", "<", ">", ":", "\"", "|", "?", "*", "\\", "/", "[", "]", "(", ")", "#", "%", "^", "`",
        "\t", "\u007F", "\u0000", "a", "Z", "9", "-", "_", "\u00E9", "e\u0301", "\u1FEF", "\u212B", "\u65E5",
        "\U0001F600", "x.y", ".ctor",
    ];

    /// <summary>The fragments of generated legal names: characters that no rule changes, and dots inside the name.</summary>
    private static readonly string[] LegalFragments =
    [
        "a", "Z", "9", "-", "_", ".", "\u00E9", "\u65E5", "\U0001F600", "Con", "nul", "x.y", "COM1x", "LPT", "Type",
    ];

    /// <summary>The starts of generated names at the length limit: none, or a reserved device name with a dot.</summary>
    private static readonly string[] LongNameStarts = ["", "CON.", "con.", "COM1.", "nul.", "a."];

    /// <summary>The pieces placed at the length limit: dots, a surrogate pair, a space, and a decomposed letter.</summary>
    private static readonly string[] LimitPieces = [".", "\U0001F600", "..", " ", "a", "e\u0301", ".x"];

    /// <summary>
    ///     Validates, over generated names, including names at the length limit, that the escaped name is a
    ///     non-empty legal segment (no replaced character, no trailing dot or space, no reserved device base
    ///     name) of at most <see cref="FileNameRules.MaxNameLength"/> characters.
    /// </summary>
    [Fact]
    public void FileNameRules_Escape_RandomName_ReturnsLegalBoundedSegment()
    {
        // Arrange
        var random = new RandomText(181_009);

        foreach (var (iteration, name) in NextNames(random))
        {
            // Act
            var result = FileNameRules.Escape(name, out _);

            // Assert
            var input = random.Describe(iteration, name);
            Assert.True(result.Length > 0, $"An empty name for {input}");
            Assert.True(result.Length <= FileNameRules.MaxNameLength, $"A name of {result.Length} characters for {input}");
            Assert.True(FileNameRules.IsLegalSegment(result), $"The illegal segment \"{RandomText.Visible(result)}\" for {input}");
        }
    }

    /// <summary>
    ///     Validates, over generated names, that the transformed flag is set exactly when the escaped name
    ///     differs from the raw name or holds structural braces.
    /// </summary>
    [Fact]
    public void FileNameRules_Escape_RandomName_TransformedFlagMatchesChange()
    {
        // Arrange
        var random = new RandomText(181_010);

        foreach (var (iteration, name) in NextNames(random))
        {
            // Act
            var result = FileNameRules.Escape(name, out var transformed);

            // Assert
            var expected = result != name || name.Contains('{') || name.Contains('}');
            Assert.True(transformed == expected, $"Transformed is {transformed} for {random.Describe(iteration, name)}");
        }
    }

    /// <summary>
    ///     Validates, over generated names that are already legal segments in Unicode form C, without braces, and
    ///     within the length limit, that escaping keeps them unchanged and does not report them as transformed.
    /// </summary>
    [Fact]
    public void FileNameRules_Escape_RandomLegalName_IsUnchanged()
    {
        // Arrange
        var random = new RandomText(181_011);
        var checkedNames = 0;

        for (var iteration = 0; iteration < PropertyIterations; iteration++)
        {
            var name = random.NextString(LegalFragments, 12, fragmentPercent: 100);
            if (!FileNameRules.IsLegalSegment(name) || !name.IsNormalized() || name.Length > FileNameRules.MaxNameLength)
            {
                continue;
            }

            // Act
            var result = FileNameRules.Escape(name, out var transformed);

            // Assert
            var input = random.Describe(iteration, name);
            Assert.True(result == name, $"The legal name became \"{RandomText.Visible(result)}\" for {input}");
            Assert.False(transformed, $"A legal name reported as transformed for {input}");
            checkedNames++;
        }

        // Most generated names are legal, so the property was checked many times, not vacuously
        Assert.True(checkedNames > PropertyIterations / 2, $"Only {checkedNames} legal names were generated");
    }

    /// <summary>
    ///     Generates the raw names of the name properties: random names from the fragment pool, then names with a
    ///     chosen piece at the length limit.
    /// </summary>
    /// <param name="random">The generator.</param>
    /// <returns>Each iteration number and its name.</returns>
    private static IEnumerable<(int Iteration, string Name)> NextNames(RandomText random)
    {
        for (var iteration = 0; iteration < PropertyIterations; iteration++)
        {
            yield return (iteration, random.NextString(NameFragments, 10));
        }

        for (var iteration = 0; iteration < LongNameIterations; iteration++)
        {
            var position = FileNameRules.MaxNameLength + random.Next(-2, 2);
            var name = random.NextStringWithPieceAt(random.Pick(LongNameStarts), position, random.Pick(LimitPieces), NameFragments);
            yield return (PropertyIterations + iteration, name);
        }
    }
}
