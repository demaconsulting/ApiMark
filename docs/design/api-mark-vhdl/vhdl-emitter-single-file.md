## VhdlEmitterSingleFile

![VhdlEmitterSingleFile Structure](ApiMarkVhdlView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

VhdlEmitterSingleFile writes all VHDL API documentation into a single `api.md`
file using heading levels offset by `EmitConfig.HeadingDepth`.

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

Anchor scheme: the id of a single-file heading is the GitHub slug of the identifier as
shown, which escaping does not change (see *PageAnchorAllocator Design*). Basic identifiers end
up lower-case; extended identifiers keep their letters, digits, `-`, and `_` and lose the
backslashes and other punctuation, so `\bus*\` gets `bus`. Repeats are numbered `-1`, `-2` in page
order, and with compact members an entry is numbered past every heading id of the page.

### Data Model

**VhdlEmitterSingleFile** (internal sealed class):

- `_emitter`: `VhdlEmitter` — parent emitter supplying options and shared helpers.
- `_fileModels`: `IReadOnlyList<VhdlFileModel>` — all parsed file models to emit.

**Output file layout** (single `api.md`):

- H{depth} {library name} API Reference, or `EmitConfig.Title` when supplied. When
  `EmitConfig.OmitTitle` is set this heading is not written and `depth` is
  `HeadingDepth - 1`, so the Entities and Packages headings are at `HeadingDepth` and
  every other heading moves up one level.
- H{depth+1} Entities section — written only when at least one entity is present; one H{depth+2} per entity, with an
  optional file description paragraph, an optional H{depth+3} Tests list (omitted when the entity doc has no `@test`
  descriptions), optional H{depth+3} Generics (omitted when the entity has no generics), optional H{depth+3} Ports
  (omitted when the entity has no ports), and optional H{depth+3} Architectures sub-sections (omitted when no
  architectures implement the entity).
- H{depth+1} Packages section — written only when at least one package is present;
  one H{depth+2} per package, with:
  - An optional file description paragraph.
  - H{depth+3} Tests — optional bulleted list of the package's `@test` descriptions.
  - For a package instantiation, a paragraph naming the instantiated package and its generic map.
  - H{depth+3} Generics — the generics table of a generic package.
  - H{depth+3} Types — one paragraph per type declaration; a record type is followed by its
    fields table, and a protected type by its generics table and, after a `**Methods:**` paragraph, each of
    its methods as a `**{label}** — *{Kind}*` paragraph followed by the same signature block, description,
    tests, parameters table, and Returns paragraph as a subprogram (no heading: the type entry is already
    below the deepest heading level).
  - H{depth+3} Constants — one paragraph per constant declaration.
  - H{depth+3} Other Declarations — the list of documented signals, shared variables, aliases,
    and attributes.
  - H{depth+3} Components — one paragraph per component declaration, followed by its generics
    and ports tables after bold labels.
  - H{depth+3} per subprogram, headed by its label from `VhdlEmitter.BuildSubprogramLabels` (the name, or
    the overload label such as `log(string, natural)` when the name is overloaded in the package, so
    overloads get distinct headings and anchors), laid out like a C++ or .NET member: the signature as a
    fenced `vhdl` code block, the summary and details, an optional `**Tests:**` paragraph
    followed by a bulleted list (omitted when the subprogram doc has no `@test`
    descriptions), a parameters table, and a `**Returns:** {text}` paragraph for
    functions, with no sub-headings. H{depth+3} is
    therefore the deepest heading, as in the other front ends, so every `--depth` the tool
    accepts keeps the headings within H6.
- With `EmitConfig.CompactMembers`, the writer is wrapped in `CompactHeadingMarkdownWriter`
  with the maximum heading level `depth+2`: the group, entity, and package headings stay
  headings, and every H{depth+3} heading (the Tests, Generics, Ports, Architectures, Types,
  Constants, Other Declarations, and Components sections and each subprogram) is written as an
  `<a id="{id}"></a>**{text}**` entry. Without the option no wrapper is created.

### Key Methods

**VhdlEmitterSingleFile.Emit** (internal): Produces the single consolidated Markdown
file.

- *Parameters*: `IMarkdownWriterFactory factory`, `EmitConfig config`,
  `IContext context`.
- *Returns*: `void`.
- *Preconditions*: `factory` is not null (enforced by the calling `VhdlEmitter`).
- *Postconditions*: a single `api.md` file containing all documented declarations
  has been written.
- *Algorithm*:
  1. Compute `depth` (`HeadingDepth`, or `HeadingDepth - 1` with `OmitTitle`) and open the
     page with `SingleFilePage.Open(factory, config, depth + 2)`, which creates `api.md` once,
     checks the entity and package level `depth+2` before any writer exists when
     `EmitConfig.CompactMembers` is set, wraps the writer in `CompactHeadingMarkdownWriter`
     (maximum level `depth+2`) in that case, and writes `<!-- markdownlint-disable MD024 -->` as
     the first block, as for every language's single file (entities, packages, sections, and
     subprograms share names).
  2. Write the H{depth} title heading (`config.Title` or `{LibraryName} API Reference`)
     unless `OmitTitle` is set, then the optional library description through
     `MarkdownFragment.Write(writer, depth + 1)` (see *MarkdownFragment*), whose shallowest heading is at
     the level of the Entities and Packages sections.
  3. Write Entities section: H{depth+1} heading, then for each entity delegate to
     `EmitEntitySection`.
  4. Write Packages section: H{depth+1} heading, then for each package delegate to
     `EmitPackageSection`, which calls `EmitSubprogramSection` for each subprogram.

**VhdlEmitterSingleFile.EmitEntitySection** (private static): Writes the per-entity
block within the single-file output.

- H{depth+2} entity name, ``*Entity declared in `{fileName}`*`` attribution
  paragraph, summary, details, optional file description (written by
  `VhdlEmitter.WriteFileDescription` from the `FileDoc` of the entity's file), optional
  Tests list (H{depth+3}, written by `VhdlEmitter.WriteTests`), optional Generics table (H{depth+3}, written
  by `VhdlEmitter.WriteGenericsTable` — section omitted when the entity has no generics), optional Ports
  table (H{depth+3}, written by `VhdlEmitter.WritePortsTable` — section omitted when the entity has no
  ports), optional Architectures sub-section
  (H{depth+3}, one bold paragraph
  per architecture formatted as ``**{name}** (`{fileName}`): {summary}`` with
  optional details, followed by the list of documented internals from
  `VhdlEmitter.FormatArchitectureInternals` as a paragraph when there are any). No
  empty-section placeholder is written.

**VhdlEmitterSingleFile.EmitPackageSection** (private static): Writes the
per-package block within the single-file output.

- H{depth+2} package name, ``*Package declared in `{fileName}`*`` attribution paragraph, summary, details, optional file
  description, optional Tests list (H{depth+3}), the members written by `VhdlEmitter.WritePackageMembers` at
  H{depth+3} (instantiated package, Generics, Types, Constants, Other Declarations, and Components), with
  `EmitProtectedTypeMethods` as the writer of protected type methods, then calls `EmitSubprogramSection` for each
  subprogram with its label from `VhdlEmitter.BuildSubprogramLabels`.

**VhdlEmitterSingleFile.EmitProtectedTypeMethods** (private static): Writes the methods of a protected type in
its Types entry, after the `**Methods:**` paragraph that `VhdlEmitter.WritePackageMembers` writes.

- *Parameters*: `IMarkdownWriter writer`, `VhdlTypeDecl type` — a protected type with at least one method.
- *Algorithm*: for each method, in source order, the paragraph `**{label}** — *{Kind}*` (label from
  `VhdlEmitter.BuildSubprogramLabels` over the methods of the type, kind from `VhdlEmitter.GetKindText`), then
  `WriteSubprogramBody`. The type entry is a paragraph inside the H{depth+3} Types section, whose level is
  already the deepest heading level, so a method is a bold entry like a component, not a heading.

**VhdlEmitterSingleFile.WriteSubprogramBody** (private static): Writes everything of a subprogram or method
below its heading or bold entry: the signature as a fenced `vhdl` code block, summary, details, the optional
`**Tests:**` paragraph and list, the optional parameters table, and the `**Returns:** {text}` paragraph for
functions. Shared by `EmitSubprogramSection` and `EmitProtectedTypeMethods`, so a method reads exactly like a
package subprogram.

**VhdlEmitterSingleFile.EmitSubprogramSection** (private static): Writes the
per-subprogram block within the single-file output.

- H{depth+3} subprogram label (the name, or the overload label when the name is overloaded), then
  `WriteSubprogramBody`: the signature as a fenced `vhdl` code block, summary,
  details, the optional `**Tests:**` paragraph and bulleted list (no heading), the optional
  parameters table (no heading, written by `VhdlEmitter.WriteParametersTable`), and the `**Returns:** {text}`
  paragraph for functions (no heading; the placeholder when no return text is documented).
  The subprogram has no sub-headings, so it is the deepest heading, the same level as a C++
  or .NET member. The gradual-disclosure subprogram pages keep their own section headings,
  which start at H2 and cannot exceed H6.

### Error Handling

The `api.md` writer (or the `CompactHeadingMarkdownWriter` that wraps it) is completed
(`IMarkdownWriter.Complete`) once the whole document is written, and is then disposed by its `using`
declaration. When writing throws, the writer is disposed without completion, so `api.md` is not
published and an earlier `api.md` is kept; the exception propagates.

- When `EmitConfig.CompactMembers` is set and the entity and package level `depth+2` is
  deeper than H6 (for example `HeadingDepth` 5 or 6, or 6 with `OmitTitle`, as a library caller can
  configure), `Emit` throws `ArgumentOutOfRangeException` from
  `CompactHeadingMarkdownWriter.ValidateMaxHeadingLevel` (through `SingleFilePage.Open`) before
  `factory.CreateMarkdown` is called, so no `api.md` writer is created or left undisposed.
- Exceptions from `IMarkdownWriterFactory.CreateMarkdown` or from the Markdown writer
  propagate to the caller (`VhdlEmitter.Emit`) without wrapping.
- Missing or null doc-comment fields produce the `VhdlEmitter.NoDescriptionPlaceholder`
  string in output cells rather than throwing.

### Dependencies

- **MarkdownFragment** (ApiMarkCore) — writes the library description (landing text) as Markdown with its
  headings demoted below the page heading.
- **VhdlEmitter** (internal) — instantiates this class and supplies `Options` and
  shared helpers (`GetSummary`, `GetKindText`, `BuildSubprogramLabels`, `WriteTests`, `WriteTestsParagraph`,
  `WriteFileDescription`, `WritePackageMembers`, `FormatArchitectureInternals`, `IdentifiersEqual`,
  `DescriptionColumnHeader`, `NoDescriptionPlaceholder`).
- **IMarkdownWriterFactory** (ApiMarkCore) — used to create the single Markdown writer.
- **SingleFilePage** (ApiMarkCore, part of *EmitConfig and OutputFormat*) — opens that writer with
  the duplicate-heading directive and the compact-members wrapper.
- **CompactHeadingMarkdownWriter** (ApiMarkCore) — wraps that writer when
  `EmitConfig.CompactMembers` is set.
- **MarkdownEscaper** (ApiMarkCore) — escapes VHDL names and builds code spans; the unit tests
  use the real escaper.
- **VhdlAstModel** (internal) — consumes `VhdlFileModel`, `VhdlEntityDecl`,
  `VhdlArchitectureDecl`, `VhdlPackageDecl`, `VhdlTypeDecl` (with the methods of a protected type),
  `VhdlSubprogramDecl`, and `VhdlParamDecl` record types.

### Callers

- **VhdlEmitter** — instantiates and calls `Emit` when `config.Format` is `SingleFile`.
