## DotNetAstModel

### Verification Approach

`DotNetAstModel` is unit-tested by parsing a real fixture assembly with
`DotNetGenerator.Parse` and then inspecting the resulting model properties.
No mocking is required because the data model is a plain value object; the
test simply calls `Parse` to obtain a populated instance. An
`InMemoryMarkdownWriterFactory` is used only by the test that drives a
gradual-disclosure emit to inspect the page index; other tests need no
Markdown output.

### Test Environment

Tests require the compiled fixture assembly and its XML documentation file.
No external service, network dependency, or privileged configuration is needed.

### Acceptance Criteria

- All `DotNetAstModel` tests pass with zero failures.
- `AllNamespaces` returns namespace names in ordinal alphabetical order.
- `ByNamespace` contains an entry for each namespace present in the fixture assembly.
- `RootNamespaces` is non-empty after parsing.
- `Options` returns the same `DotNetGeneratorOptions` instance passed to the constructor.
- `Assembly` is non-null and has the expected name after parsing.
- `Resolver` is non-null after parsing.
- `XmlDocs` is non-null after parsing.
- `NamespaceDescriptions` is non-null after parsing.
- All collection-type properties (`AllNamespaces`, `ByNamespace`, `RootNamespaces`) expose read-only interfaces.
- `CrefTargets` is populated eagerly by `Parse` and resolves a known fixture
  type's XML-doc cref ID.
- `MemberPageIndex` and `EmittedTypeIds` are populated by `Parse` and contain entries for
  known visible fixture symbols.
- `SetMemberPageIndex` throws `InvalidOperationException` when called a second time.
- The default visibility is public and protected, and protected members are indexed.
- `NamespaceDescription` accessors return `null`/empty when no IDs are set, return carrier
  text when IDs are set, and propagate each example block's language.

### Test Scenarios

**AllNamespaces returns namespaces in alphabetical order**: Verifies that
`DotNetAstModel.AllNamespaces` returns all parsed namespaces in ordinal
alphabetical order so downstream pages list namespaces in a stable, deterministic
sequence. This scenario is tested by
`DotNetAstModel_AllNamespaces_ReturnsAlphabeticallySorted`.

**ByNamespace contains the fixture namespace**: Verifies that
`DotNetAstModel.ByNamespace` contains an entry for the fixture namespace after
parsing, confirming that type-lookup by exact namespace name is reliable. This
scenario is tested by `DotNetAstModel_ByNamespace_ContainsFixtureNamespace`.

**RootNamespaces is non-empty**: Verifies that `DotNetAstModel.RootNamespaces`
is populated after parsing the fixture assembly, confirming that the root-namespace
index used when building namespace folder paths is correctly initialized. This
scenario is tested by `DotNetAstModel_RootNamespaces_ContainsFixtureNamespace`.

**Options returns the same instance passed at construction**: Verifies that
`DotNetAstModel.Options` returns the same `DotNetGeneratorOptions` instance that
was passed at construction, confirming that configuration is preserved through the
parse step for use during emission. This scenario is tested by
`DotNetAstModel_Options_ReturnsOptionsPassedAtConstruction`.

**Assembly property returns the loaded assembly**: Verifies that
`DotNetAstModel.Assembly` is non-null and has the expected name after parsing,
confirming that the Mono.Cecil `AssemblyDefinition` is retained in the model for
member iteration during emission. This scenario is tested by
`DotNetAstModel_Assembly_ReturnsLoadedAssembly`.

**Resolver property is non-null**: Verifies that `DotNetAstModel.Resolver` is
non-null after parsing, confirming that the type-reference resolver used during
link generation is initialized as part of the model. This scenario is tested by
`DotNetAstModel_Resolver_AfterParse_IsNotNull`.

**XmlDocs property is non-null**: Verifies that `DotNetAstModel.XmlDocs` is
non-null after construction, confirming that the XML documentation reader is
retained in the model for per-member lookups during emission. This scenario is
tested by `DotNetAstModel_XmlDocs_AfterParse_IsNotNull`.

