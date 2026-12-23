## FileScope

This document describes the integration and usage design for the `FileScope` Shared Package (the
`DemaConsulting.FileScope` NuGet package, MIT licensed; the version is pinned in the project files). FileScope is
produced by another repository of the same program, so this document records the advertised features that ApiMark relies
on and how ApiMark consumes them, not the design of the package.

### Where ApiMark Uses FileScope

ApiMark uses FileScope only where a file operation has a provenance or location concern, and plain .NET I/O everywhere
else (the `--log` file, the `--results` file, the .NET inputs (assemblies, XML documentation files, and reference
folders), the `--library-description-file` and `--namespace-doc` Markdown files, `@file` response files, and the C++
headers, which clang itself reads). Stale pages are deleted through a block-mode scope, so a link inside the output
folder never redirects a deletion. The page lists that drive those deletions are read, written, and checked through the
same scope, and the content hash of each page this run wrote is read back through FileScope. The `--page-list-peer`
check compares real paths. Each page is written through FileScope's atomic write in a block-mode scope, so a link inside
the output folder cannot redirect a page write. The same scope that deletes stale pages also removes the folders that
deletion leaves empty and the temporary files that killed writes left behind. The self-validation scratch folder is
deleted without following links.

On the input side, the C++ `--includes` and `--api-headers` options and the VHDL `--source` option are expanded with
FileScope's glob (`GlobFileCollector`), which never enters a link to a folder that it finds while walking (each is
reported as a warning), so a link loop cannot hang a run or select a file twice and a link to a folder elsewhere cannot
pull in its files; a link the user names (an include folder, or the folder part of a pattern) is used. The VHDL sources
are read through a read-only within-mode scope rooted at the real folders of the selected `--source` files that are not
links, so a source file that is a link to a file elsewhere is not read, whatever the patterns. The files ApiMark creates
for clang (the combined header, the comment header, and clang's output) are kept in a scratch folder of their own,
removed without following links.

Since FileScope 0.2.0 a stale page is checked and deleted in one operation on the same opened file
(`TryDeleteIf`), emptied folders are removed race-safely (`TryDeleteEmptyFolder`), the temporary files of
killed writes follow a stable, documented name (`Scope.IsTemporaryName`) and are removed with
`TryDeleteStaleTemporaries`, pages are written with relaxed durability, and a link refusal names the link
(`PathDecision.LinkPath`). The page list is still written with the stream form `TryWrite`, not
`TryWriteAllText`, to work around demaconsulting/FileScope#42 (see *Assumptions and Known Limits*).

### Advertised Features Consumed

Each feature has one requirement in `docs/reqstream/shared/file-scope.yaml`.

- **Trusted scope** (`FileScope-Scope-TrustedScope`) — `Scope.Trusted()` and `Scope.Trusted(string)`
  create a scope that follows symbolic links and junctions, enforces no roots, and resolves a relative
  path against the base folder captured when the scope was created (`Scope.Resolve`).
- **Atomic writes** (`FileScope-Write-AtomicReplace`) — `Scope.TryWrite(string, Action<Stream>, out
  PathDecision)` (the page list) and `Scope.OpenWriteAtomic(string)` with `AtomicWriteStream.Commit()` (the
  pages) write a temporary file next to the destination, creating missing folders, close it, and replace the
  destination with it in one step; a symbolic link, junction, or hard link at the destination is replaced as
  a name and never written through. A write that fails before the replacement, and a stream disposed without
  a commit, removes the temporary file and leaves the destination as it was (a killed process leaves the
  temporary file; see *Stale temporary files*). A `PathFault.Changed` refusal from the check after the
  replacement can come when the destination was already replaced.
- **Relaxed durability** (`FileScope-Write-RelaxedDurability`) — `ScopeOptions.Durability =
  Durability.Relaxed` makes an atomic write flush nothing to storage while it still replaces the destination
  in one step. The default, `Durability.Durable`, flushes the content before the replacement and, on Linux
  and macOS, the folder after it.
- **Block link mode** (`FileScope-Scope-BlockLinks`) — `Scope.Create` with `LinkMode.Block` opens and
  holds the root, walks every path one name at a time from it without following links, and decides on the
  opened handles, so a symbolic link or junction at or below the root is refused (`PathFault.LinkRefused`)
  for queries, listings, reads, writes, creations, and deletions, also when it appears during the
  operation. The root itself is captured as its real path, so it may be reached through a link.
- **Hard links in a contained scope** (`FileScope-Scope-AllowHardLinks`) — with
  `ScopeOptions.AllowHardLinks` a contained scope reads, queries, and deletes a file that has more than
  one hard link; `TryDelete` removes only the name it was given.
- **Answers and refusals** (`FileScope-Query-AnswersAndRefusals`) — `TryGetInfo`, `TryList`,
  `TryOpenRead`, and `TryReadAllText` answer a missing entry (or a missing folder on the way) with
  `PathFault.NotFound`, never as an access refusal, report every other refusal with a stable
  `PathFault`, and throw operating-system errors that are not decisions (`IOException`,
  `UnauthorizedAccessException`).
- **Conditional deletion** (`FileScope-Delete-IfInspected`) — `TryDeleteIf(path, predicate, out deleted, out
  decision)` opens one regular file relative to its verified folder without following a link, gives the
  predicate a read-only, seekable stream over it, and deletes that same file only when the predicate returns
  true (`deleted`), removing only the name it was given. On Windows the file is held from the open to the
  deletion so nobody can write, rename, or delete it in between (a file another process holds for writing is
  a sharing violation, an `IOException`); on Linux and macOS a file changed during the check, or a name that
  no longer holds it, is refused with `PathFault.Changed` and kept. A file that is already gone is
  `PathFault.NotFound`; a link at or on the way to the name is `PathFault.LinkRefused`.
- **Listings** (`FileScope-List-NamesAndKinds`) — `TryList` lists a folder's entries with their names as
  stored and their `EntryKind`, reporting a symbolic link or junction as `EntryKind.Link` without
  following it.
- **Empty-folder deletion** (`FileScope-Delete-EmptyFolder`) — `TryDeleteEmptyFolder` removes a folder
  relative to its verified parent only when it is a real folder (not a symbolic link, junction, or other
  name-surrogate reparse point) with no entries at the moment of removal, decided by the operating system on
  the folder itself; a folder with entries is `PathFault.NotEmpty`, a link `PathFault.LinkRefused`, and a
  missing name or a file `PathFault.NotFound`.
- **Stale temporary files** (`FileScope-Delete-StaleTemporaries`) — every replacing write names its temporary
  file `.fs-`, exactly 12 lowercase hexadecimal digits, and `.tmp`, a stable contract since 0.2.0 that
  `Scope.IsTemporaryName` tests; `TryDeleteStaleTemporaries(folder, minimumAge, out deleted, out decision)`
  removes, from the direct entries of one folder reached through the scope, the regular files with exactly
  that name whose last write is at least `minimumAge` ago, never following a link and skipping a file a
  running write still holds (on Windows) or that cannot be removed.
- **Named link refusals** (`FileScope-Decision-LinkPath`) — a `PathFault.LinkRefused` refusal names the link
  that caused it in `PathDecision.LinkPath` and `PathAccessException.LinkPath`, in the caller's own text (the
  written prefix through the link, for example `Ns` for `Ns/Page.md`, or the path itself when it is the link);
  it is `null` when the link cannot be named in that text (for example a link above the written path).
