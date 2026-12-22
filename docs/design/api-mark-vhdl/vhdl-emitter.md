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
  left out. The list is deliberately compact, one line per internal: only the summary is written, never
  the details or the `@param`, `@return`, and `@test` text, of an internal or a method. Subprogram
  declarations and bodies of an architecture are not parsed, so they are never listed.
- A documented protected type shows `protected` as its definition instead of its whole declaration, and is
  followed by one nested item, indented by two spaces, per documented method, in source order:
  `- **{label}** (procedure): {summary}` or `- **{label}** (function): {summary}`, where the label comes
  from `BuildSubprogramLabels` over the methods of the type. Like the other internals, a method shows no
  signature, parameters table, or return value; those are written only for the protected types of a
  package (see `WritePackageMembers`). Undocumented methods are left out like the other internals.

**VhdlEmitter.GetKindText** (internal static): Returns the kind label of a subprogram, `Function` or
`Procedure`, shared by every entry, page attribution, and method label of both formats.

- *Parameters*: `VhdlSubprogramKind kind`.
- *Returns*: `string`.

**VhdlEmitter.BuildOverloadLabel** (internal static): Builds the label that tells an overloaded subprogram
apart from the other subprograms of the same name.

- *Parameters*: `VhdlSubprogramDecl subprogram`.
- *Returns*: `string` — the unescaped label `{name}({type}, {type}, ...)`, followed by ` return {type}` for a
  function, such as `log(string, natural)` or `to_slv(integer) return std_logic_vector`.
- *Algorithm*: VHDL tells overloads apart by their parameter and result type profile (IEEE 1076-2008 section
  4.5.1), so the label lists exactly those types, as written and in parameter order: the
  `VhdlSubprogramDecl.ParameterTypes` (file parameters included; modes, object classes, names, and default
  values left out) and, for a function, the return type, because functions may be overloaded on their return
  type alone. Runs of whitespace in the types are collapsed to one space. A model built without
  `ParameterTypes` falls back to the types of `Parameters`. This is the form of the C++ emitter's overload
  labels, with the VHDL `return` clause added.

**VhdlEmitter.BuildSubprogramLabels** (internal static): Builds the label of each subprogram of one list (the
subprograms of a package, or the methods of a protected type) for headings, link texts, and list items.

- *Parameters*: `IReadOnlyList<VhdlSubprogramDecl> subprograms` — one declarative region, in source order.
- *Returns*: `IReadOnlyList<string>` — one unescaped label per subprogram, in the same order.
- *Algorithm*: a subprogram whose name is shared by another subprogram of the list (compared with
  `IdentifiersEqual`, so `Add` and `add` are overloads of each other) gets its `BuildOverloadLabel`; every
  other subprogram keeps its plain name, so the headings and anchors of subprograms that are not overloaded
  do not change. The labels change only the visible text: page names are still made by `VhdlNames`.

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

**VhdlEmitter.WriteGenericsTable** (internal static): Writes the generics table of an entity,
component, or generic package, shared by both format-specific emitters.

- *Parameters*: `IMarkdownWriter writer`, `IReadOnlyList<VhdlGenericDoc> generics` — not empty.
- *Returns*: `void`.
- *Algorithm*: writes a table with the columns Name, Type, Default, and Description, one row per
  generic; the Default column is always present (empty cell when no default). Names, types, and
  defaults are escaped with `MarkdownEscaper.Escape`; a missing summary shows `NoDescriptionPlaceholder`.

**VhdlEmitter.WritePortsTable** (internal static): Writes the ports table of an entity or component.

- *Parameters*: `IMarkdownWriter writer`, `IReadOnlyList<VhdlPortDoc> ports` — not empty.
- *Returns*: `void`.
- *Algorithm*: writes the columns Name, Direction, Type, and Description, with a Default column
  before Description only when at least one port has a default value (ports seldom have one, so
  the column is not shown empty). Cells are escaped as for generics.

**VhdlEmitter.WriteParametersTable** (internal static): Writes the parameters table of a subprogram
for both formats.

- *Parameters*: `IMarkdownWriter writer`, `VhdlSubprogramDecl subprogram` — has parameters.
- *Returns*: `void`.
- *Algorithm*: writes the columns Name, Type (`FormatParamType`), and Description (the `@param`
  description matched with `IdentifiersEqual`), with a Default column before Description only when
  at least one parameter has a default value.

**VhdlEmitter.WritePackageMembers** (internal static): Writes everything of a package below its
description, file description, and tests, except its subprograms, so both formats lay out a package
the same way.

