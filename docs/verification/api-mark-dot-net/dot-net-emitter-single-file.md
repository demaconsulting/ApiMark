## DotNetEmitterSingleFile

### Verification Approach

`DotNetEmitterSingleFile` is integration-tested by parsing a fixture assembly
and calling `Emit` with `OutputFormat.SingleFile` and an
`InMemoryMarkdownWriterFactory`. Tests verify that exactly one writer is created,
that it is keyed `api`, and that its content contains the expected assembly,
namespace, and type headings. No internal production components are mocked beyond
the in-memory factory.

### Test Environment

Tests require the compiled fixture assembly, its XML documentation file, and
the `InMemoryMarkdownWriterFactory` from `ApiMark.Core.TestHelpers`. No external
service or network dependency is needed.

### Acceptance Criteria

- All `DotNetEmitterSingleFile` tests pass with zero failures.
- Exactly one Markdown writer is created.
- The single writer is keyed `api`.
- The output file contains an assembly-level heading.
- The output file contains a namespace-level heading.
- The output file contains a type-level heading for the fixture type.
- When `HeadingDepth` is set to a non-default value, all heading levels in the output are offset accordingly.
- When the assembly carries an `AssemblyDescriptionAttribute`, its value is emitted as a paragraph after the
  assembly-level heading.
- When an explicit `LibraryDescription` option is supplied, its value is emitted as the
  paragraph instead of the compiled `AssemblyDescriptionAttribute` value.
- When `LibraryDescription` is null, empty, or consists only of whitespace, the compiled
  `AssemblyDescriptionAttribute` value is emitted as a fallback.
- When a namespace has a NamespaceDoc XML summary, that summary is emitted as a paragraph below the namespace heading.
- When a namespace has NamespaceDoc remarks and example parts, they are emitted after the summary (remarks as a
  paragraph, example code as a fenced code block).
- A type whose `<remarks>` contains a `<list type="table">` renders the list as a Markdown table in single-file output.
- A type whose `<summary>` contains a `<list type="number">` renders the list as real multi-line ordered Markdown items
  in single-file output.
- A member whose `<summary>` contains a `<list type="number">` renders the list as real multi-line ordered Markdown
  items in single-file output.
- A type with no `<summary>` but present `<remarks>` content does not show the "No description provided." placeholder;
  the remarks content is shown.
- A member with no `<summary>` but present `<remarks>` content does not show the "No description provided." placeholder;
  the remarks content is shown.
- A compact bullet list of member names and summaries is emitted before the per-member heading sections within each type
  section.
- Constructor members appear before all other members; remaining members are ordered alphabetically.
- Delegate types do not emit compiler-generated member sections (Invoke, BeginInvoke, EndInvoke).
- Nested types include a parent-context notice paragraph (e.g., "Nested type of `OuterClass`.").
- Parameter type cells in tables contain plain text, not Markdown links.
- Parameter rows show default values, nullable annotations are kept, and init-only properties render `init`.
- No breadcrumb paragraphs are emitted.
- Generic method signatures include type parameters and constraints; record and struct kind keywords are correct.
- Each fenced example block carries its own language.
- A `<see cref>` to a visible in-assembly type renders as plain code-span text with no link, even though the same cref
  would resolve to a real link in gradual-disclosure mode.
