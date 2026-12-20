## FileScope Verification

This document provides the verification evidence for the FileScope Shared Package. Requirements for
this Shared Package are defined in the FileScope Shared Package Requirements document
(`docs/reqstream/shared/file-scope.yaml`).

### Verification Approach

FileScope is verified by its own repository. Here, each advertised feature that ApiMark relies on is proven through the
tests of the ApiMark units that use it, with the real package: the `OutputManifestTests`,
`FileMarkdownWriterFactoryTests`, `FileMarkdownWriterTests`, and `GlobFileCollectorTests` of ApiMarkCore, the
`ClangAstParserTests` and `CppGeneratorTests` of ApiMarkCpp, the `VhdlGeneratorTests` of ApiMarkVhdl, and the
`ValidationTests`, `ValidationWorkspaceTests`, and `IntegrationTests` of ApiMarkTool. The tests prove that ApiMark gets
what it needs from the package (a page written atomically in a checked folder, an atomic page list, a stale page deleted
only as the file whose content was checked, an emptied folder and an old temporary file removed without following links,
a refused link named, a link that is never written or deleted through, a proven absence, a contained path, an ordered
and loop-safe pattern walk, a source read only inside the folders of the selected files, a scratch folder removed
without following links); they do not re-verify the internals of the package.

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
written, a page or page list written through a link, a page read or deleted through a linked folder, a missing
entry taken for an inaccessible one (or the reverse), a page path that leaves the output folder, a file
deleted whose content was not checked, a folder deleted that is not empty or is a link, or a
scratch folder whose cleanup follows a link, is a failure. So is a pattern walk that hangs on a link loop,
returns a file twice or through a link it found, or ignores the order of the patterns, and a VHDL source
read through a link to a file outside the folders of the selected files.

### Test Scenarios

**Trusted Scope** (`FileScope-Scope-TrustedScope`): pages are written into folders created on demand
below the resolved output folder, an output folder reached through a link is used as the user gave it,
and a relative and an absolute spelling of one folder are resolved alike. Tested by
`FileMarkdownWriterFactory_CreateMarkdown_WithSubFolder_CreatesDirectoryAndFile`,
`OutputManifest_Update_OutputFolderIsLink_DeletesStalePages`, and
`OutputManifest_FindPeerSharingFolder_RelativeAndAbsoluteOfSameFolder_ReturnsPeer`; relative patterns are
expanded against the base folder of a trusted scope, and a folder whose name holds pattern characters is
searched as the base of its own scope. Tested by `GlobFileCollector_Collect_RelativeVhdPattern_FindsVhdFiles`
and `GlobFileCollector_CollectBelow_FolderNameWithPatternCharacters_FindsFiles`.

**Atomic Replace** (`FileScope-Write-AtomicReplace`): a page list is written whole, and one whose write is
refused before the replacement leaves the earlier list byte for byte and no temporary file; a page written
through an atomic write stream leaves an existing page untouched until it is committed, is created in folders
made on demand, replaces a hard link or a folder link at its path without writing through it, and leaves the
earlier page and no temporary file when it is disposed without a commit or the commit fails. Tested by
`OutputManifest_Update_NoPreviousManifest_DeletesNothingAndListsWrittenPages`,
`OutputManifest_Update_PageListCannotBeWritten_DeletesNothingAndKeepsList` (Windows),
`FileMarkdownWriterFactory_CreateMarkdown_ExistingPage_KeepsOldContentUntilCompleted`,
`FileMarkdownWriterFactory_CreateMarkdown_WithSubFolder_CreatesDirectoryAndFile`,
`FileMarkdownWriterFactory_CreateMarkdown_HardLinkAtPagePath_LeavesLinkedFileUnchanged`,
`FileMarkdownWriterFactory_CreateMarkdown_FolderLinkAtPagePath_ReplacesLinkAndKeepsTarget`,
`FileMarkdownWriter_Dispose_WithoutComplete_DiscardsPage`, and
`FileMarkdownWriter_Complete_FolderAtPagePath_ThrowsAndLeavesNoTemporaryFile`.

**Relaxed Durability** (`FileScope-Write-RelaxedDurability`): pages written in a scope with relaxed durability
still replace the earlier page in one step and are never published when abandoned. Tested by
`FileMarkdownWriterFactory_CreateMarkdown_ExistingPage_KeepsOldContentUntilCompleted` and
`FileMarkdownWriterFactory_CreateMarkdown_ExceptionBeforeComplete_KeepsEarlierPage`. That nothing is flushed is
a performance property, not tested by timing.

