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
  types, constants, other declarations, components, and subprogram index. A package instantiation
  gets a page like any other package.
- `{packageName}/{subprogramName}.md` — subprogram detail page with optional tests list, parameters
  table, optional returns section, and signature.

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
     `EmitSubprogramDetailPage` for each subprogram.

**VhdlEmitterGradualDisclosure.EmitApiIndexPage** (private): Writes the `api.md`
index page.

- H1 heading (`EmitConfig.Title`, passed down by `Emit`, or `{LibraryName} API Reference`
  when it is `null`), optional description paragraph, entities table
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

**VhdlEmitterGradualDisclosure.EmitPackagePage** (private static): Writes a single
package detail page and calls `EmitSubprogramDetailPage` for each subprogram.

- H1 package name, ``*Package declared in `{fileName}`*`` attribution paragraph,
  summary, details, optional file description, optional Tests list (H2), the members written by
  `VhdlEmitter.WritePackageMembers` at H2 (instantiated package, Generics, Types, Constants, Other
  Declarations, and Components), and the Subprograms section with links to per-subprogram detail pages.

**VhdlEmitterGradualDisclosure.EmitSubprogramDetailPage** (private static): Writes
one `{packageName}/{subprogramName}.md` detail file.

- H1 subprogram name, kind attribution, summary, details, optional Tests list (H2),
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

- **VhdlEmitter** (internal) — instantiates this class and supplies `Options` and
  shared helpers (`GetSummary`, `WriteTests`, `WriteFileDescription`, `FormatArchitectureInternals`,
  `IdentifiersEqual`, `DescriptionColumnHeader`, `NoDescriptionPlaceholder`).
- **IMarkdownWriterFactory** (ApiMarkCore) — used to create each per-file Markdown
  writer.
- **MarkdownEscaper** (ApiMarkCore) — escapes VHDL names and builds code spans; the unit tests
  use the real escaper.
- **VhdlAstModel** (internal) — consumes `VhdlFileModel`, `VhdlEntityDecl`,
  `VhdlArchitectureDecl`, `VhdlPackageDecl`, `VhdlSubprogramDecl`, and
  `VhdlParamDecl` record types.

### Callers

- **VhdlEmitter** — instantiates and calls `Emit` when `config.Format` is
  `GradualDisclosure`.
