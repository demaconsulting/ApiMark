## OutputManifest

![OutputManifest Structure](ApiMarkCoreView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

OutputManifest removes stale pages from an output folder. Without it, pages of removed or renamed API
items stay in the folder after every later run, mislead readers and AI agents, and get shipped when the
folder is packed (for example with `ApiMarkPackDocs`). Emptying the folder is not an option, because users
may keep their own files there.

So every run lists the files it wrote in a page list, `.apimark-manifest`, in the root of the output
folder. The next run deletes only the listed files that it did not write again, plus the folders that
this leaves empty, and old temporary copies of the list that an interrupted run left behind. A file that
ApiMark never listed or wrote is never deleted. The cleanup lives in the shared
Core system, so it works the same for every language, both output formats, a switch between the
formats, the command line, and MSBuild.

### Data Model

OutputManifest is a `public static class` without state. Its public constant:

- `FileName` (`string`, `".apimark-manifest"`): the name of the page list. The leading dot hides it on
  Linux and macOS; it is not a `.md` file, so it is never taken for a page.

The page list file has this format:

- UTF-8 without a byte-order mark, every line ending with `\n`.
- Two comment lines that explain the file:
  - `# ApiMark page list v1: files ApiMark wrote to this folder. Do not edit.`
  - `# A later run deletes listed files that it does not write again.`
- One entry per line: the path of a file relative to the output folder, with `/` as the separator on
  every platform (for example `api.md` or `Ns/Type/Member.md`).
- Entries are distinct and sorted with the ordinal comparer, so the same pages always give the same
  bytes.
- When the list is read, blank lines and lines that start with `#` are ignored.

A valid entry satisfies these invariants (checked by `IsSafeEntry`):

- It is not empty and contains no back slash.
- Every folder segment passes `FileNameRules.IsLegalSegment`. That rule rejects empty segments (so a
  rooted `/x.md` and a doubled `//`), `.`, `..`, drive letters (`C:`), and other illegal names.
- The file name ends in `.md` (ordinal), and both the file name and the name without `.md` pass
  `FileNameRules.IsLegalSegment`.
- `PathHelpers.SafePathCombine` combines it with the output folder without an escape error.

### Key Methods

**OutputManifest.Update(string outputDirectory, IReadOnlyCollection<string> writtenFiles, bool
removeStale, IContext context)**: records the pages of a run and deletes the stale pages.

- *Parameters*:
  - `outputDirectory`: the output folder, absolute or relative; not null, empty, or white space.
  - `writtenFiles`: the `/`-separated relative paths of the files written by this run (in production
    `FileMarkdownWriterFactory.WrittenFiles`); every one must be a valid entry.
  - `removeStale`: `true` deletes stale pages; `false` (keep mode) deletes no page.
  - `context`: receives the `Warning:` lines through `IContext.WriteLine`.
- *Preconditions*: one run at a time uses the output folder.
- *Algorithm*:
  1. Validate the arguments. Resolve `root` with `Path.GetFullPath`. Reject a written path that is not a
     valid entry with `ArgumentException`, before anything is deleted or written.
  2. If nothing was written and `root` does not exist, return: there is nothing to record.
  3. Delete leftover temporary lists (`DeleteLeftoverTemporaryFiles`): files in `root` itself (not in
     subfolders) whose name is exactly `.apimark-manifest.<32 hex digits>.tmp`, the name `WriteManifest`
     uses, and whose last write time is more than `LeftoverTemporaryFileAge` (ten minutes) ago. A run
     that stopped between writing and replacing the list leaves such a file. A younger file may be the
     in-flight temporary list of another run that uses the folder at the same moment, between its write
     and its move, so it is kept and a later run removes it; ten minutes is far longer than that moment
     and leaves a wide margin for clock differences with a network share. This is best effort: a file
     that cannot be deleted is left for a later run, and no error is reported.
  4. Read the earlier list (`TryReadPreviousEntries`):
     - No list file: this is the first run in the folder, or the first after an upgrade.
     - A list that exists but cannot be read (`IOException` or `UnauthorizedAccessException`, for example
       a locked or protected file): warn `Warning: could not read the ApiMark page list '<path>', so no
       stale pages were deleted and the list was left unchanged: <message>`, and return. Nothing is
       deleted and the list is not rewritten, so it keeps the ownership of the earlier pages, and a later
       run that can read it still removes them. The pages of this run are not recorded by this run; they
       are never deleted unless a later list names them.
     - Otherwise: the distinct valid entries. Each invalid entry gives the warning
       `Warning: ignored page list entry '<entry>' ...` and is neither deleted nor carried over.
  5. First run: delete no page. When `removeStale` is `true`, count the `.md` files under `root` that
     this run did not write (`WarnAboutUnlistedPages`; the walk skips the same linked folders as
     `IsLink`, so it never follows a link, while other reparse points such as cloud-storage placeholder
     folders are searched; case is ignored in the comparison). When the count is above zero, write one line:
     `Warning: '<root>' has no ApiMark page list from an earlier run; <N> Markdown file(s) that this run
     did not write were left in place. Delete any stale pages by hand once.`
  6. Keep mode, for every earlier entry that this run did not write (ordinal): carry it over when its file
     still exists.
  7. Remove mode, for every earlier entry `e` that this run did not write (ordinal), in
     `TryRemoveStalePage`:
     1. *Case guard*: when a written path `w` equals `e` ignoring case, delete `e` only when both `e` and
        `w` are found with exactly their own spelling in the folder listings (`ExistsWithExactCase`). That
        happens only on a file system that tells case apart. Otherwise `e` and `w` are the same file: keep
        it, and do not carry `e` over.
     2. When the file does not exist, drop the entry.
     3. *Link guard*: when a folder between `root` (exclusive) and the file is a symbolic link or junction
        (`IsLink`: `DirectoryInfo.LinkTarget` is not null), do not delete. Warn
        `Warning: did not delete stale page '<e>': it is inside a linked folder.` and carry `e` over.
        Other reparse points, such as cloud-storage placeholder folders, are not links, so their stale
        pages are still deleted. A folder whose link state cannot be read counts as a link.
     4. Delete the file. On `IOException` or `UnauthorizedAccessException` (a read-only or locked file),
        warn `Warning: could not delete stale page '<e>': <message>` and carry `e` over, so a later run
        retries. Read-only attributes are not cleared.
     5. After a delete, remove the folders of the page from the innermost outward while each is empty and
        not a link (`RemoveEmptyFolders`). Stop at the first folder that is not empty, is a link, or cannot
        be removed. The output folder itself is never removed.
  8. Write the new list with the written paths plus the carried entries (`WriteManifest`).
- *Postconditions*: the list names every file written by this run and every earlier page that is still
  there and was kept; in remove mode no other earlier page is left. When the earlier list could not be
  read, it is unchanged and nothing was deleted.

**WriteManifest(string root, IEnumerable<string> entries)** (private): writes the list atomically. The
text goes to `.apimark-manifest.<guid>.tmp` in the same folder first, which then replaces the list with
`File.Move(..., overwrite: true)`. A reader never sees a partial list. When the write or the move fails,
the temporary file is deleted (best effort) and the error propagates. When the process stops between the
write and the move, the temporary file is left behind, and a later run deletes it once it is old enough
(step 3 above). The
Hidden attribute is not set on Windows, because replacing a hidden file can fail.

### Error Handling

- Invalid arguments throw `ArgumentException` or `ArgumentNullException` before any file is touched.
- A list that cannot be written throws `IOException` or `UnauthorizedAccessException`. The caller reports
  it as an error, because the next run could not clean up otherwise.
- Problems with single entries or pages never fail the run. They are `Warning:` lines on the normal output
  channel (`IContext.WriteLine`), in the same style as the tool's other warnings:
  - an unreadable list;
  - an invalid entry;
  - a page in a linked folder;
  - a page that cannot be deleted;
  - unlisted Markdown files on the first run.
- In MSBuild these lines are normal messages, not MSBuild warnings, so projects that treat warnings as
  errors do not fail after an upgrade.
- Folder listing and folder removal errors are handled locally by keeping the page or the folder, which
  is always the safe outcome.
- A leftover temporary list that cannot be deleted is ignored; it is harmless and never packed.

### Safety

- Only `.md` entries are ever deleted as pages, because ApiMark only writes `.md` pages. The list itself,
  user files of any other type, and files outside the output folder can never be named by a valid entry.
  The one other kind of file that is deleted is an old leftover temporary list in the root of the output
  folder, matched by its exact generated name (`.apimark-manifest.<32 hex digits>.tmp`); ApiMark wrote it.
- Two independent checks keep every entry inside the output folder: the legal-segment rule and
  `PathHelpers.SafePathCombine`.
- Nothing is deleted through a linked folder (symbolic link or junction) inside the output folder,
  because a link may point outside the output folder. The output folder itself is not checked: the user
  chose it, and a linked output folder is used as it is. Deleting a page that is itself a symbolic link
  removes only the link.
- An earlier list that cannot be read is never replaced, so a passing lock or permission problem never
  loses the ownership of a page.
- Case sensitivity is read from the folder listings, not guessed from the operating system (see
  *PathHelpers*), so a case-only rename never deletes the page just written.
- A run that never wrote a list deletes no page.

### Dependencies

- **PathHelpers**: `SafePathCombine` keeps every entry inside the output folder.
- **FileNameRules** (part of the *SymbolNameRegistry* unit): `IsLegalSegment` validates every segment
  of an entry.
- **IContext**: receives the warning lines.

### Callers

- **Program**: after the emitter has written all pages, `RunToolLogic` calls `Update` with
  `FileMarkdownWriterFactory.WrittenFiles` and `removeStale` set unless `--keep-stale-pages` was given.
  When the emitter fails, it calls `Update` with `removeStale: false` (best effort: any exception from
  that call becomes a warning) and then reports the original error.
- **Validation**: does not call this unit, but ignores `FileName` when it compares the pages of a
  self-test run.

### Constraints

- One run at a time may use an output folder. Two runs at the same time (for example two projects, or
  parallel builds of several configurations, that share a folder) are not supported; the atomic write
  only keeps the list itself whole, and the age check only keeps the leftover sweep from deleting the
  other run's temporary list. Such users give every run its own folder or use keep mode.
- Not thread-safe for the same output folder; safe for different folders.
