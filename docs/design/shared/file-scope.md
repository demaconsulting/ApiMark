## FileScope

This document describes the integration and usage design for the `FileScope` Shared Package (the
`DemaConsulting.FileScope` NuGet package, MIT licensed; the version is pinned in the project files). FileScope is
produced by another repository of the same program, so this document records the advertised features that ApiMark relies
on and how ApiMark consumes them, not the design of the package.

### Where ApiMark Uses FileScope

ApiMark uses FileScope only where a file operation has a provenance or location concern, and plain .NET
I/O everywhere else (the `--log` file, the `--results` file, the .NET inputs (assemblies, XML
documentation files, and reference folders), `@file` response files, and the C++ headers, which clang
itself reads). Stale pages are deleted through a block-mode scope, so a link inside the output folder never
redirects a deletion. The page lists that drive those deletions are read, written, and checked through the
same scope, and the content hash of each page this run wrote is read back through FileScope. The
`--page-list-peer` check compares real paths. Each page's temporary file is created through a block-mode
scope, so a link inside the output folder cannot redirect a page write. The self-validation scratch folder
is deleted without following links.

On the input side, the C++ `--includes` and `--api-headers` options and the VHDL `--source` option are expanded with
FileScope's glob (`GlobFileCollector`), which never enters a link to a folder that it finds while walking (each is
reported as a warning), so a link loop cannot hang a run or select a file twice and a link to a folder elsewhere cannot
pull in its files; a link the user names (an include folder, or the folder part of a pattern) is used. The VHDL sources
are read through a read-only within-mode scope rooted at the real folders of the selected `--source` files that are not
links, so a source file that is a link to a file elsewhere is not read, whatever the patterns. The files ApiMark creates
for clang (the combined header, the comment header, and clang's output) are kept in a scratch folder of their own,
removed without following links.

Two residual risks remain on the output side: folders emptied by stale-page deletion are left in place,
because FileScope has no race-safe deletion of an empty folder (demaconsulting/FileScope#30), and a stale
page is deleted by name after its identity re-check, leaving a short window in which a swapped-in file
would be deleted unchecked (demaconsulting/FileScope#31). The page list is written with the stream form
`TryWrite`, not `TryWriteAllText`, to work around demaconsulting/FileScope#42 (see *Assumptions and Known
Limits*).

### Advertised Features Consumed

Each feature has one requirement in `docs/reqstream/shared/file-scope.yaml`.

- **Trusted scope** (`FileScope-Scope-TrustedScope`) — `Scope.Trusted()` and `Scope.Trusted(string)`
  create a scope that follows symbolic links and junctions, enforces no roots, and resolves a relative
  path against the base folder captured when the scope was created (`Scope.Resolve`).
- **Atomic page list writes** (`FileScope-Write-AtomicReplace`) — `Scope.TryWrite(string,
  Action<Stream>, out PathDecision)` writes a temporary file next to the page list, closes it, and renames
  it over the list in one step, and leaves the list as it was when the write fails before the rename (the
  temporary file is removed on every failure except a killed process). A `PathFault.Changed` refusal from
  the check after the rename can come when the list was already replaced.
- **Exclusive creation** (`FileScope-Write-CreateNew`) — `Scope.CreateNew` creates a new file, creating
  missing folders, and refuses an existing name, a link included; in the block link mode the folders on
  the way are reached on handles from the held root, so a link inside the root is refused.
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
- **Entry identity** (`FileScope-Query-EntryIdentity`) — the `ScopedEntryInfo` that `TryGetInfo` returns
  carries the `FileId` of the entry (volume and file index, or device and inode), its `Length`, and its
  `LastWriteTimeUtc`, read from the handle of the entry the scope decided on; a file replaced at the same
  name (for example by a rename over it) has a different `FileId`. Under reduced guarantees the `FileId`
  may be `default`.
- **Listings** (`FileScope-List-NamesAndKinds`) — `TryList` lists a folder's entries with their names as
  stored and their `EntryKind`, reporting a symbolic link or junction as `EntryKind.Link` without
  following it.
- **One-name deletion** (`FileScope-Delete-OneName`) — `TryDelete` removes one file or link as a name
  relative to its verified folder without following it, refuses a folder (`PathFault.NotRegularFile`),
  and reports a file that is already gone as `PathFault.NotFound`.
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

FileScope also offers replace-on-open streams, path-to-path identity comparison (`FileId.IsSameFile`),
brace expansion and depth limits for globs, and a banned-API list for the Roslyn
analyzer. ApiMark does not use them and does not claim them.

### Integration Pattern

- **One trusted scope per tool run.** `Context` creates `Scope.Trusted()` when it is created, exposes it
  as `Context.Scope`, and disposes it with the context (a trusted scope holds no handles). `Program`
  resolves the `--output` folder once through it with `Scope.Resolve`, so the pages and the page list use
  the same fully qualified folder.
- **Pages.** `FileMarkdownWriterFactory` resolves its output folder once, checks each page path with
  `FsPath.ResolveUnder` after its own name rules, and, on the first page, creates the output folder and
  takes its real path with `TryGetRealPath`. For each page it creates a scope with `Scope.Create(new
  ScopeOptions { BaseDirectory = realRoot, Roots = [realRoot], LinkMode = LinkMode.Block,
  AcceptReducedGuarantees = true })` and creates the temporary file `.apimark-<12 hex>.tmp` in the page's
  folder with `CreateNew`; a refusal with `PathFault.LinkRefused` becomes an `UnauthorizedAccessException`
  that names the page. `IMarkdownWriter.Complete` flushes the text into the temporary file, closes it, and
  renames it over the page with `File.Move(..., overwrite: true)`; no flush to storage. A rename replaces
  a link at the page path as a name. On Windows a folder link at the page path makes the rename fail; then,
  only when `TryGetInfo` of the page reports `LinkRefused`, `TryDelete` removes that link and the rename is
  tried once more. Any failure, and disposing a writer without `Complete`, removes the temporary file
  with `TryDelete`, so the earlier page is unchanged.
- **Page lists and stale pages.** `OutputManifest.Update` resolves the output folder with a trusted scope
  over the working directory, probes the folder itself through it (the user's folder may be reached
  through a link), finds its real path with `TryGetRealPath`, and then creates one contained scope per
  update with `Scope.Create(new ScopeOptions { BaseDirectory = realRoot, Roots = [realRoot], LinkMode =
  LinkMode.Block, AllowHardLinks = true, AcceptReducedGuarantees = true })`, disposed at the end of the
  update. Every read of a page list (`TryReadAllText`), listing (`TryList`), existence probe
  (`TryGetInfo`), content hash of a stale page (`TryOpenRead`, hashed on the very handle that was
  decided on), write of the page list (`TryWrite` with the UTF-8 bytes of the text, no byte-order mark),
  and deletion (`TryDelete`) goes through it.
  Right before a stale page is read for its hash, `TryGetInfo` gives its stamp (`FileId`, `Length`,
  `LastWriteTimeUtc`); right before it is deleted, `TryGetInfo` is asked again, and the page is deleted
  only when the stamp is unchanged, so a file that replaced or changed the page after the check is kept.
  Only the pages this run wrote are read back through the trusted scope (`TryOpenRead`), which is
  cheaper: the writer created them without passing a link, so a link swapped in since then can only change
  the recorded hash, never what is deleted.
- **Why the block mode.** It enforces the documented rule that nothing is written, read, or deleted
  through a symbolic link or junction inside the output folder, and makes it race-safe on local file
  systems: a
  link swapped in between the check and the deletion is refused, which the earlier name-based checks
  could not guarantee. `LinkMode.Within` was rejected because it would follow a link whose target is
  inside the output folder.
- **Why hard links are allowed.** ApiMark only hashes a stale page and removes its one name; both are
  harmless for a file with a second hard link (for example after a copy step with hard links). Refusing
  such a page would warn about it on every run.
- **Why reduced guarantees are accepted.** Without the opt-in, the contained scope is refused on overlay
  file systems (most containers), network shares, FAT and exFAT, and other file systems FileScope does
  not know to be local, and stale pages would never be removed there. With it, FileScope keeps the
  handle-based decisions where it can and falls back to name-based checks otherwise, which is never
  weaker than the earlier .NET calls. An operation that ran with reduced guarantees
  (`PathDecision.ReducedGuarantees`) is not reported, because it would warn on every container build. A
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
- **A failed `TryDelete`** with another fault than `NotFound` gives the "could not delete stale page" warning;
  the entry stays listed.
- **A stamp that differs at the re-check before `TryDelete`** (another `FileId`, length, or last write time,
  or no longer a file) gives the "did not delete stale page ... replaced or changed after ApiMark checked
  it" warning; the entry stays listed. A refused re-check gives the "could not delete stale page" warning,
  and `NotFound` counts as deleted.

### Assumptions and Known Limits

- **Temporary file names.** A page write that a killed process interrupts leaves ApiMark's own
  `.apimark-<hex>.tmp`; a page list write leaves FileScope's `.fs-<hex>.tmp`. FileScope's name is observed
  behavior of the release in use, not an advertised contract (an advertised pattern is requested in
  demaconsulting/FileScope#32). The MSBuild package's pack exclusion relies on both names, and ApiMark
  never deletes such a file.
- **No non-recursive folder deletion.** FileScope has no deletion of an empty folder: `TryDelete`
  refuses a folder and `TryDeleteTree` is recursive. A name-based `Directory.Delete(path, recursive:
  false)` after the block scope's check would leave a window in which a link swapped in on the way could
  redirect it, so `OutputManifest` deletes no folder at all: a folder emptied by deleting stale pages stays
  in place. An empty folder holds no stale content and is not packed. A handle-relative deletion of an
  empty folder in FileScope (demaconsulting/FileScope#30) would let ApiMark remove emptied folders again
  without that window.
- **No conditional deletion.** A stale page is hashed on the opened handle and then deleted by name, and
  `ScopedFile` exposes no identity to tie the deletion to the handle that was hashed. ApiMark narrows the
  window by comparing the `TryGetInfo` stamp taken before the hash with one taken right before the
  deletion. What remains is the moment between that re-check and the deletion by name, in which a
  swapped-in file would be deleted unchecked, and a rewrite that keeps the identity, length, and last
  write time (timestamps are coarse on some file systems, and under reduced guarantees the `FileId` may be
  `default`, so only length and time are compared). A deletion conditional on the identity in FileScope
  (demaconsulting/FileScope#31) would close it; the one-run-per-folder rule excludes it in practice.
- **Page rename by name.** FileScope has no rename, so `File.Move` finds the page's folder by name. A
  folder swapped for a link between the creation of the temporary file and the rename is followed; the
  rename then fails, unless the link's target holds a file with the temporary file's random name. Pages
  are not flushed to storage, so a power loss can lose the pages of the last run but never leaves a
  half-written page.
- **Text write refused on WSL DrvFs.** In FileScope 0.1.0, `TryWriteAllText` and `TryWriteFile` confirm
  the destination by name after the rename while the temporary file is still open. On WSL2 DrvFs (9p,
  `/mnt/c/...`) a renamed file that is still open cannot be found by name for a short moment, so every
  such write was refused as `PathFault.Changed` although it had replaced the file, and stale pages were
  never deleted there (demaconsulting/ApiMark#167). `TryWrite` with a stream callback closes the
  temporary file before it renames and confirms, and works there, so `OutputManifest` writes the page list
  through it with the same bytes. When demaconsulting/FileScope#42 is fixed, `TryWriteAllText` can be used
  again.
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
- **Link segment.** `PathFault.LinkRefused` does not say which name on the way is the link, so
  `OutputManifest` probes the folders above a refused page to tell "inside a linked folder" from "the page
  itself is a link". Reporting the refused component is requested in demaconsulting/FileScope#34.