**Block Links** (`FileScope-Scope-BlockLinks`): a stale page behind a linked folder is neither read nor
deleted and stays listed; a path through a linked folder and the link itself are reported as links; a
stale page replaced by a link is kept, its target untouched; a page list that is a link is never read;
an output folder that is itself reached through a link still has its stale pages deleted and receives
its pages; a page behind a folder link inside the output folder is refused, directly and end to end
through the tool, and nothing is written where the link leads. Tested by
`OutputManifest_Update_StalePageInLinkedFolder_IsNotDeleted`,
`OutputManifest_GetPathState_PathThroughLinkedFolder_IsLink`,
`OutputManifest_Update_StalePageReplacedByLink_IsKeptWarnedAndDropped`,
`OutputManifest_Update_PageListIsLink_DeletesNothingAndWarns`,
`OutputManifest_Update_OutputFolderIsLink_DeletesStalePages`,
`FileMarkdownWriterFactory_CreateMarkdown_FolderLinkInsideOutputFolder_ThrowsAndWritesNothingOutside`,
`FileMarkdownWriterFactory_CreateMarkdown_OutputFolderIsLink_WritesPageInTarget`, and
`ApiMarkTool_Outputs_FolderLinkInsideOutputFolder_FailsWithoutWritingOutside`.

**Allow Hard Links** (`FileScope-Scope-AllowHardLinks`): an unchanged stale page with a second hard link
outside the output folder is checked and deleted as one name, and the other name keeps its content.
Tested by `OutputManifest_Update_StalePageWithSecondHardLink_DeletesOnlyItsName`; a VHDL source with a second
hard link outside its folder is read. Tested by `VhdlGenerator_Parse_SourceWithSecondHardLink_IsRead`.

**Answers and Refusals** (`FileScope-Query-AnswersAndRefusals`): a file, a folder, a missing entry, a
missing parent folder, and a file used as a parent folder are told apart; `NotFound` is the only fault
that counts as missing, `LinkRefused` counts as a link, and every other fault as a path that cannot be
checked; a page list or stale page that cannot be read (held open without sharing on Windows, without read
permission elsewhere) is a refusal or a thrown operating-system error that keeps the list and the page.
Tested by `OutputManifest_GetPathState_ClassifiesExistingAndMissingPaths`,
`OutputManifest_ClassifyRefusal_MapsFaults`,
`OutputManifest_Update_UnreadablePageList_DeletesNothingAndKeepsList` (Windows), and
`OutputManifest_Update_StalePageCannotBeRead_IsKeptAndStillListed` (Windows).

**Conditional Deletion** (`FileScope-Delete-IfInspected`): an unchanged stale page is deleted after its
content was checked on the opened file, and its second hard link keeps its content; a page whose content
differs is kept; on Windows a file cannot be renamed over the page while it is checked, so the checked page is
deleted; on Linux and macOS a page replaced during the check is kept and stays listed; a read-only page on
Windows is reported and stays listed. Tested by `OutputManifest_Update_StaleEntry_DeletesPageAndEmptiedFolders`,
`OutputManifest_Update_StalePageEditedByUser_IsKeptWarnedAndDropped`,
`OutputManifest_Update_StalePageWithSecondHardLink_DeletesOnlyItsName`,
`OutputManifest_Update_StalePageReplacedWhileChecked_ReplacementIsRefused` (Windows),
`OutputManifest_Update_StalePageReplacedWhileChecked_IsKeptAndStillListed` (Linux and macOS), and
`OutputManifest_Update_StaleFileCannotBeDeleted_WarnsAndKeepsListingIt` (Windows).

**Names and Kinds** (`FileScope-List-NamesAndKinds`): a page renamed only in case is recognized by the
stored name; the first run counts the unlisted Markdown files of the folder tree; another page list
that is a folder is found and stops the deletion; two page lists in one folder find each other. Tested
by `OutputManifest_Update_CaseOnlyRename_KeepsRegeneratedPage`,
`OutputManifest_Update_NoPreviousManifest_WarnsAboutUnlistedMarkdown`,
`OutputManifest_Update_OtherPageListIsFolder_DeletesNothingAndWarns`, and
`OutputManifest_Update_TwoPageListsShareFolder_EachDeletesOnlyItsOwnStalePages`.

