## FileScope

This document describes the integration and usage design for the `FileScope` Shared Package (the
`DemaConsulting.FileScope` NuGet package, MIT licensed; the version is pinned in the project files). FileScope is
produced by another repository of the same program, so this document records the advertised features that ApiMark relies
on and how ApiMark consumes them, not the design of the package.

### Advertised Features Consumed

Each feature has one requirement in `docs/reqstream/shared/file-scope.yaml`.

- **Trusted scope** (`FileScope-Scope-TrustedScope`) — `Scope.Trusted()` and `Scope.Trusted(string)`
  create a scope that follows symbolic links and junctions, enforces no roots, and resolves a relative
  path against the base folder captured when the scope was created (`Scope.Resolve`).
- **Atomic output writes** (`FileScope-Write-AtomicReplace`) — `Scope.OpenWriteAtomic` with
  `AtomicWriteStream.Commit`, `Scope.WriteAllText`, and `Scope.TryWriteAllText` write a temporary file
  next to the destination and rename it over the destination in one step, create missing folders,
  replace a symbolic link, junction, or hard link at the destination instead of writing through it, and
  leave the destination as it was when the write is not committed or fails (the temporary file is
  removed on every failure except a killed process).
- **Replace-on-open log stream** (`FileScope-Write-ReplaceOnOpen`) — `Scope.CreateOrReplace` replaces the
  destination as a name with a new, empty file when it is opened, creates missing folders, never writes
  through a link at the destination, and returns an ordinary stream whose flushed bytes are in the file
  at once.
- **Block link mode** (`FileScope-Scope-BlockLinks`) — `Scope.Create` with `LinkMode.Block` opens and
  holds the root, walks every path one name at a time from it without following links, and decides on the
  opened handles, so a symbolic link or junction at or below the root is refused (`PathFault.LinkRefused`)
  for queries, listings, reads, writes, and deletions, also when it appears during the operation. The
  root itself is captured as its real path, so it may be reached through a link.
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
  disposal deletes it with `Scope.DeleteTree`, never following a link and never throwing.

The tests also use the link fixtures of `ScratchDirectory` (`TryCreateLink`, `RequireLink`, `LinkKind`,
`LinkUnavailableException`, and the `FILESCOPE_REQUIRE_LINKS` variable) and its fixture helpers
(`WriteText`, `CreateFolder`, `PathOf`). They are test infrastructure with no behavior of ApiMark to
state, so they have no requirement of their own; the CI test step sets `FILESCOPE_REQUIRE_LINKS=1`, so a
test that cannot create a link it needs fails instead of skipping.

FileScope also offers glob matching, input reads for tools, exclusive creation, path-to-path identity
comparison (`FileId.IsSameFile`, `FileId.TryGet`), and a banned-API list for the Roslyn analyzer. ApiMark
does not use them yet (input reading and globbing stay on their current code) and does not claim them.

### Integration Pattern

- **One trusted scope per tool run.** `Context` creates `Scope.Trusted()` when it is created, exposes it
  as `Context.Scope`, and disposes it with the context (a trusted scope holds no handles). The log file
  is opened through it with `CreateOrReplace`, wrapped in a `StreamWriter` with `AutoFlush` (UTF-8
  without a byte-order mark), and `Program` resolves the `--output` folder once through it with
  `Scope.Resolve`, so the pages and the page list use the same fully qualified folder.
- **Pages.** `FileMarkdownWriterFactory` resolves its output folder once, checks each page path with
  `FsPath.ResolveUnder` after its own name rules, and opens the page with `OpenWriteAtomic` through a
  `Scope.Trusted(outputFolder)` that the returned `FileMarkdownWriter` owns. The emitter's call to
  `IMarkdownWriter.Complete` flushes the text, commits the atomic stream (the page is replaced in one
  step), and disposes the stream and the scope; after a failed commit the earlier page is unchanged
  and the error propagates. Disposing a writer without `Complete` (an emitter that threw partway)
  disposes the stream without committing, so the temporary file is removed and the earlier page is
  unchanged.
- **Page lists and stale pages.** `OutputManifest.Update` resolves the output folder with a trusted scope
  over the working directory, probes the folder itself through it (the user's folder may be reached
  through a link), finds its real path with `TryGetRealPath`, and then creates one contained scope per
  update with `Scope.Create(new ScopeOptions { BaseDirectory = realRoot, Roots = [realRoot], LinkMode =
  LinkMode.Block, AllowHardLinks = true, AcceptReducedGuarantees = true })`, disposed at the end of the
  update. Every read of a page list (`TryReadAllText`), listing (`TryList`), existence probe
  (`TryGetInfo`), content hash of a stale page (`TryOpenRead`, hashed on the very handle that was
  decided on), write of the page list (`TryWriteAllText`), and deletion (`TryDelete`) goes through it.
  Right before a stale page is read for its hash, `TryGetInfo` gives its stamp (`FileId`, `Length`,
  `LastWriteTimeUtc`); right before it is deleted, `TryGetInfo` is asked again, and the page is deleted
  only when the stamp is unchanged, so a file that replaced or changed the page after the check is kept.
  Only the pages this run wrote are read back through the trusted scope, because the writer reached
  them following links.
