## DotNetEmitterGradualDisclosure

<!-- cspell:ignore processint resetint resetstring anchorclash itemint itemstring extensionstringsize extensionref intsize yint xint caféint -->

### Verification Approach

`DotNetEmitterGradualDisclosure` is integration-tested by parsing a fixture
assembly and calling `Emit` with `OutputFormat.GradualDisclosure` and an
`InMemoryMarkdownWriterFactory`. Tests inspect the set of created writer keys
and the content written to specific pages. No internal production components
are mocked beyond the in-memory factory.

### Test Environment

Tests require the compiled fixture assembly, its XML documentation file, and
the `InMemoryMarkdownWriterFactory` from `ApiMark.Core.TestHelpers`. No external
service or network dependency is needed.

### Acceptance Criteria

- All `DotNetEmitterGradualDisclosure` tests pass with zero failures.
- The api index page is created with the expected assembly name heading.
- When the assembly carries an `AssemblyDescriptionAttribute`, its value is emitted as a
  paragraph on the api index page after the assembly-level heading.
- When an explicit `LibraryDescription` option is supplied, its value is emitted as the
  paragraph instead of the compiled `AssemblyDescriptionAttribute` value.
- A namespace summary page is created for each namespace in the fixture assembly.
- A type page is created for each visible type in each namespace.
- At least one member detail page is created for a visible member of a visible type.
- Members whose names differ only in case receive separate pages (`Name`, `name-2`) chosen by the registry.
- A type with pure method overloads produces a consolidated method overload page.
- A type with operator overloads produces an `operators.md` page.
- A type with a nested type produces a dedicated page under the containing type's folder.
- When a namespace has NamespaceDoc remarks and example parts, they are emitted on the namespace page after the summary
  (remarks as a paragraph, example code as a fenced code block).
- A type whose `<remarks>` contains a `<list type="number">` renders the list as ordered Markdown items on the type
  page.
- A type whose `<summary>` contains a `<list type="number">` renders the list as real multi-line ordered Markdown items
  on the type page body, with trailing prose as a separate paragraph.
- A member with no `<summary>` but present `<remarks>` content does not show the "No description provided." placeholder
  on its detail page, and the remarks content is shown.
- A member with neither `<summary>` nor `<remarks>` still shows the "No description provided." placeholder on its detail
  page (regression guard).
- A `<see cref>` to a visible intra-assembly type renders as a Markdown link in gradual-disclosure output.
- A `<see cref>` to a visible intra-assembly member renders as a Markdown link in gradual-disclosure output.
- A `<see cref>` to a member filtered out by visibility renders as plain code-span text with no link.
- A `<see cref>` to an external framework type renders as plain code-span text with no link.
- A malformed/unresolvable `<see cref>` renders as plain code-span text with no link.
- A `<seealso cref>` to a visible intra-assembly type renders as a Markdown link.
- Every entry in `DotNetAstModel.MemberPageIndex` corresponds to a page actually written during `Emit`.
- Type, member, overload, operators, combined, nested-type and nested-member pages start with the expected breadcrumb
  paragraph.
- Parameter tables show default values of every supported constant kind and per-type nullability.
- Init-only properties render `init`; generic method signatures include type parameters and constraints; record and
  struct kind keywords are correct.
- Each fenced example block carries its own language; prose example parts are not fenced.
- A delegate page documents the delegate's `<param>`, `<returns>`, and `<exception>` in Parameters, Returns, and
  Exceptions sections after Type Parameters, with an External Types section for external parameter types.
- Type, member, extension-block, and namespace pages write the `<seealso>` references as a `**See also:**` paragraph
  (before any section heading on a type page, last on a member page), and property and indexer pages a `**Value:**`
  paragraph.
- At the `All` tier a static constructor written in source is listed after the instance constructors on the
  constructors' page as `static Type()`; below `All`, and for a synthesized static constructor, it is not listed.
- A derived positional record's primary constructor shows the standard constructor sentence.

### Test Scenarios

**Api index page is created**: Verifies that the gradual-disclosure emitter
creates the `api` writer key, confirming that the top-level assembly entrypoint
is emitted as the first page in the output tree. This scenario is tested by
`DotNetEmitterGradualDisclosure_Emit_ValidModel_CreatesApiIndexPage`.

**Api index heading contains the assembly name**: Verifies that the api index
page includes a heading containing the fixture assembly name. This scenario is
tested by `DotNetEmitterGradualDisclosure_Emit_ValidModel_ApiIndexContainsAssemblyNameHeading`.

**Assembly description paragraph follows assembly heading on the api index page**:
Verifies that when the assembly carries an `AssemblyDescriptionAttribute`, its
value is emitted as a paragraph immediately after the assembly-level heading on
the api index page. This scenario is tested by
`DotNetEmitterGradualDisclosure_Emit_AssemblyWithDescription_EmitsDescriptionParagraph`.

**Explicit LibraryDescription overrides the compiled attribute**: Verifies that
when `DotNetGeneratorOptions.LibraryDescription` is supplied, its value is emitted
as the introductory paragraph on the api index page instead of the assembly's
compiled `AssemblyDescriptionAttribute` value. This scenario is tested by
`DotNetEmitterGradualDisclosure_Emit_LibraryDescriptionSupplied_OverridesAssemblyDescription`.

**Namespace page is created for the fixture namespace**: Verifies that a writer
whose key contains the fixture namespace name is created. This scenario is tested
by `DotNetEmitterGradualDisclosure_Emit_ValidModel_CreatesNamespacePage`.

**NamespaceDoc remarks appear on the namespace page**: Verifies that a namespace
carrying a NamespaceDoc carrier with `<remarks>` has that remarks text emitted as a
paragraph on the namespace page after the summary. This scenario is tested by
`DotNetEmitterGradualDisclosure_Emit_NamespaceWithDoc_EmitsNamespaceRemarks`.

**NamespaceDoc example is emitted as a code block on the namespace page**: Verifies
that a namespace carrying a NamespaceDoc carrier with `<example><code>` has that
example emitted as a fenced code block on the namespace page. This scenario is tested
by `DotNetEmitterGradualDisclosure_Emit_NamespaceWithDoc_EmitsNamespaceExampleCodeBlock`.

**Remarks numbered list renders as Markdown on the type page**: Verifies that a type
whose `<remarks>` contains a `<list type="number">` renders the list as `1. item`
ordered lines on its type page. This scenario is tested by
`DotNetEmitterGradualDisclosure_Emit_TypeWithListRemarks_RendersNumberedListInMarkdown`.

**Type page is created for SampleClass**: Verifies that a writer whose key
contains `SampleClass` is created, confirming that per-type pages are emitted for
all visible types. This scenario is tested by
`DotNetEmitterGradualDisclosure_Emit_ValidModel_CreatesTypePage`.

**Member detail page is created for SampleClass.Reset**: Verifies that a writer
whose key contains both `SampleClass` and `Reset` is created, confirming that
per-member detail pages are emitted for all visible members. This scenario is
tested by `DotNetEmitterGradualDisclosure_Emit_ValidModel_CreatesMemberDetailPage`.

