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
the listed files that it did not write again and whose content is still what ApiMark wrote, plus the
folders that this leaves empty, and old temporary copies of any page list that an interrupted run left
behind. A file that ApiMark never listed or wrote is never deleted, and neither is a listed page that was
edited, or a file the user created at a listed path after ApiMark's page there was deleted: ownership holds
by content, not only by name.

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
- *Temporary page list*: the page list name, then `.`, 32 lower-case hex digits, and `.tmp`, for example
  `.apimark-manifest-docs.0123456789abcdef0123456789abcdef.tmp`. A key holds no `.`, so a temporary name
  can never be a page list name, and the unique part is always after the last `.` before `.tmp`.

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
  is never deleted (see step 8.2.4).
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
- `PathHelpers.SafePathCombine` combines it with the output folder without an escape error.

### Key Methods

**OutputManifest.IsValidKey(string? key)**: returns `true` when `key` follows the key grammar above;
`false` for null and every other value. Used by `Context` to reject a bad `--manifest-key` value.

**OutputManifest.GetFileName(string? key)**: returns `FileName` for a null key, otherwise
`.apimark-manifest-` followed by the key in lower case. Throws `ArgumentException` (parameter `key`) for a
key that is not valid.

**OutputManifest.IsPageListFile(string fileName)**: returns `true` for exactly the page list and temporary
page list names ApiMark writes: `.apimark-manifest` or `.apimark-manifest-<key>` with a valid lower-case key,
optionally followed by `.<32 lower-case hex digits>.tmp`, all in exactly that case. A user's file with a
similar name, another case, or upper-case hex digits is not a page list, and a name with a folder separator
is never one. Used by `Validation` to leave every list out of its file comparison; the pack exclusion of the
MSBuild package uses the same grammar. Leftover temporary lists are deleted only when their name has this
exact form, so a file with upper-case hex digits, which ApiMark never writes, is kept.

**OutputManifest.Update(string outputDirectory, IReadOnlyCollection<string> writtenFiles, bool
removeStale, IContext context)**: the same as the overload below with no key (the plain list). It is kept
for callers that use one output per folder.

**OutputManifest.Update(string outputDirectory, string? key, IReadOnlyCollection<string> writtenFiles,
bool removeStale, IContext context, Func<string, PathState> probe)** (internal): the body of the public
overload below, which calls it with `GetPathState`. `probe` (not null) decides what is at a full path at
every existence check of the run. It is a test seam: a test passes a probe that answers `Inaccessible` for
chosen paths, which simulates access denied on every platform without access-control setups. Production
code always passes `GetPathState`.

**OutputManifest.GetPathState(string path)** (internal): returns a `PathState` (`Missing`, `File`,
`Directory` or `Inaccessible`) for a full path. `File.Exists` and `Directory.Exists` return `false` both
for a missing path and for one that cannot be accessed, so they would make a protected list or page look
absent. `GetPathState` reads the attributes with `File.GetAttributes` instead: a folder gives `Directory`,
anything else `File`. When that throws `IOException` (including `FileNotFoundException`,
`DirectoryNotFoundException` and `PathTooLongException`), `UnauthorizedAccessException`,
`SecurityException`, `ArgumentException` or `NotSupportedException`, the exception is mapped by
`ClassifyProbeFailure`.

**OutputManifest.ClassifyProbeFailure(Exception ex)** (internal): returns `Missing` only for a proven
absence, `FileNotFoundException` or `DirectoryNotFoundException` (a missing file, a missing folder on the
way, or a file used as a folder on the way); every other exception gives `Inaccessible`, the fail-safe
answer. Each existence check of a run then decides what `Inaccessible` means, always in the safe
direction: it counts as present, so nothing is deleted through it, no stale page is forgotten, and an own
list is never replaced.

**OutputManifest.Update(string outputDirectory, string? key, IReadOnlyCollection<string> writtenFiles,
bool removeStale, IContext context)**: records the pages of a run in this output's page list and deletes
this output's stale pages.

