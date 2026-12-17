using ApiMark.Core;
using Xunit;

namespace ApiMark.Core.Tests;

/// <summary>
///     Verifies the concrete <see cref="FileMarkdownWriterFactory"/> implementation,
///     confirming that it creates files and directories on the file system correctly.
/// </summary>
public sealed class FileMarkdownWriterFactoryTests : IDisposable
{
    /// <summary>Temporary directory created for this test class instance.</summary>
    private readonly string _tempDirectory;

    /// <summary>
    ///     Creates a unique temporary directory for this test class instance so
    ///     that tests do not interfere with one another.
    /// </summary>
    public FileMarkdownWriterFactoryTests()
    {
        // Use a unique subfolder under the system temp path to avoid collisions
        // between parallel test runs
        _tempDirectory = Path.Join(
            Path.GetTempPath(),
            "ApiMarkTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
    }

    /// <summary>
    ///     Removes the temporary directory and all files created during the test.
    /// </summary>
    public void Dispose()
    {
        // Best-effort cleanup; suppress exceptions so a cleanup failure does not
        // mask the original test failure
        try
        {
            if (Directory.Exists(_tempDirectory))
            {
                Directory.Delete(_tempDirectory, recursive: true);
            }
        }
        catch (IOException)
        {
            // Ignore — cleanup failure should not fail the test run
        }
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
        using (factory.CreateMarkdown("Ns.Sub/Type{T}", "IFoo{System.Int32}.Method-1a2b3c4d"))
        {
        }

        // Assert
        Assert.True(File.Exists(Path.Join(_tempDirectory, "Ns.Sub", "Type{T}", "IFoo{System.Int32}.Method-1a2b3c4d.md")));
    }

    /// <summary>
    ///     Verifies that the factory reports every file it created once, as a <c>/</c>-separated path
    ///     relative to the output folder, for root files, nested folders, and repeated files.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_CreateMarkdown_RootAndSubfolderFiles_ReportsWrittenFiles()
    {
        // Arrange: a fresh factory has written nothing
        var factory = new FileMarkdownWriterFactory(_tempDirectory);
        Assert.Empty(factory.WrittenFiles);

        // Act: write a root page twice, a page in a nested folder, and one in a slash-padded folder
        using (factory.CreateMarkdown("", "api"))
        {
        }

        using (factory.CreateMarkdown("Ns/Type", "Member"))
        {
        }

        using (factory.CreateMarkdown("/Ns/", "Type"))
        {
        }

        using (factory.CreateMarkdown(" ", "api"))
        {
        }

        // Assert: each file appears once with '/' separators, matching the files on disk
        Assert.Equal(
            ["Ns/Type.md", "Ns/Type/Member.md", "api.md"],
            factory.WrittenFiles.Order(StringComparer.Ordinal));
        Assert.All(factory.WrittenFiles, path => Assert.True(File.Exists(Path.Join(_tempDirectory, path))));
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
    ///     the output root and that the file exists after the writer is disposed.
    /// </summary>
    [Fact]
    public void FileMarkdownWriterFactory_CreateMarkdown_RootLevel_CreatesFile()
    {
        // Arrange: create a factory pointing at the temp directory
        var factory = new FileMarkdownWriterFactory(_tempDirectory);

        // Act: create a root-level writer, write content, and dispose it
        using (var writer = factory.CreateMarkdown("", "api"))
        {
            writer.WriteHeading(1, "API Reference");
        }

        // Assert: the file must exist at the expected root-level path
        var expectedPath = Path.Join(_tempDirectory, "api.md");
        Assert.True(File.Exists(expectedPath), $"Expected file '{expectedPath}' to exist after dispose.");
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
        }

        // Assert: the directory and file must both exist after the writer is disposed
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
        }

        // Assert: the file must be written directly at the root — whitespace subFolder
        // is treated the same as empty string per the design contract
        var expectedPath = Path.Join(_tempDirectory, "ws-root.md");
        Assert.True(File.Exists(expectedPath), $"Expected file '{expectedPath}' at root level when subFolder is whitespace.");
    }
}
