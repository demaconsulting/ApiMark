## FileMarkdownWriter

![FileMarkdownWriter Structure](ApiMarkCoreView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

FileMarkdownWriter is the production file-system implementation of `IMarkdownWriter`.
It writes Markdown content to an underlying `StreamWriter` over a temporary file next to the
page, which the factory created through a block-mode FileScope scope, and `Complete` renames it
over the page in one step, so a reader never sees a partly written page and the earlier page
stays readable until then. A writer disposed without `Complete` (an emitter that threw partway
through the page) publishes nothing, so a failed run never replaces a page with a truncated
one. Instances are created exclusively by `FileMarkdownWriterFactory` and are not directly
constructable by external callers. Each instance owns its `StreamWriter`, the stream of the
temporary file, and the scope, and releases them in `Complete` or `Dispose`.

### Data Model

`FileMarkdownWriter` is an `internal sealed class` with these private fields:

- `_writer` (`StreamWriter`, private readonly): the underlying stream writer this
  instance writes Markdown content to, created with `leaveOpen: true` over `_stream`.
  Ownership is transferred at construction; the writer is disposed by `Complete` after a
  successful flush.
- `_stream` (`Stream`, private readonly): the newly created temporary file; closed before
  the rename, or when the page is discarded.
- `_scope` (FileScope `Scope`, private readonly): the block-mode scope over the real output
  folder that created the temporary file; used to remove the temporary file or a link at the
  page path, and disposed last.
- `_realRoot`, `_temporary`, `_page` (`string`, private readonly): the real path of the
  output folder, and the temporary file and the page relative to it.
- `_onPublished` (`Action`, private readonly): supplied by the factory and called once the
  page is published, so the factory lists only published pages.
- `_disposed` (`bool`, private): tracks whether `Complete` or `Dispose` has been called, to
  prevent double release and to enforce the use-after-dispose contract.

### Key Methods

**FileMarkdownWriter.WriteHeading(int level, string text)**: Writes an ATX Markdown
heading at the specified level.

- *Parameters*: `int level` — heading level in the range 1–6. `string text` — heading
  text to display.
- *Algorithm*: Writes a string of `level` `#` characters followed by a space and
  `text`, then emits a blank line to separate the heading from the next block.
- *Throws*: `ObjectDisposedException` if disposed. `ArgumentOutOfRangeException`
  if `level` is less than 1 or greater than 6.

**FileMarkdownWriter.WriteSignature(string language, string code)**: Writes a fenced
code block representing an API signature.

- *Parameters*: `string language` — language identifier for the fence label.
  `string code` — signature text.
- *Algorithm*: Writes `` ``` ``language``, then `code`, then ` ``` `, then a blank line.
- *Throws*: `ObjectDisposedException` if disposed.

**FileMarkdownWriter.WriteParagraph(string text)**: Writes a prose paragraph.

- *Parameters*: `string text` — paragraph body.
- *Algorithm*: Writes `text` followed by a blank line to close the Markdown paragraph.
- *Throws*: `ObjectDisposedException` if disposed.

**FileMarkdownWriter.WriteTable(string[] headers, IEnumerable<string[]> rows)**: Writes
a pipe-delimited GFM table.

- *Parameters*: `string[] headers` — column header labels. `IEnumerable<string[]> rows`
  — data rows; each row must have the same number of cells as `headers`.
- *Algorithm*: Writes the header row, a separator row of `---` cells, and each data row,
  all using pipe delimiters. Pipe characters in header and cell values are escaped as `\|`.
  Emits a blank line after the last row.
- *Throws*: `ObjectDisposedException` if disposed.

**FileMarkdownWriter.WriteCodeBlock(string language, string code)**: Writes a fenced
code block containing a usage example.

- *Algorithm*: Delegates to `WriteSignature` — the two methods produce identical output;
  the distinction exists at the API level for semantic clarity.
- *Throws*: `ObjectDisposedException` if disposed.

**FileMarkdownWriter.WriteLink(string text, string relativePath)**: Writes an inline
Markdown navigation link.

- *Parameters*: `string text` — visible link label. `string relativePath` — relative
  path to the target file, written verbatim into the link href.
- *Algorithm*: Writes `[text](relativePath)` followed by a blank line.
- *Throws*: `ObjectDisposedException` if disposed.

**FileMarkdownWriter.Complete()**: Writes pending content, publishes the page in one step,
and releases the underlying `StreamWriter`, the temporary file, and the scope.

- *Algorithm*: Throws `ObjectDisposedException` when `_disposed` is already true. Otherwise
  sets `_disposed = true` and, inside a `using` over `_scope`, calls `_writer.Flush()` (the
  text reaches the temporary file), disposes `_writer` and `_stream` (closing the file, with no
  flush to storage), and renames the temporary file over the page with `File.Move(..., overwrite:
  true)`. On Windows a folder link (junction or folder symbolic link) at the page path makes the
  rename fail; then, only when the block scope's `TryGetInfo` reports `PathFault.LinkRefused`
  for the page, `TryDelete` removes that link as a name and the rename is tried once more. On any
  failure, the stream is closed, the temporary file is removed with `TryDelete`, and the
  exception propagates; the writer is not disposed after a failed flush, because its final
  flush would replace the failure with a second error. After a successful rename it calls
  `_onPublished`.
- *Postconditions*: the page holds all of the content written; a symbolic link, junction,
  or hard link at the page path was replaced, never written through. The writer is released
  whether or not the page is published, so the following `Dispose` does nothing.
- *Throws*: `IOException` or `UnauthorizedAccessException` when the content cannot be
  written or the page cannot be replaced (for example a full disk, a real folder at the page
  path, or a read-only page on Windows); the temporary file is removed, the earlier page is
  left as it was, and the page is not reported as published.
- *Residual window*: the rename finds the page's folder by name (FileScope has no rename), so a
  folder swapped for a link after the temporary file was created is followed; the rename then
  fails unless the link's target holds a file with the temporary file's random name.

**FileMarkdownWriter.Dispose()**: Releases the writer; without an earlier `Complete`,
discards the page.

- *Algorithm*: If `_disposed` is already true (after `Complete` or an earlier `Dispose`),
  returns immediately. Otherwise sets `_disposed = true`, closes `_stream`, removes the
  temporary file with the block scope's `TryDelete` (best effort, never throwing), and
  disposes `_scope`. `_writer` is not disposed on this path: its final flush would write into
  a file that is being discarded, could fail for a full disk while an exception is already
  unwinding, and the writer holds no handle of its own (`leaveOpen: true`).
- *Postconditions*: without `Complete`, nothing was published: an earlier page at the path
  keeps its content byte for byte and no temporary file is left.
- Never throws; safe to call multiple times.

### Error Handling

- All write methods call `ObjectDisposedException.ThrowIf(_disposed, this)` at entry
  so that use-after-dispose is detected immediately and attributed to the correct call site.
- `WriteHeading` validates the level range using `ArgumentOutOfRangeException.ThrowIfNegativeOrZero`
  and `ArgumentOutOfRangeException.ThrowIfGreaterThan(level, 6)`. Values below 1 and above 6 are
  not valid ATX heading levels in CommonMark.
- `WriteSignature`, `WriteParagraph`, `WriteCodeBlock`, and `WriteLink` call
  `ArgumentNullException.ThrowIfNull` on every string parameter immediately after the
  disposed guard. `WriteTable` guards both `headers` and `rows` with
  `ArgumentNullException.ThrowIfNull`. Rejecting nulls at the API boundary surfaces
  caller defects with a clear diagnostic rather than a deferred `NullReferenceException`
  buried in rendering logic.
- `Complete` and `Dispose` guard against double release by checking `_disposed` before
  touching `_writer`, because `StreamWriter` is not resilient to multiple dispose calls.
- I/O exceptions from `_writer` writes and from the rename propagate to the caller unchanged.
- An exception thrown by the emitter between opening and completing the page reaches
  `Dispose` through the `using` block, which discards the page; the earlier page is kept.

### Dependencies

- **FileScope** (Shared Package, see *FileScope*) — the block-mode `Scope` that created the
  temporary file removes it (`TryDelete`) when the page is discarded, and removes a folder link
  at the page path (`TryGetInfo`, `TryDelete`); it is owned and disposed here. The rename itself
  is `System.IO.File.Move`.
- `System.IO.StreamWriter` is a BCL type and is not tracked as a separate software item.

### Callers

- **FileMarkdownWriterFactory** — the only creator of `FileMarkdownWriter` instances.
  Creates the temporary file through a block-mode scope, constructs a `StreamWriter` over it
  configured for UTF-8 without BOM, wraps them in a new `FileMarkdownWriter` with a callback
  that lists the page once it is published, and returns it as `IMarkdownWriter`.
- **Emitters** (through `IMarkdownWriter`) — call `Complete` at the end of each page and
  dispose the writer with a `using` declaration.