- *Parameters*:
  - `outputDirectory`: the output folder, absolute or relative; not null, empty, or white space.
  - `key`: the key of this output's page list, or null for the plain list; must be null or valid.
  - `writtenFiles`: the `/`-separated relative paths of the files written by this run (in production
    `FileMarkdownWriterFactory.WrittenFiles`); every one must be a valid entry.
  - `removeStale`: `true` deletes stale pages; `false` (keep mode) deletes no page.
  - `context`: receives the `Warning:` and `Note:` lines through `IContext.WriteLine`.
- *Preconditions*: one run at a time uses the output folder.
- *Algorithm*:
  1. Validate the arguments, including the key, and compute the list name with `GetFileName`. Resolve
     `root` with `Path.GetFullPath`. Reject a written path that is not a valid entry with
     `ArgumentException`, before anything is deleted or written.
  2. If nothing was written, check `root` with the probe: when it is missing or a file, return: there is
     nothing to record. When it cannot be checked, warn `Warning: could not check the output folder
     '<root>', so no stale pages were deleted and the page list was left unchanged.` and return: the
     folder may hold an earlier list, which keeps the ownership of its pages.
  3. Delete leftover temporary lists (`DeleteLeftoverTemporaryFiles`, only when the probe says `root` is
     a folder): files in `root` itself (not in
     subfolders) whose name is exactly a temporary page list name that `WriteManifest` uses (exact-case
     `.apimark-manifest` prefix, a lower-case key if any), of any output that shares the folder, and whose
     last write time is more than `LeftoverTemporaryFileAge` (ten minutes) ago. A run that stopped between
     writing and replacing a list leaves such a file; sweeping every output's leftovers also clears those
     of an output that was removed or renamed. A younger file may be the in-flight temporary list of
     another run that uses the folder at the same moment, between its write and its move, so it is kept
     and a later run removes it; ten minutes is far longer than that moment and leaves a wide margin for
     clock differences with a network share. This is best effort: each candidate is probed on its own and
     deleted only when it is a file; a candidate that cannot be checked, or whose age cannot be read, is
     skipped without stopping the sweep, a file that cannot be deleted is left for a later run, and no
     error is reported.
  4. Read this output's earlier list (`TryReadPreviousEntries`), after probing its path:
     - No list file (proven missing): this is the first run of this output in the folder, or the first
       after an upgrade.
     - A list whose existence cannot be checked (the probe says `Inaccessible`, for example access denied
       on the folder): warn `Warning: could not read the ApiMark page list '<path>', so no stale pages
       were deleted and the list was left unchanged: its access could not be checked.`, and return, as
       for an unreadable list below. It is never taken for a first run, so no first-run warning is given.
     - A list that exists but cannot be read (`IOException` or `UnauthorizedAccessException`, for example
       a locked or protected file, or a folder at the list's path): warn `Warning: could not read the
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
     file (a folder, or an entry that cannot be checked) is a list that cannot be read, with the message
     `it is not a file or cannot be checked.`. When the folder cannot be listed or another list cannot be read, warn
     `Warning: could not read the ApiMark page list '<path>' of another output, so no stale pages were
     deleted: <message>` (or the matching folder message) and switch this run to keep mode: nothing is
     deleted, and this output's list still names its earlier pages that exist, so a later run can still
     remove them.
  6. First run (only when the own list is proven missing; a list that cannot be checked returned in step
     4): delete no page. When `removeStale` is `true`, count the `.md` files under `root` that
     neither this run wrote nor another list names (`WarnAboutUnlistedPages`; the walk skips the same
     linked folders as `IsLink`, so it never follows a link, while other reparse points such as
     cloud-storage placeholder folders are searched; case is ignored in the comparison). When the count is
     above zero, write one line: `Warning: '<root>' has no ApiMark page list from an earlier run; <N>
     Markdown file(s) that this run did not write were left in place. Delete any stale pages by hand
     once.`
  7. Keep mode, for every earlier entry that this run did not write (ordinal): carry it over, with the
     content it records (or none), when the probe says its path is a file or cannot be checked (a page
     that cannot be checked may still be there, so it stays listed for a later run, without a warning).
     An entry whose path is proven missing, or is a folder (no page there), is dropped. No stale page is
     read in keep mode.
  8. Remove mode, for every earlier entry `e` that this run did not write (ordinal), decide without
     deleting anything yet:
     1. *Other lists*: when another list names `e` (ignoring case), do not delete it and do not carry it
        over; when the probe says its path is a file or cannot be checked (it may still be there), count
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
           lists it with `IgnoreInaccessible = false`, because an inaccessible folder would otherwise give
           an empty listing, which would wrongly prove absence; a folder that is not found gives `Missing`,
           one that cannot be checked or listed gives `Inaccessible`.
        2. Probe the file. When it is proven missing, or is a folder (no page there; the folder is the
           user's), drop the entry (`Drop`). When it cannot be checked, warn `Warning: could not check
           stale page '<e>', so it was not deleted; it stays listed for a later run.` and carry `e` over
           with its recorded content (`Carry`), so a later run retries.
        3. *Link guard*: when a folder between `root` (exclusive) and the file is a symbolic link or
           junction (`IsLink`: `DirectoryInfo.LinkTarget` is not null), or cannot be checked by the probe,
           do not delete. Warn
           `Warning: did not delete stale page '<e>': it is inside a linked folder or one that cannot be checked.`
           and carry `e` over
           (`Carry`). Other reparse points, such as cloud-storage placeholder folders, are not links, so
           their stale pages are still deleted. A folder whose link state cannot be read counts as a link.
           This check comes before the page is read, so nothing is read through a link.
        4. *No recorded content*: when `e` records no content (a version 1 line, or a page ApiMark could
           not read back when it wrote it), the file may not be ApiMark's. Warn `Warning: did not delete
           stale page '<e>': its page list entry has no record of the content ApiMark wrote, so it may not
           be ApiMark's.`, keep the file, and drop `e` (`Drop`), so the warning is shown once and the list
           converges to entries with contents.
        5. *Read*: compute the content of the file (`ComputeContentHash`). When that throws `IOException`
           or `UnauthorizedAccessException` (a locked or protected page), warn `Warning: could not read
           stale page '<e>' to check it, so it was not deleted: <message>` and carry `e` over with its
           recorded content (`Carry`), so a later run retries.
        6. *Changed*: when the content differs from the recorded one, the file is the user's: an edited
           page, or a file created at the path after ApiMark's page there was deleted. Warn `Warning: did
           not delete stale page '<e>': it changed since ApiMark wrote it, so ApiMark no longer lists it.`,
           keep the file, and drop `e` (`Drop`).
        7. Otherwise the page is unchanged and pending deletion (`Delete`).
  9. When one or more stale pages were kept for other lists, write one line: `Note: kept <n> stale page(s)
     in '<root>' that another ApiMark page list also names (<list names>); if no output uses such a list
     any more, delete it and those pages by hand.` It names a list left behind by a renamed or removed
     output exactly when that list starts to keep stale pages; it is true whether or not the list below is
     written, because handed-over pages are never deleted.
  10. *Publish first*: record the content of every page this run wrote, read back from disk
      (`HashWrittenPage`); a page that cannot be read (`IOException` or `UnauthorizedAccessException`)
      gets an entry without a recorded content and the warning `Warning: could not read page '<path>' to
      record its content, so a later run will not delete it: <message>`. Then write this output's new
      list with the written paths and their contents, the carried entries and the pending entries (both
      with the contents recorded when ApiMark wrote the pages, never read again), before any page is
      deleted (`WriteManifest`). When it throws `IOException` or
      `UnauthorizedAccessException`, warn `Warning: could not write the ApiMark page list '<path>', so no
      stale pages were deleted and the list was left as it was: <message>` and return: no page is deleted,
      the earlier list is unchanged (the atomic replace either happened or not), and `WriteManifest` has
      already removed its temporary file.
  11. *Delete*: for every pending entry, `TryDeleteStalePage` deletes the file. On `IOException` or
      `UnauthorizedAccessException` (a read-only or locked file), warn `Warning: could not delete stale
      page '<e>': <message>` and carry `e` over, so a later run retries. Read-only attributes are not
      cleared. After a delete, remove the folders of the page from the innermost outward while each is
      empty, is a plain folder by the probe, and is not a link (`RemoveEmptyFolders`). Stop at the first
      folder that is not empty, cannot be checked, is a link, or cannot be removed. The output folder
      itself is never removed.
  12. *Publish again*: when at least one page was deleted, write the list once more with the written paths
      and the carried entries, so the deleted pages are no longer named. This is best effort and silent:
      the list from step 10 is already consistent. It names each deleted page with the content ApiMark
      wrote, so the next run drops the entry when the file is gone (step 8.2.2), and keeps a file the
      user created at that path in the meantime, because its content differs (step 8.2.6).
- *Postconditions*: this output's list names every file written by this run, with its content, and every
  earlier page that is still there and was kept, with the content recorded when ApiMark wrote it; in
  remove mode no other earlier, unchanged page of this output is left, except pages that another list
  names. No page that another list names, and no page whose content changed since ApiMark wrote it, was
  deleted. When the earlier list or, with nothing written, the output folder could not be read or
  checked, or the new list could not be written, the list is unchanged and nothing was deleted. When the run
  stops at any moment after step 10, the list names every page this run wrote and every earlier page still
  on disk, so the next run deletes those that it does not write again and that are unchanged.

**WriteManifest(string root, string manifestName, IEnumerable<KeyValuePair<string, string?>> entries)**
(private): writes a list atomically, one `<content> <path>` line per distinct path (the path alone when no
content is recorded), sorted by path. The text goes to the temporary page list name
(`<list name>.<guid>.tmp`) in the same folder
first, which then replaces the list with `File.Move(..., overwrite: true)`. A reader, including another
output's run, never sees a partial list. When the write or the move fails, the temporary file is deleted
(best effort) and the error propagates to `Update`, which catches it (steps 10 and 12). When the process
stops between the write and the move, the temporary file is left behind, and a later run deletes it once it
is old enough (step 3 above). The Hidden attribute is not set on Windows, because replacing a hidden file
can fail.

### Error Handling

- Invalid arguments, including an invalid key, throw `ArgumentException` or `ArgumentNullException`
  before any file is touched.
- Problems with the lists, single entries, or pages never fail the run. They are `Warning:` lines on the
  normal output channel (`IContext.WriteLine`), in the same style as the tool's other warnings:
  - an unreadable own list, or one whose existence cannot be checked;
  - an output folder that cannot be checked when nothing was written;
  - an own list that cannot be written (nothing is deleted, the earlier list is kept);
  - an unreadable other list, or a folder whose lists cannot be listed;
  - an invalid entry;
  - a page in a linked folder, or in a folder that cannot be checked;
  - a stale page without a recorded content, one that changed since ApiMark wrote it, one that cannot
    be read to check it, or one whose existence cannot be checked;
  - a written page that cannot be read to record its content;
  - a page that cannot be deleted;
  - unlisted Markdown files on the first run.
- A list that cannot be written is a warning, not an error: the pages, which are what the user asked for,
  are complete, and the earlier list keeps owning the earlier pages, so nothing is lost. The warning is
  repeated on every run until the list can be written.
- A second write of the list (step 12) that fails is silent: the first write already left a consistent
  list. It then still names the deleted pages, with the content ApiMark wrote, until the next run; if a
  file with such a name is created by hand in the meantime, its content differs, so the next run keeps it
  with a warning and drops the entry (step 8.2.6).
- Stale pages kept because another list names them give one `Note:` line, not a warning: keeping them is
  the intended behavior.
- In MSBuild these lines are normal messages, not MSBuild warnings, so projects that treat warnings as
  errors do not fail after an upgrade.
- Folder listing and folder removal errors are handled locally by keeping the page or the folder, which
  is always the safe outcome.
- A leftover temporary list that cannot be deleted is ignored; it is harmless and never packed.

### Safety

- Only `.md` entries are ever deleted as pages, because ApiMark only writes `.md` pages. The lists, user
  files of any other type, and files outside the output folder can never be named by a valid entry. The
  one other kind of file that is deleted is an old leftover temporary list in the root of the output
  folder, matched by its exact generated name; ApiMark wrote it.
- The key grammar keeps every list name in the root of the output folder: no separator, no `.`, no `..`.
- Two independent checks keep every entry inside the output folder: the legal-segment rule and
  `PathHelpers.SafePathCombine`.
- Ownership holds by content: a stale page is deleted only when its current bytes still match the content
  recorded when ApiMark wrote it. A page the user edited, a file the user created at a listed path, and an
  entry without a recorded content are kept with a warning. The recorded content is 64 bits of SHA-256, so
  an accidental match is negligible; it is not a security boundary, because anyone who can write the
  output folder can delete its files anyway.
- A run deletes only pages its own earlier list names, and never a page that another list in the folder
  names, so outputs that share a folder never delete each other's pages. Other lists are only read, never
  written or deleted. When another list cannot be read, nothing is deleted.
- Nothing is deleted through a linked folder (symbolic link or junction) inside the output folder,
  because a link may point outside the output folder. The output folder itself is not checked: the user
  chose it, and a linked output folder is used as it is. Deleting a page that is itself a symbolic link
  removes only the link.
- An earlier list that cannot be read is never replaced, so a passing lock or permission problem never
  loses the ownership of a page.
- Only a proven absence (`FileNotFoundException`/`DirectoryNotFoundException`) counts as missing; a path
  that cannot be checked counts as present, so it is never forgotten or replaced. Every existence check
  uses `GetPathState`, never `File.Exists` or `Directory.Exists`, which answer `false` for a path that
  cannot be accessed: an own list that cannot be checked is left unchanged, a stale page that cannot be
  checked stays listed, and nothing is deleted through a folder that cannot be checked.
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

- **PathHelpers**: `SafePathCombine` keeps every entry inside the output folder.
- **FileNameRules** (part of the *SymbolNameRegistry* unit): `IsLegalSegment` validates every segment
  of an entry.
- **IContext**: receives the warning and note lines.

### Callers

- **Program**: after the emitter has written all pages, `RunToolLogic` calls `Update` with
  `Context.ManifestKey`, `FileMarkdownWriterFactory.WrittenFiles`, and `removeStale` set unless
  `--keep-stale-pages` was given; a list that cannot be written is a warning from `Update` itself, so the
  exit code does not change. When the emitter fails, it calls `Update` with the same key and
  `removeStale: false` (best effort: any other exception from that call becomes a warning) and then
  reports the original error.
- **Context**: does not call `Update`, but uses `IsValidKey` and `MaxKeyLength` to check `--manifest-key`.
- **Validation**: does not call `Update`, but uses `IsPageListFile` to leave every page list out when it
  compares the pages of a self-test run.

### Constraints

- One run at a time may use an output folder. Two runs at the same time (for example two projects, or
  parallel builds of several configurations, that share a folder) are not supported; the atomic write
  only keeps each list whole, and the age check only keeps the leftover sweep from deleting the other
  run's temporary list. Runs that share a folder run one after the other with different keys.
- Outputs that share a folder and write a page with the same path, such as `api.md`, overwrite each other's
  version of it; the last run wins. Both lists name the page, so it is never deleted while either output
  still writes it. When their versions differ, a later run of one output may find the shared page changed
  since it wrote it; once that output stops writing the page, it then keeps it with a warning instead of
  deleting it (the safe direction).
- A file the user re-creates at a listed path with exactly the bytes ApiMark wrote there is ApiMark's
  content, so a later run that no longer writes the page deletes it.
- Pages are read back once after every run to record their content; pages are small, so the cost is low.
- The content record covers the exact bytes, line endings included. A page whose line endings were changed
  since it was written (for example by git `core.autocrlf` in a clone that commits the output folder) no
  longer matches, so a run that stops writing it keeps it with a warning instead of deleting it (the safe
  direction). A page edited between the content check and the delete within one run could still be
  deleted; the one-run-per-folder rule above excludes that.
- Cross-list matching ignores case, so on a file system that tells case apart, a stale page that differs only in
  case from a page another list names (for example `Foo.md` against `foo.md`) is kept and handed over instead of
  deleted; the error is always toward keeping a page, never deleting one wrongly.
- Not thread-safe for the same output folder; safe for different folders.
