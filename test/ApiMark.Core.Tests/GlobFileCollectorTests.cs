using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using DemaConsulting.FileScope;
using Xunit;

namespace ApiMark.Core.Tests;

/// <summary>
///     Verifies the file-collection behavior of <see cref="GlobFileCollector"/> on the real file system.
/// </summary>
/// <remarks>
///     Each test works in its own FileScope <see cref="ScratchDirectory"/>, which also creates the
///     junctions and symbolic links of the link tests; a test that needs a kind of link the machine cannot
///     create is skipped, or fails when the run sets <c>FILESCOPE_REQUIRE_LINKS=1</c>. The scratch folder is
///     removed without following links, so a link loop left in it cannot break the cleanup.
/// </remarks>
public sealed class GlobFileCollectorTests : IDisposable
{
    private static readonly string[] VhdlExtensions = [".vhd", ".vhdl"];
    private static readonly string[] CppExtensions = [".h", ".hpp", ".hxx", ".h++"];

    /// <summary>Scratch folder of this test.</summary>
    private readonly ScratchDirectory _scratch;

    /// <summary>Full path of <see cref="_scratch"/>.</summary>
    private readonly string _root;

    /// <summary>Receives the warnings of the collector.</summary>
    private readonly InMemoryContext _context = new();

    /// <summary>Creates a unique scratch folder, so tests do not interfere.</summary>
    public GlobFileCollectorTests()
    {
        _scratch = ScratchDirectory.Create("ApiMarkGlobTests_");
        _root = _scratch.Path;
    }

    /// <summary>Removes the scratch folder without following links; never throws.</summary>
    public void Dispose() => _scratch.Dispose();

    // =========================================================================
    // Empty-patterns tests
    // =========================================================================

    /// <summary>
    ///     Verifies that an empty pattern list returns an empty result with no filesystem access.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_EmptyPatterns_ReturnsEmptyList()
    {
        // Arrange: an empty pattern list and a working directory that exists
        var cwd = _root;

        // Act: collect with no patterns
        var result = GlobFileCollector.Collect([], VhdlExtensions, cwd, _context);

        // Assert: result is empty
        Assert.Empty(result);
    }

    // =========================================================================
    // Relative pattern tests
    // =========================================================================

    /// <summary>
    ///     Verifies that a relative <c>**/*.vhd</c> pattern finds only <c>.vhd</c> files
    ///     under the working directory.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_RelativeVhdPattern_FindsVhdFiles()
    {
        // Arrange: one .vhd and one unrelated file
        var vhdFile = _scratch.WriteText("design.vhd", string.Empty);
        _scratch.WriteText("readme.txt", string.Empty);

        // Act: collect with a relative pattern scoped to .vhd files
        var result = GlobFileCollector.Collect(["**/*.vhd"], VhdlExtensions, _root, _context);

        // Assert: only the .vhd file is returned
        Assert.Equal([Path.GetFullPath(vhdFile)], result);
    }

    /// <summary>
    ///     Verifies that a relative literal path (no glob metacharacters) selects exactly
    ///     the named file and no others, resolved relative to the working directory.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_RelativeLiteralFilePath_SelectsExactFile()
    {
        // Arrange: two .vhd files in a subdirectory
        var targetFile = _scratch.WriteText("src/design.vhd", string.Empty);
        _scratch.WriteText("src/other.vhd", string.Empty);

        // Act: supply a relative literal path (no glob chars); workingDirectory is the parent
        var result = GlobFileCollector.Collect(["src/design.vhd"], VhdlExtensions, _root, _context);

        // Assert: only the named file is returned
        Assert.Equal([Path.GetFullPath(targetFile)], result);
    }

    /// <summary>
    ///     Verifies that a bare-star pattern <c>**/*</c> with VHDL extensions finds both
    ///     <c>.vhd</c> and <c>.vhdl</c> files but excludes files with other extensions.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_BareStarWithVhdlExtensions_FiltersToVhdlOnly()
    {
        // Arrange: .vhd, .vhdl, and .txt files
        var vhdFile = _scratch.WriteText("top.vhd", string.Empty);
        var vhdlFile = _scratch.WriteText("pkg.vhdl", string.Empty);
        _scratch.WriteText("notes.txt", string.Empty);

        // Act: collect using a bare-star pattern that triggers extension inference
        var result = GlobFileCollector.Collect(["**/*"], VhdlExtensions, _root, _context);

        // Assert: both VHDL files are returned and the .txt file is excluded
        Assert.Equal(2, result.Count);
        Assert.Contains(Path.GetFullPath(vhdFile), result);
        Assert.Contains(Path.GetFullPath(vhdlFile), result);
    }

    /// <summary>
    ///     Verifies that an include pattern ending in <c>**</c> selects only the files with a language
    ///     extension at any depth, not every file below the folder.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_TrailingDoubleStarInclude_SelectsOnlyLanguageFiles()
    {
        // Arrange: VHDL files at two depths and a text file
        var top = _scratch.WriteText("src/a.vhd", string.Empty);
        var nested = _scratch.WriteText("src/sub/b.vhdl", string.Empty);
        _scratch.WriteText("src/notes.txt", string.Empty);

        // Act: "everything below src"
        var result = GlobFileCollector.Collect(["src/**"], VhdlExtensions, _root, _context);

        // Assert: the VHDL files only
        Assert.Equal([Path.GetFullPath(top), Path.GetFullPath(nested)], result);
    }

    // =========================================================================
    // Absolute pattern tests
    // =========================================================================

