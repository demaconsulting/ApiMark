using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using DemaConsulting.FileScope;
using Xunit;

namespace ApiMark.Core.Tests;

/// <summary>
///     Verifies <see cref="OutputManifest"/> on the real file system: the page list it writes, the stale
///     pages it deletes, and the files it must never delete.
/// </summary>
/// <remarks>
///     Each test works in its own FileScope <see cref="ScratchDirectory"/>, which also creates the
///     hard links, junctions, and symbolic links of the link tests; a test that needs a kind of link
///     the machine cannot create is skipped, or fails when the run sets <c>FILESCOPE_REQUIRE_LINKS=1</c>.
/// </remarks>
public sealed class OutputManifestTests : IDisposable
{
    /// <summary>Scratch folder of this test; holds the output folder and files "outside" it.</summary>
    private readonly ScratchDirectory _scratch;

    /// <summary>Full path of <see cref="_scratch"/>.</summary>
    private readonly string _tempDirectory;

    /// <summary>The output folder under test, inside <see cref="_tempDirectory"/>.</summary>
    private readonly string _outputDirectory;

    /// <summary>
    ///     Creates a unique scratch folder with an output folder inside it, so tests do not interfere.
    /// </summary>
    public OutputManifestTests()
    {
        _scratch = ScratchDirectory.Create("ApiMarkTests_");
        _tempDirectory = _scratch.Path;
        _outputDirectory = _scratch.CreateFolder("api");
    }

    /// <summary>
    ///     Removes the scratch folder and everything created during the test, without following links;
    ///     never throws, so a cleanup failure cannot mask the test result.
    /// </summary>
    public void Dispose() => _scratch.Dispose();

    /// <summary>
    ///     Verifies that the first run in a folder deletes nothing and writes a page list that names
    ///     exactly the written pages, sorted, each after the start of the SHA-256 of its content, in
    ///     UTF-8 without a byte-order mark and with '\n' line ends.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_NoPreviousManifest_DeletesNothingAndListsWrittenPages()
    {
        // Arrange: pages of this run plus an old page from before page lists existed
        WritePages("api.md", "Ns/B.md", "Ns/A.md", "Old.md");
        var context = new InMemoryContext();

        // Act: record this run's pages
        OutputManifest.Update(_outputDirectory, ["api.md", "Ns/B.md", "Ns/A.md"], removeStale: true, context);

        // Assert: nothing deleted; the list names the written pages in ordinal order with their content
        Assert.True(File.Exists(Path.Join(_outputDirectory, "Old.md")));
        Assert.Equal(["Ns/A.md", "Ns/B.md", "api.md"], ReadEntries());
        var hash = ContentHash("# page\n");
        Assert.Equal([$"{hash} Ns/A.md", $"{hash} Ns/B.md", $"{hash} api.md"], ReadLines(null));
        var bytes = File.ReadAllBytes(ManifestPath);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        var text = Encoding.UTF8.GetString(bytes);
        Assert.DoesNotContain('\r', text);
        Assert.EndsWith("\n", text, StringComparison.Ordinal);
        Assert.StartsWith("# ApiMark page list v2:", text, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(_outputDirectory, "*.tmp"));
    }

