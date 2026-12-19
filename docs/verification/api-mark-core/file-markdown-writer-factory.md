## FileMarkdownWriterFactory

### Verification Approach

`FileMarkdownWriterFactory` is verified through direct unit tests in
`test/ApiMark.Core.Tests/FileMarkdownWriterFactoryTests.cs`. Each test creates a
uniquely named FileScope `ScratchDirectory`, exercises the factory against the real file
system (with the real FileScope Shared Package, a documented dependency), and disposes the
scratch folder in `IDisposable.Dispose` (deleted without following links) to prevent test
pollution. Tests cover constructor validation, file and directory creation, subfolder
handling, the atomic replacement of a page, links inside the output folder and at a page path,
an output folder reached through a link, and page paths that would leave the output folder.

### Test Environment

N/A - standard .NET test runner is sufficient. Tests use isolated scratch folders so they
are safe to run in parallel. A hard link needs no privilege on any operating system; the folder
link tests use a junction on Windows (no privilege) and a symbolic link elsewhere; the file
symbolic link test needs Developer Mode or an administrator on Windows. A link test is skipped
where the machine cannot create its link, unless `FILESCOPE_REQUIRE_LINKS=1` is set, as in the CI
test step, where it fails instead.

### Acceptance Criteria

- All `FileMarkdownWriterFactoryTests` test cases pass with zero failures.
- Constructor throws `ArgumentException` for null, empty string, and whitespace-only
  output directory arguments.
- `CreateMarkdown` throws `ArgumentException` for null, empty string, and
  whitespace-only file names.
- `CreateMarkdown` with an empty subFolder creates the file directly under the output root.
- `CreateMarkdown` with a whitespace-only subFolder also creates the file at the output root
  (whitespace is treated as equivalent to empty).
- `CreateMarkdown` with a non-empty subFolder creates the required subdirectory and file.
- `CreateMarkdown` creates the output root directory if it does not yet exist at the time
  of the call.
- `CreateMarkdown` throws `ArgumentException` for a file name or sub-folder segment that
  is not legal on Windows and Linux, and accepts legal names.
- `WrittenFiles` is empty for a new factory and then lists every published page once, as a
  `/`-separated path relative to the output root; a page whose writer is disposed without
  completion is neither on disk nor listed.
- An existing page keeps its earlier content until the writer completes it and then holds the
  whole new content; a generator that throws inside the writer's `using` block before completing
  the page leaves the earlier page byte for byte and no temporary file; a hard link, a file
  symbolic link, or a folder link at a page path is replaced, and what it led to keeps its content.
- A folder link inside the output folder on the way to a page makes `CreateMarkdown` throw
  `UnauthorizedAccessException` naming the page, and nothing is written where it leads; an output
  folder that is itself a link is followed.
- A page path whose folder or file name is `..`, escapes through `..` segments, or names a drive
  is rejected with `ArgumentException`; nothing is written and nothing is listed.

### Test Scenarios

**Constructor with null output directory throws ArgumentException**: Verifies that
`new FileMarkdownWriterFactory(null!)` throws `ArgumentException`, preventing
misconfiguration at construction time. Tested by
`FileMarkdownWriterFactory_Constructor_NullDirectory_ThrowsArgumentException`.

**Constructor with empty string output directory throws ArgumentException**: Verifies that
`new FileMarkdownWriterFactory("")` throws `ArgumentException`. Tested by
`FileMarkdownWriterFactory_Constructor_EmptyDirectory_ThrowsArgumentException`.

**Constructor with whitespace output directory throws ArgumentException**: Verifies that
`new FileMarkdownWriterFactory("   ")` throws `ArgumentException` because whitespace-only
strings are not valid directory paths. Tested by
`FileMarkdownWriterFactory_Constructor_WhitespaceDirectory_ThrowsArgumentException`.

**CreateMarkdown with null name throws ArgumentException**: Verifies that
`factory.CreateMarkdown("", null!)` throws `ArgumentException` before any I/O is
attempted, so the misuse is immediately attributable. Tested by
`FileMarkdownWriterFactory_CreateMarkdown_NullName_ThrowsArgumentException`.

**CreateMarkdown with empty name throws ArgumentException**: Verifies that
`factory.CreateMarkdown("", "")` throws `ArgumentException`. Tested by
`FileMarkdownWriterFactory_CreateMarkdown_EmptyName_ThrowsArgumentException`.

**CreateMarkdown with whitespace name throws ArgumentException**: Verifies that
`factory.CreateMarkdown("", "   ")` throws `ArgumentException`. Tested by
`FileMarkdownWriterFactory_CreateMarkdown_WhitespaceName_ThrowsArgumentException`.

**CreateMarkdown with empty subFolder creates root-level file**: Verifies that passing
an empty string as `subFolder` places the output file directly under the configured
output root and that the file exists after the writer completes it. Tested by
`FileMarkdownWriterFactory_CreateMarkdown_RootLevel_CreatesFile`.

**CreateMarkdown with whitespace subFolder creates root-level file**: Verifies that
passing a whitespace-only string as `subFolder` is treated the same as an empty string,
placing the output file directly under the configured output root. This matches the
design contract which states that null or whitespace in `subFolder` routes to the root.
Tested by `FileMarkdownWriterFactory_CreateMarkdown_WhitespaceSubFolder_CreatesRootLevelFile`.