**Empty-Folder Deletion** (`FileScope-Delete-EmptyFolder`): the folders that the deletion of stale pages
leaves empty are removed from the deepest up, while a folder that still holds a page or a user's file, a
folder the user left empty, and the output folder itself (also when it is reached through a link) are kept.
Tested by `OutputManifest_Update_StaleEntry_DeletesPageAndEmptiedFolders`,
`OutputManifest_Update_FolderWithOtherFiles_KeepsFolder`, and
`OutputManifest_Update_OutputFolderIsLink_DeletesStalePages`.

**Stale Temporaries** (`FileScope-Delete-StaleTemporaries`): a run that removes stale pages also removes the
temporary files of killed writes that are an hour old, in the output folder and in the folders of the pages it
wrote or deleted, and keeps a recent one and every file whose name only resembles the pattern; keep mode
removes none; the NuGet package leaves out a file with the temporary name and packs a file with a similar name.
Tested by `OutputManifest_Update_StaleTemporaryFiles_AreRemovedOnceOld`,
`OutputManifest_Update_RemoveStaleFalse_KeepsStaleTemporaryFiles`, and
`ApiMarkMsbuild_NuGetPackage_DotNetProject_PacksUserFilesNamedLikePageLists`.

**Link Path** (`FileScope-Decision-LinkPath`): the warning for a stale page inside a linked folder names that
folder; a stale page that is itself a link is told apart from it and dropped; a page refused because of a
folder link inside the output folder names the link, directly and end to end through the tool. Tested by
`OutputManifest_Update_StalePageInLinkedFolder_IsNotDeleted`,
`OutputManifest_Update_StalePageReplacedByLink_IsKeptWarnedAndDropped`,
`FileMarkdownWriterFactory_CreateMarkdown_FolderLinkInsideOutputFolder_ThrowsAndWritesNothingOutside`, and
`ApiMarkTool_Outputs_FolderLinkInsideOutputFolder_FailsWithoutWritingOutside`.

**Resolve Under** (`FileScope-Path-ResolveUnder`): page list entries that are rooted, escape, or are not
pages are ignored; written files that escape are rejected before anything changes; page paths a
generator names that would leave the output folder are rejected. Tested by
`OutputManifest_Update_UnsafeEntries_NeverDeletesOutsideOrNonPageFiles`,
`OutputManifest_Update_InvalidWrittenFile_ThrowsArgumentException`, and
`ApiMarkCore_WriterFactory_PagePathOutsideOutputFolder_IsRejected`.

**Real Path** (`FileScope-Path-RealPath`): a folder and a link to it, a missing folder below a link and the
same folder below its target, and on Windows a short 8.3 name and the long name, are found to be one folder;
folders that differ only in case are one folder on Windows and macOS and two elsewhere; and the tool, given a
link to its output folder as a page list peer, fails before writing; a page writer given a linked output
folder writes in its target. Tested by
`OutputManifest_FindPeerSharingFolder_FolderAndLinkToIt_ReturnsPeer`,
`OutputManifest_FindPeerSharingFolder_LinkAndTargetWithMissingTail_ReturnsPeer`,
`OutputManifest_FindPeerSharingFolder_FoldersDifferingOnlyInCase_FollowsPlatformRule`,
`OutputManifest_FindPeerSharingFolder_ShortName_ReturnsPeer` (Windows),
`ApiMarkTool_PageListPeer_SameFolderThroughLink_FailsBeforeWriting`, and
`FileMarkdownWriterFactory_CreateMarkdown_OutputFolderIsLink_WritesPageInTarget`; a VHDL source folder named
through a link is resolved to its target, whose sources are read. Tested by
`VhdlGenerator_Parse_SourceFolderIsLink_ReadsSources`.

