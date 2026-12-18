## FileScope Verification

This document provides the verification evidence for the FileScope Shared Package. Requirements for
this Shared Package are defined in the FileScope Shared Package Requirements document
(`docs/reqstream/shared/file-scope.yaml`).

### Verification Approach

FileScope is verified by its own repository. Here, each advertised feature that ApiMark relies on is
proven through the tests of the ApiMark units that use it, with the real package: the
`OutputManifestTests`, `FileMarkdownWriterFactoryTests`, and `FileMarkdownWriterTests` of ApiMarkCore,
and the `ContextTests`, `ValidationTests`, `ValidationWorkspaceTests`, and `IntegrationTests` of
ApiMarkTool. The tests prove that
ApiMark gets what it needs from the package (an atomic page, a link that is never written or deleted
through, a proven absence, a contained path); they do not re-verify the internals of the package.

### Test Environment

Each test works in its own `ScratchDirectory`. No setup beyond the standard test runner is needed. A
hard link needs no privilege and is created on every machine; a junction needs none on Windows; a
symbolic link needs Developer Mode or an administrator on Windows and nothing elsewhere. The folder
link tests use a junction on Windows and a symbolic link on Linux and macOS. A test that needs a kind of
link the machine cannot create is skipped with the reason FileScope reports, unless the environment
variable `FILESCOPE_REQUIRE_LINKS=1` is set, as it is in the CI test step on every operating system,
where the test fails instead. The tests that need a read-only file to refuse deletion run on Windows only,
as their source filters state. The tests that need an unreadable file hold it open without sharing on
Windows and remove its permissions elsewhere; they are traced to the Windows run, pass on Linux and macOS
too, and are skipped only where the file can still be read (for example when the tests run as root).

### Acceptance Criteria

All scenarios below pass on Windows, Linux, and macOS. A page or page list that is visible half
written, an output written through a link, a page read or deleted through a linked folder, a missing
entry taken for an inaccessible one (or the reverse), a page path that leaves the output folder, or a
scratch folder whose cleanup follows a link, is a failure.

### Test Scenarios

**Trusted Scope** (`FileScope-Scope-TrustedScope`): pages are written into folders created on demand
below the resolved output folder, the log is written into a folder created on demand, and an output
folder reached through a link is used as the user gave it. Tested by
`FileMarkdownWriterFactory_CreateMarkdown_WithSubFolder_CreatesDirectoryAndFile`,
`Context_Create_LogInMissingFolder_CreatesLogFile`, and
`OutputManifest_Update_OutputFolderIsLink_DeletesStalePages`.

**Atomic Replace** (`FileScope-Write-AtomicReplace`): an existing page keeps its content until the
writer completes it and then holds the whole new content; a page published only on completion; a writer
disposed without completion leaves the earlier page byte for byte and no temporary file; a commit that
the operating system refuses (a read-only page on Windows) throws, leaves the earlier page, and leaves no
temporary file; a hard link at a page path is replaced while the other name keeps its content, also end
to end through the tool; a page list is written whole, and one that cannot be written leaves the earlier
list byte for byte and no temporary file; a results file is written into a missing folder. Tested by
`FileMarkdownWriterFactory_CreateMarkdown_ExistingPage_KeepsOldContentUntilCompleted`,
`FileMarkdownWriterFactory_CreateMarkdown_HardLinkAtPagePath_LeavesLinkedFileUnchanged`,
`FileMarkdownWriter_Complete_AfterWrite_PublishesAndClosesFile`,
`FileMarkdownWriter_Dispose_WithoutComplete_DiscardsPage`,
`FileMarkdownWriter_Complete_ReadOnlyPage_ThrowsAndKeepsEarlierPage` (Windows),
`OutputManifest_Update_NoPreviousManifest_DeletesNothingAndListsWrittenPages`,
`OutputManifest_Update_PageListCannotBeWritten_DeletesNothingAndKeepsList` (Windows),
`Validation_Run_WithResultsFileInMissingFolder_WritesFile`, and
`ApiMarkTool_Outputs_HardLinkAtPagePath_IsReplacedNotWrittenThrough`.

**Replace on Open** (`FileScope-Write-ReplaceOnOpen`): the log is created in a missing folder, and a log
path that is a hard link to another file is replaced as a name while the other file keeps its content,
also end to end through the tool. Tested by `Context_Create_LogInMissingFolder_CreatesLogFile`,
`Context_Create_LogPathIsHardLink_ReplacesLinkNotTarget`, and
`ApiMarkTool_Outputs_HardLinkAtPagePath_IsReplacedNotWrittenThrough`.

**Block Links** (`FileScope-Scope-BlockLinks`): a stale page behind a linked folder is neither read nor
deleted and stays listed; a path through a linked folder and the link itself are reported as links; a
stale page replaced by a link is kept, its target untouched; a page list that is a link is never read;
an output folder that is itself reached through a link still has its stale pages deleted. Tested by
`OutputManifest_Update_StalePageInLinkedFolder_IsNotDeleted`,
`OutputManifest_GetPathState_PathThroughLinkedFolder_IsLink`,
`OutputManifest_Update_StalePageReplacedByLink_IsKeptWarnedAndDropped`,
`OutputManifest_Update_PageListIsLink_DeletesNothingAndWarns`, and
`OutputManifest_Update_OutputFolderIsLink_DeletesStalePages`.