- **Containment of untrusted relative paths** (`FileScope-Path-ResolveUnder`) — `FsPath.ResolveUnder` and
  `FsPath.TryResolveUnder` refuse rooted, drive-relative, root-relative, and device paths, invalid and
  reserved names, and paths whose `..` segments leave the root (`PathException`, which derives from
  `ArgumentException`).
- **Real paths** (`FileScope-Path-RealPath`) — `Scope.TryGetRealPath` reports the real path of a path, with
  links and junctions resolved, 8.3 short names expanded, and every existing name in its on-disk case, also
  for a path whose last names do not exist yet (they are appended as written below the nearest existing
  folder); `PathIdentity.Comparer` compares paths with the rule of the platform (ignoring case on Windows and
  macOS).
- **Scratch workspaces** (`FileScope-Scratch-Workspace`) — `ScratchDirectory.Create` creates a uniquely
  named folder under the system temporary folder (readable only by its owner on Linux and macOS), and
  disposal deletes it with `Scope.DeleteTree`, never following a link and never throwing;
  `ScratchDirectory.WriteText` writes a file in it.
- **Ordered glob patterns** (`FileScope-Glob-OrderedPatterns`) — `PatternList.Of` builds an ordered
  pattern list (`!` excludes, the last matching pattern decides) and refuses a malformed pattern with a
  `PathException` that names it; `GlobPattern.Parse` tells whether a pattern `HasWildcard`;
  with the default `GlobOptions` names are compared ignoring case from the first wildcard on, braces are
  literal, and wildcards match names that start with a dot.
