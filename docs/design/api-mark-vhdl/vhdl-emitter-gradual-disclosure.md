## VhdlEmitterGradualDisclosure

![VhdlEmitterGradualDisclosure Structure](ApiMarkVhdlView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

VhdlEmitterGradualDisclosure writes one Markdown file per VHDL entity and
package plus an `api.md` index page, enabling gradual disclosure navigation
from the index to individual declaration pages. Package subprograms each get
their own detail page under a per-package subfolder.

Every VHDL name the emitter writes into Markdown is escaped with `MarkdownEscaper.Escape`, so an
extended identifier such as `\my*name\` is written `\\my\*name\\` and renders as declared, while a
pipe is left for the table writer (`\a|b\` is written `\\a|b\\`, and the table writer escapes the
pipe in a cell). File names, package names in attributions, type definitions, types, and values
in bold entries are code spans (`MarkdownEscaper.CodeSpan`). Table cells are joined into one line,
so a generic type or default value written over several source lines does not break the row.
Doc-comment text is Markdown and is written as it is. The architectures of an entity are those
whose entity name `VhdlEmitter.IdentifiersEqual` matches, so `\Bus\` and `\bus\` keep their own
architectures. The same rule finds the `@param` description of each subprogram parameter, so the
parameters `\Bus\` and `\bus\` keep their own descriptions while `Count` still finds `@param COUNT`.

Gradual pages are addressed by file name (see *VhdlNames*) and carry no anchors of their own.

### Data Model

**VhdlEmitterGradualDisclosure** (internal sealed class):

- `_emitter`: `VhdlEmitter` — parent emitter supplying options and shared helpers.
- `_fileModels`: `IReadOnlyList<VhdlFileModel>` — all parsed file models to emit.

**Output file layout**:

- `api.md` — library index listing all entities and packages with descriptions and
  relative Markdown links.
- `{entityName}.md` — entity detail page with optional tests list, generics table, ports table, and
  inline architecture list.
- `{packageName}.md` — package detail page with optional tests list, instantiated package, generics,
  types (a protected type with a linked list of its methods), constants, other declarations, components, and
  subprogram index. A package instantiation gets a page like any other package.
- `{packageName}/{subprogramName}.md` — subprogram detail page with optional tests list, parameters
  table, optional returns section, and signature. Overloads get numbered pages in declaration order
  (`log.md`, `log-2.md`).
- `{packageName}/{typeName}/{methodName}.md` — detail page of a method of a protected type, laid out like a
  subprogram detail page; overloaded methods are numbered the same way. The protected type has no page of its
  own.

### Key Methods

**VhdlEmitterGradualDisclosure.Emit** (internal): Produces all Markdown output files.

- *Parameters*: `IMarkdownWriterFactory factory`, `EmitConfig config`,
  `IContext context`.
- *Returns*: `void`.
- *Preconditions*: `factory` is not null (enforced by the calling `VhdlEmitter`).
- *Postconditions*: all output files listed in the data model have been written.
- *Algorithm*:
  1. Collect all entities, architectures, and packages from all `VhdlFileModel`
     instances.
  2. Delegate to `EmitApiIndexPage` to write `api.md`.
  3. For each entity delegate to `EmitEntityPage`.
  4. For each package delegate to `EmitPackagePage`, which calls
     `EmitSubprogramDetailPage` for each subprogram and each protected type method.

**VhdlEmitterGradualDisclosure.EmitApiIndexPage** (private): Writes the `api.md`
index page.

- H1 heading (`EmitConfig.Title`, passed down by `Emit`, or `{LibraryName} API Reference`
  when it is `null`), the optional library description written through
  `MarkdownFragment.Write(writer, 2)` (see *MarkdownFragment*: its shallowest heading becomes `##`,
  the others keep their offsets; the tables that follow have the `## Entities` and `## Packages`
  headings of their own), entities table
  (Name/Description with relative links), packages table (Name/Description with
  relative links).

**VhdlEmitterGradualDisclosure.EmitEntityPage** (private static): Writes a single
entity detail page.