**Allow Hard Links** (`FileScope-Scope-AllowHardLinks`): an unchanged stale page with a second hard link
outside the output folder is hashed and deleted as one name, and the other name keeps its content.
Tested by `OutputManifest_Update_StalePageWithSecondHardLink_DeletesOnlyItsName`.

**Answers and Refusals** (`FileScope-Query-AnswersAndRefusals`): a file, a folder, a missing entry, a
missing parent folder, and a file used as a parent folder are told apart; `NotFound` is the only fault
that counts as missing, `LinkRefused` counts as a link, and every other fault as a path that cannot be
checked; a page list or stale page that cannot be read (held open without sharing on Windows, without read
permission elsewhere) is a refusal or a thrown operating-system error that keeps the list and the page.
Tested by `OutputManifest_GetPathState_ClassifiesExistingAndMissingPaths`,
`OutputManifest_ClassifyRefusal_MapsFaults`,
`OutputManifest_Update_UnreadablePageList_DeletesNothingAndKeepsList` (Windows), and
`OutputManifest_Update_StalePageCannotBeRead_IsKeptAndStillListed` (Windows).

**Entry Identity** (`FileScope-Query-EntryIdentity`): the identity, length, and last write time that
`TryGetInfo` reports for a stale page before its content is checked differ from those reported right
before its deletion once a file with the same bytes has been renamed over it, so the page is kept and
stays listed. Tested by `OutputManifest_Update_StalePageReplacedAfterCheck_IsKeptAndStillListed`.

**Names and Kinds** (`FileScope-List-NamesAndKinds`): a page renamed only in case is recognized by the
stored name; the first run counts the unlisted Markdown files of the folder tree; another page list
that is a folder is found and stops the deletion; two page lists in one folder find each other. Tested
by `OutputManifest_Update_CaseOnlyRename_KeepsRegeneratedPage`,
`OutputManifest_Update_NoPreviousManifest_WarnsAboutUnlistedMarkdown`,
`OutputManifest_Update_OtherPageListIsFolder_DeletesNothingAndWarns`, and
`OutputManifest_Update_TwoPageListsShareFolder_EachDeletesOnlyItsOwnStalePages`.

**One-Name Deletion** (`FileScope-Delete-OneName`): a stale page is deleted as one name and its emptied
folders stay; a second hard link keeps its content; a read-only page is reported and stays listed. Tested by
`OutputManifest_Update_StaleEntry_DeletesPageAndKeepsFolders`,
`OutputManifest_Update_StalePageWithSecondHardLink_DeletesOnlyItsName`, and
`OutputManifest_Update_StaleFileCannotBeDeleted_WarnsAndKeepsListingIt` (Windows).

**Resolve Under** (`FileScope-Path-ResolveUnder`): page list entries that are rooted, escape, or are not
pages are ignored; written files that escape are rejected before anything changes; page paths a
generator names that would leave the output folder are rejected. Tested by
`OutputManifest_Update_UnsafeEntries_NeverDeletesOutsideOrNonPageFiles`,
`OutputManifest_Update_InvalidWrittenFile_ThrowsArgumentException`, and
`ApiMarkCore_WriterFactory_PagePathOutsideOutputFolder_IsRejected`.

**Real Path** (`FileScope-Path-RealPath`): a folder and a link to it, a missing folder below a link and the
same folder below its target, and on Windows a short 8.3 name and the long name, are found to be one folder;
folders that differ only in case are one folder on Windows and macOS and two elsewhere; and the tool, given a
link to its output folder as a page list peer, fails before writing. Tested by
`OutputManifest_FindPeerSharingFolder_FolderAndLinkToIt_ReturnsPeer`,
`OutputManifest_FindPeerSharingFolder_LinkAndTargetWithMissingTail_ReturnsPeer`,
`OutputManifest_FindPeerSharingFolder_FoldersDifferingOnlyInCase_FollowsPlatformRule`,
`OutputManifest_FindPeerSharingFolder_ShortName_ReturnsPeer` (Windows), and
`ApiMarkTool_PageListPeer_SameFolderThroughLink_FailsBeforeWriting`.

**Scratch Workspace** (`FileScope-Scratch-Workspace`): a validation workspace (a scratch folder with the
prefix the self-validation uses) is removed on disposal with everything in it, and a folder link left
inside it (a junction on Windows, a symbolic link elsewhere) is removed as the link while the folder it
points to and the file in it are left alone; the self-validation runs every self-test in such a folder
and passes. Tested by `ValidationWorkspace_Dispose_LinkInside_RemovesFolderAndKeepsLinkTarget` and
`Validation_Run_WithValidContext_ExitsZero`.
