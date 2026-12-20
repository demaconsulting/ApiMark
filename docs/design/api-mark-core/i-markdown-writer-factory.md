## IMarkdownWriterFactory

![IMarkdownWriterFactory Structure](ApiMarkCoreView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

This document covers the `IMarkdownWriterFactory` interface contract and the
`FileMarkdownWriterFactory` concrete implementation.

IMarkdownWriterFactory is the factory contract for creating per-file Markdown
writers. It is passed to `IApiEmitter.Emit` so that language generators
can open individual output files without knowing where or how those files are
stored. The file-system implementation (`FileMarkdownWriterFactory`) writes to
disk; test doubles capture writes in memory.

### Data Model

`IMarkdownWriterFactory` is an interface with no fields or properties of its own.
`FileMarkdownWriterFactory` holds one private field:

- `_outputDirectory: string` — absolute or relative path to the root output directory,
  set during construction and immutable thereafter. The directory need not exist at
  construction time; it is created on the first `CreateMarkdown` call.

### Key Methods

**IMarkdownWriterFactory.CreateMarkdown**: Creates a writer for a single output file.

- *Parameters*: `string subFolder` — subfolder path relative to the output root;
  pass an empty string for a root-level file. `string name` — file name without
  extension.
- *Preconditions*: `name` must not be null, empty, or whitespace.
- *Returns*: `IMarkdownWriter` — a new writer positioned at the start of the file.
- *Postconditions*: The output directory (including any subFolder) is created if
  it does not exist. The returned writer is ready for write calls. The caller calls
  `Complete` once the page is finished and is responsible for disposing the returned
  writer.

**FileMarkdownWriterFactory constructor**: Initializes the file-system factory.

- *Parameters*: `string outputDirectory` — absolute or relative path to the root
  output directory.
- *Preconditions*: `outputDirectory` must not be null, empty, or whitespace.
- *Postconditions*: `_outputDirectory` is stored; the directory is not created at
  construction time.
- *Throws*: `ArgumentException` when `outputDirectory` is null, empty, or whitespace.

**FileMarkdownWriterFactory.CreateMarkdown**: Resolves `{subFolder}/{name}.md` under
`_outputDirectory` with FileScope's `FsPath.ResolveUnder` (path-traversal checked), opens an
atomic write of the page through a block-mode FileScope scope with relaxed durability
(`OpenWriteAtomic`, which creates the missing folders and refuses a link inside the output folder),
and wraps a UTF-8 `StreamWriter` over it in a `FileMarkdownWriter`, which commits it, replacing the
page in one step, when it is completed and discards it when disposed without completion.

### Error Handling

`IMarkdownWriterFactory` itself defines no error-handling contract; it is an
interface. `FileMarkdownWriterFactory` handles errors as follows:

- **Constructor**: throws `ArgumentException` when `outputDirectory` is null,
  empty, or whitespace so that callers receive a clear diagnostic rather than an
  obscure I/O failure at file-creation time.
- **CreateMarkdown**: throws `ArgumentException` when `name` is null, empty, or
  whitespace. The page path is resolved via `FsPath.ResolveUnder`; if
  `subFolder` or `name` resolves outside the output root (e.g. via `../` traversal
  or a rooted path), an `ArgumentException` is thrown. A link inside the output folder on
  the way to the page gives an `UnauthorizedAccessException` that names the page and the link. Other I/O
  exceptions from opening the write (for example,
  `UnauthorizedAccessException` when the output root is not writable) are propagated
  to the caller unchanged.

### Dependencies

The `IMarkdownWriterFactory` interface itself has no dependencies; the following apply to `FileMarkdownWriterFactory`:

| Dependency | Role |
| --- | --- |
| `FileScope` (Shared Package) | Keeps the page path inside the output root and writes the page atomically |
| `FileMarkdownWriter` | Constructed and returned as the concrete writer for each output file |

### Callers

- **DotNetGenerator** — receives an IMarkdownWriterFactory passed to `IApiEmitter.Emit`
  and calls CreateMarkdown once per output file produced during generation.
- **CppGenerator** — receives an IMarkdownWriterFactory passed to `IApiEmitter.Emit`
  and calls CreateMarkdown once per output file produced during generation.
- **VhdlGenerator** — receives an IMarkdownWriterFactory passed to `IApiEmitter.Emit`
  and calls CreateMarkdown once per output file produced during generation.
- **ApiMarkTask** — spawns ApiMark.Tool as a child process, within which Program
  creates the `FileMarkdownWriterFactory`. ApiMarkTask does not use IMarkdownWriterFactory
  directly.
- **Program** — constructs a `FileMarkdownWriterFactory(outputDirectory)` from CLI
  options and passes it to `IApiEmitter.Emit`.
