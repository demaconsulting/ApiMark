## OutputManifest

### Verification Approach

OutputManifest is verified with unit tests in `test/ApiMark.Core.Tests/OutputManifestTests.cs`. The tests
call the real `OutputManifest.Update` on the real file system, because its behavior is about files and
folders on disk: which pages are deleted, which are kept, and what the page lists hold. Outputs that share
a folder are simulated by calling `Update` with different keys on the same folder. The pure key and name
checks (`IsValidKey`, `GetFileName`, `IsPageListFile`) are called directly. Each test creates a unique
FileScope `ScratchDirectory` with an output folder inside it, so that files "outside" the output folder can
be checked too, and disposes it afterward (deleted without following links). The warning lines are captured
with the in-memory `IContext` test double (`InMemoryContext`). Page list contents are read back from the
file the unit wrote. No other dependency is replaced: FileScope (the Shared Package) and `FileNameRules` are
documented dependencies used as they are; the tests verify ApiMark's use of FileScope, not FileScope itself.

A path that cannot be checked (for example access denied) is simulated through the internal probe seam:
the internal `Update` overload takes a probe filter, and the tests pass one that answers `Inaccessible`
for chosen full paths and keeps what FileScope reported for every other path. This is deterministic on
every platform and needs no access-control setup, which would depend on the operating system and on
whether the tests run as an administrator or root. The real mapping from FileScope answers to path states
is checked directly, through `GetPathState` on real files, folders, and links and `ClassifyRefusal` on each
fault.

### Test Environment

The tests need a writable temporary folder. Several scenarios depend on the platform:

- The link tests create their links with `ScratchDirectory.TryCreateLink`: a junction on Windows (which
  needs no privilege), a symbolic link on Linux and macOS, and a hard link (which needs no privilege) for
  `OutputManifest_Update_StalePageWithSecondHardLink_DeletesOnlyItsName`. A test is skipped when the
  machine cannot create the kind of link it needs, unless `FILESCOPE_REQUIRE_LINKS=1` is set, as in the CI
  test step on every operating system, where it fails instead; the linked-folder requirement is traced to
  the Windows, Linux, and macOS runs.
- `OutputManifest_Update_StaleFileCannotBeDeleted_WarnsAndKeepsListingIt` and
  `OutputManifest_Update_OneOfTwoStaleFilesCannotBeDeleted_DeletesOtherAndKeepsItListed` rely on Windows
  refusing to delete a read-only file and are skipped on other platforms.
- `OutputManifest_Update_UnreadablePageList_DeletesNothingAndKeepsList` makes the page list unreadable: on
  Windows it holds the list open without sharing, a mandatory lock; elsewhere it removes every permission of
  the list (mode `000`) and restores it afterwards, because an open file without sharing is only an advisory
  lock there that FileScope's reads ignore. It is skipped where the file can still be read (for example when
  the tests run as root), and its requirement is traced to the Windows run; on Linux and macOS it passes as
  added evidence.
- `OutputManifest_Update_OtherPageListUnreadable_DeletesNothingAndListsAllPages` makes another output's
  page list unreadable the same way and is skipped and traced in the same way.
- `OutputManifest_Update_WrittenPageCannotBeRead_ListsItWithoutContentRecord` and
  `OutputManifest_Update_StalePageCannotBeRead_IsKeptAndStillListed` make a page unreadable the same way and
  are skipped and traced in the same way. Without read permission FileScope cannot inspect the stale page
  either, so outside Windows the stale page counts as one that cannot be checked; the test asks the same
  probe the page list uses which of the two warnings applies, and every other check is the same.
- `OutputManifest_Update_PageListCannotBeWritten_DeletesNothingAndKeepsList` blocks the new page list: on
  Windows it marks the list read-only, which makes the atomic replace fail while the list stays readable;
  elsewhere it makes the output folder read-only while the stale page's subfolder stays writable, so
  FileScope cannot create its temporary file. It is skipped when the folder can still be written (for
  example when running as root), and its requirement is traced to the Windows run.