**NamespaceDescriptions property is non-null**: Verifies that
`DotNetAstModel.NamespaceDescriptions` is non-null after construction, confirming
that the namespace description map (populated from NamespaceDoc carriers) is
initialized in the model even when no carriers are present. This scenario is
tested by `DotNetAstModel_NamespaceDescriptions_AfterParse_IsNotNull`.

**All collection-type properties expose read-only interfaces**: Verifies that
`AllNamespaces`, `ByNamespace`, and `RootNamespaces` properties all return
`IReadOnly*` interface types, confirmed by the C# compiler type system — no runtime
test is required for the static guarantee. Supplementary runtime test:
`DotNetAstModel_Collections_ExposeReadOnlyInterfaces` asserts that the runtime
types satisfy the interface constraints by calling `Assert.IsType<T>(value, exactMatch: false)`
on each collection property.

**CrefTargets resolves a known fixture type after Parse**: Verifies that
`DotNetAstModel.CrefTargets` is constructed eagerly during `DotNetGenerator.Parse`
(it needs only the assembly, not the emitter's visibility rules) and can resolve
a known fixture type's XML-doc cref ID to its `TypeDefinition`. This scenario is
tested by `DotNetAstModel_CrefTargets_AfterParse_ResolvesKnownFixtureType`.

**MemberPageIndex and EmittedTypeIds are populated after gradual-disclosure emit**:
Verifies that `DotNetAstModel.MemberPageIndex` and `DotNetAstModel.EmittedTypeIds`
are populated (`DotNetGenerator.Parse` calls `SetMemberPageIndex` after constructing
the emitter) and remain populated after a `DotNetEmitterGradualDisclosure` has run
`Emit` against the model, and that the index/set contain entries for a known visible
fixture member/type.
This scenario is tested by
`DotNetAstModel_MemberPageIndexAndEmittedTypeIds_AfterGradualDisclosureEmit_ArePopulated`.

**SetMemberPageIndex rejects a second call**: Arrange a parsed model (whose `Parse` already
called `SetMemberPageIndex`). Act by calling it again. Expected: `InvalidOperationException`.
Tested by `DotNetAstModel_SetMemberPageIndex_CalledAfterParse_Throws`.

**Default visibility indexes protected members**: Arrange default generator options. Act by
parsing and reading the model. Expected: visibility is `PublicAndProtected` and protected
fixture members appear in `MemberPageIndex`. Tested by
`DotNetAstModel_DefaultVisibility_IsPublicAndProtected_AndIndexesProtectedMembers`.

**NamespaceDescription without IDs**: Arrange a `NamespaceDescription` with null member IDs.
Act by calling the summary, remarks and example accessors. Expected: `null`, `null` and an empty
list. Tested by `NamespaceDescription_NullIds_ReturnNullAndEmpty`.

**NamespaceDescription with IDs**: Arrange a description using the NamespaceDoc carrier IDs of
the fixture. Act by calling the accessors. Expected: the carrier's summary, remarks and examples.
Tested by `NamespaceDescription_WithIds_ReturnsCarrierText`.

**NamespaceDescription propagates example language**: Arrange a carrier with examples in more
than one language. Act with `GetExampleParts`. Expected: each code block keeps its own `lang`.
Tested by `NamespaceDescription_GetExampleParts_PropagatesLanguage`.

**Namespace see-also references**: Arrange a `NamespaceDescription` whose see-also carrier is `DocWidget` and one
without a carrier. Expected: the carrier's three references, equal to `XmlDocReader.GetSeeAlso`, and an empty list.
Tested by `NamespaceDescription_GetSeeAlso_ReadsCarrierReferences`.

**Namespace files held by the model**: Verifies that the parsed namespace texts are held in `NamespaceFiles` by
namespace, and that a blank text is not. This scenario is tested by
`DotNetGenerator_Parse_NamespaceDocs_ValidTextInModelBlankIgnored`, which inspects the model the generator builds.