- **Loop-safe traversal** (`FileScope-Glob-LoopSafeTraversal`) — `Scope.Glob` walks from each pattern's
  literal base (entered even when it is a link), does not enter a link to a folder found while walking
  unless `GlobOptions.FollowLinks` is set, and never enters a folder twice.
- **Glob diagnostics** (`FileScope-Glob-ReportDiagnostics`) — `GlobResult.Matches` holds each selected file
  once; `GlobResult.Diagnostics` reports every link not entered (`LinkNotEntered`), folder reached twice
  (`CycleSkipped`), folder that cannot be read (`Unreadable`), and entry refused (`Refused`), and a pattern
  whose base does not exist as `NoMatch` or `MissingLiteral`, never as an exception.
- **Missing literals** (`FileScope-Glob-MissingLiterals`) — `GlobResult.MissingLiterals` lists each
  wildcard-free include pattern whose path does not exist, as written (also when its folder is missing);
  whether that is an error is the caller's decision. An exclusion is never listed.
- **File identity by path** (`FileScope-Path-FileIdentity`) — `FileId.TryGet` reads, for a fully qualified
  path and without a scope, the identity of the entry it names after links (volume serial and file index on
  Windows, device and inode on Linux and macOS), the same for every name of one file, hard links included,
  and returns false when the entry does not exist or cannot be opened. `FileId` is a record struct with
  value equality, so it is a set key.
- **Within link mode** (`FileScope-Scope-WithinLinks`) — `Scope.Create` with `LinkMode.Within` and
  `ReadOnly` gives a scope that follows a link only when its final target is under an allowed root, reached
  from a held folder handle; `TryReadAllText` reads a file through it (UTF-8 unless a byte-order mark says
  otherwise), deciding on the handle it opened, and returns a refusal as a `PathDecision`
  (`PathFault.OutsideRoots`, for example) instead of throwing.

The tests also use the link fixtures of `ScratchDirectory` (`TryCreateLink`, `RequireLink`, `LinkKind`,
`LinkUnavailableException`, and the `FILESCOPE_REQUIRE_LINKS` variable) and its fixture helpers
(`WriteText`, `CreateFolder`, `PathOf`). They are test infrastructure with no behavior of ApiMark to
state, so they have no requirement of their own; the CI test step sets `FILESCOPE_REQUIRE_LINKS=1`, so a
test that cannot create a link it needs fails instead of skipping.

FileScope also offers replace-on-open streams, exclusive creation (`CreateNew`), plain one-name deletion
(`TryDelete`), entry metadata such as `FileId`, length, and time from `TryGetInfo`, path-to-path identity
comparison (`FileId.IsSameFile`), brace expansion and depth limits for globs, and a banned-API list for the
Roslyn analyzer. ApiMark does not use them and does not claim them; it uses `TryGetInfo` only for the kind of
an entry.