- A `<see cref>` to an in-assembly method with `out` and nullable parameters renders with the same label as in
  gradual-disclosure mode (the declaring type followed by the method's heading), without a link.
- A delegate section documents the delegate's parameters, return value, and exceptions without headings of its own.
- Type and member sections write `**See also:**` paragraphs (cref references as code spans) and `**Value:**`
  paragraphs; at the `All` tier a static constructor written in source is listed after the instance constructors.

### Test Scenarios

**Creates exactly one writer**: Verifies that the single-file emitter produces
exactly one Markdown writer. This scenario is tested by
`DotNetEmitterSingleFile_Emit_ValidModel_CreatesExactlyOneWriter`.

**Creates only the api writer**: Verifies that the single writer produced is
keyed `api`. This scenario is tested by
`DotNetEmitterSingleFile_Emit_ValidModel_CreatesApiFileOnly`.

**Api file contains an assembly-level heading**: Verifies that the output file
includes a heading containing the fixture assembly name. This scenario is tested
by `DotNetEmitterSingleFile_Emit_ValidModel_ApiFileContainsAssemblyHeading`.

**Api file contains a namespace-level heading**: Verifies that the output file
includes a heading containing the fixture namespace name. This scenario is tested
by `DotNetEmitterSingleFile_Emit_ValidModel_ApiFileContainsNamespaceHeading`.

**Global-namespace types**: Verifies that types declared without a namespace are emitted
under a `(global namespace)` heading together with their type sections. This scenario is
tested by `DotNetEmitterSingleFile_Emit_GlobalNamespaceTypes_EmitsGlobalNamespaceSection`.

**Api file contains a type-level heading for SampleClass**: Verifies that the
output file includes a heading for `SampleClass`. This scenario is tested by
`DotNetEmitterSingleFile_Emit_ValidModel_ApiFileContainsTypeHeading`.

**Non-default HeadingDepth offsets all heading levels**: Verifies that when
`HeadingDepth` is configured to a non-default value, the heading levels in the
output are offset accordingly so the document integrates correctly into a larger
compound document. This scenario is tested by
`DotNetEmitterSingleFile_Emit_NonDefaultHeadingDepth_OffsetsHeadings`.

**Assembly description paragraph follows assembly heading**: Verifies that when
the assembly carries an `AssemblyDescriptionAttribute`, its value is emitted as a
paragraph immediately after the assembly-level heading. This scenario is tested by
`DotNetEmitterSingleFile_Emit_AssemblyWithDescription_EmitsDescriptionParagraph`.

**Explicit LibraryDescription overrides the compiled attribute**: Verifies that
when `DotNetGeneratorOptions.LibraryDescription` is supplied, its value is emitted
as the introductory paragraph instead of the assembly's compiled
`AssemblyDescriptionAttribute` value. This scenario is tested by
`DotNetEmitterSingleFile_Emit_LibraryDescriptionSupplied_OverridesAssemblyDescription`.

**Whitespace-only LibraryDescription falls back to the compiled attribute**: Verifies
that when `LibraryDescription` is set to an empty or whitespace-only string, the
compiled `AssemblyDescriptionAttribute` value is emitted instead, confirming the
fallback condition matches `string.IsNullOrWhiteSpace` rather than a narrower
null/empty-only check. This scenario is tested by
`DotNetEmitterSingleFile_Emit_LibraryDescriptionWhitespace_FallsBackToAssemblyDescription`.

**NamespaceDoc summary follows namespace heading**: Verifies that a namespace
carrying a NamespaceDoc carrier class has its XML summary emitted as a paragraph
below the namespace heading. This scenario is tested by
`DotNetEmitterSingleFile_Emit_NamespaceWithDoc_EmitsNamespaceSummary`.

**NamespaceDoc remarks follow the namespace summary**: Verifies that a namespace
carrying a NamespaceDoc carrier with `<remarks>` has that remarks text emitted as a
paragraph after the summary. This scenario is tested by
`DotNetEmitterSingleFile_Emit_NamespaceWithDoc_EmitsNamespaceRemarks`.

**NamespaceDoc example is emitted as a code block**: Verifies that a namespace
carrying a NamespaceDoc carrier with `<example><code>` has that example emitted as a
fenced code block. This scenario is tested by
`DotNetEmitterSingleFile_Emit_NamespaceWithDoc_EmitsNamespaceExampleCodeBlock`.

**Remarks table list renders as a Markdown table**: Verifies that a type whose
`<remarks>` contains a `<list type="table">` renders the list as a Markdown pipe
table (header, separator, and rows) within the single-file output. This scenario is
tested by `DotNetEmitterSingleFile_Emit_TypeWithListRemarks_RendersTableInMarkdown`.

**Compact bullet list appears before per-member headings**: Verifies that within
each type section, a compact bullet list paragraph summarizing all members is
emitted before the individual H{depth+3} member heading sections. This scenario
is tested by
`DotNetEmitterSingleFile_Emit_TypeWithMembers_EmitsBulletListBeforeMemberHeadings`.

**Constructors appear before other members**: Verifies that for a type with both
a constructor and other members, the constructor heading appears before the other
member headings in the output. This scenario is tested by
`DotNetEmitterSingleFile_Emit_TypeWithConstructorAndMethods_ConstructorAppearsFirst`.

**Delegate types omit compiler-generated member sections**: Verifies that the
single-file emitter does not emit Invoke, BeginInvoke, or EndInvoke member sections
for delegate types, keeping the delegate section focused on signature and description.
This scenario is tested by
`DotNetEmitterSingleFile_Emit_DelegateType_NoMemberSectionsEmitted`.

**Nested types include a parent-context notice**: Verifies that for a nested type,
a paragraph of the form "Nested type of `OuterType`." is emitted immediately after
the type heading so that readers can identify the containing type relationship in
a flat document. This scenario is tested by
`DotNetEmitterSingleFile_Emit_NestedType_EmitsParentNotice`.

**Parameter type cells are plain text, not Markdown links**: Verifies that type
cells in parameter tables contain plain simplified type names without Markdown link
syntax (`[Name](path.md)`), since relative file links are meaningless inside a
single document. This scenario is tested by
`DotNetEmitterSingleFile_Emit_MethodWithParameter_TypeCellIsPlainText`.

**Summary numbered list renders as multi-line Markdown**: Verifies that a type
whose `<summary>` contains a `<list type="number">` renders the list as real
multi-line ordered Markdown items — matching the gradual-disclosure behavior —
confirming the single-file emitter's type sections also switched from the
single-line `GetSummary` to the multi-line `GetSummaryMarkdown`. This scenario
is tested by
`DotNetEmitterSingleFile_Emit_TypeWithListSummary_RendersNumberedListInMarkdown`.

**Member summary numbered list renders as multi-line Markdown**: Verifies the
same behavior at the member level — a member whose `<summary>` contains a
`<list type="number">` renders the list as real multi-line ordered Markdown
items, confirming `WriteSingleFileMemberSection` also switched from the
single-line `GetSummary` to the multi-line `GetSummaryMarkdown`. This scenario
is tested by
`DotNetEmitterSingleFile_Emit_MemberWithListSummary_RendersNumberedListInMarkdown`.

**Type with remarks-only content suppresses the placeholder and shows the
remarks**: Verifies that a type with a synthetic XML doc giving it only
`<remarks>` (no `<summary>`) does not show the "No description provided."
placeholder in its own section of the single-file output, and that its remarks
content is shown instead — confirming `WriteSingleFileTypeSections` applies the
same placeholder-suppression rule as the gradual-disclosure emitter's
member-detail and type-page bodies. This scenario is tested by
`DotNetEmitterSingleFile_Emit_TypeWithRemarksOnly_SuppressesPlaceholderAndShowsRemarks`.

**Member with remarks-only content suppresses the placeholder and shows the
remarks**: Verifies the same placeholder-suppression rule at the member level
— a member with only `<remarks>` (no `<summary>`) does not show the
"No description provided." placeholder in its own section, and its remarks
content is shown instead — confirming `WriteSingleFileMemberSection` applies
the identical rule as `WriteSingleFileTypeSections`. This scenario is tested by
`DotNetEmitterSingleFile_Emit_MemberWithRemarksOnly_SuppressesPlaceholderAndShowsRemarks`.

**Single-file mode never links a cref, even when the same target would be
linked in gradual-disclosure mode**: Verifies that a `<see cref>` pointing at
an in-assembly, visible type — the same fixture type that gradual-disclosure
output links in `CrefLinking_SeeCrefToVisibleType_RendersAsMarkdownLink` —
renders as plain code-span text with no link in single-file output, proving
`DotNetEmitterSingleFile` never constructs or passes a `CrefLinkContext` to
any `XmlDocReader` call site, so the new optional parameter always defaults
to `null` here. This scenario is tested by
`CrefLinking_SingleFileMode_SeeCrefToVisibleType_RemainsCodeSpanOnly`.

**Single-file mode never links a namespace-level cref either**: Verifies that
a `<see cref>` inside a `NamespaceDoc` carrier's `<remarks>` also renders as
plain code-span text with no link in single-file output — the
`NamespaceDescription.GetSummary`/`GetRemarks`/`GetExampleParts` accessor
calls made by `WriteNamespaceDescription` pass only the `xmlDocs` argument,
so the same `null`-`CrefLinkContext` invariant holds for namespace-level
documentation as it does for type/member documentation. This scenario is
tested by
`CrefLinking_SingleFileMode_NamespaceDocRemarksSeeCref_RemainsCodeSpanOnly`.

**Single-file cref labels match gradual disclosure**: Arrange the `CrefSignatureClass` fixture, whose summary
references `TryExport(out ExportedFile?, out string?, CancellationToken)`. Act by emitting single-file output.
Expected: the type section's summary contains
`` `CrefSignatureClass.TryExport(out ExportedFile?, out string?, CancellationToken)` `` and no Markdown link. Tested by
`DotNetEmitterSingleFile_Emit_CrefToByRefMethod_RendersKeywordsWithoutLink`.

**Single-file checked operator headings**: Arrange the `CheckedOperatorsStruct` fixture, whose remarks reference
its checked addition operator and checked explicit conversion. Act by emitting single-file output. Expected: the type
section has the member headings `operator checked +(CheckedOperatorsStruct, CheckedOperatorsStruct)` and
`explicit operator checked byte(CheckedOperatorsStruct)`, no heading contains a metadata name such as `op_Checked`,
and the remarks show both labels as code spans without a Markdown link. Tested by
`DotNetEmitterSingleFile_Emit_CheckedOperators_UseCheckedOperatorHeadings`.

**Defaults and init accessors**: Arrange `DefaultValueClass` and the init-only fixture
properties. Act by emitting single-file output. Expected: parameter rows show the C#-source
default for each supported constant kind, and init-only properties render `init`. Tested by
`DotNetEmitterSingleFile_Emit_DefaultValueParameter_ShowsDefaultInParameterTable`,
`DotNetEmitterSingleFile_Emit_DefaultValueVariants_RenderDefaults` and
`DotNetEmitterSingleFile_Emit_InitOnlyProperties_RenderInitAccessor`.

**No breadcrumbs**: Arrange the fixture assembly. Act by emitting single-file output.
Expected: no paragraph contains a breadcrumb (`" › "` with links). Tested by
`DotNetEmitterSingleFile_Emit_ValidModel_EmitsNoBreadcrumbs`.

**Nullable parameter annotation**: Arrange a nullable reference parameter. Expected: the type
cell keeps the `?` annotation. Tested by
`DotNetEmitterSingleFile_Emit_NullableParameter_KeepsAnnotation`.

**Generic method signature**: Expected: type parameters and `where` constraints appear in the
signature. Tested by
`DotNetEmitterSingleFile_Emit_GenericMethod_SignatureHasTypeParametersAndConstraints`.

**Record and struct kinds**: Expected: record, record struct and readonly struct keywords appear
in type signatures. Tested by `DotNetEmitterSingleFile_Emit_RecordAndStructKinds_ShowKindKeywords`.

**Example languages**: Arrange `LangExampleClass`. Expected: each code block is fenced with its
own language and prose parts are not fenced. Tested by
`DotNetEmitterSingleFile_Emit_LangExample_TagsCodeBlocksWithLanguage`.

**Exact bullets, headings, and signatures**: Arrange the nullable, params, inheritance, and accessor
fixtures. Expected: bullets with parameter names, headings with nullability and `params`, signatures
with modifiers, hidden private setters, and no `void?`. Tested by
`DotNetEmitterSingleFile_Emit_NullableParamsAndAccessorShapes_RendersExactText`.

**Generic declarations**: Arrange the `GenericTypeDocs` and `OverloadMatrix` fixtures. Act by
emitting single-file output. Expected: escaped headings, type parameter tables, and `where`
clauses. Tested by `DotNetEmitterSingleFile_Emit_GenericType_EscapesHeadingsAndListsTypeParameters`.

**Overload sections and inline references**: Arrange `UndoHistory.Transact` and `InlineCodeDocs.Format<T>`.
Act by emitting single-file output. Expected: the example code block follows only the generic overload
section, the generic overload has a Type Parameter table, and `paramref`, `typeparamref`, and `langword`
references render as code spans. Tested by `DotNetEmitterSingleFile_Emit_Overloads_ExampleOnlyUnderGenericSection`,
`DotNetEmitterSingleFile_Emit_GenericOverload_HasTypeParameterTable`, and
`DotNetEmitterSingleFile_Emit_InlineReferences_RenderAsCodeSpansEverywhere`.

**Inheritance docs test class**: `DotNetEmitterInheritanceDocsTests` verifies the single-file output for
inherited-member listings per declaring type and record primary-constructor summaries.

**Custom title replaces the top heading**: Verifies that `EmitConfig.Title` is written as the
H1 top heading and that no heading contains the default `API Reference` text. Tested by
`DotNetEmitterSingleFile_Emit_CustomTitle_UsesTitleHeading`.

**Omitted title promotes every heading**: Verifies, at depth 1 (lowest boundary) and depth 3,
that with `EmitConfig.OmitTitle` no title is written, the first heading is at the configured
depth, the fixture namespace is at that depth, `SampleClass` is one level below it, and no
heading is more than two levels below it. Tested by
`DotNetEmitterSingleFile_Emit_OmitTitle_FirstHeadingIsNamespaceAtDepth`.

**Compact members turn members into anchored entries**: Emits the fixture assembly with and
without `EmitConfig.CompactMembers` and verifies that with it `SampleClass` stays an H3 heading,
no heading is deeper than H3, every H4 heading of the default output (members and
`Inherited Members`) became exactly one entry ending in `</a>**{heading text}**`, in the same
order, with every `*` and `_` of the heading text escaped (the fixture operator
`operator *(AllOperatorsStruct, AllOperatorsStruct)` is written as `operator \*(…)`), and all
anchor ids are distinct. Tested by
`DotNetEmitterSingleFile_Emit_CompactMembers_MembersAreAnchoredEntries`.

**Default output has no anchors**: Verifies that without compact members there are H4 member
headings and no paragraph contains an explicit anchor. Tested by
`DotNetEmitterSingleFile_Emit_DefaultConfig_NoAnchorsEmitted`.

**Compact level deeper than H6 is rejected before opening**: Verifies that with
`EmitConfig.CompactMembers` and `HeadingDepth` 5, or 6 with `OmitTitle` (a type level of H7),
`Emit` throws `ArgumentOutOfRangeException` and the factory has created no writer, so no
`api.md` writer is opened and left undisposed. Tested by
`DotNetEmitterSingleFile_Emit_CompactMembersMemberLevelAboveH6_ThrowsWithoutOpeningWriter`.

**The api.md page is completed**: Emits the fixture assembly with and without compact members and
verifies that the single `api.md` writer was completed, so that the page is published by the file-system
writer. Tested by `DotNetEmitterSingleFile_Emit_FixtureAssembly_CompletesPage`.

**The page starts with the duplicate-heading directive**: Emits the fixture assembly with the default
options and with compact members and the title left out, and verifies that the first block of `api.md`
is `<!-- markdownlint-disable MD024 -->` and that it is written once, as for every language. Tested by
`DotNetEmitterSingleFile_Emit_FixtureAssembly_StartsWithDuplicateHeadingsDirective`.

**Required-members type in single-file output**: Verifies that the single-file output documents the implicit
constructor of a type with `required` members and renders `public required string Path { get; init; }` and the
`[SetsRequiredMembers]` constructor signature. Tested by
`DotNetEmitterSingleFile_Emit_RequiredMembersType_ListsConstructorAndRequiredModifier`.

**Explicit interface members in single-file output**: Verifies that at the All tier the single file names explicit
operators, conversions, and indexers in C# syntax in its headings and signatures, never by metadata name (only an
ordinary interface method that is merely named `op_Addition` keeps that name), and writes no anchors. Tested by
`DotNetEmitterSingleFile_Emit_ExplicitInterfaceOperators_UseCSharpHeadings`.

