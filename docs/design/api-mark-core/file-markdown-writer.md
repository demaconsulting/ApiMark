## FileMarkdownWriter

![FileMarkdownWriter Structure](ApiMarkCoreView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

FileMarkdownWriter is the production file-system implementation of `IMarkdownWriter`.
It writes Markdown content to an underlying `StreamWriter` over a FileScope atomic write of the
page (`AtomicWriteStream`), which the factory opened through a block-mode FileScope scope, and
`Complete` commits it, replacing the page in one step, so a reader never sees a partly written page
and the earlier page stays readable until then. A writer disposed without `Complete` (an emitter that threw partway
through the page) publishes nothing, so a failed run never replaces a page with a truncated
one. Instances are created exclusively by `FileMarkdownWriterFactory` and are not directly
constructable by external callers. Each instance owns its `StreamWriter`, the atomic write
stream, and the scope, and releases them in `Complete` or `Dispose`.

### Data Model

`FileMarkdownWriter` is an `internal sealed class` with these private fields:

- `_writer` (`StreamWriter`, private readonly): the underlying stream writer this
  instance writes Markdown content to, created with `leaveOpen: true` over `_stream`.
  Ownership is transferred at construction; the writer is disposed by `Complete` after a
  successful flush.
- `_stream` (FileScope `AtomicWriteStream`, private readonly): the atomic write of the page,
  over a temporary file next to it; committed by `Complete`, and disposed in `Complete` or
  `Dispose` (disposal without a commit removes the temporary file).
- `_scope` (FileScope `Scope`, private readonly): the block-mode scope over the real output
  folder, with relaxed durability, that opened the write; disposed last.
- `_onPublished` (`Action`, private readonly): supplied by the factory and called once the
  page is published, so the factory lists only published pages.
- `_disposed` (`bool`, private): tracks whether `Complete` or `Dispose` has been called, to
  prevent double release and to enforce the use-after-dispose contract.
- `_hasText` (`bool`, private): whether a block has been written; the next block is then
  preceded by the line ending of the previous one and a blank line, and `Complete` ends the page
  with one line ending.
- `LineEnding` (`const char`, private): `\n`, the line ending of every line of every page.

**Page text form** (the same on every operating system):

- Every line ends with `\n`. Each `\r\n` and each lone `\r` in any text a caller passes
  (heading text, code, paragraph text, table cells, link text and path) becomes `\n`
  (`NormalizeLineEndings`). **Design decision**: one line ending everywhere makes a run on
  Windows and a run on Linux write the same bytes, so committed output does not churn and no
  page mixes line endings (text from source files keeps the line endings of the file); `\n` is
  the line ending of Markdown tooling, git (`eol=lf`), and the page list (see *OutputManifest*).
  The conversion is done here, where every page is written, not in each emitter. Only the
  CommonMark line endings are converted; form feed and Unicode line separators are kept.
- Blocks are separated by exactly one blank line, and a page with content ends with exactly one
  `\n` (no trailing blank line); a page without content is an empty file. Line endings at the
  start and end of a block's text are dropped, so a block of only line endings writes nothing.
  Line endings inside a block (the lines of a code block or a multi-line paragraph) are kept.
- An empty table cell, or one of only white space, is written as `| |`, a single space between
  its pipes. **Design decision**: the tables use the compact style (one space each side of a
  cell's text); an empty cell with that padding (`|  |`) is in neither the compact nor the
  aligned style and fails table linting. A single space keeps the table compact and lint-clean
  without a placeholder that a reader, or an AI agent, could take for a value (an em dash in a
  Default column, for example). Emitters that want a placeholder pass it as the cell text.

### Key Methods

**FileMarkdownWriter.WriteHeading(int level, string text)**: Writes an ATX Markdown
heading at the specified level.

- *Parameters*: `int level` — heading level in the range 1–6. `string text` — heading
  text to display.
- *Algorithm*: Writes a string of `level` `#` characters followed by a space and
  `text`, as one block (see *Page text form*).
- *Throws*: `ObjectDisposedException` if disposed. `ArgumentOutOfRangeException`
  if `level` is less than 1 or greater than 6.

**FileMarkdownWriter.WriteSignature(string language, string code)**: Writes a fenced
code block representing an API signature.

- *Parameters*: `string language` — language identifier for the fence label.
  `string code` — signature text.
- *Algorithm*: Writes `` ``` ``language``, then `code`, then ` ``` `, as one block.
- *Throws*: `ObjectDisposedException` if disposed.

**FileMarkdownWriter.WriteParagraph(string text)**: Writes a prose paragraph.

- *Parameters*: `string text` — paragraph body.
- *Algorithm*: Writes `text` as one block; the blank line after it closes the Markdown
  paragraph.
- *Throws*: `ObjectDisposedException` if disposed.

**FileMarkdownWriter.WriteTable(string[] headers, IEnumerable<string[]> rows)**: Writes
a pipe-delimited GFM table.

- *Parameters*: `string[] headers` — column header labels. `IEnumerable<string[]> rows`
  — data rows; each row must have the same number of cells as `headers`.
- *Algorithm*: Writes the header row, a separator row of `---` cells, and each data row,
  all using pipe delimiters, as one block. Pipe characters in header and cell values are
  escaped as `\|`, and an empty or white-space cell is written as `| |` (see *Page text form*).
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
- *Algorithm*: Writes `[text](relativePath)` as one block.
- *Throws*: `ObjectDisposedException` if disposed.

**FileMarkdownWriter.Complete()**: Writes pending content, publishes the page in one step,
and releases the underlying `StreamWriter`, the atomic write, and the scope.

- *Algorithm*: Throws `ObjectDisposedException` when `_disposed` is already true. Otherwise
  sets `_disposed = true` and, inside `using` blocks over `_scope` and `_stream`, writes the final
  `\n` of the last block when `_hasText` is set, calls
  `_writer.Flush()` (the text reaches the atomic write), disposes `_writer` (which leaves the
  stream open), and calls `_stream.Commit()`, which replaces the page with the temporary file in
  one step, with no flush to storage (relaxed durability). A symbolic link, junction, or hard link
  at the page path is replaced as a name by the commit, never written through. On any failure the
  `using` blocks dispose the stream without a commit, which removes the temporary file, and the
  exception propagates; the writer is not disposed after a failed flush, because its final flush
  would replace the failure with a second error. After a successful commit it calls `_onPublished`.
- *Postconditions*: the page holds all of the content written; a symbolic link, junction,
  or hard link at the page path was replaced, never written through. The writer is released
  whether or not the page is published, so the following `Dispose` does nothing.
- *Throws*: `IOException` or `UnauthorizedAccessException` when the content cannot be
  written or the page cannot be replaced (for example a full disk, a real folder put at the page
  path after the writer was created, or a read-only page on Windows), and a FileScope
  `PathException` with `PathFault.Changed` when another writer replaced the page during the
  commit (Linux and macOS); the temporary file is removed, the earlier page is left as it was, and
  the page is not reported as published.

**FileMarkdownWriter.Dispose()**: Releases the writer; without an earlier `Complete`,
discards the page.

- *Algorithm*: If `_disposed` is already true (after `Complete` or an earlier `Dispose`),
  returns immediately. Otherwise sets `_disposed = true`, disposes `_stream` without a commit,
  which removes the temporary file (best effort, never throwing), and disposes `_scope`. `_writer`
  is not disposed on this path: its final flush would write into a write that is being discarded,
  could fail for a full disk while an exception is already unwinding, and the writer holds no
  handle of its own (`leaveOpen: true`).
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
- I/O exceptions from `_writer` writes and from the commit propagate to the caller unchanged.
- An exception thrown by the emitter between opening and completing the page reaches
  `Dispose` through the `using` block, which discards the page; the earlier page is kept.

### Dependencies

- **FileScope** (Shared Package, see *FileScope*) — the `AtomicWriteStream` of the page, whose
  `Commit` replaces the page in one step and whose disposal without a commit removes the temporary
  file, and the block-mode `Scope` that opened it; both are owned and disposed here.
- `System.IO.StreamWriter` is a BCL type and is not tracked as a separate software item.

### Callers

- **FileMarkdownWriterFactory** — the only creator of `FileMarkdownWriter` instances.
  Opens the atomic write through a block-mode scope, constructs a `StreamWriter` over it
  configured for UTF-8 without BOM, wraps them in a new `FileMarkdownWriter` with a callback
  that lists the page once it is published, and returns it as `IMarkdownWriter`.
- **Emitters** (through `IMarkdownWriter`) — call `Complete` at the end of each page and
  dispose the writer with a `using` declaration.