    /// <summary>
    ///     Verifies that an absolute pattern pointing to a temp directory finds the expected files.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_AbsolutePattern_FindsFiles()
    {
        // Arrange: a .vhd file and an absolute pattern {root}/**/*.vhd (using native separator)
        var vhdFile = _scratch.WriteText("entity.vhd", string.Empty);
        var absolutePattern = Path.Join(_root, "**", "*.vhd");

        // Act: collect using an absolute pattern; workingDirectory is irrelevant here
        var result = GlobFileCollector.Collect([absolutePattern], VhdlExtensions, Path.GetTempPath(), _context);

        // Assert: the file is found via the absolute path pattern
        Assert.Equal([Path.GetFullPath(vhdFile)], result);
    }

    /// <summary>
    ///     Verifies that an absolute literal path (no glob metacharacters) selects exactly
    ///     the named file and ignores all other files in the same directory.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_LiteralAbsoluteFilePath_SelectsExactFile()
    {
        // Arrange: two .vhd files
        var fileA = _scratch.WriteText("alpha.vhd", string.Empty);
        _scratch.WriteText("beta.vhd", string.Empty);

        // Act: pass an absolute literal path — no glob metacharacters
        var result = GlobFileCollector.Collect([fileA], VhdlExtensions, Path.GetTempPath(), _context);

        // Assert: only the explicitly named file is returned
        Assert.Equal([Path.GetFullPath(fileA)], result);
    }

    /// <summary>
    ///     Verifies that an absolute literal exclusion path (no glob metacharacters) removes
    ///     exactly the named file from an otherwise full match set.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_LiteralAbsoluteExclusionPath_RemovesExactFile()
    {
        // Arrange: two .vhd files
        var fileA = _scratch.WriteText("alpha.vhd", string.Empty);
        var fileB = _scratch.WriteText("beta.vhd", string.Empty);

        // Act: include all .vhd files then remove one via a literal absolute exclusion path
        var result = GlobFileCollector.Collect(
            [$"{_root}/**/*.vhd", $"!{fileA}"],
            VhdlExtensions,
            Path.GetTempPath(),
            _context);

        // Assert: only the non-excluded file is returned
        Assert.Equal([Path.GetFullPath(fileB)], result);
    }

    /// <summary>
    ///     Verifies that an absolute pattern written with the native drive root (e.g.
    ///     <c>C:\…\*.vhd</c>) is walked from its folder rather than from the drive-relative path
    ///     <c>C:</c>.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_AbsoluteDriveRootPattern_FindsFiles()
    {
        // This test is only meaningful on Windows where drive-rooted paths exist
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Drive-rooted paths exist only on Windows.");
        }

        // Arrange: a pattern spelled from the drive root down to the scratch folder
        var vhdFile = _scratch.WriteText("top.vhd", string.Empty);
        var driveRoot = Path.GetPathRoot(_root)!;
        var relToRoot = Path.GetRelativePath(driveRoot, _root);
        var drivePattern = Path.Join(driveRoot, relToRoot, "*.vhd");

        // Act
        var result = GlobFileCollector.Collect([drivePattern], VhdlExtensions, Path.GetTempPath(), _context);