- H1 entity name, ``*Entity declared in `{fileName}`*`` attribution paragraph,
  summary, details, optional file description (written by
  `VhdlEmitter.WriteFileDescription` from the `FileDoc` of the entity's file), optional
  Tests list (H2, written by `VhdlEmitter.WriteTests`),
  optional Generics table (H2, written by `VhdlEmitter.WriteGenericsTable` —
  section omitted when the entity has no generics), optional Ports table
  (H2, written by `VhdlEmitter.WritePortsTable` — section omitted when the entity has no ports),
  optional Architectures section (H2 — section omitted when no architectures implement
  the entity; when present, one bold entry per architecture formatted as
  ``**{name}** (`{fileName}`): {summary}`` with optional details paragraph, followed by
  the list of documented internals from `VhdlEmitter.FormatArchitectureInternals` as a
  paragraph when there are any). No empty-section placeholder is written.

**VhdlEmitterGradualDisclosure.EmitPackagePage** (private): Writes a single package detail page and calls
`EmitSubprogramDetailPage` for each subprogram and for each method of its protected types.

- H1 package name, ``*Package declared in `{fileName}`*`` attribution paragraph,
  summary, details, optional file description, optional Tests list (H2), the members written by
  `VhdlEmitter.WritePackageMembers` at H2 (instantiated package, Generics, Types, Constants, Other
  Declarations, and Components), with `WriteSubprogramLinks` over the methods of a protected type as the writer
  of its methods, and the Subprograms section (H2) written by `WriteSubprogramLinks` over the subprograms.
- The labels of the detail pages come from `VhdlEmitter.BuildSubprogramLabels` over the subprograms of the
  package, and separately over the methods of each protected type, so a method is never labeled as an overload
  of a package subprogram. The owner attribution is ``in `{package}` `` for a subprogram and
  ``of protected type `{type}` in `{package}` `` for a method.

**VhdlEmitterGradualDisclosure.WriteSubprogramLinks** (private): Writes the linked entries of a list of
subprograms that have detail pages: the subprograms of a package or the methods of a protected type.

- *Parameters*: `IMarkdownWriter writer`, `string pageDirectory` — the directory of the page holding the
  links; `IReadOnlyList<VhdlSubprogramDecl> subprograms`.
- *Algorithm*: for each subprogram, in source order, the paragraph
  `**[{label}]({link})** — *{Kind}*` (label from `VhdlEmitter.BuildSubprogramLabels`, link from
  `VhdlNames.Link`, kind from `VhdlEmitter.GetKindText`), then its summary or the placeholder. Overloads that
  link to numbered pages can therefore be told apart without opening them.

**VhdlEmitterGradualDisclosure.EmitSubprogramDetailPage** (private): Writes one detail file of a package
subprogram (`{packageName}/{subprogramName}.md`) or of a protected type method
(`{packageName}/{typeName}/{methodName}.md`).

- *Parameters*: `IMarkdownWriterFactory factory`, `VhdlSubprogramDecl s`, `string label` — the unescaped
  heading label; `string owner` — the Markdown owner attribution.
- H1 label, ``*{Kind} {owner}*`` attribution, summary, details, optional Tests list (H2),
  Parameters table (H2, written by `VhdlEmitter.WriteParametersTable`),
  optional Returns paragraph (functions only), Signature fenced code block.

### Error Handling

Every page writer is completed (`IMarkdownWriter.Complete`) once its page is fully written, on every
path that finishes the page (including the early returns of a page with nothing more to list), and
is then disposed by its `using` declaration. When writing a page throws, its writer is disposed
without completion, so that page is not published and an earlier page at its path is kept; the
exception propagates.

- Exceptions from `IMarkdownWriterFactory.CreateMarkdown` or from the Markdown writer
  propagate to the caller (`VhdlEmitter.Emit`) without wrapping.
- Missing or null doc-comment fields produce the `VhdlEmitter.NoDescriptionPlaceholder`
  string in table cells rather than throwing.

### Dependencies

- **MarkdownFragment** (ApiMarkCore) — writes the library description (landing text) as Markdown with its
  headings demoted below the page heading.
- **VhdlEmitter** (internal) — instantiates this class and supplies `Options` and
  shared helpers (`GetSummary`, `GetKindText`, `BuildSubprogramLabels`, `WriteTests`, `WriteFileDescription`,
  `WritePackageMembers`, `FormatArchitectureInternals`, `IdentifiersEqual`, `DescriptionColumnHeader`,
  `NoDescriptionPlaceholder`), and the approved page names of `VhdlNames`.
- **IMarkdownWriterFactory** (ApiMarkCore) — used to create each per-file Markdown
  writer.
- **MarkdownEscaper** (ApiMarkCore) — escapes VHDL names and builds code spans; the unit tests
  use the real escaper.
- **VhdlAstModel** (internal) — consumes `VhdlFileModel`, `VhdlEntityDecl`,
  `VhdlArchitectureDecl`, `VhdlPackageDecl`, `VhdlTypeDecl` (with the methods of a protected type),
  `VhdlSubprogramDecl`, and `VhdlParamDecl` record types.

### Callers

- **VhdlEmitter** — instantiates and calls `Emit` when `config.Format` is
  `GradualDisclosure`.