**Declaration fidelity in single-file output**: Verifies at the All tier that the single file shows the
same declarations as the gradual pages for covariant and sealed overrides, fixed buffers, arrays of arrays,
variance, `[Flags]` enums, `readonly` accessors, `volatile` fields, `const decimal`, `dynamic`, native
integers, finalizers, and static abstract interface members. Tested by
`DotNetEmitterSingleFile_Emit_DeclarationFidelity_SignaturesMatchDeclarations`.

**Obsolete declarations in single-file output**: Verifies at the All tier with obsolete APIs included that the single
file shows the `[Obsolete]` line of obsolete types and members (`[Obsolete("gone", true)]` before
`public class GoneType`, `[Obsolete("old")]` before `public void OldStuff()`, the attribute indented inside an
extension block) and none on a constructor that only carries the compiler's required-members marker. Tested by
`DotNetEmitterSingleFile_Emit_IncludeObsolete_SignaturesShowObsoleteAttribute`.

**Indexer overload headings in single-file output**: Verifies that each indexer gets its own heading with its
parameter types (`Item[int]`, `Item[int[]]`, `Item[string, int]`, `Item[string?]`). Tested by
`DotNetEmitterSingleFile_Emit_IndexerOverloads_DistinctHeadings`.

**Indexer parameters in single-file output**: Verifies that the section of the `CrefLinkingClass` indexer
(`public int this[int index] { get; }`) is followed by a Parameters table with the single row `index`, `int`,
`The index to read.`. Tested by `DotNetEmitterSingleFile_Emit_Indexer_ListsIndexParameterDescriptions`.