### Integration Pattern

- **One trusted scope per tool run.** `Context` creates `Scope.Trusted()` when it is created, exposes it
  as `Context.Scope`, and disposes it with the context (a trusted scope holds no handles). `Program`
  resolves the `--output` folder once through it with `Scope.Resolve`, so the pages and the page list use
  the same fully qualified folder.
- **Pages.** `FileMarkdownWriterFactory` resolves its output folder once, checks each page path with
  `FsPath.ResolveUnder` after its own name rules, and, on the first page, creates the output folder and
  takes its real path with `TryGetRealPath`. For each page it creates a scope with `Scope.Create(new
  ScopeOptions { BaseDirectory = realRoot, Roots = [realRoot], LinkMode = LinkMode.Block,
  AcceptReducedGuarantees = true, Durability = Durability.Relaxed })` and opens the page with
  `OpenWriteAtomic(relativePath)`, which creates missing folders; a refusal with `PathFault.LinkRefused`
  becomes an `UnauthorizedAccessException` that names the page and the link (`PathAccessException.LinkPath`,
  relative to the output folder because the page path is). `IMarkdownWriter.Complete` flushes the text into
  the stream and commits it, which replaces the page (or a link at the page path) in one step; nothing is
  flushed to storage. Any failure, and disposing a writer without `Complete`, disposes the stream without a
  commit, which removes the temporary file, so the earlier page is unchanged.
- **Page lists and stale pages.** `OutputManifest.Update` resolves the output folder with a trusted scope
  over the working directory, probes the folder itself through it (the user's folder may be reached
  through a link), finds its real path with `TryGetRealPath`, and then creates one contained scope per
  update with `Scope.Create(new ScopeOptions { BaseDirectory = realRoot, Roots = [realRoot], LinkMode =
  LinkMode.Block, AllowHardLinks = true, AcceptReducedGuarantees = true })` (durable, the default),
  disposed at the end of the update. Entries are given to it relative to its base folder, so a refused link
  is named as an entry. Every read of a page list (`TryReadAllText`), listing (`TryList`), existence probe
  (`TryGetInfo`), write of the page list (`TryWrite` with the UTF-8 bytes of the text, no byte-order mark),
  and deletion goes through it. A stale page is deleted with `TryDeleteIf`, whose predicate hashes the
  stream it is given and compares the hash with the one recorded in the list, so the file deleted is the
  file whose content was checked. In remove mode, after the list is published, `TryDeleteStaleTemporaries`
  with a minimum age of 10 minutes runs on the output folder and on each folder of a page written or about
  to be deleted, and after the deletions `TryDeleteEmptyFolder` runs on the folder of each deleted page and
  then on its parents, deepest first, stopping at the first folder that is not removed and never reaching
  the output folder itself. Only the pages this run wrote are read back through the trusted scope
  (`TryOpenRead`), which is cheaper: the writer wrote them without passing a link, so a link swapped in
  since then can only change the recorded hash, never what is deleted.
- **Why the block mode.** It enforces the documented rule that nothing is written, read, or deleted
  through a symbolic link or junction inside the output folder, and makes it race-safe on local file
  systems: a
  link swapped in between the check and the deletion is refused, which the earlier name-based checks
  could not guarantee. `LinkMode.Within` was rejected because it would follow a link whose target is
  inside the output folder.
- **Why hard links are allowed.** ApiMark only checks a stale page and removes its one name; both are
  harmless for a file with a second hard link (for example after a copy step with hard links). Refusing
  such a page would warn about it on every run.
- **Why relaxed durability for pages only.** A run writes many small pages, and a power loss at worst loses
  pages of that run, which the next run writes again; a flush per page would only slow the run (on Linux and
  macOS the durable default also flushes the folder after every write). The page list decides what a later
  run deletes, so it keeps the durable default.
