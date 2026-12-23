## DotNetEmitterGradualDisclosure

<!-- cspell:ignore processint anchorclash itemint -->

![DotNetEmitterGradualDisclosure Structure](ApiMarkDotNetView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

DotNetEmitterGradualDisclosure writes the complete gradual-disclosure Markdown
tree for a .NET assembly: one assembly index page (`api.md`), one namespace
summary page per namespace, one type page per visible type, and one or more
detail pages per visible member. It is created exclusively by
`DotNetEmitter.Emit` when `EmitConfig.Format` is not
`OutputFormat.SingleFile`.

### Data Model

DotNetEmitterGradualDisclosure holds references to:

- *_emitter* (`DotNetEmitter`): Parent emitter providing shared static helpers
  such as `BuildTypeSignature`, `GetNamespaceFolderPath`, and
  `GetMemberDisplayName`.
- *_model* (`DotNetAstModel`): Pre-parsed assembly data (namespaces, types,
  XML docs, resolver, options).

The class is intentionally kept as one large file: the page writers share one context
(`TypePageWriteContext`, `MethodDocContext`, `CrefLinkContext`) and the single
`BuildMemberPageIndex` grouping logic; splitting them across files would duplicate or
scatter those shared decisions, so the size is accepted rather than split.

### Key Methods

**DotNetEmitterGradualDisclosure.Emit** (internal): Entry point called by
`DotNetEmitter.Emit`. Dispatches to `EmitGradualDisclosure`.

**EmitGradualDisclosure** (private): Writes the assembly index page, then
iterates all namespaces and types, writing namespace summary and type pages.
The H1 heading text is `EmitConfig.Title` (passed down by `Emit`) when supplied,
otherwise `{AssemblyName} API Reference`; the `API Reference` breadcrumb label on the
other pages is navigation, not the title, and does not change.
After writing the H1 heading, the method emits the landing text resolved via
`DotNetEmitter.GetAssemblyDescription`: an
explicitly-supplied `DotNetGeneratorOptions.LibraryDescription` option takes
precedence when present; otherwise the compiled `AssemblyDescriptionAttribute`
value is emitted as a fallback when present on the assembly. The text is Markdown and
is written through `MarkdownFragment.Write(apiWriter, 2)` (see *MarkdownFragment*), so its
shallowest heading becomes `##` and its other headings keep their offsets; text without
headings is one paragraph, as before. When the text wrote at least one heading, a
`## Namespaces` heading follows it, before the "Start here" line and the namespace table,
so the table is not read as part of the text's last section. The
all-namespaces table uses three columns: `Namespace`, `Types`, and `Description`,
where `Types` contains the direct type count for each namespace: the types declared
directly in it (`ByNamespace`), which are exactly the rows of its namespace page's type
table. Nested types are not counted, because they are listed in the Nested Types section
of the type they are nested in, and neither are the types of child namespaces.

**WriteNamespacePage** (private): Writes the Markdown summary page for a
single namespace.

- *Parameters*: `IMarkdownWriterFactory factory` — factory used to create the
  namespace page writer; `string namespaceName` — the full namespace name being
  documented; `NamespaceDocContext ctx` — bundled namespace documentation context
  shared across all namespace page writes.
- *Returns*: `void`
- *Algorithm*: Computes the namespace folder path and splits it into subfolder
  and short name; creates the namespace page writer via `factory.CreateMarkdown`;
  writes an H1 heading with the namespace name; if the namespace has a Markdown text in
  `NamespaceFiles`, writes it through `MarkdownFragment.Write(nsWriter, 2)` below the
  breadcrumb, so its shallowest heading becomes `##`; otherwise, if a namespace description is
  present in `NamespaceDescriptions`, emits its summary as a paragraph, then the
  remarks paragraph (when present), the structured example blocks (each code block fenced with its own
  language, prose blocks as paragraphs), and the `**See also:**` paragraph of its `<seealso>` references
  (`NamespaceDescription.GetSeeAlso`, the first carrier that has any), mirroring the type-level rendering
  (`DotNetGenerator` guarantees a namespace never has both);
  writes a table of
  immediate child namespaces (in ordinal order) with links when any exist; writes a table of all
  visible types in the namespace (columns: Type, Description), with each type
  name linked to its type page; calls `WriteTypePage` for each type. When the Markdown text wrote
  at least one heading, `## Namespaces` precedes the child-namespace table and `## Types` the type
  table, so neither table is read as part of the text's last section; without headings the page
  is unchanged.

**NamespaceRowDescription** (private static): The description cell of a namespace row in the
`api.md` namespace table and the child-namespace table: the `Summary` (first prose paragraph)
of the namespace's Markdown text when it has one, otherwise `NamespaceTableDescription` of its
`NamespaceDoc` description (summary, else single-line remarks), otherwise the
"No description provided." placeholder.

**WriteTypePage** (private): Writes the Markdown type page for a single
`TypeDefinition`.

- *Parameters*: `TypePageWriteContext ctx` — type-level write context encapsulating
  factory, namespace name, namespace folder path, type definition, XML docs, and
  resolver.
- *Returns*: `void`
- *Algorithm*: Creates the type page writer internally via `ctx.Factory.CreateMarkdown`;
  writes an H1 heading with the type's simple name; emits the C# signature
 via `writer.WriteSignature("csharp", ...)`, which produces a fenced C# code block; fetches the
  XML summary via `GetSummaryMarkdown` (multi-line rendering) and the remarks text
  before deciding what to write: when a summary is present it is emitted as a
  paragraph; otherwise the "No description provided." placeholder is emitted ONLY
  when remarks are also absent (see "Placeholder Suppression" below) — when remarks
  alone are present, nothing is written here and the remarks paragraph (emitted next)
  carries the type's description; emits structured example blocks via
  `ctx.XmlDocs.GetExampleBlocks(typeMemberId, linkContext)`, then the `**See also:**` paragraph of the type's
  `<seealso>` references (`DotNetEmitter.FormatSeeAlso`), which closes the description before any section heading,
  then the Type Parameters section. A delegate gets no member tables; `WriteDelegateSections` writes its
  `## Parameters` table (`WriteParameterTable` over `DotNetEmitter.GetDocumentedParameters`, the `Invoke`
  parameters described by the `<param>` elements of the delegate's `T:` entry), `## Returns` paragraph, and
  `## Exceptions` table, each only when it has content, followed by the External Types section of the parameter
  types. Otherwise it groups all
  visible members by kind (Constructors, Properties, Fields, Events, Methods,
  Operators, Nested Types) and writes one table row per member (or one representative row
  per method overload group), instance constructors first, then a static constructor written in source (listed
  only at the `All` tier, on the constructors' shared page, after the instance constructors), and then in ordinal
  order of the member names as shown — an explicit interface implementation under its C# name
  (`IJsonLineInfo.LineNumber`), not its metadata name (`DotNetEmitter.OrderMembers`, used by
  `CollectTypePageMembers` and mirrored by `BuildMemberPageIndex`, so the order does not depend on the
  machine's culture), with a link to the member's dedicated page; calls per-kind
  page writers for each member or member group.
  The Nested Types section is written unconditionally via `WriteNestedTypesSection`,
  even when the containing type has no own members/operators, since a type can be a
  pure namespace-like container for nested types; this must match
  `DotNetGenerator.CollectTypeCrefLinkIndex`, which recurses into nested types
  unconditionally, to avoid dangling cref links to pages that were never written.

**WriteMethodDocumentation** (private static): Writes the XML documentation content
for a single method (or one overload) onto the caller-supplied writer.

- *Parameters*: `IMarkdownWriter writer` — writer receiving the documentation sections;
  `MethodDefinition method` — the method to document; `string memberId` — the
  XML-doc member ID used for lookup; `MethodDocContext context` — namespace name,
  XML doc reader, resolver, current folder, and external type accumulator.
- *Returns*: `void`
- *Algorithm*: Emits the C# method signature via `writer.WriteSignature("csharp", ...)`, which produces a fenced C# code
  block; fetches the XML summary via `GetSummaryMarkdown` and the remarks text before deciding what to write: a present
  summary is written as a paragraph; otherwise the "No description provided." placeholder is written only when remarks
  are also absent (see "Placeholder Suppression" below); if the method has parameters, writes a parameter table with
  Parameter, Type, and Description columns through `WriteParameterTable` — type cells are resolved via
  `resolver.Linkify` and external types are accumulated into `context.ExternalTypes`; if a returns value is documented,
  writes a `**Returns:**` paragraph; writes
  exception and remarks sections when present; writes structured example blocks from `xmlDocs.GetExampleBlocks`, each
  code block fenced with its own `lang`; ends with the `**See also:**` paragraph of the method's `<seealso>` references
  (linked like inline crefs). `WriteNonMethodMemberContent` writes the same sections for a property, field, or event,
  with a `**Value:**` paragraph (`XmlDocReader.GetValue`) for a property or indexer where a method writes
  `**Returns:**`. These paragraphs add no heading, so the computed overload and combined-page anchors are unchanged.

**WriteMethodOverloadPage** (private static): Writes a single shared Markdown page for a
pure method overload group (all methods sharing the same exact case-sensitive sanitized file name).

- *Parameters*: `TypePageWriteContext ctx` — the type-page context supplying the factory,
  namespace name, namespace folder path, type, XML docs, resolver, and cross-reference
  link context (re-scoped to the overload page's folder), and `List<MethodDefinition>
  overloads` — ordered list of overload methods (at least one element).
- *Returns*: `void`
- *Algorithm*: Computes `sanitizedName = BuildMethodFileName(overloads[0], type)`;
  creates `{namespaceFolderPath}/{GetTypeFileName(type)}/{sanitizedName}.md` via the
  factory; writes an H1 heading using `GetMethodGroupName(overloads[0])`; for each overload
  writes an H2 heading using `BuildMethodDisplayName(overload)` and delegates to
  `WriteMethodDocumentation`; accumulates external type references across all overloads and
  emits them via `WriteExternalTypesSection`. No other heading precedes the External Types
  section, so the ids a renderer gives these headings are exactly those `BuildOverloadAnchors`
  computes for cross-reference links; the page writes no explicit anchor.

**WriteCombinedMemberPage** (private static): Writes a single combined Markdown
page for a residual group of non-overload members that still share one
registry-approved name: the overloads of an indexer (which all have the metadata name `Item`), and
same-named members of different extension blocks. Case twins do not reach this path: the registry gives them
distinct names (for example `Name.md` and `name-2.md`) and each gets a dedicated page.

- *Algorithm*: Creates `{namespaceFolderPath}/{GetTypeFileName(type)}/{lowerKey}.md` via the
  factory; writes an H1 heading using `lowerKey`; for each member writes an H2
  heading `GetCombinedSectionHeading` (`{displayName} ({kindLabel})`, for example `Item[int] (Property)`); delegates to
  `WriteMethodDocumentation` for `MethodDefinition` members and to
  `WriteNonMethodMemberContent` for all other member kinds. No other heading precedes the External Types
  section, so the ids a renderer gives the H2 headings are exactly those `BuildCombinedPageAnchors` computes.

**GetCombinedSectionHeading** (private static): Returns the escaped H2 text of a member's section on a
combined page, `{GetMemberDisplayName} ({GetMemberKindLabel})`. Shared by `WriteCombinedMemberPage` and
`BuildCombinedPageAnchors`, so the anchors are always computed from the headings the page writes.

**BuildCombinedPageAnchors** (internal static): Maps each member of a combined page, in page order, to the id
GitHub gives its H2 heading, added to the page's `PageAnchorAllocator` after the page's H1 (`lowerKey`), as
`BuildOverloadAnchors` does for an overload page. Headings that differ only in punctuation (`Item[int] (Property)`
and `Item[int[]] (Property)`) share a slug and are numbered in page order (`itemint-property`,
`itemint-property-1`). `ProcessCollisionMember` (the type page rows) and `BuildMemberPageIndex` (the cref-link
index) both use this map, so every section of a shared page has its own anchor that rows and links agree on.

**IsPureMethodOverloadGroup** (private static): Returns true when all members
in a collision group are `MethodDefinition` instances sharing the same exact
case-sensitive sanitized file name, indicating a classical method overload group
rather than a residual shared-name group.

**GetMemberKindLabel** (private static): Maps an `IMemberDefinition` to a short
human-readable kind string (`"Field"`, `"Property"`, `"Event"`, `"Constructor"`,
`"Method"`, or `"Member"`).

**WriteExternalTypesSection** (private static): Emits the `## External Types`
section at the bottom of a page when at least one external type was referenced
in table cells.

**WriteTypeOperatorsPage** (private static): Writes the `operators.md` page for
a type that defines operator overloads.

- *Parameters*: `TypePageWriteContext ctx` — the type-page context supplying the factory,
  namespace name, namespace folder path, type, XML docs, resolver, and cross-reference
  link context (re-scoped to the operators page's folder), and
  `IReadOnlyList<MethodDefinition> operatorMethods` — the operator methods to document.
- *Returns*: `void`
- *Algorithm*: Creates `{namespaceFolderPath}/{GetTypeFileName(type)}/operators.md`
  via the factory; writes an H1 heading; computes the operators' anchors with
  `BuildOperatorAnchors`; for each operator method writes its anchor as a paragraph
  `<a id="{anchor}"></a>` and then an H2 heading using `BuildMethodDisplayName`, which
  produces a C# method-signature form including the operator keyword and full parameter
  list, and delegates to `WriteMethodDocumentation`; accumulates external type references
  and emits them via `WriteExternalTypesSection`. Explicit implementations of interface
  operators (generic math) are operators too (see `DotNetEmitter.IsOperator`), so they are
  documented here under C# headings such as
  `IAdditionOperators<V, V, V>.operator checked +(V, V)` and get no member pages.

**OrderOperators** (private static): Orders a type's operators by metadata name, then
parameter count, then parameter types, then return type. Shared by `CollectTypePageMembers` and
`BuildMemberPageIndex`, so both number repeated operator anchors the same way.

**BuildOperatorAnchors** (internal static): Maps each operator, in page order, to its anchor: the
slug of the escaped `DotNetEmitter.BuildOperatorAnchorText`, which names the operator with its token
(`operator-plus-vector-vector`, `operator-multiply-vector-vector`, `operator-checked-plus-s-s`,
`operator-plus-assign-acc`, `operator-increment-assign`, `implicit-operator-double-money`; an explicit
implementation's anchor starts with its interface name and arguments in lower case). The anchor is
written before the heading, not derived from it, because a heading's own slug drops the operator
symbol; the heading text itself is unchanged. All ids of the page come from one `PageAnchorAllocator`
(see *PageAnchorAllocator*), filled in two passes, because a renderer numbers only headings, never an explicit
`<a id>`:

1. Every heading of the page, in page order (`AddHeading`): the H1 (`OperatorsPageHeading`), each operator's H2
   (`BuildMethodDisplayName`, escaped), and the External Types heading (`ExternalTypesHeading`), whose
   id is reserved whether or not the section is written. Each heading gets exactly the id the renderer
   gives it.
2. Every explicit anchor, in page order (`AddAnchor`). An anchor keeps its base id when it is free; otherwise it is
   numbered `-1`, `-2`, … past every heading id and every earlier anchor. An anchor whose slug is empty gets
   no id.

So an explicit anchor can never repeat a heading id: the anchor of `operator -(AnchorClash)` (base
`operator-negate-anchorclash`) is `operator-negate-anchorclash-1`, because the heading
`operator +(Negate, AnchorClash)` has the id `operator-negate-anchorclash`; and two operators whose
anchor text coincides (parameter types that differ only in punctuation, such as `int` and `int[]`) get
`-1`, `-2`. An anchor never equals its own heading's slug, because the operator token and, for a
conversion, the space before the type always differ. Only anchors that collided change; every other
anchor is unchanged.

**BuildOverloadAnchors** (internal static): Maps each overload of a shared overload page, in page
order (`GetOrderedOverloads`), to the id GitHub gives its H2 heading: the escaped
`BuildMethodDisplayName`, added to the page's `PageAnchorAllocator` after the page's H1
(`GetMethodGroupName`). A heading slug drops all punctuation, so `Process(int)`, `Process(int[])`, and
`Process(int?)` share `processint`, and `Process()` shares the H1's `process`; the renderer keeps the
first and numbers each repeat (`processint-1`, `processint-2`, `process-1`). An overload whose slug
repeats no earlier heading keeps the plain slug, so its anchor is unchanged. Single-file output numbers
the same way: `CompactHeadingMarkdownWriter` applies the GitHub rule document-wide, and single-file
output writes no links to its own headings.

All three allocators use `PageAnchorAllocator` (the github-slugger `Slug` and its numbering), the
allocator `CompactHeadingMarkdownWriter` also uses, so anchors are numbered alike in every output format;
the emitter has no slug or numbering function of its own.

*No prose heading reaches a page.* The allocators count only the headings the emitter writes, and their
ids feed links written before the page (other pages' rows and cref links). Doc-comment text is written on
the same pages, so a heading inside it (`## Process` in an overload's remarks, or `Title` over `---`)
would take an id the allocator never saw and renumber every later heading of the same slug. The emitter
relies on `XmlDocReader` returning doc text whose heading syntax is escaped and whose XML-escaped `<` is
escaped (see *XmlDocReader*, "Doc prose escaping"), so every heading of a page is one the emitter wrote
and the computed ids hold whatever the prose contains.

*Anchor ids that changed when the emitter moved to `PageAnchorAllocator`.* The earlier slug kept only
UTF-16 letters and digits (`char.IsLetterOrDigit`), `-`, and `_`; github-slugger, which GitHub uses, also
keeps the characters below. An overload, combined-page, or operator anchor (and so the overload and
combined-page links of the type page rows, the operator rows, and cref links) changes only when its
heading or anchor text — a member name, a parameter type name, or a page key — contains one of them:

| Characters | Earlier id | Id now (github-slugger) | In a C# identifier? |
| --- | --- | --- | --- |
| `İ` (U+0130) | kept as `İ` | `i` followed by U+0307 | yes |
| Combining marks (Mn, Mc), such as U+0301 or Devanagari vowel signs | dropped | kept | yes |
| Letter numbers (Nl), such as `Ⅻ` (U+216B) | dropped | kept, lower-cased (`ⅻ`) | yes |
| Connector punctuation other than `_`, such as `‿` (U+203F) or the full-width low line (U+FF3F) | dropped | kept | yes |
| Enclosing marks (Me), such as U+20DD | dropped | kept | no |
| Alphabetic symbols U+24B6–U+24E9 and U+1F130–U+1F189, such as `Ⓐ` | dropped | kept, lower-cased | no |
| Letters, digits, and marks outside the Basic Multilingual Plane | dropped | kept | no |

A later heading of the same page can be renumbered too, when an earlier heading's old slug was empty or
shorter: a method group `Ⅻ` had the ids `""`, `""`, and `int` for its H1 `Ⅻ` and its overloads `Ⅻ()` and
`Ⅻ(int)`, and now has `ⅻ`, `ⅻ-1`, and `ⅻint`. In every such case the old id differed from the id GitHub
gives the heading, so every change fixes a broken link; every other id is byte-identical. The rows marked
"no" can only come from metadata written by another language. The escaping change of the same move (see
*Generic Names, Escaping and Navigation*) adds only backslashes, so it changes no id.

**WriteParameterTable** (private static): Writes the Parameters table (Parameter, Type, Description) of a method, an
indexer, or a delegate from `DotNetEmitter.GetDocumentedParameters`: each parameter's declaration with any default, its
linked type with its `ref`/`out`/`in` and `params` keywords, and its description from
`DotNetEmitter.GetParameterDescription` (the `<param>` text, else the standard sentence of a synthesized record member's
parameter, else the placeholder). Writes nothing for a member without parameters. Shared by `WriteMethodDocumentation`,
`WriteNonMethodMemberContent`, and `WriteDelegateSections`, so an indexer and a delegate document their parameters
exactly as a method does.

**WriteNestedTypePage** (via recursive `WriteTypePage`): Writes a dedicated Markdown page for each visible nested type
under its containing type's folder.

- *Parameters*: `TypePageWriteContext ctx` — context for the nested type, where `NamespaceFolderPath` is set to
  `{parentNamespaceFolderPath}/{GetTypeFileName(containingType)}` and `Type` is the nested type definition.
- *Returns*: `void`
- *Path pattern*:
  `factory.CreateMarkdown("{namespaceFolderPath}/{GetTypeFileName(containingType)}", GetTypeFileName(nestedType))` — the
  nested type's page is placed under its containing type's folder segment.
- *Algorithm*: Called from `WriteTypePage` for each element of `GetVisibleNestedTypes(ctx.Type)`, which applies the
  visibility, obsolete, and exclude-pattern filters (so an obsolete or excluded nested type gets neither a Nested
  Types row nor a page, and nor do the types nested in it). Each nested type's
  page is written by recursively calling `WriteTypePage` with the updated context; the nested type's own members are
  iterated and documented on that page following the same process as any other type page.

**WriteMemberPage** (private static): Creates the dedicated detail page for a single
non-overloaded, non-collision member.

- *Parameters*: `TypePageWriteContext ctx` — type-level write context providing factory,
  namespace name, namespace folder path, type definition, XML docs, and resolver.
  `IMemberDefinition member` — the member to document. `string memberId` — the pre-computed
  XML-doc member ID for documentation lookups.
- *Returns*: `void`
- *Algorithm*: Computes `sanitizedName` via `GetSanitizedMemberFileName`; creates the page
  writer at `{namespaceFolderPath}/{GetTypeFileName(type)}/{sanitizedName}.md`; writes an H1
  heading using `GetMemberDisplayName`; if `member` is a `MethodDefinition`, creates a
  `SortedSet<ExternalTypeInfo>`, calls `WriteMethodDocumentation`, and emits the external types
  section via `WriteExternalTypesSection`; otherwise delegates to
  `WriteNonMethodMemberContent` with an empty external types accumulator.

**ProcessSingleMember** (private static): Handles a single non-overloaded,
non-collision member by writing its dedicated page and adding one row to the
appropriate per-kind accumulator on the containing type page.

- *Parameters*: `TypePageWriteContext ctx`, `IMemberDefinition member`,
  plus per-kind row accumulators and an `externalTypes` accumulator.
- *Returns*: `void`
- *Algorithm*: Computes the member ID, summary, type name, display name, and
  sanitized file name; creates the member's dedicated page via `WriteMemberPage`;
  adds one table row to `constructorRows`, `methodRows`, `propertyRows`,
  `fieldRows`, or `eventRows` depending on the member kind.

**ProcessOverloadGroup** (private static): Handles a pure method overload group
by writing a single consolidated overload page and adding one representative row
to the appropriate per-kind accumulator.

- *Parameters*: `TypePageWriteContext ctx`,
  `IReadOnlyList<IMemberDefinition> group` — all overloads sharing the same key,
  plus `constructorRows`, `methodRows`, and `externalTypes` accumulators.
- *Returns*: `void`
- *Algorithm*: Orders overloads by generic-parameter count, then by value-parameter
  count, then by parameter type name list (deterministic selection of representative);
  calls `WriteMethodOverloadPage`; adds one row linking to the shared overload page,
  using `GetMethodGroupDisplayName` for the display text.

**ProcessCollisionMember** (private static): Handles one member from a
residual shared-approved-name group; writes the combined page on first
encounter and adds the member's row to the appropriate per-kind accumulator.

- *Parameters*: `TypePageWriteContext ctx`, `IMemberDefinition member`,
  `IReadOnlyList<IMemberDefinition> group`, `string lowerKey`,
  `HashSet<string> writtenLowerKeys`, per-kind row accumulators, and `externalTypes`.
- *Returns*: `void`
- *Algorithm*: Calls `WriteCombinedMemberPage` when `writtenLowerKeys.Add(lowerKey)`
  succeeds (first visit); regardless, adds one row for this member linking to its own
  section of the shared page, `{lowerKey}.md#{anchor}`, with the anchor from `BuildCombinedPageAnchors`.

**WriteNonMethodMemberContent** (private static): Writes the signature, summary,
returns, exceptions, remarks, and example documentation sections for a single
non-method member (property, field, or event) to the supplied Markdown writer.

- *Parameters*: `IMarkdownWriter writer`, `IMemberDefinition member`,
  `string memberId`, `MethodDocContext ctx` — provides namespace name, XML docs,
  resolver, current folder, and external type accumulator.
- *Returns*: `void`
- *Algorithm*: Emits the C# member signature via `writer.WriteSignature("csharp", ...)`, which produces a fenced C# code
  block; fetches the XML summary via `GetSummaryMarkdown` and the remarks text before deciding what to write (same
  placeholder-suppression rule as `WriteMethodDocumentation` — see "Placeholder Suppression" below); for an indexer
  writes the Parameters table of its index parameters through `WriteParameterTable`; emits returns,
  exceptions, remarks, and example sections when present, following the same pattern as `WriteMethodDocumentation` for
  non-method member kinds.

#### BuildMemberPageIndex and BuildCrefLinkContext

**BuildMemberPageIndex** (`internal static`): Pure function computing, for
every emitted member of a type, the page key it will end up on (overload
grouping, operator grouping, case-insensitive-filename-collision grouping,
single-member fallback) without writing any Markdown, returning a map from
each emitted member's XML-doc ID to its page key.

- *Parameters*: `TypeDefinition type` — the type whose members to index;
  `string namespaceFolderPath` — folder path of `type`'s own page; `Func
  <IMemberDefinition, bool> isMemberEmitted` — visibility predicate deciding
  which members are included (typically `DotNetEmitter.ShouldIncludeMember`).
- *Returns*: `IReadOnlyDictionary<string, string>` — `DotNetEmitter.BuildMemberId(member)
  -> "{folder}/{fileNameNoExt}"` for every member where `isMemberEmitted(member)`
  is `true`.
- *Why this exists*: `CrefTargetResolver`/`XmlDocReader` cross-reference
  linking needs to answer "what page will member X end up on" for every
  member in the assembly *before* any page is written. The actual page
  writer (`ProcessTypeMembers` and the methods it calls —
  `ProcessSingleMember`/`ProcessOverloadGroup`/`ProcessCollisionMember`)
  interleaves this grouping decision with immediate table-row accumulation
  and Markdown writing, in an order that does not separate cleanly into a
  single function both call. Rather than duplicate the grouping decision
  wholesale (which previously caused a real desync — see the
  `DotNetGenerator.CollectTypeCrefLinkIndex` note on nested-type pages), the
  three sub-decisions that actually determine a page's file name are each
  factored into their own small, shared, Markdown-free helper that both
  `BuildMemberPageIndex` and the page writer call identically:
  - `GroupMembersByFileName` — groups members by case-insensitive sanitized
    file name. Used by both `BuildMemberPageIndex` and `ProcessTypeMembers`.
  - `GetOrderedOverloads` — deterministically orders a pure method overload
    group so its first entry is always the chosen representative. Used by
    `BuildMemberPageIndex` (via `DecideGroupPageFileName`) and
    `ProcessOverloadGroup`.
  - `DecideGroupPageFileName` — given a group and its case-insensitive key,
    returns the single page file name every member in the group links to
    (the lone member's own name, the representative overload's name, or the
    shared collision key). Used directly by `BuildMemberPageIndex`; its
    per-branch logic mirrors what `ProcessOverloadGroup`/
    `ProcessCollisionMember` independently compute for the pages they write.
  - `BuildGroupAnchors` — gives each member of a group the anchor of its section on the shared page:
    `BuildOverloadAnchors` for a pure overload group, `BuildCombinedPageAnchors` for any other shared page, and
    none for a single-member page. These are the maps the page writer itself uses for the rows and headings of the
    same page, so a cref link names a section the page has.

  This leaves the table-row accumulation and Markdown-writing responsibilities
  of `ProcessTypeMembers` and its helpers free to stay separate from indexing,
  while guaranteeing the file-name decision itself — the one fact that must
  match exactly for cref links to resolve to real pages — cannot drift between
  the index and the writer. Overall correctness is additionally verified by
  an end-to-end integration test (see `DotNetEmitterGradualDisclosureTests`)
  asserting that every page key `BuildMemberPageIndex` returns matches an
  actually-written Markdown file for the test fixtures.
- *Callers*: `DotNetGenerator.CollectTypeCrefLinkIndex` (merges every type's
  result into the assembly-wide `DotNetAstModel.MemberPageIndex`).

**BuildCrefLinkContext** (private): Constructs a `CrefLinkContext` scoped to a
given folder, bound to the ambient model's cref-linking indices and the
emitter's own visibility delegates.

- *Parameters*: `string currentFolder` — folder path of the Markdown file
  about to be rendered.
- *Returns*: `CrefLinkContext` — with `Targets` bound to
  `_model.CrefTargets`, `Resolver` bound to the model's `TypeLinkResolver`,
  `MemberPageIndex` bound to `_model.MemberPageIndex`, `IsTypeEmitted`/
  `IsMemberEmitted` bound to membership in `_model.EmittedTypeIds` and
  `_model.MemberPageIndex` (both built from this emitter's own visibility rules, so
  visibility logic is never duplicated), and `CurrentFolder` set to the
  supplied folder.
- *Usage pattern*: Built once per type-processing pass at the folder level
  where it first becomes relevant (e.g. once per `WriteNamespacePage` call,
  once per `WriteTypePage`/`WriteNestedTypesSection` call) rather than freshly
  per XML-doc getter call site, since it is mostly stable per current folder.
  Page-writer methods that execute at a deeper folder than their caller (e.g.
  `WriteMemberPage` relative to `WriteTypePage`) derive a re-scoped
  `CrefLinkContext` via the C# record `with` expression (`linkContext with {
  CurrentFolder = memberFolder }`) rather than calling `BuildCrefLinkContext`
  again or threading the emitter instance itself into those (mostly `static`)
  page-writer methods — consistent with the existing `TypePageWriteContext`/
  `MethodDocContext` context-record pattern this class already uses to avoid
  passing the emitter instance into its static helpers.
- *Call sites*: Every `ctx.XmlDocs.Get*` call this class makes (except
  `GetExceptions`/`GetExceptionDetails`, explicitly out of scope for linking)
  passes the resulting (or re-scoped) `CrefLinkContext` as its trailing
  argument, so a resolvable intra-assembly `<see cref>`/`<seealso cref>`
  reference renders as a real Markdown link instead of the plain code-span
  fallback.

`WriteTypeHeaderSections`, `WriteNonMethodMemberContent`, and
`WriteMethodDocumentation` each fetch the member's (or type's) remarks text
*before* deciding whether to emit `DotNetEmitter.NoDescriptionPlaceholder`
("No description provided."): the placeholder is written only when BOTH the
summary AND the remarks are absent. When a summary is absent but remarks
content is present, nothing is written in the summary's place — the remarks
paragraph, emitted immediately afterward, carries the description instead.

This scoping applies ONLY to member-detail-page and type-page bodies, which
render both summary and remarks. Table-cell summary fallback (the nested-types
table, per-kind member-row tables, and overload-group tables on a type page)
deliberately keeps the unconditional placeholder-on-empty-summary behavior
unchanged, since table cells never render remarks — the placeholder remains
the only signal available in that compact context.

**WriteExampleParts** (private static): Renders example blocks from
`XmlDocReader.GetExampleBlocks` (or `NamespaceDescription.GetExampleParts`). Each code
block is written as a fenced block tagged with its own language (so one example can mix
XML and PowerShell); prose blocks carry an empty language and are written as paragraphs,
never fenced.

**WriteBreadcrumb** (private static): Writes one navigation paragraph of the form
`[API Reference](rel/api.md) › [Namespace](rel) › [Outer](rel) › [Type](rel)` as the first paragraph after the page's
H1, on type, member, overload, operators and combined pages. It is written only in
gradual-disclosure output; single-file output has no breadcrumbs.

- *Algorithm*: Always starts with an `API Reference` crumb linking to `api.md` relative to the current page folder (also
  for global-namespace pages). Builds the chain of declaring types from the outermost to the page's type. Recovers the
  namespace folder by dropping one folder segment per nested level from the type's folder path (so nested and dotted
  namespace folders resolve correctly). Emits the namespace crumb whenever a namespace folder exists; a global-namespace
  type gets a `(global namespace)` crumb linking to the synthetic `global-namespace` page. Then emits one crumb per
  chain entry using the flattened-arity page key, linked relative to the current page folder; the type itself is
  included only when `includeType` is true (member, overload, operators and combined pages), because a type page already
  shows its own name as H1. Crumbs are joined with the `BreadcrumbSeparator` constant (`" › "`), and the paragraph is
  followed by a blank line.
- Types declared without a namespace (the empty namespace) are documented on a synthetic
  namespace page whose folder and file short name is `global-namespace`
  (`DotNetEmitter.GetNamespaceFolderPath("")`); the H1, the `api.md` link text and the
  breadcrumb crumb use the display name `(global namespace)`
  (`DotNetEmitter.GetNamespaceDisplayName`). The global namespace is a sibling root: it has
  no child namespaces and appears first in `api.md` because the empty string sorts first.
  Output for assemblies without global types is unchanged. A real namespace named
  `global-namespace` would collide with the synthetic page and is not supported.

**Parameter tables and signatures**: parameter type cells are built with
`CreateNullability(p.CustomAttributes, method)` so per-type nullable annotations (including
nested generic arguments and return types such as `Func<...>`) are kept; the name cell is
built with `DotNetEmitter.WithDefault` so optional parameters show their C#-source default
(null, default, enum, boolean, numeric, string, char and long constants). Init-only
properties render `init`, generic methods list type parameters and constraints, and type
signatures show record, record struct and readonly struct kinds.

#### Row names and visibility

Overview rows use `GetMemberRowName` (accessibility marker plus the full parameter list); overload
group rows use the representative's marker and the group display name. `TypePageWriteContext` and
`MethodDocContext` carry the configured `ApiVisibility` so signatures hide invisible accessors.

#### C# 14 extension members

The members of a static class's C# 14 extension blocks (see *C# 14 extension blocks* in the DotNetEmitter
design) share the class's page allocation: `CollectTypePageMembers` and `BuildMemberPageIndex` both take
`GetVisibleMembers` (or the candidates filtered by `isMemberEmitted`) together with
`GetExtensionCandidateMembers`, in the same order, so `GroupMembersByFileName`, `DecideGroupPageFileName`,
`GetOrderedOverloads`, the overload anchors, and the operators page with its anchors (`OrderOperators`,
`BuildOperatorAnchors`) make one set of decisions for the whole folder, and every page key in the index is
a page that is written. File names come from the class's entries in the name registry, where
`DotNetNames.RegisterType` registers the extension members by name.

- *Row routing*: `MemberRowBuckets.ExtensionRows` collects the rows of each block, keyed by its marker type.
  `ProcessSingleMember` and `ProcessCollisionMember` route an extension member's row (Member, Type, Description) to its
  block. Extension properties with the same name in different blocks form a collision group, so
  `WriteCombinedMemberPage` writes them on one shared page with one `## extension(R).Name (Property)` section each, and
  each block's row links to its own section of that page (`BuildCombinedPageAnchors`). `ProcessOverloadGroup` keeps its
  single representative row for a group without extension members; a group with one (an extension method named like a
  classic method or like a method of another block) still gets one shared overload page, but `AddOverloadRows` adds one
  row per overload, linked to its section (`BuildOverloadAnchors`), in the Methods table or under its block.
- *Type page*: after the type's own member tables, `WriteTypeOperatorsSection` writes the operators page for all
  operators but the `## Operators` summary section only when the type declares an operator of its own (a static class
  cannot), and `WriteExtensionMembersSection` writes `## Extension Members` with one `###` sub-section per visible block
  (`GetVisibleExtensionBlocks`): the declaration without constraints as heading, the full declaration as signature, the
  block's summary, remarks, examples, and See also paragraph from the marker type's documentation ID (no placeholder,
  because C# does not require block documentation), a Type Parameters table, a Receiver table for a named receiver, and
  a Member | Type | Description table of the routed rows followed by the block's operators, linked to their anchors on
  the operators page. The External Types section follows and includes the types of these tables.
- *Member sections*: `WriteMethodDocumentation` writes `BuildMemberSignature` (the scoped signature of an
  extension member, the unchanged method signature otherwise), the rows of `BuildMemberTypeParameterRows`
  (the block's type parameters, then the method's), and `WriteReceiverTable` before the Parameters table;
  `WriteNonMethodMemberContent` writes the same type-parameter and receiver tables for an extension property.
  The headings come from `GetMemberDisplayName`/`BuildMethodDisplayName`, which prefix the receiver
  (`extension(ExtensionReceiver).Doubled`), so both anchor allocators number exactly the headings written.
- *Cref aliases*: `BuildMemberPageIndex` maps the documentation ID of every implementation method of an
  indexed extension member (`DotNetExtensionBlocks.GetImplementations`) to the member's page key, with its
  anchor, so a cref in static-call syntax (`E.M(R, int)`, `E.get_P(R)`) links to the member too.

Types without extension blocks take none of these branches, so their pages are unchanged.

### Path Conventions

The assembly index page (`api.md`) also writes a `## File Naming and Path Convention`
appendix section containing a two-column table (`Symbol kind`, `Path pattern`) that
documents all path rules in human-readable form. This appendix is written at the end
of `api.md` after the all-namespaces table so the namespace table is the first visible
content. The convention table covers root namespace, child namespace, type, nested type,
member, and operators page patterns.

- Assembly index: `factory.CreateMarkdown("", "api")`
- Namespace summary: `factory.CreateMarkdown(subFolder, shortName)` where `subFolder`
  and `shortName` are produced by splitting `namespaceFolderPath` at the last separator
  (e.g. for `ApiMark.DotNet.Fixtures`, `subFolder=""` and `shortName="ApiMark.DotNet.Fixtures"`)
- All names below are produced by `DotNetEmitter.GetTypeFileName` and `GetSanitizedMemberFileName`
  which read the names approved by the symbol-name registry (`DotNetNames`; rules in
  `docs/design/api-mark-core/file-naming-rules.md`). Known limit: external-assembly type links use the
  predictable name, because the other package's collisions are not known.
- Type page: `factory.CreateMarkdown(namespaceFolderPath, GetTypeFileName(type))`
  where `GetTypeFileName` starts from `FlattenArity`, which replaces backtick-arity notation
  (e.g. ``SampleGenericClass`1``) with brace arity (`SampleGenericClass{1}`); the registry then
  applies the escape, reserved-name, and collision rules. This is distinct
  from `StripArity`, which removes the arity suffix entirely and is used for display names.
- Member detail:
  `factory.CreateMarkdown("{namespaceFolderPath}/{GetTypeFileName(type)}", GetSanitizedMemberFileName(member, type))`
- Operators page: `factory.CreateMarkdown("{namespaceFolderPath}/{GetTypeFileName(type)}", "operators")`
  (a member literally named `operators` is displaced to `operators-2` so the pages cannot collide)
- Residual combined page: `factory.CreateMarkdown("{namespaceFolderPath}/{GetTypeFileName(type)}", lowerKey)`
  where `lowerKey` is `GetSanitizedMemberFileName(member, type)` lower-cased; used only for a
  non-overload group that still shares one approved name

### Error Handling

Every page writer is completed (`IMarkdownWriter.Complete`) once its page is fully written, on every
path that finishes the page (including the early returns of a page with nothing more to list), and
is then disposed by its `using` declaration. When writing a page throws, its writer is disposed
without completion, so that page is not published and an earlier page at its path is kept; the
exception propagates.

Exceptions from `IMarkdownWriterFactory.CreateMarkdown` or from writer methods
propagate unchanged to the caller. No exceptions are caught or suppressed by
this class.

### Dependencies

- **MarkdownFragment** (ApiMarkCore) — writes the library description (landing text) and a namespace's Markdown text
  with their headings demoted below the page heading.
- **DotNetEmitter** — parent emitter providing shared static helpers.
- **DotNetAstModel** — provides assembly data, including `CrefTargets` and
  `MemberPageIndex` used for cref cross-reference linking.
- **TypeLinkResolver** — used to resolve type references to Markdown links in
  table cells, and (via `CrefLinkContext`) to resolve `<see cref>`/`<seealso
  cref>` references to Markdown links.
- **CrefTargetResolver** (indirectly, via `_model.CrefTargets` bundled into a
  `CrefLinkContext`) — used to decide whether a cref targets a symbol
  declared in the documented assembly.
- **XmlDocReader** — used to retrieve documentation text for each member.
- **MarkdownEscaper** (ApiMarkCore) — `EscapeCompact`, through `DotNetEmitter.EscapeMarkdownHeading`.
- **PageAnchorAllocator** (ApiMarkCore) — the shared github-slugger heading slug and the per-page id
  numbering used by `BuildOverloadAnchors`, `BuildCombinedPageAnchors`, and `BuildOperatorAnchors`.
- **IMarkdownWriterFactory** — received from `DotNetEmitter.Emit`.

### Callers

- **DotNetEmitter.Emit** — constructs and calls this class when the format is
  not SingleFile.

### External Interfaces

N/A — this is an internal class with no external interfaces exposed beyond its assembly.

### Generic Names, Escaping and Navigation

- `DotNetEmitter.EscapeMarkdownHeading`, which applies the shared `MarkdownEscaper.EscapeCompact` rule (see
  *MarkdownEscaper*), escapes every name built from raw text in a heading, breadcrumb, link label, or table cell:
  type and member names, namespace names (index rows, the "Start here" link, the namespace H1, the
  child-namespace rows, and both breadcrumbs), the inherited-member names, the shared lowercase key of a
  combined page, the parameter name cell with its default value (escaped as a whole cell, so a string default
  such as `"[a](b)"` cannot form a link), and the External Types namespace cell. `Linkify` output is already
  escaped and is never escaped again. Escaping adds only backslashes (and joins line breaks), so every computed
  anchor is unchanged. Compared with the escaping the emitter used before it moved to `MarkdownEscaper`, a `$`
  (GitHub math), an `&` before any ASCII letter or `#`, and the first `#` of a trailing run a heading would strip
  as its closing sequence are now escaped as well; balanced brackets such as `int[]` stay unescaped.
- The "Inherited from" heading of a base type without a page (`LinkifyInheritedDeclaringType`) writes the raw
  simplified name in a code span (`` `InternalBase<int>` ``), not escaped text, because a backslash is literal
  inside a code span. Both the code span and the link keep the nullable annotations of the type arguments as their
  owner declares them (`DotNetEmitter.CreateInheritedDeclaringTypeNullability`), as does the single-file paragraph.
- Overload group rows list the distinct linkified return types in overload order (`void` included).
- A Type or Returns cell of a member that returns by reference, or of a `ref` field, starts with
  `DotNetEmitter.GetMemberTypeRefKeyword` (`ref int`, `ref readonly int`, and `ref int, ref readonly int` for an
  overload group whose overloads differ), in
  `ProcessSingleMember`, `ProcessOverloadGroup`, and `ProcessCollisionMember` alike, because the link resolver
  unwraps the by-reference type to its element type.
- Overload group rows use the shared summary only when every overload has the same non-empty summary;
  otherwise (including when any overload has no summary) the
  neutral text `Overloaded; see the member page.` replaces the first overload's summary.
- `BuildMemberPageIndex` appends `#anchor` to the page key of every member on a shared overload page; the anchor is the
  id `BuildOverloadAnchors` computes for the overload's heading: `PageAnchorAllocator.Slug` of the escaped
  overload heading (github-slugger: lowercase; keep letters, marks, digits, letter numbers, connector punctuation,
  and `-`; spaces become `-`; drop the rest),
  numbered `-1`, `-2` in page order when it repeats the slug of the page heading or of an earlier overload heading
  (`Process(int)` and `Process(int[])`). An operator gets the explicit anchor `BuildOperatorAnchors` assigns it on the
  operators page (`operators#operator-plus-vector-vector`), unique among every heading id and explicit anchor of the
  page, because a heading slug would drop the operator symbol and make `operator +(V, V)` and `operator *(V, V)` share
  `operator-v-v`. `TypeLinkResolver.LinkifyResolvedMember` splits the fragment off, relativizes the page part, and
  re-appends it. Overload and operator crefs therefore link to the exact section, and a checked operator or checked
  conversion never shares an anchor with its unchecked counterpart. A member of a combined page (an indexer
  overload, `Item[int] (Property)`) gets the id `BuildCombinedPageAnchors` computes for its section heading,
  numbered the same way, and its overview row links to the same anchor.
- Example blocks and the Type Parameters table belong to the overload that documents them, so they
  appear only under that overload's heading.
- Generic type pages carry a `## Type Parameters` table (from `<typeparam>`, placeholder when
  missing) after the examples; only the type's own parameters (the last *arity* parameters) are listed,
  so a nested type does not repeat its host's. Signatures append `where` clauses.
- Type and member files use the brace-arity form `Name{arity}` (for example `PropertyEditorRegistry{1}.md`).
  `Foo`, `Foo<T>` and `Foo<T1, T2>` map to `Foo.md`, `Foo{1}.md` and `Foo{2}.md`, and a type named `Foo1`
  keeps `Foo1.md`. All names are approved once by the symbol-name registry (`DotNetNames`); the emitters
  and the link resolver only read them, so page keys and links cannot diverge.
  Readable names appear in headings and link text. A constructed type nested in a generic type reads
  `GenericOuter<int>.GenericInner<string>` in signatures, headings, rows, and link text, but page and file
  names deliberately keep the existing NR-13 form, in which the nested argument is flattened
  (`IGenericSource{GenericInner{int-string}}.GetItem`), so existing file names and links stay stable.
- Namespace pages begin with `[API Reference](api.md) › ancestors › This`; only ancestors that have
  pages are linked and the current namespace is plain text.
- `api.md` starts with a `**Start here:**` link to the namespace with the most types (first
  in ordinal order on ties) and a Key Types column of up to three types, documented first.
- A text-only `<example>` is rendered as prose; only `<code>` produces a fenced block.
