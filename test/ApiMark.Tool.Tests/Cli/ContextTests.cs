using ApiMark.Core;
using ApiMark.Tool.Cli;
using DemaConsulting.FileScope;
using Xunit;

namespace ApiMark.Tool.Tests.Cli;

/// <summary>Unit tests for <see cref="Context"/>.</summary>
public sealed class ContextTests
{
    private static readonly string[] ResponseFileReferencePaths =
    [
        "--reference-paths",
        "/refs/One.dll",
        "--reference-paths",
        "/refs/Two.dll",
    ];

    private static readonly string[] ResponseFileBlankLines =
    [
        "",
        "--reference-paths",
        "   ",
        "/refs/One.dll",
        "",
    ];

    private static readonly string[] ResponseFileEscapedLibraryName =
    [
        "--library-name",
        "@@mylib",
    ];

    private static readonly string[] ResponseFileClangArgs =
    [
        "cpp",
        "--clang-arg",
        "--target=arm-none-eabi",
        "--clang-arg",
        "-Wall",
    ];

    /// <summary>
    ///     Validates that --version sets the Version property to true.
    /// </summary>
    [Fact]
    public void Context_Create_WithVersionFlag_SetsVersionTrue()
    {
        // Arrange: supply the long-form version flag
        var args = new[] { "--version" };

        // Act
        using var context = Context.Create(args);

        // Assert: Version property must be true
        Assert.True(context.Version);
    }

    /// <summary>
    ///     Validates that -v (short form) sets the Version property to true.
    /// </summary>
    [Fact]
    public void Context_Create_WithShortVersionFlag_SetsVersionTrue()
    {
        // Arrange: supply the short-form version flag
        var args = new[] { "-v" };

        // Act
        using var context = Context.Create(args);

        // Assert: Version property must be true
        Assert.True(context.Version);
    }

    /// <summary>
    ///     Validates that --help sets the Help property to true.
    /// </summary>
    [Fact]
    public void Context_Create_WithHelpFlag_SetsHelpTrue()
    {
        // Arrange: supply the long-form help flag
        var args = new[] { "--help" };

        // Act
        using var context = Context.Create(args);

        // Assert: Help property must be true
        Assert.True(context.Help);
    }

    /// <summary>
    ///     Validates that -? and -h (short forms) both set the Help property to true.
    /// </summary>
    [Theory]
    [InlineData("-?")]
    [InlineData("-h")]
    public void Context_Create_WithHelpShortFlags_SetHelpTrue(string flag)
    {
        // Arrange: supply one of the short-form help flags
        var args = new[] { flag };

        // Act
        using var context = Context.Create(args);

        // Assert: Help property must be true for all short-form variants
        Assert.True(context.Help);
    }

    /// <summary>
    ///     Validates that --silent sets the Silent property to true.
    /// </summary>
    [Fact]
    public void Context_Create_WithSilentFlag_SetsSilentTrue()
    {
        // Arrange: supply the silent flag
        var args = new[] { "--silent" };

        // Act
        using var context = Context.Create(args);

        // Assert: Silent property must be true
        Assert.True(context.Silent);
    }

    /// <summary>
    ///     Validates that --validate sets the Validate property to true.
    /// </summary>
    [Fact]
    public void Context_Create_WithValidateFlag_SetsValidateTrue()
    {
        // Arrange: supply the validate flag
        var args = new[] { "--validate" };

        // Act
        using var context = Context.Create(args);

        // Assert: Validate property must be true
        Assert.True(context.Validate);
    }

    /// <summary>
    ///     Validates that the first positional non-flag token is set as the Language property.
    /// </summary>
    [Fact]
    public void Context_Create_WithLanguageSubcommand_SetsLanguage()
    {
        // Arrange: supply a positional language subcommand token
        var args = new[] { "dotnet" };

        // Act
        using var context = Context.Create(args);

        // Assert: Language property must match the supplied token
        Assert.Equal("dotnet", context.Language);
    }

    /// <summary>
    ///     Validates that --assembly sets the Assembly property to the supplied path.
    /// </summary>
    [Fact]
    public void Context_Create_WithAssemblyOption_SetsAssemblyPath()
    {
        // Arrange: supply an assembly path
        var args = new[] { "--assembly", "my.dll" };

        // Act
        using var context = Context.Create(args);

        // Assert: Assembly property must match the supplied path
        Assert.Equal("my.dll", context.Assembly);
    }

    /// <summary>
    ///     Validates that --xml-doc sets the XmlDoc property to the supplied path.
    /// </summary>
    [Fact]
    public void Context_Create_WithXmlDocOption_SetsXmlDocPath()
    {
        // Arrange: supply an XML documentation file path
        var args = new[] { "--xml-doc", "my.xml" };

        // Act
        using var context = Context.Create(args);

        // Assert: XmlDoc property must match the supplied path
        Assert.Equal("my.xml", context.XmlDoc);
    }

    /// <summary>
    ///     Validates that --output sets the Output property to the supplied directory path.
    /// </summary>
    [Fact]
    public void Context_Create_WithOutputOption_SetsOutputPath()
    {
        // Arrange: supply an output directory path
        var args = new[] { "--output", "out/dir" };

        // Act
        using var context = Context.Create(args);

        // Assert: Output property must match the supplied path
        Assert.Equal("out/dir", context.Output);
    }

    /// <summary>
    ///     Validates that --visibility sets the Visibility property to the supplied value.
    /// </summary>
    [Fact]
    public void Context_Create_WithVisibilityOption_SetsVisibility()
    {
        // Arrange: supply a visibility value
        var args = new[] { "--visibility", "PublicAndProtected" };

        // Act
        using var context = Context.Create(args);

        // Assert: Visibility property must match the supplied value
        Assert.Equal("PublicAndProtected", context.Visibility);
    }

    /// <summary>
    ///     Validates that --include-obsolete sets the IncludeObsolete property to true.
    /// </summary>
    [Fact]
    public void Context_Create_WithIncludeObsoleteFlag_SetsIncludeObsoleteTrue()
    {
        // Arrange: supply the include-obsolete flag
        var args = new[] { "--include-obsolete" };

        // Act
        using var context = Context.Create(args);

        // Assert: IncludeObsolete property must be true
        Assert.True(context.IncludeObsolete);
    }

    /// <summary>
    ///     Validates that --depth sets the HeadingDepth property to the supplied integer value.
    /// </summary>
    [Fact]
    public void Context_Create_WithDepthOption_SetsHeadingDepth()
    {
        // Arrange: supply a heading depth value within the valid range
        var args = new[] { "--depth", "3" };

        // Act
        using var context = Context.Create(args);

        // Assert: HeadingDepth property must match the supplied value
        Assert.Equal(3, context.HeadingDepth);
    }

    /// <summary>
    ///     Validates that --title sets the Title property to the supplied text, and that Title is
    ///     null when the option is absent.
    /// </summary>
    [Fact]
    public void Context_Create_WithTitleOption_SetsTitle()
    {
        // Act: parse with and without --title
        using var withTitle = Context.Create(["--title", "Probe Reference"]);
        using var withoutTitle = Context.Create([]);

        // Assert: the text is stored as given, and absent means null (default heading)
        Assert.Equal("Probe Reference", withTitle.Title);
        Assert.Null(withoutTitle.Title);
    }

    /// <summary>
    ///     Validates that an empty or white-space --title value throws ArgumentException that points
    ///     the user at --no-title.
    /// </summary>
    /// <param name="value">The blank title value.</param>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Context_Create_WithBlankTitle_ThrowsArgumentException(string value)
    {
        // Act: give a blank title
        var exception = Assert.Throws<ArgumentException>(() => Context.Create(["--title", value]));

        // Assert: the message names the option and the alternative
        Assert.Equal("--title requires a non-empty title; use --no-title to omit the heading", exception.Message);
    }

    /// <summary>
    ///     Validates that --title without a value throws ArgumentException naming the option.
    /// </summary>
    [Fact]
    public void Context_Create_WithTitleMissingValue_ThrowsArgumentException()
    {
        // Act: --title at the end of the arguments
        var exception = Assert.Throws<ArgumentException>(() => Context.Create(["--title"]));

        // Assert: the usual missing-value error is reported
        Assert.Equal("--title requires a title argument", exception.Message);
    }

