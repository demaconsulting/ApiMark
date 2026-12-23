## DotNetGenerator

### Verification Approach

`DotNetGenerator` is integration-tested in `test/ApiMark.DotNet.Tests/` using controlled sample
assemblies and XML documentation fixtures. Mono.Cecil is used as-is because assembly metadata
interpretation is central to the unit's responsibility. Tests constrain inputs so each assertion
isolates one behavior at a time: type discovery, visibility filtering, type-name simplification,
and Markdown file output. An `InMemoryMarkdownWriterFactory` test
double (from `ApiMark.Core.TestHelpers`) is supplied to capture emitted content without writing to
the file system.

### Test Environment

Tests require sample fixture assemblies compiled with XML documentation enabled and a writable test
output folder. The .NET SDK is required to build the fixture assemblies. No external service,
network dependency, or privileged configuration is needed.

### Acceptance Criteria

- All `DotNetGenerator` tests pass with zero failures.
- Type discovery returns the expected namespaces, types, and member sets for fixture assemblies.
- Visibility filtering correctly excludes non-public members when the public visibility mode is
  selected.
- Type-name simplification renders primitives, generics, nullable types, and common collections in
  the expected C# form.
- Every visible member receives its own dedicated detail page unless case-insensitive file-name
  collisions require combining members onto one page, and the resulting page is linked from the
  type page, making navigation fully deterministic.
- Constructor XML summary and parameter descriptions are read from the XML documentation file
  and written to the constructor's member detail page.
- Operator overload methods are documented on a single per-type `operators.md` page using C#
  operator symbols as headings; no individual per-operator pages are created.
- Generated Markdown content matches expected file names, headings, and signatures.
- Output files follow the naming convention: `api.md` entrypoint, `{Namespace}.md`
  namespace summaries, `{Namespace}/{TypeName}.md` type pages, and
  `{Namespace}/{TypeName}/{MemberName}.md` member detail pages.
- Obsolete member filtering correctly excludes or includes types and members based on the
  IncludeObsolete option.
- Exclude-pattern filtering correctly omits types and namespaces whose full
  namespace-qualified name or containing namespace matches a configured wildcard
  (`*`) exclude pattern, leaves unaffected types unchanged, and causes namespaces
  that become fully excluded to disappear from every generated index and page.
- Members implemented with a bare `<inheritdoc />` tag inherit interface-authored summaries
  and parameter descriptions on their generated member detail pages; the full pipeline from
  Mono.Cecil inheritance mapping through XmlDocReader resolution to emitted Markdown is
  exercised end-to-end.
- `Parse` throws `FileNotFoundException` when the assembly path does not exist on disk,
  and this check occurs before the XML documentation path is verified.
- `Parse` succeeds and still produces output when a PDB file alongside the assembly does not
  correspond to it, rather than letting Mono.Cecil's `SymbolsNotMatchingException` abort parsing.
- The `DotNetGenerator` constructor throws `ArgumentNullException` when `options` is null.
- A NamespaceDoc carrier's `<remarks>` and `<example>` content are surfaced on the namespace
  page in addition to the summary.
- A type whose `<remarks>` contains a `<list>` renders the list as Markdown in generated output.
- `CheckDocumentationCoverage` throws `InvalidOperationException` when called before `Parse`
  has completed successfully.
- `CheckDocumentationCoverage` throws `InvalidOperationException` when
  `EnforceDocsVisibility` has not been set.
- `CheckDocumentationCoverage` can be called after `Parse` returns and before `Emit` is
  invoked, returning a `DocumentationCoverageResult`, without interfering with a subsequent
  successful `Emit` call.
- When `ReferencePaths` is configured to point at an external "base library" fixture assembly,
  `<inheritdoc />` content inherited from a base class/interface defined in that external
  assembly appears in the generated output.
- When `ReferencePaths` is left empty (the default), `Parse` and `Emit` complete without
  throwing and cross-assembly `<inheritdoc />` content remains unresolved (absent), preserving
  prior behavior.
- When `LibraryDescription` is set on `DotNetGeneratorOptions`, `Parse` propagates it
  unchanged into the parsed model's `Options.LibraryDescription`.
- After `Parse` returns, `DotNetAstModel.MemberPageIndex` and `EmittedTypeIds` are populated
  with entries for every type/member that gradual-disclosure emission actually writes a
  page for.
- Every relative Markdown link produced by gradual-disclosure emission (including cref-based
  links) resolves to a page that was actually written.
- An explicit interface implementation of an indexer resolves its index parameter type list
  via `MapAccessorReferenceToPropertyId`, excluding the setter's trailing `value` parameter.
- `BuildMethodIdFromReference` produces the same `` ``N`` generic-arity suffix as
  `DotNetEmitter.BuildMemberId` for an explicit interface implementation of a generic method,
  and names an instance constructor `#ctor` and a static constructor `#cctor`, as the compiler does.
- When `Visibility` is not set, protected members are emitted and private members are not.
- An example `<code lang="...">` block is emitted with the matching fence language.
- A mapped external assembly's types link to its documentation (relative path or http(s) URL,
  case-insensitive key, DLL located via a file or directory reference path) and are omitted
  from the External Types table.
- A mapping whose DLL is missing or unreadable, or whose value is not a relative path or
  http(s) URL, is ignored with a `Warning:` line and the table fallback applies without
  aborting `Parse`.
- `ComputeRootNamespaces` treats the global namespace (empty string) as a sibling root: it is
  always returned and never hides other roots.
- A virtual method with an `in` parameter is listed with the `in` keyword and its XML summary on the
  type page, its member page shows the documented parameter description, and no page name or
  emitted text contains custom-modifier (`modreq`) text.