**Names with Markdown syntax characters in single-file output**: Verifies that single-file output writes the
namespace heading `ApiMark.DotNet.Fixtures.Markdown\_`, the member headings
`operator \*(MarkdownPair\<int\>\*, PointerOperand)` and `\_\_Reset\_\_()`, the bullet
`- **\_rawValue**: The raw value.`, and the parameter and type-parameter cells `\_count` and `\_TValue`, and that
with compact members each entry keeps the escapes of its heading text without escaping them twice. Tested by
`DotNetEmitterSingleFile_Emit_UnderscoreAndPointerNames_EscapedInBulletsAndHeadings` and
`DotNetEmitterSingleFile_Emit_CompactMembers_MembersAreAnchoredEntries`.

**Explicit implementations at the Public tier**: Emit the single file at `Public`. Expected: headings
`IGenericContract\<string\>.Run(string)`, `IPublicHook.Hook()`, and `IMixedAccessContract.Run()`, signatures
`void IGenericContract<string>.Run(string payload)` and `int IPublicHook.Level { get; set; }`, no heading for the
internal, protected, or protected-member implementations, and type declarations that list only public interfaces
(`public class ContractImplementer : IGenericContract<string>`, `public class Implementer : IPublicHook`). Tested by
`DotNetEmitterSingleFile_Emit_PublicTier_ListsExplicitImplementations`.