- **Why reduced guarantees are accepted.** Without the opt-in, the contained scope is refused on overlay
  file systems (most containers), network shares, FAT and exFAT, and other file systems FileScope does
  not know to be local, and stale pages would never be removed there. With it, FileScope keeps the
  handle-based decisions where it can and falls back to name-based checks otherwise, which is never
  weaker than the earlier .NET calls. A stale-page or emptied-folder deletion that ran with reduced
  guarantees (`PathDecision.ReducedGuarantees` on the allowed decision of `TryDeleteIf` or
  `TryDeleteEmptyFolder`) gives one `Note:` line per run that names the output folder; it is not a
  warning, because it would appear on every container build. Other operations with reduced guarantees are
  not reported. A
  volume mounted inside the output folder is still refused (`PathFault.MountCrossing`), so its pages are
  kept, the safe direction.
- **Same-folder check.** `OutputManifest.FindPeerSharingFolder` resolves the `--output` folder and every
  `--page-list-peer` folder with `TryGetRealPath` through the run's trusted scope (`Context.Scope`, passed
  by `Context.Create`) and compares them with
  `PathIdentity.Comparer`; a path whose real path cannot be determined never matches. `Context.Create` runs
  it before it opens the `--log` file, so two outputs that would share a page list in one folder fail before
  either writes anything, its log included. The MSBuild task, which targets `netstandard2.0` and cannot use
  FileScope, only passes the configured folders; it has no file-system link logic of its own.
- **Self-validation workspaces.** `Validation` runs each self-test in a `ScratchDirectory` (wrapped by its
  private `TemporaryDirectory` helper), so the cleanup never follows a link. As for every
  `ScratchDirectory`, setting the environment variable `DEMA_KEEP_TEMP` to `1` keeps the workspaces on
  disposal, for inspecting what a failed self-test left; the user guide states this.
- **Input patterns.** `GlobFileCollector.Collect` validates the patterns as written with
  `PatternList.Of`, expands an include pattern ending in `*` or `**` into one pattern per language
  extension, and walks once with `Scope.Glob` through a `Scope.Trusted(workingDirectory)`, disposed at the
  end of the call, with `GlobOptions` that spell out the defaults (`CaseSensitive = false`,
  `FollowLinks = false`, `Braces = false`, `DotEntriesLiteralOnly = false`, no `MaxDepth`).
  `GlobFileCollector.CollectBelow` walks `**/*<ext>` from each C++ include folder as the base of its own
  trusted scope, so a folder name is never read as a pattern. Each `LinkNotEntered`, `CycleSkipped`,
  `Unreadable`, `Refused`, and `DepthLimited` diagnostic becomes one `Warning:` line; `NoMatch` is ignored,
  as optional folders are common. Each entry of `GlobResult.MissingLiterals` (a file named without
  wildcards that does not exist) makes `Collect` throw one `FileNotFoundException` that names them all,
  together with each include pattern without wildcards that names an existing folder (which the walk
  does not list, as the path exists), so the run stops before any file is read. `GlobMatch.FullPath` is
  normalized with `PathHelpers.NormalizeCase`, deduplicated, and sorted by its forward-slash form; then each
  path's `FileId.TryGet` identity keeps only the first name of a file (a file reached through a link and its
  real folder, by separate patterns or by separate `CollectBelow` walks, or through two hard links), and a
  path whose identity cannot be read, or has no file index, is kept.