- Types carrying `CompilerGeneratedAttribute` and the Test SDK's generated `AutoGeneratedProgram`
  entry point are omitted at every visibility tier without an exclude pattern; when the entry point
  was the only global-namespace type, the global namespace section is omitted too, while user types
  are still documented.
- A bare `<inheritdoc/>` on an override resolves to the nearest base class declaring the method, property, or event,
  however far up the chain, and on an implementation of a member of a constructed generic base class or interface to
  the open member.
- A base member declared in an assembly loaded from a reference path's folder, but not configured itself, resolves
  from the XML documentation beside the loaded file.

### Test Scenarios

**Type discovery finds the expected public API surface**: Verifies that the generator enumerates
the expected namespaces, types, and members from sample assemblies so no documented API surface is
silently missed. This scenario is tested by
`DotNetGenerator_ReadAssembly_WithMonoCecil_ReturnsTypesAndMembers`.

**Constructor accepts assembly and XML paths without error**: Verifies that DotNetGenerator can be
constructed with valid options and that `Parse` (followed by `Emit`) completes without exception, confirming the basic
end-to-end path is functional. This scenario is tested by
`DotNetGenerator_Constructor_AcceptsAssemblyAndXmlPaths`.

**XML documentation comments appear in generated Markdown**: Verifies that summary and remarks text
authored in the XML documentation file are emitted into the Markdown output so generated pages carry
developer-written descriptions. This scenario is tested by
`DotNetGenerator_ReadXmlComments_SummaryAndRemarks_AppearInMarkdown`.

**Visibility filtering excludes and includes members correctly**: Verifies that Public visibility
excludes protected and private members, PublicAndProtected includes protected members, and All
includes private members. This scenario is tested by
`DotNetGenerator_Visibility_PublicPublicAndProtectedAll_FilterExpectedApis`.

**Obsolete toggle controls whether obsolete APIs appear in output**: Verifies that obsolete types
and members are excluded when IncludeObsolete is false and included when it is true. This scenario
is tested by `DotNetGenerator_IncludeObsolete_Toggle_ControlsObsoleteOutput`.

