## FileMarkdownWriter

![FileMarkdownWriter Structure](ApiMarkCoreView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

FileMarkdownWriter is the production file-system implementation of `IMarkdownWriter`.
It writes Markdown content to an underlying `StreamWriter` over a FileScope atomic write of
the page: the content goes to a temporary file next to the page, and disposal publishes it as
the page in one step, so a reader never sees a partly written page and the earlier page stays
readable until then. Instances are created exclusively by `FileMarkdownWriterFactory` and are
not directly constructable by external callers. Each instance owns its `StreamWriter`, the
atomic stream, and the trusted scope it was opened through, and commits and closes them on
disposal.

### Data Model

`FileMarkdownWriter` is an `internal sealed class` with four private fields:

- `_writer` (`StreamWriter`, private readonly): the underlying stream writer this
  instance writes Markdown content to, created with `leaveOpen: true` over `_stream`.
  Ownership is transferred at construction; the writer is disposed when this instance
  is disposed after a successful commit.
- `_stream` (FileScope `AtomicWriteStream`, private readonly): the atomic write of the
  page; committed on dispose, discarded when not committed.
- `_scope` (FileScope `Scope`, private readonly): the trusted scope `_stream` was opened
  through; disposed last.
- `_disposed` (`bool`, private): tracks whether `Dispose` has been called, to
  prevent double-disposal and to enforce the use-after-dispose contract.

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

**FileMarkdownWriter.Dispose()**: Writes pending content, publishes the page in one step,
and releases the underlying `StreamWriter`, the atomic write, and their file handles.

- *Algorithm*: If `_disposed` is already true, returns immediately (no-op). Otherwise
  sets `_disposed = true`, calls `_writer.Flush()` (the text reaches the temporary file),
  and calls `_stream.Commit()`, which flushes the content to storage and replaces the page
  with it in one step. Then, in a `finally` block, it disposes `_writer` (only after a
  successful commit: after a failed commit the stream is already closed and the writer
  holds no text, so its final flush would replace the failure with an
  `ObjectDisposedException`), `_stream` (which discards an uncommitted write), and `_scope`.
- *Postconditions*: the page holds all of the content written; a symbolic link, junction,
  or hard link at the page path was replaced, never written through. A writer disposed while
  an exception unwinds still publishes what was written so far, as a truncated file did
  before atomic writes.
- *Throws*: `IOException` or `UnauthorizedAccessException` when the content cannot be
  flushed or the page cannot be replaced (for example a full disk, or a read-only page on
  Windows); the temporary file is removed and the earlier page is left as it was.
- Safe to call multiple times; subsequent calls after the first are no-ops.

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
- `Dispose` guards against double-disposal by checking `_disposed` before touching
  `_writer`, because `StreamWriter` is not resilient to multiple dispose calls.
- I/O exceptions from `_writer` writes and from the commit propagate to the caller unchanged.

### Dependencies

- **FileScope** (Shared Package, see *FileScope*) — `AtomicWriteStream.Commit` publishes the
  page in one step; the `Scope` that opened the stream is owned and disposed here.
- `System.IO.StreamWriter` is a BCL type and is not tracked as a separate software item.

### Callers

- **FileMarkdownWriterFactory** — the only creator of `FileMarkdownWriter` instances.
  Opens the atomic write through a trusted scope, constructs a `StreamWriter` over it
  configured for UTF-8 without BOM, wraps the three in a new `FileMarkdownWriter`, and
  returns it as `IMarkdownWriter` to the caller.