- **VHDL source reads.** `VhdlGenerator` takes the real folders of the selected files that are not links
  (`GlobFileCollector.GetReadRoots`, which resolves the folder each such file is named in with `TryGetRealPath` through
  a trusted scope and compares them with `PathIdentity.Comparer`), so no pattern widens them and a link adds no folder,
  and creates one scope per run with
  `Scope.Create(new ScopeOptions { BaseDirectory = roots[0], Roots = roots, LinkMode = LinkMode.Within, ReadOnly = true, AllowHardLinks = true, AcceptReducedGuarantees = true })`.
  Each selected file is resolved with `TryGetRealPath` and read at that real path with `TryReadAllText`; a refusal
  becomes one `Error: did not read <file> — <reason>` line, and the other files are still read. When every selected file
  is a link there is no root, so no scope is created: each file is reported as `Error: did not read` and none is read. A
  scope that cannot be created gives one error and no file is read. Hard links are allowed (a hard-linked source tree is
  the user's own files) and reduced guarantees are accepted for the same reasons as for the output folder.
  `LinkMode.Within` rather than `Block` is used because links inside the source folders (a file alias, a folder that is
  a link) are common and harmless.
- **clang scratch folder.** `ClangAstParser.Parse` creates one `ScratchDirectory` with the prefix
  `apimark_clang_` per parse, writes the combined header (`apimark_combined.h`) and, when needed, the
  comment header (`apimark_comments.h`) with `ScratchDirectory.WriteText`, creates the temporary file of
  clang's output (`apimark_ast_<guid>.json`) in it, and disposes it when the parse ends or fails, which
  removes everything in it without following links (`DEMA_KEEP_TEMP=1` keeps the folder and its headers;
  clang's output is deleted when its temporary file closes either way).

### Fault Mapping

`OutputManifest` maps every FileScope answer to a `PathState` and every failure to a warning, so a fault
never fails the run:

- **An answer of `TryGetInfo`** (`EntryKind.File`, `Folder`, `Link`, or `Other`) gives `File`, `Directory`,
  `Link`, or `Other`.
- **`PathFault.NotFound`** gives `Missing`, the only proven absence.
- **`PathFault.LinkRefused`** gives `Link`: nothing is read or deleted through it; a stale page inside a linked
  folder stays listed, and a stale page that is itself a link is kept and dropped from the list.
- **Any other fault** (`MountCrossing`, `NetworkRefused`, `Changed`, `HardLinkRefused`, `ShortName`, and so on)
  gives `Inaccessible`: it counts as present, and nothing is deleted through it.
- **A thrown `IOException`, `UnauthorizedAccessException`, or `PathException`** gives `Inaccessible`, or the
  existing "could not read / write / delete" warning.
- **A failed `Scope.Create` or `TryGetRealPath` of the output folder** gives the "could not check the output
  folder" warning; nothing is deleted and the page list is unchanged.
- **A failed `TryWrite` of the page list** gives the "could not write the ApiMark page list" warning;
  nothing is deleted. The list on disk is then the earlier or the new one, and both name every stale page.
- **`TryDeleteIf` of a stale page**: a declined predicate (the content differs) gives the "did not delete
  stale page ... changed since ApiMark wrote it" warning and drops the entry; `PathFault.Changed` or
  `PathFault.LinkRefused` gives the "replaced or changed while ApiMark checked it" warning and keeps the entry
  listed; `NotFound` counts as deleted; any other fault, and a thrown `IOException`,
  `UnauthorizedAccessException`, or `PathException` (a read-only page, a sharing violation, an unreadable
  page), gives the "could not check or delete stale page" warning and keeps the entry listed.
- **`TryDeleteEmptyFolder` of an emptied folder**: `NotEmpty`, `LinkRefused`, and `NotFound` keep the folder
  without a message and end the walk up from it; any other fault or thrown error keeps it with a "could not
  delete the folder" warning.
- **`TryDeleteStaleTemporaries`**: every refusal and thrown error is ignored; the leftovers stay for a later
  run.
- **A link refusal** names the link from `PathDecision.LinkPath`: equal to the stale page's entry, the page
  itself is a link and is dropped; otherwise, or when it is `null`, the page is inside a linked folder and
  stays listed.

### Assumptions and Known Limits

- **Temporary file names.** A page or page list write that a killed process interrupts leaves FileScope's
  `.fs-<12 hex>.tmp`, a stable contract of FileScope since 0.2.0 (`Scope.IsTemporaryName`). `OutputManifest`
  removes such files once they are 10 minutes old, in remove mode only and only in the output folder and the
  folders of the pages it wrote or deletes, so a leftover in another subfolder stays until a run writes or
  deletes a page there. The MSBuild package targets `netstandard2.0` and cannot call FileScope, so its pack
  exclusion repeats the pattern as `^\.fs-[0-9a-f]{12}\.tmp\z` and must follow FileScope's contract.
  ApiMark itself writes no temporary file of its own name any more; a `.apimark-<hex>.tmp` left by an
  earlier version is an ordinary file to it.
- **Deletions with reduced guarantees.** On overlay, network, and unknown file systems FileScope checks
  and deletes by name (the managed fallback), so a file swapped in between the content check and the
  deletion of a stale page could be deleted unchecked, and an emptied folder that gains an entry or is
  swapped for a link between its check and its removal could be removed. ApiMark accepts this so that
  stale pages are still removed in containers and on network shares (FileScope reports such a deletion as
  reduced, and ApiMark writes one `Note:` line per run when it happened); the one-run-per-folder rule
  excludes it in practice.
- **Conditional deletion on Linux and macOS.** POSIX cannot delete through a handle, so FileScope checks the
  name again immediately before it removes the file; FileScope documents the instant that remains as a
  correctness residual of its own (threat model R23), which a writer replacing the page at exactly that
  instant could hit. Windows has no such window. The one-run-per-folder rule excludes it in practice.
- **Text write refused on WSL DrvFs.** In FileScope 0.1.0 and 0.2.0, `TryWriteAllText` and `TryWriteFile` confirm the
  destination by name after the rename while the temporary file is still open. On WSL2 DrvFs (9p, `/mnt/c/...`) a
  renamed file that is still open cannot be found by name for a short moment, so every such write was refused as
  `PathFault.Changed` although it had replaced the file, and stale pages were never deleted there
  (demaconsulting/ApiMark#167). `TryWrite` with a stream callback closes the temporary file before it renames and
  confirms, and works there, so `OutputManifest` writes the page list through it with the same bytes; the pages use
  `OpenWriteAtomic` and `Commit`, the same publish path. When demaconsulting/FileScope#42 is fixed, `TryWriteAllText`
  can be used again.
- **Match paths are lexical.** `GlobMatch.FullPath` is the literal base as written joined with the names
  as stored, with links not resolved, so a file reached through a linked folder is named through the link;
  ApiMark relies on this to show the paths the user wrote. In the follow mode of a trusted scope, a link to
  a file that a pattern selects is returned like a file; for VHDL the within-mode read decides whether it is
  read.
- **File identities.** On a file system that reports no file index (identity `Index` 0) or whose entries
  cannot be opened, the identity of a match is unknown and its name is kept, so such a file reached under
  two names can be listed twice; two different files are never taken for one.
- **Short names.** A contained scope refuses a path with an 8.3 short name in it (`PathFault.ShortName`), and
  the temporary folder of GitHub's Windows runners has one (`C:\Users\RUNNER~1\...`). The VHDL source scope
  is therefore rooted at real paths and reads each file at its real path, which never contains a short name.
- **Nested mounts.** A volume mounted inside a VHDL source folder is refused by the within-mode scope
  (`PathFault.MountCrossing`); its sources are reported as not read. Naming the mounted folder in its own
  `--source` pattern makes it a root of its own.
- **Link segment.** `PathDecision.LinkPath` is `null` when FileScope cannot name the link in the caller's
  text (a link above the written path, a link met after the walk already followed another link, or a link
  that changed before the walk could find it again). `OutputManifest` then treats the stale page as inside a
  linked folder and keeps it listed, the safe direction, and the page writer's message names no link.