**Members sort in ordinal order on every culture**: Emit the single file under the `sv-SE` culture. Expected: the member
bullets of `SortedMembers` list the constructor, then `Beta()` before `alpha()`, the ordinal order, where a
culture-aware comparison puts `alpha()` first. Tested by
`DotNetEmitterSingleFile_Emit_MixedCaseMemberNamesUnderSwedishCulture_UseOrdinalOrder`.

**Explicit interface implementations sort by their shown names**: Arrange the `ExplicitOrderShapes` fixture. Expected:
its member bullets list the constructor, `Add`, `First`, `IEnumerable.GetEnumerator`, `IEnumerable<int>.GetEnumerator`,
`IOrderLineInfo.LineNumber`, both `IOrderLineInfo.Seek` overloads, `Last`, `Next`, and `Zap`, in that order. Tested by
`DotNetEmitterSingleFile_Emit_ExplicitInterfaceMembers_OrderedByShownName`.

**Extension blocks follow the static class's own members**: Arrange the `ExtensionBlockShapes` fixture. Expected:
the class's section lists the classic methods first and then, at the member heading level, each block heading
followed by its members' headings, with no implementation method; the exact section of the generic block holds its
signature, summary, Type Parameters and Receiver tables, the member bullet list (with `static Nothing`), and one
section per member with the scoped signature, the block's type parameter before the method's own, and the
Receiver table of instance members. Same-named members of different blocks keep distinct headings, because each
names its receiver (`extension(ref int).Size` and `extension(string?).Size`). Tested by
`DotNetEmitterSingleFile_Emit_GenericExtensionBlock_WritesBlockAndMemberSections` and
`DotNetEmitterSingleFile_Emit_ExtensionBlocks_HeadingsFollowTypeMembers`.