    /// <summary>
    ///     Validates that the --no-title flag sets NoTitle, which defaults to false.
    /// </summary>
    [Fact]
    public void Context_Create_WithNoTitleFlag_SetsNoTitle()
    {
        // Act: parse with and without --no-title
        using var withFlag = Context.Create(["--no-title"]);
        using var withoutFlag = Context.Create([]);

        // Assert: the flag sets NoTitle; absent means false
        Assert.True(withFlag.NoTitle);
        Assert.False(withoutFlag.NoTitle);
    }

    /// <summary>
    ///     Validates that --no-title given in place of the value of another option is reported as a
    ///     missing value, so the new flag is one of the known options.
    /// </summary>
    [Fact]
    public void Context_Create_LogFollowedByNoTitle_ThrowsMissingValueError()
    {
        // Act: give --no-title where the log file name belongs
        var exception = Assert.Throws<ArgumentException>(() => Context.Create(["--log", "--no-title"]));

        // Assert: the missing-value error names the option and the option that took its place
        Assert.Equal("--log requires a filename argument but got another flag '--no-title'", exception.Message);
    }

    /// <summary>
    ///     Validates that the --compact-members flag sets CompactMembers, which defaults to false.
    /// </summary>
    [Fact]
    public void Context_Create_WithCompactMembersFlag_SetsCompactMembers()
    {
        // Act: parse with and without --compact-members
        using var withFlag = Context.Create(["--compact-members"]);
        using var withoutFlag = Context.Create([]);

        // Assert: the flag sets CompactMembers; absent means false
        Assert.True(withFlag.CompactMembers);
        Assert.False(withoutFlag.CompactMembers);
    }

    /// <summary>
    ///     Validates that --compact-members given in place of the value of another option is reported
    ///     as a missing value, so the new flag is one of the known options.
    /// </summary>
    [Fact]
    public void Context_Create_LogFollowedByCompactMembers_ThrowsMissingValueError()
    {
        // Act: give --compact-members where the log file name belongs
        var exception = Assert.Throws<ArgumentException>(() => Context.Create(["--log", "--compact-members"]));

        // Assert: the missing-value error names the option and the option that took its place
        Assert.Equal("--log requires a filename argument but got another flag '--compact-members'", exception.Message);
    }

    /// <summary>
    ///     Validates that the --keep-stale-pages flag sets KeepStalePages, which defaults to false, and
    ///     that it is accepted after the language subcommand.
    /// </summary>
    [Fact]
    public void Context_Create_WithKeepStalePagesFlag_SetsKeepStalePages()
    {
        // Act: parse with and without --keep-stale-pages, also after a subcommand option
        using var withFlag = Context.Create(["--keep-stale-pages"]);
        using var afterSubcommand = Context.Create(["vhdl", "--source", "*.vhd", "--keep-stale-pages", "--output", "api"]);
        using var withoutFlag = Context.Create([]);

        // Assert: the flag sets KeepStalePages without taking a value; absent means false
        Assert.True(withFlag.KeepStalePages);
        Assert.True(afterSubcommand.KeepStalePages);
        Assert.Equal("api", afterSubcommand.Output);
        Assert.False(withoutFlag.KeepStalePages);
    }

    /// <summary>
    ///     Validates that --keep-stale-pages given in place of the value of another option is reported
    ///     as a missing value instead of being taken as the value.
    /// </summary>
    [Fact]
    public void Context_Create_LogFollowedByKeepStalePages_ThrowsMissingValueError()
    {
        // Act: give --keep-stale-pages where the log file name belongs
        var exception = Assert.Throws<ArgumentException>(() => Context.Create(["--log", "--keep-stale-pages"]));

        // Assert: the message names the flag that was given instead of a value
        Assert.Equal("--log requires a filename argument but got another flag '--keep-stale-pages'", exception.Message);
    }

    /// <summary>
    ///     Validates that --manifest-key sets ManifestKey as given, also after the language subcommand.
    /// </summary>
    [Fact]
    public void Context_Create_WithManifestKey_SetsManifestKey()
    {
        // Act: parse --manifest-key before and after a subcommand option
        using var beforeSubcommand = Context.Create(["--manifest-key", "Docs_v2"]);
        using var afterSubcommand = Context.Create(["vhdl", "--source", "*.vhd", "--manifest-key", "counter", "--output", "api"]);

        // Assert: the key is kept as given and the next option is still parsed
        Assert.Equal("Docs_v2", beforeSubcommand.ManifestKey);
        Assert.Equal("counter", afterSubcommand.ManifestKey);
        Assert.Equal("api", afterSubcommand.Output);
    }

    /// <summary>
    ///     Validates that repeated --page-list-peer options collect every folder as given, in order, also
    ///     after the language subcommand, and that PageListPeers is empty without the option.
    /// </summary>
    [Fact]
    public void Context_Create_PageListPeerOption_CollectsEveryFolder()
    {
        // Act: two peers around other options, and no peer
        using var withPeers = Context.Create(["--page-list-peer", "api", "vhdl", "--source", "*.vhd", "--page-list-peer", "-docs-", "--output", "out"]);
        using var withoutPeers = Context.Create(["vhdl", "--source", "*.vhd", "--output", "out"]);

        // Assert: the folders are kept as given, in order, and the next option is still parsed
        Assert.Equal(["api", "-docs-"], withPeers.PageListPeers);
        Assert.Equal("out", withPeers.Output);
        Assert.Empty(withoutPeers.PageListPeers);
    }

    /// <summary>
    ///     Validates that --page-list-peer without a value, or with another option of the tool in place of
    ///     the value, is a missing-value error, and that the option is never taken as another option's value.
    /// </summary>
    [Fact]
    public void Context_Create_PageListPeerWithoutValue_ReportsArgumentError()
    {
        // Act: no value, an option as the value, and the option as another option's value
        var missing = Assert.Throws<ArgumentException>(() => Context.Create(["--page-list-peer"]));
        var flag = Assert.Throws<ArgumentException>(() => Context.Create(["--page-list-peer", "--silent"]));
        var swallowed = Assert.Throws<ArgumentException>(() => Context.Create(["--log", "--page-list-peer", "api"]));

        // Assert: all three are missing-value errors
        Assert.Equal("--page-list-peer requires a directory path argument", missing.Message);
        Assert.Equal("--page-list-peer requires a directory path argument but got another flag '--silent'", flag.Message);
        Assert.Equal("--log requires a filename argument but got another flag '--page-list-peer'", swallowed.Message);
    }

    /// <summary>
    ///     Validates that a --page-list-peer that is the output folder (written with a trailing separator)
    ///     is an argument error naming the output folder, the peer, and the page list, raised before the
    ///     --log file is opened: neither the log nor its folder, which is the output folder, is created.
    /// </summary>
    [Fact]
    public void Context_Create_PageListPeerIsOutputFolder_ThrowsWithoutOpeningLog()
    {
        // Arrange: an output folder that does not exist yet, a log inside it, and a peer naming it
        using var scratch = ScratchDirectory.Create("context_peer_");
        var output = scratch.PathOf("api");
        var peer = output + Path.DirectorySeparatorChar;
        var logFile = Path.Join(output, "run.log");

        // Act
        var error = Assert.Throws<ArgumentException>(() => Context.Create(
            ["vhdl", "--source", "*.vhd", "--output", output, "--manifest-key", "Docs", "--page-list-peer", peer, "--log", logFile]));

        // Assert: one plain message naming both folders and the page list; nothing was created
        Assert.StartsWith($"the output folder '{output}' is also the folder '{peer}'", error.Message, StringComparison.Ordinal);
        Assert.Contains("'.apimark-manifest-docs'", error.Message, StringComparison.Ordinal);
        Assert.Null(error.ParamName);
        Assert.False(File.Exists(logFile));
        Assert.False(Directory.Exists(output));
    }

    /// <summary>
    ///     Validates that ManifestKey is null when --manifest-key is not given, so the plain page list is used.
    /// </summary>
    [Fact]
    public void Context_Create_WithoutManifestKey_ManifestKeyIsNull()
    {
        // Act: parse without --manifest-key
        using var context = Context.Create(["vhdl", "--source", "*.vhd", "--output", "api"]);

        // Assert: no key
        Assert.Null(context.ManifestKey);
    }

