## FileMarkdownWriterFactory

![FileMarkdownWriterFactory Structure](ApiMarkCoreView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

FileMarkdownWriterFactory is the production file-system implementation of
`IMarkdownWriterFactory`. It creates Markdown output files under a configured
root directory, building the required directory tree on demand so that language
generators never need to manage physical folders themselves. Because every page
of every emitter is created here, it also remembers which pages a run published, so
the tool can record the pages it owns and delete those of an earlier run that are
no longer written (see *OutputManifest*).

### Data Model

`FileMarkdownWriterFactory` is a `public sealed class` with these private fields:

- `_outputDirectory` (`string`, private readonly): the root output directory
  supplied at construction time, resolved once to a fully qualified path against the
  working directory (`Scope.Trusted().Resolve`). Validated at construction; never null
  or whitespace.
- `PageEncoding` (`UTF8Encoding`, private static readonly): UTF-8 without a byte-order mark.
- `_writtenFiles` (`HashSet<string>` with the ordinal comparer, private readonly):
  the path of every page published so far, relative to the output root, with `/` as
  the separator (for example `api.md` or `Ns/Type.md`). Each path appears once.
  Exposed read-only as `WrittenFiles`.
- `_realRoot` (`string?`, private): the real path of the output folder (links resolved with
  `Scope.TryGetRealPath`), determined when the first page is created; the root and base folder of
  every page's block-mode scope.

### Key Methods

**FileMarkdownWriterFactory(string outputDirectory)**: Constructs the factory.

- *Parameters*: `string outputDirectory` — absolute or relative path to the root
  output directory. The directory is created on first use if it does not already
  exist. Must not be null, empty, or whitespace.
- *Preconditions*: `outputDirectory` is not null, empty, or whitespace.
- *Postconditions*: `_outputDirectory` is set to the fully qualified folder.
- *Throws*: `ArgumentException` when `outputDirectory` is null, empty, or whitespace, or
  a path form that cannot be resolved (a FileScope `PathException`, for example a Windows
  drive-relative path).

**FileMarkdownWriterFactory.CreateMarkdown(string subFolder, string name)**:
Creates a new `FileMarkdownWriter` targeting `{outputDirectory}/{subFolder}/{name}.md`.

- *Parameters*:
  - `string subFolder` — subfolder path relative to the output root. Pass an
    empty string or whitespace to create a file directly under the output root.
    Folder names are separated by forward slashes.
  - `string name` — file name without the `.md` extension. Must not be null,
    empty, or whitespace.
- *Returns*: A new `FileMarkdownWriter` ready for write calls. The caller calls
  `Complete` once the page is finished and is responsible for disposing the returned
  writer; disposal without `Complete` discards the page.
- *Preconditions*: `name` is not null, empty, or whitespace.
- *Algorithm*:
  1. Reject `name` if null or whitespace; throw `ArgumentException`.
  2. Reject `name`, and every `/`-separated segment of `subFolder`, that fails
     `FileNameRules.IsLegalSegment`; throw `ArgumentException`.
  3. Build the relative page path: the non-empty `/`-separated segments of
     `subFolder` followed by `name + ".md"`, joined with `/`, and resolve it under
     `_outputDirectory` with FileScope's `FsPath.ResolveUnder`, a second check
     independent of the name rule that refuses a rooted, device, reserved, or
     escaping path.
  4. On the first page, create the output folder (`Directory.CreateDirectory`, following
     links on the way, as the folder is the user's choice) and set `_realRoot` to its real
     path; a failure throws `IOException`.
  5. Create a scope with `LinkMode.Block` rooted at `_realRoot` (with `AcceptReducedGuarantees`
     and `Durability = Durability.Relaxed`, so no page is flushed to storage) and open the page with
     `OpenWriteAtomic(relativePath)`, which creates missing folders, refuses any symbolic link or
     junction on the way, deciding on handles walked from the held root, and writes to a temporary
     file next to the page named by FileScope's stable pattern (`.fs-<12 hex>.tmp`). A
     `PathAccessException` with `PathFault.LinkRefused` becomes an `UnauthorizedAccessException`
     that names the page and the link (`PathAccessException.LinkPath`, relative to the output
     folder, or a generic wording when FileScope cannot name it). A real folder at the page path is
     refused here with a `PathAccessException` (an `UnauthorizedAccessException`).
  6. Wrap the stream in a `StreamWriter` (UTF-8 without BOM, `leaveOpen: true`) and return a
     new `FileMarkdownWriter` that owns the stream writer, the stream, and the scope, with a
     callback that adds the relative path to `_writtenFiles` once `Complete` has published the
     page. A page is recorded only once it is published, so a page that could not be opened,
     whose writer was disposed without `Complete` (an emitter that threw partway, in a failed
     run), or whose commit failed is never listed; its earlier content, if any, stays on disk
     unchanged. When a step after the scope was created fails, the stream and the scope are
     disposed and the exception propagates.
- *Postconditions*: the page itself is unchanged until the returned writer completes it;
  `Complete` replaces it with the whole content in one step, disposal without `Complete`
  leaves it unchanged, and a symbolic link, junction, or hard link at the page path is
  replaced, never written through.
- *Throws*: `ArgumentException` when `name` is null, empty, or whitespace, when `name`
  or a `subFolder` segment is not a legal Windows and Linux name, or when the page path
  would leave the output folder; `UnauthorizedAccessException` when a symbolic link or
  junction inside the output folder is on the way to the page or a real folder is at the page
  path; `IOException` or `UnauthorizedAccessException` when a folder or the temporary file cannot
  be created.

**FileMarkdownWriterFactory.WrittenFiles**: Gets the pages published so far.

- *Returns*: `IReadOnlyCollection<string>`, a live read-only view of
  `_writtenFiles`; empty for a new factory.
- *Thread safety*: the factory is not thread-safe. Emitters write their pages
  from one thread, so no locking is needed.

### Error Handling

- Constructor throws `ArgumentException` immediately when `outputDirectory` is
  null, empty, or whitespace, so callers receive a clear error at configuration
  time rather than a deferred I/O failure.
- `CreateMarkdown` throws `ArgumentException` when `name` is null, empty, or
  whitespace so the misuse is immediately attributable.
- `FsPath.ResolveUnder` rejects a page path that resolves outside the output folder,
  preventing directory-traversal vulnerabilities, with a `PathException` (an
  `ArgumentException`).
- Existing folders are reused; missing ones are created by `OpenWriteAtomic`.
- A symbolic link or junction inside the output folder on the way to a page fails that page
  with an `UnauthorizedAccessException` that names it and the link; nothing is written.
- Other I/O exceptions from creating the temporary file (e.g., access-denied, or a file where
  a folder must be) propagate to the caller unchanged, after the scope is disposed.

### Dependencies

- **FileScope** (Shared Package, see *FileScope*) — `Scope.Trusted`, `Scope.Resolve`,
  `FsPath.ResolveUnder`, and `Scope.TryGetRealPath` resolve and contain every page path, and a
  block-mode `Scope.Create` with relaxed durability and `OpenWriteAtomic` opens each page's atomic
  write without passing a link inside the output folder.
- **FileNameRules** — `IsLegalSegment` validates each folder segment and the file name.
- **FileMarkdownWriter** — the writer returned for each page; it commits the atomic write when
  the page is completed and discards it when disposed without completion.

### Callers

- **DotNetGenerator** — injects `FileMarkdownWriterFactory` as the `IMarkdownWriterFactory`
  in production; a test double is substituted in unit tests.
- **CppGenerator** — same injection pattern as DotNetGenerator.
- **VhdlGenerator** — same injection pattern as DotNetGenerator.
- **Program** — constructs `FileMarkdownWriterFactory` from the output folder resolved
  through `Context.Scope` and passes it to the language generator. After the pages are written,
  it passes `WrittenFiles` to `OutputManifest.Update`.