    /// <summary>
    ///     Verifies that the first run warns once about Markdown files it did not write, and that it does
    ///     not warn when there are none, when stale pages are kept, or on a later run.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_NoPreviousManifest_WarnsAboutUnlistedMarkdown()
    {
        // Arrange: a user Markdown file and a non-Markdown file next to this run's page
        WritePages("api.md", "notes.md", "Sub/guide.md");
        File.WriteAllText(Path.Join(_outputDirectory, "notes.txt"), "user");
        var firstRun = new InMemoryContext();
        var secondRun = new InMemoryContext();

        // Act: run twice
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, firstRun);
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, secondRun);

        // Assert: one warning that counts the two unlisted Markdown files, only on the first run
        var warning = Assert.Single(firstRun.Lines);
        Assert.StartsWith("Warning:", warning, StringComparison.Ordinal);
        Assert.Contains("2 Markdown file(s)", warning, StringComparison.Ordinal);
        Assert.Empty(secondRun.Lines);
        Assert.Empty(firstRun.Errors);
        Assert.True(File.Exists(Path.Join(_outputDirectory, "notes.md")));

        // Arrange / Act: a folder with only written pages, and a keep-mode first run
        var cleanFolder = Path.Join(_tempDirectory, "clean");
        var keepFolder = Path.Join(_tempDirectory, "keep");
        WritePagesIn(cleanFolder, "api.md");
        WritePagesIn(keepFolder, "api.md", "old.md");
        var cleanRun = new InMemoryContext();
        var keepRun = new InMemoryContext();
        OutputManifest.Update(cleanFolder, ["api.md"], removeStale: true, cleanRun);
        OutputManifest.Update(keepFolder, ["api.md"], removeStale: false, keepRun);

        // Assert: neither warns
        Assert.Empty(cleanRun.Lines);
        Assert.Empty(keepRun.Lines);
    }

    /// <summary>
    ///     Verifies that a page the earlier run listed but this run did not write is deleted together with
    ///     the folders that the deletion leaves empty, from the deepest up, while a folder that still
    ///     holds a page, a folder the user left empty, and the output folder itself are kept.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_StaleEntry_DeletesPageAndEmptiedFolders()
    {
        // Arrange: an earlier run wrote pages in nested folders; the user keeps an empty folder of their own
        WritePages("api.md", "Ns/Keep.md", "Ns/Sub/Old.md", "Gone/Deep/Old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Ns/Keep.md", "Ns/Sub/Old.md", "Gone/Deep/Old.md"], removeStale: true, new InMemoryContext());
        var userFolder = _scratch.CreateFolder("api/UserEmpty");
        var context = new InMemoryContext();

        // Act: this run writes only part of them
        OutputManifest.Update(_outputDirectory, ["api.md", "Ns/Keep.md"], removeStale: true, context);

        // Assert: the stale pages and the folders they emptied are gone; the rest is kept
        Assert.False(Directory.Exists(Path.Join(_outputDirectory, "Ns", "Sub")));
        Assert.False(Directory.Exists(Path.Join(_outputDirectory, "Gone")));
        Assert.True(File.Exists(Path.Join(_outputDirectory, "Ns", "Keep.md")));
        Assert.True(Directory.Exists(userFolder));
        Assert.True(Directory.Exists(_outputDirectory));
        Assert.Empty(context.Lines);
        Assert.Equal(["Ns/Keep.md", "api.md"], ReadEntries());

        // Act: a run that writes nothing removes every listed page and the folders that leaves empty
        OutputManifest.Update(_outputDirectory, [], removeStale: true, context);

        // Assert: the page list is the only file left; the emptied folder is gone, the user's folder
        // and the output folder itself stay
        Assert.True(Directory.Exists(_outputDirectory));
        Assert.Equal([ManifestPath], Directory.GetFiles(_outputDirectory, "*", SearchOption.AllDirectories));
        Assert.False(Directory.Exists(Path.Join(_outputDirectory, "Ns")));
        Assert.True(Directory.Exists(userFolder));
        Assert.Empty(context.Lines);
    }

    /// <summary>
    ///     Verifies that a folder that still holds a file ApiMark did not write is kept when the stale
    ///     page in it is deleted.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_FolderWithOtherFiles_KeepsFolder()
    {
        // Arrange: an earlier page, then a user file in its folder
        WritePages("api.md", "Ns/Old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Ns/Old.md"], removeStale: true, new InMemoryContext());
        File.WriteAllText(Path.Join(_outputDirectory, "Ns", "notes.txt"), "user");

        // Act: the page is no longer written
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, new InMemoryContext());

        // Assert: the page is gone, the folder and the user file stay
        Assert.False(File.Exists(Path.Join(_outputDirectory, "Ns", "Old.md")));
        Assert.True(File.Exists(Path.Join(_outputDirectory, "Ns", "notes.txt")));
    }

    /// <summary>
    ///     Verifies that a Markdown file the page list does not name is never deleted and gives no warning
    ///     on a later run.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_FileNotInManifest_LeavesFileInPlace()
    {
        // Arrange: an earlier run, then a user page in the output folder
        WritePages("api.md");
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, new InMemoryContext());
        WritePages("user.md", "Ns/user.md");
        var context = new InMemoryContext();

        // Act: the next run writes the same pages
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, context);

        // Assert: the user pages stay, are not listed, and cause no warning
        Assert.True(File.Exists(Path.Join(_outputDirectory, "user.md")));
        Assert.True(File.Exists(Path.Join(_outputDirectory, "Ns", "user.md")));
        Assert.Equal(["api.md"], ReadEntries());
        Assert.Empty(context.Lines);
    }

    /// <summary>
    ///     Verifies that keep mode deletes nothing but lists both the earlier and the new pages, so a
    ///     later normal run deletes the stale ones.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_RemoveStaleFalse_KeepsPagesAndStillListsThem()
    {
        // Arrange: an earlier run wrote two pages
        WritePages("api.md", "Ns/Old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Ns/Old.md"], removeStale: true, new InMemoryContext());
        WritePages("New.md");

        // Act: a keep-mode run writes a different set
        OutputManifest.Update(_outputDirectory, ["api.md", "New.md"], removeStale: false, new InMemoryContext());

        // Assert: nothing deleted; old and new pages are listed
        Assert.True(File.Exists(Path.Join(_outputDirectory, "Ns", "Old.md")));
        Assert.Equal(["New.md", "Ns/Old.md", "api.md"], ReadEntries());

        // Act: a normal run writes the new set again
        OutputManifest.Update(_outputDirectory, ["api.md", "New.md"], removeStale: true, new InMemoryContext());

        // Assert: the page kept earlier is now deleted, with the folder it emptied
        Assert.False(File.Exists(Path.Join(_outputDirectory, "Ns", "Old.md")));
        Assert.False(Directory.Exists(Path.Join(_outputDirectory, "Ns")));
        Assert.Equal(["New.md", "api.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that keep mode carries an earlier entry with the content recorded when ApiMark wrote
    ///     the page, so a page edited in the meantime is recognized as changed and kept by a later
    ///     normal run.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_RemoveStaleFalse_CarriesRecordedContentOfEditedPage()
    {
        // Arrange: an earlier run wrote two pages; the user then edits the one no longer written
        WritePages("api.md", "Old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Old.md"], removeStale: true, new InMemoryContext());
        var linesBefore = ReadLines(null);
        var oldPage = Path.Join(_outputDirectory, "Old.md");
        File.AppendAllText(oldPage, "user notes\n");

        // Act: a keep-mode run that no longer writes Old.md
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: false, new InMemoryContext());

        // Assert: the entry is carried byte for byte, with the content ApiMark wrote
        Assert.Equal(linesBefore, ReadLines(null));

        // Act: a normal run
        var context = new InMemoryContext();
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, context);

        // Assert: the edited page is kept with the user's text, warned about, and no longer listed
        Assert.Equal("# page\nuser notes\n", File.ReadAllText(oldPage));
        var warning = Assert.Single(context.Lines);
        Assert.StartsWith("Warning: did not delete stale page 'Old.md': it changed", warning, StringComparison.Ordinal);
        Assert.Equal(["api.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that a stale page the user edited since ApiMark wrote it is kept with the user's
    ///     content, warned about once, and dropped from the list, and that its folder is kept.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_StalePageEditedByUser_IsKeptWarnedAndDropped()
    {
        // Arrange: an earlier run wrote Ns/Old.md; the user then edits it
        WritePages("api.md", "Ns/Old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Ns/Old.md"], removeStale: true, new InMemoryContext());
        var oldPage = Path.Join(_outputDirectory, "Ns", "Old.md");
        File.AppendAllText(oldPage, "user notes\n");
        var context = new InMemoryContext();

        // Act: a run that no longer writes Ns/Old.md
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, context);

        // Assert: the page and its folder stay, one warning names it, and the list drops it
        Assert.Equal("# page\nuser notes\n", File.ReadAllText(oldPage));
        var warning = Assert.Single(context.Lines);
        Assert.StartsWith("Warning: did not delete stale page 'Ns/Old.md': it changed", warning, StringComparison.Ordinal);
        Assert.Equal(["api.md"], ReadEntries());

        // Act: the next run
        var nextRun = new InMemoryContext();
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, nextRun);

        // Assert: the page is the user's now: kept, and no more warnings
        Assert.True(File.Exists(oldPage));
        Assert.Empty(nextRun.Lines);
    }

    /// <summary>
    ///     Verifies the state a failed second list write leaves: the published list still names a page
    ///     that was deleted, and the user later creates a file at that path. The next run keeps the
    ///     user's file, warns once, and drops the entry.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_ListedPathRecreatedByUser_IsKeptWarnedAndDropped()
    {
        // Arrange: the list names api.md and Old.md with ApiMark's content; Old.md was then deleted
        // without the list being written again (exactly what a failed second write leaves), and the
        // user created a file of their own at that path
        WritePages("api.md", "Old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Old.md"], removeStale: true, new InMemoryContext());
        var oldPage = Path.Join(_outputDirectory, "Old.md");
        File.Delete(oldPage);
        Assert.Equal(["Old.md", "api.md"], ReadEntries());
        File.WriteAllText(oldPage, "# My own notes\n");
        var context = new InMemoryContext();

        // Act: the next run writes only api.md
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, context);

        // Assert: the user's file is kept, one warning names it, and the list no longer names it
        Assert.Equal("# My own notes\n", File.ReadAllText(oldPage));
        var warning = Assert.Single(context.Lines);
        Assert.StartsWith("Warning: did not delete stale page 'Old.md'", warning, StringComparison.Ordinal);
        Assert.Equal(["api.md"], ReadEntries());

        // Act: a later run
        var laterRun = new InMemoryContext();
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, laterRun);

        // Assert: still kept, no more warnings
        Assert.True(File.Exists(oldPage));
        Assert.Empty(laterRun.Lines);
    }

    /// <summary>
    ///     Verifies that a stale entry without a recorded content (a list written before contents were
    ///     recorded) is never deleted: the page is kept, warned about once, and dropped from the list.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_StaleEntryWithoutContentRecord_IsNotDeleted()
    {
        // Arrange: a list whose entries record no content, naming a page that is no longer written
        WritePages("api.md", "Old.md");
        File.WriteAllText(ManifestPath, "api.md\nOld.md\n");
        var context = new InMemoryContext();

        // Act: a run that writes only api.md
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, context);

        // Assert: the page is kept, one warning names it, the list drops it and records api.md's content
        Assert.True(File.Exists(Path.Join(_outputDirectory, "Old.md")));
        var warning = Assert.Single(context.Lines);
        Assert.StartsWith("Warning: did not delete stale page 'Old.md': its page list entry has no record", warning, StringComparison.Ordinal);
        Assert.Equal([ContentHash("# page\n") + " api.md"], ReadLines(null));
    }

    /// <summary>
    ///     Verifies that page list entries that leave the output folder, are rooted, use back slashes or
    ///     dot segments, or are not Markdown pages are ignored with a warning and never deleted.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_UnsafeEntries_NeverDeletesOutsideOrNonPageFiles()
    {
        // Arrange: files outside the folder and a non-page file inside it, all named by a tampered list
        var outsideFile = Path.Join(_tempDirectory, "outside.md");
        File.WriteAllText(outsideFile, "outside");
        WritePages("api.md", "x.md", "Old.md");
        File.WriteAllText(Path.Join(_outputDirectory, "notes.txt"), "user");
        var hash = ContentHash("# page\n");
        string[] unsafeEntries =
        [
            "../outside.md", "/abs.md", "C:/x.md", @"a\..\..\x.md", "sub/../../outside.md", "notes.txt", "./x.md",
            "sub//x.md", ".md", "zzzzzzzzzzzzzzzz Old.md", "0123 Old.md", hash + "  Old.md", hash.ToUpperInvariant() + " Old.md",
            hash + " ../outside.md", hash + " ",
        ];
        File.WriteAllText(ManifestPath, "# tampered\n\n" + string.Join('\n', unsafeEntries) + "\n");
        var context = new InMemoryContext();

        // Act: a run that writes only api.md
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, context);

        // Assert: every named file survives, each bad entry is reported and dropped from the list
        Assert.True(File.Exists(outsideFile));
        Assert.True(File.Exists(Path.Join(_outputDirectory, "x.md")));
        Assert.True(File.Exists(Path.Join(_outputDirectory, "Old.md")));
        Assert.True(File.Exists(Path.Join(_outputDirectory, "notes.txt")));
        Assert.Equal(unsafeEntries.Length, context.Lines.Count);
        Assert.All(context.Lines, line => Assert.StartsWith("Warning: ignored page list entry", line, StringComparison.Ordinal));
        Assert.Equal(["api.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that a page renamed only in case is kept when it is the file just written; on a file
    ///     system that tells case apart, the page with the old spelling is deleted.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_CaseOnlyRename_KeepsRegeneratedPage()
    {
        // Arrange: an earlier run wrote Foo.md, this run writes foo.md (the same file when case is ignored)
        WritePages("Foo.md");
        OutputManifest.Update(_outputDirectory, ["Foo.md"], removeStale: true, new InMemoryContext());
        WritePages("foo.md");
        var caseSensitive = Directory.GetFiles(_outputDirectory, "*.md").Length == 2;

        // Act: record the new spelling
        OutputManifest.Update(_outputDirectory, ["foo.md"], removeStale: true, new InMemoryContext());

        // Assert: the page just written exists; only a case-sensitive folder loses the old spelling
        Assert.True(File.Exists(Path.Join(_outputDirectory, "foo.md")));
        Assert.Single(Directory.GetFiles(_outputDirectory, "*.md"));
        if (caseSensitive)
        {
            Assert.DoesNotContain(Directory.GetFiles(_outputDirectory), path => Path.GetFileName(path) == "Foo.md");
        }

        Assert.Equal(["foo.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that a stale page reached through a linked folder (a junction on Windows, a symbolic
    ///     link elsewhere) is not deleted, is reported, and stays listed.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_StalePageInLinkedFolder_IsNotDeleted()
    {
        // Arrange: a folder outside the output folder, linked into it, with a page the list names
        var targetPage = _scratch.WriteText("target/Page.md", "outside");
        CreateFolderLink("api/Linked", "target");
        WritePages("api.md");
        File.WriteAllText(ManifestPath, $"api.md\n{ContentHash("outside")} Linked/Page.md\n");
        var context = new InMemoryContext();

        // Act: a run that does not write the linked page
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, context);

        // Assert: the page behind the link survives, is reported, and stays listed
        Assert.True(File.Exists(targetPage));
        Assert.Equal("outside", File.ReadAllText(targetPage));
        var warning = Assert.Single(context.Lines);
        Assert.Equal(
            "Warning: did not delete stale page 'Linked/Page.md': it is inside the linked folder 'Linked' (a symbolic link or junction), so it stays listed for a later run.",
            warning);
        Assert.Equal(["Linked/Page.md", "api.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that a stale page that the user replaced by a link (a junction on Windows, a symbolic
    ///     link to a file elsewhere) is not deleted, its target is untouched, and the entry is dropped
    ///     with a warning, because ApiMark never writes a link.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_StalePageReplacedByLink_IsKeptWarnedAndDropped()
    {
        // Arrange: an earlier run wrote Old.md; the user replaced it by a link to a file outside
        WritePages("api.md", "Old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Old.md"], removeStale: true, new InMemoryContext());
        File.Delete(Path.Join(_outputDirectory, "Old.md"));
        var target = OperatingSystem.IsWindows()
            ? _scratch.CreateFolder("target")
            : _scratch.WriteText("target.md", "# page\n");
        var kind = OperatingSystem.IsWindows() ? LinkKind.Junction : LinkKind.SymbolicLinkFile;
        var link = CreateLink(kind, "api/Old.md", OperatingSystem.IsWindows() ? "target" : "target.md");
        var context = new InMemoryContext();

        // Act: the page is no longer written
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, context);

        // Assert: the link and its target stay, one warning names the page, and it is no longer listed
        Assert.True(Path.Exists(link));
        Assert.True(Path.Exists(target));
        var warning = Assert.Single(context.Lines);
        Assert.StartsWith("Warning: did not delete stale page 'Old.md'", warning, StringComparison.Ordinal);
        Assert.Contains("symbolic link or junction", warning, StringComparison.Ordinal);
        Assert.Equal(["api.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that an unchanged stale page that has a second hard link outside the output folder is
    ///     deleted as one name only: the other name keeps the content.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_StalePageWithSecondHardLink_DeletesOnlyItsName()
    {
        // Arrange: an earlier run wrote Old.md, which also has a second name outside the output folder
        WritePages("api.md", "Old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Old.md"], removeStale: true, new InMemoryContext());
        var secondName = CreateLink(LinkKind.HardLink, "outside.md", "api/Old.md");
        var context = new InMemoryContext();

        // Act: the page is no longer written
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, context);

        // Assert: the page's name in the output folder is gone; the second name keeps the content
        Assert.False(PageExists("Old.md"));
        Assert.Equal("# page\n", File.ReadAllText(secondName));
        Assert.Empty(context.Lines);
        Assert.Equal(["api.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that the output folder itself may be reached through a link (a junction on Windows, a
    ///     symbolic link elsewhere): its stale pages are still deleted.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_OutputFolderIsLink_DeletesStalePages()
    {
        // Arrange: pages in a real folder, used through a link to it
        var linkedOutput = CreateFolderLink("linked-api", "api");
        WritePages("api.md", "Ns/Old.md");
        OutputManifest.Update(linkedOutput, ["api.md", "Ns/Old.md"], removeStale: true, new InMemoryContext());
        var context = new InMemoryContext();

        // Act: the next run through the link no longer writes Ns/Old.md
        OutputManifest.Update(linkedOutput, ["api.md"], removeStale: true, context);

        // Assert: the stale page and the folder it emptied are gone; the link and the real folder stay
        Assert.False(PageExists("Ns/Old.md"));
        Assert.False(Directory.Exists(Path.Join(_outputDirectory, "Ns")));
        Assert.True(Directory.Exists(linkedOutput));
        Assert.Empty(context.Lines);
        Assert.Equal(["api.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that an own page list replaced by a link (a junction on Windows, a symbolic link to a
    ///     file elsewhere) is never read: nothing is deleted, the link stays, and one warning is written.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_PageListIsLink_DeletesNothingAndWarns()
    {
        // Arrange: a stale page and a page list that is a link to a list outside the output folder
        WritePages("api.md", "Old.md");
        var outsideList = _scratch.WriteText("outside-list", $"{ContentHash("# page\n")} Old.md\n");
        if (OperatingSystem.IsWindows())
        {
            _scratch.CreateFolder("list-folder");
        }

        var link = CreateLink(
            OperatingSystem.IsWindows() ? LinkKind.Junction : LinkKind.SymbolicLinkFile,
            "api/" + OutputManifest.FileName,
            OperatingSystem.IsWindows() ? "list-folder" : "outside-list");
        var context = new InMemoryContext();

        // Act
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, context);

        // Assert: the stale page and the link stay, the outside list is unchanged, one warning
        Assert.True(PageExists("Old.md"));
        Assert.True(Path.Exists(link));
        Assert.Equal($"{ContentHash("# page\n")} Old.md\n", File.ReadAllText(outsideList));
        var warning = Assert.Single(context.Lines);
        Assert.StartsWith("Warning: could not read the ApiMark page list", warning, StringComparison.Ordinal);
        Assert.Contains("symbolic link or junction", warning, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that a run that deletes stale pages also removes the temporary files that killed
    ///     FileScope writes left behind (<see cref="Scope.IsTemporaryName"/>) once they are old enough, in
    ///     the output folder and in the folders of the pages it wrote or deleted (so a folder that held only
    ///     a stale page and such a leftover is removed too), while a recent temporary file (of a
    ///     write that may still be running) and every file with another name are kept, temporary-looking
    ///     names of earlier ApiMark versions included.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_StaleTemporaryFiles_AreRemovedOnceOld()
    {
        // Arrange: an earlier run, then temporary files of killed writes, old and recent, and other names
        WritePages("api.md", "Ns/Page.md", "Old.md", "Gone/Old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Ns/Page.md", "Old.md", "Gone/Old.md"], removeStale: true, new InMemoryContext());
        var oldTemporary = WriteOldFile("api/.fs-0123456789ab.tmp");
        var oldTemporaryBesideStalePage = WriteOldFile("api/Gone/.fs-111111111111.tmp");
        var oldNestedTemporary = WriteOldFile("api/Ns/.fs-ba9876543210.tmp");
        var recentTemporary = _scratch.WriteText("api/.fs-00000000000f.tmp", "partial");
        string[] otherNames =
        [
            WriteOldFile($"api/{OutputManifest.FileName}.{Guid.NewGuid():N}.tmp"),
            WriteOldFile("api/Ns/.apimark-0123456789ab.tmp"),
            WriteOldFile("api/.fs-ABCDEF012345.tmp"),
            WriteOldFile("api/.fs-0123456789a.tmp"),
        ];
        Assert.True(Scope.IsTemporaryName(Path.GetFileName(oldTemporary)));
        var context = new InMemoryContext();

        // Act: a run that deletes the stale page
        OutputManifest.Update(_outputDirectory, ["api.md", "Ns/Page.md"], removeStale: true, context);

        // Assert: the stale pages, the old temporary files, and the folder they emptied are gone;
        // everything else is kept
        Assert.False(PageExists("Old.md"));
        Assert.False(File.Exists(oldTemporaryBesideStalePage));
        Assert.False(Directory.Exists(Path.Join(_outputDirectory, "Gone")));
        Assert.False(File.Exists(oldTemporary));
        Assert.False(File.Exists(oldNestedTemporary));
        Assert.True(File.Exists(recentTemporary));
        Assert.All(otherNames, name => Assert.True(File.Exists(name), name));
        Assert.Empty(context.Lines);
        Assert.Equal(["Ns/Page.md", "api.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that a run whose stale-page and emptied-folder deletions ran with reduced guarantees
    ///     (simulated through the internal filter, because FileScope reports them only on overlay, network,
    ///     and unknown file systems) still deletes them and writes exactly one <c>Note:</c> line that names
    ///     the output folder, however many deletions were reduced.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_DeletionsWithReducedGuarantees_WriteOneNote()
    {
        // Arrange: an earlier run wrote pages, two of them alone in a folder
        WritePages("api.md", "Old.md", "Ns/A.md", "Ns/B.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Old.md", "Ns/A.md", "Ns/B.md"], removeStale: true, new InMemoryContext());
        var reducedPaths = new List<string>();
        var context = new InMemoryContext();

        // Act: a run that no longer writes them, with every deletion reported as reduced
        OutputManifest.Update(
            _outputDirectory,
            null,
            ["api.md"],
            removeStale: true,
            context,
            static (_, state) => state,
            reducedFilter: (path, _) =>
            {
                reducedPaths.Add(Path.GetRelativePath(_outputDirectory, path).Replace('\\', '/'));
                return true;
            });

        // Assert: the pages and the emptied folder are gone, every deletion was seen, and one note names the folder
        Assert.False(PageExists("Old.md"));
        Assert.False(Directory.Exists(Path.Join(_outputDirectory, "Ns")));
        Assert.Equal(["Ns", "Ns/A.md", "Ns/B.md", "Old.md"], reducedPaths.Order(StringComparer.Ordinal));
        var note = Assert.Single(context.Lines);
        Assert.Equal(
            $"Note: the file system of the output folder '{_outputDirectory}' could not confirm file identity for deletions, " +
            "so ApiMark checked the stale pages and emptied folders it deleted by name.",
            note);
        Assert.Equal(["api.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that an emptied-folder deletion alone that ran with reduced guarantees writes the one
    ///     <c>Note:</c> line, while a run whose deletions ran with full guarantees writes none.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_FolderDeletionWithReducedGuarantees_WritesNote()
    {
        // Arrange: two earlier runs, each with one page alone in a folder
        WritePages("api.md", "Full/Old.md", "Reduced/Old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Full/Old.md", "Reduced/Old.md"], removeStale: true, new InMemoryContext());
        var fullRun = new InMemoryContext();
        var reducedRun = new InMemoryContext();

        // Act: a run that deletes one page with full guarantees, then one whose folder deletion is reduced
        OutputManifest.Update(
            _outputDirectory,
            null,
            ["api.md", "Reduced/Old.md"],
            removeStale: true,
            fullRun,
            static (_, state) => state,
            reducedFilter: static (_, _) => false);
        OutputManifest.Update(
            _outputDirectory,
            null,
            ["api.md"],
            removeStale: true,
            reducedRun,
            static (_, state) => state,
            reducedFilter: (path, _) => string.Equals(Path.GetFileName(path), "Reduced", StringComparison.Ordinal));

        // Assert: both folders are gone; only the run with the reduced folder deletion wrote the note
        Assert.False(Directory.Exists(Path.Join(_outputDirectory, "Full")));
        Assert.False(Directory.Exists(Path.Join(_outputDirectory, "Reduced")));
        Assert.Empty(fullRun.Lines);
        var note = Assert.Single(reducedRun.Lines);
        Assert.StartsWith($"Note: the file system of the output folder '{_outputDirectory}' could not confirm file identity", note, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that keep mode removes no temporary file, however old: it deletes nothing.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_RemoveStaleFalse_KeepsStaleTemporaryFiles()
    {
        // Arrange: an earlier run, then an old temporary file of a killed write
        WritePages("api.md");
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, new InMemoryContext());
        var oldTemporary = WriteOldFile("api/.fs-0123456789ab.tmp");

        // Act: a keep-mode run
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: false, new InMemoryContext());

        // Assert: the temporary file is still there
        Assert.True(File.Exists(oldTemporary));
    }

    /// <summary>
    ///     Writes a file below the scratch folder whose last write time is an hour ago.
    /// </summary>
    /// <param name="relativePath">The path below the scratch folder, with <c>/</c> separators.</param>
    /// <returns>The full path of the file.</returns>
    private string WriteOldFile(string relativePath)
    {
        var path = _scratch.WriteText(relativePath, "partial");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-1));
        return path;
    }

    /// <summary>
    ///     Verifies that a stale page that cannot be deleted (read-only on Windows) is reported and stays
    ///     listed so a later run retries. Skipped where read-only files can be deleted.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_StaleFileCannotBeDeleted_WarnsAndKeepsListingIt()
    {
        // Arrange: only Windows refuses to delete a read-only file
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Read-only files can be deleted on this platform.");
        }

        WritePages("api.md", "Old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Old.md"], removeStale: true, new InMemoryContext());
        var oldPage = Path.Join(_outputDirectory, "Old.md");
        File.SetAttributes(oldPage, FileAttributes.ReadOnly);
        var context = new InMemoryContext();

        // Act: the page is no longer written
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, context);

        // Assert: the page is still there, reported, and still listed
        Assert.True(File.Exists(oldPage));
        var warning = Assert.Single(context.Lines);
        Assert.StartsWith("Warning: could not check or delete stale page 'Old.md'", warning, StringComparison.Ordinal);
        Assert.Equal(["Old.md", "api.md"], ReadEntries());

        // Act: once the page may be deleted, the next run removes it
        File.SetAttributes(oldPage, FileAttributes.Normal);
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, new InMemoryContext());

        // Assert: the retry succeeded
        Assert.False(File.Exists(oldPage));
        Assert.Equal(["api.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that a written path that is not a relative page path inside the folder is rejected
    ///     before anything is deleted or written.
    /// </summary>
    /// <param name="writtenFile">The invalid written path.</param>
    [Theory]
    [InlineData("../api.md")]
    [InlineData("api.txt")]
    [InlineData(@"Ns\api.md")]
    public void OutputManifest_Update_InvalidWrittenFile_ThrowsArgumentException(string writtenFile)
    {
        // Act / Assert: the call is rejected and no page list is written
        Assert.Throws<ArgumentException>(() =>
            OutputManifest.Update(_outputDirectory, [writtenFile], removeStale: true, new InMemoryContext()));
        Assert.False(File.Exists(ManifestPath));
    }

    /// <summary>
    ///     Verifies that a run that wrote nothing into a folder that does not exist creates nothing.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_NothingWrittenAndNoFolder_CreatesNothing()
    {
        // Arrange: a folder that does not exist
        var missing = Path.Join(_tempDirectory, "missing");

        // Act: record an empty run
        OutputManifest.Update(missing, [], removeStale: true, new InMemoryContext());

        // Assert: the folder was not created
        Assert.False(Directory.Exists(missing));
    }

    /// <summary>
    ///     Verifies that a page written by this run that cannot be read back (see <see cref="DenyRead"/>)
    ///     is listed without a recorded content and with a warning, so a later run never deletes it.
    ///     Skipped where the page can still be read (for example when the tests run as root).
    /// </summary>
    [Fact]
    public void OutputManifest_Update_WrittenPageCannotBeRead_ListsItWithoutContentRecord()
    {
        // Arrange: this run wrote two pages, one of which cannot be read
        WritePages("api.md", "Locked.md");
        var lockedPage = Path.Join(_outputDirectory, "Locked.md");
        var context = new InMemoryContext();

        using (DenyRead(lockedPage))
        {
            if (CanRead(lockedPage))
            {
                Assert.Skip(DenyReadSkipReason);
            }

            // Act: record the pages while one cannot be read
            OutputManifest.Update(_outputDirectory, ["api.md", "Locked.md"], removeStale: true, context);
        }

        // Assert: one warning; the locked page is listed without a recorded content
        var warning = Assert.Single(context.Lines);
        Assert.StartsWith("Warning: could not read page 'Locked.md' to record its content", warning, StringComparison.Ordinal);
        Assert.Equal(["Locked.md", ContentHash("# page\n") + " api.md"], ReadLines(null));

        // Act: a later run no longer writes it
        var laterRun = new InMemoryContext();
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, laterRun);

        // Assert: it is never deleted, only warned about and dropped
        Assert.True(File.Exists(lockedPage));
        Assert.Contains("has no record", Assert.Single(laterRun.Lines), StringComparison.Ordinal);
        Assert.Equal(["api.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that a stale page that cannot be read to check its content (see <see cref="DenyRead"/>)
    ///     is not deleted, is warned about, and stays listed with its recorded content, so a later run
    ///     deletes it. Skipped where the page can still be read (for example when the tests run as root).
    /// </summary>
    [Fact]
    public void OutputManifest_Update_StalePageCannotBeRead_IsKeptAndStillListed()
    {
        // Arrange: an earlier run listed a page that this run no longer writes, now unreadable
        WritePages("api.md", "Old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Old.md"], removeStale: true, new InMemoryContext());
        var linesBefore = ReadLines(null);
        var oldPage = Path.Join(_outputDirectory, "Old.md");
        var context = new InMemoryContext();
        string expectedWarning;

        using (DenyRead(oldPage))
        {
            if (CanRead(oldPage))
            {
                Assert.Skip(DenyReadSkipReason);
            }

            // Where the denial also blocks inspecting the page (no read permission outside Windows),
            // the page cannot even be checked; where only reading is blocked (a Windows sharing lock),
            // it is found and cannot be read. Ask the same probe the page list machinery uses
            using (var scope = CreateBlockScope())
            {
                expectedWarning = OutputManifest.GetPathState(scope, oldPage) == OutputManifest.PathState.File
                    ? "Warning: could not check or delete stale page 'Old.md'"
                    : "Warning: could not check stale page 'Old.md'";
            }

            // Act: run while the stale page cannot be read
            OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, context);
        }

        // Assert: the page is kept, one warning names it, and the list still records its content
        Assert.True(File.Exists(oldPage));
        var warning = Assert.Single(context.Lines);
        Assert.StartsWith(expectedWarning, warning, StringComparison.Ordinal);
        Assert.Equal(linesBefore, ReadLines(null));

        // Act: once it can be read, the next run deletes it
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, new InMemoryContext());

        // Assert: the unchanged page is gone
        Assert.False(File.Exists(oldPage));
        Assert.Equal(["api.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that a stale page replaced while FileScope holds it for the content check (a file with
    ///     the same bytes renamed over it) is not deleted on Linux and macOS, where the check finds the
    ///     name no longer holds the checked file: it is warned about and stays listed with its recorded
    ///     content, so a later run checks it again and deletes it. Skipped on Windows, where the held page
    ///     cannot be replaced (see <see cref="OutputManifest_Update_StalePageReplacedWhileChecked_ReplacementIsRefused"/>).
    /// </summary>
    [Fact]
    public void OutputManifest_Update_StalePageReplacedWhileChecked_IsKeptAndStillListed()
    {
        // Arrange: only Linux and macOS let another process replace the page while it is checked
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("On Windows the page is held while it is checked, so it cannot be replaced.");
        }

        WritePages("api.md", "Old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Old.md"], removeStale: true, new InMemoryContext());
        var linesBefore = ReadLines(null);
        var oldPage = Path.Join(_outputDirectory, "Old.md");
        var context = new InMemoryContext();
        var replaced = new List<string>();

        // Act: run while another file with the same bytes replaces the page during its check
        OutputManifest.Update(
            _outputDirectory,
            null,
            ["api.md"],
            removeStale: true,
            context,
            static (_, state) => state,
            whileChecking: path =>
            {
                ReplaceWithSameContent(path);
                replaced.Add(Path.GetFileName(path));
            });

        // Assert: the replacing file is kept, one warning names the page, and the list is unchanged
        Assert.Equal(["Old.md"], replaced);
        Assert.True(File.Exists(oldPage));
        var warning = Assert.Single(context.Lines);
        Assert.Equal(
            "Warning: did not delete stale page 'Old.md': it was replaced or changed while ApiMark checked it, so it stays listed for a later run.",
            warning);
        Assert.Equal(linesBefore, ReadLines(null));

        // Act: the next run checks the page again and finds the content ApiMark wrote
        var nextRun = new InMemoryContext();
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, nextRun);

        // Assert: the unchanged page is now deleted
        Assert.False(File.Exists(oldPage));
        Assert.Empty(nextRun.Lines);
        Assert.Equal(["api.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that on Windows a stale page cannot be replaced while FileScope holds it for the content
    ///     check, so the file that is deleted is always the file whose content was checked. Skipped on Linux
    ///     and macOS (see <see cref="OutputManifest_Update_StalePageReplacedWhileChecked_IsKeptAndStillListed"/>).
    /// </summary>
    [Fact]
    public void OutputManifest_Update_StalePageReplacedWhileChecked_ReplacementIsRefused()
    {
        // Arrange: only Windows holds the page against replacement while it is checked
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("On Linux and macOS the page can be replaced while it is checked.");
        }

        WritePages("api.md", "Old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Old.md"], removeStale: true, new InMemoryContext());
        var oldPage = Path.Join(_outputDirectory, "Old.md");
        var context = new InMemoryContext();
        Exception? refusal = null;

        // Act: run while another file tries to replace the page during its check
        OutputManifest.Update(
            _outputDirectory,
            null,
            ["api.md"],
            removeStale: true,
            context,
            static (_, state) => state,
            whileChecking: path => refusal = Record.Exception(() => ReplaceWithSameContent(path)));

        // Assert: the replacement was refused, and the checked page is deleted and no longer listed
        Assert.True(refusal is IOException or UnauthorizedAccessException, refusal?.ToString() ?? "the replacement was not refused");
        Assert.False(File.Exists(oldPage));
        Assert.Empty(context.Lines);
        Assert.Equal(["api.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that when one of two stale pages is deleted and the other is replaced while it is
    ///     checked, the deleted page is no longer listed while the replaced page is kept and stays listed
    ///     with its recorded content, so a later run checks it again and deletes it. Both deletion orders
    ///     are covered. Skipped on Windows, where the held page cannot be replaced.
    /// </summary>
    /// <param name="deletedPage">The stale page that is deleted.</param>
    /// <param name="replacedPage">The stale page that is replaced during its check.</param>
    [Theory]
    [InlineData("A.md", "B.md")]
    [InlineData("B.md", "A.md")]
    public void OutputManifest_Update_OneOfTwoStalePagesReplacedWhileChecked_DeletesOtherAndKeepsItListed(string deletedPage, string replacedPage)
    {
        // Arrange: only Linux and macOS let another process replace the page while it is checked
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("On Windows the page is held while it is checked, so it cannot be replaced.");
        }

        WritePages("api.md", deletedPage, replacedPage);
        OutputManifest.Update(_outputDirectory, ["api.md", deletedPage, replacedPage], removeStale: true, new InMemoryContext());
        var context = new InMemoryContext();

        // Act: run while another file with the same bytes replaces one page during its check
        OutputManifest.Update(
            _outputDirectory,
            null,
            ["api.md"],
            removeStale: true,
            context,
            static (_, state) => state,
            whileChecking: path =>
            {
                if (string.Equals(Path.GetFileName(path), replacedPage, StringComparison.Ordinal))
                {
                    ReplaceWithSameContent(path);
                }
            });

        // Assert: the other page is gone and no longer listed; the replaced page is kept, warned about,
        // and still listed with the content ApiMark wrote
        Assert.False(PageExists(deletedPage));
        Assert.True(PageExists(replacedPage));
        var warning = Assert.Single(context.Lines);
        Assert.Equal(
            $"Warning: did not delete stale page '{replacedPage}': it was replaced or changed while ApiMark checked it, so it stays listed for a later run.",
            warning);
        Assert.Equal([ContentHash("# page\n") + " " + replacedPage, ContentHash("# page\n") + " api.md"], ReadLines(null));

        // Act: the next run checks the kept page again and finds the content ApiMark wrote
        var nextRun = new InMemoryContext();
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, nextRun);

        // Assert: the kept page is now deleted
        Assert.False(PageExists(replacedPage));
        Assert.Empty(nextRun.Lines);
        Assert.Equal(["api.md"], ReadEntries());
    }

    /// <summary>
    ///     Replaces a file by renaming another file with the same bytes (<c># page</c>) over it.
    /// </summary>
    /// <param name="path">The full path of the file to replace.</param>
    private void ReplaceWithSameContent(string path)
    {
        var replacement = Path.Join(_tempDirectory, "replacement.md");
        File.WriteAllText(replacement, "# page\n");
        File.Move(replacement, path, overwrite: true);
    }

    /// <summary>
    ///     Verifies that when one of two stale pages is deleted and the other cannot be deleted (read-only on
    ///     Windows), the deleted page is no longer listed while the other stays listed with its recorded
    ///     content, so a later run retries it. Skipped where read-only files can be deleted.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_OneOfTwoStaleFilesCannotBeDeleted_DeletesOtherAndKeepsItListed()
    {
        // Arrange: only Windows refuses to delete a read-only file
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Read-only files can be deleted on this platform.");
        }

        WritePages("api.md", "A.md", "B.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "A.md", "B.md"], removeStale: true, new InMemoryContext());
        var lockedPage = Path.Join(_outputDirectory, "A.md");
        File.SetAttributes(lockedPage, FileAttributes.ReadOnly);
        var context = new InMemoryContext();

        // Act: neither page is written any more
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, context);

        // Assert: the deletable page is gone and no longer listed; the read-only page is kept, reported,
        // and still listed with the content ApiMark wrote
        Assert.False(PageExists("B.md"));
        Assert.True(File.Exists(lockedPage));
        var warning = Assert.Single(context.Lines);
        Assert.StartsWith("Warning: could not check or delete stale page 'A.md'", warning, StringComparison.Ordinal);
        Assert.Equal([ContentHash("# page\n") + " A.md", ContentHash("# page\n") + " api.md"], ReadLines(null));

        // Act: once the page may be deleted, the next run removes it
        File.SetAttributes(lockedPage, FileAttributes.Normal);
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, new InMemoryContext());

        // Assert: the retry succeeded
        Assert.False(File.Exists(lockedPage));
        Assert.Equal(["api.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that an earlier page list that exists but cannot be read (see <see cref="DenyRead"/>)
    ///     makes the run delete nothing and leave the list unchanged, so a later run that can read it
    ///     still deletes the stale page. Skipped where the list can still be read (for example as root).
    /// </summary>
    [Fact]
    public void OutputManifest_Update_UnreadablePageList_DeletesNothingAndKeepsList()
    {
        // Arrange: an earlier run listed a page that this run no longer writes
        WritePages("api.md", "Old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Old.md"], removeStale: true, new InMemoryContext());
        var oldPage = Path.Join(_outputDirectory, "Old.md");
        var context = new InMemoryContext();

        using (DenyRead(ManifestPath))
        {
            if (CanRead(ManifestPath))
            {
                Assert.Skip(DenyReadSkipReason);
            }

            // Act: run while the list cannot be read
            OutputManifest.Update(_outputDirectory, ["api.md", "New.md"], removeStale: true, context);
        }

        // Assert: nothing deleted, a warning, and the list still names the earlier pages
        Assert.True(File.Exists(oldPage));
        var warning = Assert.Single(context.Lines);
        Assert.StartsWith("Warning: could not read the ApiMark page list", warning, StringComparison.Ordinal);
        Assert.Equal(["Old.md", "api.md"], ReadEntries());

        // Act: once the list can be read, the next run deletes the stale page
        WritePages("New.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "New.md"], removeStale: true, new InMemoryContext());

        // Assert: ownership was kept, so the stale page is gone
        Assert.False(File.Exists(oldPage));
        Assert.Equal(["New.md", "api.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that a run whose page list cannot be written (a read-only list on Windows, a read-only
    ///     output folder elsewhere) deletes no stale page, warns, and leaves no temporary file, so a later
    ///     run that can write the list still deletes the page. Both blocks refuse the write before the
    ///     replacement, so the earlier list is left byte for byte; a refusal after the replacement (which
    ///     leaves the new list, naming the same stale page) cannot be provoked portably.
    ///     Skipped where the output folder stays writable (for example when running as root).
    /// </summary>
    [Fact]
    public void OutputManifest_Update_PageListCannotBeWritten_DeletesNothingAndKeepsList()
    {
        // Arrange: an earlier run listed a page in a subfolder that this run no longer writes
        WritePages("api.md", "Ns/Old.md", "New.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Ns/Old.md"], removeStale: true, new InMemoryContext());
        var oldPage = Path.Join(_outputDirectory, "Ns", "Old.md");
        var listBefore = File.ReadAllBytes(ManifestPath);
        var context = new InMemoryContext();

        // Block the list: Windows refuses to replace a read-only file; elsewhere a read-only root
        // refuses the temporary list, while the stale page's own folder stays writable
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(ManifestPath, FileAttributes.ReadOnly);
        }
        else
        {
            File.SetUnixFileMode(_outputDirectory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        try
        {
            if (!OperatingSystem.IsWindows() && CanCreateFile(_outputDirectory))
            {
                Assert.Skip("A read-only folder can still be written on this platform (for example as root).");
            }

            // Act: run while the list cannot be written
            OutputManifest.Update(_outputDirectory, ["api.md", "New.md"], removeStale: true, context);
        }
        finally
        {
            if (OperatingSystem.IsWindows())
            {
                File.SetAttributes(ManifestPath, FileAttributes.Normal);
            }
            else
            {
                File.SetUnixFileMode(
                    _outputDirectory,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        // Assert: nothing deleted, the list unchanged, one warning, and no temporary file left
        Assert.True(File.Exists(oldPage));
        Assert.Equal(listBefore, File.ReadAllBytes(ManifestPath));
        var warning = Assert.Single(context.Lines);
        Assert.StartsWith("Warning: could not write the ApiMark page list", warning, StringComparison.Ordinal);
        Assert.Empty(context.Errors);
        Assert.Empty(Directory.GetFiles(_outputDirectory, "*.tmp"));

        // Act: once the list can be written, the next run deletes the stale page
        OutputManifest.Update(_outputDirectory, ["api.md", "New.md"], removeStale: true, new InMemoryContext());

        // Assert: ownership was kept, so the stale page is gone, with the folder it emptied
        Assert.False(File.Exists(oldPage));
        Assert.False(Directory.Exists(Path.Join(_outputDirectory, "Ns")));
        Assert.Equal(["New.md", "api.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that a page list that still names a stale page, as left by a run that stopped after
    ///     publishing its list but before deleting, makes the next run delete that page.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_ListNamesStalePageLeftByStoppedRun_NextRunDeletesIt()
    {
        // Arrange: the state a run that wrote only api.md leaves when it stops after the first publish:
        // its list names api.md and the stale page it was about to delete, which is still on disk
        WritePages("api.md", "Ns/Old.md");
        File.WriteAllText(
            ManifestPath,
            "# ApiMark page list v2: files ApiMark wrote to this folder, each after the start of its SHA-256. Do not edit.\n" +
            "# A later run deletes listed files that it does not write again, if they are unchanged.\n" +
            $"{ContentHash("# page\n")} Ns/Old.md\n{ContentHash("# page\n")} api.md\n");
        var context = new InMemoryContext();

        // Act: the next run writes api.md again
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, context);

        // Assert: the stale page and the folder it emptied are gone, and the list names only api.md
        Assert.False(File.Exists(Path.Join(_outputDirectory, "Ns", "Old.md")));
        Assert.False(Directory.Exists(Path.Join(_outputDirectory, "Ns")));
        Assert.Equal(["api.md"], ReadEntries());
        Assert.Empty(context.Lines);
    }

    /// <summary>
    ///     Verifies that a run with a key writes its pages to the keyed page list, with the key in lower
    ///     case, and does not write the plain page list.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_WithKey_WritesKeyedPageListOnly()
    {
        // Arrange: the pages of a run with a key
        WritePages("api.md", "Ns/A.md");

        // Act: record the pages under the key "Docs"
        OutputManifest.Update(_outputDirectory, "Docs", ["api.md", "Ns/A.md"], removeStale: true, new InMemoryContext());

        // Assert: only .apimark-manifest-docs exists, and it names the pages
        Assert.Equal(["Ns/A.md", "api.md"], ReadEntries("docs"));
        Assert.False(File.Exists(ManifestPath));
        Assert.Equal(
            [OutputManifest.FileName + "-docs"],
            Directory.GetFiles(_outputDirectory, OutputManifest.FileName + "*").Select(Path.GetFileName));
    }

    /// <summary>
    ///     Verifies that keys that differ only in case name the same page list, so a later run with the
    ///     other spelling still deletes the stale pages of the earlier run.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_KeyDiffersOnlyInCase_UsesSamePageList()
    {
        // Arrange: a run with the key "Docs" wrote a.md and b.md
        WritePages("a.md", "b.md");
        OutputManifest.Update(_outputDirectory, "Docs", ["a.md", "b.md"], removeStale: true, new InMemoryContext());

        // Act: a run with the key "docs" writes only a.md
        OutputManifest.Update(_outputDirectory, "docs", ["a.md"], removeStale: true, new InMemoryContext());

        // Assert: b.md was the same list's stale page, so it is gone
        Assert.True(File.Exists(Path.Join(_outputDirectory, "a.md")));
        Assert.False(File.Exists(Path.Join(_outputDirectory, "b.md")));
        Assert.Equal(["a.md"], ReadEntries("docs"));
    }

    /// <summary>
    ///     Verifies that two outputs with different page lists in one folder keep each other's pages
    ///     across reruns, and that each still deletes its own stale pages but never a user's file.
    /// </summary>
    /// <param name="firstKey">Key of the first output; null for the plain page list.</param>
    /// <param name="secondKey">Key of the second output.</param>
    [Theory]
    [InlineData(null, "b")]
    [InlineData("a", "b")]
    public void OutputManifest_Update_TwoPageListsShareFolder_EachDeletesOnlyItsOwnStalePages(string? firstKey, string secondKey)
    {
        // Arrange: a user's file, and the pages of both outputs (both write api.md)
        WritePages("notes.md", "api.md", "x1.md", "x2.md", "y1.md", "y2.md");

        // Act: both outputs run, then both run again with the same pages
        OutputManifest.Update(_outputDirectory, firstKey, ["api.md", "x1.md", "x2.md"], removeStale: true, new InMemoryContext());
        OutputManifest.Update(_outputDirectory, secondKey, ["api.md", "y1.md", "y2.md"], removeStale: true, new InMemoryContext());
        OutputManifest.Update(_outputDirectory, firstKey, ["api.md", "x1.md", "x2.md"], removeStale: true, new InMemoryContext());
        OutputManifest.Update(_outputDirectory, secondKey, ["api.md", "y1.md", "y2.md"], removeStale: true, new InMemoryContext());

        // Assert: no output deleted the other's pages
        Assert.All(["notes.md", "api.md", "x1.md", "x2.md", "y1.md", "y2.md"], page => Assert.True(PageExists(page), page));

        // Act: each output stops writing one of its pages
        OutputManifest.Update(_outputDirectory, firstKey, ["api.md", "x1.md"], removeStale: true, new InMemoryContext());
        OutputManifest.Update(_outputDirectory, secondKey, ["api.md", "y1.md"], removeStale: true, new InMemoryContext());

        // Assert: each output's stale page is gone; the shared page, the current pages and the user's file stay
        Assert.False(PageExists("x2.md"));
        Assert.False(PageExists("y2.md"));
        Assert.All(["notes.md", "api.md", "x1.md", "y1.md"], page => Assert.True(PageExists(page), page));
        Assert.Equal(["api.md", "x1.md"], ReadEntries(firstKey));
        Assert.Equal(["api.md", "y1.md"], ReadEntries(secondKey));
    }

    /// <summary>
    ///     Verifies that a stale page that another page list also names (in any case) is kept on disk,
    ///     dropped from this output's list, and reported in exactly one <c>Note:</c> line that names the
    ///     other list.
    /// </summary>
    /// <param name="otherEntry">How the other page list spells the shared page.</param>
    [Theory]
    [InlineData("shared/p.md")]
    [InlineData("Shared/P.md")]
    public void OutputManifest_Update_StalePageListedByOtherPageList_IsKeptAndNoted(string otherEntry)
    {
        // Arrange: list b names the shared page; list a wrote it and api.md
        WritePages("api.md", "shared/p.md");
        OutputManifest.Update(_outputDirectory, "b", [otherEntry], removeStale: true, new InMemoryContext());
        OutputManifest.Update(_outputDirectory, "a", ["api.md", "shared/p.md"], removeStale: true, new InMemoryContext());
        var context = new InMemoryContext();

        // Act: list a stops writing the shared page
        OutputManifest.Update(_outputDirectory, "a", ["api.md"], removeStale: true, context);

        // Assert: the page stays, list a no longer names it, and one note names list b
        Assert.True(PageExists("shared/p.md"));
        Assert.Equal(["api.md"], ReadEntries("a"));
        var note = Assert.Single(context.Lines);
        Assert.StartsWith("Note: kept 1 stale page(s)", note, StringComparison.Ordinal);
        Assert.Contains(OutputManifest.FileName + "-b", note, StringComparison.Ordinal);
        Assert.Empty(context.Errors);
    }

    /// <summary>
    ///     Verifies that a page that both lists named is deleted once neither output writes it any more,
    ///     so two lists never protect a stale page from each other for good.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_SharedPageNoLongerWrittenByEither_IsDeletedByLaterRun()
    {
        // Arrange: lists a and b both wrote the shared page; list a has already stopped writing it
        WritePages("api.md", "shared/p.md");
        OutputManifest.Update(_outputDirectory, "a", ["api.md", "shared/p.md"], removeStale: true, new InMemoryContext());
        OutputManifest.Update(_outputDirectory, "b", ["api.md", "shared/p.md"], removeStale: true, new InMemoryContext());
        OutputManifest.Update(_outputDirectory, "a", ["api.md"], removeStale: true, new InMemoryContext());
        Assert.True(PageExists("shared/p.md"));

        // Act: list b stops writing it too
        OutputManifest.Update(_outputDirectory, "b", ["api.md"], removeStale: true, new InMemoryContext());

        // Assert: the page and the folder it leaves empty are gone; api.md stays
        Assert.False(PageExists("shared/p.md"));
        Assert.False(Directory.Exists(Path.Join(_outputDirectory, "shared")));
        Assert.True(PageExists("api.md"));
    }

    /// <summary>
    ///     Verifies that the first run of an output does not count the pages another page list names as
    ///     unlisted Markdown files in its warning.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_NoPreviousManifest_IgnoresPagesOfOtherPageLists()
    {
        // Arrange: list b names b.md; user.md is the user's file
        WritePages("b.md", "user.md", "a.md");
        OutputManifest.Update(_outputDirectory, "b", ["b.md"], removeStale: true, new InMemoryContext());
        var context = new InMemoryContext();

        // Act: the first run of list a
        OutputManifest.Update(_outputDirectory, "a", ["a.md"], removeStale: true, context);

        // Assert: the warning counts only the user's file, and nothing was deleted
        var warning = Assert.Single(context.Lines);
        Assert.StartsWith("Warning:", warning, StringComparison.Ordinal);
        Assert.Contains(" 1 Markdown file(s)", warning, StringComparison.Ordinal);
        Assert.True(PageExists("b.md"));
        Assert.True(PageExists("user.md"));
    }

    /// <summary>
    ///     Verifies that when another page list cannot be read (see <see cref="DenyRead"/>), the run
    ///     deletes nothing, warns once, and still lists its earlier and new pages, so a later run deletes
    ///     the stale page. Skipped where the list can still be read (for example as root).
    /// </summary>
    [Fact]
    public void OutputManifest_Update_OtherPageListUnreadable_DeletesNothingAndListsAllPages()
    {
        // Arrange: list a wrote old.md, which it will not write again; list b exists
        WritePages("api.md", "old.md", "new.md", "b.md");
        OutputManifest.Update(_outputDirectory, "a", ["api.md", "old.md"], removeStale: true, new InMemoryContext());
        OutputManifest.Update(_outputDirectory, "b", ["b.md"], removeStale: true, new InMemoryContext());
        var otherList = PageListPath("b");
        var context = new InMemoryContext();

        using (DenyRead(otherList))
        {
            if (CanRead(otherList))
            {
                Assert.Skip(DenyReadSkipReason);
            }

            // Act: run list a while list b cannot be read
            OutputManifest.Update(_outputDirectory, "a", ["api.md", "new.md"], removeStale: true, context);
        }

        // Assert: nothing deleted, one warning names list b, and list a names all its pages
        Assert.True(PageExists("old.md"));
        var warning = Assert.Single(context.Lines);
        Assert.StartsWith("Warning: could not read the ApiMark page list", warning, StringComparison.Ordinal);
        Assert.Contains(OutputManifest.FileName + "-b", warning, StringComparison.Ordinal);
        Assert.Equal(["api.md", "new.md", "old.md"], ReadEntries("a"));

        // Act: once list b can be read, the next run deletes the stale page
        OutputManifest.Update(_outputDirectory, "a", ["api.md", "new.md"], removeStale: true, new InMemoryContext());

        // Assert: the stale page is gone, the other list's page stays
        Assert.False(PageExists("old.md"));
        Assert.True(PageExists("b.md"));
        Assert.Equal(["api.md", "new.md"], ReadEntries("a"));
    }

    /// <summary>
    ///     Verifies that a folder with a page list name counts as another page list that cannot be read,
    ///     so the run deletes nothing and warns once, and that a folder with an old temporary list name
    ///     is neither deleted nor read as a list.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_OtherPageListIsFolder_DeletesNothingAndWarns()
    {
        // Arrange: list a wrote old.md, which it will not write again; folders with a page list name and
        // with an old temporary list name
        WritePages("api.md", "old.md", "new.md");
        OutputManifest.Update(_outputDirectory, "a", ["api.md", "old.md"], removeStale: true, new InMemoryContext());
        var otherFolder = Path.Join(_outputDirectory, OutputManifest.FileName + "-other");
        var temporaryFolder = Path.Join(_outputDirectory, $"{OutputManifest.FileName}-a.{Guid.NewGuid():N}.tmp");
        Directory.CreateDirectory(otherFolder);
        Directory.CreateDirectory(temporaryFolder);
        Directory.SetLastWriteTimeUtc(temporaryFolder, DateTime.UtcNow.AddHours(-1));
        var context = new InMemoryContext();

        // Act
        OutputManifest.Update(_outputDirectory, "a", ["api.md", "new.md"], removeStale: true, context);

        // Assert: nothing deleted, one warning names the folder, list a names all its pages, and both
        // folders are kept
        Assert.True(PageExists("old.md"));
        var warning = Assert.Single(context.Lines);
        Assert.StartsWith("Warning: could not read the ApiMark page list", warning, StringComparison.Ordinal);
        Assert.Contains(OutputManifest.FileName + "-other", warning, StringComparison.Ordinal);
        Assert.Equal(["api.md", "new.md", "old.md"], ReadEntries("a"));
        Assert.True(Directory.Exists(otherFolder));
        Assert.True(Directory.Exists(temporaryFolder));

        // Act: once the folder is gone, the next run deletes the stale page
        Directory.Delete(otherFolder);
        OutputManifest.Update(_outputDirectory, "a", ["api.md", "new.md"], removeStale: true, new InMemoryContext());

        // Assert: the stale page is gone
        Assert.False(PageExists("old.md"));
        Assert.Equal(["api.md", "new.md"], ReadEntries("a"));
    }

    /// <summary>
    ///     Verifies that a key outside the safe grammar is rejected before anything on disk changes, so a
    ///     key can never name a file outside the output folder.
    /// </summary>
    /// <param name="key">The invalid key.</param>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a.b")]
    [InlineData("../x")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("-a")]
    [InlineData("é")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void OutputManifest_Update_InvalidKey_ThrowsArgumentException(string key)
    {
        // Arrange: an earlier plain list with a page this run does not write
        WritePages("api.md", "old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "old.md"], removeStale: true, new InMemoryContext());
        var before = Directory.GetFiles(_outputDirectory, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToArray();

        // Act / Assert: the key is rejected
        var exception = Assert.Throws<ArgumentException>(
            () => OutputManifest.Update(_outputDirectory, key, ["api.md"], removeStale: true, new InMemoryContext()));
        Assert.Equal("key", exception.ParamName);

        // Assert: nothing on disk changed
        Assert.Equal(before, Directory.GetFiles(_outputDirectory, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(["api.md", "old.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies the page list key grammar: 1 to 64 ASCII letters, digits, '-' and '_', starting with
    ///     a letter or digit.
    /// </summary>
    /// <param name="key">The value to check.</param>
    /// <param name="expected">Whether it is a valid key.</param>
    [Theory]
    [InlineData("a", true)]
    [InlineData("A1", true)]
    [InlineData("docs_api-2", true)]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData(" ", false)]
    [InlineData("a.b", false)]
    [InlineData("../x", false)]
    [InlineData("a/b", false)]
    [InlineData("a\\b", false)]
    [InlineData("-a", false)]
    [InlineData("_a", false)]
    [InlineData("é", false)]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", false)]
    public void OutputManifest_IsValidKey_ReturnsExpected(string? key, bool expected)
    {
        // Act / Assert: the grammar decides
        Assert.Equal(expected, OutputManifest.IsValidKey(key));
    }

    /// <summary>
    ///     Verifies that no key gives the plain page list name and a key gives the keyed name in lower case.
    /// </summary>
    [Fact]
    public void OutputManifest_GetFileName_ReturnsPlainOrKeyedName()
    {
        // Act / Assert: plain and keyed names
        Assert.Equal(".apimark-manifest", OutputManifest.GetFileName(null));
        Assert.Equal(".apimark-manifest-docs", OutputManifest.GetFileName("Docs"));
        Assert.Throws<ArgumentException>(() => OutputManifest.GetFileName("../x"));
    }

    /// <summary>
    ///     Verifies that only the exact page list names ApiMark writes are recognized (exact-case prefix,
    ///     lower-case key), and that temporary file names (the <c>.apimark-*.tmp</c> page and FileScope <c>.fs-*.tmp</c> names and the
    ///     temporary page list names of earlier versions), pages, other case variants, user files with a
    ///     similar name, and paths in subfolders are not.
    /// </summary>
    /// <param name="fileName">The file name to check.</param>
    /// <param name="expected">Whether it is a page list.</param>
    [Theory]
    [InlineData(".apimark-manifest", true)]
    [InlineData(".apimark-manifest-docs", true)]
    [InlineData(".apimark-manifest.0123456789abcdef0123456789abcdef.tmp", false)]
    [InlineData(".apimark-manifest-docs.0123456789abcdef0123456789abcdef.tmp", false)]
    [InlineData(".fs-0123456789ab.tmp", false)]
    [InlineData(".apimark-0123456789ab.tmp", false)]
    [InlineData(".apimark-manifest-Docs", false)]
    [InlineData(".APIMARK-MANIFEST", false)]
    [InlineData(".apimark-manifest.0123456789ABCDEF0123456789ABCDEF.tmp", false)]
    [InlineData(".apimark-manifest.0123456789abcdef0123456789abcdef.TMP", false)]
    [InlineData(".apimark-manifest.0123456789abcdef0123456789abcde.tmp", false)]
    [InlineData(".apimark-manifest.0123456789abcdef0123456789g12345.tmp", false)]
    [InlineData(".apimark-manifest.notes.md", false)]
    [InlineData(".apimark-manifest-notes.md", false)]
    [InlineData("api.md", false)]
    [InlineData(".apimark-manifest-", false)]
    [InlineData(".apimark-manifest.bak", false)]
    [InlineData(".apimark-manifest-a.b", false)]
    [InlineData("sub/.apimark-manifest", false)]
    [InlineData(".apimark-manifest-docs.notes.tmp", false)]
    public void OutputManifest_IsPageListFile_RecognizesExactPageListNames(string fileName, bool expected)
    {
        // Act / Assert: only page list names are recognized
        Assert.Equal(expected, OutputManifest.IsPageListFile(fileName));
    }

    /// <summary>
    ///     Verifies that the existence probe tells a file, a folder and a proven absence apart, including
    ///     a missing parent folder and a file used as a parent folder.
    /// </summary>
    [Fact]
    public void OutputManifest_GetPathState_ClassifiesExistingAndMissingPaths()
    {
        // Arrange: one page in the output folder, probed through a block-mode scope over it
        WritePages("page.md");
        using var scope = CreateBlockScope();

        // Act / Assert: each kind of path gets its state
        Assert.Equal(OutputManifest.PathState.File, OutputManifest.GetPathState(scope, Path.Join(_outputDirectory, "page.md")));
        Assert.Equal(OutputManifest.PathState.Directory, OutputManifest.GetPathState(scope, _outputDirectory));
        Assert.Equal(OutputManifest.PathState.Missing, OutputManifest.GetPathState(scope, Path.Join(_outputDirectory, "none.md")));
        Assert.Equal(OutputManifest.PathState.Missing, OutputManifest.GetPathState(scope, Path.Join(_outputDirectory, "None", "x.md")));
        Assert.Equal(OutputManifest.PathState.Missing, OutputManifest.GetPathState(scope, Path.Join(_outputDirectory, "page.md", "x.md")));
    }

    /// <summary>
    ///     Verifies that, in the block link mode the page list machinery uses, a path through a linked
    ///     folder (a junction on Windows, a symbolic link elsewhere) and the link itself are reported as
    ///     links, never as the file or folder behind them.
    /// </summary>
    [Fact]
    public void OutputManifest_GetPathState_PathThroughLinkedFolder_IsLink()
    {
        // Arrange: a page outside the output folder, reached through a linked folder inside it
        _scratch.WriteText("target/Page.md", "outside");
        CreateFolderLink("api/Linked", "target");
        using var scope = CreateBlockScope();

        // Act / Assert: the link and every path through it are links
        Assert.Equal(OutputManifest.PathState.Link, OutputManifest.GetPathState(scope, Path.Join(_outputDirectory, "Linked")));
        Assert.Equal(OutputManifest.PathState.Link, OutputManifest.GetPathState(scope, Path.Join(_outputDirectory, "Linked", "Page.md")));
    }

    /// <summary>
    ///     Verifies that only a proven absence counts as missing when FileScope refuses a path, a refused
    ///     link counts as a link, and every other refusal counts as a path that cannot be checked.
    /// </summary>
    /// <param name="fault">The fault of the refusal.</param>
    /// <param name="expected">The name of the state the refusal must give.</param>
    [Theory]
    [InlineData(PathFault.NotFound, "Missing")]
    [InlineData(PathFault.LinkRefused, "Link")]
    [InlineData(PathFault.HardLinkRefused, "Inaccessible")]
    [InlineData(PathFault.MountCrossing, "Inaccessible")]
    [InlineData(PathFault.NetworkRefused, "Inaccessible")]
    [InlineData(PathFault.Changed, "Inaccessible")]
    [InlineData(PathFault.OutsideRoots, "Inaccessible")]
    [InlineData(PathFault.ShortName, "Inaccessible")]
    [InlineData(PathFault.NotRegularFile, "Inaccessible")]
    [InlineData(PathFault.Denied, "Inaccessible")]
    public void OutputManifest_ClassifyRefusal_MapsFaults(PathFault fault, string expected)
    {
        // Act
        var state = OutputManifest.ClassifyRefusal(fault);

        // Assert: missing only for a proven absence
        Assert.Equal(expected, state.ToString());
    }
    /// <summary>
    ///     Verifies that an own page list whose existence cannot be checked makes the run delete nothing,
    ///     leave the list byte for byte, and warn once (not as a first run), so a later run still
    ///     deletes the stale page.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_InaccessiblePageList_DeletesNothingAndKeepsList()
    {
        // Arrange: an earlier run listed a page that this run no longer writes
        WritePages("api.md", "Old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Old.md"], removeStale: true, new InMemoryContext());
        WritePages("New.md");
        var oldPage = Path.Join(_outputDirectory, "Old.md");
        var listBefore = File.ReadAllBytes(ManifestPath);
        var context = new InMemoryContext();

        // Act: run while the list cannot be checked
        OutputManifest.Update(_outputDirectory, null, ["api.md", "New.md"], removeStale: true, context, DenyProbe(ManifestPath));

        // Assert: nothing deleted, the list unchanged, one warning and no first-run warning
        Assert.True(File.Exists(oldPage));
        Assert.Equal(listBefore, File.ReadAllBytes(ManifestPath));
        var warning = Assert.Single(context.Lines);
        Assert.StartsWith("Warning: could not read the ApiMark page list", warning, StringComparison.Ordinal);
        Assert.DoesNotContain("no ApiMark page list from an earlier run", warning, StringComparison.Ordinal);

        // Act: once the list can be checked, the next run deletes the stale page
        OutputManifest.Update(_outputDirectory, ["api.md", "New.md"], removeStale: true, new InMemoryContext());

        // Assert: ownership was kept, so the stale page is gone
        Assert.False(File.Exists(oldPage));
        Assert.Equal(["New.md", "api.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that keep mode carries a stale page whose existence cannot be checked, with the
    ///     content recorded when ApiMark wrote it, and without a warning.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_RemoveStaleFalse_InaccessibleStalePage_IsCarriedWithRecordedContent()
    {
        // Arrange: an earlier run wrote two pages
        WritePages("api.md", "Old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Old.md"], removeStale: true, new InMemoryContext());
        var linesBefore = ReadLines(null);
        var oldPage = Path.Join(_outputDirectory, "Old.md");
        var context = new InMemoryContext();

        // Act: a keep-mode run that no longer writes Old.md, while Old.md cannot be checked
        OutputManifest.Update(_outputDirectory, null, ["api.md"], removeStale: false, context, DenyProbe(oldPage));

        // Assert: the entry is carried byte for byte, the page is kept, and nothing is reported
        Assert.Equal(linesBefore, ReadLines(null));
        Assert.True(File.Exists(oldPage));
        Assert.Empty(context.Lines);
    }

    /// <summary>
    ///     Verifies that a stale page whose existence cannot be checked is not deleted, is warned about,
    ///     and stays listed with its recorded content, so a later run deletes it.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_InaccessibleStalePage_IsKeptAndStillListed()
    {
        // Arrange: an earlier run listed a page that this run no longer writes
        WritePages("api.md", "Ns/Old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Ns/Old.md"], removeStale: true, new InMemoryContext());
        var linesBefore = ReadLines(null);
        var oldPage = Path.Join(_outputDirectory, "Ns", "Old.md");
        var context = new InMemoryContext();

        // Act: run while the stale page cannot be checked
        OutputManifest.Update(_outputDirectory, null, ["api.md"], removeStale: true, context, DenyProbe(oldPage));

        // Assert: the page is kept, one warning names it, and the list still records its content
        Assert.True(File.Exists(oldPage));
        var warning = Assert.Single(context.Lines);
        Assert.StartsWith("Warning: could not check stale page 'Ns/Old.md'", warning, StringComparison.Ordinal);
        Assert.Equal(linesBefore, ReadLines(null));

        // Act: once it can be checked, the next run deletes it
        OutputManifest.Update(_outputDirectory, ["api.md"], removeStale: true, new InMemoryContext());

        // Assert: the unchanged page is gone, with the folder it emptied
        Assert.False(File.Exists(oldPage));
        Assert.False(Directory.Exists(Path.Join(_outputDirectory, "Ns")));
        Assert.Equal(["api.md"], ReadEntries());
    }

    /// <summary>
    ///     Verifies that a page renamed only in case, whose folder cannot be checked, keeps its earlier
    ///     entry listed with a warning and deletes nothing.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_CaseTwinFolderInaccessible_KeepsEntryListed()
    {
        // Arrange: an earlier run wrote Ns/old.md, this run writes Ns/Old.md
        WritePages("Ns/old.md");
        OutputManifest.Update(_outputDirectory, ["Ns/old.md"], removeStale: true, new InMemoryContext());
        WritePages("Ns/Old.md");
        var folder = Path.Join(_outputDirectory, "Ns");
        var filesBefore = Directory.GetFiles(folder).Order(StringComparer.Ordinal).ToArray();
        var context = new InMemoryContext();

        // Act: run while the folder cannot be checked
        OutputManifest.Update(_outputDirectory, null, ["Ns/Old.md"], removeStale: true, context, DenyProbe(folder));

        // Assert: nothing deleted, the earlier entry is still listed, and one warning names it
        Assert.Equal(filesBefore, Directory.GetFiles(folder).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(["Ns/Old.md", "Ns/old.md"], ReadEntries());
        var warning = Assert.Single(context.Lines);
        Assert.StartsWith("Warning: could not check stale page 'Ns/old.md'", warning, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that a run that wrote nothing, in an output folder that cannot be checked, warns
    ///     once and changes nothing.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_NothingWrittenAndFolderInaccessible_WarnsAndChangesNothing()
    {
        // Arrange: an earlier run listed two pages
        WritePages("api.md", "Old.md");
        OutputManifest.Update(_outputDirectory, ["api.md", "Old.md"], removeStale: true, new InMemoryContext());
        var listBefore = File.ReadAllBytes(ManifestPath);
        var context = new InMemoryContext();

        // Act: a run that writes nothing while the folder cannot be checked
        OutputManifest.Update(_outputDirectory, null, [], removeStale: true, context, DenyProbe(_outputDirectory));

        // Assert: nothing deleted, the list unchanged, one warning
        Assert.True(PageExists("Old.md"));
        Assert.True(PageExists("api.md"));
        Assert.Equal(listBefore, File.ReadAllBytes(ManifestPath));
        var warning = Assert.Single(context.Lines);
        Assert.StartsWith("Warning: could not check the output folder", warning, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that a stale page another page list also names, and that cannot be checked, is
    ///     dropped from this list, kept on disk, and counted in the note, since it may still be there.
    /// </summary>
    [Fact]
    public void OutputManifest_Update_InaccessibleStalePageOfOtherList_IsCountedInNote()
    {
        // Arrange: list b names the shared page; list a wrote it and api.md
        WritePages("api.md", "Shared.md");
        OutputManifest.Update(_outputDirectory, "b", ["Shared.md"], removeStale: true, new InMemoryContext());
        OutputManifest.Update(_outputDirectory, "a", ["api.md", "Shared.md"], removeStale: true, new InMemoryContext());
        var context = new InMemoryContext();

        // Act: list a stops writing the shared page while it cannot be checked
        OutputManifest.Update(_outputDirectory, "a", ["api.md"], removeStale: true, context, DenyProbe(Path.Join(_outputDirectory, "Shared.md")));

        // Assert: the page stays, list a no longer names it, and the note counts it
        Assert.True(PageExists("Shared.md"));
        Assert.Equal(["api.md"], ReadEntries("a"));
        var note = Assert.Single(context.Lines);
        Assert.StartsWith("Note: kept 1 stale page(s)", note, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Calls <see cref="OutputManifest.FindPeerSharingFolder"/> with a trusted scope over the
    ///     working directory, as the tool's run scope is.
    /// </summary>
    /// <param name="outputDirectory">The output folder of the run.</param>
    /// <param name="peerDirectories">The peer folders.</param>
    /// <returns>The peer that is the same folder, or <see langword="null"/>.</returns>
    private static string? FindPeerSharingFolder(string outputDirectory, IReadOnlyCollection<string> peerDirectories)
    {
        using var workingDirectory = Scope.Trusted();
        return OutputManifest.FindPeerSharingFolder(workingDirectory, outputDirectory, peerDirectories);
    }

    /// <summary>
    ///     Verifies that folders that are different folders are never reported as sharing one folder, and
    ///     that no peers give no match.
    /// </summary>
    [Fact]
    public void OutputManifest_FindPeerSharingFolder_DifferentFolders_ReturnsNull()
    {
        // Arrange: an existing sibling folder and a folder that does not exist yet
        var sibling = _scratch.CreateFolder("other");
        var missing = Path.Join(_tempDirectory, "missing", "api");

        // Act / Assert
        Assert.Null(FindPeerSharingFolder(_outputDirectory, [sibling, missing]));
        Assert.Null(FindPeerSharingFolder(_outputDirectory, []));
    }

    /// <summary>
    ///     Verifies that a relative peer and an absolute output folder that name one folder, with a trailing
    ///     separator and a <c>.</c> segment, are found to be the same folder, and that the peer is returned
    ///     as given.
    /// </summary>
    [Fact]
    public void OutputManifest_FindPeerSharingFolder_RelativeAndAbsoluteOfSameFolder_ReturnsPeer()
    {
        // Arrange: the output folder relative to the working directory (absolute when on another drive)
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, _outputDirectory);
        var peer = Path.Join(relative, ".") + Path.DirectorySeparatorChar;

        // Act
        var found = FindPeerSharingFolder(_outputDirectory, ["unrelated", peer]);

        // Assert
        Assert.Equal(peer, found);
    }

    /// <summary>
    ///     Verifies that a folder and a link to it (a junction on Windows, a symbolic link elsewhere) are the
    ///     same folder, in both directions.
    /// </summary>
    [Fact]
    public void OutputManifest_FindPeerSharingFolder_FolderAndLinkToIt_ReturnsPeer()
    {
        // Arrange: a link to the output folder
        var link = CreateFolderLink("alias", "api");

        // Act / Assert: each is the other's peer
        Assert.Equal(link, FindPeerSharingFolder(_outputDirectory, [link]));
        Assert.Equal(_outputDirectory, FindPeerSharingFolder(link, [_outputDirectory]));
    }

    /// <summary>
    ///     Verifies that a folder that does not exist yet below a link and the same folder below the link's
    ///     target are the same folder, so two outputs about to be created are compared where they will be.
    /// </summary>
    [Fact]
    public void OutputManifest_FindPeerSharingFolder_LinkAndTargetWithMissingTail_ReturnsPeer()
    {
        // Arrange: a link to the output folder, and a missing folder below each name
        CreateFolderLink("alias", "api");
        var throughLink = Path.Join(_tempDirectory, "alias", "new", "out");
        var throughTarget = Path.Join(_outputDirectory, "new", "out");

        // Act / Assert
        Assert.Equal(throughTarget, FindPeerSharingFolder(throughLink, [throughTarget]));
    }

    /// <summary>
    ///     Verifies that two different folders reached through one shared link are different folders, so
    ///     a link above both never makes a false conflict.
    /// </summary>
    [Fact]
    public void OutputManifest_FindPeerSharingFolder_TwoFoldersBelowOneLink_ReturnsNull()
    {
        // Arrange: a link to the scratch folder's output folder, and two sub-folders below it
        CreateFolderLink("alias", "api");
        var first = Path.Join(_tempDirectory, "alias", "one");
        var second = Path.Join(_tempDirectory, "alias", "two");

        // Act / Assert
        Assert.Null(FindPeerSharingFolder(first, [second]));
    }

    /// <summary>
    ///     Verifies that folders whose names differ only in case follow the platform rule: on Windows and
    ///     macOS, whose file systems ignore case, they are one folder; elsewhere they are two.
    /// </summary>
    [Fact]
    public void OutputManifest_FindPeerSharingFolder_FoldersDifferingOnlyInCase_FollowsPlatformRule()
    {
        // Arrange: two spellings of a folder that does not exist yet
        var upper = Path.Join(_tempDirectory, "API");
        var lower = Path.Join(_tempDirectory, "api-new");
        var lowerTwin = Path.Join(_tempDirectory, "API-NEW");

        // Act
        var found = FindPeerSharingFolder(lower, [lowerTwin]);

        // Assert: one folder where the platform ignores case, two elsewhere; an existing folder in
        // another case is the same folder wherever the file system ignores case
        if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
        {
            Assert.Equal(lowerTwin, found);
            Assert.Equal(upper, FindPeerSharingFolder(_outputDirectory, [upper]));
        }
        else
        {
            Assert.Null(found);
        }
    }

    /// <summary>
    ///     Verifies on Windows that a short 8.3 name of a folder and its long name are the same folder.
    ///     Skipped where the volume makes no short names.
    /// </summary>
    [Fact]
    public void OutputManifest_FindPeerSharingFolder_ShortName_ReturnsPeer()
    {
        // Arrange: a folder with a long name and the short name Windows gives it
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Short 8.3 names exist only on Windows.");
        }

        var real = _scratch.CreateFolder("LongNameFolder/real");
        var shortReal = Path.Join(_tempDirectory, "LONGNA~1", "real");
        if (!Directory.Exists(shortReal))
        {
            Assert.Skip("Short 8.3 names are not made on this volume.");
        }

        // Act / Assert
        Assert.Equal(shortReal, FindPeerSharingFolder(real, [shortReal]));
    }

    /// <summary>
    ///     Verifies that a peer or output folder whose real path cannot be determined (invalid, too long, or
    ///     blank) never matches, so a failure never reports a conflict.
    /// </summary>
    /// <param name="invalidCase">Which kind of folder name is used.</param>
    [Theory]
    [InlineData("overlong")]
    [InlineData("pipe")]
    [InlineData("nul")]
    [InlineData("blank")]
    public void OutputManifest_FindPeerSharingFolder_InvalidOrOverlongPeer_ReturnsNull(string invalidCase)
    {
        // Arrange: a folder name next to the output folder that cannot be resolved; '|' is invalid
        // only on Windows, so elsewhere it names an ordinary folder and the case does not apply
        if (invalidCase == "pipe" && !OperatingSystem.IsWindows())
        {
            Assert.Skip("'|' is a legal file name character outside Windows.");
        }

        var invalid = invalidCase switch
        {
            "overlong" => _tempDirectory + Path.DirectorySeparatorChar + new string('x', 300),
            "pipe" => _tempDirectory + Path.DirectorySeparatorChar + "a|b",
            "nul" => _tempDirectory + Path.DirectorySeparatorChar + "a\0b",
            _ => "   ",
        };

        // Act / Assert: neither direction reports a conflict
        Assert.Null(FindPeerSharingFolder(_outputDirectory, [invalid]));
        Assert.Null(FindPeerSharingFolder(invalid, [invalid, _outputDirectory]));
    }

    /// <summary>Gets the path of the page list in the output folder under test.</summary>
    private string ManifestPath => Path.Join(_outputDirectory, OutputManifest.FileName);

    /// <summary>Determines whether a file can be read right now.</summary>
    /// <param name="path">Path of the file.</param>
    /// <returns><see langword="true"/> when reading the file succeeds.</returns>
    private static bool CanRead(string path)
    {
        try
        {
            File.ReadAllBytes(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Reason a test that needs an unreadable file is skipped when <see cref="DenyRead"/> cannot deny it.</summary>
    private const string DenyReadSkipReason =
        "The file can still be read without permission on this machine (for example when the tests run as root).";

    /// <summary>
    ///     Makes a file unreadable until the returned object is disposed, in a way that every reader
    ///     honors, including FileScope's handles.
    /// </summary>
    /// <remarks>
    ///     On Windows the file is held open without sharing, a mandatory lock. Elsewhere an open file
    ///     without sharing is only an advisory lock that FileScope's native opens ignore, so instead
    ///     every permission is removed (mode <c>000</c>) and the original mode is restored on dispose.
    ///     A user who can read any file (root) still reads it: the caller checks <see cref="CanRead"/>
    ///     and skips the test then.
    /// </remarks>
    /// <param name="path">Path of an existing file.</param>
    /// <returns>The denial; dispose it to make the file readable again.</returns>
    private static IDisposable DenyRead(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
        }

        return new NoPermissionFile(path);
    }

    /// <summary>
    ///     A file whose permissions are all removed while the instance lives (see <see cref="DenyRead"/>).
    /// </summary>
    [UnsupportedOSPlatform("windows")]
    private sealed class NoPermissionFile : IDisposable
    {
        /// <summary>Path of the file.</summary>
        private readonly string _path;

        /// <summary>The mode of the file before its permissions were removed.</summary>
        private readonly UnixFileMode _originalMode;

        /// <summary>Removes every permission of a file, remembering the original mode.</summary>
        /// <param name="path">Path of an existing file.</param>
        public NoPermissionFile(string path)
        {
            _path = path;
            _originalMode = File.GetUnixFileMode(path);
            File.SetUnixFileMode(path, UnixFileMode.None);
        }

        /// <summary>
        ///     Restores the original mode; a file that is gone (for example deleted by a failing run)
        ///     is ignored, so the test's own assertions report the failure.
        /// </summary>
        public void Dispose()
        {
            if (File.Exists(_path))
            {
                File.SetUnixFileMode(_path, _originalMode);
            }
        }
    }

    /// <summary>
    ///     Creates a probe filter that answers <see cref="OutputManifest.PathState.Inaccessible"/> for the
    ///     given paths and keeps what FileScope reported for every other path, to simulate access denied
    ///     on every platform without access-control setups.
    /// </summary>
    /// <param name="fullPaths">Paths that cannot be checked; compared as normalized full paths, with the ordinal comparer.</param>
    /// <returns>The probe filter.</returns>
    private static Func<string, OutputManifest.PathState, OutputManifest.PathState> DenyProbe(params string[] fullPaths)
    {
        var denied = new HashSet<string>(fullPaths.Select(FsPath.Normalize), StringComparer.Ordinal);
        return (path, state) => denied.Contains(FsPath.Normalize(path)) ? OutputManifest.PathState.Inaccessible : state;
    }

    /// <summary>
    ///     Creates a scope over the output folder in the block link mode with the options the page list
    ///     machinery uses.
    /// </summary>
    /// <returns>The scope; dispose it.</returns>
    private Scope CreateBlockScope() => Scope.Create(new ScopeOptions
    {
        BaseDirectory = _outputDirectory,
        Roots = [_outputDirectory],
        LinkMode = LinkMode.Block,
        AllowHardLinks = true,
        AcceptReducedGuarantees = true,
    });

    /// <summary>
    ///     Creates a link below the scratch folder, skipping the test when this machine cannot create the
    ///     kind (and failing it when the run requires links with <c>FILESCOPE_REQUIRE_LINKS=1</c>).
    /// </summary>
    /// <param name="kind">The kind of link.</param>
    /// <param name="linkRelative">The link, relative to the scratch folder.</param>
    /// <param name="targetRelative">The target, relative to the scratch folder.</param>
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
    ///     Creates a link to a folder below the scratch folder: a junction on Windows, which needs no
    ///     privilege, and a symbolic link elsewhere.
    /// </summary>
    /// <param name="linkRelative">The link, relative to the scratch folder.</param>
    /// <param name="targetRelative">The existing target folder, relative to the scratch folder.</param>
    /// <returns>The full path of the link.</returns>
    private string CreateFolderLink(string linkRelative, string targetRelative) =>
        CreateLink(OperatingSystem.IsWindows() ? LinkKind.Junction : LinkKind.SymbolicLinkFolder, linkRelative, targetRelative);
    /// <summary>Determines whether a new file can be created in a folder right now.</summary>
    /// <param name="folder">Path of the folder.</param>
    /// <returns><see langword="true"/> when a probe file could be created (it is deleted again).</returns>
    private static bool CanCreateFile(string folder)
    {
        var probe = Path.Join(folder, "probe-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            File.WriteAllText(probe, "probe");
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Gets the path of a page list in the output folder under test.</summary>
    /// <param name="key">Key of the page list; null for the plain page list.</param>
    /// <returns>The full path of the page list.</returns>
    private string PageListPath(string? key) => Path.Join(_outputDirectory, OutputManifest.GetFileName(key));

    /// <summary>Reads the entry paths of the plain page list, without comment and blank lines.</summary>
    /// <returns>The entry paths, in file order.</returns>
    private string[] ReadEntries() => ReadEntries(null);

    /// <summary>Reads the entry paths of a page list, without comment and blank lines.</summary>
    /// <param name="key">Key of the page list; null for the plain page list.</param>
    /// <returns>The entry paths (the text after the recorded content, if any), in file order.</returns>
    private string[] ReadEntries(string? key) =>
        [.. ReadLines(key).Select(line => line.Contains(' ') ? line[(line.IndexOf(' ') + 1)..] : line)];

    /// <summary>Reads the entry lines of a page list as written, without comment and blank lines.</summary>
    /// <param name="key">Key of the page list; null for the plain page list.</param>
    /// <returns>The entry lines, in file order.</returns>
    private string[] ReadLines(string? key) =>
        [.. File.ReadAllLines(PageListPath(key)).Where(line => line.Length > 0 && !line.StartsWith('#'))];

    /// <summary>
    ///     Computes the content a page list records for a page with the given text: the first 16
    ///     lower-case hex digits of the SHA-256 of its UTF-8 bytes.
    /// </summary>
    /// <param name="text">The text of the page.</param>
    /// <returns>The recorded content.</returns>
    private static string ContentHash(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)), 0, 8);

    /// <summary>Determines whether a page exists in the output folder under test.</summary>
    /// <param name="relativePath">Page path relative to the output folder, with '/' separators.</param>
    /// <returns><see langword="true"/> when the file exists.</returns>
    private bool PageExists(string relativePath) => File.Exists(Path.Join(_outputDirectory, relativePath));

    /// <summary>Creates pages in the output folder under test.</summary>
    /// <param name="relativePaths">Page paths relative to the output folder, with '/' separators.</param>
    private void WritePages(params string[] relativePaths) => WritePagesIn(_outputDirectory, relativePaths);

    /// <summary>Creates pages in a folder, with their folders.</summary>
    /// <param name="folder">The folder to write into.</param>
    /// <param name="relativePaths">Page paths relative to <paramref name="folder"/>, with '/' separators.</param>
    private static void WritePagesIn(string folder, params string[] relativePaths)
    {
        foreach (var path in relativePaths.Select(relative => Path.Join(folder, relative)))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "# page\n");
        }
    }
}
