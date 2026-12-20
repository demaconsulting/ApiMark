using ApiMark.Core;
using DemaConsulting.FileScope;
using Xunit;

namespace ApiMark.Core.Tests;

/// <summary>
///     Verifies the concrete <see cref="FileMarkdownWriterFactory"/> implementation,
///     confirming that it creates files and directories on the file system correctly.
/// </summary>
public sealed class FileMarkdownWriterFactoryTests : IDisposable
{
    /// <summary>Scratch folder of this test class instance; deleted without following links.</summary>
    private readonly ScratchDirectory _scratch;

    /// <summary>Output folder of the factory under test, inside <see cref="_scratch"/>.</summary>
    private readonly string _tempDirectory;

    /// <summary>
    ///     Creates a unique scratch folder with an output folder inside it for this test class
    ///     instance so that tests do not interfere with one another.
    /// </summary>
    public FileMarkdownWriterFactoryTests()
    {
        _scratch = ScratchDirectory.Create("ApiMarkTests_");
        _tempDirectory = _scratch.CreateFolder("out");
    }

    /// <summary>
    ///     Removes the scratch folder and all files created during the test; never throws, so a
    ///     cleanup failure does not mask the original test failure.
    /// </summary>
    public void Dispose() => _scratch.Dispose();

    /// <summary>
    ///     Verifies that a page being rewritten keeps its earlier content, and no partial new content
    ///     is visible, until the writer completes the page; then the page holds the whole new content.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_CreateMarkdown_ExistingPage_KeepsOldContentUntilCompleted()
    {
        // Arrange: a page from an earlier run
        var page = _scratch.WriteText("out/api.md", "old page\n");
        var factory = new FileMarkdownWriterFactory(_tempDirectory);

        // Act: write the new page, checking the file before the writer completes it
        string contentWhileWriting;
        using (var writer = factory.CreateMarkdown("", "api"))
        {
            writer.WriteParagraph("new page");
            contentWhileWriting = File.ReadAllText(page);
            writer.Complete();
        }

        // Assert: the earlier content was intact during the write, and the new content replaced it
        Assert.Equal("old page\n", contentWhileWriting);
        Assert.Equal("new page" + Environment.NewLine + Environment.NewLine, File.ReadAllText(page));
    }

    /// <summary>
    ///     Verifies that a generator failing partway through a page leaves the earlier page byte for
    ///     byte, leaves no temporary file behind, and does not report the page as written: the writer
    ///     is disposed by its <c>using</c> block while the exception unwinds, without completion.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_CreateMarkdown_ExceptionBeforeComplete_KeepsEarlierPage()
    {
        // Arrange: a page from an earlier run
        var page = _scratch.WriteText("out/api.md", "old page\n");
        var factory = new FileMarkdownWriterFactory(_tempDirectory);

        // Act: a generator writes part of the page and then throws inside the using block
        var exception = Record.Exception(() => WritePartialPageAndFail(factory));

        // Assert: the failure surfaced unchanged, the earlier page is intact, nothing is left over,
        // and the page is not listed as written by this run
        Assert.IsType<InvalidOperationException>(exception);
        Assert.Equal("old page\n", File.ReadAllText(page));
        Assert.Equal([page], Directory.GetFiles(_tempDirectory));
        Assert.Empty(factory.WrittenFiles);
    }

    /// <summary>
    ///     Simulates a generator that fails partway through a page: it writes part of the page
    ///     inside a <c>using</c> block and throws before completing it.
    /// </summary>
    /// <param name="factory">The factory to open the page with.</param>
    /// <exception cref="InvalidOperationException">Always thrown, after part of the page is written.</exception>
    private static void WritePartialPageAndFail(FileMarkdownWriterFactory factory)
    {
        using var writer = factory.CreateMarkdown("", "api");
        writer.WriteParagraph("partial new page");
        throw new InvalidOperationException("generator failed");
    }

    /// <summary>
    ///     Verifies that a hard link at a page path is replaced by the new page and never written
    ///     through: the file it shared its content with keeps that content. A hard link needs no
    ///     privilege on any operating system.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_CreateMarkdown_HardLinkAtPagePath_LeavesLinkedFileUnchanged()
    {
        // Arrange: a file outside the output folder, hard-linked at the page path
        try
        {
            _scratch.RequireLink(LinkKind.HardLink);
        }
        catch (LinkUnavailableException ex)
        {
            Assert.Skip(ex.Message);
        }

        var outside = _scratch.WriteText("outside.md", "outside content");
        Assert.True(_scratch.TryCreateLink(LinkKind.HardLink, "out/api.md", "outside.md", out var page, out var reason), reason);
        var factory = new FileMarkdownWriterFactory(_tempDirectory);

        // Act: write the page
        using (var writer = factory.CreateMarkdown("", "api"))
        {
            writer.WriteParagraph("new page");
            writer.Complete();
        }

        // Assert: the page holds the new content and the other name keeps the old one
        Assert.Equal("new page" + Environment.NewLine + Environment.NewLine, File.ReadAllText(page));
        Assert.Equal("outside content", File.ReadAllText(outside));
    }