**Case-twin members get separate pages for CaseCollisionClass**: Verifies that when
`CaseCollisionClass` has members whose names differ only in case (`name`
and `Name`), the emitter creates two pages, `Name` and `name-2`, chosen by the registry. This scenario is tested by
`DotNetEmitterGradualDisclosure_Emit_CaseCollision_CreatesSeparatePages`.

**Method overload page is created for overloaded methods**: Verifies that a type
with multiple overloads of the same method name produces a consolidated overload
page rather than separate pages per overload. This scenario is tested by
`DotNetEmitterGradualDisclosure_Emit_ValidModel_CreatesMethodOverloadPage`.

**Operators page is created for types with operator overloads**: Verifies that a
type defining operator overloads produces an `operators.md` page under the type
folder. This scenario is tested by
`DotNetEmitterGradualDisclosure_Emit_ValidModel_CreatesOperatorsPage`.

**Nested type page is created under the containing type's folder**: Verifies that
a type containing a nested type produces a dedicated page for that nested type
placed under the containing type's folder path. This scenario is tested by
`DotNetEmitterGradualDisclosure_Emit_ValidModel_CreatesNestedTypePage`.

**Nested Types section is written even when the containing type has no own
members**: Verifies that a type acting as a pure namespace-like container —
with no own members/operators, only a nested type — still has its Nested
Types section written and its nested type's page created, so that cref links
into the nested type (which `DotNetGenerator.CollectTypeCrefLinkIndex`
indexes unconditionally) never dangle. This scenario is tested using the
`TwoLevelNestedClass`/`Middle`/`Inner` fixture by
`DotNetGenerator_Generate_GradualDisclosure_MemberlessContainerType_WritesNestedTypePages`.

**Child namespace page is created**: Verifies that a child namespace (such as
`ApiMark.DotNet.Fixtures.Inner`) also produces a dedicated Markdown summary page,
confirming that child namespace enumeration works correctly. This scenario is tested by
`DotNetEmitterGradualDisclosure_Emit_ValidModel_CreatesChildNamespacePage`.

**Summary numbered list renders as multi-line Markdown on the type page body**:
Verifies that a type whose `<summary>` contains a `<list type="number">`
renders the list as real multi-line ordered Markdown items on the type page
body — a blank line before the list, each `1.` item on its own line, and
trailing prose following `</list>` as a separate paragraph — confirming the
type-page body switched from the single-line `GetSummary` to the multi-line
`GetSummaryMarkdown`. This scenario is tested by
`DotNetEmitterGradualDisclosure_Emit_TypeWithListSummary_RendersNumberedListInMarkdown`.

**Member with remarks-only content suppresses the placeholder and shows the
remarks**: Verifies that `GeneratedRegexClass.DigitsRegex` — whose compiled XML
documentation genuinely has only `<remarks>` and no `<summary>` — does not show
the "No description provided." placeholder on its member-detail page, and that
its remarks content is shown instead, confirming the placeholder-suppression
rule (summary absent AND remarks present ⇒ no placeholder). This scenario is
tested by
`DotNetEmitterGradualDisclosure_Emit_MemberWithRemarksOnly_SuppressesPlaceholderAndShowsRemarks`.

**Member with neither summary nor remarks still shows the placeholder
(regression guard)**: Verifies that, using a synthetic XML doc that omits any
`<member>` entry for `GeneratedRegexClass.DigitsRegex`, the member-detail page
still shows the "No description provided." placeholder — confirming the
placeholder is suppressed only when remarks content is actually present, not
unconditionally. This scenario is tested by
`DotNetEmitterGradualDisclosure_Emit_MemberWithNeitherSummaryNorRemarks_StillShowsPlaceholder`.

**Type with remarks-only content suppresses the placeholder and shows the
remarks on its type page**: Verifies that, using a synthetic XML doc override
that gives `SampleClass` only a `<remarks>` entry and no `<summary>`, the
placeholder-suppression rule applies identically at the type level — the
type's own page (distinguished from a same-named constructor member page by
its exact `<namespace-folder>/SampleClass` key) shows the remarks text and not
the "No description provided." placeholder. Exercises the type-level branch in
`WriteTypeHeaderSections` directly, which the member-level test above does not
cover. This scenario is tested by
`DotNetEmitterGradualDisclosure_Emit_TypeWithRemarksOnly_SuppressesPlaceholderAndShowsRemarksOnTypePage`.

**CrefLinking: see cref to a visible type renders as a Markdown link**:
Verifies end-to-end that a `<see cref>` pointing at another in-assembly,
visible type renders as a real relative Markdown link (code-span wrapped) in
gradual-disclosure output, confirming the full `CrefLinkContext`
construction/threading chain from `DotNetGenerator.Parse` through
`DotNetEmitterGradualDisclosure`'s page writers to `XmlDocReader` works
end-to-end. This scenario is tested by
`CrefLinking_SeeCrefToVisibleType_RendersAsMarkdownLink`.

**CrefLinking: see cref to a visible member renders as a Markdown link**:
Verifies the member counterpart: a `<see cref>` pointing at a visible
in-assembly member renders as a Markdown link resolved via
`DotNetAstModel.MemberPageIndex`. This scenario is tested by
`CrefLinking_SeeCrefToVisibleMember_RendersAsMarkdownLink`.

**CrefLinking: see cref to a member filtered out by visibility falls back
with no link**: Verifies that a `<see cref>` pointing at a member excluded
from the generated documentation by the active visibility settings renders
as plain code-span text, with no link, exactly as it did before this feature
existed. This scenario is tested by
`CrefLinking_SeeCrefToFilteredMember_RendersFallbackWithNoLink`.

**CrefLinking: see cref to an external type falls back with no link**:
Verifies that a `<see cref>` pointing at an external framework type (not
indexed by `CrefTargetResolver`) renders as plain code-span text, with no
link. This scenario is tested by
`CrefLinking_SeeCrefToExternalType_RendersFallbackWithNoLink`.

**CrefLinking: malformed cref falls back with no link**: Verifies that a
malformed/unresolvable cref string renders as plain code-span text, with no
link, matching today's fallback. This scenario is tested by
`CrefLinking_SeeCrefMalformed_RendersFallbackWithNoLink`.

**CrefLinking: seealso cref to a visible type renders as a Markdown link**:
Verifies that `<seealso cref>` (nested inside `<remarks>`) shares the same
end-to-end linking path as `<see cref>` in gradual-disclosure output. This
scenario is tested by
`CrefLinking_SeeAlsoCrefToVisibleType_RendersAsMarkdownLink`.

**CrefLinking: see cref in a namespace's NamespaceDoc remarks renders as a
Markdown link**: Verifies that `<see cref>` inside the `<remarks>` of a
`NamespaceDoc` carrier class is resolved and linkified on the namespace page,
using a `CrefLinkContext` scoped to the namespace page's own folder — the
same linking path as type- and member-level summaries, applied to
namespace-level prose. This scenario is tested by
`DotNetGenerator_NamespacePage_NamespaceDocRemarksSeeCref_RendersAsLink`.