**Constructors of types with required members are documented**: Verifies that the constructors the compiler
marks obsolete because their type has `required` members (an implicit constructor, a derived class's
constructor, a positional record's primary constructor, and explicit constructors) are listed, while a
constructor the source marks `[Obsolete]` appears only when IncludeObsolete is true. This scenario is tested by
`DotNetGenerator_Generate_RequiredMembersTypes_DocumentConstructors`.

**Ref structs are documented by default**: Verifies that `RefStructSample`, `ReadOnlyRefStructSample`, and
`RefFieldShapes`, which the compiler marks obsolete because they are ref structs, have type pages and namespace
rows when IncludeObsolete is false, while `ObsoleteRefStructSample`, which the source marks `[Obsolete]`, has a page
only when IncludeObsolete is true. This scenario is tested by
`DotNetGenerator_Generate_RefStructTypes_DocumentedByDefault`.

**Member tables do not link types without a page**: Arrange `ObsoleteTypeConsumer`, whose methods return
`ObsoleteClass?`, `ObsoleteGenericClass<SampleClass>`, and `SampleClass`. Act: generate by default, with
IncludeObsolete, and with IncludeObsolete plus exclude patterns for `ObsoleteClass` and `SampleClass`. Expected:
the Returns cells name each type without a page unlinked (`ObsoleteClass?`, `ObsoleteGenericClass\<…\>`,
`SampleClass`) and link each type with a page, so no cell links to a page that is never written. This scenario is
tested by `DotNetGenerator_Generate_MemberTypeWithoutPage_NotLinked`.

**Obsolete nested types follow the obsolete filter**: Arrange `NestedFilterOuter`, which nests an obsolete class
`OldNested`, a ref struct `NestedRef` (marked obsolete only by the compiler), a ref struct `OldNestedRef` that the
source marks `[Obsolete]`, and `Inner` with its own nested `Deeper`. Act: generate with and without IncludeObsolete.
Expected: by default the pages and Nested Types rows are `Inner`, `Inner/Deeper`, and `NestedRef` only; with
IncludeObsolete, `OldNested` and `OldNestedRef` are added. This scenario is tested by
`DotNetGenerator_Generate_ObsoleteNestedTypes_FollowObsoleteFilter`.

**Excluded nested types are removed with their own nested types**: Arrange `NestedFilterOuter` with the exclude
pattern `ApiMark.DotNet.Fixtures.NestedFilterOuter.Inner`, and separately `...NestedFilterOuter.Inner.Deeper`.
Expected: the first removes the pages and rows of `Inner` and `Inner/Deeper`; the second removes only `Deeper`, so
`Inner` has no Nested Types section. This scenario is tested by
`DotNetGenerator_Generate_ExcludedNestedType_RemovedFromOutput`.

**Single-file output applies the nested-type filters**: Arrange `NestedFilterOuter`. Act: generate single-file output
by default and with `Inner` excluded. Expected: the type headings of the section are `NestedFilterOuter`, `Inner`,
`Deeper`, and `NestedRef` by default, and `NestedFilterOuter` and `NestedRef` with `Inner` excluded. This scenario is
tested by `DotNetGenerator_Generate_SingleFile_NestedTypesFollowObsoleteAndExcludeFilters`.

**Links to an obsolete nested type are not written**: Arrange `NestedFilterOuter.GetOld`, which returns `OldNested?`
and names it in a `cref`. Expected: by default the Returns cell is `OldNested?` and the description shows the code
span `` `OldNested` ``, with no link to the missing page. This scenario is tested by
`DotNetGenerator_Generate_ObsoleteNestedType_NotLinked`.

**The coverage check and the output agree on nested types**: Arrange an empty XML documentation file and exclude
patterns for every top-level type but `NestedFilterOuter`, with and without `Inner` excluded. Act: run
`CheckDocumentationCoverage("Public")` and generate. Expected: the nested types the check reports are exactly the
nested types with a page. This scenario is tested by
`DotNetGenerator_CheckDocumentationCoverage_NestedTypes_MatchGeneratedPages`.

**Error handling rejects a missing XML documentation file**: Verifies that `Parse` throws
`FileNotFoundException` when the configured XML documentation path does not exist on disk. This
scenario is tested by `DotNetGenerator_Generate_XmlDocMissing_ThrowsFileNotFoundException`.

**A mismatched PDB degrades gracefully instead of aborting parsing**: Verifies that `Parse`
succeeds and still produces output when a PDB file is present alongside the assembly but does not
correspond to it (e.g. a stale PDB left over from an incremental build), rather than letting
Mono.Cecil's `SymbolsNotMatchingException` propagate and abort the whole run. This scenario is
tested by `DotNetGenerator_Generate_MismatchedPdb_DoesNotThrowAndStillProducesOutput`.

**Type-name simplification renders readable C# signatures**: Verifies that primitive aliases,
nullable forms, generic arguments, and common collection types are simplified into compact,
C#-friendly display text. This scenario is tested by
`ApiMarkDotNet_TypeNames_CommonSignatures_RenderReadably`.

**All members receive dedicated detail pages**: Verifies that every visible member
is emitted as a separate file and linked from its parent type page, making all
navigation paths deterministic without requiring callers to know member content or
shape. This scenario is tested by `DotNetGenerator_AllMembers_GetSeparateFiles`.

**Markdown generation writes expected files and content**: Verifies that generator output includes
expected headings, signatures, and file names for a representative assembly so downstream tools can
consume stable Markdown. This scenario is tested by
`DotNetGenerator_OutputFiles_FollowNamingConvention`.

**api.md lists all namespaces with type count**: Verifies that the api.md entrypoint lists every
namespace — root and child — in a single table with a Types column showing the direct type count
for each namespace, giving AI agents a complete navigation map in one read. This scenario is tested
by `DotNetGenerator_Generate_ApiMd_ListsAllNamespacesWithTypeCount`.

**Constructor XML documentation appears in the constructor detail page**: Verifies that the
XML summary and parameter descriptions authored for a constructor are read from the XML
documentation file and emitted onto the constructor's member detail page, confirming the
`#ctor` doc ID mapping is applied correctly. This scenario is tested by
`DotNetGenerator_Generate_ConstructorWithXmlSummary_WritesSummaryToMemberPage` and
`DotNetGenerator_Generate_ConstructorWithXmlParams_WritesParamDescriptionsToMemberPage`.

**Inherited property documentation appears on the member detail page**: Verifies that the
`SampleImplementation.Name` property detail page contains the summary text `Gets the name.`
inherited from `ISampleInterface.Name` via a bare `<inheritdoc />` tag, proving that the full
pipeline from Mono.Cecil inheritance mapping through XmlDocReader resolution to emitted Markdown
works correctly for properties. This scenario is tested by
`DotNetGenerator_Generate_SampleImplementationNameMemberPage_UsesInheritedSummary`.

**Inherited method documentation appears on the member detail page**: Verifies that the
`SampleImplementation.Execute` method detail page contains both the summary text
`Executes the specified input.` and the `input` parameter description `The input to execute.`
inherited from `ISampleInterface.Execute(string)` via a bare `<inheritdoc />` tag, proving
end-to-end inheritance resolution for both summary and parameter documentation. This scenario is
tested by
`DotNetGenerator_Generate_SampleImplementationExecuteMemberPage_UsesInheritedSummaryAndParamDescription`.

**Operator overloads produce a shared operators.md page**: Verifies that all operator
overload methods defined on a type are grouped onto a single `operators.md` page named with
C# operator symbols as H2 headings, that the type page shows an Operators section linking to
it, and that no individual per-operator pages are created. This scenario is tested by
`DotNetGenerator_Generate_TypeWithOperators_CreatesOperatorsPage`,
`DotNetGenerator_Generate_TypeWithOperators_TypePageHasOperatorsSection`,
`DotNetGenerator_Generate_TypeWithOperators_OperatorsPageContainsSummaries`, and
`DotNetGenerator_Generate_TypeWithOperators_OperatorsPageUsesSymbolHeadings`.

**Conversion operator XML documentation appears on the operators page**: Verifies that XML
summaries authored on `implicit` and `explicit` conversion operators are correctly resolved
using the `~ReturnType` suffix in the XML doc member ID, and that their headings use C# syntax
(`implicit operator T` / `explicit operator T`) rather than the raw IL names (`op_Implicit` /
`op_Explicit`). This scenario is tested by
`DotNetGenerator_Generate_TypeWithConversionOperators_OperatorsPageContainsSummaries` and
`DotNetGenerator_Generate_TypeWithConversionOperators_OperatorsPageUsesConversionSyntax`.

**Checked operators use the checked keyword on the operators page**: Verifies that the
`operators.md` page of `CheckedOperatorsStruct` has exactly one H2 heading per operator in C# syntax,
including `operator checked +(CheckedOperatorsStruct, CheckedOperatorsStruct)`,
`operator checked -(CheckedOperatorsStruct)`, `explicit operator checked byte(CheckedOperatorsStruct)`,
and the unsigned right shift `operator \>\>\>(CheckedOperatorsStruct, int)`, that no heading contains a
metadata name such as `op_CheckedAddition`, that every heading has a distinct anchor, and that the
checked explicit conversion's section shows its authored summary rather than *No description
provided.* This scenario is tested by
`DotNetGenerator_Generate_TypeWithCheckedOperators_OperatorsPageUsesCheckedSyntax` and
`DotNetGenerator_Generate_TypeWithCheckedConversion_OperatorsPageContainsSummary`.

**Nested type page is generated under the outer type folder**: Verifies that a public nested
class declared inside an outer class receives a dedicated page at
`{NamespacePath}/{OuterTypeName}/{NestedTypeName}.md` and that its XML summary appears on that
page. This scenario is tested by
`DotNetGenerator_Generate_NestedClass_CreatesNestedClassPage` and
`DotNetGenerator_Generate_NestedClass_PageContainsSummary`.

**Outer type page lists nested types in a Nested Types section**: Verifies that the outer
type's own page includes a "Nested Types" H2 section with a table row linking to each visible
nested type. This scenario is tested by
`DotNetGenerator_Generate_NestedClass_ListedOnOuterClassPage`.

**Conversion operator returning a nested type resolves XML documentation**: Verifies that when
a conversion operator's return type is a nested type, the `~ReturnType` suffix in the XML doc
member ID uses `.` as the separator (matching the XML doc format) rather than the `/` separator
used by Cecil's `FullName`. This scenario is tested by
`DotNetGenerator_Generate_ConversionOperatorReturningNestedType_OperatorsPageContainsSummary`.

**Case-collision class creates separate pages**: Verifies that members whose names differ only by
case get separate pages (`Name`, `name-2`) so that no two pages differ only in case. Tested by
`DotNetGenerator_Generate_CaseCollisionClass_CreatesSeparatePages`,
`DotNetGenerator_Generate_CaseCollisionClass_NoPagesDifferOnlyInCase`, and
`DotNetGenerator_Generate_CaseCollisionClass_EachMemberHasOwnPage`.

**Missing assembly path throws FileNotFoundException**: Verifies that calling `Parse` when the
configured assembly path does not exist throws `FileNotFoundException` with the missing path,
giving callers a precise fail-fast error before any XML documentation path check or Mono.Cecil
I/O is attempted. AssemblyPath is checked before XmlDocPath. This scenario is tested by
`DotNetGenerator_Parse_MissingAssemblyPath_ThrowsFileNotFoundException`.

**Null options throws ArgumentNullException**: Verifies that passing `null` to the
`DotNetGenerator` constructor throws `ArgumentNullException`, preventing a confusing
`NullReferenceException` at an unpredictable point during generation. This scenario is tested
by `DotNetGenerator_Constructor_NullOptions_ThrowsArgumentNullException`.

**Null context throws ArgumentNullException**: Verifies that passing `null` as the
generation context to `DotNetGenerator.Parse` throws `ArgumentNullException`, giving the
caller a precise, actionable failure instead of a `NullReferenceException` at the first
`context.WriteLine` call. This scenario is tested by
`DotNetGenerator_Parse_NullContext_ThrowsArgumentNullException`.

**Single-file output writes a complete api.md tree**: Verifies that when `OutputFormat.SingleFile`
is configured, the generator produces exactly one writer keyed `api`, containing an H1 assembly
title, H2 namespace heading, H3 type heading (e.g., `SampleClass`), H4 member headings with
parentheses, no group headings (`Constructors`, `Methods`, `Properties`), and at least one
compact bullet-list paragraph (`- **MemberName**: description`) summarizing a type's members.
This scenario is tested by
`DotNetGenerator_Generate_SingleFileOutput_WritesSingleApiMarkdown`.

**Namespace description from NamespaceDoc appears on namespace page**: Verifies that when a
namespace carries a NamespaceDoc carrier class, its XML summary is emitted as a paragraph on
the namespace page, confirming that developer-authored namespace descriptions appear in generated
output. This scenario is tested by
`DotNetGenerator_NamespacePage_NamespaceDocClass_ExcludedFromTypeListing`.

**NamespaceDoc remarks appear on the namespace page**: Verifies that a NamespaceDoc carrier's
`<remarks>` content is emitted as a paragraph on the namespace page, alongside the summary. This
scenario is tested by
`DotNetGenerator_NamespacePage_NamespaceDocRemarks_AppearsOnNamespacePage`.

**NamespaceDoc example is emitted as a code block**: Verifies that a NamespaceDoc carrier's
`<example><code>` content is emitted as a fenced code block on the namespace page. This scenario
is tested by `DotNetGenerator_NamespacePage_NamespaceDocExample_EmitsCodeBlock`.

**Remarks bullet list renders as Markdown in generated output**: Verifies that a type whose
`<remarks>` contains a `<list type="bullet">` renders the list as `- item` dash lines within the
type page paragraph, confirming end-to-end list rendering through the generator. This scenario is
tested by `DotNetGenerator_Generate_RemarksWithBulletList_RendersListInMarkdown`.

**Type signature includes direct base class or interface**: Verifies that the type signature
code block for a class that implements an interface includes the interface name in the
`:` clause, confirming that direct inheritance is visible at a glance without opening the source
file. This scenario is tested by
`DotNetGenerator_Generate_SampleImplementation_TypeSignatureShowsInterface`.

**Table cells include Markdown links for intra-assembly types**: Verifies that the Returns
column in the type page Methods table contains a Markdown link for a method that returns an
intra-assembly type, confirming that readers can navigate directly to the referenced type page.
This scenario is tested by
`DotNetGenerator_Generate_IntraAssemblyReturnType_EmitsMarkdownLinkInReturnsCell`.

**External Types section appears when non-System types are referenced**: Verifies that a
member detail page contains an External Types section listing any non-System external types
referenced in its parameters or return type, confirming that readers have the context needed
to identify external dependencies without opening source code. This scenario is tested by
`DotNetGenerator_Generate_ExternalNonSystemParameterType_EmitsExternalTypesSection`.

**CheckDocumentationCoverage before Parse throws InvalidOperationException**: Verifies
that calling `CheckDocumentationCoverage` on a freshly constructed generator (before
`Parse` has been called) throws `InvalidOperationException`, protecting against a
programming error where the mandatory Parse-then-CheckDocumentationCoverage-then-Emit
ordering is violated. This scenario is tested by
`DotNetGenerator_CheckDocumentationCoverage_BeforeParse_ThrowsInvalidOperationException`.

**CheckDocumentationCoverage without EnforceDocsVisibility throws
InvalidOperationException**: Verifies that calling `CheckDocumentationCoverage` after a
successful `Parse` but with `EnforceDocsVisibility` left at its default `null` value
throws `InvalidOperationException`, since a caller invoking the method without having
opted in to enforcement indicates a configuration error. This scenario is tested by
`DotNetGenerator_CheckDocumentationCoverage_EnforceDocsVisibilityNotSet_ThrowsInvalidOperationException`.

**CheckDocumentationCoverage after Parse returns violations and allows subsequent Emit**:
Verifies the mandatory calling contract end-to-end: with `EnforceDocsVisibility` set,
`CheckDocumentationCoverage` can be called after `Parse` returns and before `Emit` is
invoked, returns a non-null `DocumentationCoverageResult`, and does not interfere with a
subsequent `Emit` call completing successfully — proving the parsed assembly is not
disposed or otherwise mutated by the coverage check. This scenario is tested by
`DotNetGenerator_CheckDocumentationCoverage_AfterParse_ReturnsViolationsAndAllowsSubsequentEmit`.

**Cross-assembly inheritdoc resolves when ReferencePaths is configured**: Verifies that
`Parse`, seeded with `ReferencePaths` pointing at the `ApiMark.DotNet.Fixtures.External`
fixture assembly's output, resolves the bare `<inheritdoc />` content on
`ExternalInheritDocClass.ExternalInterfaceMethod` (implemented from
`IExternalBaseInterface`, defined in the external fixture assembly) — proving the full
pipeline: Mono.Cecil assembly-resolver seeding, external base-type/interface resolution
while building the inheritance chain, and `ExternalXmlDocResolver` fallback in
`XmlDocReader`. This scenario is tested by
`DotNetGenerator_Parse_ExternalBaseWithReferencePaths_ResolvesInheritedDocumentation`.

**Cross-assembly inheritdoc remains unresolved when ReferencePaths is empty**: Verifies
that with `ReferencePaths` left at its default empty list, `Parse` and `Emit` complete
without throwing (confirming the defensive `AssemblyResolutionException` catch in the
inheritance-chain builder still holds) and that the `ExternalInterfaceMethod` member page
does not carry the externally-inherited summary text — the prior/unchanged behavior.
This scenario is tested by
`DotNetGenerator_Parse_ExternalBaseWithoutReferencePaths_LeavesInheritDocUnresolved`.

**Cross-assembly inheritdoc resolves when a ReferencePaths entry has different on-disk
casing**: Verifies that a `ReferencePaths` entry naming an existing directory with
different casing than its real on-disk spelling still resolves the same external
`<inheritdoc />` content as the identically-cased path, proving the reference-directory
pipeline normalizes each resolved directory to its actual on-disk casing (via
`ApiMark.Core.PathHelpers.NormalizeCase`) *before* filtering by `Directory.Exists`,
rather than discarding a differently-cased directory before normalization gets a chance
to resolve it. Uses a real, on-disk copy of the external fixture assembly under a
deliberately different-cased directory name so the test does not require a
case-sensitive host to run; however, it only proves the fix is actually exercised
(rather than trivially passing regardless of the fix) on a case-sensitive file system
such as the CI matrix's `ubuntu-latest` runner — on a case-insensitive host the OS
itself resolves the differently-cased path, so this test alone cannot distinguish fixed
from unfixed behavior there. This scenario is tested by
`DotNetGenerator_Parse_ReferencePathHasDifferentCasingThanOnDisk_StillResolvesInheritedDocumentation`.

**Cross-assembly inheritdoc resolves across two external hops**: Verifies that a bare
`<inheritdoc />` is followed correctly even when the locally-defined override's immediate
external base member (`ExternalMidBaseClass.DescribeGrand`) is itself an undocumented
bare `<inheritdoc />` override — resolution must continue up to
`ExternalGrandBaseClass.DescribeGrand`, entirely within the externally referenced
assembly, to find real documentation text. This proves `BuildInheritanceChain` recurses
into every resolvable external base type/interface rather than stopping after the first
external hop. This scenario is tested by
`DotNetGenerator_Parse_ExternalBaseTwoHops_ResolvesInheritedDocumentationAcrossBothHops`.

**LibraryDescription option propagates to parsed model options**: Verifies that when
`DotNetGeneratorOptions.LibraryDescription` is set, `Parse` threads the supplied value
unchanged into the resulting model's `Options.LibraryDescription`, confirming the
generator correctly carries this option through to the emitters that implement the
actual override-with-fallback precedence. This scenario is tested by
`DotNetGenerator_Parse_WithLibraryDescription_PropagatesToModelOptions`.

**MemberPageIndex and EmittedTypeIds are populated after Parse**: Verifies that after
`Parse` constructs the `DotNetEmitter` and a subsequent `Emit` call writes
gradual-disclosure output, `DotNetAstModel.MemberPageIndex` contains an entry for every
member actually emitted to its own page, and `EmittedTypeIds` contains every emitted
type's XML-doc ID — confirming `BuildCrefLinkIndices`/`CollectTypeCrefLinkIndex` recurse
correctly through every visible top-level and nested type using the emitter's own
visibility rules. This scenario is tested by
`DotNetAstModel_MemberPageIndexAndEmittedTypeIds_AfterGradualDisclosureEmit_ArePopulated`.

**Every generated gradual-disclosure link resolves to an actually-written page**:
Verifies, across the full fixture assembly, that every relative Markdown link emitted
by gradual-disclosure output — including the new `<see cref>`/`<seealso cref>`
cross-reference links built from `MemberPageIndex`/`CrefTargets` — resolves to a page
path that a writer actually wrote, confirming `BuildMemberPageIndex`'s grouping
decisions (overload grouping, operator grouping, case-collision grouping) exactly match
`WriteMembersSection`'s real output with no drift between the two. This scenario is
tested by `DotNetGenerator_Generate_GradualDisclosure_EveryGeneratedLinkResolvesToExistingPage`.

**Explicit indexer getter override maps to the interface property ID with its index
parameter**: Verifies that `MapAccessorReferenceToPropertyId` maps an explicit indexer
getter's override reference to the interface property's XML doc ID, including the index
parameter type list (e.g. `P:Namespace.IIndexerSource.Item(System.Int32)`), so an
explicit indexer implementation's inheritance target resolves to the same identifier the
interface property's own XML documentation uses. This scenario is tested by
`DotNetGenerator_MapAccessorReferenceToPropertyId_ExplicitIndexerGetterOverride_IncludesIndexParameter`.

**Explicit indexer setter override excludes the trailing value parameter**: Verifies that
`MapAccessorReferenceToPropertyId` maps an explicit indexer setter's override reference to
the same interface property ID as the getter, excluding the setter's own trailing `value`
parameter from the index parameter type list. This scenario is tested by
`DotNetGenerator_MapAccessorReferenceToPropertyId_ExplicitIndexerSetterOverride_ExcludesValueParameter`.

**Explicit generic interface override ID matches interface method ID**:
Verifies that `DotNetGenerator.BuildMethodIdFromReference` (used to resolve
an explicit-interface-override's inheritance target) produces an identifier
identical to `DotNetEmitter.BuildMemberId` applied to the interface method's
own `MethodDefinition` — including the `` ``N`` generic-arity suffix — so an
explicit override of a generic interface method correctly inherits its
documentation. This scenario is tested by
`DotNetGenerator_BuildMethodIdFromReference_ExplicitGenericInterfaceOverride_MatchesInterfaceMethodId`.

**Checked conversion reference ID matches its member ID**: Verifies that
`DotNetGenerator.BuildMethodIdFromReference` gives the checked explicit conversion of
`CheckedOperatorsStruct` the same `~System.Byte` suffix as `DotNetEmitter.BuildMemberId`, so an
inheritance chain through a checked conversion finds its documentation. This scenario is tested by
`DotNetGenerator_BuildMethodIdFromReference_CheckedExplicitConversion_MatchesMemberId`.

**Nested generic conversion reference ID matches the compiler's ID**: Verifies that
`DotNetGenerator.BuildMethodIdFromReference` gives the implicit conversion of the fixture
`CrefNestedHost<TOuter>.Slot<TInner>` the ID the compiler writes to the fixture's XML documentation, whose
source type carries each nested type's own arguments (``CrefNestedHost{`0}.Slot{`1}``) and whose suffix is
``~`1``, so an inheritance chain through such a conversion finds its documentation. This scenario is tested by
`DotNetGenerator_BuildMethodIdFromReference_NestedGenericConversion_MatchesCompilerXmlDocId`.

**Static constructor reference ID matches the compiler's ID**: Verifies that
`DotNetGenerator.BuildMethodIdFromReference` gives the documented static constructor of the fixture
`StaticFixtureClass` the ID the compiler writes, `M:ApiMark.DotNet.Fixtures.StaticFixtureClass.#cctor` (not the
metadata name `.cctor`), that this ID equals the one `DotNetEmitter.BuildMemberId` builds, and that the authored
summary is found under it. This scenario is tested by
`DotNetGenerator_BuildMethodIdFromReference_StaticConstructor_MatchesCompilerXmlDocId`.

**Default Visibility is PublicAndProtected**: Arrange options with no `Visibility`
set. Act: `Parse` and `Emit`. Expected: the options report `PublicAndProtected` with
enforcement disabled, the `ProtectedMembersClass.ProtectedMethod` page is written, and
the private method page is not. This scenario is tested by
`DotNetGeneratorOptions_Defaults_VisibilityIsPublicAndProtectedWithNoEnforcement` and
`DotNetGenerator_Generate_DefaultVisibility_EmitsProtectedMembersButNotPrivate`.

**Example code block honors its lang attribute**: Arrange the `LangExampleClass`
fixture whose examples use `lang="xml"`, `lang="powershell"`, and no attribute.
Act: emit gradual-disclosure and single-file output. Expected: each code fence carries
the declared language, with `csharp` for the unannotated block. This scenario is tested
by `DotNetGenerator_Generate_ExampleWithLangAttribute_EmitsMatchingCodeFenceLanguage`.

**Mapped external assembly links to its documentation**: Arrange `ReferencePaths`
containing the logging-abstractions DLL and `ExternalLinks` mapping its name to
`../OtherLib/api`. Act: `Parse` and `Emit`. Expected: the `ILogger` parameter cell on
`TypeLinkFixture.Log` is a link into the mapped root and no External Types section is
written. This scenario is tested by
`DotNetGenerator_Generate_ExternalLinksMapped_LinksTypeAndSkipsExternalTypesTable`.

**Mapping value may be an http(s) URL**: Same arrangement with the value
`https://docs.example.com/other/api/`. Expected: the link target is the absolute URL.
This scenario is tested by `DotNetGenerator_Generate_ExternalLinksHttpsUrl_EmitsAbsoluteLink`.

**Mapping key is case-insensitive**: Same arrangement with the key upper-cased.
Expected: the link is still produced. This scenario is tested by
`DotNetGenerator_Generate_ExternalLinksKeyDifferentCase_StillLinks`.

**Reference path may be the directory holding the DLL**: Arrange `ReferencePaths` with
the DLL's directory. Expected: the DLL is found, links are produced, and no warning is
written. This scenario is tested by
`DotNetGenerator_Generate_ExternalLinksDirectoryReferencePath_FindsAssembly`.

**Multiple mappings: an unusable one does not block a usable one**: Arrange one mapping
for a missing assembly and one for the logging DLL. Expected: a warning names the
missing assembly and the logging types are still linked. This scenario is tested by
`DotNetGenerator_Generate_ExternalLinksMultipleMappings_HonorsUsableOnes`.

**Missing mapped DLL falls back to the table with a warning**: Arrange a mapping but no
matching DLL in `ReferencePaths`. Expected: a `Warning:` line is written through the
context, and `ILogger` stays in the External Types table. This scenario is tested by
`DotNetGenerator_Generate_ExternalLinksWithoutReferenceDll_FallsBackToExternalTypesTable`.

**Corrupt mapped DLL falls back to the table with a warning**: Arrange a file named like
the mapped assembly that is not a .NET assembly. Expected: `Parse` does not throw, a
warning says the DLL could not be read, and the table fallback applies. This scenario is
tested by `DotNetGenerator_Generate_ExternalLinksCorruptDll_WarnsAndFallsBack`.

**Unsafe mapping values are rejected**: Arrange mapping values `javascript:alert(1)`,
`file:///etc/docs`, `/rooted/api`, and an empty string. Expected: each produces a
warning that the value must be a relative path or an http(s) URL, and the table
fallback applies. This scenario is tested by
`DotNetGenerator_Generate_ExternalLinksInvalidValue_WarnsAndFallsBack`.

**The global namespace is a sibling root**: Call `ComputeRootNamespaces` with the namespaces
`""`, `A`, `A.B`, and `C`. Expected: the result is `""`, `A`, and `C`, so the global namespace is
kept as a root and does not hide or get hidden by the others. This scenario is tested by
`DotNetGenerator_ComputeRootNamespaces_GlobalNamespaceAmongNamespaces_TreatedAsSiblingRoot`.

**In parameters keep their documentation**: Generate gradual-disclosure output for the fixture
assembly. Expected: the `InParameterDevice` Methods table row for `BeginContent` reads
`BeginContent(in InParameterEvent e)` with the summary `Called when a content scope begins.`, the
`BeginContent` member page lists the parameter description `The scope event.` and shows no
no-description placeholder, and no page key or emitted text contains `modreq`. These scenarios are
tested by `DotNetGenerator_TypePage_VirtualInParameter_RendersInKeywordAndXmlSummary` and
`DotNetGenerator_MemberPage_VirtualInParameter_ShowsParameterDescription`.

**Function pointer members keep their documentation**: Generate gradual-disclosure output for the fixture
assembly. Expected: the `FunctionPointerShapes` page and its `Invoke` and operators pages carry the members'
summaries (no no-description placeholder), no text names a type `method`, and the `Invoke` heading reads
`Invoke(delegate\*\<int, void\>, delegate\* unmanaged[Cdecl]\<int, int\>, delegate\*\<ref int, out string?, in int, void\>)`.
This scenario is tested by `DotNetGenerator_Generate_FunctionPointerMembers_ShowDocumentationAndCSharpTypes`.

**Generated types are omitted by default**: Generate output at `ApiVisibility.All` for the fixture
assembly, and single-file output at `ApiVisibility.All` for an executable written to a temporary
folder whose entry point is a global-namespace `AutoGeneratedProgram` (synthesized with Mono.Cecil,
because the fixture libraries cannot carry an entry point) alongside a public `Sample.App.Widget`.
Expected: `CompilerGeneratedMarkedClass` has no page and is not listed on its namespace page; the
single-file headings contain neither `AutoGeneratedProgram` nor the global namespace, but do contain
`Widget`. These scenarios are tested by
`DotNetGenerator_Generate_CompilerGeneratedAttributeType_IsExcluded` and
`DotNetGenerator_Generate_TestSdkEntryPoint_OmitsAutoGeneratedProgramAndGlobalNamespace`.

**Inherited documentation of explicit and indexer implementations**: Verifies that the inheritance target of
every explicit implementation of a closed, nested, or own-parameter generic interface method, property, indexer,
and event names the open interface type and equals the interface member's own ID; that at the All tier the
explicit members of `ExplicitGenericImpl` show the inherited interface summaries and `ExplicitNestedImpl.Combine`
its own summary instead of the placeholder; and that the implicit indexer of `ImplicitIndexerClass` inherits the
interface indexer's summary. These scenarios are tested by
`DotNetGenerator_BuildMethodIdFromReference_ClosedGenericInterfaceOverride_MatchesInterfaceMemberId`,
`DotNetGenerator_Generate_ExplicitInterfaceMembers_ShowDocumentation`, and
`DotNetGenerator_Generate_ImplicitIndexerImplementation_InheritsDocumentation`.

**Explicit generic-math operators on the operators page**: Verifies that at the All tier the explicitly implemented
operators of `GenericMathVector` appear on its operators page under C# headings
(`IAdditionOperators\<GenericMathVector, GenericMathVector, GenericMathVector\>.operator checked +(...)`) with C#
signatures and their summaries, that no member page is written for them, and that the overview rows of
`ExplicitGenericImpl` name its explicit members in C# syntax without `private`. This scenario is tested by
`DotNetGenerator_Generate_GenericMathExplicitOperators_RenderOnOperatorsPageInCSharp`.

**Explicit implementations at the default tier**: Generate gradual-disclosure output with default options. Expected:
pages exist for the explicit implementations of the public, protected, and protected internal interfaces of
`ExplicitVisibilityHost.Implementer` (including the explicit property), none for the private protected, private, and
internal ones, and the cref in the implementer's remarks links to `Implementer/IPublicHook.Hook.md`. Tested by
`DotNetGenerator_Generate_DefaultTier_DocumentsExplicitImplementationsOfVisibleInterfaces`.

**Names sort in ordinal order on every culture**: Under the `sv-SE` culture, compute the root namespaces of `alpha`,
`Beta`, `Beta.Inner`, and `_Gamma`, and parse the fixture assembly, whose `OrdinalSort` namespace holds the types
`SortedMembers`, `Zulu`, and `alphaShape` and the child namespaces `Beta` and `alpha`. Expected: the roots
`Beta`, `_Gamma`, `alpha`; the child namespaces `OrdinalSort.Beta` before `OrdinalSort.alpha`; the types
`SortedMembers`, `Zulu`, `alphaShape`; and every namespace in ordinal order, where a culture-aware comparison puts
`alpha` first. Tested by `DotNetGenerator_ComputeRootNamespaces_MixedCaseUnderSwedishCulture_UsesOrdinalOrder` and
`DotNetGenerator_Parse_MixedCaseNamesUnderSwedishCulture_ListsNamespacesAndTypesInOrdinalOrder`.

**Override of a grand-base method inherits its documentation**: Arrange `DocChainLeaf : DocChainMiddle : DocChainRoot`,
where only the root declares `Describe` and the leaf overrides it with a bare `<inheritdoc/>`. Expected: the leaf's
`Describe` page shows the root's summary and returns text. Tested by
`DotNetGenerator_Generate_OverrideOfGrandBaseMethod_InheritsDocumentation`.

**Overrides of grand-base properties and events inherit their documentation**: Arrange the leaf's `Name` property and
`Changed` event overrides, and the existing `InheritedAbstractLeaf.Name` override of an abstract property two levels
up. Expected: each page shows the base member's summary. Tested by
`DotNetGenerator_Generate_OverrideOfGrandBaseProperty_InheritsDocumentation`.

**Override of a generic base method**: Arrange `DocStringAcceptor : DocGenericBase<string>` overriding
`Accept(string)`. Expected: the summary of `DocGenericBase<T>.Accept(T)`. Tested by
`DotNetGenerator_Generate_OverrideOfGenericBaseMethod_InheritsDocumentation`.

**Implicit implementation of a generic interface**: Arrange `DocStringComparer : IDocComparer<string>` implementing
`CompareItems(string, string)`. Expected: the summary of `IDocComparer<T>.CompareItems(T, T)`. Tested by
`DotNetGenerator_Generate_ImplicitGenericInterfaceImplementation_InheritsDocumentation`.

**Implementation of an interface inherited through another interface**: Arrange
`DocHierarchyImplementation : IDocHierarchyDerived<string>`, where `IDocHierarchyDerived<T> : IDocHierarchyBase<T>`
declares no members and the root declares the documented `HandleValue(T)`, `LatestValue`, and `ValueReceived`.
Expected: each implementation's page shows the root interface member's summary. Tested by
`DotNetGenerator_Generate_ImplementationOfInheritedGenericInterface_InheritsDocumentation`.

**Interface search on unflattened metadata**: Arrange a synthetic type whose metadata lists only
`IDocHierarchyDerived<string>`. Expected: `ResolveInterfaces` yields `IDocHierarchyDerived` and then
`IDocHierarchyBase`, each with its parameter mapped to `System.String`. Tested by
`DotNetGenerator_ResolveInterfaces_UnflattenedInterfaceHierarchy_ComposesSubstitutions`.

**Interface search on flattened metadata**: Arrange the compiled `DocHierarchyImplementation`, whose metadata lists
the root interface both directly and through the derived one. Expected: `ResolveInterfaces` yields each interface
once. Tested by `DotNetGenerator_ResolveInterfaces_FlattenedInterfaceHierarchy_VisitsEachInterfaceOnce`.

**Implicit implementation of an external generic interface**: Arrange `DocStringComparer`'s implementation of
`IExternalGenericInterface<int>.Transform` with the external fixture as a reference path. Expected: the summary from
the external fixture's XML documentation. Tested by
`DotNetGenerator_Parse_ExternalGenericInterfaceImplementation_ResolvesWithReferencePaths`.

**Declaring assembly loaded from a reference path's folder**: Arrange the global-namespace fixture DLL as the only
reference path; the external fixture lies in the same folder but is not configured. Expected:
`ExternalInheritDocClass.ExternalInterfaceMethod` shows the external interface member's summary, read from the XML
beside the loaded external fixture. Tested by
`DotNetGenerator_Parse_DeclaringAssemblyInReferencePathFolder_ResolvesFromLoadedAssemblyXml`.

**Framework inheritdoc from the targeting pack** (environment check, not linked to a requirement): Arrange the
targeting pack's `System.Runtime.dll` (with its XML beside it) of the running major version as the reference path;
the test is skipped when no such pack exists. Expected: `DocChainLeaf.ToString` shows the summary of
`Object.ToString` (reached through two base classes) and `DocStringComparer.Compare` that of
`IComparer<T>.Compare`. Tested by `DotNetGenerator_Parse_FrameworkInheritDoc_ResolvesFromTargetingPackXml`.

**Namespace doc files**: Verifies that a `NamespaceDocs` text for a documented namespace without a `NamespaceDoc`
class reaches the model, that a blank text counts as no text even for a namespace with a `NamespaceDoc` class, that a
text for a namespace that also has a `NamespaceDoc` class fails the parse with an `InvalidOperationException` naming
the namespace, and that a text for a namespace not in the assembly, or whose types are all excluded, writes one
`Warning APIMARK002` line naming it and is ignored. These scenarios are tested by
`DotNetGenerator_Parse_NamespaceDocs_ValidTextInModelBlankIgnored`,
`DotNetGenerator_Parse_NamespaceDocAndCarrier_ThrowsNamingNamespace`, and
`DotNetGenerator_Parse_NamespaceDocForUndocumentedNamespace_WarnsApimark002`.
