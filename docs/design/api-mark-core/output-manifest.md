## OutputManifest

![OutputManifest Structure](ApiMarkCoreView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

OutputManifest removes stale pages from an output folder. Without it, pages of removed or renamed API
items stay in the folder after every later run, mislead readers and AI agents, and get shipped when the
folder is packed (for example with `ApiMarkPackDocs`). Emptying the folder is not an option, because users
may keep their own files there.

So every run lists the files it wrote in a page list in the root of the output folder:
`.apimark-manifest`, or `.apimark-manifest-<key>` for an output with a key. Each entry also records the
content ApiMark wrote (the start of the SHA-256 of the page). The next run with the same list deletes only
the listed files that it did not write again and whose content is still what ApiMark wrote, then the
folders that this leaves empty (never the output folder itself) and the temporary files that killed writes
left behind once they are old. A file that ApiMark never listed or wrote is never deleted, and neither is
a listed page that was edited, replaced by a link, or a file the user created at a listed path after
ApiMark's page there was deleted: ownership holds by content, not only by name.

Every read, listing, check, write, and deletion in the output folder goes through the FileScope Shared
Package (see *FileScope*), in the block link mode, so nothing is ever read or deleted through a symbolic
link or junction inside the output folder, also when the link appears while the run checks a page.

Several outputs may share one folder, for example several `ApiMarkOutput` items of one project, or command
line runs with different `--manifest-key` values. Each keeps its own list, and a run never deletes a page
that another list in the folder names. The cleanup lives in the shared Core system, so it works the same
for every language, both output formats, a switch between the formats, the command line, and MSBuild.

### Data Model

OutputManifest is a `public static class` without state. Its public constants:

- `FileName` (`string`, `".apimark-manifest"`): the name of the page list of an output without a key,
  and the prefix of every keyed list name. The leading dot hides it on Linux and macOS; it is not a `.md`
  file, so it is never taken for a page.
- `MaxKeyLength` (`int`, `64`): the largest number of characters in a key.

Names in the root of the output folder:

- *Key*: 1 to 64 ASCII letters, digits, `-` and `_`, starting with a letter or digit (`IsValidKey`). A key
  holds no `.`, `/` or `\`, so a list name can never leave the folder, and it never starts with `-`, so a
  key on a command line is never taken for an option. Keys that differ only in case are the same key.
- *Page list*: `.apimark-manifest` without a key; `.apimark-manifest-` followed by the key in lower case
  with a key (`GetFileName`). Storing the key in lower case gives the same file on every file system,
  whether it ignores case or not.
- ApiMark writes no temporary file of its own. FileScope replaces a page or a list atomically through a
  temporary file next to it, named by FileScope's stable pattern `.fs-<12 hex>.tmp` (`Scope.IsTemporaryName`),
  which it removes on every failure except a killed process. In remove mode `Update` removes such leftovers
  once they are 10 minutes old (step 11).

The page list file has this format (version 2):

- UTF-8 without a byte-order mark, every line ending with `\n`.
- Two comment lines that explain the file:
  - `# ApiMark page list v2: files ApiMark wrote to this folder, each after the start of its SHA-256. Do not edit.`
  - `# A later run deletes listed files that it does not write again, if they are unchanged.`
- One entry per line: `<content> <path>`. `<content>` records the page as ApiMark wrote it: the first 8
  bytes of the SHA-256 of the file's bytes, as 16 lower-case hex digits. One space follows. `<path>` is the
  path of the file relative to the output folder, with `/` as the separator on every platform (for example
  `0123456789abcdef Ns/Type/Member.md`). A valid path never holds a space and never starts with `#` (the
  legal-segment rule replaces both), so the split at the first space is unambiguous and an entry is never
  taken for a comment.
- An entry without a recorded content is the path alone. ApiMark writes it only for a page it wrote but
  could not read back; it is also how a line of a list without contents (version 1) is read. Such an entry
  is never deleted (see step 8.2.5).
- Entries are distinct by path and sorted by path with the ordinal comparer, so the same pages always give
  the same bytes.
- When the list is read, blank lines and lines that start with `#` are ignored.

A valid entry satisfies these invariants (checked by `TryParseEntry` and `IsSafeEntry`):

- It is a path alone (no space), or exactly 16 lower-case hex digits, one space, and a path. Any other line
  with a space is invalid.
- Its path is not empty and contains no back slash.
- Every folder segment passes `FileNameRules.IsLegalSegment`. That rule rejects empty segments (so a
  rooted `/x.md` and a doubled `//`), `.`, `..`, drive letters (`C:`), and other illegal names.
- The file name ends in `.md` (ordinal), and both the file name and the name without `.md` pass
  `FileNameRules.IsLegalSegment`.
- `FsPath.TryResolveUnder` resolves it under the output folder (it refuses rooted, device, reserved,
  and escaping paths), a second check independent of the name rule.

`PathState` (internal enum) is what an existence probe found at a path: `Missing` (proven absent: the
entry or a folder on the way is not found), `File`, `Directory`, `Link` (the path is, or goes through, a
symbolic link or junction that the block scope refuses), `Other` (a device, pipe, or socket), or
`Inaccessible` (it cannot be determined, for example access denied or another FileScope refusal; it
counts as present).

### Key Methods

**OutputManifest.IsValidKey(string? key)**: returns `true` when `key` follows the key grammar above;
`false` for null and every other value. Used by `Context` to reject a bad `--manifest-key` value.

**OutputManifest.GetFileName(string? key)**: returns `FileName` for a null key, otherwise
`.apimark-manifest-` followed by the key in lower case. Throws `ArgumentException` (parameter `key`) for a
key that is not valid.

**OutputManifest.IsPageListFile(string fileName)**: returns `true` for exactly the page list names ApiMark
writes: `.apimark-manifest` or `.apimark-manifest-<key>` with a valid lower-case key, in exactly that case.
A user's file with a similar name or another case is not a page list, and a name with a folder separator is
never one. Used by `Validation` to leave every list out of its file comparison; the pack exclusion of the
MSBuild package uses the same grammar.

**OutputManifest.FindPeerSharingFolder(Scope workingDirectory, string outputDirectory, `IReadOnlyCollection<string>`
peerDirectories)**: returns the first peer folder, as given, that is the same folder as `outputDirectory`, or `null`.
Two outputs that use the same page list in one physical folder would each delete the other's pages, and the MSBuild task
cannot see through links on every host, so it passes each run the folders of the other outputs with the same list
(`--page-list-peer`) and `Context.Create` calls this method before it opens the log or anything is written. Each path
(trimmed; a blank one never matches) is resolved with FileScope's `Scope.TryGetRealPath` through `workingDirectory`, the
run's trusted scope (`Context.Scope`), so a relative path is resolved against the working directory captured when the
run started, as the output folder is: links and junctions are followed, 8.3 short names expanded, existing names given
in their on-disk case, and missing names kept as written below the nearest existing folder, so a folder about to be
created is compared where it will be; a trailing separator is removed. The real paths are compared with
`PathIdentity.Comparer` (ignoring case on Windows and macOS). A path whose real path cannot be determined (a refusal, an
`IOException`, `UnauthorizedAccessException`, or `ArgumentException`) never matches, so a failure never reports a
conflict that would hide the tool's own error for that path. Reads the file system, writes nothing; stateless and
thread-safe. Throws `ArgumentNullException` for a null argument; the scope is not disposed here.

**OutputManifest.Update(string outputDirectory, `IReadOnlyCollection<string>` writtenFiles, bool
removeStale, IContext context)**: the same as the overload below with no key (the plain list). It is kept
for callers that use one output per folder.

**OutputManifest.Update(string outputDirectory, string? key, `IReadOnlyCollection<string>` writtenFiles,
bool removeStale, IContext context, `Func<string, PathState, PathState>` probeFilter, `Action<string>?`
whileChecking = null)** (internal): the body
of the public overload below, which calls it with the identity filter and no hook. `probeFilter` (not null) receives
the full path as the user sees it (the output folder as given, resolved, joined with the entry) and the
state FileScope reported, and returns the state to use, at every existence probe of the run. It is a test
seam: a test passes a filter that answers `Inaccessible` for chosen paths, which simulates access denied on
every platform without access-control setups. `whileChecking`, when not null, is called with the full path
of each pending stale page after the list is published, inside FileScope's conditional deletion while the
page is held for its content check and before it is hashed (step 12); a test uses it to try to replace the
page at exactly that moment.

**OutputManifest.GetPathState(Scope scope, string path)** (internal): returns the `PathState` of a path
through a FileScope scope. `File.Exists` and `Directory.Exists` return `false` both for a missing path and
for one that cannot be accessed, so they would make a protected list or page look absent.
`Scope.TryGetInfo` answers with the kind of the entry (`EntryKind.File`, `Folder`, `Link`, or `Other`), or
refuses with a stable `PathFault`, which `ClassifyRefusal` maps; an operating-system error that the `Try`
form throws (`IOException`, `UnauthorizedAccessException`) or a `PathException` gives `Inaccessible`. In
the block scope a link at or on the way to the path is refused, so it gives `Link`; in a trusted scope it
is followed. An overload with an `out string? linkPath` also returns, for `Link`, the link FileScope names in
the refusal (`PathDecision.LinkPath`, in the caller's text; the path itself for an entry that is a link), or
`null` when FileScope cannot name it.

**OutputManifest.ClassifyRefusal(PathFault fault)** (internal): returns `Missing` only for a proven absence,
`PathFault.NotFound` (a missing entry, a missing folder on the way, or a file used as a folder on the way);
`Link` for `PathFault.LinkRefused`; every other fault gives `Inaccessible`, the fail-safe answer. Each
existence check of a run then decides what `Inaccessible` means, always in the safe direction: it counts as
present, so nothing is deleted through it, no stale page is forgotten, and an own list is never replaced.

**OutputManifest.Update(string outputDirectory, string? key, `IReadOnlyCollection<string>` writtenFiles,
bool removeStale, IContext context)**: records the pages of a run in this output's page list and deletes
this output's stale pages.

- *Parameters*:
  - `outputDirectory`: the output folder, absolute or relative; not null, empty, or white space.
  - `key`: the key of this output's page list, or null for the plain list; must be null or valid.
  - `writtenFiles`: the `/`-separated relative paths of the files written by this run (in production
    `FileMarkdownWriterFactory.WrittenFiles`); every one must be a valid entry.
  - `removeStale`: `true` deletes stale pages, the folders that leaves empty, and old temporary files;
    `false` (keep mode) deletes nothing.
  - `context`: receives the `Warning:` and `Note:` lines through `IContext.WriteLine`.
- *Preconditions*: one run at a time uses the output folder.
- *Algorithm*:
  1. Validate the arguments, including the key, and compute the list name with `GetFileName`. Resolve
     `root` once against the working directory with `Scope.Trusted().Resolve` (a `PathException`, which is
     an `ArgumentException`, for a path form that cannot be resolved). Reject a written path that is not a
     valid entry with `ArgumentException`, before anything is deleted or written.
  2. Probe `root` through the trusted scope, which follows links (the output folder is the user's
     choice), and pass the answer through the probe filter. When it cannot be checked, warn `Warning:
     could not check the output folder '<root>', so no stale pages were deleted and the page list was
     left unchanged.` and return: the folder may hold an earlier list, which keeps the ownership of its
     pages. When it is not a folder, return; when this run wrote pages (which cannot happen in the tool),
     first warn `Warning: could not record the pages in the output folder '<root>', so no stale pages
     were deleted: it is not a folder.`
  3. Open the output folder (`OutputFolder.TryOpen`): find its real path with `TryGetRealPath` (links,
     8.3 short names, and case resolved) and create one FileScope scope over it with `LinkMode.Block`,
     `AllowHardLinks`, and `AcceptReducedGuarantees` (see *FileScope* for the reasons), disposed at the end
     of the update. When either fails, warn `Warning: could not check the output folder '<root>', so no
     stale pages were deleted and the page list was left unchanged: <message>` and return. Every step
     below reads, lists, probes, writes, and deletes through this scope only.
  4. Read this output's earlier list (`TryReadPreviousEntries`), after probing its path:
     - No list file (proven missing): this is the first run of this output in the folder, or the first
       after an upgrade.
     - A list whose existence cannot be checked (the probe says `Inaccessible`, for example access denied
       on the folder): warn `Warning: could not read the ApiMark page list '<path>', so no stale pages
       were deleted and the list was left unchanged: its access could not be checked.`, and return, as
       for an unreadable list below. It is never taken for a first run, so no first-run warning is given.
     - A list that is a symbolic link or junction (`Link`): warn `Warning: could not read the ApiMark page
       list '<path>', so no stale pages were deleted and the list was left unchanged: it is a symbolic link
       or junction, which ApiMark never reads.`, and return. A link may lead outside the output folder.
     - A list that exists but cannot be read (a FileScope refusal or an `IOException` or
       `UnauthorizedAccessException`, for example a locked or protected file, or a folder at the list's
       path): warn `Warning: could not read the
       ApiMark page list '<path>', so no
       stale pages were deleted and the list was left unchanged: <message>`, and return. Nothing is
       deleted and the list is not rewritten, so it keeps the ownership of the earlier pages, and a later
       run that can read it still removes them. The pages of this run are not recorded by this run; they
       are never deleted unless a later list names them. A list that disappears between the probe and the
       read also ends here, which is safe.
     - Otherwise: the distinct valid entries, each path with its recorded content or none
       (`TryParseEntry`; the first entry of a path wins). Each invalid entry, including a line with a
       space that is not exactly `<16 lower-case hex digits> <path>`, gives the warning
       `Warning: ignored page list entry '<entry>' in '<path>': it is not a valid entry for a Markdown
       page inside the output folder.` and is neither deleted nor carried over.
  5. In remove mode only, read the other page lists (`TryReadOtherPageLists`): every file-system entry in
     `root` (not in subfolders) whose name is a page list name in any case, except this output's own list, compared
     ignoring case so that on a file system that ignores case the own list is never read as another one.
     The path of every non-comment line of every other list (the text after the first space, or the whole
     line when it has none) is collected, ignoring case, together with the name of the first list that
     names it. Protection is by path, whatever content the other list records. The lines are not
     validated: an invalid line never equals a valid own entry. An entry with a page list name that is not a
     file (a folder, a link, or an entry that cannot be checked) is a list that cannot be read, with the message
     `it is not a file or cannot be checked.`. When the folder cannot be listed or another list cannot be read, warn
     `Warning: could not read the ApiMark page list '<path>' of another output, so no stale pages were
     deleted: <message>` (or the matching folder message) and switch this run to keep mode: nothing is
     deleted, and this output's list still names its earlier pages that exist, so a later run can still
     remove them.
  6. First run (only when the own list is proven missing; a list that cannot be checked returned in step
     4): delete no page. When `removeStale` is `true`, count the `.md` files under `root` that
     neither this run wrote nor another list names (`WarnAboutUnlistedPages`; the walk lists each folder
     through the block scope, which reports a symbolic link or junction as `EntryKind.Link`, never entered,
     while other reparse points such as cloud-storage placeholder folders are listed as folders and searched;
     a folder that cannot be listed is skipped; case is ignored in the comparison). When the count is
     above zero, write one line: `Warning: '<root>' has no ApiMark page list from an earlier run; <N>
     Markdown file(s) that this run did not write were left in place. Delete any stale pages by hand
     once.`
  7. Keep mode, for every earlier entry that this run did not write (ordinal): carry it over, with the
     content it records (or none), when the probe says its path is a file, a link, or cannot be checked (a
     page that cannot be checked or sits behind a link may still be there, so it stays listed for a later
     run, without a warning).
     An entry whose path is proven missing, or is a folder (no page there), is dropped. No stale page is
     read in keep mode.
  8. Remove mode, for every earlier entry `e` that this run did not write (ordinal), decide without
     deleting anything yet:
     1. *Other lists*: when another list names `e` (ignoring case), do not delete it and do not carry it
        over; when the probe says its path is a file, a link, or cannot be checked (it may still be there), count
        it and remember the other list's name. This hands the page over
        to the other output, which deletes it once it stops writing it. Carrying it over instead would let
        two lists protect a page that neither output writes any more from each other for good.
     2. Otherwise `ClassifyStalePage` returns `Drop`, `Carry` or `Delete` (`StalePageAction`):
        1. *Case guard*: when a written path `w` equals `e` ignoring case, `e` may be deleted only when both
           `e` and `w` are found with exactly their own spelling in the folder listings
           (`ExistsWithExactCase`). That happens only on a file system that tells case apart. When either
           spelling is proven missing, `e` and `w` are the same file: keep it, and do not carry `e` over
           (`Drop`). When neither is missing but either cannot be checked, warn `Warning: could not check
           stale page '<e>', so it was not deleted; it stays listed for a later run.` and carry `e` over
           (`Carry`). `ExistsWithExactCase` returns a `PathState`: it probes each folder on the way and
           lists it with `Scope.TryList`, which reports names as stored; a folder that cannot be listed is
           reported rather than skipped, because an empty listing would wrongly prove absence. A folder
           that is not found gives `Missing`, a link on the way gives `Link` (handled by the link guard
           below), and one that cannot be checked or listed gives `Inaccessible`.
        2. Probe the file. When it cannot be checked, warn `Warning: could not check stale page '<e>', so
           it was not deleted; it stays listed for a later run.` and carry `e` over with its recorded
           content (`Carry`), so a later run retries.
        3. *Link guard*: when the probe says the file, or a path through a folder on the way, is a link, do
           not delete. The block scope names the link it refused (`PathDecision.LinkPath`, an entry relative
           to the output folder, because entries are given to the scope relative to its base folder). When
           it is `e` itself, ApiMark (which never writes a link) did not write it: warn `Warning: did not
           delete stale page '<e>': it is now a symbolic link or junction, which ApiMark never writes, so
           ApiMark no longer lists it.`, keep it, and drop `e` (`Drop`). Otherwise a folder on the way is a
           link: warn `Warning: did not delete stale page '<e>': it is inside the linked folder '<link>' (a
           symbolic link or junction), so it stays listed for a later run.` and carry `e` over (`Carry`);
           when FileScope cannot name the link (`null`), the page is treated the same way, with `a linked
           folder` in place of the name, the safe direction. Other reparse points, such as cloud-storage
           placeholder folders, are not links, so their stale pages are still deleted. The block scope
           decides on the handles it opened from the held output folder, so a link that appears on the way
           after this check is still refused when the page is deleted (step 12).
        4. When the file is proven missing, or is a folder or another kind of entry (no page there; it is
           the user's), drop the entry (`Drop`).
        5. *No recorded content*: when `e` records no content (a version 1 line, or a page ApiMark could
           not read back when it wrote it), the file may not be ApiMark's. Warn `Warning: did not delete
           stale page '<e>': its page list entry has no record of the content ApiMark wrote, so it may not
           be ApiMark's.`, keep the file, and drop `e` (`Drop`), so the warning is shown once and the list
           converges to entries with contents.
        6. Otherwise the page is pending deletion (`Delete`). Its content is not read here: the deletion
           checks it on the file it deletes (step 12).
  9. When one or more stale pages were kept for other lists, write one line: `Note: kept <n> stale page(s)
     in '<root>' that another ApiMark page list also names (<list names>); if no output uses such a list
     any more, delete it and those pages by hand.` It names a list left behind by a renamed or removed
     output exactly when that list starts to keep stale pages; it is true whether or not the list below is
     written, because handed-over pages are never deleted.
  10. *Publish first*: record the content of every page this run wrote, read back through the trusted
      scope, which follows links as the page writer did (`HashWrittenPage`); a page that cannot be read
      (a refusal, `IOException`, or `UnauthorizedAccessException`) gets an entry without a recorded
      content and the warning `Warning: could not read page '<path>' to record its content, so a later run
      will not delete it: <message>`. Then write this output's new list with the written paths and their
      contents, the carried entries and the pending entries (both with the contents recorded when ApiMark
      wrote the pages, never read again), before any page is deleted (`BuildManifestText` and
      `OutputFolder.WriteText`, which is FileScope's atomic `TryWrite`). When it fails, warn
      `Warning: could not write the ApiMark page list '<path>', so no stale pages were deleted; the list on
      disk is either the earlier or the new one, and both still name the stale pages for a later run:
      <message>` and return: no page is deleted, and FileScope has already removed its temporary file. A
      refusal before the rename leaves the earlier list unchanged; a `PathFault.Changed` refusal from
      FileScope's check after the rename can come when the new list is already in place. Either list names
      every pending page, so a later run still finds them.
  11. *Temporary files* (remove mode only; keep mode returns after step 10): call
      `OutputFolder.DeleteStaleTemporaries`, FileScope's `TryDeleteStaleTemporaries` with a minimum age of 10
      minutes, on `root` and on each folder of a page written by this run or pending deletion. It removes
      only regular files directly in that folder whose name matches FileScope's stable temporary-name
      pattern exactly (`Scope.IsTemporaryName`), never follows a link, and skips a file that a running write
      still holds (Windows). The age keeps the temporary file of a write still running in another process
      safe. Every refusal and error is ignored: a leftover is never a page and a later run tries again.
      Running before step 12 lets a folder that held only a stale page and such a leftover be removed with
      the page.
  12. *Delete*: for every pending entry, `TryDeleteStalePage` deletes the file with
      `OutputFolder.DeleteIfContentMatches`, FileScope's `TryDeleteIf`. Its predicate first calls the
      `whileChecking` hook of the internal overload (none in production), then hashes the read-only stream
      FileScope gives it and compares the hash with the content recorded for `e`; FileScope deletes that same
      opened file only when the predicate accepts it (one name, relative to its verified folder, never
      through a link). On Windows the file is held from the open to the deletion, so nobody can write,
      rename, or delete it in between; on Linux and macOS a file changed during the check, or a name that no
      longer holds the checked file, is refused with `PathFault.Changed`.
      - Deleted, or not found: the page is gone; `e` is added to the deleted and the dropped entries.
      - Declined (the content differs): the file is the user's, an edited page or a file created at the path
        after ApiMark's page there was deleted. Warn `Warning: did not delete stale page '<e>': it changed
        since ApiMark wrote it, so ApiMark no longer lists it.`, keep the file, and add `e` to the dropped
        entries.
      - `PathFault.Changed`, or `PathFault.LinkRefused` (a link swapped in at or on the way to the page
        since step 8): the file is not the one that was checked and may be the user's. Warn `Warning: did
        not delete stale page '<e>': it was replaced or changed while ApiMark checked it, so it stays listed
        for a later run.` and keep `e` listed with its recorded content, so the next run checks it again.
      - Any other refusal, or an `IOException`, `UnauthorizedAccessException`, or `PathException` (a
        read-only, locked, or unreadable page): warn `Warning: could not check or delete stale page '<e>',
        so it stays listed for a later run: <message>` and keep `e` listed. Read-only attributes are not
        cleared.
  13. *Emptied folders*: `DeleteEmptiedFolders` takes the folder of every deleted entry (never `root`) and
      calls `OutputFolder.DeleteEmptyFolder`, FileScope's `TryDeleteEmptyFolder`, deepest folders first; a
      folder that was removed adds its parent, unless that is `root`. FileScope removes a folder only when it
      is a real folder, not a link, with no entries at that moment, relative to its verified parent, so a
      folder that still holds a page or a user's file, or a link swapped in, is never removed. `NotEmpty`,
      `LinkRefused`, and `NotFound` keep the folder without a message and end the walk up from it; any
      other refusal or error keeps it with `Warning: could not delete the folder '<folder>' that the
      deletion of stale pages left empty: <message>`. Only folders a deleted page was in are tried, so a
      folder the user left empty on purpose is never touched.
  14. *Publish again*: when at least one entry was dropped in step 12, write the list once more: the list
      published in step 10 minus exactly the dropped entries. Every other entry stays listed with its
      recorded content: the written pages, the carried pages, and every pending page that was kept for a
      later run (it was replaced or changed while it was checked, or it cannot be checked or deleted). This
      is best effort and silent: the list from step 10 is already consistent. It names each dropped page
      with the content ApiMark wrote, so the next run drops the entry when the file is gone (step 8.2.2),
      and keeps a file at that path whose content differs (step 12).
- *Postconditions*: this output's list names every file written by this run, with its content, and every earlier page
  that is still there and was kept, with the content recorded when ApiMark wrote it; in remove mode no other earlier,
  unchanged page of this output is left, except pages that another list names, and no folder that a deleted page left
  empty. No page that another list names, no page whose content changed since ApiMark wrote it, and no file whose
  content was not checked was deleted. When the earlier list or, with nothing written, the output folder could not be
  read or checked, nothing was deleted and the list is unchanged. When the new list could not be written, nothing was
  deleted; the list on disk is the earlier one, or the new one if the refusal came after it replaced the earlier one,
  and either way it still names the stale pages for a later run. When the run stops at any moment after step 10, the
  list names every page this run wrote and every earlier page still on disk, so the next run deletes those that it does
  not write again and that are unchanged.

**BuildManifestText(IEnumerable<KeyValuePair<string, string?>> entries)** (private): builds the text of a
list, the header lines and one `<content> <path>` line per distinct path (the path alone when no content
is recorded), sorted by path, each ended by `\n`. `OutputFolder.WriteText` encodes it as UTF-8 without a
byte-order mark and writes the bytes with FileScope's stream form `TryWrite`: a temporary file next to the
list is closed and then replaces it in one step, so a reader, including another output's run, never sees a
partial list. The scope keeps FileScope's durable default, because the list decides what a later run
deletes. `TryWriteAllText` is not used because FileScope (0.1.0 and 0.2.0) confirms its destination by name while
the temporary file is still open, which WSL2 DrvFs cannot answer, so every page list write there was
refused (demaconsulting/FileScope#42, see *FileScope*). A symbolic link or junction
at the list's name never gets this far: step 4 finds it, warns, and returns, so the list is never read or
written through a link and the link is left in place. When the write fails, FileScope removes its temporary file and
`Update` warns (steps 10 and 14). When the process is killed during the write, FileScope's temporary file
(`.fs-<12 hex>.tmp`) is left behind; a later run removes it once it is old (step 11), and the MSBuild
package never packs it. The
Hidden attribute is not set on Windows, because replacing a hidden file can fail.

**OutputFolder** (private nested class): the output folder as the page list machinery sees it. It owns the
block-mode scope over the real path of the output folder and the probe filter, and gives each step one
operation: `GetState` (a probe through `GetPathState`, with the filter applied to the path as the user sees
it; an overload also returns the link FileScope names), `List`, `ReadText`, `DeleteIfContentMatches`
(`TryDeleteIf` with the hash comparison as its predicate), `DeleteEmptyFolder` (`TryDeleteEmptyFolder`),
`DeleteStaleTemporaries` (`TryDeleteStaleTemporaries`), and `WriteText`. Entries are `/`-separated paths
relative to the output folder (the empty string is the folder itself); they are given to the scope as they
are, relative to its base folder, the real output folder (the folder itself as its real path), so FileScope
names a refused link as an entry, and they are resolved with `FsPath.ResolveUnder` under the given path for
messages. Each operation turns a refusal, an `IOException`, an `UnauthorizedAccessException`, or a
`PathException` into a reason string or an outcome, so a fault never escapes as an exception. It is disposed
at the end of `Update`, which closes the held folder handle.

### Error Handling

- Invalid arguments, including an invalid key, throw `ArgumentException` or `ArgumentNullException`
  before any file is touched.
- Problems with the lists, single entries, or pages never fail the run. They are `Warning:` lines on the
  normal output channel (`IContext.WriteLine`), in the same style as the tool's other warnings:
  - an unreadable own list, or one whose existence cannot be checked;
  - an output folder that cannot be checked when nothing was written;
  - an own list that cannot be written (nothing is deleted; the earlier or the new list is on disk, and
    both still name the stale pages);
  - an unreadable other list, or a folder whose lists cannot be listed;
  - an invalid entry;
  - a page in a linked folder (named when FileScope can);
  - a stale page without a recorded content, one that changed since ApiMark wrote it, one whose
    existence cannot be checked, or one that was replaced or changed while its content was checked;
  - a written page that cannot be read to record its content;
  - a page that cannot be checked or deleted;
  - an emptied folder that cannot be deleted for another reason than entries, a link, or absence;
  - unlisted Markdown files on the first run.
- A list that cannot be written is a warning, not an error: the pages, which are what the user asked for,
  are complete, and whichever list is on disk, the earlier or the new one, still owns the earlier pages, so
  nothing is lost. The warning is
  repeated on every run until the list can be written.
- A second write of the list (step 14) that fails is silent: the first write already left a consistent
  list. It then still names the deleted pages, with the content ApiMark wrote, until the next run; if a
  file with such a name is created by hand in the meantime, its content differs, so the next run keeps it
  with a warning and drops the entry (step 12).
- Stale pages kept because another list names them give one `Note:` line, not a warning: keeping them is
  the intended behavior.
- In MSBuild these lines are normal messages, not MSBuild warnings, so projects that treat warnings as
  errors do not fail after an upgrade.
- Folder listing errors are handled locally by keeping the page, which is always the safe outcome. An
  emptied folder that still has entries, is a link, or is gone is kept silently; one that cannot be removed
  for another reason is kept with a warning. A temporary file that cannot be removed is kept silently.
- A deletion of a stale page or an emptied folder that FileScope performed with reduced guarantees
  (`PathDecision.ReducedGuarantees`, on a network, overlay, or unknown file system) is reported once per
  run, after the deletions, as `Note: the file system of the output folder '<root>' could not confirm file
  identity for deletions, so ApiMark checked the stale pages and emptied folders it deleted by name.`
  (`OutputFolder.DeletedWithReducedGuarantees`). It is a note, not a warning: reduced guarantees are
  accepted on purpose, so cleanup still works in containers and on network shares, and a warning on every
  container build would fail projects that treat warnings as errors. Other operations with reduced
  guarantees (probes, reads, the page list write, the temporary-file cleanup) are not reported. The
  internal `Update` overload takes a `reducedFilter` test seam that marks deletions as reduced, because
  FileScope reports reduced guarantees only on such file systems.

### Safety

- Only `.md` entries are ever deleted as pages, because ApiMark only writes `.md` pages. The lists, user
  files of any other type, and files outside the output folder can never be named by a valid entry. The
  only other files ever deleted are FileScope's own temporary files of killed writes (exact stable name,
  regular file, at least 10 minutes old, in remove mode), and the only folders are folders a deleted page
  left empty, never the output folder itself.
- The key grammar keeps every list name in the root of the output folder: no separator, no `.`, no `..`.
- Two independent checks keep every entry inside the output folder: the legal-segment rule and
  `FsPath.TryResolveUnder`.
- Ownership holds by content: a stale page is deleted only when its current bytes still match the content recorded when
  ApiMark wrote it, checked on the very file that FileScope then deletes (`TryDeleteIf`), so a file put at the name
  during the check is never deleted unchecked. A page the user edited, a file the user created at a listed path, and an
  entry without a recorded content are kept with a warning. The recorded content is 64 bits of SHA-256, so an accidental
  match is negligible; it is not a security boundary, because anyone who can write the output folder can delete its
  files anyway.
- A run deletes only pages its own earlier list names, and never a page that another list in the folder
  names, so outputs that share a folder never delete each other's pages. Other lists are only read, never
  written or deleted. When another list cannot be read, nothing is deleted.
- Nothing is read or deleted through a symbolic link or junction inside the output folder, because a link
  may point outside the output folder. Every path is walked by the block scope one name at a time from the
  held output folder and decided on the opened handles, so on local file systems a link that appears
  between a check and the read or deletion is refused too (closing the window that name-based checks
  left open); on network, overlay, and unknown file systems FileScope falls back to name-based checks, so
  there a file swapped in between the content check and the deletion could be deleted, and a folder that
  gains an entry or is swapped for a link between the check and its removal could be removed (a residual
  risk, reported by one `Note:` line per run when such a deletion happened; see *Error Handling*). The
  output folder itself is not checked: the user chose it, and a linked output folder is used as it is
  (the scope is created over its real path). A listed page that is itself a link is never deleted; it is
  kept and dropped from the list. A page with a second hard link is deleted as one name; the other name
  keeps its content.
- An earlier list that cannot be read is never replaced, so a passing lock or permission problem never
  loses the ownership of a page.
- Only a proven absence (`PathFault.NotFound`) counts as missing; a path that cannot be checked counts as
  present, so it is never forgotten or replaced. Every existence check uses `GetPathState`, never
  `File.Exists` or `Directory.Exists`, which answer `false` for a path that cannot be accessed: an own
  list that cannot be checked is left unchanged, a stale page that cannot be checked stays listed, and
  nothing is deleted through a folder that cannot be checked.
- An emptied folder is removed only by FileScope's `TryDeleteEmptyFolder`, decided on the folder itself
  relative to its verified parent, so a link swapped in on the way, or a folder that just gained a file,
  is never removed.
- The new list is in place before any page is deleted, and it still names the pages about to be deleted.
  A list that cannot be written deletes nothing, and a run that stops at any moment leaves a list that
  owns every page still on disk.
- Case sensitivity is read from the folder listings, not guessed from the operating system (see
  *PathHelpers*), so a case-only rename never deletes the page just written.
- A run that never wrote a list deletes no page.
- A list left behind by a renamed or removed output keeps protecting the pages it names. OutputManifest
  never deletes such a list by itself, because another project may share the folder; the `Note:` line
  names it once it keeps a stale page, and the user deletes it.

### Dependencies

- **FileScope** (Shared Package, see *FileScope*): the trusted and block-mode scopes, `TryGetInfo`,
  `TryList`, `TryReadAllText`, `TryOpenRead`, `TryWrite`, `TryDeleteIf`, `TryDeleteEmptyFolder`,
  `TryDeleteStaleTemporaries`, `PathDecision.LinkPath`, `TryGetRealPath`, and
  `FsPath.TryResolveUnder`/`ResolveUnder` for every file-system operation and containment check.
- **FileNameRules** (part of the *SymbolNameRegistry* unit): `IsLegalSegment` validates every segment
  of an entry.
- **PathHelpers**: only its documented case rules (`Comparer`) explain why the folder listings, not the
  operating system, decide case.
- **IContext**: receives the warning and note lines.

### Callers

- **Program**: after the emitter has written all pages, `RunToolLogic` calls `Update` with
  `Context.ManifestKey`, `FileMarkdownWriterFactory.WrittenFiles`, and `removeStale` set unless
  `--keep-stale-pages` was given; a list that cannot be written is a warning from `Update` itself, so the
  exit code does not change. When the emitter fails, it calls `Update` with the same key and
  `removeStale: false` (best effort: any other exception from that call becomes a warning) and then
  reports the original error.
- **Context**: does not call `Update`, but uses `IsValidKey` and `MaxKeyLength` to check `--manifest-key`. In
  `Create`, before it opens the `--log` file, it calls `FindPeerSharingFolder` with the run's scope
  (`Context.Scope`), `--output`, and the `--page-list-peer` folders, and throws an `ArgumentException` when it
  returns a peer.
- **Validation**: does not call `Update`, but uses `IsPageListFile` to leave every page list out when it
  compares the pages of a self-test run.

### Constraints

- One run at a time may use an output folder. Two runs at the same time (for example two projects, or
  parallel builds of several configurations, that share a folder) are not supported; the atomic write
  only keeps each list whole. Runs that share a folder run one after the other with different keys.
- Outputs that share a folder and write a page with the same path, such as `api.md`, overwrite each other's
  version of it; the last run wins. Both lists name the page, so it is never deleted while either output
  still writes it. When their versions differ, a later run of one output may find the shared page changed
  since it wrote it; once that output stops writing the page, it then keeps it with a warning instead of
  deleting it (the safe direction).
- A file the user re-creates at a listed path with exactly the bytes ApiMark wrote there is ApiMark's
  content, so a later run that no longer writes the page deletes it.
- Pages are read back once after every run to record their content; pages are small, so the cost is low.
  One block-mode scope is created per update, and each probe walks the path from the held folder, which
  costs a few system calls per name.
- The content record covers the exact bytes, line endings included. A page whose line endings were changed
  since it was written (for example by git `core.autocrlf` in a clone that commits the output folder) no
  longer matches, so a run that stops writing it keeps it with a warning instead of deleting it (the safe
  direction). A page replaced or changed while its content is checked is kept and checked again by the next
  run (on Linux and macOS FileScope documents one instant before the removal that it cannot close, see
  *FileScope*; the one-run-per-folder rule above excludes it). A tool that only touches a stale page's
  timestamp while it is checked on Linux or macOS makes ApiMark keep the page one more run (the safe
  direction).
- Cross-list matching ignores case, so on a file system that tells case apart, a stale page that differs only in
  case from a page another list names (for example `Foo.md` against `foo.md`) is kept and handed over instead of
  deleted; the error is always toward keeping a page, never deleting one wrongly.
- Not thread-safe for the same output folder; safe for different folders.
