using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using Xunit;

namespace ApiMark.Core.Tests;

/// <summary>Verifies <see cref="LinkPath"/> computes relative link destinations with pure string arithmetic.</summary>
public class LinkPathTests
{
    /// <summary>Validates relative destinations between pages.</summary>
    /// <param name="from">The source directory.</param>
    /// <param name="target">The target path including extension.</param>
    /// <param name="expected">The expected relative destination.</param>
    [Theory]
    [InlineData("", "api.md", "api.md")]
    [InlineData("A", "api.md", "../api.md")]
    [InlineData("A/B", "api.md", "../../api.md")]
    [InlineData("A", "A/B.md", "B.md")]
    [InlineData("A/B", "A/B.md", "../B.md")]
    [InlineData("A/B", "A/C/D.md", "../C/D.md")]
    [InlineData("A", "A.md", "../A.md")]
    [InlineData("A/B", "A/B/C.md", "C.md")]
    public void LinkPath_Relative_Pages_ReturnsForwardSlashRelativePath(string from, string target, string expected)
    {
        // Arrange / Act / Assert
        Assert.Equal(expected, LinkPath.Relative(from, target));
    }

    /// <summary>Validates that every character that would break a Markdown link destination is encoded.</summary>
    /// <param name="raw">The raw destination.</param>
    /// <param name="expected">The expected encoded destination.</param>
    [Theory]
    [InlineData("a b", "a%20b")]
    [InlineData("a(b)", "a%28b%29")]
    [InlineData("a<b>", "a%3Cb%3E")]
    [InlineData("a#b", "a%23b")]
    [InlineData("a%b", "a%25b")]
    [InlineData("a?b", "a%3Fb")]
    [InlineData("A/B{2}/C.md", "A/B{2}/C.md")]
    [InlineData("../Foo.md", "../Foo.md")]
    public void LinkPath_Escape_LinkHostileCharacters_AreEncoded(string raw, string expected)
    {
        // Arrange / Act / Assert
        Assert.Equal(expected, LinkPath.Escape(raw));
    }

    /// <summary>
    ///     Validates the raw-input contract: a raw percent sign is encoded, so already encoded text is
    ///     encoded again (callers must pass raw registry names only), and the result decodes back to the input.
    /// </summary>
    [Fact]
    public void LinkPath_Escape_RawAndAlreadyEncodedInput_IsEncodedExactlyOncePerCall()
    {
        // Arrange
        const string raw = "dir/C#%20x.md";

        // Act
        var once = LinkPath.Escape(raw);
        var twice = LinkPath.Escape(once);

        // Assert
        Assert.Equal("dir/C%23%2520x.md", once);
        Assert.Equal(raw, Uri.UnescapeDataString(once));
        Assert.Equal("dir/C%2523%252520x.md", twice);
    }

    // =========================================================================
    // Property tests: invariants checked over many generated inputs
    // =========================================================================

    /// <summary>The number of generated inputs each property test checks.</summary>
    private const int PropertyIterations = 1000;

    /// <summary>
    ///     The fragments of generated raw destinations: every character the escape encodes, text that looks
    ///     already encoded, and the characters it keeps.
    /// </summary>
    private static readonly string[] DestinationFragments =
    [
        "%", "%25", "%2", "%20", "#", "?", " ", "(", ")", "<", ">", "/", ".", "..", "{", "}", "a", "Z", "\u00E9",
        "\U0001F600", "Page.md",
    ];

    /// <summary>A small pool of folder names, so that generated pages share folders.</summary>
    private static readonly string[] FolderNames = ["a", "b", "A", "Ns", "Ns.Sub", "x{2}", "api", ".ctor", "C#", "a b"];

    /// <summary>
    ///     Validates, over generated raw destinations, that the escaped destination holds none of the characters
    ///     that would end or reinterpret a Markdown link destination, decodes back to the raw destination, and
    ///     keeps every slash, dot, and brace.
    /// </summary>
    [Fact]
    public void LinkPath_Escape_RandomPath_RoundTripsWithoutLinkHostileCharacters()
    {
        // Arrange
        var random = new RandomText(181_012);

        for (var iteration = 0; iteration < PropertyIterations; iteration++)
        {
            var destination = random.NextString(DestinationFragments, 12);

            // Act
            var escaped = LinkPath.Escape(destination);

            // Assert
            var input = random.Describe(iteration, destination);
            Assert.True(escaped.AsSpan().IndexOfAny(" #?()<>") < 0, $"A link-hostile character in \"{escaped}\" for {input}");
            Assert.True(Uri.UnescapeDataString(escaped) == destination, $"The escape does not decode back for {input}");
            foreach (var kept in "/.{}")
            {
                Assert.True(escaped.Count(c => c == kept) == destination.Count(c => c == kept), $"'{kept}' was changed for {input}");
            }
        }
    }

    /// <summary>
    ///     Validates, over generated pages whose folder and file names are escaped by
    ///     <see cref="FileNameRules"/>, that the relative destination uses forward slashes only, has no empty
    ///     segment and no leading slash, and resolves from the source folder to the target page.
    /// </summary>
    [Fact]
    public void LinkPath_Relative_RandomPages_ResolvesToTarget()
    {
        // Arrange
        var random = new RandomText(181_013);

        for (var iteration = 0; iteration < PropertyIterations; iteration++)
        {
            var from = NextFolders(random);
            var target = NextFolders(random);
            target.Add(FileNameRules.Escape(random.Chance(50) ? random.Pick(FolderNames) : random.NextString(DestinationFragments, 3), out _) + ".md");

            // Act
            var relative = LinkPath.Relative(string.Join('/', from), string.Join('/', target));

            // Assert: walking the destination from the source folder reaches the target
            var input = random.Describe(iteration, string.Join('/', from) + " -> " + string.Join('/', target));
            Assert.False(relative.Contains('\\'), $"A backslash in \"{relative}\" for {input}");
            Assert.False(relative.StartsWith('/'), $"A leading slash in \"{relative}\" for {input}");
            var segments = relative.Split('/');
            Assert.True(segments.All(segment => segment.Length > 0), $"An empty segment in \"{relative}\" for {input}");
            var position = new List<string>(from);
            foreach (var segment in segments)
            {
                if (segment == "..")
                {
                    Assert.True(position.Count > 0, $"\"{relative}\" climbs above the root for {input}");
                    position.RemoveAt(position.Count - 1);
                }
                else
                {
                    position.Add(segment);
                }
            }

            Assert.True(position.SequenceEqual(target), $"\"{relative}\" does not resolve to the target for {input}");
        }
    }

    /// <summary>
    ///     Builds a list of folder names, each escaped by <see cref="FileNameRules"/> as the registry escapes
    ///     every name, so that no name is empty, <c>.</c>, or <c>..</c>; there may be none.
    /// </summary>
    /// <param name="random">The generator.</param>
    /// <returns>The folder names, outermost first.</returns>
    private static List<string> NextFolders(RandomText random) =>
        [.. Enumerable.Range(0, random.Next(0, 5))
            .Select(position => FileNameRules.Escape(random.Chance(80) ? random.Pick(FolderNames) : random.NextString(DestinationFragments, 3), out _))];
}