        // Assert: the file is found via the drive-rooted absolute pattern
        Assert.Equal([Path.GetFullPath(vhdFile)], result);
    }

    // =========================================================================
    // Exclusion and ordering tests
    // =========================================================================

    /// <summary>
    ///     Verifies that a <c>!</c>-prefixed exclusion pattern removes matching files from the result.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_ExclusionPattern_RemovesMatchedFiles()
    {
        // Arrange: two .vhd files in different subdirectories
        var srcFile = _scratch.WriteText("src/design.vhd", string.Empty);
        _scratch.WriteText("test/tb.vhd", string.Empty);

        // Act: include all .vhd files, then exclude those under test/
        var result = GlobFileCollector.Collect(["**/*.vhd", "!test/**/*.vhd"], VhdlExtensions, _root, _context);

        // Assert: only the src file remains; the test file is excluded
        Assert.Equal([Path.GetFullPath(srcFile)], result);
    }

    /// <summary>
    ///     Verifies that the last pattern that matches a file decides: an include after an exclusion
    ///     brings a file back.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_ExclusionThenInclusion_LastMatchingPatternDecides()
    {
        // Arrange: a design file and two test benches
        var top = _scratch.WriteText("top.vhd", string.Empty);
        var keep = _scratch.WriteText("tb/keep.vhd", string.Empty);
        _scratch.WriteText("tb/other.vhd", string.Empty);

        // Act: everything, minus the test benches, plus one test bench again
        var result = GlobFileCollector.Collect(["**/*.vhd", "!tb/**", "tb/keep.vhd"], VhdlExtensions, _root, _context);

        // Assert: the design file and the test bench brought back
        Assert.Equal([Path.GetFullPath(keep), Path.GetFullPath(top)], result);
    }

    /// <summary>
    ///     Verifies that an exclusion ending in a bare <c>*</c> removes every file it matches, whatever
    ///     its extension, rather than only the files with a language extension.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_BareStarExclusion_RemovesFilesOfAnyExtension()
    {
        // Arrange: two text files, one in a folder to exclude
        var keep = _scratch.WriteText("keep.txt", string.Empty);
        _scratch.WriteText("notes/a.txt", string.Empty);

        // Act: select the text files explicitly, then exclude the notes folder with a bare star
        var result = GlobFileCollector.Collect(["**/*.txt", "!notes/*"], VhdlExtensions, _root, _context);

        // Assert: the excluded folder's file is gone
        Assert.Equal([Path.GetFullPath(keep)], result);
    }

    /// <summary>
    ///     Verifies that names are matched ignoring case from the first wildcard on and returned as
    ///     stored on disk.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_WildcardPart_IgnoresCase()
    {
        // Arrange: files whose extensions are spelled in different case
        var lower = _scratch.WriteText("a.vhd", string.Empty);
        var mixed = _scratch.WriteText("B.Vhd", string.Empty);

        // Act: an upper-case pattern
        var result = GlobFileCollector.Collect(["**/*.VHD"], VhdlExtensions, _root, _context);

        // Assert: both files, with their on-disk names
        Assert.Equal([Path.GetFullPath(mixed), Path.GetFullPath(lower)], result);
    }

    /// <summary>
    ///     Verifies that <c>?</c> matches one character and <c>[ab]</c> one character of a set.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_QuestionMarkAndCharacterClass_MatchOneCharacter()
    {
        // Arrange: files whose names differ in one character or in length
        var a = _scratch.WriteText("src/a.vhd", string.Empty);
        var b = _scratch.WriteText("src/b.vhd", string.Empty);
        _scratch.WriteText("src/c.vhd", string.Empty);
        var d = _scratch.WriteText("src/d.vhdl", string.Empty);
        _scratch.WriteText("src/dd.vhdl", string.Empty);

        // Act: a character class and a single-character wildcard
        var result = GlobFileCollector.Collect(["src/[ab].vhd", "src/?.vhdl"], VhdlExtensions, _root, _context);

        // Assert: the one-character names that match
        Assert.Equal([Path.GetFullPath(a), Path.GetFullPath(b), Path.GetFullPath(d)], result);
    }

    /// <summary>
    ///     Verifies that the files are returned in the ordinal order of their forward-slash form,
    ///     whatever the order of the patterns, so the order is the same on every operating system.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_MixedPatterns_ReturnsOrdinalForwardSlashOrder()
    {
        // Arrange: names whose order differs between '/' and '\' separators and between cases
        var upper = _scratch.WriteText("Z.vhd", string.Empty);
        var plain = _scratch.WriteText("a.vhd", string.Empty);
        var nested = _scratch.WriteText("a/b.vhd", string.Empty);
        var longer = _scratch.WriteText("aB.vhd", string.Empty);
        string[] patterns = ["*.vhd", Path.Join(_root, "a", "*.vhd")];
        string[] reversedPatterns = [patterns[1], patterns[0]];

        // Act: the patterns in both orders
        var forward = GlobFileCollector.Collect(patterns, VhdlExtensions, _root, _context);
        var reversed = GlobFileCollector.Collect(reversedPatterns, VhdlExtensions, _root, _context);

        // Assert: "Z" < "a." < "a/" < "aB" by ordinal comparison of the forward-slash form
        string[] expected = [upper, plain, nested, longer];
        Assert.Equal(expected.Select(Path.GetFullPath), forward);
        Assert.Equal(forward, reversed);
    }

    // =========================================================================
    // Link tests
    // =========================================================================

    /// <summary>
    ///     Verifies that a link loop below a pattern folder neither hangs the walk nor returns a file twice
    ///     or through the loop, and that the link is named in a warning.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_LinkLoopBelowPatternFolder_ReturnsEachFileOnceAndWarns()
    {
        // Arrange: src/loop points back at src
        var a = _scratch.WriteText("src/a.vhd", string.Empty);
        var b = _scratch.WriteText("src/sub/b.vhd", string.Empty);
        var loop = CreateFolderLink("src/loop", "src");

        // Act
        var result = GlobFileCollector.Collect(["src/**/*.vhd"], VhdlExtensions, _root, _context);

        // Assert: each real file once, and one warning, naming the link
        Assert.Equal([Path.GetFullPath(a), Path.GetFullPath(b)], result);
        var warning = Assert.Single(_context.Lines, l => l.StartsWith("Warning:", StringComparison.Ordinal));
        Assert.Contains(loop, warning, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that a folder link found while walking that points outside the pattern folder is not
    ///     searched, and that it is named in a warning.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_FolderLinkToOutside_IsNotSearchedAndWarns()
    {
        // Arrange: src/ext points at a folder outside src that holds a VHDL file
        var a = _scratch.WriteText("src/a.vhd", string.Empty);
        _scratch.WriteText("outside/x.vhd", string.Empty);
        var ext = CreateFolderLink("src/ext", "outside");

        // Act
        var result = GlobFileCollector.Collect(["src/**/*.vhd"], VhdlExtensions, _root, _context);

        // Assert: only the file in src, and one warning, naming the link
        Assert.Equal([Path.GetFullPath(a)], result);
        var warning = Assert.Single(_context.Lines, l => l.StartsWith("Warning:", StringComparison.Ordinal));
        Assert.Contains(ext, warning, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that a warning about a folder link names the link in its on-disk case when the
    ///     pattern spells the folder above it in another case.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_PatternFolderInOtherCase_NamesLinkInOnDiskCase()
    {
        // Folder names are compared ignoring case on Windows, so the pattern finds the folder there
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("A folder spelled in another case is found only where names ignore case.");
        }

        // Arrange: src/ext points at a folder outside src, and the pattern spells src as SRC
        var a = _scratch.WriteText("src/a.vhd", string.Empty);
        _scratch.CreateFolder("outside");
        var ext = CreateFolderLink("src/ext", "outside");

        // Act
        var result = GlobFileCollector.Collect(["SRC/**/*.vhd"], VhdlExtensions, _root, _context);

        // Assert: the file in its on-disk case, and one warning naming the link as it is on disk
        Assert.Equal([Path.GetFullPath(a)], result);
        var warning = Assert.Single(_context.Lines, l => l.StartsWith("Warning:", StringComparison.Ordinal));
        Assert.Contains($"'{ext}'", warning, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that a folder link named in the folder part of a pattern is searched, with the files
    ///     named through the link.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_PatternNamesLinkedFolder_SearchesIt()
    {
        // Arrange: ext points at a folder that holds a VHDL file
        _scratch.WriteText("outside/x.vhd", string.Empty);
        var ext = CreateFolderLink("ext", "outside");

        // Act: the pattern names the link before its first wildcard
        var result = GlobFileCollector.Collect(["ext/**/*.vhd"], VhdlExtensions, _root, _context);

        // Assert: the file, named through the link, and no warning
        Assert.Equal([Path.GetFullPath(Path.Join(ext, "x.vhd"))], result);
        Assert.DoesNotContain(_context.Lines, l => l.StartsWith("Warning:", StringComparison.Ordinal));
    }

    // =========================================================================
    // Non-existent root tests
    // =========================================================================

    /// <summary>
    ///     Verifies that a pattern whose root directory does not exist returns an empty list
    ///     without throwing an exception.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_NonExistentRoot_ReturnsEmptyWithoutThrowing()
    {
        // Arrange: build a pattern pointing to a directory guaranteed not to exist
        var missingRoot = Path.Join(_root, "missing", "nonexistent");
        var pattern = Path.Join(missingRoot, "**", "*.vhd");

        // Act: collecting from a missing root must not throw
        var result = GlobFileCollector.Collect([pattern], VhdlExtensions, Path.GetTempPath(), _context);

        // Assert: result is empty and nothing was reported
        Assert.Empty(result);
        Assert.Empty(_context.Lines);
    }

    // =========================================================================
    // Missing literal file tests
    // =========================================================================

    /// <summary>
    ///     Verifies that an include pattern without wildcards that names a missing file throws
    ///     <see cref="FileNotFoundException"/> naming the pattern as written and its full path.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_MissingLiteralFile_ThrowsFileNotFoundExceptionNamingIt()
    {
        // Arrange: src/a.vhd exists, src/typo.vhd does not
        _scratch.WriteText("src/a.vhd", string.Empty);
        var missingFullPath = Path.GetFullPath(Path.Join(_root, "src", "typo.vhd"));

        // Act
        var ex = Assert.Throws<FileNotFoundException>(() =>
            GlobFileCollector.Collect(["src/*.vhd", "src/typo.vhd"], VhdlExtensions, _root, _context));

        // Assert: the message names the pattern as written and the full path, and the file name is the full path
        Assert.Contains("'src/typo.vhd'", ex.Message, StringComparison.Ordinal);
        Assert.Contains(missingFullPath, ex.Message, StringComparison.Ordinal);
        Assert.Equal(missingFullPath, ex.FileName);
    }

    /// <summary>
    ///     Verifies that every missing file named without wildcards, also one in a missing folder, is named
    ///     in one message, each once.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_SeveralMissingLiteralFiles_NamesEachOnce()
    {
        // Arrange: nothing exists; one pattern is given twice, and one names a file in a missing folder
        string[] patterns = ["a_missing.vhd", "gone_folder/b_missing.vhd", "a_missing.vhd"];

        // Act
        var ex = Assert.Throws<FileNotFoundException>(() =>
            GlobFileCollector.Collect(patterns, VhdlExtensions, _root, _context));

        // Assert: both patterns are named, the repeated one once
        Assert.Contains("'gone_folder/b_missing.vhd'", ex.Message, StringComparison.Ordinal);
        var first = ex.Message.IndexOf("'a_missing.vhd'", StringComparison.Ordinal);
        Assert.True(first >= 0, ex.Message);
        Assert.Equal(-1, ex.Message.IndexOf("'a_missing.vhd'", first + 1, StringComparison.Ordinal));
    }

    /// <summary>
    ///     Verifies that an exclusion of a missing file is ignored, without an exception or a message.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_MissingLiteralExclusion_IsIgnored()
    {
        // Arrange: a.vhd exists, gone.vhd does not
        var a = _scratch.WriteText("a.vhd", string.Empty);

        // Act
        var result = GlobFileCollector.Collect(["*.vhd", "!gone.vhd"], VhdlExtensions, _root, _context);

        // Assert: the existing file only, and nothing reported
        Assert.Equal([Path.GetFullPath(a)], result);
        Assert.Empty(_context.Lines);
    }

    /// <summary>
    ///     Verifies that an include pattern without wildcards that names a folder, relative, outside the
    ///     working folder, or absolute, throws <see cref="FileNotFoundException"/> naming each pattern, its
    ///     full path, and the pattern that selects the files of the folder.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_LiteralFolder_ThrowsFileNotFoundExceptionSuggestingFolderPattern()
    {
        // Arrange: work/src/a.vhd, work/rtl/b.vhd, and outside/c.vhd, all existing
        var cwd = _scratch.CreateFolder("work");
        _scratch.WriteText("work/src/a.vhd", string.Empty);
        _scratch.WriteText("work/rtl/b.vhd", string.Empty);
        var outside = Path.GetDirectoryName(_scratch.WriteText("outside/c.vhd", string.Empty))!;
        var rtlFullPath = Path.GetFullPath(Path.Join(cwd, "rtl"));
        string[] patterns = ["src/*.vhd", "rtl", "../outside", outside];

        // Act
        var ex = Assert.Throws<FileNotFoundException>(() =>
            GlobFileCollector.Collect(patterns, VhdlExtensions, cwd, _context));

        // Assert: each folder pattern is named with its full path and the pattern that selects its files;
        // the absolute pattern, already the full path, is not followed by it again
        Assert.Contains($"'rtl' ({rtlFullPath} is a folder; use 'rtl/**' to select its files)", ex.Message, StringComparison.Ordinal);
        Assert.Contains("use '../outside/**'", ex.Message, StringComparison.Ordinal);
        Assert.Contains($"'{outside}' (a folder; use '{outside}/**' to select its files)", ex.Message, StringComparison.Ordinal);
        Assert.Equal(rtlFullPath, ex.FileName);
    }

    /// <summary>
    ///     Verifies that a missing file named by an absolute pattern without wildcards is named once: the
    ///     pattern is already its full path, so the path is not repeated.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_MissingAbsoluteLiteralFile_NamesPathOnce()
    {
        // Arrange: an absolute path to a file that does not exist
        var missing = Path.GetFullPath(Path.Join(_root, "typo.vhd"));

        // Act
        var ex = Assert.Throws<FileNotFoundException>(() =>
            GlobFileCollector.Collect([missing], VhdlExtensions, _root, _context));

        // Assert: the path appears once in the message, and it is the file name
        var first = ex.Message.IndexOf(missing, StringComparison.Ordinal);
        Assert.True(first >= 0, ex.Message);
        Assert.Equal(-1, ex.Message.IndexOf(missing, first + 1, StringComparison.Ordinal));
        Assert.Equal(missing, ex.FileName);
    }

    /// <summary>
    ///     Verifies that an exclusion that names a folder is ignored, without an exception or a message.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_LiteralFolderExclusion_IsIgnored()
    {
        // Arrange: a.vhd and rtl/b.vhd exist
        var a = _scratch.WriteText("a.vhd", string.Empty);
        _scratch.WriteText("rtl/b.vhd", string.Empty);

        // Act
        var result = GlobFileCollector.Collect(["**/*.vhd", "!rtl"], VhdlExtensions, _root, _context);

        // Assert: no exception, the top-level file is selected, and nothing reported
        Assert.Contains(Path.GetFullPath(a), result);
        Assert.Empty(_context.Lines);
    }

    /// <summary>
    ///     Verifies that a missing absolute file without wildcards whose extension is not a language
    ///     extension is ignored rather than reported as missing.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_MissingAbsoluteLiteralOfOtherLanguage_IsIgnored()
    {
        // Arrange: a.vhd exists, notes.txt does not
        var a = _scratch.WriteText("a.vhd", string.Empty);
        var notes = Path.Join(_root, "notes.txt");

        // Act
        var result = GlobFileCollector.Collect(["*.vhd", notes], VhdlExtensions, _root, _context);

        // Assert: the VHDL file only, and no exception
        Assert.Equal([Path.GetFullPath(a)], result);
    }

    // =========================================================================
    // File identity tests
    // =========================================================================

    /// <summary>
    ///     Verifies that a file reached through a folder link and through its real folder is returned once,
    ///     under the name that sorts first.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_FileReachedThroughLinkAndRealFolder_ReturnsFirstNameOnly()
    {
        // Arrange: real/a.vhd, and a_link pointing at real
        _scratch.WriteText("real/a.vhd", string.Empty);
        var link = CreateFolderLink("a_link", "real");

        // Act: one pattern reaches the file through its real folder, the other through the link
        var result = GlobFileCollector.Collect(["real/*.vhd", "a_link/a.vhd"], VhdlExtensions, _root, _context);

        // Assert: one name, the one that sorts first, and no warning
        Assert.Equal([Path.GetFullPath(Path.Join(link, "a.vhd"))], result);
        Assert.DoesNotContain(_context.Lines, l => l.StartsWith("Warning:", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Verifies that two hard links of one file are returned once, under the name that sorts first.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_TwoHardLinksOfOneFile_ReturnsFirstNameOnly()
    {
        // Arrange: src/a.vhd is a second name of src/b.vhd
        _scratch.WriteText("src/b.vhd", string.Empty);
        try
        {
            _scratch.RequireLink(LinkKind.HardLink);
        }
        catch (LinkUnavailableException ex)
        {
            Assert.Skip(ex.Message);
        }

        Assert.True(_scratch.TryCreateLink(LinkKind.HardLink, "src/a.vhd", "src/b.vhd", out var a, out var reason), reason);

        // Act
        var result = GlobFileCollector.Collect(["src/*.vhd"], VhdlExtensions, _root, _context);

        // Assert: one name, the one that sorts first
        Assert.Equal([Path.GetFullPath(a)], result);
    }

    /// <summary>
    ///     Verifies that a symbolic link to a file and the file itself, both selected, give the file once
    ///     under its own name, although the link sorts first.
    /// </summary>
    /// <remarks>
    ///     Needs a symbolic link to a file: skipped where the machine cannot create one, and run in CI with
    ///     <c>FILESCOPE_REQUIRE_LINKS=1</c>.
    /// </remarks>
    [Fact]
    public void GlobFileCollector_Collect_FileSymbolicLinkAndItsTarget_ReturnsTargetName()
    {
        // Arrange: src/alias.vhd pointing at src/real.vhd
        var real = _scratch.WriteText("src/real.vhd", string.Empty);
        CreateLink(LinkKind.SymbolicLinkFile, "src/alias.vhd", "src/real.vhd");

        // Act
        var result = GlobFileCollector.Collect(["src/*.vhd"], VhdlExtensions, _root, _context);

        // Assert: the name of the file itself, and no warning
        Assert.Equal([Path.GetFullPath(real)], result);
        Assert.DoesNotContain(_context.Lines, l => l.StartsWith("Warning:", StringComparison.Ordinal));
    }

    // =========================================================================
    // Deduplication and normalization tests
    // =========================================================================

    /// <summary>
    ///     Verifies that files matched by overlapping patterns appear only once and are sorted.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_OverlappingPatterns_ReturnsSortedDeduplicated()
    {
        // Arrange: two .vhd files; both patterns match both files
        var fileA = _scratch.WriteText("aaa.vhd", string.Empty);
        var fileB = _scratch.WriteText("bbb.vhd", string.Empty);

        // Act: supply two overlapping patterns that both match the same files
        var result = GlobFileCollector.Collect(["**/*.vhd", "*.vhd"], VhdlExtensions, _root, _context);

        // Assert: exactly two unique files returned, in sorted order
        Assert.Equal([Path.GetFullPath(fileA), Path.GetFullPath(fileB)], result);
    }

    /// <summary>
    ///     Verifies that a non-canonical absolute literal path containing <c>..</c> segments
    ///     is normalized via <see cref="Path.GetFullPath(string)"/> and still selects the correct file.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_LiteralAbsoluteFilePath_NonCanonicalPath_NormalizesAndSelectsFile()
    {
        // Arrange: a .vhd file next to a sub folder
        var subDir = _scratch.CreateFolder("sub");
        var vhdFile = _scratch.WriteText("entity.vhd", string.Empty);

        // Act: pass a non-canonical path using sub/../entity.vhd
        var nonCanonical = Path.Join(subDir, "..", "entity.vhd");
        var result = GlobFileCollector.Collect([nonCanonical], VhdlExtensions, Path.GetTempPath(), _context);

        // Assert: the file is found and its path is fully normalized
        Assert.Equal([Path.GetFullPath(vhdFile)], result);
    }

    /// <summary>
    ///     Verifies that a literal absolute exclusion path whose extension is not in
    ///     <c>languageExtensions</c> is a no-op — it neither adds nor removes any file.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_LiteralAbsoluteExclusionPath_WrongExtension_IsNoOp()
    {
        // Arrange: a .vhd file and a .txt file
        var vhdFile = _scratch.WriteText("entity.vhd", string.Empty);
        var txtFile = _scratch.WriteText("readme.txt", string.Empty);

        // Act: include all .vhd files, then attempt to exclude the .txt file via literal path
        var result = GlobFileCollector.Collect(
            [$"{_root}/**/*.vhd", $"!{txtFile}"],
            VhdlExtensions,
            Path.GetTempPath(),
            _context);

        // Assert: the .vhd file is still present; the .txt exclusion had no effect
        Assert.Equal([Path.GetFullPath(vhdFile)], result);
    }

    // =========================================================================
    // Invalid-argument tests
    // =========================================================================

    /// <summary>
    ///     Verifies that a pattern that cannot be parsed is rejected with an
    ///     <see cref="ArgumentException"/> that names the pattern.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_InvalidPattern_ThrowsArgumentException()
    {
        // Arrange: '**' inside a name is not a valid pattern
        _scratch.WriteText("src/a.vhd", string.Empty);

        // Act
        var ex = Assert.ThrowsAny<ArgumentException>(() =>
            GlobFileCollector.Collect(["src/*.vhd", "src/a**.vhd"], VhdlExtensions, _root, _context));

        // Assert: the message names the pattern as written
        Assert.Contains("src/a**.vhd", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that passing null for <c>patterns</c> throws
    ///     <see cref="ArgumentNullException"/> immediately.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_NullPatterns_ThrowsArgumentNullException()
    {
        // Arrange / Act / Assert: null patterns must be rejected at the API boundary
        Assert.Throws<ArgumentNullException>(() =>
            GlobFileCollector.Collect(null!, VhdlExtensions, _root, _context));
    }

    /// <summary>
    ///     Verifies that passing null for <c>languageExtensions</c> throws
    ///     <see cref="ArgumentNullException"/> immediately.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_NullLanguageExtensions_ThrowsArgumentNullException()
    {
        // Arrange / Act / Assert: null languageExtensions must be rejected at the API boundary
        Assert.Throws<ArgumentNullException>(() =>
            GlobFileCollector.Collect([], null!, _root, _context));
    }

    /// <summary>
    ///     Verifies that passing null for <c>workingDirectory</c> throws
    ///     <see cref="ArgumentNullException"/> immediately.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_NullWorkingDirectory_ThrowsArgumentNullException()
    {
        // Arrange / Act / Assert: null workingDirectory must be rejected at the API boundary
        Assert.Throws<ArgumentNullException>(() =>
            GlobFileCollector.Collect([], VhdlExtensions, null!, _context));
    }

    /// <summary>
    ///     Verifies that passing null for <c>context</c> throws <see cref="ArgumentNullException"/>
    ///     immediately.
    /// </summary>
    [Fact]
    public void GlobFileCollector_Collect_NullContext_ThrowsArgumentNullException()
    {
        // Arrange / Act / Assert: a null context must be rejected at the API boundary
        Assert.Throws<ArgumentNullException>(() =>
            GlobFileCollector.Collect([], VhdlExtensions, _root, null!));
    }

    // =========================================================================
    // CollectBelow tests
    // =========================================================================

    /// <summary>
    ///     Verifies that a folder whose name contains pattern characters is searched by its literal name,
    ///     returning only the files with a language extension.
    /// </summary>
    [Fact]
    public void GlobFileCollector_CollectBelow_FolderNameWithPatternCharacters_FindsFiles()
    {
        // Arrange: a folder named like a character class, with a header and a text file
        var folder = _scratch.CreateFolder("inc[1]");
        var header = _scratch.WriteText("inc[1]/a.h", string.Empty);
        _scratch.WriteText("inc[1]/b.txt", string.Empty);

        // Act
        var result = GlobFileCollector.CollectBelow([folder], CppExtensions, _context);

        // Assert: the header only
        Assert.Equal([Path.GetFullPath(header)], result);
    }

    /// <summary>
    ///     Verifies that a folder that is itself a link is searched, and that a link loop below it returns
    ///     each file once and is named in a warning.
    /// </summary>
    [Fact]
    public void GlobFileCollector_CollectBelow_FolderIsLinkWithLoopInside_ReturnsEachFileOnce()
    {
        // Arrange: inc points at real, and real/loop points back at real
        _scratch.WriteText("real/a.h", string.Empty);
        _scratch.WriteText("real/sub/b.hpp", string.Empty);
        CreateFolderLink("real/loop", "real");
        var inc = CreateFolderLink("inc", "real");

        // Act
        var result = GlobFileCollector.CollectBelow([inc], CppExtensions, _context);

        // Assert: both headers once, named through the link, and one warning, about the loop
        Assert.Equal([Path.GetFullPath(Path.Join(inc, "a.h")), Path.GetFullPath(Path.Join(inc, "sub", "b.hpp"))], result);
        var warning = Assert.Single(_context.Lines, l => l.StartsWith("Warning:", StringComparison.Ordinal));
        Assert.Contains("loop", warning, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that folders that overlap return each file once and write the warning about a link
    ///     below both of them once.
    /// </summary>
    [Fact]
    public void GlobFileCollector_CollectBelow_OverlappingFoldersWithLink_WarnsOnce()
    {
        // Arrange: inc and inc/sub are both given, and inc/sub/loop points back at inc
        var inc = _scratch.CreateFolder("inc");
        var sub = _scratch.CreateFolder("inc/sub");
        var a = _scratch.WriteText("inc/a.h", string.Empty);
        var b = _scratch.WriteText("inc/sub/b.hpp", string.Empty);
        var loop = CreateFolderLink("inc/sub/loop", "inc");

        // Act
        var result = GlobFileCollector.CollectBelow([inc, sub], CppExtensions, _context);

        // Assert: both headers once, and one warning, naming the link
        Assert.Equal([Path.GetFullPath(a), Path.GetFullPath(b)], result);
        var warning = Assert.Single(_context.Lines, l => l.StartsWith("Warning:", StringComparison.Ordinal));
        Assert.Contains($"'{loop}'", warning, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that a folder and a link to it, both given, return each file once, under the name that
    ///     sorts first, without a warning.
    /// </summary>
    [Fact]
    public void GlobFileCollector_CollectBelow_FolderAndLinkToIt_ReturnsEachFileOnce()
    {
        // Arrange: inc holds two headers, and inc_alias points at inc
        var inc = _scratch.CreateFolder("inc");
        var a = _scratch.WriteText("inc/a.h", string.Empty);
        var b = _scratch.WriteText("inc/sub/b.hpp", string.Empty);
        var alias = CreateFolderLink("inc_alias", "inc");

        // Act
        var result = GlobFileCollector.CollectBelow([inc, alias], CppExtensions, _context);

        // Assert: each header once, named through inc ('/' sorts before '_'), and no warning
        Assert.Equal([Path.GetFullPath(a), Path.GetFullPath(b)], result);
        Assert.DoesNotContain(_context.Lines, l => l.StartsWith("Warning:", StringComparison.Ordinal));
    }

    // =========================================================================
    // GetReadRoots tests
    // =========================================================================

    /// <summary>
    ///     Verifies that the real folders of regular files are returned, each once, in the order of their
    ///     first file.
    /// </summary>
    /// <remarks>Needs no link, so it runs on every machine.</remarks>
    [Fact]
    public void GlobFileCollector_GetReadRoots_RegularFiles_ReturnsTheirRealFoldersOnce()
    {
        // Arrange: two files in src, one in a sub folder of src, and one in a sibling lib
        var a = _scratch.WriteText("work/src/a.vhd", string.Empty);
        var b = _scratch.WriteText("work/src/b.vhd", string.Empty);
        var c = _scratch.WriteText("work/src/sub/c.vhd", string.Empty);
        var d = _scratch.WriteText("lib/d.vhd", string.Empty);

        // Act
        var roots = GlobFileCollector.GetReadRoots([a, b, c, d]);

        // Assert: src, src/sub, and lib, each once, at their real paths
        Assert.Equal(
            [
                RealPath(Path.Join(_root, "work", "src")),
                RealPath(Path.Join(_root, "work", "src", "sub")),
                RealPath(Path.Join(_root, "lib")),
            ],
            roots);
    }

    /// <summary>
    ///     Verifies that the folder of an include pattern whose files a later exclusion removed is not a
    ///     root, so an excluded pattern cannot widen the folders a caller may read.
    /// </summary>
    /// <remarks>Needs no link, so it runs on every machine.</remarks>
    [Fact]
    public void GlobFileCollector_GetReadRoots_FolderOfExcludedPattern_AddsNoRoot()
    {
        // Arrange: a working folder with src and outside
        var cwd = _scratch.CreateFolder("work");
        var good = _scratch.WriteText("work/src/good.vhd", string.Empty);
        _scratch.WriteText("work/outside/secret.vhd", string.Empty);

        // Act: outside is named by an include pattern and then excluded
        var files = GlobFileCollector.Collect(["src/*.vhd", "outside/*.vhd", "!outside/**"], VhdlExtensions, cwd, _context);
        var roots = GlobFileCollector.GetReadRoots(files);

        // Assert: only src is selected and only src is a root
        Assert.Equal([Path.GetFullPath(good)], files);
        Assert.Equal([RealPath(Path.Join(cwd, "src"))], roots);
    }

    /// <summary>
    ///     Verifies that the folder of an absolute pattern of another language, which
    ///     <see cref="GlobFileCollector.Collect"/> ignores, is not a root.
    /// </summary>
    /// <remarks>Needs no link, so it runs on every machine.</remarks>
    [Fact]
    public void GlobFileCollector_GetReadRoots_FolderOfIgnoredPattern_AddsNoRoot()
    {
        // Arrange: a working folder with src, and a text file outside it
        var cwd = _scratch.CreateFolder("work");
        _scratch.WriteText("work/src/good.vhd", string.Empty);
        var allowed = _scratch.WriteText("outside/allowed.txt", string.Empty);

        // Act
        var files = GlobFileCollector.Collect([allowed, "src/*.vhd"], VhdlExtensions, cwd, _context);
        var roots = GlobFileCollector.GetReadRoots(files);

        // Assert: only src, not the folder of the ignored text file
        Assert.Equal([RealPath(Path.Join(cwd, "src"))], roots);
    }

    /// <summary>
    ///     Verifies that a file named through a linked folder is not a link, and that its root is the real
    ///     folder the link points at, not the link.
    /// </summary>
    [Fact]
    public void GlobFileCollector_GetReadRoots_FileInNamedLinkedFolder_ReturnsTargetFolder()
    {
        // Arrange: outside/ip/core.vhd, and ip pointing at outside/ip
        _scratch.WriteText("outside/ip/core.vhd", string.Empty);
        var ip = CreateFolderLink("ip", "outside/ip");

        // Act: the file is named through the link
        var files = GlobFileCollector.Collect(["ip/*.vhd"], VhdlExtensions, _root, _context);
        var roots = GlobFileCollector.GetReadRoots(files);

        // Assert: the real target folder is the root
        Assert.Equal([Path.GetFullPath(Path.Join(ip, "core.vhd"))], files);
        Assert.Equal([RealPath(Path.Join(_root, "outside", "ip"))], roots);
        Assert.DoesNotContain(Path.GetFullPath(ip), roots, PathIdentity.Comparer);
    }

    /// <summary>
    ///     Verifies that a hard link is not a link: its root is the folder it is named in.
    /// </summary>
    [Fact]
    public void GlobFileCollector_GetReadRoots_HardLink_ReturnsItsOwnFolder()
    {
        // Arrange: src/h.vhd is a second name of outside/h.vhd
        _scratch.WriteText("outside/h.vhd", string.Empty);
        _scratch.CreateFolder("src");
        var h = CreateLink(LinkKind.HardLink, "src/h.vhd", "outside/h.vhd");

        // Act
        var roots = GlobFileCollector.GetReadRoots([Path.GetFullPath(h)]);

        // Assert: src, the folder the hard link is named in
        Assert.Equal([RealPath(Path.Join(_root, "src"))], roots);
    }

    /// <summary>
    ///     Verifies that a file that is a symbolic link adds no root, so it cannot make the folder of its
    ///     target readable.
    /// </summary>
    /// <remarks>
    ///     Needs a symbolic link to a file: skipped where the machine cannot create one, and run in CI with
    ///     <c>FILESCOPE_REQUIRE_LINKS=1</c>.
    /// </remarks>
    [Fact]
    public void GlobFileCollector_GetReadRoots_FileSymbolicLink_AddsNoRoot()
    {
        // Arrange: src/evil.vhd pointing at outside/secret.vhd, and a regular file in other
        _scratch.WriteText("outside/secret.vhd", string.Empty);
        var regular = _scratch.WriteText("other/r.vhd", string.Empty);
        _scratch.CreateFolder("src");
        var evil = CreateLink(LinkKind.SymbolicLinkFile, "src/evil.vhd", "outside/secret.vhd");

        // Act
        var linkOnly = GlobFileCollector.GetReadRoots([Path.GetFullPath(evil)]);
        var withRegular = GlobFileCollector.GetReadRoots([Path.GetFullPath(regular), Path.GetFullPath(evil)]);

        // Assert: the link adds neither its own folder nor its target's
        Assert.Empty(linkOnly);
        Assert.Equal([RealPath(Path.Join(_root, "other"))], withRegular);
    }

    /// <summary>
    ///     Verifies that a null list, a null file, or a relative file is refused before the file system is
    ///     touched.
    /// </summary>
    [Fact]
    public void GlobFileCollector_GetReadRoots_NullOrRelativeFile_Throws()
    {
        // Act and assert
        Assert.Throws<ArgumentNullException>(() => GlobFileCollector.GetReadRoots(null!));
        Assert.Throws<ArgumentNullException>(() => GlobFileCollector.GetReadRoots([null!]));
        Assert.Throws<ArgumentException>(() => GlobFileCollector.GetReadRoots([Path.Join("rel", "a.vhd")]));
    }

    // =========================================================================
    // Helpers
    // =========================================================================

    /// <summary>
    ///     Creates a link to a folder below the scratch folder: a junction on Windows, which needs no
    ///     privilege, and a symbolic link elsewhere. Skips the test when the machine cannot create it
    ///     (and fails it when the run requires links with <c>FILESCOPE_REQUIRE_LINKS=1</c>).
    /// </summary>
    /// <param name="linkRelative">The link, relative to the scratch folder.</param>
    /// <param name="targetRelative">The existing target folder, relative to the scratch folder.</param>
    /// <returns>The full path of the link.</returns>
    private string CreateFolderLink(string linkRelative, string targetRelative)
    {
        var kind = OperatingSystem.IsWindows() ? LinkKind.Junction : LinkKind.SymbolicLinkFolder;
        try
        {
            _scratch.RequireLink(kind);
        }
        catch (LinkUnavailableException ex)
        {
            Assert.Skip(ex.Message);
        }

        Assert.True(_scratch.TryCreateLink(kind, linkRelative, targetRelative, out var fullLinkPath, out var reason), reason);
        return fullLinkPath;
    }

    /// <summary>
    ///     Creates a link of the given kind below the scratch folder. Skips the test when the machine cannot
    ///     create it (and fails it when the run requires links with <c>FILESCOPE_REQUIRE_LINKS=1</c>).
    /// </summary>
    /// <param name="kind">The kind of link.</param>
    /// <param name="linkRelative">The link, relative to the scratch folder.</param>
    /// <param name="targetRelative">The existing target, relative to the scratch folder.</param>
    /// <returns>The full path of the link.</returns>
    private string CreateLink(LinkKind kind, string linkRelative, string targetRelative)
    {
        try
        {
            _scratch.RequireLink(kind);
        }
        catch (LinkUnavailableException ex)
        {
            Assert.Skip(ex.Message);
        }

        Assert.True(_scratch.TryCreateLink(kind, linkRelative, targetRelative, out var fullLinkPath, out var reason), reason);
        return fullLinkPath;
    }

    /// <summary>
    ///     Returns the real path of an existing entry: links resolved, short 8.3 names expanded, every name
    ///     in its on-disk case (and on macOS <c>/var</c> as <c>/private/var</c>).
    /// </summary>
    /// <param name="path">A fully qualified path.</param>
    /// <returns>The real path, without a trailing separator.</returns>
    private string RealPath(string path)
    {
        using var trusted = Scope.Trusted(_root);
        return Path.TrimEndingDirectorySeparator(trusted.GetRealPath(path));
    }
}