- **Why the block mode.** It enforces the documented rule that nothing is read or deleted through a
  symbolic link or junction inside the output folder, and makes it race-safe on local file systems: a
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
- **Results file.** `Validation` writes the `--results` file with `Context.Scope.WriteAllText`, which
  creates missing folders and replaces the file atomically.
- **Self-validation workspaces.** `Validation` runs each self-test in a `ScratchDirectory` (wrapped by its
  private `TemporaryDirectory` helper), so the cleanup never follows a link. As for every
  `ScratchDirectory`, setting the environment variable `DEMA_KEEP_TEMP` to `1` keeps the workspaces on
  disposal, for inspecting what a failed self-test left; the user guide states this.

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
- **A failed `TryWriteAllText` of the page list** gives the "could not write the ApiMark page list" warning;
  nothing is deleted.
- **A failed `TryDelete`** with another fault than `NotFound` gives the "could not delete stale page" warning;
  the entry stays listed.
- **A stamp that differs at the re-check before `TryDelete`** (another `FileId`, length, or last write time,
  or no longer a file) gives the "did not delete stale page ... replaced or changed after ApiMark checked
  it" warning; the entry stays listed. A refused re-check gives the "could not delete stale page" warning,
  and `NotFound` counts as deleted.

### Assumptions and Known Limits

- **Temporary file name.** An atomic write that a killed process interrupts leaves a temporary file named
  `.fs-<hex>.tmp` next to its destination. The name is observed behavior of the release in use, not an
  advertised contract; the MSBuild package's pack exclusion relies on it, and ApiMark never deletes such a
  file (FileScope offers no way to find the leftovers of its own writes). An advertised temporary-name
  pattern is requested in demaconsulting/FileScope#32.
- **No non-recursive folder deletion.** FileScope has no deletion of an empty folder: `TryDelete`
  refuses a folder and `TryDeleteTree` is recursive. A name-based `Directory.Delete(path, recursive:
  false)` after the block scope's check would leave a window in which a link swapped in on the way could
  redirect it, so `OutputManifest` deletes no folder at all: a folder emptied by deleting stale pages stays
  in place. An empty folder holds no stale content and is not packed. A handle-relative deletion of an
  empty folder in FileScope (demaconsulting/FileScope#30) would let ApiMark remove emptied folders again
  without that window.
- **Pages written and read back through links.** Pages are written through a trusted scope, so a link
  on the way to a page (for example a junction at `out/Ns`) is followed and the page is written where it
  points; only a link at the page path itself is replaced. The pages this run wrote are read back for
  their content hash through the same trusted scope (`OutputManifest.HashWrittenPage`). The block-mode
  guarantees therefore cover the page lists and the stale pages, not the pages of the current run.
- **No conditional deletion.** A stale page is hashed on the opened handle and then deleted by name, and
  `ScopedFile` exposes no identity to tie the deletion to the handle that was hashed. ApiMark narrows the
  window by comparing the `TryGetInfo` stamp taken before the hash with one taken right before the
  deletion. What remains is the moment between that re-check and the deletion by name, in which a
  swapped-in file would be deleted unchecked, and a rewrite that keeps the identity, length, and last
  write time (timestamps are coarse on some file systems, and under reduced guarantees the `FileId` may be
  `default`, so only length and time are compared). A deletion conditional on the identity in FileScope
  (demaconsulting/FileScope#31) would close it; the one-run-per-folder rule excludes it in practice.
- **Durability cost.** `AtomicWriteStream.Commit` flushes each page to storage before it replaces the
  page, and FileScope offers no way to skip the flush for bulk output. Measured on a Windows development
  machine under load, generating the 1,039 gradual-disclosure pages of a large .NET library took about 4.1 s
  instead of 2.2 s on a fresh folder and about 3.8 s instead of 1.6 s on a rerun. An option to skip the
  flush is requested in demaconsulting/FileScope#33.
- **Log sharing on Windows.** The log stream holds delete access while it is open, so another process can
  read the log during the run only when it shares deletion as well as reading and writing.
- **Link segment.** `PathFault.LinkRefused` does not say which name on the way is the link, so
  `OutputManifest` probes the folders above a refused page to tell "inside a linked folder" from "the page
  itself is a link". Reporting the refused component is requested in demaconsulting/FileScope#34.