**CreateMarkdown with subFolder creates directory and file**: Verifies that a non-empty
`subFolder` causes the factory to create the required subdirectory and write the file
inside it. Tested by
`FileMarkdownWriterFactory_CreateMarkdown_WithSubFolder_CreatesDirectoryAndFile`.

**CreateMarkdown creates non-existent output directory on first use**: Verifies that the
factory creates the output root directory when it does not yet exist at the time of the
first `CreateMarkdown` call, without requiring callers to pre-create directories. Tested
by `FileMarkdownWriterFactory_CreateMarkdown_NonExistentDirectory_CreatesDirectory`.

**CreateMarkdown with an illegal file name throws ArgumentException**: Verifies that names
containing `<` or `:`, a reserved device name such as `CON`, or a trailing dot are rejected
before any file is created. Tested by
`FileMarkdownWriterFactory_CreateMarkdown_IllegalFileName_ThrowsArgumentException`.

**CreateMarkdown with an illegal folder segment throws ArgumentException**: Verifies that
a sub-folder path with an illegal segment (`a<b`, `Aux`, trailing dot) is rejected and no
directory is created. Tested by
`FileMarkdownWriterFactory_CreateMarkdown_IllegalFolderSegment_ThrowsArgumentException`.

**CreateMarkdown with legal braces and hyphens creates the file**: Verifies that a
sub-folder and name using `{`, `}`, `.`, and `-` are accepted and written. Tested by
`FileMarkdownWriterFactory_CreateMarkdown_LegalNames_CreatesFile`.

**CreateMarkdown reports the written files**: Verifies that `WrittenFiles` starts empty and,
after a root page is written twice, a page in a nested folder, and a page in a slash-padded
folder, lists `api.md`, `Ns/Type/Member.md`, and `Ns/Type.md` once each, matching the files
on disk, and that a page whose writer is disposed without completion is neither listed nor on
disk. Test: `FileMarkdownWriterFactory_CreateMarkdown_RootAndSubfolderFiles_ReportsWrittenFiles`.

**CreateMarkdown keeps an existing page until the writer completes it**: Verifies that while a
page from an earlier run is rewritten, the file still holds the earlier content, and that after
completion it holds the whole new content. Tested by
`FileMarkdownWriterFactory_CreateMarkdown_ExistingPage_KeepsOldContentUntilCompleted`.

**A generator failing partway keeps the earlier page**: Verifies that a generator that writes
part of a page and throws inside the writer's `using` block, before completing it, surfaces its
own exception, leaves the earlier page byte for byte, leaves no temporary file in the folder, and
does not report the page as written. Tested by
`FileMarkdownWriterFactory_CreateMarkdown_ExceptionBeforeComplete_KeepsEarlierPage`.

**CreateMarkdown replaces a hard link at the page path**: Verifies that a page path that is a hard
link to a file outside the output folder receives the new page while the other name keeps its
content. Tested by `FileMarkdownWriterFactory_CreateMarkdown_HardLinkAtPagePath_LeavesLinkedFileUnchanged`.

**CreateMarkdown replaces a symbolic link at the page path**: Verifies that a page path that is a
symbolic link to an outside file becomes a regular file with the new page, and the outside file keeps
its content. Tested by `FileMarkdownWriterFactory_CreateMarkdown_SymbolicLinkAtPagePath_LeavesTargetUnchanged`.

**CreateMarkdown replaces a folder link at the page path**: Verifies that a page path that is a folder
link (a junction on Windows, a symbolic link elsewhere) to an outside folder becomes a regular file
with the new page, and the outside folder keeps exactly its file; on Windows this exercises the removal
of the link before the rename is retried. Tested by
`FileMarkdownWriterFactory_CreateMarkdown_FolderLinkAtPagePath_ReplacesLinkAndKeepsTarget`.

**CreateMarkdown refuses a folder link inside the output folder**: Verifies that when the page's folder
inside the output folder is a link to an outside folder, `CreateMarkdown` throws
`UnauthorizedAccessException` naming the page, the outside folder stays empty, and nothing is listed.
Tested by `FileMarkdownWriterFactory_CreateMarkdown_FolderLinkInsideOutputFolder_ThrowsAndWritesNothingOutside`.

**CreateMarkdown follows a linked output folder**: Verifies that an output folder given as a link to a
folder receives the page in the link's target and lists it. Tested by
`FileMarkdownWriterFactory_CreateMarkdown_OutputFolderIsLink_WritesPageInTarget`.

**Page paths outside the output folder are rejected**: Verifies, at the ApiMarkCore system level
(requirement `ApiMarkCore-KeepOutputInsideOutputFolder`), that a folder or file name of `..`, a
folder path that escapes through `..` segments, and a drive folder are rejected with
`ArgumentException`, and that no file is written anywhere in the scratch folder and nothing is
listed in `WrittenFiles`. Tested by `ApiMarkCore_WriterFactory_PagePathOutsideOutputFolder_IsRejected`.
