## OutputManifest

### Verification Approach

OutputManifest is verified with unit tests in `test/ApiMark.Core.Tests/OutputManifestTests.cs`. The tests
call the real `OutputManifest.Update` on the real file system, because its behavior is about files and
folders on disk: which pages are deleted, which are kept, and what the page list holds. Each test creates
a unique temporary folder with an output folder inside it, so that files "outside" the output folder can
be checked too, and deletes it afterward. The warning lines are captured with the in-memory `IContext`
test double (`InMemoryContext`). Page list contents are read back from the file the unit wrote. No other
dependency is replaced: `PathHelpers` and `FileNameRules` are documented dependencies used as they are.

### Test Environment

The tests need a writable temporary folder. Two scenarios depend on the platform:

- `OutputManifest_Update_StalePageInLinkedFolder_IsNotDeleted` creates a symbolic link to a folder. On
  Windows without the symbolic link privilege it creates a junction instead; it is skipped when neither
  can be created. Linux and macOS CI agents can always create the link.
- `OutputManifest_Update_StaleFileCannotBeDeleted_WarnsAndKeepsListingIt` relies on Windows refusing to
  delete a read-only file and is skipped on other platforms.
- `OutputManifest_Update_UnreadablePageList_DeletesNothingAndKeepsList` holds the page list open without
  sharing, which blocks other readers on Windows. It is skipped where an open file does not block other
  readers, and its requirement is traced to the Windows run.

`OutputManifest_Update_CaseOnlyRename_KeepsRegeneratedPage` probes whether the temporary folder tells case
apart and adds the case-sensitive assertion only there.

### Acceptance Criteria

- All `OutputManifestTests` test cases pass with zero failures (platform-dependent tests may be skipped
  as described above).
- The first run deletes nothing, writes a sorted list of exactly the written pages in UTF-8 without a
  byte-order mark and with `\n` line ends, and leaves no temporary file.
- The first run warns once when unlisted Markdown files are present, and not in keep mode or later runs.
- Stale pages and the folders they leave empty are deleted; the output folder and folders with other files
  are kept.
- Unlisted files are never deleted; invalid entries are reported, never deleted, and dropped from the list.
- A case-only rename keeps the page just written.
- A page in a linked folder, or one that cannot be deleted, is kept, reported, and still listed.
- An earlier list that cannot be read is reported and left unchanged, no page is deleted, and a later run
  that can read it deletes the stale page.
- A temporary list left in the output folder root by an interrupted run is deleted once it is more than ten
  minutes old; a younger one, similar user files, and files in subfolders are kept.
- Keep mode deletes no page and lists old and new pages; a later normal run deletes the stale ones.
- An invalid written path is rejected before anything is written.

### Test Scenarios

**OutputManifest_Update_NoPreviousManifest_DeletesNothingAndListsWrittenPages**: pages are written into a
folder that also holds an old page and no list; the old page stays, and the list names the written pages
in ordinal order with the documented encoding and line ends.

**OutputManifest_Update_NoPreviousManifest_WarnsAboutUnlistedMarkdown**: a folder with two user Markdown
files and a text file gets one warning that counts two files on the first run and none on the second; a
folder without unlisted pages and a keep-mode first run give no warning.

**OutputManifest_Update_StaleEntry_DeletesPageAndEmptyFolders**: pages in nested folders that the next
run does not write are deleted together with their emptied folders, while the kept pages and the output
folder stay; a run that writes nothing leaves only the page list.

**OutputManifest_Update_FolderWithOtherFiles_KeepsFolder**: a stale page is deleted, but its folder stays
because the user put a file there.

**OutputManifest_Update_FileNotInManifest_LeavesFileInPlace**: user pages added after a run are neither
deleted, nor listed, nor reported.

**OutputManifest_Update_RemoveStaleFalse_KeepsPagesAndStillListsThem**: a keep-mode run keeps a stale
page and lists it with the new pages; the next normal run deletes it and its folder.

**OutputManifest_Update_UnsafeEntries_NeverDeletesOutsideOrNonPageFiles**: a tampered list names
`../outside.md`, `/abs.md`, `C:/x.md`, a back-slash path, `sub/../../outside.md`, `notes.txt`, `./x.md`,
`sub//x.md`, and `.md`; every named file survives, every entry is reported, and none is listed again.

**OutputManifest_Update_CaseOnlyRename_KeepsRegeneratedPage**: `Foo.md` is listed and `foo.md` is written;
the written page exists, only one page is left, and on a case-sensitive folder it is the new spelling.

**OutputManifest_Update_StalePageInLinkedFolder_IsNotDeleted**: a listed page behind a linked folder is not
deleted, is reported as inside a linked folder, and stays listed.

**OutputManifest_Update_StaleFileCannotBeDeleted_WarnsAndKeepsListingIt**: a read-only stale page is
reported and stays listed; once writable, the next run deletes it.

**OutputManifest_Update_UnreadablePageList_DeletesNothingAndKeepsList**: a run while the page list is held
open without sharing deletes no stale page, gives one warning, and leaves the list naming the earlier
pages; once the list is released, the next run deletes the stale page.

**OutputManifest_Update_LeftoverTemporaryList_IsDeleted**: a leftover `.apimark-manifest.<guid>.tmp` in
the output folder root, last written an hour ago, is deleted, while `.apimark-manifest.notes.tmp` and a
leftover-style file in a subfolder, both as old, are kept, and no temporary file of the run itself remains.

**OutputManifest_Update_FreshTemporaryList_IsKept**: a `.apimark-manifest.<guid>.tmp` in the output folder
root that was just written, as the in-flight list of another run would be, is kept, and the run still
writes its own list.

**OutputManifest_Update_InvalidWrittenFile_ThrowsArgumentException**: a written path that leaves the
folder, is not a page, or uses a back slash is rejected and no list is written.

**OutputManifest_Update_NothingWrittenAndNoFolder_CreatesNothing**: an empty run into a folder that does
not exist does not create the folder.