**Every MemberPageIndex entry matches an actually-written page**: Verifies,
across the full fixture assembly, that every entry in
`DotNetAstModel.MemberPageIndex` (populated by `BuildMemberPageIndex` via
`DotNetGenerator.CollectTypeCrefLinkIndex`) corresponds to a page key that a
writer actually wrote during `Emit` — directly guarding against
`BuildMemberPageIndex`'s grouping logic silently drifting out of sync with
the real output of `ProcessTypeMembers`/`ProcessOverloadGroup`/
`ProcessCollisionMember`, since both the index builder and the page writer
now call the same extracted `GroupMembersByFileName`/`GetOrderedOverloads`/
`DecideGroupPageFileName` helpers but could in principle diverge again
through a future edit to only one call site. This scenario is tested by
`BuildMemberPageIndex_AllEntries_MatchActualWrittenPages`.

**Breadcrumbs on every page kind**: Arrange the fixture assembly. Act by emitting gradual
disclosure. Expected: the first paragraph of each type, member, overload, operators, combined,
nested-type and nested-member page is the relative breadcrumb with the expected crumbs and
`›` separator (type pages omit the type itself; other pages include it). Tested by
`DotNetEmitterGradualDisclosure_Emit_Pages_HaveRelativeBreadcrumbs`,
`DotNetEmitterGradualDisclosure_Emit_OverloadPage_HasBreadcrumb`,
`DotNetEmitterGradualDisclosure_Emit_NestedType_BreadcrumbsIncludeOuterType` and
`DotNetEmitterGradualDisclosure_Emit_MemberPage_FirstParagraphIsBreadcrumb`. Cross-reference
tests exempt only that first breadcrumb paragraph from the no-link check, so links in the
body are still checked.

**API Reference crumb on every page**: Arrange the fixtures assembly and the global-namespace fixtures
assembly. Act by emitting gradual disclosure and walking every page except `api.md`. Expected: the paragraph
after the H1 starts with `[API Reference](` and a relative link that resolves to `api.md`, and every link in the
breadcrumb resolves to an emitted page. Tested by
`DotNetEmitterGradualDisclosure_Emit_AllPages_HaveApiReferenceBreadcrumb` and
`DotNetEmitterGradualDisclosure_Emit_GlobalNamespacePages_HaveApiReferenceBreadcrumb`.

**Global-namespace types**: Arrange the `ApiMark.DotNet.Fixtures.Global` assembly, whose public
types are declared without a namespace. Act by emitting gradual disclosure. Expected: no
exception; a `global-namespace` page with H1 `(global namespace)` and type pages under
`global-namespace/`; an `api.md` row `[(global namespace)](global-namespace.md)` with the
type count; namespace-page links to the type pages; breadcrumbs starting with
`[(global namespace)]`; crefs and signature types linking to the global type pages. An
assembly without global types produces no `global-namespace` output. Tested by
`DotNetEmitterGradualDisclosure_Emit_GlobalNamespaceTypes_DoesNotThrowAndCreatesPages`,
`DotNetEmitterGradualDisclosure_Emit_GlobalNamespaceTypes_ApiIndexListsGlobalNamespace`,
`DotNetEmitterGradualDisclosure_Emit_GlobalNamespaceTypes_NamespacePageLinksToTypePages`,
`DotNetEmitterGradualDisclosure_Emit_GlobalNamespaceTypes_BreadcrumbLinksToGlobalNamespacePage`,
`DotNetEmitterGradualDisclosure_Emit_GlobalNamespaceTypes_CrefResolvesToTypePage`,
`DotNetEmitterGradualDisclosure_Emit_GlobalNamespaceTypes_SignatureTypeLinksToTypePage` and
`DotNetEmitterGradualDisclosure_Emit_NoGlobalNamespaceTypes_NoGlobalNamespaceOutput`.

**Parameter default values**: Arrange `DefaultValueClass` members covering null, default,
enum, bool, numeric, string, char and long defaults. Act by emitting. Expected: each parameter
table row shows the C#-source default. Tested by
`DotNetEmitterGradualDisclosure_Emit_DefaultValueParameter_ShowsDefaultInParameterTable`,
`DotNetEmitterGradualDisclosure_Emit_DefaultValueVariants_RenderDefaults` and
`DotNetEmitterGradualDisclosure_Emit_CharAndLongDefaults_RenderDefaults`.

**Per-type nullability**: Arrange nullable parameters and a `Func<...>` return. Expected:
each type keeps its own nullable flags. Tested by
`DotNetEmitterGradualDisclosure_Emit_NullableParameterAndFuncReturn_RendersPerTypeFlags`.

**Init accessors**: Expected: init-only properties render `init`. Tested by
`DotNetEmitterGradualDisclosure_Emit_InitOnlyProperties_RenderInitAccessor`.

**Generic method signatures**: Expected: the signature has the type parameters and `where`
constraints. Tested by
`DotNetEmitterGradualDisclosure_Emit_GenericMethod_SignatureHasTypeParametersAndConstraints`.

**Record and struct kinds**: Expected: type signatures show `record struct`,
`readonly record struct` and related kind keywords. Tested by
`DotNetEmitterGradualDisclosure_Emit_RecordAndStructKinds_ShowKindKeywords`.

**Example languages**: Arrange `LangExampleClass` and `LangParaExampleClass`. Expected: each
code block is fenced with its own language, and prose parts are paragraphs, not fences. Tested by
`DotNetEmitterGradualDisclosure_Emit_LangExample_TagsEachCodeBlockWithItsLanguage` and
`DotNetEmitterGradualDisclosure_Emit_LangExampleInPara_TagsCodeBlocksAndKeepsProseAsParagraphs`.

**Exact overview rows and headings**: Arrange the nullable, params, inheritance, and accessor
fixtures. Act by emitting gradual disclosure. Expected: exact Member and Type cells (names,
defaults, `params`, tuples, `?`), exact H1 headings, a `protected` marker on protected rows, rows
whose parameter text equals the signature block's, and no `void?` anywhere. Tested by
`DotNetEmitterGradualDisclosure_Emit_NullableMatrixAndParams_OverviewRowsMatchSignature`,
`DotNetEmitterGradualDisclosure_Emit_ParamsConstructor_OverviewRowShowsParams`,
`DotNetEmitterGradualDisclosure_Emit_MethodPageHeading_ShowsNullabilityAndParams`,
`DotNetEmitterGradualDisclosure_Emit_MatrixTypes_RowParametersEqualSignatureParameters`,
`DotNetEmitterGradualDisclosure_Emit_AllFixtures_NeverRenderNullableVoid`,
`DotNetEmitterGradualDisclosure_Emit_InheritanceShapes_PagesShowModifiers`,
`DotNetEmitterGradualDisclosure_Emit_ProtectedMember_OverviewRowHasProtectedMarker`, and
`DotNetEmitterGradualDisclosure_Emit_AccessorShapes_PageSignatureHonorsVisibility`.

