## IMarkdownWriter

![IMarkdownWriter Structure](ApiMarkCoreView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

IMarkdownWriter is the per-file Markdown writing contract. It is obtained from
IMarkdownWriterFactory.CreateMarkdown and used by language generators to append
structured content to a single output file. Callers invoke write methods in
document order, call `Complete` once the page is finished, and dispose the writer
(with a `using` declaration). Only a completed page is published: a writer disposed
without `Complete`, for example while an exception unwinds out of the emitter,
discards what was written and leaves any earlier file at the path unchanged.

### Data Model

`IMarkdownWriter` is an interface with no fields or properties of its own. The file-system
implementation, `FileMarkdownWriter`, holds:

- `_writer` (`StreamWriter`, read-only): the underlying stream writer opened over the atomic write
  of the page; ownership transfers to `FileMarkdownWriter` on construction and is disposed when
  the page is completed.
- `_disposed` (`bool`): tracks whether `Complete` or `Dispose` has been called; prevents double
  release and guards each write method against use-after-dispose.

### Key Methods

**IMarkdownWriter.WriteHeading**: Writes a Markdown heading at the specified depth.

- *Parameters*: `int level` — heading depth (1–6); `string text` — heading text.
- *Returns*: `void`
- *Preconditions*: `level` must be between 1 and 6 inclusive; `text` must not be
  null or empty.
- *Postconditions*: A Markdown heading line (`# text` through `###### text`) is
  appended to the current output file.

**IMarkdownWriter.WriteSignature**: Writes a code-fenced API signature block.

- *Parameters*: `string language` — fence language tag (e.g. `csharp`);
  `string code` — the formatted signature text.
- *Returns*: `void`
- *Preconditions*: `language` and `code` must not be null.
- *Postconditions*: A fenced code block is appended to the current output file.

**IMarkdownWriter.WriteParagraph**: Writes a prose paragraph.

- *Parameters*: `string text` — paragraph content.
- *Returns*: `void`
- *Preconditions*: `text` must not be null.
- *Postconditions*: A blank-line-delimited paragraph is appended to the current
  output file.

**IMarkdownWriter.WriteTable**: Writes a Markdown table.

- *Parameters*: `string[] headers` — column header labels;
  `IEnumerable<string[]> rows` — row data, each inner array containing one cell
  per column.
- *Returns*: `void`
- *Preconditions*: `headers` must not be null and must contain at least one element;
  `rows` must not be null; each row must contain the same number of elements as
  `headers`; no element in `headers` or any row may be null.
- *Postconditions*: A pipe-delimited Markdown table is appended to the current
  output file. Literal pipe characters (`|`) in cell content are escaped as `\|`.

**IMarkdownWriter.WriteCodeBlock**: Writes a fenced code example block.

- *Parameters*: `string language` — fence language tag; `string code` — code text.
- *Returns*: `void`
- *Preconditions*: `language` and `code` must not be null.
- *Postconditions*: A fenced code block is appended to the current output file.

**IMarkdownWriter.WriteLink**: Writes a relative navigation link to another documentation file.

- *Parameters*: `string text` — display label; `string relativePath` — path to the
  linked file relative to the current output file.
- *Returns*: `void`
- *Preconditions*: `text` must not be null or empty; `relativePath` must not be null.
- *Postconditions*: A Markdown inline link of the form `[text](relativePath)` is
  appended to the current output file.

**IMarkdownWriter.Complete**: Marks the page as finished and publishes it.

- *Returns*: `void`
- *Preconditions*: the writer has not been completed or disposed; called once, after the
  last write, on every path that finishes the page (including early returns).
- *Postconditions*: All content is published as the output file; the writer is released and
  must not be used again; the following `Dispose` does nothing.

**IMarkdownWriter.Dispose** (from IDisposable): Releases the writer.

- *Postconditions*: The writer is released and must not be used after disposal. Without an
  earlier `Complete`, nothing written is published and any earlier file at the path is
  unchanged.

### Error Handling

`IMarkdownWriter` itself defines no error-handling contract; it is an interface.

Implementations must throw `ArgumentNullException` or `ArgumentException` when
required preconditions are violated (null arguments, empty heading text, out-of-range
heading level, mismatched row length, or an empty headers array).

`FileMarkdownWriter` does not catch I/O errors. Any `IOException` raised by the
underlying `StreamWriter` (for example, if the output directory is not writable or
the disk is full) propagates directly to the caller. Callers are responsible for
ensuring the output path is accessible before requesting a writer from
`FileMarkdownWriterFactory`.

Each write method and `Complete` guard against use-after-dispose by calling
`ObjectDisposedException.ThrowIf` at the start of the method body; any call made
after `Complete` or `Dispose` throws `ObjectDisposedException`.

### Dependencies

N/A - IMarkdownWriter is an interface defined in ApiMarkCore; it has no dependencies
on other units, OTS items, or shared packages.

### Callers

- **DotNetGenerator** — calls IMarkdownWriter write methods to emit Markdown content
  for each type and member discovered in the assembly. Writers are obtained from
  the IMarkdownWriterFactory passed to `IApiEmitter.Emit`, completed once each
  file is fully written, and disposed by a `using` declaration.
- **CppGenerator** — calls IMarkdownWriter write methods to emit Markdown content
  for each namespace, type, and member discovered in the public headers. Writers
  are obtained from the IMarkdownWriterFactory passed to `IApiEmitter.Emit`,
  completed once each file is fully written, and disposed by a `using` declaration.
- **VhdlGenerator** — calls IMarkdownWriter write methods to emit Markdown content
  for each entity and package discovered in the VHDL source files. Writers are
  obtained from the IMarkdownWriterFactory passed to `IApiEmitter.Emit`,
  completed once each file is fully written, and disposed by a `using` declaration.