    /// <summary>
    ///     Validates that a --manifest-key value outside the safe key grammar is rejected with a message
    ///     that names the option, so a key can never name a file outside the output folder.
    /// </summary>
    /// <param name="key">The invalid key.</param>
    [Theory]
    [InlineData("a.b")]
    [InlineData("../x")]
    [InlineData("a/b")]
    [InlineData("-a")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void Context_Create_WithInvalidManifestKey_ThrowsArgumentException(string key)
    {
        // Act: parse the invalid key
        var exception = Assert.Throws<ArgumentException>(() => Context.Create(["--manifest-key", key]));

        // Assert: the message names the option and the rejected value
        Assert.Contains("--manifest-key", exception.Message, StringComparison.Ordinal);
        Assert.Contains($"'{key}'", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that --manifest-key given in place of the value of another option is reported as a
    ///     missing value, and that --manifest-key without a value is an error.
    /// </summary>
    [Fact]
    public void Context_Create_LogFollowedByManifestKey_ThrowsMissingValueError()
    {
        // Act: give --manifest-key where the log file name belongs, and --manifest-key with no value
        var swallowed = Assert.Throws<ArgumentException>(() => Context.Create(["--log", "--manifest-key", "x"]));
        var missing = Assert.Throws<ArgumentException>(() => Context.Create(["--manifest-key"]));

        // Assert: both are missing-value errors
        Assert.Equal("--log requires a filename argument but got another flag '--manifest-key'", swallowed.Message);
        Assert.Contains("--manifest-key requires", missing.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that --depth with a value outside the 1–6 range or a non-integer throws ArgumentException.
    /// </summary>
    [Theory]
    [InlineData("0")]
    [InlineData("7")]
    [InlineData("abc")]
    public void Context_Create_WithDepthOptionOutOfRange_ThrowsArgumentException(string value)
    {
        // Arrange: supply a heading depth value that is invalid (out of range or non-integer)
        var args = new[] { "--depth", value };

        // Act / Assert: invalid depth must throw ArgumentException
        Assert.Throws<ArgumentException>(() => Context.Create(args));
    }

    /// <summary>
    ///     Validates that --results and its alias --result both set the ResultsFile property.
    /// </summary>
    [Theory]
    [InlineData("--results")]
    [InlineData("--result")]
    public void Context_Create_WithResultsOption_SetsResultsFile(string flag)
    {
        // Arrange: supply a results file path using the specified flag variant
        var args = new[] { flag, "results.trx" };

        // Act
        using var context = Context.Create(args);

        // Assert: ResultsFile property must match the supplied path for both flag forms
        Assert.Equal("results.trx", context.ResultsFile);
    }

    /// <summary>
    ///     Validates that <c>--includes</c> with a single path sets the <see cref="Context.Includes"/>
    ///     property to a one-element array containing that path.
    /// </summary>
    [Fact]
    public void Context_Create_WithIncludesOption_SetsIncludes()
    {
        // Arrange: supply a single plain directory path via --includes
        var args = new[] { "--includes", "path/a" };

        // Act
        using var context = Context.Create(args);

        // Assert: Includes property must contain the single supplied path
        string[] expectedIncludes = ["path/a"];
        Assert.Equal(expectedIncludes, context.Includes);
    }

    /// <summary>
    ///     Validates that repeated <c>--includes</c> flags accumulate all paths in order.
    /// </summary>
    [Fact]
    public void Context_Create_WithRepeatedIncludesFlags_AccumulatesAllPathsInOrder()
    {
        // Arrange: three separate --includes flags, each with a plain path
        var args = new[] { "--includes", "path/a", "--includes", "path/b", "--includes", "path/c" };

        // Act
        using var context = Context.Create(args);

        // Assert: all three paths must appear in Includes in the supplied order
        string[] expectedIncludes = ["path/a", "path/b", "path/c"];
        Assert.Equal(expectedIncludes, context.Includes);
    }

    /// <summary>
    ///     Validates that <c>--exclude</c> with a single pattern sets the <see cref="Context.Excludes"/>
    ///     property to a one-element array containing that pattern.
    /// </summary>
    [Fact]
    public void Context_Create_WithExcludeOption_SetsExcludes()
    {
        // Arrange: supply a single wildcard pattern via --exclude
        var args = new[] { "--exclude", "Antlr4.*" };

        // Act
        using var context = Context.Create(args);

        // Assert: Excludes property must contain the single supplied pattern
        string[] expectedExcludes = ["Antlr4.*"];
        Assert.Equal(expectedExcludes, context.Excludes);
    }

    /// <summary>
    ///     Validates that repeated <c>--exclude</c> flags accumulate all patterns in order.
    /// </summary>
    [Fact]
    public void Context_Create_WithRepeatedExcludeFlags_AccumulatesAllPatternsInOrder()
    {
        // Arrange: three separate --exclude flags, each with a wildcard pattern
        var args = new[] { "--exclude", "Antlr4.*", "--exclude", "Foo.Bar", "--exclude", "*.Internal" };

        // Act
        using var context = Context.Create(args);

        // Assert: all three patterns must appear in Excludes in the supplied order
        string[] expectedExcludes = ["Antlr4.*", "Foo.Bar", "*.Internal"];
        Assert.Equal(expectedExcludes, context.Excludes);
    }

    /// <summary>
    ///     Validates that <c>--reference-paths</c> with a single path sets the
    ///     <see cref="Context.ReferencePaths"/> property to a one-element array containing that path.
    /// </summary>
    [Fact]
    public void Context_Create_WithReferencePathsOption_SetsReferencePaths()
    {
        // Arrange: supply a single reference assembly path via --reference-paths
        var args = new[] { "--reference-paths", "/refs/One.dll" };

        // Act
        using var context = Context.Create(args);

        // Assert: ReferencePaths property must contain the single supplied path
        string[] expectedReferencePaths = ["/refs/One.dll"];
        Assert.Equal(expectedReferencePaths, context.ReferencePaths);
    }

    /// <summary>
    ///     Validates that repeated <c>--external-link</c> flags accumulate Assembly=path entries.
    /// </summary>
    [Fact]
    public void Context_Create_WithExternalLinkOption_AccumulatesEntries()
    {
        // Arrange
        var args = new[] { "--external-link", "Lib.One=../One/api", "--external-link", "Lib.Two=https://example.com/api" };

        // Act
        using var context = Context.Create(args);

        // Assert
        string[] expected = ["Lib.One=../One/api", "Lib.Two=https://example.com/api"];
        Assert.Equal(expected, context.ExternalLinks);
    }

    /// <summary>
    ///     Validates that malformed <c>--external-link</c> values are rejected with a clear message.
    /// </summary>
    /// <param name="value">The malformed value.</param>
    [Theory]
    [InlineData("NoSeparator")]
    [InlineData("=path")]
    [InlineData("  =x")]
    [InlineData("Assembly=")]
    public void Context_Create_WithMalformedExternalLink_ThrowsArgumentException(string value)
    {
        // Act
        var ex = Assert.Throws<ArgumentException>(() => Context.Create(["--external-link", value]));

        // Assert
        Assert.Contains("--external-link", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that blank or whitespace-only <c>--external-link</c> values are skipped
    ///     (MSBuild semicolon-splitting can produce empty segments).
    /// </summary>
    /// <param name="blank">The blank value.</param>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Context_Create_WithBlankExternalLinkValue_SkipsEntry(string blank)
    {
        // Arrange
        var args = new[] { "--external-link", "Lib.One=../One", "--external-link", blank };

        // Act
        using var context = Context.Create(args);

        // Assert: only the non-blank entry is retained
        string[] expectedLinks = ["Lib.One=../One"];
        Assert.Equal(expectedLinks, context.ExternalLinks);
    }

    /// <summary>
    ///     Validates that <c>--external-link</c> without a following value throws.
    /// </summary>
    [Fact]
    public void Context_Create_WithExternalLinkMissingValue_ThrowsArgumentException()
    {
        // Act
        var ex = Assert.Throws<ArgumentException>(() => Context.Create(["--external-link"]));

        // Assert
        Assert.Contains("--external-link", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a flag token supplied as the <c>--external-link</c> value is rejected.
    /// </summary>
    [Fact]
    public void Context_Create_WithExternalLinkFlagAsValue_ThrowsArgumentException()
    {
        // Act
        string[] args = ["--external-link", "--silent"];
        var ex = Assert.Throws<ArgumentException>(() => Context.Create(args));

        // Assert
        Assert.Contains("--external-link", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that duplicate and case-differing assembly names are both retained by the
    ///     parser; resolution (last wins, case-insensitive) is the responsibility of the Program unit.
    /// </summary>
    [Fact]
    public void Context_Create_WithDuplicateAndCaseDifferingExternalLinks_RetainsAllEntriesInOrder()
    {
        // Arrange
        var args = new[] { "--external-link", "Lib=../a", "--external-link", "Lib=../b", "--external-link", "LIB=../c" };

        // Act
        using var context = Context.Create(args);

        // Assert
        string[] expectedLinks = ["Lib=../a", "Lib=../b", "LIB=../c"];
        Assert.Equal(expectedLinks, context.ExternalLinks);
    }

    /// <summary>
    ///     Validates that repeated <c>--reference-paths</c> flags accumulate all paths in order.
    /// </summary>
    [Fact]
    public void Context_Create_WithRepeatedReferencePathsFlags_AccumulatesAllPathsInOrder()
    {
        // Arrange: three separate --reference-paths flags, each with a path
        var args = new[]
        {
            "--reference-paths", "/refs/One.dll",
            "--reference-paths", "/refs/Two.dll",
            "--reference-paths", "/refs/Three.dll",
        };

        // Act
        using var context = Context.Create(args);

        // Assert: all three paths must appear in ReferencePaths in the supplied order
        string[] expectedReferencePaths = ["/refs/One.dll", "/refs/Two.dll", "/refs/Three.dll"];
        Assert.Equal(expectedReferencePaths, context.ReferencePaths);
    }

    /// <summary>
    ///     Validates that a whitespace-only <c>--reference-paths</c> value is silently skipped
    ///     rather than added to <see cref="Context.ReferencePaths"/>, since MSBuild's
    ///     semicolon-splitting of <c>ApiMarkReferencePaths</c> can realistically produce an empty
    ///     segment (e.g. a leading/trailing/double semicolon).
    /// </summary>
    [Fact]
    public void Context_Create_WithWhitespaceOnlyReferencePathsValue_DoesNotAddToReferencePaths()
    {
        // Arrange: a whitespace-only value alongside two real paths
        var args = new[]
        {
            "--reference-paths", "/refs/One.dll",
            "--reference-paths", "   ",
            "--reference-paths", "/refs/Two.dll",
        };

        // Act
        using var context = Context.Create(args);

        // Assert: only the two real paths appear; the whitespace-only value is skipped
        string[] expectedReferencePaths = ["/refs/One.dll", "/refs/Two.dll"];
        Assert.Equal(expectedReferencePaths, context.ReferencePaths);
    }

    /// <summary>
    ///     Validates that an empty-string <c>--reference-paths</c> value is silently skipped
    ///     rather than added to <see cref="Context.ReferencePaths"/>.
    /// </summary>
    [Fact]
    public void Context_Create_WithEmptyStringReferencePathsValue_DoesNotAddToReferencePaths()
    {
        // Arrange: an empty-string value as the only --reference-paths invocation
        var args = new[] { "--reference-paths", "" };

        // Act
        using var context = Context.Create(args);

        // Assert: no path is added
        Assert.Empty(context.ReferencePaths);
    }

    /// <summary>
    ///     Validates that an <c>@&lt;file&gt;</c> response-file token expands into multiple parsed
    ///     arguments, populating <see cref="Context.ReferencePaths"/> with every path listed in the
    ///     response file, in order.
    /// </summary>
    [Fact]
    public void Context_Create_WithResponseFileArgument_ExpandsIntoMultipleReferencePaths()
    {
        // Arrange: a response file containing two "--reference-paths"/path line pairs
        var responseFilePath = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(responseFilePath, ResponseFileReferencePaths);
            var args = new[] { $"@{responseFilePath}" };

            // Act
            using var context = Context.Create(args);

            // Assert: both reference paths from the response file are populated, in order
            string[] expectedReferencePaths = ["/refs/One.dll", "/refs/Two.dll"];
            Assert.Equal(expectedReferencePaths, context.ReferencePaths);
        }
        finally
        {
            File.Delete(responseFilePath);
        }
    }

    /// <summary>
    ///     Validates that blank lines in an <c>@&lt;file&gt;</c> response file are skipped rather
    ///     than producing empty/garbage arguments.
    /// </summary>
    [Fact]
    public void Context_Create_WithResponseFileContainingBlankLines_SkipsBlankLines()
    {
        // Arrange: a response file with blank lines interspersed between real arguments
        var responseFilePath = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(responseFilePath, ResponseFileBlankLines);
            var args = new[] { $"@{responseFilePath}" };

            // Act
            using var context = Context.Create(args);

            // Assert: the blank lines did not become spurious arguments; the single real path
            // is populated correctly
            string[] expectedReferencePaths = ["/refs/One.dll"];
            Assert.Equal(expectedReferencePaths, context.ReferencePaths);
        }
        finally
        {
            File.Delete(responseFilePath);
        }
    }

    /// <summary>
    ///     Validates that an <c>@&lt;file&gt;</c> response-file token pointing at a nonexistent
    ///     file produces a clear <see cref="ArgumentException"/> rather than a confusing downstream
    ///     failure.
    /// </summary>
    [Fact]
    public void Context_Create_WithResponseFileArgumentForMissingFile_ThrowsArgumentException()
    {
        // Arrange: a response-file token referencing a path that does not exist
        var missingPath = Path.Join(Path.GetTempPath(), "ApiMarkTest_" + Guid.NewGuid().ToString("N") + ".rsp");
        var args = new[] { $"@{missingPath}" };

        // Act / Assert: a clear, actionable ArgumentException naming the missing path is thrown
        var ex = Assert.Throws<ArgumentException>(() => Context.Create(args));
        Assert.Contains(missingPath, ex.Message);
    }

    /// <summary>
    ///     Validates that a value legitimately starting with a literal <c>@</c> (e.g. an
    ///     npm-scoped-style library name) can be passed unambiguously by escaping the leading
    ///     character as <c>@@</c>, rather than being misinterpreted as a response-file token.
    /// </summary>
    [Fact]
    public void Context_Create_WithEscapedAtSignArgument_PassesThroughLiteralValue()
    {
        // Arrange: a library-name value that itself starts with '@', escaped as "@@..."
        var args = new[] { "--library-name", "@@mylib" };

        // Act
        using var context = Context.Create(args);

        // Assert: the escape was stripped to a single literal leading '@', and no response-file
        // expansion (which would have thrown, since "@mylib" is not a real file) occurred
        Assert.Equal("@mylib", context.LibraryName);
    }

    /// <summary>
    ///     Validates that a line read from an expanded <c>@&lt;file&gt;</c> response file honors
    ///     the same <c>@@</c> literal-leading-<c>@</c> escape as a top-level argument, so a value
    ///     forwarded via a response file (e.g. by <c>ApiMarkTask</c>, which escapes its own
    ///     values before writing them to a generated response file) round-trips to the same
    ///     literal result whether it arrives directly on the command line or via a response file.
    /// </summary>
    [Fact]
    public void Context_Create_WithEscapedAtSignInResponseFileLine_PassesThroughLiteralValue()
    {
        // Arrange: a response file whose "--library-name" value line is escaped as "@@mylib"
        var responseFilePath = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(responseFilePath, ResponseFileEscapedLibraryName);
            var args = new[] { $"@{responseFilePath}" };

            // Act
            using var context = Context.Create(args);

            // Assert: the escape was stripped to a single literal leading '@' exactly as it would
            // be for a top-level "--library-name" "@@mylib" argument pair, not left as "@@mylib"
            // and not (mis)treated as a nested response-file reference
            Assert.Equal("@mylib", context.LibraryName);
        }
        finally
        {
            File.Delete(responseFilePath);
        }
    }

    /// <summary>
    ///     Validates that an empty argument array produces a Context with all default values.
    /// </summary>
    [Fact]
    public void Context_Create_WithNoArguments_HasDefaultValues()
    {
        // Arrange: supply an empty argument array
        var args = Array.Empty<string>();

        // Act
        using var context = Context.Create(args);

        // Assert: all properties must have their documented default values
        Assert.Multiple(
            () => Assert.False(context.Version),
            () => Assert.False(context.Help),
            () => Assert.False(context.Silent),
            () => Assert.False(context.Validate),
            () => Assert.Null(context.Language),
            () => Assert.Null(context.Assembly),
            () => Assert.Null(context.XmlDoc),
            () => Assert.Null(context.Output),
            () => Assert.Null(context.ResultsFile),
            () => Assert.Null(context.Visibility),
            () => Assert.False(context.IncludeObsolete),
            () => Assert.Equal(1, context.HeadingDepth),
            () => Assert.Empty(context.Includes),
            () => Assert.Empty(context.Excludes),
            () => Assert.Empty(context.ReferencePaths),
            () => Assert.Empty(context.ExternalLinks),
            () => Assert.Empty(context.ApiHeaders),
            () => Assert.Equal(0, context.ExitCode));
    }

    /// <summary>
    ///     Validates that an unknown flag throws ArgumentException.
    /// </summary>
    [Fact]
    public void Context_Create_WithUnknownFlag_ThrowsArgumentException()
    {
        // Arrange: supply a flag that is not recognized by the parser
        var args = new[] { "--not-a-flag" };

        // Act / Assert: unknown flag must throw ArgumentException
        Assert.Throws<ArgumentException>(() => Context.Create(args));
    }

    /// <summary>
    ///     Validates that calling WriteError sets ExitCode to 1.
    /// </summary>
    [Fact]
    public void Context_WriteError_SetsExitCodeToOne()
    {
        // Arrange: create a context with no arguments
        using var context = Context.Create([]);

        // Act: report an error through WriteError
        context.WriteError("oops");

        // Assert: ExitCode must be 1 after any error is reported
        Assert.Equal(1, context.ExitCode);
    }

    /// <summary>
    ///     Validates that --log opens the specified file and that output written
    ///     through WriteLine appears in the file after Dispose.
    /// </summary>
    [Fact]
    public void Context_Create_WithLogFile_OpensAndWritesToLog()
    {
        // Arrange: create a temporary file path for the log
        var tempPath = Path.Join(Path.GetTempPath(), Path.GetRandomFileName() + ".log");

        try
        {
            // Act: create context with --log, write a line, and dispose to flush
            using (var context = Context.Create(["--silent", "--log", tempPath]))
            {
                context.WriteLine("test output");
            }

            // Assert: the log file must exist and contain the written line
            Assert.True(File.Exists(tempPath), "Log file must be created");
            var content = File.ReadAllText(tempPath);
            Assert.Contains("test output", content);
        }
        finally
        {
            // Clean up the temporary log file regardless of test outcome
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    /// <summary>
    ///     Validates that all global flags can be parsed together in a single argument array.
    /// </summary>
    [Fact]
    public void Context_Cli_ParsesAllGlobalFlags()
    {
        // Arrange: supply all global flags in a single argument array
        var args = new[] { "--version", "--help", "--silent", "--validate" };

        // Act
        using var context = Context.Create(args);

        // Assert: all corresponding properties must be set
        Assert.Multiple(
            () => Assert.True(context.Version),
            () => Assert.True(context.Help),
            () => Assert.True(context.Silent),
            () => Assert.True(context.Validate));
    }

    /// <summary>
    ///     Validates that repeated <c>--includes</c> flags accumulate into the
    ///     <see cref="Context.Includes"/> array in order.
    /// </summary>
    [Fact]
    public void Context_Create_WithRepeatedIncludes_AccumulatesAllPaths()
    {
        // Arrange: supply --includes twice, each with one plain directory path
        var args = new[] { "--includes", "/usr/include", "--includes", "/opt/include" };

        // Act
        using var context = Context.Create(args);

        // Assert: both paths must appear in Includes in the order they were given
        Assert.Equal(["/usr/include", "/opt/include"], context.Includes);
        Assert.Empty(context.ApiHeaders);
    }

    /// <summary>
    ///     Validates that repeated <c>--api-headers</c> flags accumulate into the
    ///     <see cref="Context.ApiHeaders"/> array in order, preserving <c>!</c> exclusion patterns.
    /// </summary>
    [Fact]
    public void Context_Create_WithRepeatedApiHeaders_AccumulatesAllPatternsInOrder()
    {
        // Arrange: supply --api-headers three times to establish an include/exclude/re-include sequence
        var args = new[]
        {
            "--api-headers", "**/*",
            "--api-headers", "!**/detail/**",
            "--api-headers", "**/detail/public_api.h",
        };

        // Act
        using var context = Context.Create(args);

        // Assert: all three patterns must appear in ApiHeaders in the supplied order
        string[] expected = ["**/*", "!**/detail/**", "**/detail/public_api.h"];
        Assert.Equal(expected, context.ApiHeaders);
    }

    /// <summary>
    ///     Validates that a <c>!</c>-prefixed exclusion pattern is forwarded verbatim through
    ///     <c>--api-headers</c> without stripping the <c>!</c> prefix.
    /// </summary>
    [Fact]
    public void Context_Create_WithApiHeadersExclusionPattern_ForwardsVerbatim()
    {
        // Arrange: supply an exclusion pattern via --api-headers
        var args = new[] { "--api-headers", "!**/internal/**" };

        // Act
        using var context = Context.Create(args);

        // Assert: the '!' prefix must be preserved so CppGenerator can apply gitignore semantics
        Assert.Equal(["!**/internal/**"], context.ApiHeaders);
    }

    /// <summary>
    ///     Validates that <c>--includes</c> no longer accepts comma-separated lists and each
    ///     invocation appends exactly one plain directory path.
    /// </summary>
    [Fact]
    public void Context_Create_WithSingleInclude_SetsSinglePath()
    {
        // Arrange: supply a single plain directory path via --includes
        var args = new[] { "--includes", "/usr/include" };

        // Act
        using var context = Context.Create(args);

        // Assert: exactly one path must be in Includes with no ApiHeaders
        Assert.Equal(["/usr/include"], context.Includes);
        Assert.Empty(context.ApiHeaders);
    }

    /// <summary>
    ///     Validates that <see cref="Context"/> defaults <see cref="Context.ApiHeaders"/>
    ///     to an empty array when no <c>--api-headers</c> flags are supplied.
    /// </summary>
    [Fact]
    public void Context_Create_WithNoArguments_HasEmptyApiHeaders()
    {
        // Arrange: empty argument array
        var args = Array.Empty<string>();

        // Act
        using var context = Context.Create(args);

        // Assert: ApiHeaders must default to empty when not specified
        Assert.Empty(context.ApiHeaders);
    }

    /// <summary>
    ///     Validates that <c>--library-name</c> sets the <see cref="Context.LibraryName"/> property.
    /// </summary>
    [Fact]
    public void Context_Create_WithLibraryNameOption_SetsLibraryName()
    {
        // Arrange: supply a library name via --library-name
        var args = new[] { "--library-name", "MyAwesomeLib" };

        // Act
        using var context = Context.Create(args);

        // Assert: LibraryName property must match the supplied value
        Assert.Equal("MyAwesomeLib", context.LibraryName);
    }

    /// <summary>
    ///     Validates that <c>--library-description</c> sets the
    ///     <see cref="Context.LibraryDescription"/> property.
    /// </summary>
    [Fact]
    public void Context_Create_WithLibraryDescriptionOption_SetsLibraryDescription()
    {
        // Arrange: supply a description via --library-description
        var args = new[] { "--library-description", "A fast geometry library." };

        // Act
        using var context = Context.Create(args);

        // Assert: LibraryDescription property must match the supplied value
        Assert.Equal("A fast geometry library.", context.LibraryDescription);
    }

    /// <summary>
    ///     Validates that <c>--library-description-file</c> sets the
    ///     <see cref="Context.LibraryDescriptionFile"/> property to the path as given.
    /// </summary>
    [Fact]
    public void Context_Create_WithLibraryDescriptionFile_SetsProperty()
    {
        // Arrange: a relative path with a space
        var args = new[] { "--library-description-file", "docs/api landing.md" };

        // Act
        using var context = Context.Create(args);

        // Assert: the path is kept as given (it is resolved when the file is read)
        Assert.Equal("docs/api landing.md", context.LibraryDescriptionFile);
        Assert.Null(context.LibraryDescription);
    }

    /// <summary>
    ///     Validates that <c>--library-description-file</c> without a value is an argument error, and
    ///     that it does not take another option as its value.
    /// </summary>
    [Fact]
    public void Context_Create_LibraryDescriptionFileWithoutValue_Throws()
    {
        // Act / Assert: no value at the end, and an option where the value should be
        Assert.Throws<ArgumentException>(() => Context.Create(["--library-description-file"]));
        Assert.Throws<ArgumentException>(() => Context.Create(["--library-description-file", "--silent"]));
    }

    /// <summary>
    ///     Validates that repeated <c>--namespace-doc</c> options are collected in order as given, that a
    ///     path may hold spaces, non-ASCII characters, and further <c>=</c>, and that a blank value is
    ///     skipped.
    /// </summary>
    [Fact]
    public void Context_Create_WithNamespaceDocs_Repeatable_CollectsEntries()
    {
        // Arrange
        string[] args =
        [
            "--namespace-doc", "Foo.Bar=docs/ns/Foo.Bar.md",
            "--namespace-doc", " ",
            "--namespace-doc", "foo::bar=docs/my docs/a=b ü.md",
        ];

        // Act
        using var context = Context.Create(args);

        // Assert
        Assert.Equal(["Foo.Bar=docs/ns/Foo.Bar.md", "foo::bar=docs/my docs/a=b ü.md"], context.NamespaceDocs);
    }

    /// <summary>
    ///     Validates that a <c>--namespace-doc</c> value without a namespace or a path, or without the
    ///     <c>=</c>, is an argument error naming the value.
    /// </summary>
    /// <param name="value">The malformed value.</param>
    [Theory]
    [InlineData("Foo.Bar")]
    [InlineData("=docs/a.md")]
    [InlineData("Foo.Bar=")]
    [InlineData(" =docs/a.md")]
    [InlineData("Foo.Bar=  ")]
    public void Context_Create_NamespaceDocMalformed_Throws(string value)
    {
        // Act
        var exception = Assert.Throws<ArgumentException>(() => Context.Create(["--namespace-doc", value]));

        // Assert
        Assert.Contains($"--namespace-doc requires a Namespace=path value but got '{value}'", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that mapping the same namespace twice, even with different paths and surrounding
    ///     spaces, is an argument error naming the namespace, and that namespaces differing only in case
    ///     are different namespaces.
    /// </summary>
    [Fact]
    public void Context_Create_NamespaceDocDuplicateNamespace_Throws()
    {
        // Act
        var exception = Assert.Throws<ArgumentException>(() =>
            Context.Create(["--namespace-doc", "Foo.Bar=a.md", "--namespace-doc", " Foo.Bar =b.md"]));
        using var caseContext = Context.Create(["--namespace-doc", "Foo.Bar=a.md", "--namespace-doc", "foo.bar=b.md"]);

        // Assert
        Assert.Contains("--namespace-doc maps namespace 'Foo.Bar' more than once", exception.Message, StringComparison.Ordinal);
        Assert.Equal(2, caseContext.NamespaceDocs.Length);
    }

    /// <summary>
    ///     Validates that <c>--namespace-doc</c> without a value is an argument error, and that it does
    ///     not take another option as its value.
    /// </summary>
    [Fact]
    public void Context_Create_NamespaceDocWithoutValue_Throws()
    {
        // Act / Assert
        Assert.Throws<ArgumentException>(() => Context.Create(["--namespace-doc"]));
        Assert.Throws<ArgumentException>(() => Context.Create(["--namespace-doc", "--silent"]));
    }

    /// <summary>
    ///     Validates that <c>--defines</c> splits the comma-separated value and stores the
    ///     individual defines in the <see cref="Context.Defines"/> array.
    /// </summary>
    [Fact]
    public void Context_Create_WithDefinesOption_SetsDefines()
    {
        // Arrange: supply two comma-separated preprocessor defines
        var args = new[] { "--defines", "MYLIB_API=,NDEBUG" };

        // Act
        using var context = Context.Create(args);

        // Assert: Defines array must contain each define as a separate entry
        Assert.Equal(["MYLIB_API=", "NDEBUG"], context.Defines);
    }

    /// <summary>
    ///     Validates that <c>--cpp-standard</c> sets the <see cref="Context.CppStandard"/> property.
    /// </summary>
    [Fact]
    public void Context_Create_WithCppStandardOption_SetsCppStandard()
    {
        // Arrange: supply a C++ standard via --cpp-standard
        var args = new[] { "--cpp-standard", "c++20" };

        // Act
        using var context = Context.Create(args);

        // Assert: CppStandard property must match the supplied value
        Assert.Equal("c++20", context.CppStandard);
    }

    /// <summary>
    ///     Validates that <c>--format gradual</c> sets <see cref="Context.Format"/> to
    ///     <see cref="OutputFormat.GradualDisclosure"/>.
    /// </summary>
    [Fact]
    public void Context_Create_WithFormatGradual_SetsGradualDisclosureFormat()
    {
        // Arrange
        var args = new[] { "--format", "gradual" };

        // Act
        using var context = Context.Create(args);

        // Assert
        Assert.Equal(OutputFormat.GradualDisclosure, context.Format);
    }

    /// <summary>
    ///     Validates that <c>--format single-file</c> sets <see cref="Context.Format"/> to
    ///     <see cref="OutputFormat.SingleFile"/>.
    /// </summary>
    [Fact]
    public void Context_Create_WithFormatSingleFile_SetsSingleFileFormat()
    {
        // Arrange
        var args = new[] { "--format", "single-file" };

        // Act
        using var context = Context.Create(args);

        // Assert
        Assert.Equal(OutputFormat.SingleFile, context.Format);
    }

    /// <summary>
    ///     Validates that the default <see cref="Context.Format"/> is
    ///     <see cref="OutputFormat.GradualDisclosure"/> when <c>--format</c> is not specified.
    /// </summary>
    [Fact]
    public void Context_Create_WithNoFormatOption_DefaultsToGradualDisclosure()
    {
        // Arrange: no --format argument
        var args = Array.Empty<string>();

        // Act
        using var context = Context.Create(args);

        // Assert: default must be GradualDisclosure
        Assert.Equal(OutputFormat.GradualDisclosure, context.Format);
    }

    /// <summary>
    ///     Validates that <c>--format</c> with an unrecognized value throws
    ///     <see cref="ArgumentException"/>.
    /// </summary>
    [Fact]
    public void Context_Create_WithInvalidFormat_ThrowsArgumentException()
    {
        // Arrange
        var args = new[] { "--format", "unknown-value" };

        // Act / Assert
        Assert.Throws<ArgumentException>(() => Context.Create(args));
    }

    /// <summary>
    ///     Validates that <c>--clang-path</c> sets the <see cref="Context.ClangPath"/> property
    ///     to the supplied path.
    /// </summary>
    [Fact]
    public void Context_Create_WithClangPathOption_SetsClangPath()
    {
        // Arrange: supply an explicit clang binary path
        var args = new[] { "--clang-path", "/usr/bin/clang" };

        // Act
        using var context = Context.Create(args);

        // Assert: ClangPath property must match the supplied path
        Assert.Equal("/usr/bin/clang", context.ClangPath);
    }

    /// <summary>
    ///     Validates that <c>--clang-timeout-ms</c> sets the
    ///     <see cref="Context.ClangTimeoutMilliseconds"/> property to the supplied value.
    /// </summary>
    [Fact]
    public void Context_Create_WithClangTimeoutMsOption_SetsClangTimeoutMilliseconds()
    {
        // Arrange
        var args = new[] { "--clang-timeout-ms", "300000" };

        // Act
        using var context = Context.Create(args);

        // Assert
        Assert.Equal(300000, context.ClangTimeoutMilliseconds);
    }

    /// <summary>
    ///     Validates that <see cref="Context.ClangTimeoutMilliseconds"/> is <see langword="null"/>
    ///     when <c>--clang-timeout-ms</c> is not supplied, so the tool falls back to its own
    ///     environment-variable/default resolution.
    /// </summary>
    [Fact]
    public void Context_Create_WithoutClangTimeoutMsOption_LeavesClangTimeoutMillisecondsNull()
    {
        // Arrange
        var args = Array.Empty<string>();

        // Act
        using var context = Context.Create(args);

        // Assert
        Assert.Null(context.ClangTimeoutMilliseconds);
    }

    /// <summary>
    ///     Validates that a <c>--clang-timeout-ms</c> value below the minimum (1000ms) throws
    ///     <see cref="ArgumentException"/>, rejecting almost-certainly-mistaken sub-second values.
    /// </summary>
    [Fact]
    public void Context_Create_WithClangTimeoutMsOptionBelowMinimum_ThrowsArgumentException()
    {
        // Arrange
        var args = new[] { "--clang-timeout-ms", "500" };

        // Act / Assert
        Assert.Throws<ArgumentException>(() => Context.Create(args));
    }

    /// <summary>
    ///     Validates that repeated <c>--clang-arg</c> options are collected into
    ///     <see cref="Context.ClangArgs"/> in command-line order.
    /// </summary>
    [Fact]
    public void Context_Create_WithClangArgOptions_CollectsValuesInOrder()
    {
        // Arrange: three clang arguments interleaved with another option
        var args = new[] { "cpp", "--clang-arg", "-std=c++20", "--output", "out", "--clang-arg", "-DA=1", "--clang-arg", "-DB=2" };

        // Act
        using var context = Context.Create(args);

        // Assert: every value is kept verbatim, in the order given
        Assert.Equal(new[] { "-std=c++20", "-DA=1", "-DB=2" }, context.ClangArgs);
    }

    /// <summary>
    ///     Validates that <c>--clang-arg</c> accepts values that start with <c>-</c>, such as
    ///     <c>--target=arm-none-eabi</c>, as long as they are not options of the tool.
    /// </summary>
    [Fact]
    public void Context_Create_WithDashPrefixedClangArg_AcceptsValue()
    {
        // Arrange
        var args = new[] { "cpp", "--clang-arg", "--target=arm-none-eabi", "--clang-arg", "-Wall", "--clang-arg", "-Wno-everything" };

        // Act
        using var context = Context.Create(args);

        // Assert
        Assert.Equal(new[] { "--target=arm-none-eabi", "-Wall", "-Wno-everything" }, context.ClangArgs);
    }

    /// <summary>Validates that <see cref="Context.ClangArgs"/> is empty when <c>--clang-arg</c> is not supplied.</summary>
    [Fact]
    public void Context_Create_WithoutClangArgOption_LeavesClangArgsEmpty()
    {
        // Arrange
        var args = new[] { "cpp", "--output", "out" };

        // Act
        using var context = Context.Create(args);

        // Assert
        Assert.Empty(context.ClangArgs);
    }

    /// <summary>Validates that <c>--clang-arg</c> without a value throws <see cref="ArgumentException"/>.</summary>
    [Fact]
    public void Context_Create_ClangArgWithoutValue_ThrowsArgumentException()
    {
        // Arrange
        var args = new[] { "cpp", "--clang-arg" };

        // Act / Assert
        var ex = Assert.Throws<ArgumentException>(() => Context.Create(args));
        Assert.Contains("--clang-arg requires a clang argument", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a tool option in place of the <c>--clang-arg</c> value is reported as a
    ///     missing value rather than passed to clang.
    /// </summary>
    [Fact]
    public void Context_Create_ClangArgFollowedByToolOption_ThrowsMissingValueError()
    {
        // Arrange
        var args = new[] { "cpp", "--clang-arg", "--output", "out" };

        // Act / Assert
        var ex = Assert.Throws<ArgumentException>(() => Context.Create(args));
        Assert.Contains("got another flag '--output'", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that <c>--clang-arg</c> values read from an <c>@&lt;file&gt;</c> response file,
    ///     as the MSBuild task writes them, keep their leading dashes and order.
    /// </summary>
    [Fact]
    public void Context_Create_ClangArgsFromResponseFile_CollectsDashPrefixedValues()
    {
        // Arrange: a response file with one argument per line
        var responseFilePath = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(responseFilePath, ResponseFileClangArgs);
            var args = new[] { $"@{responseFilePath}" };

            // Act
            using var context = Context.Create(args);

            // Assert
            Assert.Equal(new[] { "--target=arm-none-eabi", "-Wall" }, context.ClangArgs);
        }
        finally
        {
            File.Delete(responseFilePath);
        }
    }

    /// <summary>
    ///     Validates that a single --source flag sets the Sources array.
    /// </summary>
    [Fact]
    public void Context_Create_WithSourceOption_SetsSources()
    {
        // Arrange
        var args = new[] { "--source", "src/**/*.vhd" };

        // Act
        using var context = Context.Create(args);

        // Assert
        Assert.Equal(["src/**/*.vhd"], context.Sources);
    }

    /// <summary>
    ///     Validates that repeated --source flags accumulate all patterns in order.
    /// </summary>
    [Fact]
    public void Context_Create_WithRepeatedSource_AccumulatesAllPaths()
    {
        // Arrange
        var args = new[] { "--source", "src/**/*.vhd", "--source", "src/**/*.vhdl" };

        // Act
        using var context = Context.Create(args);

        // Assert
        Assert.Equal(["src/**/*.vhd", "src/**/*.vhdl"], context.Sources);
    }

    /// <summary>
    ///     Validates that a --source flag with a ! exclusion prefix is forwarded verbatim.
    /// </summary>
    [Fact]
    public void Context_Create_WithSourceExclusionPattern_ForwardsVerbatim()
    {
        // Arrange
        var args = new[] { "--source", "src/**/*.vhd", "--source", "!src/tb/**/*.vhd" };

        // Act
        using var context = Context.Create(args);

        // Assert
        Assert.Equal(["src/**/*.vhd", "!src/tb/**/*.vhd"], context.Sources);
    }

    /// <summary>
    ///     Validates that output written through <see cref="Context.WriteError"/> is also
    ///     captured in the log file when <c>--log</c> is specified.
    /// </summary>
    [Fact]
    public void Context_OpenLogFile_ErrorOutputAlsoWrittenToLog()
    {
        // Arrange: create a temporary file path for the log
        var tempPath = Path.Join(Path.GetTempPath(), Path.GetRandomFileName() + ".log");

        try
        {
            // Act: create context with --log, write an error message, and dispose to flush
            using (var context = Context.Create(["--silent", "--log", tempPath]))
            {
                context.WriteError("test error output");
            }

            // Assert: the log file must exist and contain the error message
            Assert.True(File.Exists(tempPath), "Log file must be created");
            var content = File.ReadAllText(tempPath);
            Assert.Contains("test error output", content);
        }
        finally
        {
            // Clean up the temporary log file regardless of test outcome
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    /// <summary>
    ///     Validates that <c>--depth 4</c> is accepted by <see cref="Context"/> because
    ///     the valid range is 1–6; format-specific constraints are enforced downstream.
    /// </summary>
    [Fact]
    public void Context_Create_WithDepth4_SetsHeadingDepth()
    {
        // Arrange: supply --depth 4 — this is within the 1–6 range accepted by Context
        var args = new[] { "--depth", "4" };

        // Act
        using var context = Context.Create(args);

        // Assert: depth 4 is valid in Context and must be stored without error
        Assert.Equal(4, context.HeadingDepth);
    }

    /// <summary>
    ///     Validates that <c>--depth 6</c> is accepted by <see cref="Context"/> because 6
    ///     is the upper bound of valid ATX heading levels in Markdown (H1–H6).
    /// </summary>
    [Fact]
    public void Context_Create_WithDepth6_SetsHeadingDepth()
    {
        // Arrange: supply --depth 6 — the maximum value in the 1–6 first-principles range
        var args = new[] { "--depth", "6" };

        // Act
        using var context = Context.Create(args);

        // Assert: depth 6 is the upper boundary and must be stored without error
        Assert.Equal(6, context.HeadingDepth);
    }

    /// <summary>
    ///     Validates that <c>--depth 3</c> with <c>--format single-file</c> is accepted
    ///     (boundary value must not be rejected).
    /// </summary>
    [Fact]
    public void Context_Create_WithDepth3AndSingleFileFormat_Succeeds()
    {
        // Arrange: supply depth at the boundary value alongside single-file format
        var args = new[] { "--format", "single-file", "--depth", "3" };

        // Act
        using var context = Context.Create(args);

        // Assert: depth 3 is valid for single-file and both properties must be set
        Assert.Equal(3, context.HeadingDepth);
        Assert.Equal(OutputFormat.SingleFile, context.Format);
    }

    /// <summary>
    ///     Validates that supplying a flag token (starting with <c>'-'</c>) as the value
    ///     of <c>--output</c> throws <see cref="ArgumentException"/>.
    /// </summary>
    [Fact]
    public void Context_Create_WithFlagValueForOutput_ThrowsArgumentException()
    {
        // Arrange: supply a flag token as the --output value — the parser must reject it
        // rather than silently consuming the flag as a path string
        var args = new[] { "dotnet", "--output", "--silent" };

        // Act / Assert: a flag token supplied as an option value must throw ArgumentException
        Assert.Throws<ArgumentException>(() => Context.Create(args));
    }

    /// <summary>
    ///     Validates that supplying a flag token (starting with <c>'-'</c>) as the value
    ///     of <c>--log</c> throws <see cref="ArgumentException"/>.
    /// </summary>
    [Fact]
    public void Context_Create_WithFlagValueForLog_ThrowsArgumentException()
    {
        // Arrange: supply a flag token as the --log value — the parser must reject it
        // rather than silently consuming the flag as a filename string
        var args = new[] { "--log", "--silent" };

        // Act / Assert: a flag token supplied as an option value must throw ArgumentException
        Assert.Throws<ArgumentException>(() => Context.Create(args));
    }

    /// <summary>
    ///     Validates that <c>--enforce-docs</c> sets the <see cref="Context.EnforceDocs"/>
    ///     property to the supplied value.
    /// </summary>
    [Fact]
    public void Context_Create_WithEnforceDocsOption_SetsEnforceDocs()
    {
        // Arrange: supply an enforcement visibility value
        var args = new[] { "--enforce-docs", "PublicAndProtected" };

        // Act
        using var context = Context.Create(args);

        // Assert: EnforceDocs property must match the supplied value
        Assert.Equal("PublicAndProtected", context.EnforceDocs);
    }

    /// <summary>
    ///     Validates that <see cref="Context.EnforceDocs"/> is <see langword="null"/> when
    ///     <c>--enforce-docs</c> is never supplied, i.e. enforcement is disabled by default.
    /// </summary>
    [Fact]
    public void Context_Create_WithoutEnforceDocsOption_LeavesEnforceDocsNull()
    {
        // Arrange: no --enforce-docs flag supplied
        var args = new[] { "dotnet" };

        // Act
        using var context = Context.Create(args);

        // Assert: EnforceDocs must remain unset (enforcement disabled)
        Assert.Null(context.EnforceDocs);
    }

    /// <summary>
    ///     Validates that <c>--enforce-docs-severity</c> sets the
    ///     <see cref="Context.EnforceDocsSeverity"/> property to the supplied value.
    /// </summary>
    [Fact]
    public void Context_Create_WithEnforceDocsSeverityOption_SetsEnforceDocsSeverity()
    {
        // Arrange: supply an enforcement severity value
        var args = new[] { "--enforce-docs-severity", "Error" };

        // Act
        using var context = Context.Create(args);

        // Assert: EnforceDocsSeverity property must match the supplied value
        Assert.Equal("Error", context.EnforceDocsSeverity);
    }

    /// <summary>
    ///     Validates that <see cref="Context.EnforceDocsSeverity"/> defaults to
    ///     <c>"Warning"</c> when <c>--enforce-docs-severity</c> is never supplied.
    /// </summary>
    [Fact]
    public void Context_Create_WithoutEnforceDocsSeverityOption_DefaultsToWarning()
    {
        // Arrange: no --enforce-docs-severity flag supplied
        var args = new[] { "dotnet" };

        // Act
        using var context = Context.Create(args);

        // Assert: EnforceDocsSeverity must default to Warning
        Assert.Equal("Warning", context.EnforceDocsSeverity);
    }

    /// <summary>
    ///     Validates that supplying a flag token (starting with <c>'-'</c>) as the value
    ///     of <c>--enforce-docs</c> throws <see cref="ArgumentException"/>.
    /// </summary>
    [Fact]
    public void Context_Create_WithFlagValueForEnforceDocs_ThrowsArgumentException()
    {
        // Arrange: supply a flag token as the --enforce-docs value — the parser must reject
        // it rather than silently consuming the flag as a visibility value
        var args = new[] { "--enforce-docs", "--silent" };

        // Act / Assert: a flag token supplied as an option value must throw ArgumentException
        Assert.Throws<ArgumentException>(() => Context.Create(args));
    }

    /// <summary>
    ///     Validates that an argument error message is exactly the intended text, with no
    ///     <c>(Parameter 'args')</c> suffix, because Program prints it to the user as is.
    /// </summary>
    [Fact]
    public void Context_Create_UnknownArgument_MessageHasNoParameterName()
    {
        // Act: parse an unknown argument
        var exception = Assert.Throws<ArgumentException>(() => Context.Create(["--unknown"]));

        // Assert: the message is the intended text only
        Assert.Equal("Unsupported argument '--unknown'", exception.Message);
    }

    /// <summary>
    ///     Validates that an option of the tool given in place of the <c>--log</c> value is
    ///     reported as a missing value instead of being taken as the file name.
    /// </summary>
    [Fact]
    public void Context_Create_LogFollowedByOption_ThrowsMissingValueError()
    {
        // Act: give another option of the tool where the log file name belongs
        var exception = Assert.Throws<ArgumentException>(() => Context.Create(["--log", "--silent"]));

        // Assert: the missing-value error names the option and the option that took its place
        Assert.Equal("--log requires a filename argument but got another flag '--silent'", exception.Message);
    }

    /// <summary>
    ///     Validates that a language-subcommand option given in place of the value of another
    ///     option is reported as a missing value, so the known-option list covers every option.
    /// </summary>
    [Fact]
    public void Context_Create_ValueFollowedBySubcommandOption_ThrowsMissingValueError()
    {
        // Act: give a cpp option where the --includes directory belongs
        var exception = Assert.Throws<ArgumentException>(
            () => Context.Create(["cpp", "--includes", "--clang-timeout-ms"]));

        // Assert: the usual missing-value error is reported
        Assert.StartsWith("--includes requires a directory path argument", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a value starting with <c>-</c> that is not an option of the tool is
    ///     accepted as the value.
    /// </summary>
    [Fact]
    public void Context_Create_DashPrefixedValue_SetsValue()
    {
        // Act: give file and description values that start with '-' but are not option names
        using var context = Context.Create(["--results", "-results.trx", "--library-description", "-beta-"]);

        // Assert: the values are taken as given
        Assert.Equal("-results.trx", context.ResultsFile);
        Assert.Equal("-beta-", context.LibraryDescription);
        Assert.Equal(0, context.ExitCode);
    }

    /// <summary>
    ///     Validates that <c>--log</c> creates the folder of the log file when it does not exist.
    /// </summary>
    [Fact]
    public void Context_Create_LogInMissingFolder_CreatesLogFile()
    {
        // Arrange: a log file path below a folder that does not exist
        var rootDir = Path.Join(Path.GetTempPath(), $"context_test_{Guid.NewGuid():N}");
        var logFile = Path.Join(rootDir, "missing", "output.log");
        try
        {
            // Act: open the log and write to it
            using (var context = Context.Create(["--silent", "--log", logFile]))
            {
                context.WriteLine("Test message");
            }

            // Assert: the folder and the log file were created
            Assert.Contains("Test message", File.ReadAllText(logFile), StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(rootDir))
            {
                Directory.Delete(rootDir, true);
            }
        }
    }

    /// <summary>
    ///     Validates that <c>--log</c> reports an <see cref="InvalidOperationException"/> when the
    ///     folder of the log file cannot be created because a file has its name.
    /// </summary>
    [Fact]
    public void Context_Create_LogFolderBlockedByFile_ThrowsInvalidOperationException()
    {
        // Arrange: a file that stands where the folder of the log file must be
        var blockingFile = Path.Join(Path.GetTempPath(), $"context_test_{Guid.NewGuid():N}.txt");
        File.WriteAllText(blockingFile, "not a folder");
        try
        {
            // Act: open a log file inside the blocking file
            var exception = Assert.Throws<InvalidOperationException>(
                () => Context.Create(["--log", Path.Join(blockingFile, "output.log")]));

            // Assert: the usual log-open error is reported
            Assert.StartsWith("Failed to open log file", exception.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(blockingFile);
        }
    }
}