**Overload index and escaped headings**: Arrange the `OverloadMatrix` fixtures (non-generic and
generic containing types; `ToAvalonia` with four return types; `Scale` with a repeated return type;
non-generic and generic `Transact`; text-only example on `Pick<T>`). Act by emitting gradual
disclosure. Expected: the Returns cell lists distinct return types in overload order
(`decimal, float, long, char[]`; `double`; `int, T`), headings are escaped (`Transact\<T\>(Func\<T\>)`),
the `<example><code>` block appears only after the generic overload heading, a text-only example is a
paragraph, and no heading or link label contains an unescaped angle bracket. Tested by
`DotNetEmitterGradualDisclosure_Emit_OverloadGroupRow_ListsDistinctReturnTypesInOrder`,
`DotNetEmitterGradualDisclosure_Emit_OverloadPage_EscapesGenericHeadings`,
`DotNetEmitterGradualDisclosure_Emit_OverloadPage_ExampleAttachedToDocumentingOverload`,
`DotNetEmitterGradualDisclosure_Emit_TextOnlyExample_RendersAsProse`, and
`DotNetEmitterGradualDisclosure_Emit_AllFixtures_NoUnescapedAngleBracketsInHeadingsOrLinkLabels`.

**Overload index aggregation**: Arrange the `ConversionExtensions` fixture (four `ToAvalonia` overloads
with distinct summaries returning `Color`, `Point`, `Size`, and `Rect`) and `UndoHistory` (a void and a generic
`Transact` with different summaries; two `Clear` overloads with the same summary). Act by emitting gradual
disclosure. Expected: the summary cell is `Overloaded; see the member page.` for differing summaries and
`Clears the history.` for identical ones; the Returns cell lists every distinct type in overload order
(`[Color](Color.md), [Point](Point.md), [Size](Size.md), [Rect](Rect.md)` and `void, T`). Tested by
`DotNetEmitterGradualDisclosure_Emit_OverloadIndex_DifferingSummaries_UsesNeutralText`,
`DotNetEmitterGradualDisclosure_Emit_OverloadIndex_IdenticalSummaries_UsesSharedSummary`,
`DotNetEmitterGradualDisclosure_Emit_OverloadIndex_AllSummariesMissing_UsesNeutralText` and
`DotNetEmitterGradualDisclosure_Emit_OverloadIndex_SomeSummariesMissing_UsesNeutralText` (a stripped copy of the
XML docs makes the `Clear` overloads lack a summary entirely or partly; the cell must stay neutral, never the
no-description placeholder), and
`DotNetEmitterGradualDisclosure_Emit_OverloadIndex_ReturnColumn_ListsDistinctTypesIncludingVoid`.

**Overload page sections**: Arrange `UndoHistory.Transact`. Act by emitting gradual disclosure. Expected: the
page headings are exactly `Transact`, `Transact(string, Action)`, and `Transact\<T\>(string, Func\<T\>)`; the
example code block follows only the generic heading, and a Type Parameter table with `T` and its description
follows the generic heading only. Tested by `DotNetEmitterGradualDisclosure_Emit_OverloadPage_HasExactHeadings`,
`DotNetEmitterGradualDisclosure_Emit_OverloadPage_ExampleOnlyUnderGenericHeading`, and
`DotNetEmitterGradualDisclosure_Emit_OverloadPage_GenericOverloadHasTypeParameterTable`.