**Merged extension blocks show every block's documentation**: Arrange the `RepeatedExtensionBlocks` fixture, whose
two `extension(string text)` blocks have identical declarations and their own summary and remarks. Expected: the
`extension(string text)` section holds both summaries and then both remarks, each as its own paragraph, in
declaration order. Tested by `DotNetEmitterSingleFile_Emit_MergedExtensionBlocks_ShowEveryBlockSummaryAndRemarks`.

**Delegate section documents parameters, return value, and exceptions**: Arrange the `DocHandler<in T>` fixture.
Expected: its section has only its own heading, the row `value | T | The value to handle.`, the paragraph
``**Returns:** `true` when the value was handled.``, and an exception row for `ArgumentNullException`. Tested by
`DotNetEmitterSingleFile_Emit_Delegate_ListsParametersReturnsAndExceptions`.

**Static constructor at the All tier**: Arrange `DocWidget` at `All`. Expected: the heading `DocWidget()` before
`static DocWidget()`, the signature `static DocWidget()`, and the bullet `- **static DocWidget()**: ...`. Tested by
`DotNetEmitterSingleFile_Emit_StaticConstructorAtAllTier_Listed`.

**See also lines**: Arrange `DocWidget`. Expected: the type's line
``**See also:** `DocHandler<T>`, [Online docs](https://example.com/docs), [https://example.com/a(b) c](https://example.com/a%28b%29%20c)``
and the `Run` member's ``**See also:** `DocWidget.Count`, [https://example.com/run](https://example.com/run)``, with
cref references as plain code spans. Tested by `DotNetEmitterSingleFile_Emit_SeeAlso_CodeSpanAndHref`.

**Value lines**: Arrange `DocWidget`. Expected: the `**Value:**` paragraphs of `Count` and of the indexer. Tested by
`DotNetEmitterSingleFile_Emit_PropertyValue_RendersValueLine`.

**Landing text headings at the namespace level**: Verifies that at depth 2 a landing text's `#` and `##` headings
are written at levels 3 and 4, between the title and the first namespace heading at level 3. This scenario is tested
by `DotNetEmitterSingleFile_Emit_LandingTextWithHeadings_AtNamespaceLevel`.

**Landing heading colliding with a compact entry**: Verifies that with compact members a landing heading whose text,
and so id, equals that of the first member entry keeps the id, and the entry is numbered past it, so no id repeats.
This scenario is tested by `DotNetEmitterSingleFile_Emit_CompactMembersLandingHeadingCollidesWithEntry_AnchorsUnique`.

**Namespace text from a Markdown file**: Verifies that a namespace's Markdown text is written right after its
namespace heading with its `##` and `###` headings at the type level and one below, and that with compact members a
namespace-text heading whose id equals a member entry's id makes the entry take a numbered id, so every id stays
unique. These scenarios are tested by `DotNetEmitterSingleFile_Emit_NamespaceFileWithHeadings_AtTypeLevel` and
`DotNetEmitterSingleFile_Emit_CompactMembersNamespaceHeadingCollidesWithEntry_AnchorsUnique`.