- *Parameters*: `IMarkdownWriter writer`, `VhdlPackageDecl pkg`, `int level` — heading level of the
  sections (2 on a gradual-disclosure page, depth+3 in the single file); `Action<VhdlTypeDecl>? writeMethods`
  — writes the methods of a protected type in the layout of the calling format, or null to leave the methods
  and their label out.
- *Returns*: `void`.
- *Algorithm*, each part only when it has content:
  1. For a package instantiation, the paragraph ``Instantiates `{package}` with `{generic map}`.``
     (or ``Instantiates `{package}`.`` without a generic map); the generic map is collapsed to one line.
  2. A Generics heading and `WriteGenericsTable` for the generics of a generic package.
  3. A Types heading and, per type, ``**{name}** — `{definition}` ``, the summary (or the placeholder),
     and the details. A record type with fields shows `record` as its definition and is followed by a
     table with the columns Name, Type, and Description, one row per field. A protected type shows
     `protected` as its definition; the generics of a VHDL-2019 generic clause follow a `**Generics:**`
     paragraph as a `WriteGenericsTable` table, and, when the type has methods, a `**Methods:**` paragraph is
     followed by whatever `writeMethods` writes for the type. The entries are not headings, so the generics
     and methods get bold labels as for a component.
  4. A Constants heading and, per constant, ``**{name}** : `{type}` = `{value}` `` (the value part only
     when declared), the summary, and the details.
  5. An Other Declarations heading and the list from `FormatOtherDeclarations`, written only when that
     list is not null.
  6. A Components heading and, per component, ``**{name}** — {summary}``, the details, and, when present,
     a `**Generics:**` paragraph with `WriteGenericsTable` and a `**Ports:**` paragraph with
     `WritePortsTable`. Component entries are not headings, so the tables get bold labels.

**VhdlEmitter.FormatOtherDeclarations** (internal static): Formats the documented signals, shared
variables, aliases, and attributes of a package.

- *Parameters*: `VhdlPackageDecl pkg`.
- *Returns*: `string?` — a Markdown bulleted list, or `null` when none has a non-empty summary.
- *Algorithm*: like `FormatArchitectureInternals`, one line per documented declaration in source
  order: ``- **{name}** (signal `{type}` = `{value}`): {summary}``,
  ``- **{name}** (shared variable `{type}` = `{value}`): {summary}`` (the value part only when
  declared), ``- **{name}** (alias `{type}` of `{name}`): {summary}`` (the type part only when a
  subtype is declared), and ``- **{name}** (attribute `{type}`): {summary}``. Undocumented
  declarations of these kinds are left out, as they are not checked by `--enforce-docs`.

**VhdlNames** (internal): Builds the `SymbolNameRegistry` for the parsed model. Every entity, package and subprogram
page name comes from it and is escaped exactly once; reserved device names (for example `aux`) get a `_` suffix. `api`
is reserved for the index page. An entity and a package with the same name, and names that differ only in case (VHDL
identifiers are case-insensitive), are resolved up front: the entity keeps the plain name and the other receives `-N` as
a last resort. Each subprogram overload gets its own page (`Add`, `Add-2`), numbered in declaration order: the
declaration index leads the registry key, so a case twin declared first (`get`) keeps the plain name even though `Get`
sorts before it. The methods of a protected type that has at least one method get pages in a folder named after the type
inside the package folder (`pkg/counter_t/get`), numbered the same way; the type itself has no page. The type is
registered as a member of the package with a key that sorts after the subprogram keys, so when it is named like a
package subprogram (a case twin) the subprogram keeps its page name and the type folder receives the suffix. See
`docs/design/api-mark-core/file-naming-rules.md`.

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
- **MarkdownEscaper** (ApiMarkCore) — escapes the names of architecture internals and package members,
  the cells of the generics, ports, parameters, and fields tables, and builds the code spans of code
  texts and of file names; the unit tests use the real escaper.
- **VhdlAstModel** (internal) — consumes `VhdlFileModel`, `VhdlEntityDecl`,
  `VhdlArchitectureDecl` (with its internals: `VhdlTypeDecl`, `VhdlConstantDecl`,
  `VhdlSignalDecl`, `VhdlProcessDecl`), `VhdlPackageDecl` (with its generics, record fields, the generics and
  methods of protected types, other declarations, components, and instantiation), `VhdlSubprogramDecl` (with its
  parameter type profile), and `VhdlDocComment` record types.

### Callers

- **VhdlGenerator** — constructs a `VhdlEmitter` in `Parse` and returns it to the
  caller as `IApiEmitter`.