**Overload cref links and anchors**: Arrange summaries with crefs to `Transact(string, Action)`,
`Transact{T}(string, Func{T})` and `ConversionExtensions.ToAvalonia(int)`. Act by emitting gradual
disclosure. Expected: link text keeps the declaring type and C# parameter types, for example
``[`UndoHistory.Transact(string, Action)`](Transact.md#transactstring-action)``, and every anchor in every
generated link equals the id GitHub gives a heading of the linked page (its slug, numbered `-1`, `-2` in page order
when it repeats an earlier slug), or an explicit `<a id>` anchor of that page; no id of a linked page repeats; and
every link labeled with a member's code-span name lands on the section whose heading names that member. Tested by
`DotNetEmitterGradualDisclosure_Emit_OverloadCref_LinksToOverloadHeadingAnchor` and
`DotNetEmitterGradualDisclosure_Emit_AllLinkAnchors_MatchRealHeadings`.

**Overload anchors that share a heading slug**: Arrange `OverloadAnchorClass`, whose `Reset()`, `Reset(int)`,
`Reset(int[])`, and `Reset(int?)` headings slug to `reset` (the page heading's slug) and `resetint`, with remarks
referencing all four, and the existing `IntVsIntArrayClass` with `Process(int)` and `Process(int[])`. Act by emitting
gradual disclosure and by building the member page index of `IntVsIntArrayClass`. Expected: the `Reset` page's heading
ids are `reset`, `reset-1`, `resetint`, `resetint-1`, and `resetint-2`; the remarks link each overload to its own id
(`Reset.md#reset-1`, `#resetint`, `#resetint-1`, `#resetint-2`); and the index maps `Process(int)` to
`Process#processint` and `Process(int[])` to `Process#processint-1`. A synthetic group with `Reset()`, three
overloads whose types differ only in punctuation, and `Reset(string)` gets `reset-1`, `resetint`, `resetint-1`,
`resetint-2`, and the unchanged `resetstring`. Tested by
`DotNetEmitterGradualDisclosure_Emit_CollidingOverloadHeadingCrefs_LinkToNumberedAnchors` and
`DotNetEmitterGradualDisclosure_BuildOverloadAnchors_CollidingHeadings_NumberedLikeGitHub`.

**Overload anchors of names outside ASCII**: Arrange the `AnchorSlugShapes` fixture, whose overload groups are
named with a letter number (`Ⅻ`), connector punctuation (`x‿y`), a capital I with dot above (`İx`), and a
combining acute accent (`Café`), each with a parameterless and an `int` overload. Act by computing each group's
overload anchors. Expected: the ids github-slugger gives the headings, with the characters kept and lower-cased
(`ⅻ-1` and `ⅻint`, `x‿y-1` and `x‿yint`, `i` and U+0307 followed by `x-1` and `xint`, `café-1` and `caféint`),
where the earlier slug dropped them (`""` and `int` for `Ⅻ`). Tested by
`DotNetEmitterGradualDisclosure_BuildOverloadAnchors_NonAsciiIdentifierCharacters_MatchGitHubIds`.

**Doc prose adds no heading to an overload page**: Arrange the `DocProseShapes` fixture, whose `Process()`
remarks hold `# Usage`, `## Process`, `Title` over `---`, an XML-escaped `<h2>` tag, `List<T>`, and `&amp;`, and
whose `Process(int)` parameter and remarks hold `## The value to process.`, `Steps` over `===`, and `# Done`. Act
by emitting the fixture and reading the `Process` overload page. Expected: no paragraph line or table cell is an
ATX heading line (also after list or quote markers), an underline below text, or an unescaped HTML heading tag;
the words are kept with the heading openings, underlines, angle brackets, and reference ampersand escaped; and the
ids of the page's headings, numbered in page order, include every anchor `BuildOverloadAnchors` computes for the
group. Tested by `DotNetEmitterGradualDisclosure_Emit_OverloadProseWithHeadingLines_PageHasOnlyComputedHeadings`.

**Indexer parameters**: Arrange the `CrefLinkingClass` indexer, which documents its `index` parameter, and
`ImplicitIndexerClass`, whose indexer inherits the interface indexer's documentation. Act by emitting gradual
disclosure. Expected: each indexer page has a Parameters table with the single row `index`, `int`, and the
description (`The index to read.` and the inherited `The index to retrieve or set.`), before the Returns line.
Tested by `DotNetEmitterGradualDisclosure_Emit_IndexerPage_ListsIndexParameterDescriptions`.

**Cref link text for by-reference and nullable parameters**: Arrange the `CrefSignatureClass` fixture, whose summary
references the `TryExport(out ExportedFile?, out string?, CancellationToken)` overload and the `Run` method. Act by
emitting gradual disclosure. Expected: the `TryExport` overload page has the heading
`TryExport(out ExportedFile?, out string?, CancellationToken)`; the type page links the label
`` `CrefSignatureClass.TryExport(out ExportedFile?, out string?, CancellationToken)` `` to
`CrefSignatureClass/TryExport.md` with the slug of that heading as the anchor, and links
`` `CrefSignatureClass.Run(ExportedFile, InParameterEvent?, int?, CancellationToken)` `` to `CrefSignatureClass/Run.md`.
Tested by `DotNetEmitterGradualDisclosure_Emit_CrefToByRefAndNullableParameters_LinkTextMatchesHeading`.

**Checked operator cref anchors**: Arrange the `CheckedOperatorsStruct` fixture, whose remarks reference its checked
addition operator and checked explicit conversion. Act by emitting gradual disclosure. Expected: the type page links
`` `CheckedOperatorsStruct.operator checked +(CheckedOperatorsStruct, CheckedOperatorsStruct)` `` and
`` `CheckedOperatorsStruct.explicit operator checked byte(CheckedOperatorsStruct)` `` to
`CheckedOperatorsStruct/operators.md` at the anchors `operator-checked-plus-…` and `explicit-operator-checked-byte-…`
(each followed by the lower-case operand types); both anchors are written on the operators page and differ from the
anchors of the unchecked counterparts.
Tested by `DotNetEmitterGradualDisclosure_Emit_CheckedOperatorCref_LinksToCheckedOperatorAnchor`.

**Unique operator anchors**: Arrange `SameOperandOperatorsStruct`, whose `+`, `-`, `*`, `/`, and `%` take the same
operands, with unary `-` and `+` and `operator +` overloads taking `int` and `int[]`, and remarks referencing `+`, `*`,
and both overloads. Act by emitting gradual disclosure. Expected: the remarks link `+` and `*` to the different
anchors `operator-plus-…` and `operator-multiply-…`, and the two `+` overloads with `int` and `int[]` to an anchor and
the same anchor with `-1` (each anchor ending in the lower-case operand types); the operators
page carries exactly one anchor per operator; and on every operators page of the fixtures (including
`AllOperatorsStruct`) each H2 heading is directly preceded by its own anchor and no anchor repeats. Synthetic C# 14
`+=`, `*=`, and instance `++` operators get `operator-plus-assign-int`, `operator-multiply-assign-int`, and
`operator-increment-assign`, and three operators whose anchor text coincides get the plain anchor, `-1`, and `-2`.
Tested by
`DotNetEmitterGradualDisclosure_Emit_SameOperandOperatorCrefs_LinkToDistinctAnchors`,
`DotNetEmitterGradualDisclosure_Emit_OperatorsPages_AnchorsUniquePerPage`,
`DotNetEmitterGradualDisclosure_BuildOperatorAnchors_CompoundAssignmentPairs_AnchorsDiffer`, and
`DotNetEmitterGradualDisclosure_BuildOperatorAnchors_RepeatedAnchor_AppendsCounter`.

**Inline code for references**: Arrange `InlineCodeDocs.Format<T>` whose summary, typeparam, param, returns,
exception, remarks, and example text use `paramref`, `typeparamref`, and `langword`. Act by emitting gradual
disclosure. Expected: each reference appears as a code span, such as ``Formats `value` of type `T`, or `null`.``.
Tested by `DotNetEmitterGradualDisclosure_Emit_InlineReferences_RenderAsCodeSpansEverywhere`.

**Generic type pages**: Arrange the `GenericTypeDocs` fixtures. Act by emitting gradual disclosure.
Expected: file names use the brace-arity `Name{arity}` form, the H1 is `PropertyEditorRegistry\<TEditor\>`, a
Type Parameters table lists each `<typeparam>` (placeholder when undocumented), signatures carry
`where` constraints, and a non-generic nested type has no Type Parameters section. Tested by
`DotNetEmitterGradualDisclosure_Emit_GenericTypePage_ShowsEscapedHeadingAndTypeParameters`,
`DotNetEmitterGradualDisclosure_Emit_MultiParameterGenericType_ShowsPlaceholderAndConstraints`,
`DotNetEmitterGradualDisclosure_Emit_GenericMethodPage_ShowsConstraintAndTypeParameters`, and
`DotNetEmitterGradualDisclosure_Emit_NestedTypeOfGenericHost_HasNoOwnTypeParameters`.

**Namespace navigation**: Arrange the root, `Inner.RemarksOnly` and `Navigation` namespaces. Act by emitting gradual
disclosure. Expected: exact breadcrumbs on namespace pages, a Start here paragraph and a Key Types column (documented
types first, then alphabetical, at most three). Tested by
`DotNetEmitterGradualDisclosure_Emit_NamespacePages_ShowBreadcrumb` and
`DotNetEmitterGradualDisclosure_Emit_ApiPage_HasStartHereAndKeyTypes`.

**Legal file names**: Emits the `LegalNameShapes` fixtures (explicit generic interface
implementations, nested generics, operators, types named `CON` or `Aux`, case-differing names) at
every visibility level. Expected: every path segment is legal on Windows and Linux, no two paths
collide case-insensitively, and every relative link resolves case-sensitively. Tested by
`DotNetEmitterFileNameLegalityTests`.

**Generics and inheritance docs test classes**: `DotNetEmitterGradualDisclosureGenericsTests` covers the generic type,
method, overload, and navigation scenarios above; `DotNetEmitterInheritanceDocsTests` covers inherited-member
listing, unresolved `<inheritdoc/>` placeholders, record primary-constructor summaries, and external cref linking.

**Custom title replaces the index heading**: Verifies that `EmitConfig.Title` is written as the
H1 heading of the `api.md` index page. Tested by
`DotNetEmitterGradualDisclosure_Emit_CustomTitle_IndexUsesTitle`.

**Every page is completed**: Emits the fixture assembly and verifies that it produces many pages and
that every page writer was completed, so that each page is published by the file-system writer. Tested
by `DotNetEmitterGradualDisclosure_Emit_FixtureAssembly_CompletesEveryPage`.

**Nested generic arguments in a type signature**: Verifies that the type signature of `ExplicitGenericImpl`
lists `IGenericSource<GenericOuter<int>.GenericInner<string>>` and never `GenericInner<int, string>`. Tested by
`DotNetEmitterGradualDisclosure_Emit_ExplicitGenericImpl_TypeSignatureShowsNestedGenericArguments`.

**Names with Markdown syntax characters render literally**: Arrange the `MarkdownNameShapes` fixtures (an
operator `*` whose operand is `MarkdownPair<int>*`, member, parameter, type-parameter, and tuple element names that
start or end with underscores, a string default `"[a](b) &amp; *c*"`, and a base type marked as generated, so it
has no page) and the namespace `ApiMark.DotNet.Fixtures.Markdown_`. Act by emitting gradual disclosure at the
`Public` tier. Expected: the operator heading `operator \*(MarkdownPair\<int\>\*, PointerOperand)` and parameter
type cell `[MarkdownPair](../MarkdownPair{1}.md)\<int\>\*`; rows `[\_rawValue]`, `[\_\_Reset\_\_()]`, and the
Returns cell `(int \_id, string name)`; parameter cells `\_count` and `template = "\[a\](b) \&amp; \*c\*"`;
type-parameter cell `\_TValue`; the heading `` ### Inherited from `GeneratedBase<int>` `` with no backslash inside
the code span; the namespace escaped as `ApiMark.DotNet.Fixtures.Markdown\_` in its H1, the api.md row, its
parent's child-namespace row, and both breadcrumbs; and across every fixture page no heading or first-column cell
holds an unescaped `*`, `~`, or backtick, or an unescaped `_` run at a word edge, outside a code span or a link
destination. Escaping adds only backslashes, so heading anchors are unchanged. Tested by
`DotNetEmitterGradualDisclosure_Emit_PointerOperand_OperatorHeadingEscaped`,
`DotNetEmitterGradualDisclosure_Emit_UnderscoreNames_RowsEscaped`,
`DotNetEmitterGradualDisclosure_Emit_UndocumentedGenericBase_InheritedHeadingCodeSpanHasNoBackslash`,
`DotNetEmitterGradualDisclosure_Emit_UnderscoreNamespace_NameEscapedEverywhere`,
`DotNetEmitterGradualDisclosure_Emit_AllFixtures_NoUnescapedEmphasisOrCodeDelimitersInHeadingsOrLinkLabels`,
`DotNetEmitter_EscapeMarkdownHeading_EscapedHeading_KeepsHeadingAnchor`, and
`DotNetEmitter_EscapeMarkdownHeading_DollarAndClosingHash_AreEscaped`.

**Bracketed default values keep member links intact**: Arrange the `UnderscoreNames` methods `Describe`, `Open`,
and `Close`, whose string defaults are `"[a](b) &amp; *c*"`, a lone `"["`, and a lone `"]"`. Act by emitting
gradual disclosure. Expected: each Member cell is one link whose label, read with CommonMark's balanced-bracket
rule, is the whole escaped display name (`Describe(string template = "\[a\](b) \&amp; \*c\*")`,
`Open(string bracket = "\[")`, `Close(string bracket = "\]")`), followed by the member page destination. Tested by
`DotNetEmitterGradualDisclosure_Emit_BracketDefaults_MemberRowLinkLabelIntact`.

**Operator anchor that equals another heading's id**: Arrange the `AnchorClash` fixture, whose operators page holds
the heading `operator +(Negate, AnchorClash)` (id `operator-negate-anchorclash`) and the operator
`operator -(AnchorClash)`, whose anchor text `operator negate AnchorClash` has the same base id. Act by emitting
gradual disclosure. Expected: the page's heading ids are `operators`, `operator-negate-anchorclash`, and
`operator--anchorclash`; the explicit anchor before `operator -(AnchorClash)` is `operator-negate-anchorclash-1`;
the type's remark crefs link to `operators.md#operator-negate-anchorclash-1` and
`operators.md#operator-plus-negate-anchorclash`; and no page repeats an id. Arrange the same shapes on a
synthetic type for the allocator alone. Expected: `operator-plus-negate-s` and `operator-negate-s-1`. Tested by
`DotNetEmitterGradualDisclosure_Emit_OperatorCrefToClashingAnchor_LandsOnOwnSection`,
`DotNetEmitterGradualDisclosure_BuildOperatorAnchors_AnchorEqualsAnotherHeadingSlug_NumberedPastHeading`, and
`DotNetEmitterGradualDisclosure_Emit_AllLinkAnchors_MatchRealHeadings`.

**Indexer overloads share a page with a section each**: Arrange `IndexerOverloads` of the `MemberListingShapes`
fixture, with indexers over `int`, `int[]`, and `string, int`, and `ListingCrefHost`, whose summary references every
indexer, the single indexer of `SingleIndexer`, and the record members `ListedPoint.Deconstruct` and
`ListedPoint.operator ==`. Act by emitting gradual disclosure at `All` and by building the member page index of
`IndexerOverloads`. Expected: the shared `Item` page has the headings `Item`, `Item[int] (Property)`,
`Item[int[]] (Property)`, and `Item[string, int] (Property)` with the ids `item`, `itemint-property`,
`itemint-property-1`, and `itemstring-int-property`; each Properties row links to its own section
(`[Item[int[]]](IndexerOverloads/Item.md#itemint-property-1)`); the index maps each indexer to its section, by an id
of a heading of the written page; the crefs are labeled like the headings and link to the same sections, the single
indexer to its own page headed `Item[string?]`; and the record member crefs link to their pages. Tested by
`DotNetEmitterGradualDisclosure_Emit_IndexerOverloads_DistinctHeadingsAndAnchors`,
`DotNetEmitterGradualDisclosure_BuildMemberPageIndex_IndexerOverloads_LinkToSectionAnchors`,
`DotNetEmitterGradualDisclosure_Emit_SharedPageCrefs_LinkToOwnSections`, and
`DotNetEmitterGradualDisclosure_Emit_AllLinkAnchors_MatchRealHeadings` (a link labeled with a member's name lands on
the section headed by that member, ignoring the kind that a shared page's heading adds).

**Names sort in ordinal order on every culture**: Emit gradual disclosure under the `sv-SE` culture. Expected: the
`OrdinalSort` namespace page lists the child namespaces `OrdinalSort.Beta`, then `OrdinalSort.alpha`, and the types
`SortedMembers`, `Zulu`, then `alphaShape`, and the `SortedMembers` Methods table lists `Beta()` before `alpha()`:
the ordinal order, where a culture-aware comparison puts the lower-case names first. Tested by
`DotNetEmitterGradualDisclosure_Emit_MixedCaseNamesUnderSwedishCulture_UseOrdinalOrder`.

**Explicit interface implementations sort by their shown names**: Arrange the `ExplicitOrderShapes` fixture, which
implements `IOrderLineInfo` and `IEnumerable<int>` explicitly beside its own members. Expected: the Properties table
lists `First`, `IOrderLineInfo.LineNumber`, `Last`, `Next`, and the Methods table lists `Add`,
`IEnumerable.GetEnumerator`, `IEnumerable<int>.GetEnumerator`, the `IOrderLineInfo.Seek` overload group, and `Zap`.
Tested by `DotNetEmitterGradualDisclosure_Emit_ExplicitInterfaceMembers_OrderedByShownName`.

**api.md type counts match the namespace pages**: Emit gradual disclosure of the fixture assembly, which declares
types nested two levels deep (each with its own page). Expected: every `api.md` namespace row's Types count
equals the number of rows in that namespace page's type table, so nested types and child-namespace types are not
counted. Tested by `DotNetEmitterGradualDisclosure_Emit_ApiIndexTypeCounts_MatchNamespacePageTypeRows`.

**By-reference returns keep their keyword in Type and Returns cells**: Emit gradual disclosure. Expected: the
`RefReturnShapes` rows show `ref int` for `Value`, `GetValueRef()`, and `Slot` (which shares a combined page with
`slot()`), `ref readonly int` for `ReadOnlyValue`, `GetReadOnlyRef()`, and `slot()`, and `ref int, ref readonly int`
for the `Pick` overload group, and `FunctionPointerShapes.GetCallbackRef()` shows `ref delegate\*\<int, void\>`.
Tested by `DotNetEmitterGradualDisclosure_Emit_RefReturningMembers_TypeCellKeepsRefKeyword`.

**Ref fields keep their keyword in Type cells**: Emit gradual disclosure. Expected: the
`RefFieldShapes` rows show `ref int` for `Value` and `FixedValue`, and `ref readonly int` for `ReadOnlyValue` and
`FixedReadOnlyValue`. Tested by `DotNetEmitterGradualDisclosure_Emit_RefFields_TypeCellKeepsRefKeyword`.

**Scoped parameters keep their keyword in rows and parameter tables**: Emit gradual disclosure. Expected: the
`ScopedParameterShapes` overview rows read `(scoped ref int value)`, `(scoped Span\<int\> values)`, and
`(scoped in int value)`, and the parameter Type cells `scoped ref int`, `scoped Span\<int\>`, and `scoped in int`; the
unscoped `TakeRef` shows `ref int`. The implicitly scoped `params` spans show only `params`: their rows read
`(params ReadOnlySpan\<int\> values)` and `(params Span\<int\> values)`, and their Type cells
`params ReadOnlySpan\<int\>` and `params Span\<int\>`. Tested by
`DotNetEmitterGradualDisclosure_Emit_ScopedParameters_KeepScopedKeyword`.

**Extension blocks are listed on the static class's page**: Arrange the `ExtensionBlockShapes` fixture at the
`Public` tier. Expected: the exact type page holds the classic methods in the Methods table (the one named like a
block member linked to its overload section) and an Extension Members section with one sub-section per block in
declaration-text order, each with its heading and signature, summary, Type Parameters table for a generic block,
Receiver table for a named receiver, and a member table that marks static members `static`, links a mixed overload
group member to its section, and lists the operators with links to their anchors on the operators page; there is
no Operators section and no implementation method. The internal member is listed only at the `All` tier. Tested by
`DotNetEmitterGradualDisclosure_Emit_ExtensionBlocks_TypePageListsBlocksUnderExtensionMembers` and
`DotNetEmitterGradualDisclosure_Emit_InternalExtensionMember_ListedOnlyAtAllTier`.

**Merged extension blocks show every block's documentation**: Arrange the `RepeatedExtensionBlocks` fixture, whose
two `extension(string text)` blocks have identical declarations and their own summary and remarks. Expected: one
`extension(string text)` sub-section whose signature is followed by both summaries and then both remarks, each as its
own paragraph in declaration order, then one Receiver row, and the members of both blocks. Tested by
`DotNetEmitterGradualDisclosure_Emit_MergedExtensionBlocks_ShowEveryBlockSummaryAndRemarks`.

**Partial type documented on two parts**: Arrange the `RepeatedDocPartial` fixture, a partial class with a summary
and remarks on each part. Expected: the type page has one paragraph with both summaries and one with both remarks,
separated by a blank line in declaration order, and the namespace page row reads both summaries joined by a space.
Tested by `DotNetEmitterGradualDisclosure_Emit_PartialTypeSummaries_ShowEveryPart`.

**Extension member pages**: Expected exact pages: an instance property with the receiver-prefixed heading, the
scoped signature, and the Receiver table; a generic method of a generic block with the block's type parameter
before the method's own, the Receiver table, and the Parameters table; a static method and a static property
without a Receiver table (the static property of a generic block with the block's type parameter); the operators
page with the explicit anchors the type page links to; the shared page of an extension method and a classic
method of the same name with one section each, the classic one unchanged; the shared page of the same-named
properties of the `ref int` and `string?` blocks with one section per block, each labeled with its receiver and
kind (`extension(ref int).Size (Property)`) and scoped to its block; the shared page of the same-named methods of
those blocks with one section per block, each block's row linking to its own section's anchor; and a classic
method's page unchanged. At `All`, the class folder holds exactly 22 pages and none for an accessor, implementation
method, or grouping type; the extension members' page names are registered under the static class (the same-named
members of different blocks under one name) and the implementation names are not. Tested by
`DotNetEmitterGradualDisclosure_Emit_ExtensionProperty_MemberPageShowsScopedSignatureAndReceiver`,
`DotNetEmitterGradualDisclosure_Emit_GenericBlockMethod_MemberPageShowsBlockAndMethodTypeParameters`,
`DotNetEmitterGradualDisclosure_Emit_StaticExtensionMembers_NoReceiverTable`,
`DotNetEmitterGradualDisclosure_Emit_ExtensionOperators_DocumentedOnOperatorsPageWithAnchors`,
`DotNetEmitterGradualDisclosure_Emit_MixedOverloadGroup_SharedPageWithOneSectionPerOverload`,
`DotNetEmitterGradualDisclosure_Emit_SameNamedExtensionProperties_SharedPageWithOneSectionPerBlock`,
`DotNetEmitterGradualDisclosure_Emit_SameNamedExtensionMethods_SharedPageWithAnchorPerBlock`,
`DotNetEmitterGradualDisclosure_Emit_ClassicExtensionMethod_PageUnchanged`,
`DotNetEmitterGradualDisclosure_Emit_ExtensionBlocks_NoPagesForCompilerArtifacts`, and
`DotNetNames_ExtensionMembers_RegisteredUnderStaticClass_ImplementationsNot`.

**Extension member crefs link to the member**: Arrange `ExtensionCrefConsumer`, whose summary refers to an
extension method and property in extension syntax, to their implementation methods in static-call syntax, and to
the same-named properties of two blocks with different receivers. Expected: all link to the member pages, labeled
`ExtensionBlockShapes.extension(ExtensionReceiver).Add(int)`,
`ExtensionBlockShapes.extension(ExtensionReceiver).Doubled`, `ExtensionBlockShapes.Add(ExtensionReceiver, int)`,
`ExtensionBlockShapes.get_Doubled(ExtensionReceiver)`, `ExtensionBlockShapes.extension(string?).Size`, and
`ExtensionBlockShapes.extension(ref int).Size` (each linked to its own section of the shared `Size` page,
`Size.md#extensionstringsize-property` and `Size.md#extensionref-intsize-property`); the member page index maps the
members and every implementation method to the same page or section (51 entries for the class). With extension
conversion operators synthesized in the model (the compiler rejects them in extension blocks, CS9282), the index
maps each conversion's implementation method to the conversion's section on the operators page. Tested by
`DotNetEmitterGradualDisclosure_Emit_ExtensionMemberCrefs_LinkToMemberPages`,
`DotNetEmitterGradualDisclosure_BuildMemberPageIndex_ExtensionMembers_IndexesMembersAndImplementations`, and
`DotNetEmitterGradualDisclosure_BuildMemberPageIndex_ExtensionConversionOperators_IndexesImplementations`.

**Delegate page documents parameters, return value, and exceptions**: Arrange the `DocHandler<in T>` fixture, whose doc
comment has `<typeparam>`, `<param>`, `<returns>`, and `<exception>`. Expected: the headings `DocHandler\<T\>`,
`Type Parameters`, `Parameters`, `Returns`, and `Exceptions` in that order, the row `value | T | The value to handle.`,
the paragraph `` `true` when the value was handled. ``, and an exception row for `ArgumentNullException`. Tested by
`DotNetEmitterGradualDisclosure_Emit_DelegatePage_ListsParametersReturnsAndExceptions`.

**Delegate with ref and params parameters**: Arrange `DocRefDelegate(ref int slot, params object?[] rest)`. Expected:
the headings `DocRefDelegate`, `Parameters`, and `Returns`, and the rows `slot | ref int | The slot to read.` and
`rest | params object?[] | Additional arguments.`. Tested by
`DotNetEmitterGradualDisclosure_Emit_RefDelegate_ListsRefAndParamsParameters`.

**Delegate with an external parameter type**: Arrange `DocExternalCallback(ExternalBaseClass source)`. Expected: the
headings `DocExternalCallback`, `Parameters`, and `External Types`, with `ExternalBaseClass` listed in its namespace.
Tested by `DotNetEmitterGradualDisclosure_Emit_DelegateWithExternalParameterType_ListsExternalTypes`.

**Delegate parameters come from Invoke**: Arrange the `DocRefDelegate` and `DocWidget` types. Expected:
`DotNetEmitter.GetDocumentedParameters` returns `slot` and `rest` with the `Invoke` method as the nullable-context
owner for the delegate, and nothing for the class. Tested by
`DotNetEmitter_GetDocumentedParameters_Delegate_ReturnsInvokeParameters`.

**See also line on a type page**: Arrange `DocWidget` with `<seealso cref="DocHandler{T}"/>`, a titled `href`, and an
untitled `href` holding parentheses and a space, and `DocHandler<T>` with `<seealso cref="DocWidget"/>`. Expected:
``**See also:** [`DocHandler<T>`](DocHandler{1}.md), [Online docs](https://example.com/docs), [https://example.com/a(b) c](https://example.com/a%28b%29%20c)``
and ``**See also:** [`DocWidget`](DocWidget.md)``. Tested by
`DotNetEmitterGradualDisclosure_Emit_SeeAlso_LinksCrefAndHref`.

**See also line and anchor link on a member page**: Arrange `DocWidget.Run`, whose summary holds an `<a href>` and
which has a cref and an `href` `<seealso>`. Expected: the summary
`Runs the widget; see [the run guide](https://example.com/run).` and a last paragraph that starts with
``**See also:** [`DocWidget.Count`](`` and ends with the URL link. Tested by
`DotNetEmitterGradualDisclosure_Emit_MemberSeeAlsoAndAnchor_RenderLinks`.

**Value line on property and indexer pages**: Arrange `DocWidget.Count` and the indexer `DocWidget[int]`, each with a
`<value>`. Expected: `**Value:** The number of items; see [the count docs](https://example.com/count).` and
``**Value:** The item at `index`.``. Tested by `DotNetEmitterGradualDisclosure_Emit_PropertyValue_RendersValueLine`.

**Static constructor at the All tier**: Arrange `DocWidget`, which declares a documented static constructor and a
parameterless instance constructor. Expected: the row `[DocWidget (2 overloads)](DocWidget/DocWidget.md)`, the
constructors' page headings `DocWidget`, `DocWidget()`, and `static DocWidget()`, the signatures `public DocWidget()`
and `static DocWidget()`, and the static constructor's summary. Tested by
`DotNetEmitterGradualDisclosure_Emit_StaticConstructorAtAllTier_ListedWithConstructors`.

**Undocumented and synthesized static constructors**: Arrange `DocUndocumentedStatic` (an undocumented static
constructor) and `DocImplicitStatic` (a static field initializer only). Expected: the first's constructors' page has
the heading `static DocUndocumentedStatic()` followed by the no-description placeholder; the second lists no static
constructor. Tested by
`DotNetEmitterGradualDisclosure_Emit_UndocumentedAndSynthesizedStaticConstructors_ListedOnlyWhenDeclared`.

**Static constructor below the All tier**: Arrange the same fixtures at `PublicAndProtected`. Expected: the row
`[DocWidget()](DocWidget/DocWidget.md)` and no static constructor row on either type page. Tested by
`DotNetEmitterGradualDisclosure_Emit_StaticConstructorBelowAllTier_NotListed`.

**Derived record primary constructor**: Arrange `DocPoint3(int X, int Y, int Z) : DocPoint(X, Y)` with a type summary
that the compiler copies onto the constructor. Expected: the constructor page's description is
``Initializes a new instance of the `DocPoint3` record.`` in both formats, never the type summary. Tested by
`DotNetEmitterGradualDisclosure_Emit_DerivedRecordPrimaryConstructor_UsesStandardSummary`.

**Landing text headings nest below the title**: Verifies that a landing text starting at `#` is written with
its `#` and `##` headings at levels 2 and 3, followed by a `## Namespaces` heading before the "Start here"
line and the namespace table, and that a landing text without headings is the same single paragraph as before,
with no added heading (boundary: plain-text regression). These scenarios are tested by
`DotNetEmitterGradualDisclosure_Emit_LandingTextWithHeadings_DemotedAndNamespacesHeadingAdded` and
`DotNetEmitterGradualDisclosure_Emit_PlainLandingText_UnchangedWithoutNamespacesHeading`.

**Namespace text from a Markdown file**: Verifies that a namespace's Markdown text is written on its namespace page
right after the breadcrumb, with `#` at level 2, a setext `---` heading one level deeper, a `######` heading clamped at
level 6, and a code fence with a `#` line unchanged, followed by `## Namespaces` before the child-namespace table and
`## Types` before the type table; that a text without headings (with a byte order mark and CRLF line endings) is one
LF paragraph with no added headings; and that its first prose paragraph, after a heading and a code block, is the
namespace's description in the `api.md` table and in its parent's child-namespace table. These scenarios are tested by
`DotNetEmitterGradualDisclosure_Emit_NamespaceFileWithHeadings_DemotedWithTableHeadings`,
`DotNetEmitterGradualDisclosure_Emit_PlainNamespaceFile_NoTableHeadings`, and
`DotNetEmitterGradualDisclosure_Emit_NamespaceFile_SummaryInIndexAndChildTables`.
