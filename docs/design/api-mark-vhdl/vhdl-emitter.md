## VhdlEmitter

![VhdlEmitter Structure](ApiMarkVhdlView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

VhdlEmitter implements `IApiEmitter`, validates the mandatory `factory` argument,
and dispatches to `VhdlEmitterGradualDisclosure` or `VhdlEmitterSingleFile` based
on `config.Format`. It also holds shared constants and helpers used by both
format-specific emitters.

### Data Model

**VhdlEmitter** (internal sealed class):

- `_options`: `VhdlGeneratorOptions` — generator options forwarded from `VhdlGenerator`.
- `_fileModels`: `IReadOnlyList<VhdlFileModel>` — all parsed file models to emit.
- `DescriptionColumnHeader`: `internal const string` — `"Description"`; column header
  shared by both format-specific emitters.
- `NoDescriptionPlaceholder`: `internal const string` — `"*No description provided.*"`;
  cell text used when no summary is available.
- `TestsHeading`: `internal const string` — `"Tests"`; heading of the list of `@test`
  descriptions written by `WriteTests`.
- `ObjectClassKeywords`: `private static readonly HashSet<string>` — set of VHDL
  object-class keywords (`SIGNAL`, `VARIABLE`, `CONSTANT`, `FILE`) stripped from
  parameter modes by `FormatParamType`.
- `Options`: `VhdlGeneratorOptions` property (internal get) — exposes `_options` to
  format-specific emitters.

### Key Methods

**VhdlEmitter constructor**: Stores options and file models.

- *Parameters*: `VhdlGeneratorOptions options`, `IReadOnlyList<VhdlFileModel> fileModels`.
- *Returns*: a configured `VhdlEmitter` instance.

**VhdlEmitter.Emit** (implements `IApiEmitter`): Dispatches to the appropriate
format-specific emitter.

- *Parameters*: `IMarkdownWriterFactory factory` — must not be null; `EmitConfig config`
  — includes `Format` (`GradualDisclosure` or `SingleFile`) and `HeadingDepth`;
  `IContext context` — logging channel.
- *Returns*: `void`.
- *Preconditions*: `factory` is not null.
- *Postconditions*: all Markdown output files have been written via `factory`.
- *Algorithm*: validates `factory` is not null (throws `ArgumentNullException`);
  returns immediately without writing any output when `_fileModels.Count == 0`;
  when `config.Format == OutputFormat.SingleFile`, delegates to
  `new VhdlEmitterSingleFile(this, _fileModels).Emit(factory, config, context)`;
  otherwise delegates to
  `new VhdlEmitterGradualDisclosure(this, _fileModels).Emit(factory, config, context)`.

**VhdlEmitter.GetSummary** (internal static): Safely extracts the summary text from
an optional doc comment.

- *Parameters*: `VhdlDocComment? doc` — may be null.
- *Returns*: `string?` — `doc.Summary` when `doc` is non-null and `Summary` is
  non-empty; otherwise `null`.

**VhdlEmitter.FormatParamType** (internal static): Formats a subprogram parameter's
type string for display in the parameters table.

- *Parameters*: `VhdlParamDecl param`.
- *Returns*: `string` — object-class keywords (`SIGNAL`, `VARIABLE`, `CONSTANT`,
  `FILE`) are stripped; direction keywords (`IN`, `OUT`, `INOUT`, `BUFFER`) are
  prepended to the type name (e.g. `OUT STD_LOGIC`); bare type names are returned
  as-is.

**VhdlEmitter.WriteTests** (internal static): Writes the Tests section shared by both
format-specific emitters for entities, packages, and subprograms.

- *Parameters*: `IMarkdownWriter writer`, `VhdlDocComment? doc` — may be null; `int level` —
  heading level of the Tests heading.
- *Returns*: `void`.
- *Algorithm*: when `doc` is null or `doc.Tests` is empty, writes nothing. Otherwise writes
  the heading `TestsHeading` at `level`, then one paragraph holding one `- {description}`
  line per test, joined with `\n`, in source order (a Markdown bulleted list).
- Other items (ports, generics, architectures, types, constants, components) never get a
  Tests section: their `@test` descriptions are parsed but not written.

**VhdlEmitter.WriteTestsParagraph** (internal static): Writes the tests of a single-file
subprogram, whose heading is the deepest heading, without a heading.

- *Parameters*: `IMarkdownWriter writer`, `VhdlDocComment? doc` — may be null.
- *Returns*: `void`.
- *Algorithm*: when `doc` is null or `doc.Tests` is empty, writes nothing. Otherwise writes
  the paragraph `**Tests:**`, then the same bulleted-list paragraph as `WriteTests`.

**VhdlEmitter.WriteFileDescription** (internal static): Writes the file-level description
shared by both format-specific emitters for every entity and package of a file.

- *Parameters*: `IMarkdownWriter writer`, `VhdlDocComment? fileDoc` — the file's `@file`
  doc, may be null; `string fileName` — base name of the source file.
- *Returns*: `void`.
- *Algorithm*: when `fileDoc` is null or has no summary, writes nothing. Otherwise writes
  the paragraph ``File `{fileName}`: {summary}``, with the file name as a code span
  (`MarkdownEscaper.CodeSpan`), and, when present, the details as a second paragraph.

**VhdlEmitter.FormatArchitectureInternals** (internal static): Formats the documented
internals of an architecture.

- *Parameters*: `VhdlArchitectureDecl arch`.
- *Returns*: `string?` — a Markdown bulleted list (lines joined with `\n`), or `null` when
  no internal has a non-empty summary.
- *Algorithm*: takes the types, constants, signals, and processes with a summary, in that
  order and each in source order, one line each:
  ``- **{name}** (type `{definition}`): {summary}``,
  ``- **{name}** (constant `{type}` = `{value}`): {summary}``,
  ``- **{name}** (signal `{type}` = `{value}`): {summary}`` (the `= ...` part only when a
  value is declared), and `- **{label}** (process): {summary}`. Runs of whitespace in the
  code texts are collapsed to one space so that each item stays on one line. The names and
  labels are escaped with `MarkdownEscaper.Escape`, so the extended identifier `\st*\` is
  written `**\\st\*\\**`, and the code texts are code spans (`MarkdownEscaper.CodeSpan`), whose
  fence the text cannot close. Internals without a summary are implementation detail and are
  left out; their details are not written.

**VhdlEmitter.IdentifiersEqual** (internal static): Returns whether two identifiers are the
same VHDL name.

- *Parameters*: `string a`, `string b` — identifiers as written.
- *Returns*: `bool`.
- *Algorithm*: IEEE 1076-2008 makes basic identifiers case-insensitive and extended identifiers
  (written between backslashes) case-sensitive and distinct from every basic identifier. So when
  either identifier starts with `\`, the two are compared exactly (ordinal comparison); otherwise they are compared
  ignoring case. `Counter` equals `COUNTER`, `\Bus\` differs from `\bus\`, and `\bus\` differs
  from `bus`. Both format-specific emitters use it to find the architectures of an entity and the
  `@param` description of each subprogram parameter.

**VhdlNames** (internal): Builds the `SymbolNameRegistry` for the parsed model. Every entity, package and
subprogram page name comes from it and is escaped exactly once; reserved device names (for example `aux`) get a
`_` suffix. `api` is reserved for the index page. An entity and a package with the same name, and names that differ
only in case (VHDL identifiers are case-insensitive), are resolved up front: the entity keeps the plain name and
the other receives `-N` as a last resort. Each subprogram overload gets its own page (`Add`, `Add-2`).
See `docs/design/api-mark-core/file-naming-rules.md`.

### Error Handling

- `ArgumentNullException` — thrown by `Emit` when `factory` is null.
- Exceptions from `VhdlEmitterGradualDisclosure` or `VhdlEmitterSingleFile` propagate
  to the caller without wrapping.

### Dependencies

- **IApiEmitter** (ApiMarkCore) — the interface this class implements.
- **IMarkdownWriterFactory** (ApiMarkCore) — received through `Emit`; passed to
  format-specific emitters.
- **VhdlEmitterGradualDisclosure** (internal) — instantiated and called when
  `config.Format` is `GradualDisclosure`.
- **VhdlEmitterSingleFile** (internal) — instantiated and called when
  `config.Format` is `SingleFile`.
- **MarkdownEscaper** (ApiMarkCore) — escapes the names of architecture internals and builds
  the code spans of their code texts and of file names; the unit tests use the real escaper.
- **VhdlAstModel** (internal) — consumes `VhdlFileModel`, `VhdlEntityDecl`,
  `VhdlArchitectureDecl` (with its internals: `VhdlTypeDecl`, `VhdlConstantDecl`,
  `VhdlSignalDecl`, `VhdlProcessDecl`), `VhdlPackageDecl`, and `VhdlDocComment` record types.

### Callers

- **VhdlGenerator** — constructs a `VhdlEmitter` in `Parse` and returns it to the
  caller as `IApiEmitter`.