    /// <summary>
    ///     Verifies that a folder link inside the output folder (a junction on Windows, a symbolic link
    ///     elsewhere) on the way to a page is refused: the page fails with an error that names it, and
    ///     nothing is written into the folder the link leads to.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_CreateMarkdown_FolderLinkInsideOutputFolder_ThrowsAndWritesNothingOutside()
    {
        // Arrange: the page's folder inside the output folder is a link to an outside folder
        var kind = RequireFolderLink();
        var outside = _scratch.CreateFolder("outside");
        Assert.True(_scratch.TryCreateLink(kind, "out/Ns", "outside", out _, out var reason), reason);
        var factory = new FileMarkdownWriterFactory(_tempDirectory);

        // Act: try to write a page in that folder
        var exception = Record.Exception(() => factory.CreateMarkdown("Ns", "Page"));

        // Assert: refused with the page and the link named, and nothing outside or listed
        var refusal = Assert.IsType<UnauthorizedAccessException>(exception);
        Assert.Contains("'Ns/Page.md'", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("the symbolic link or junction 'Ns'", refusal.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFileSystemEntries(outside));
        Assert.Empty(factory.WrittenFiles);
    }

    /// <summary>
    ///     Verifies that an output folder reached through a link (a junction on Windows, a symbolic link
    ///     elsewhere) is the user's choice and is followed: the page is written in the link's target.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_CreateMarkdown_OutputFolderIsLink_WritesPageInTarget()
    {
        // Arrange: a link to the output folder, used as the output folder
        var kind = RequireFolderLink();
        Assert.True(_scratch.TryCreateLink(kind, "alias", "out", out var alias, out var reason), reason);
        var factory = new FileMarkdownWriterFactory(alias);

        // Act: write a page through the link
        using (var writer = factory.CreateMarkdown("Ns", "Page"))
        {
            writer.WriteParagraph("page");
            writer.Complete();
        }

        // Assert: the page is in the target folder
        Assert.True(File.Exists(Path.Join(_tempDirectory, "Ns", "Page.md")));
        Assert.Equal(["Ns/Page.md"], factory.WrittenFiles);
    }

    /// <summary>
    ///     Verifies that a symbolic link to a file at the page path is replaced by the page and never
    ///     written through. Needs the symbolic link privilege on Windows (Developer Mode or an
    ///     administrator); skipped without it unless <c>FILESCOPE_REQUIRE_LINKS=1</c>.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_CreateMarkdown_SymbolicLinkAtPagePath_LeavesTargetUnchanged()
    {
        // Arrange: the page path is a symbolic link to an outside file
        RequireLink(LinkKind.SymbolicLinkFile);
        var outside = _scratch.WriteText("outside.md", "outside content");
        Assert.True(_scratch.TryCreateLink(LinkKind.SymbolicLinkFile, "out/api.md", "outside.md", out var page, out var reason), reason);
        var factory = new FileMarkdownWriterFactory(_tempDirectory);

        // Act: write the page
        WritePage(factory, "", "api", "new page");

        // Assert: the link was replaced by the page, and the outside file is unchanged
        Assert.Null(new FileInfo(page).LinkTarget);
        Assert.Equal("new page" + Environment.NewLine + Environment.NewLine, File.ReadAllText(page));
        Assert.Equal("outside content", File.ReadAllText(outside));
    }

    /// <summary>
    ///     Verifies that a folder link at the page path (a junction on Windows, a symbolic link
    ///     elsewhere) is replaced by the page, never written through, and that the folder it led to keeps
    ///     its content: FileScope's commit replaces the link as a name.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_CreateMarkdown_FolderLinkAtPagePath_ReplacesLinkAndKeepsTarget()
    {
        // Arrange: the page path is a link to an outside folder that holds a file
        var kind = RequireFolderLink();
        var kept = _scratch.WriteText("target/keep.txt", "kept");
        Assert.True(_scratch.TryCreateLink(kind, "out/api.md", "target", out var page, out var reason), reason);
        var factory = new FileMarkdownWriterFactory(_tempDirectory);

        // Act: write the page
        WritePage(factory, "", "api", "new page");

        // Assert: the page is a file with the new content, and the folder the link led to is unchanged
        Assert.True(File.Exists(page));
        Assert.Null(new FileInfo(page).LinkTarget);
        Assert.Equal("new page" + Environment.NewLine + Environment.NewLine, File.ReadAllText(page));
        Assert.Equal("kept", File.ReadAllText(kept));
        Assert.Equal([kept], Directory.GetFileSystemEntries(Path.GetDirectoryName(kept)!));
    }

    /// <summary>Writes and completes one page with one paragraph.</summary>
    /// <param name="factory">The factory to write with.</param>
    /// <param name="subFolder">The page's folder.</param>
    /// <param name="name">The page's name.</param>
    /// <param name="text">The paragraph.</param>
    private static void WritePage(FileMarkdownWriterFactory factory, string subFolder, string name, string text)
    {
        using var writer = factory.CreateMarkdown(subFolder, name);
        writer.WriteParagraph(text);
        writer.Complete();
    }

    /// <summary>
    ///     Requires a folder link for the test (a junction on Windows, a symbolic link elsewhere), or skips it.
    /// </summary>
    /// <returns>The kind of folder link this platform uses.</returns>
    private LinkKind RequireFolderLink()
    {
        var kind = OperatingSystem.IsWindows() ? LinkKind.Junction : LinkKind.SymbolicLinkFolder;
        RequireLink(kind);
        return kind;
    }

    /// <summary>Requires a kind of link for the test, or skips it when the machine cannot create one.</summary>
    /// <param name="kind">The kind of link.</param>
    private void RequireLink(LinkKind kind)
    {
        try
        {
            _scratch.RequireLink(kind);
        }
        catch (LinkUnavailableException ex)
        {
            Assert.Skip(ex.Message);
        }
    }

    /// <summary>
    ///     Verifies the system-level guarantee that a page path a generator names can never leave the
    ///     output folder: a <c>..</c> folder or file name, a drive folder, and a name with a separator
    ///     are rejected with <see cref="ArgumentException"/>, and nothing is written outside.
    /// </summary>
    /// <param name="subFolder">The folder the generator names.</param>
    /// <param name="name">The page name the generator names.</param>
    [Theory]
    [InlineData("..", "escape")]
    [InlineData("Ns/../..", "escape")]
    [InlineData("", "..")]
    [InlineData("", "../escape")]
    [InlineData("C:", "escape")]
    public void ApiMarkCore_WriterFactory_PagePathOutsideOutputFolder_IsRejected(string subFolder, string name)
    {
        // Arrange: a factory writing below the scratch folder
        var factory = new FileMarkdownWriterFactory(_tempDirectory);

        // Act / Assert: the page path is rejected before anything is written
        Assert.ThrowsAny<ArgumentException>(() => factory.CreateMarkdown(subFolder, name));
        Assert.Empty(Directory.GetFiles(_scratch.Path, "*", SearchOption.AllDirectories));
        Assert.Empty(factory.WrittenFiles);
    }
    /// <summary>
    ///     Verifies that constructing <see cref="FileMarkdownWriterFactory"/> with a
    ///     null output directory throws <see cref="ArgumentException"/>.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_Constructor_NullDirectory_ThrowsArgumentException()
    {
        // Arrange / Act / Assert: null must be rejected at construction time
        Assert.Throws<ArgumentException>(() => new FileMarkdownWriterFactory(null!));
    }

    /// <summary>Verifies that illegal file names are rejected before touching the file system.</summary>
    /// <param name="name">The illegal file name.</param>
    [Theory]
    [InlineData("a<b")]
    [InlineData("a:b")]
    [InlineData("CON")]
    [InlineData("trailing.")]
    [InlineData("a b")]
    [InlineData("a#b")]
    [InlineData("a%b")]
    [InlineData("a(b)")]
    [InlineData("a[b]")]
    [InlineData("a^b")]
    [InlineData("a`b")]
    public void FileMarkdownWriterFactory_CreateMarkdown_IllegalFileName_ThrowsArgumentException(string name)
    {
        // Arrange
        var factory = new FileMarkdownWriterFactory(_tempDirectory);

        // Act / Assert
        Assert.Throws<ArgumentException>(() => factory.CreateMarkdown("sub", name));
    }

    /// <summary>Verifies that illegal folder segments are rejected before touching the file system.</summary>
    /// <param name="subFolder">The illegal sub-folder path.</param>
    [Theory]
    [InlineData("ok/a<b")]
    [InlineData("Aux/ok")]
    [InlineData("ok/trailing.")]
    [InlineData("ok/a b")]
    [InlineData("ok/a#b")]
    [InlineData("a%b/ok")]
    public void FileMarkdownWriterFactory_CreateMarkdown_IllegalFolderSegment_ThrowsArgumentException(string subFolder)
    {
        // Arrange
        var factory = new FileMarkdownWriterFactory(_tempDirectory);

        // Act / Assert
        Assert.Throws<ArgumentException>(() => factory.CreateMarkdown(subFolder, "page"));
        Assert.Empty(Directory.GetDirectories(_tempDirectory));
    }

    /// <summary>Verifies that legal names, including braces and hyphens, are accepted and written.</summary>
    [Fact]
    public void FileMarkdownWriterFactory_CreateMarkdown_LegalNames_CreatesFile()
    {
        // Arrange
        var factory = new FileMarkdownWriterFactory(_tempDirectory);

        // Act
        using (var writer = factory.CreateMarkdown("Ns.Sub/Type{T}", "IFoo{System.Int32}.Method-1a2b3c4d"))
        {
            writer.Complete();
        }

        // Assert
        Assert.True(File.Exists(Path.Join(_tempDirectory, "Ns.Sub", "Type{T}", "IFoo{System.Int32}.Method-1a2b3c4d.md")));
    }

    /// <summary>
    ///     Verifies that the factory reports every page it published once, as a <c>/</c>-separated
    ///     path relative to the output folder, for root files, nested folders, and repeated files, and
    ///     that a page whose writer is disposed without completion is neither published nor reported.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_CreateMarkdown_RootAndSubfolderFiles_ReportsWrittenFiles()
    {
        // Arrange: a fresh factory has written nothing
        var factory = new FileMarkdownWriterFactory(_tempDirectory);
        Assert.Empty(factory.WrittenFiles);

        // Act: write a root page twice, a page in a nested folder, and one in a slash-padded folder,
        // and start a page that is never completed
        foreach (var (subFolder, name) in new[] { ("", "api"), ("Ns/Type", "Member"), ("/Ns/", "Type"), (" ", "api") })
        {
            using var writer = factory.CreateMarkdown(subFolder, name);
            writer.Complete();
        }

        using (factory.CreateMarkdown("Ns", "Unfinished"))
        {
        }

        // Assert: each published file appears once with '/' separators, matching the files on disk,
        // and the unfinished page is neither listed nor on disk
        Assert.Equal(
            ["Ns/Type.md", "Ns/Type/Member.md", "api.md"],
            factory.WrittenFiles.Order(StringComparer.Ordinal));
        Assert.All(factory.WrittenFiles, path => Assert.True(File.Exists(Path.Join(_tempDirectory, path))));
        Assert.False(File.Exists(Path.Join(_tempDirectory, "Ns", "Unfinished.md")));
    }

    /// <summary>
    ///     Verifies that constructing <see cref="FileMarkdownWriterFactory"/> with a
    ///     whitespace-only output directory throws <see cref="ArgumentException"/>.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_Constructor_WhitespaceDirectory_ThrowsArgumentException()
    {
        // Arrange / Act / Assert: whitespace-only strings must be rejected at construction time
        Assert.Throws<ArgumentException>(() => new FileMarkdownWriterFactory("   "));
    }

    /// <summary>
    ///     Verifies that constructing <see cref="FileMarkdownWriterFactory"/> with an
    ///     empty string output directory throws <see cref="ArgumentException"/>.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_Constructor_EmptyDirectory_ThrowsArgumentException()
    {
        // Arrange / Act / Assert: empty strings must be rejected at construction time
        Assert.Throws<ArgumentException>(() => new FileMarkdownWriterFactory(""));
    }

    /// <summary>
    ///     Verifies that calling <see cref="FileMarkdownWriterFactory.CreateMarkdown"/>
    ///     with a null file name throws <see cref="ArgumentException"/>.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_CreateMarkdown_NullName_ThrowsArgumentException()
    {
        // Arrange: create a factory pointing at the temp directory
        var factory = new FileMarkdownWriterFactory(_tempDirectory);

        // Act / Assert: null name must be rejected before any I/O is attempted
        Assert.Throws<ArgumentException>(() => factory.CreateMarkdown("", null!));
    }

    /// <summary>
    ///     Verifies that calling <see cref="FileMarkdownWriterFactory.CreateMarkdown"/>
    ///     with an empty string file name throws <see cref="ArgumentException"/>.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_CreateMarkdown_EmptyName_ThrowsArgumentException()
    {
        // Arrange: create a factory pointing at the temp directory
        var factory = new FileMarkdownWriterFactory(_tempDirectory);

        // Act / Assert: empty name must be rejected before any I/O is attempted
        Assert.Throws<ArgumentException>(() => factory.CreateMarkdown("", ""));
    }

    /// <summary>
    ///     Verifies that calling <see cref="FileMarkdownWriterFactory.CreateMarkdown"/>
    ///     with a whitespace-only file name throws <see cref="ArgumentException"/>.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_CreateMarkdown_WhitespaceName_ThrowsArgumentException()
    {
        // Arrange: create a factory pointing at the temp directory
        var factory = new FileMarkdownWriterFactory(_tempDirectory);

        // Act / Assert: whitespace-only name must be rejected before any I/O is attempted
        Assert.Throws<ArgumentException>(() => factory.CreateMarkdown("", "   "));
    }

    /// <summary>
    ///     Verifies that passing an empty subfolder writes the file directly under
    ///     the output root and that the file exists after the writer completes it.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_CreateMarkdown_RootLevel_CreatesFile()
    {
        // Arrange: create a factory pointing at the temp directory
        var factory = new FileMarkdownWriterFactory(_tempDirectory);

        // Act: create a root-level writer, write content, and complete it
        using (var writer = factory.CreateMarkdown("", "api"))
        {
            writer.WriteHeading(1, "API Reference");
            writer.Complete();
        }

        // Assert: the file must exist at the expected root-level path
        var expectedPath = Path.Join(_tempDirectory, "api.md");
        Assert.True(File.Exists(expectedPath), $"Expected file '{expectedPath}' to exist after completion.");
    }

    /// <summary>
    ///     Verifies that passing a non-empty subfolder creates the directory and
    ///     writes the file inside it.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_CreateMarkdown_WithSubFolder_CreatesDirectoryAndFile()
    {
        // Arrange: create a factory pointing at the temp directory
        var factory = new FileMarkdownWriterFactory(_tempDirectory);

        // Act: create a writer in a subfolder
        using (var writer = factory.CreateMarkdown("namespaces", "MyNamespace"))
        {
            writer.WriteParagraph("Namespace documentation.");
            writer.Complete();
        }

        // Assert: both the directory and the file must exist
        var expectedDir = Path.Join(_tempDirectory, "namespaces");
        var expectedFile = Path.Join(expectedDir, "MyNamespace.md");
        Assert.True(Directory.Exists(expectedDir), $"Expected directory '{expectedDir}' to exist.");
        Assert.True(File.Exists(expectedFile), $"Expected file '{expectedFile}' to exist.");
    }

    /// <summary>
    ///     Verifies that the factory creates the output root directory if it does not
    ///     exist at the time of the first <see cref="FileMarkdownWriterFactory.CreateMarkdown"/> call.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_CreateMarkdown_NonExistentDirectory_CreatesDirectory()
    {
        // Arrange: choose a directory path that does not yet exist
        var nonExistentDir = Path.Join(
            _tempDirectory,
            "new-output-" + Guid.NewGuid().ToString("N"));
        Assert.False(Directory.Exists(nonExistentDir), "Pre-condition: directory must not exist before the test.");

        var factory = new FileMarkdownWriterFactory(nonExistentDir);

        // Act: create a writer — the factory must create the directory on demand
        using (var writer = factory.CreateMarkdown("", "index"))
        {
            writer.WriteParagraph("Created on demand.");
            writer.Complete();
        }

        // Assert: the directory and file must both exist after the writer completes the page
        Assert.True(Directory.Exists(nonExistentDir), "Factory must create the output directory if it does not exist.");
        Assert.True(File.Exists(Path.Join(nonExistentDir, "index.md")));
    }

    /// <summary>
    ///     Verifies that passing a whitespace-only subfolder writes the file directly
    ///     under the output root — treating whitespace as equivalent to an empty subfolder.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_CreateMarkdown_WhitespaceSubFolder_CreatesRootLevelFile()
    {
        // Arrange: create a factory pointing at the temp directory
        var factory = new FileMarkdownWriterFactory(_tempDirectory);

        // Act: create a writer with a whitespace-only subFolder
        using (var writer = factory.CreateMarkdown("   ", "ws-root"))
        {
            writer.WriteHeading(1, "Whitespace SubFolder Test");
            writer.Complete();
        }

        // Assert: the file must be written directly at the root — whitespace subFolder
        // is treated the same as empty string per the design contract
        var expectedPath = Path.Join(_tempDirectory, "ws-root.md");
        Assert.True(File.Exists(expectedPath), $"Expected file '{expectedPath}' at root level when subFolder is whitespace.");
    }
}