`OutputManifest_Update_CaseOnlyRename_KeepsRegeneratedPage` probes whether the scratch folder tells case
apart and adds the case-sensitive assertion only there.

### Acceptance Criteria

- All `OutputManifestTests` test cases pass with zero failures (platform-dependent tests may be skipped
  as described above).
- The first run deletes nothing, writes a sorted list of exactly the written pages, each as
  `<16 lower-case hex digits of its SHA-256> <path>` under the version 2 header, in UTF-8 without a
  byte-order mark and with `\n` line ends, and leaves no temporary file.
- A stale page is deleted only while its content matches the recorded one: a page edited by the user, a
  file the user created at a listed path whose page was already deleted (the state a failed second list
  write leaves), and an entry without a recorded content are kept, reported once, and dropped from the
  list; a stale page that cannot be read to check it is kept, reported, and still listed with its recorded
  content; a written page that cannot be read back is listed without a recorded content, with a warning.
- A stale page is deleted only as the file whose content was checked: on Linux and macOS a page replaced
  while it is checked is kept, reported, and still listed with its recorded content, so a later run checks
  it again; on Windows it cannot be replaced while it is checked.
- When one stale page of a run is deleted and another is not (replaced during the check, or it cannot be
  deleted), only the deleted page is dropped from the list; the other stays listed with its recorded
  content, and a later run deletes it.
- Keep mode carries an earlier entry byte for byte with the content recorded when ApiMark wrote it.
- The first run warns once when unlisted Markdown files are present, and not in keep mode or later runs.
- Stale pages are deleted, and so are the folders that this leaves empty; a folder that still holds a file,
  a folder the user left empty, and the output folder are kept.
- Unlisted files are never deleted; invalid entries are reported, never deleted, and dropped from the list.
- A case-only rename keeps the page just written.
- A page in a linked folder, or one that cannot be deleted, is kept, reported, and still listed.
- An earlier list that cannot be read is reported and left unchanged, no page is deleted, and a later run
  that can read it deletes the stale page.
- A new list that cannot be written is reported and no page is deleted; the list on disk is either the earlier
  one or the new one, and both still name the stale pages for a later run. The test blocks the write before the
  replacement, so the earlier list is unchanged byte for byte, no temporary file is left, and a later run that can
  write it deletes the stale page.
- A list that still names a stale page, as left by a run that stopped after writing its list but before
  deleting, makes the next run delete that page.
- FileScope's temporary files of killed writes are removed once they are old, in remove mode only; a recent
  one and files whose names only resemble the pattern are never deleted.
- A stale page replaced by a link is kept with its target and dropped from the list with a warning; a page
  list that is a link is never read, and nothing is deleted; a stale page with a second hard link is
  deleted as one name; an output folder reached through a link still has its stale pages deleted.
- Keep mode deletes no page and lists old and new pages; a later normal run deletes the stale ones.
- An invalid written path is rejected before anything is written.
- A key gives its own page list in lower case; keys that differ only in case share it; an invalid key is
  rejected before anything on disk changes.
- Outputs with different page lists in one folder keep each other's pages across reruns, each deletes its
  own stale pages, and a stale page that another list names is kept, dropped from the own list, and
  reported in one note; once no list names it any more, it is deleted.
- The first run of a list does not count other lists' pages as unlisted.
- When another page list cannot be read, nothing is deleted, one warning names it, and the own list still
  names the earlier pages.
- A folder with a page list name counts as another list that cannot be read: nothing is deleted and one
  warning names it; a folder with an old temporary list name is neither deleted nor read as a list.
- The existence probe gives `File`, `Directory` or `Missing` for real paths, including a missing parent
  folder and a file used as a parent folder, and `Link` for a linked folder and a path through it; only
  `PathFault.NotFound` maps to `Missing`, `LinkRefused` to `Link`, and every other refusal to `Inaccessible`.
