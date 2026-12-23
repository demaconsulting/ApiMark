## DotNetEmitterSingleFile

![DotNetEmitterSingleFile Structure](ApiMarkDotNetView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

DotNetEmitterSingleFile writes all .NET API documentation into a single
`api.md` file using heading levels offset by `EmitConfig.HeadingDepth`. It
is created exclusively by `DotNetEmitter.Emit` when `EmitConfig.Format` is
`OutputFormat.SingleFile`.

### Data Model

DotNetEmitterSingleFile holds references to:

- *_emitter* (`DotNetEmitter`): Parent emitter providing shared static helpers.
- *_model* (`DotNetAstModel`): Pre-parsed assembly data.

### Key Methods

**DotNetEmitterSingleFile.Emit** (internal): Entry point called by
`DotNetEmitter.Emit`. Dispatches to `EmitSingleFile`.

**EmitSingleFile** (private): Opens a single writer with
`SingleFilePage.Open(factory, config, depth + 2)` (which creates it via
`factory.CreateMarkdown("", "api")` and starts it with `<!-- markdownlint-disable MD024 -->`, as
every language's single file does, because overloads, members of the same name in different
types, and sections such as `Parameters` repeat heading texts by design) and writes the
complete documentation tree
into that writer at heading levels `HeadingDepth` (assembly title),
`HeadingDepth+1` (namespace), `HeadingDepth+2` (type), and `HeadingDepth+3`
(individual members).

- The assembly title text is `EmitConfig.Title` when supplied, otherwise
  `{AssemblyName} API Reference`. When `EmitConfig.OmitTitle` is set, the title is
  not written and the base level becomes `HeadingDepth - 1`, so the namespace headings
  are at `HeadingDepth` and every other heading moves up one level; the description
  paragraph is still written first.
- When `EmitConfig.CompactMembers` is set, the writer is wrapped in
  `CompactHeadingMarkdownWriter` with the maximum heading level `depth+2`, so namespaces and
  types stay headings and every H{depth+3} heading (members and `Inherited Members`) is
  written as an `<a id="{id}"></a>**{text}**` entry whose id is unique among every heading and
  anchor id of the page (see *CompactHeadingMarkdownWriter*). Without the option no wrapper is
  created and the output is unchanged. With the option, `SingleFilePage.Open` checks the level
  `depth+2` with `CompactHeadingMarkdownWriter.ValidateMaxHeadingLevel`
  before `factory.CreateMarkdown` is called, so an invalid level never opens the writer.

- The landing text is resolved via
  `DotNetEmitter.GetAssemblyDescription`, emitted immediately after the
  assembly-level H{depth} heading: an explicitly-supplied
  `DotNetGeneratorOptions.LibraryDescription` option takes precedence when
  present (non-null, non-empty, non-whitespace-only); otherwise the assembly's
  compiled `AssemblyDescriptionAttribute` value is emitted as a fallback when
  present. The text is Markdown, written through `MarkdownFragment.Write(writer, depth+1)`
  (see *MarkdownFragment*): its shallowest heading is at the namespace level, so its sections
  are siblings of the namespaces, and its headings pass through `WriteHeading`, so with compact
  members no entry anchor repeats one of their ids. Text without headings is one paragraph.
- Types declared without a namespace are grouped under an H{depth+1} heading titled
  `(global namespace)` (`DotNetEmitter.GetNamespaceDisplayName`).
- If a namespace has documentation supplied via the `NamespaceDoc` convention, its
  summary is emitted as a paragraph below the H{depth+1} namespace heading, followed
  by the remarks paragraph (when present) and the structured example blocks (each code block fenced with its own
  language, prose blocks as paragraphs), mirroring the type-level rendering.
- If a namespace instead has a Markdown text in `NamespaceFiles` (the equal alternative to a
  `NamespaceDoc` class; never both), it is written below the namespace heading through
  `MarkdownFragment.Write(writer, depth+2)`: its shallowest heading is at the type level, so its
  sections are siblings of the namespace's types, and with compact members its deeper headings
  become anchored entries like the member headings, numbered by the same page allocator.
- Each type section includes a compact bullet list of members
  (`- **Name**: summary`) before the H(depth+3) member sections.
- No group headings (`Constructors`, `Methods`, `Properties`) or convention
  appendix are emitted.
- A `TypeLinkResolver` with `generateLinks: false` is used so that parameter
  type cells contain plain text rather than relative file links that are
  meaningless inside a single document. For the same reason, every
  `ctx.XmlDocs.Get*` call in this class — including the on-demand
  `NamespaceDescription.GetSummary`/`GetRemarks`/`GetExampleParts` accessor
  calls in `WriteNamespaceDescription` — always passes `null` for the optional
  `CrefLinkContext?` parameter: a
  `<see cref>`/`<seealso cref>` reference always renders as code-span-only
  text in single-file output, never as a Markdown link, since relative
  anchors/links are just as meaningless inside a single flat document as the
  relative file links the `generateLinks: false` resolver already avoids. The
  reader's own display-only context still labels a cref to a method of the
  documented assembly with the declaring type followed by that method's heading
  (for example `` `Pdf.TryExport(out File?, out string?, CancellationToken)` ``
  or `` `Money.implicit operator double(Money)` ``), so the label matches
  gradual-disclosure output. Member headings, bullets, and signatures use the
  same C# names as gradual disclosure, including explicit interface members and
  operators (`IAdditionOperators<V, V, V>.operator checked +(V, V)`). Because the
  single file writes no links, it writes no operator anchors either; with
  `CompactMembers` every member entry, operators included, keeps the anchor the
  compact writer derives from its heading.

**WriteNamespaceDescription** (private static): Renders a namespace's
`NamespaceDoc`-sourced documentation (summary, remarks, structured example
parts, and the `**See also:**` paragraph) onto the shared single-file writer, mirroring type-level rendering.
Calls `NamespaceDescription.GetSummary`/`GetRemarks`/`GetExampleParts`/`GetSeeAlso` with
only the `xmlDocs` argument, so the optional `CrefLinkContext?` parameter
defaults to `null` and cross-references render as plain code-span text,
consistent with every other `XmlDocReader` access in this class.

**WriteExampleParts** (private static): Renders example blocks obtained from
`XmlDocReader.GetExampleBlocks` (or `NamespaceDescription.GetExampleParts`).
Each code block is written as a fenced block tagged with its own language;
prose blocks (empty language) are written as paragraphs and are never fenced.

**WriteSingleFileTypeSections** (private): Writes all content for a single type —
type heading, signature code block, summary, remarks, example, the `**See also:**` paragraph of the type's
`<seealso>` references (`DotNetEmitter.FormatSeeAlso`, cref references as plain code spans), the Type Parameters
table, compact member bullet list, and then dispatches to `WriteSingleFileMemberSection` for each
visible member. Recursively calls `WriteSingleFileNestedTypes` when the type
contains nested types.

- The summary is fetched via `GetSummaryMarkdown` (multi-line rendering) and the
  remarks text is fetched before deciding what to write: a present summary is
  written as a paragraph; otherwise the "No description provided." placeholder
  is written only when remarks are also absent — matching the same
  placeholder-suppression rule as `DotNetEmitterGradualDisclosure`'s
  member-detail-page bodies (see that unit's design doc for the full rationale).
- For nested types, a notice paragraph ``"Nested type of `{OuterType}`."`` is
  emitted immediately after the H{depth+2} heading to establish parent context.
- When the type is a delegate (detected via `DotNetEmitter.IsDelegate`), the
  method returns early after emitting the declaration, summary, remarks,
  example, See also, and Type Parameters sections and then the delegate's Parameters table
  (`WriteSingleFileParameterTable` over `DotNetEmitter.GetDocumentedParameters`, the `Invoke` parameters),
  `**Returns:**` paragraph, and Exceptions table from the delegate's `T:` entry, like a member section and
  without headings of their own; compiler-injected Invoke/BeginInvoke/EndInvoke members are
  not emitted as they are not meaningful API content.
- Visible members are ordered with instance constructors first (by name `.ctor`), then a static
  constructor written in source (`.cctor`, listed only at the `All` tier; see `DotNetEmitter.GetConstructorOrder`), then
  all remaining members by the name they are shown with (an explicit interface implementation under its C# name such as
  `IEnumerable.GetEnumerator`; see `DotNetEmitter.OrderMembers`), compared by ordinal value so the order does not depend
  on the machine's culture.

**WriteSingleFileMemberSection** (private): Writes the full per-member block for
one member — member heading, signature code block, summary, parameter table
(for a method, or for an indexer's index parameters, both taken from
`DotNetEmitter.GetDocumentedParameters`, written by `WriteSingleFileParameterTable`), the `**Value:**` paragraph
of a property or indexer, returns documentation, exception table, example block, and the `**See also:**`
paragraph. The summary is
fetched via `GetSummaryMarkdown` (multi-line rendering), so a `<list>` inside a
member's `<summary>` renders as real multi-line Markdown here too. Remarks text
is fetched before deciding what to write, mirroring `WriteSingleFileTypeSections`:
a present summary is written as a paragraph; otherwise the "No description
provided." placeholder is written only when remarks are also absent. When
present, remarks are written as a separate paragraph after the summary (or
placeholder) — the same placeholder-suppression rule described for
`WriteSingleFileTypeSections` applies identically at the member level. A
throw-away empty
`SortedSet<ExternalTypeInfo>` is passed to each `resolver.Linkify` call; because
`generateLinks` is `false` and no External Types section is emitted in single-file
output, this set is never populated or read. Note that `namespaceFolderPath` is
passed to `resolver.Linkify` as a required parameter even though it is not used for
link generation when `generateLinks` is `false`.

**Signature detail** (parameter tables and signatures): single-file output shows the same detail as gradual disclosure.
Each parameter type is rendered with `CreateNullability(p.CustomAttributes, owner)` (the method, or the governing
accessor of an indexer) so per-type nullable annotations are kept, and each parameter name cell is built with
`DotNetEmitter.WithDefault` so optional parameters show their C#-source default value. Each description cell comes from
`DotNetEmitter.GetParameterDescription`, the same helper gradual disclosure uses, so a synthesized record member's
parameters get the same standard sentences in both formats. Property accessors render `init`
for init-only setters, generic methods list their type parameters and constraints, and type signatures show the correct
record/struct kind keywords. These helpers are shared with `DotNetEmitter`.

**Navigation and links**: no breadcrumbs are written, because a single document
has no page hierarchy and the heading structure already conveys containment.
External links are not used: the `TypeLinkResolver` is constructed with
`generateLinks: false` because relative file links, and cross-reference anchors,
point at page files that do not exist in a single flat document; linking to
external documentation was deliberately left out of scope so output stays valid
in any Markdown renderer.

**WriteSingleFileNestedTypes** (private): Recursively emits documentation for
nested types within a type section by calling `WriteSingleFileTypeSections` for
each visible nested type at the appropriate heading level.

#### Bullets and visibility

Bullets use `GetMemberRowName`; `SingleFileMemberContext` carries the configured `ApiVisibility` so
signatures hide invisible accessors; parameter type cells include `params`.

Overload sections place the `<example>` block and the Type Parameters table only under the overload
that documents them, and `paramref`, `typeparamref`, and `langword` references render as code spans
(through `XmlDocReader`). Single-file mode generates no links, so it has no anchors.

#### C# 14 extension blocks

After a type's own member sections (written through the shared `WriteMemberBulletList` and
`WriteSingleFileMemberSection`) and before its Inherited Members, `WriteSingleFileTypeSections` calls
`WriteSingleFileExtensionBlock` for each visible extension block (`GetVisibleExtensionBlocks`; see *C# 14 extension
blocks* in the DotNetEmitter design). The block heading is written at `depth + 3`, the member level, with the block's
declaration without constraints (`extension<T>(IEnumerable<T> source)`); then the full declaration as signature, the
block's summary, remarks, examples, and See also paragraph (no placeholder when missing), a Type Parameters table, a
Receiver table for a named receiver (plain text through `LinkifyPlain`), the bullet list of the block's members in
ordinal order of their shown names (`DotNetEmitter.OrderMembers`), and one `depth + 3` section per member. A member
section writes the scoped signature
(`BuildMemberSignature`), the block's type parameters before a method's own (`BuildMemberTypeParameterRows`), and the
Receiver table of an instance member. No heading level is added, so the `--depth`, `--no-title`, and `--compact-members`
limits hold; with compact members the block heading becomes an anchored bold entry like the members. A type without
extension blocks is written as before.

### Error Handling

The `api.md` writer (or the `CompactHeadingMarkdownWriter` that wraps it) is completed
(`IMarkdownWriter.Complete`) once the whole document is written, and is then disposed by its `using`
declaration. When writing throws, the writer is disposed without completion, so `api.md` is not
published and an earlier `api.md` is kept; the exception propagates.

When `EmitConfig.CompactMembers` is set and the type level `depth+2` is deeper than H6
(for example `HeadingDepth` 5 or 6, or 6 with `OmitTitle`, as a library caller can configure), `Emit` throws
`ArgumentOutOfRangeException` from `CompactHeadingMarkdownWriter.ValidateMaxHeadingLevel` (through
`SingleFilePage.Open`) before `factory.CreateMarkdown` is called, so no `api.md` writer is created or left
undisposed. Otherwise exceptions from `IMarkdownWriterFactory.CreateMarkdown` or from writer
methods propagate unchanged to the caller. No exceptions are caught or suppressed by
this class.

### Dependencies

- **MarkdownFragment** (ApiMarkCore) — writes the library description (landing text) and a namespace's Markdown text
  with their headings demoted below the page heading.
- **DotNetEmitter** — parent emitter providing shared static helpers.
- **DotNetAstModel** — provides assembly data.
- **SingleFilePage** (ApiMarkCore, part of *EmitConfig and OutputFormat*) — opens the `api.md`
  writer with the duplicate-heading directive and the compact-members wrapper.
- **CompactHeadingMarkdownWriter** (ApiMarkCore) — wraps the `api.md` writer when
  `EmitConfig.CompactMembers` is set.
- **TypeLinkResolver** — constructed with `generateLinks: false` to produce plain-text
  type names without Markdown link generation; used when rendering parameter type cells
  in single-file output.
- **XmlDocReader** — used to retrieve documentation text for each member;
  every call site passes `null` for the `CrefLinkContext?` parameter (directly,
  or indirectly via `NamespaceDescription`'s on-demand accessors), so
  `<see cref>`/`<seealso cref>` references never link in single-file output.
- **IMarkdownWriterFactory** — received from `DotNetEmitter.Emit`.

### Callers

- **DotNetEmitter.Emit** — constructs and calls this class when
  `config.Format == OutputFormat.SingleFile`.

### External Interfaces

N/A - DotNetEmitterSingleFile is an internal class with no external interfaces.

Generic types and methods add a heading-less type parameter table. Headings (including the namespace
headings), member bullets, type-parameter names, and parameter name cells with their default values use
`EscapeMarkdownHeading` (the shared `MarkdownEscaper.EscapeCompact` rule, see *MarkdownEscaper*), so every name renders
literally.