**Scratch Workspace** (`FileScope-Scratch-Workspace`): a validation workspace (a scratch folder with the
prefix the self-validation uses) is removed on disposal with everything in it, and a folder link left
inside it (a junction on Windows, a symbolic link elsewhere) is removed as the link while the folder it
points to and the file in it are left alone; the self-validation runs every self-test in such a folder
and passes; the files ApiMark creates for clang are in a scratch folder of their own under the temporary
folder, removed when parsing ends or fails, a folder link left in it removed as the link. Tested by
`ValidationWorkspace_Dispose_LinkInside_RemovesFolderAndKeepsLinkTarget`, `Validation_Run_WithValidContext_ExitsZero`,
`ClangAstParser_Parse_ClangFiles_AreInOwnTemporaryFolderRemovedAfterParse`,
`ClangAstParser_Parse_ClangFailsWithoutOutput_RemovesTemporaryFolder`, and
`ClangAstParser_Parse_LinkLeftInTemporaryFolder_RemovesLinkAndKeepsTarget`.

**Ordered Patterns** (`FileScope-Glob-OrderedPatterns`): the last pattern that matches a file decides, so an
include after an exclusion brings a file back; names from the first wildcard on match ignoring case; `?` and
`[ab]` match one character; and a malformed pattern is refused with an error that names it. Tested by
`GlobFileCollector_Collect_ExclusionThenInclusion_LastMatchingPatternDecides`,
`GlobFileCollector_Collect_WildcardPart_IgnoresCase`,
`GlobFileCollector_Collect_QuestionMarkAndCharacterClass_MatchOneCharacter`, and
`GlobFileCollector_Collect_InvalidPattern_ThrowsArgumentException`.

**Loop-Safe Traversal** (`FileScope-Glob-LoopSafeTraversal`): a link loop below a pattern folder or an
include folder (also one that is itself a link) is not entered and each file is returned once; a link to a
folder outside is not searched; a link a pattern names before its first wildcard is searched; a C++ include
folder holding a loop documents each header once. Tested by
`GlobFileCollector_Collect_LinkLoopBelowPatternFolder_ReturnsEachFileOnceAndWarns`,
`GlobFileCollector_Collect_FolderLinkToOutside_IsNotSearchedAndWarns`,
`GlobFileCollector_Collect_PatternNamesLinkedFolder_SearchesIt`,
`GlobFileCollector_CollectBelow_FolderIsLinkWithLoopInside_ReturnsEachFileOnce`, and
`CppGenerator_Generate_IncludeFolderWithLinkLoop_DocumentsEachHeaderOnce`.

**Glob Diagnostics** (`FileScope-Glob-ReportDiagnostics`): a link not entered is reported (and becomes a
warning), a pattern whose folder does not exist matches nothing without an error or a message, and
overlapping patterns return each file once. Tested by
`GlobFileCollector_Collect_LinkLoopBelowPatternFolder_ReturnsEachFileOnceAndWarns`,
`GlobFileCollector_Collect_NonExistentRoot_ReturnsEmptyWithoutThrowing`, and
`GlobFileCollector_Collect_OverlappingPatterns_ReturnsSortedDeduplicated`.

**Missing Literals** (`FileScope-Glob-MissingLiterals`): an include pattern without wildcards that names a
missing file, also one in a missing folder, is listed as written, once, and becomes the error that names it.
Tested by `GlobFileCollector_Collect_MissingLiteralFile_ThrowsFileNotFoundExceptionNamingIt` and
`GlobFileCollector_Collect_SeveralMissingLiteralFiles_NamesEachOnce`.

**File Identity** (`FileScope-Path-FileIdentity`): a file reached through a folder link and its real
folder, through two include folders that are one folder, or through two hard links has one identity, so it
is returned once. Tested by
`GlobFileCollector_Collect_FileReachedThroughLinkAndRealFolder_ReturnsFirstNameOnly`,
`GlobFileCollector_Collect_TwoHardLinksOfOneFile_ReturnsFirstNameOnly`, and
`GlobFileCollector_CollectBelow_FolderAndLinkToIt_ReturnsEachFileOnce`.

**Within Links** (`FileScope-Scope-WithinLinks`): a VHDL source that is a symbolic link to a file outside
the folders of the selected files is refused and its content never read, also when an excluded pattern
names the target's folder, while a link to a file inside the folder of a selected file and a pattern folder
that is itself a link are read. Tested by
`VhdlGenerator_Parse_SourceFileLinkToOutside_ReportsErrorWithoutReading`,
`VhdlGenerator_Parse_SourceFileLinkIntoFolderOfExcludedPattern_ReportsErrorWithoutReading`,
`VhdlGenerator_Parse_SourceFileLinkIntoFolderOfSelectedFile_IsRead`, and
`VhdlGenerator_Parse_SourceFolderIsLink_ReadsSources`.