- An own list that cannot be checked is reported once as unreadable (no first-run warning), left byte for
  byte, and no page is deleted; a later run that can check it deletes the stale page.
- A stale page that cannot be checked is kept and still listed with its recorded content: silently in keep
  mode, with one warning in remove mode; a later run that can check it deletes it.
- A case-only rename whose folder cannot be checked keeps the earlier entry listed with a warning and
  deletes nothing.
- A run that writes nothing into an output folder that cannot be checked warns once and changes nothing.
- A stale page that another list names and that cannot be checked is dropped from the own list, kept, and
  counted in the note.
- A peer folder is reported only when it is the output folder after links, short 8.3 names, and case (by the
  platform's rule) are resolved, also before the folder exists; a path that cannot be resolved never matches.

### Test Scenarios

**OutputManifest_Update_NoPreviousManifest_DeletesNothingAndListsWrittenPages**: pages are written into a
folder that also holds an old page and no list; the old page stays, and the list names the written pages
in ordinal order, each after the first 16 lower-case hex digits of the SHA-256 of its content, under the
version 2 header, with the documented encoding and line ends.

**OutputManifest_Update_NoPreviousManifest_WarnsAboutUnlistedMarkdown**: a folder with two user Markdown
files and a text file gets one warning that counts two files on the first run and none on the second; a
folder without unlisted pages and a keep-mode first run give no warning.

**OutputManifest_Update_StaleEntry_DeletesPageAndEmptiedFolders**: pages in nested folders that the next
run does not write are deleted together with the folders they leave empty, from the deepest up, while a
folder that still holds a page, a folder the user left empty, and the output folder stay, with no line; a run
that writes nothing leaves the page list as the only file, removes the folder it emptied, and keeps the
user's empty folder and the output folder.

**OutputManifest_Update_FolderWithOtherFiles_KeepsFolder**: a stale page is deleted, but its folder stays
because the user put a file there.

**OutputManifest_Update_FileNotInManifest_LeavesFileInPlace**: user pages added after a run are neither
deleted, nor listed, nor reported.

**OutputManifest_Update_RemoveStaleFalse_KeepsPagesAndStillListsThem**: a keep-mode run keeps a stale
page and lists it with the new pages; the next normal run deletes it and the folder it emptied.

**OutputManifest_Update_RemoveStaleFalse_CarriesRecordedContentOfEditedPage**: a listed page is edited and
no longer written; a keep-mode run leaves its entry byte for byte as ApiMark recorded it, and the next
normal run keeps the edited page with the user's text, gives one "changed" warning, and lists only
`api.md`.

**OutputManifest_Update_StalePageEditedByUser_IsKeptWarnedAndDropped**: the user appends text to the listed
page `Ns/Old.md`; a run that no longer writes it keeps the page with the user's text, gives one warning
that it changed since ApiMark wrote it, and lists only `api.md`; the next run gives no warning.

**OutputManifest_Update_ListedPathRecreatedByUser_IsKeptWarnedAndDropped**: the list still names `Old.md`
with ApiMark's content after the page was deleted (the state a failed second write of the list leaves), and
the user creates a file of their own at that path; the next run keeps the user's file, gives one warning
that names it, and lists only `api.md`; a later run gives no warning.

**OutputManifest_Update_StaleEntryWithoutContentRecord_IsNotDeleted**: a list whose lines record no content
(version 1 style) names a stale page; the run keeps it, gives one "no record" warning, and writes only
`api.md` with its recorded content.

**OutputManifest_Update_WrittenPageCannotBeRead_ListsItWithoutContentRecord**: a written page that cannot
be read gives one warning and is listed as a path alone; a later run that no longer writes it keeps
it with the "no record" warning and drops it.

**OutputManifest_Update_StalePageCannotBeRead_IsKeptAndStillListed**: a stale page that cannot be read is
not deleted, gives one warning (that it could not be checked or deleted, or, where it cannot even be
inspected, that it could not be checked), and the list stays byte for byte as it was; once readable again,
the next run deletes it.

**OutputManifest_Update_StalePageReplacedWhileChecked_IsKeptAndStillListed** (Linux and macOS; skipped on
Windows): through the internal `whileChecking` hook, a file with the same bytes is renamed over the stale page
`Old.md` while FileScope holds it for the content check; the replacing file is kept, exactly one warning says
that the page was replaced or changed while ApiMark checked it, and the list stays byte for byte as it was; the
next run, without the hook, checks the content again and deletes the page with no line.

**OutputManifest_Update_StalePageReplacedWhileChecked_ReplacementIsRefused** (Windows; skipped elsewhere):
through the same hook, the rename over the stale page `Old.md` is refused with an `IOException` or
`UnauthorizedAccessException` while FileScope holds the page; the checked page is deleted, no line is written,
and the list names only `api.md`.

**OutputManifest_Update_OneOfTwoStalePagesReplacedWhileChecked_DeletesOtherAndKeepsItListed** (Linux and
macOS; skipped on Windows): two stale pages are pending deletion in one run, and through the internal
`whileChecking` hook a file with the same bytes is renamed over one of them during its check, in both deletion
orders; the other page is deleted and no longer listed, while the replaced page is kept, gives exactly one
warning, and stays listed with the content ApiMark wrote; the next run, without the hook, deletes it with no
line.

**OutputManifest_Update_OneOfTwoStaleFilesCannotBeDeleted_DeletesOtherAndKeepsItListed**: two stale pages
are pending deletion in one run and one of them is read-only; the other page is deleted and no longer
listed, while the read-only page stays on disk, gives exactly one "could not check or delete" warning, and stays
listed with the content ApiMark wrote; once writable again, the next run deletes it.

**OutputManifest_Update_UnsafeEntries_NeverDeletesOutsideOrNonPageFiles**: a tampered list names
`../outside.md`, `/abs.md`, `C:/x.md`, a back-slash path, `sub/../../outside.md`, `notes.txt`, `./x.md`,
`sub//x.md`, and `.md`, and has malformed content lines for `Old.md` (non-hex, too short, upper-case hex,
two spaces) and with an unsafe or empty path; every named file survives, every entry is reported, and none
is listed again.

**OutputManifest_Update_CaseOnlyRename_KeepsRegeneratedPage**: `Foo.md` is listed and `foo.md` is written;
the written page exists, only one page is left, and on a case-sensitive folder it is the new spelling.

**OutputManifest_Update_StalePageInLinkedFolder_IsNotDeleted**: a listed page behind a linked folder (a
junction on Windows, a symbolic link elsewhere) pointing outside the output folder is neither read nor
deleted, its content is unchanged, the one warning names the linked folder `Linked` exactly, and it stays
listed.

**OutputManifest_Update_StalePageReplacedByLink_IsKeptWarnedAndDropped**: after a run listed `Old.md`, the
user replaced it by a link (a junction on Windows, a symbolic link to a file elsewhere); a run that no
longer writes it keeps the link and its target, gives one warning that the page is now a link, and no
longer lists it.

**OutputManifest_Update_StalePageWithSecondHardLink_DeletesOnlyItsName**: a listed, unchanged `Old.md` has a
second hard link outside the output folder; a run that no longer writes it deletes the page's name in the
output folder, writes no line, and the other name keeps the content.

**OutputManifest_Update_OutputFolderIsLink_DeletesStalePages**: the output folder is given as a link to the
real folder (a junction on Windows, a symbolic link elsewhere); a run through the link that no longer
writes `Ns/Old.md` deletes it and the folder it emptied, writes no line, and keeps the link and the real
folder.

**OutputManifest_Update_PageListIsLink_DeletesNothingAndWarns**: the plain page list is a link (a junction
on Windows, a symbolic link to a list outside the output folder elsewhere); the run deletes nothing, leaves
the link and the outside list unchanged, and gives one warning that the list is a link.

**OutputManifest_Update_StaleTemporaryFiles_AreRemovedOnceOld**: hour-old files with FileScope's temporary
name in the root, in the folder of a written page, and beside a stale page are removed by a run that deletes
stale pages, and so is the folder that held only the stale page and the leftover; a recent temporary file and
hour-old files whose names only resemble the pattern (the temporary page list of an earlier ApiMark version,
an earlier `.apimark-<hex>.tmp` page file, upper-case hex digits, 11 digits) stay, and no line is written.

**OutputManifest_Update_DeletionsWithReducedGuarantees_WriteOneNote**: through the internal `reducedFilter`
seam, which marks deletions as performed with reduced guarantees (FileScope reports them only on overlay,
network, and unknown file systems, which the test machines do not use), a run deletes a stale page in the root,
two stale pages alone in a folder, and that folder; every deletion passes the seam, and exactly one `Note:`
line names the output folder and says that the deletions were checked by name.

**OutputManifest_Update_FolderDeletionWithReducedGuarantees_WritesNote**: a run whose deletions all ran with
full guarantees writes no line; a later run in which only the emptied-folder deletion is marked as reduced
writes the one `Note:` line.

**OutputManifest_Update_RemoveStaleFalse_KeepsStaleTemporaryFiles**: a keep-mode run leaves an hour-old file
with FileScope's temporary name in place.

**OutputManifest_Update_StaleFileCannotBeDeleted_WarnsAndKeepsListingIt**: a read-only stale page is
reported and stays listed; once writable, the next run deletes it.

**OutputManifest_Update_UnreadablePageList_DeletesNothingAndKeepsList**: a run while the page list cannot
be read deletes no stale page, gives one warning, and leaves the list naming the earlier
pages; once the list is readable again, the next run deletes the stale page.

**OutputManifest_Update_PageListCannotBeWritten_DeletesNothingAndKeepsList**: a run while the page list
cannot be written (read-only list on Windows, read-only output folder elsewhere) keeps the stale page
`Ns/Old.md`, gives one warning that the list could not be written, and leaves no `*.tmp` file; both blocks
refuse the write before the replacement, so the list stays byte for byte as it was (a refusal after the
replacement, which leaves the new list naming the same stale page, cannot be provoked portably). Once the list
can be written, the next run deletes the stale page and the folder it emptied and lists only the written pages.

**OutputManifest_Update_ListNamesStalePageLeftByStoppedRun_NextRunDeletesIt**: a list that names `api.md`
and the stale page `Ns/Old.md` with their recorded content, which is still on disk unchanged (the state a
run leaves when it stops after writing
its list but before deleting), makes a run that writes `api.md` delete the page and the folder it emptied,
list only `api.md`, and write no line.

**OutputManifest_Update_InvalidWrittenFile_ThrowsArgumentException**: a written path that leaves the
folder, is not a page, or uses a back slash is rejected and no list is written.

**OutputManifest_Update_NothingWrittenAndNoFolder_CreatesNothing**: an empty run into a folder that does
not exist does not create the folder.

**OutputManifest_Update_WithKey_WritesKeyedPageListOnly**: a run with the key `Docs` writes
`.apimark-manifest-docs` naming its pages, and no plain `.apimark-manifest`.

**OutputManifest_Update_KeyDiffersOnlyInCase_UsesSamePageList**: a run with the key `Docs` writes `a.md` and
`b.md`; a run with `docs` writes only `a.md` and deletes `b.md`, proving both use one list.

**OutputManifest_Update_TwoPageListsShareFolder_EachDeletesOnlyItsOwnStalePages**: for the plain list with
the key `b`, and for the keys `a` and `b`, two outputs write `api.md` and two pages each into one folder
with a user file, twice; every page stays. Then each stops writing one page: those two pages are deleted,
while `api.md`, the current pages, and the user file stay, and each list names only its own pages.

**OutputManifest_Update_StalePageListedByOtherPageList_IsKeptAndNoted**: list `b` names `shared/p.md` (once
spelled the same, once as `Shared/P.md`); list `a` wrote it and then stops writing it. The page stays, list
`a` no longer names it, and exactly one `Note:` line names `.apimark-manifest-b`.

**OutputManifest_Update_SharedPageNoLongerWrittenByEither_IsDeletedByLaterRun**: after list `a` handed the
shared page to list `b`, list `b` stops writing it too; the page and the folder it emptied are deleted.

**OutputManifest_Update_NoPreviousManifest_IgnoresPagesOfOtherPageLists**: list `b` names `b.md`; the first
run of list `a` warns about ` 1 Markdown file(s)`, the user's file only, and deletes nothing.

**OutputManifest_Update_OtherPageListUnreadable_DeletesNothingAndListsAllPages**: while list `b` cannot be
read, list `a` stops writing `old.md`; `old.md` stays, one warning names list `b`, and list
`a` names `old.md` with the new pages. Once list `b` is readable again, the next run deletes `old.md`.

**OutputManifest_Update_OtherPageListIsFolder_DeletesNothingAndWarns**: a folder `.apimark-manifest-other`
and an hour-old folder named like an old temporary page list `.apimark-manifest-a.<guid>.tmp` exist while
list `a` stops writing `old.md`; `old.md` stays, one warning names `.apimark-manifest-other`, list `a` names
`old.md` with the new pages, and both folders stay. Once the `.apimark-manifest-other` folder is deleted, the
next run deletes `old.md`.

**OutputManifest_Update_InvalidKey_ThrowsArgumentException**: an empty, white-space, dotted, path-like,
back-slash, dash-first, non-ASCII, or 65-character key throws `ArgumentException` for `key`, and no file in
the folder changes.

**OutputManifest_IsValidKey_ReturnsExpected**: `a`, `A1`, `docs_api-2`, and 64 letters are valid; null,
empty, white space, `a.b`, `../x`, `a/b`, `a\b`, `-a`, `_a`, `é`, and 65 letters are not.

**OutputManifest_GetFileName_ReturnsPlainOrKeyedName**: no key gives `.apimark-manifest`, `Docs` gives
`.apimark-manifest-docs`, and an invalid key throws.

**OutputManifest_IsPageListFile_RecognizesExactPageListNames**: `.apimark-manifest` and `.apimark-manifest-docs` are
recognized; temporary names (`.apimark-manifest.<32 hex digits>.tmp`, `.apimark-manifest-docs.<32 hex digits>.tmp`,
FileScope's `.fs-<12 hex>.tmp`, and `.apimark-<hex>.tmp`), `.apimark-manifest-Docs`, `.APIMARK-MANIFEST`, upper-case hex
digits, a `.TMP` extension, 31 hex digits, a non-hex digit, `.apimark-manifest.notes.md`, `.apimark-manifest-notes.md`,
`api.md`, `.apimark-manifest-`, `.apimark-manifest.bak`, `.apimark-manifest-a.b`, `sub/.apimark-manifest`, and
`.apimark-manifest-docs.notes.tmp` are not.

**OutputManifest_GetPathState_ClassifiesExistingAndMissingPaths**: through a block-mode scope over the
output folder, a page gives `File`, the output folder `Directory`, and a missing page, a page in a missing
folder, and a path under the page `page.md/x.md` (a file used as a folder) give `Missing`.

**OutputManifest_GetPathState_PathThroughLinkedFolder_IsLink**: through a block-mode scope, a linked folder
(a junction on Windows, a symbolic link elsewhere) and a page reached through it both give `Link`, never the
folder or file behind them.

**OutputManifest_ClassifyRefusal_MapsFaults**: `NotFound` gives `Missing`, `LinkRefused` gives `Link`, and
`HardLinkRefused`, `MountCrossing`, `NetworkRefused`, `Changed`, `OutsideRoots`, `ShortName`,
`NotRegularFile`, and `Denied` give `Inaccessible`.

**OutputManifest_Update_InaccessiblePageList_DeletesNothingAndKeepsList**: an earlier list names `api.md`
and `Old.md`; a run that writes `api.md` and `New.md` while the probe cannot check the list keeps `Old.md`,
leaves the list byte for byte, and gives exactly one "could not read the ApiMark page list" warning and no
first-run warning. A later normal run deletes `Old.md` and lists `New.md` and `api.md`.

**OutputManifest_Update_RemoveStaleFalse_InaccessibleStalePage_IsCarriedWithRecordedContent**: a keep-mode
run that no longer writes `Old.md`, while the probe cannot check it, keeps the page, leaves its entry byte
for byte with the recorded content, and writes no line.

**OutputManifest_Update_InaccessibleStalePage_IsKeptAndStillListed**: a remove-mode run that no longer
writes `Ns/Old.md`, while the probe cannot check it, keeps the page, gives one "could not check stale page
'Ns/Old.md'" warning, and leaves the list byte for byte; the next run without the denial deletes the page
and the folder it emptied.

**OutputManifest_Update_CaseTwinFolderInaccessible_KeepsEntryListed**: an earlier run lists `Ns/old.md`;
this run writes `Ns/Old.md` while the probe cannot check the folder `Ns`. No file in `Ns` is deleted, the
list names both spellings, and one "could not check stale page 'Ns/old.md'" warning is given.

**OutputManifest_Update_NothingWrittenAndFolderInaccessible_WarnsAndChangesNothing**: an earlier list names
`api.md` and `Old.md`; a run that writes nothing while the probe cannot check the output folder keeps both
pages, leaves the list byte for byte, and gives one "could not check the output folder" warning.

**OutputManifest_Update_InaccessibleStalePageOfOtherList_IsCountedInNote**: list `b` names `Shared.md`;
list `a` wrote it and then stops writing it while the probe cannot check it. The page stays, list `a` no
longer names it, and the one `Note:` line counts `1` stale page.

**OutputManifest_FindPeerSharingFolder_DifferentFolders_ReturnsNull**: an existing sibling folder and a
folder that does not exist yet are not the output folder, and no peers give no match.

**OutputManifest_FindPeerSharingFolder_RelativeAndAbsoluteOfSameFolder_ReturnsPeer**: the output folder
written relative to the working directory, with a `.` segment and a trailing separator, is found as the peer
of the absolute output folder, and is returned as given.

**OutputManifest_FindPeerSharingFolder_FolderAndLinkToIt_ReturnsPeer**: a folder and a link to it (a junction
on Windows, a symbolic link elsewhere) are each other's peer, in both directions.

**OutputManifest_FindPeerSharingFolder_LinkAndTargetWithMissingTail_ReturnsPeer**: `alias/new/out` and
`api/new/out`, where `alias` links to `api` and `new` does not exist, are one folder.

**OutputManifest_FindPeerSharingFolder_TwoFoldersBelowOneLink_ReturnsNull**: two different folders below one
link are not one folder.

**OutputManifest_FindPeerSharingFolder_FoldersDifferingOnlyInCase_FollowsPlatformRule**: two spellings of a
missing folder that differ only in case, and an existing folder written in another case, are one folder on
Windows and macOS; the missing spellings are two folders elsewhere.

**OutputManifest_FindPeerSharingFolder_ShortName_ReturnsPeer**: on Windows, `LONGNA~1/real` and
`LongNameFolder/real` are one folder; skipped off Windows and where the volume makes no short names.

**OutputManifest_FindPeerSharingFolder_InvalidOrOverlongPeer_ReturnsNull**: a 300-character name, a name with
`|` (on Windows only, where it is invalid; elsewhere `|` is a legal name character and the case is skipped),
a name with a NUL character, and a blank path never match, as peer or as output folder.
