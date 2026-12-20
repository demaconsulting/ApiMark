## DocumentationCoverageChecker

### Verification Approach

`DocumentationCoverageChecker` is unit-tested against the shared `ApiMark.DotNet.Fixtures`
compiled test assembly, using its real, compiler-generated XML documentation for some scenarios
and hand-written temporary XML documentation files (written and deleted by each test) for
scenarios that need to control which types/members are documented. Because the Fixtures assembly
and its compiler-generated XML doc cannot be hand-edited for individual assertions, tests that
need to isolate a single fixture type from the rest of the assembly use an `ExcludeAllExcept`
helper that generates exact-match `--exclude`-style wildcard patterns for every top-level type
except the one(s) under test, scoping `Check` down to a single fixture type without ever
modifying the Fixtures project. No mocking is required; the unit's only dependencies
(`DotNetEmitter` and `DotNetGenerator` static predicates, `XmlDocReader`) are exercised directly.

### Test Environment

Tests require the compiled `ApiMark.DotNet.Fixtures` test assembly and its
XML documentation file (built as part of the normal test build) for the
real-fixture scenarios, and write access to the temporary file system path
for hand-built XML doc fixtures. No external service or network dependency
is needed.

### Acceptance Criteria

- All `DocumentationCoverageChecker` tests pass with zero failures.
- A fully documented scope (every type/member has a non-empty `<summary>`)
  reports zero violations, and `CheckedCount` matches the number of types and
  members scanned.
- Scanning the real `ApiMark.DotNet.Fixtures` assembly's XML doc reports the
  expected undocumented method.
- A type missing a `<summary>` is reported as a `Type` violation.
- A method missing a `<summary>` is reported as a `Method` violation.
- A property missing a `<summary>` is reported as a `Property` violation.
- A field missing a `<summary>` is reported as a `Field` violation.
- An event missing a `<summary>` is reported as an `Event` violation.
- A fully documented type with a fully documented nested type reports zero
  violations at both levels, and `CheckedCount` includes both levels.
- A nested type member missing a `<summary>` is reported as a violation
  attributed to the nested type.
- The `PublicAndProtected` enforcement tier includes protected members that
  the `Public` tier does not see, independent of the emission
  `DotNetGeneratorOptions.Visibility` tier.
- A type matched by an exclude pattern is skipped entirely — not counted in
  `CheckedCount` and not reported as a violation.
- When `includeObsolete` is `false` (the default), an obsolete type is
  skipped entirely.
- When `includeObsolete` is `true`, an obsolete type is scanned and its
  missing summary is reported.
- A `NamespaceDoc` carrier type is never checked, regardless of its
  documentation state.
- A record's synthesized `EqualityContract` property is never reported as
  undocumented, for a sealed record (`All` visibility), a non-sealed public
  record (`PublicAndProtected` visibility), and a derived record (`All`
  visibility), while a hand-written property of the same name on a normal
  class is still reported.
- A field-like event's compiler-generated backing field is never reported as
  undocumented when the event itself is documented.
- A method carrying `GeneratedCodeAttribute` with only a `<remarks>` (no
  `<summary>`) is not reported as undocumented, while a hand-written method
  with only a `<remarks>` is still reported.
- A delegate type's synthesized members are never reported, at any tier and for generic and
  non-generic delegates; only the delegate type itself is checked (`CheckedCount` is 1 with no
  XML docs, and a documented delegate reports zero violations).
- With debug symbols loaded, a compiler-generated parameterless constructor is neither checked
  nor reported, also when its type's initializers use `switch` expressions, while an undocumented
  hand-written parameterless constructor, including a struct's, is reported. The hand-written
  cases that the detection rejects, including the `#line hidden` and `: this(...)` cases, are
  verified at the predicate in the DotNetEmitter verification, which this check shares.
- Without debug symbols, a compiler-generated parameterless constructor is checked and reported
  when undocumented.
- A static constructor written in source is checked only at the `All` tier and reported as `Type.static Type()`; a
  synthesized static constructor is never checked.

### Test Scenarios

**Fully documented scope reports zero violations**: Verifies that when every
type and member in the scanned scope has a non-empty `<summary>`,
`Check` returns an empty `UndocumentedItems` list and a `CheckedCount`
equal to the number of items scanned (including the compiler-generated
implicit parameterless constructor, which is hand-documented in this test's
XML fixture so it does not itself appear as a violation). This scenario is
tested by `Check_FullyDocumentedScope_ReportsZeroViolations`.

**Documented checked operators report zero violations**: Arrange the fixture assembly scoped to
`CheckedOperatorsStruct` and its compiled XML documentation, whose checked explicit conversion is
documented under an ID ending in `~System.Byte`. Act by calling `Check` at the `Public` tier.
Expected: 16 items checked (the type, its property, its constructor, and its 13 operators) and no
undocumented item. This scenario is tested by
`Check_DocumentedCheckedOperators_ReportsZeroViolations`.

**Documented nested generic members report zero violations**: Arrange the fixture assembly scoped to
`CrefNestedHost<TOuter>` and its compiled XML documentation, whose nested `Slot<TInner>`,
`Slot<TInner>.Cell<TLeaf>`, and `Slot<TInner>.Rack` members include conversion operators, an indexer, methods taking
constructed nested types, and methods taking an array and a reference of one, documented under IDs such as
``CrefNestedHost{`0}.Slot{`1}`` and ``CrefNestedHost{`0}.Slot{`1}[]``. Act by calling `Check` at the
`Public` tier. Expected: 16 items checked (the five types and the eleven members of `Slot`, `Cell`, and `Rack`) and no
undocumented item. This scenario is tested by
`Check_DocumentedNestedGenericMembers_ReportsZeroViolations`.

**Implicit default constructor with symbols is not checked**: Arrange the
fixture assembly loaded with its debug symbols and an XML doc that documents
`ImplicitDefaultConstructorClass` and its two properties but not its
compiler-generated constructor. Expected: `CheckedCount` is 3 and nothing is
reported. Tested by
`Check_ImplicitConstructorWithPropertyInitializers_IsNotFlagged`.

**Undocumented hand-written parameterless constructor is reported**: Arrange
the fixture assembly loaded with its debug symbols and an XML doc that
documents `ExplicitEmptyConstructorClass` but not its explicit empty
constructor, whose IL matches a compiler-generated one. Expected:
`CheckedCount` is 2 and the constructor is the single reported `Method`.
Tested by `Check_ExplicitParameterlessConstructorWithoutSummary_IsFlagged`.

**Implicit default constructor with switch initializers is not checked**:
Arrange the fixture assembly loaded with its debug symbols and an XML doc that
documents `ImplicitDefaultConstructorSwitchClass`, its `switch`-initialized
field `Retries`, and its `switch`-initialized property `Mode`, but not its
compiler-generated constructor. Expected: `CheckedCount` is 3 and nothing is
reported. Tested by `Check_ImplicitConstructorWithSwitchInitializers_IsNotFlagged`.

**Undocumented struct parameterless constructor is reported**: Arrange the
fixture assembly loaded with its debug symbols and an XML doc that documents
`ExpressionBodiedConstructorStruct` and its fields `Initial` and `Value` but
not its expression-bodied constructor, whose only sequence point covers one
field store. Expected: `CheckedCount` is 4 and the constructor is the single
reported `Method`. Tested by
`Check_StructParameterlessConstructorWithoutSummary_IsFlagged`.

**Implicit default constructor without symbols is reported**: Arrange the
fixture assembly loaded without debug symbols and the same XML doc as the
first implicit-constructor scenario. Expected: `CheckedCount` is 4 and the
compiler-generated constructor is the single reported item, because without
symbols it cannot be told apart from a hand-written one. Tested by
`Check_ImplicitConstructorWithoutSymbols_IsFlagged`.

**Real fixture XML doc reports the expected undocumented method**: Verifies
that scanning the real, compiler-generated XML documentation for
`ApiMark.DotNet.Fixtures` reports the known undocumented method as a
violation. This scenario is tested by
`Check_RealFixtureDoc_ReportsUndocumentedMethod`.

**Type missing a summary is reported as a Type violation**: Verifies that a
type with no `<summary>` element produces an `UndocumentedApiItem` with
`Kind == "Type"` and the type's full name as
`DisplayName`. This scenario is tested by
`Check_TypeMissingSummary_ReportsTypeViolation`.

**Method missing a summary is reported as a Method violation**: Verifies
that an undocumented method produces a `Method`-kind violation whose
`DisplayName` includes the method's simplified parameter list (e.g.
`GetGreeting(string)`), matching `DotNetEmitter`'s display-name format. This
scenario is tested by `Check_MethodMissingSummary_ReportsMethodViolation`.

**Property missing a summary is reported as a Property violation**: Verifies
that an undocumented property produces a `Property`-kind violation. This
scenario is tested by
`Check_PropertyMissingSummary_ReportsPropertyViolation`.

**Field missing a summary is reported as a Field violation**: Verifies that
an undocumented field produces a `Field`-kind violation. This scenario is
tested by `Check_FieldMissingSummary_ReportsFieldViolation`.

**Event missing a summary is reported as an Event violation**: Verifies that
an undocumented event produces an `Event`-kind violation. This scenario is
tested by `Check_EventMissingSummary_ReportsEventViolation`.

**Nested type fully documented checks both levels with zero violations**:
Verifies that recursion into a fully documented nested type contributes to
`CheckedCount` without producing any violations. This scenario is tested by
`Check_NestedTypeFullyDocumented_ChecksBothLevelsWithZeroViolations`.

**Nested type member missing a summary reports a violation on the nested
type**: Verifies that a violation inside a nested type is attributed to the
nested type's qualified name, not the containing type. This scenario is
tested by `Check_NestedTypeMemberMissingSummary_ReportsViolationOnNestedType`.

**PublicAndProtected tier includes protected members not seen at the Public
tier**: Verifies that the enforcement visibility tier is evaluated
independently of the emission `Visibility` tier — a protected member invisible
at `ApiVisibility.Public` is scanned (and, if undocumented, reported) at
`ApiVisibility.PublicAndProtected`. This scenario is tested by
`Check_PublicAndProtectedTier_IncludesProtectedMembersNotSeenAtPublicTier`.

**Exclude pattern matches type; type is not checked**: Verifies that a type
matched by an exclude pattern contributes neither to `CheckedCount` nor to
`UndocumentedItems`, mirroring the emission exclude-pattern filter. This
scenario is tested by `Check_ExcludePatternMatchesType_TypeIsNotChecked`.

**IncludeObsolete false skips an obsolete type**: Verifies that an obsolete
type is entirely excluded from the scan (not counted, not reported) when
`includeObsolete` is `false`, the default enforcement behavior. This
scenario is tested by `Check_IncludeObsoleteFalse_SkipsObsoleteType`.

**IncludeObsolete true scans an obsolete type and reports its missing
summary**: Verifies that when `includeObsolete` is `true`, an obsolete type
is scanned and its missing `<summary>` is reported like any other type. This
scenario is tested by
`Check_IncludeObsoleteTrue_ScansObsoleteTypeAndReportsMissingSummary`.

**Required-members constructors are checked**: Verifies that the constructors of a type with `required`
members, which the compiler marks with its own `[Obsolete]`, are checked and reported when undocumented, while
the constructor the source marks `[Obsolete]` is still skipped when `includeObsolete` is `false`. This scenario
is tested by `Check_UndocumentedRequiredMembersConstructor_ReportsViolation`.

**Ref structs are checked**: Verifies that undocumented ref structs, which the compiler marks with its own
`[Obsolete]`, are reported together with their members, while a ref struct the source marks `[Obsolete]` is still
skipped when `includeObsolete` is `false`. This scenario is tested by `Check_UndocumentedRefStructs_ReportsViolations`.

**Nested types follow the obsolete and exclude-pattern filters**: Arrange `NestedFilterOuter` with an empty XML
documentation file. Expected: with `includeObsolete` `false` the reported nested types are `Inner`, `Inner.Deeper`,
and `NestedRef` (a ref struct marked obsolete only by the compiler); with `true` the obsolete `OldNested` and
`OldNestedRef` are added; with a pattern excluding `Inner`, only `NestedRef` remains, because `Inner.Deeper` is skipped
with `Inner`. These are the nested types the generated output documents. This scenario is tested by
`Check_NestedObsoleteAndExcludedTypes_FollowFilters`.

**NamespaceDoc carrier is never checked**: Verifies that an
`internal static class NamespaceDoc` carrier type is always excluded from
the scan, regardless of its own documentation state — it is not a
documentable API surface member. This scenario is tested by
`Check_NamespaceDocCarrier_IsNeverChecked`.

**Sealed record at All visibility does not report EqualityContract**:
Verifies that a sealed record's `private` `EqualityContract` property
(visible only at `ApiVisibility.All`) is excluded from the scan. This
scenario is tested by
`Check_SealedRecordAtAllVisibility_DoesNotReportEqualityContract`.

**Non-sealed public record at PublicAndProtected does not report
EqualityContract**: Verifies that a non-sealed record's `protected virtual`
`EqualityContract` property is excluded at `ApiVisibility.PublicAndProtected`,
not just at `All`. This scenario is tested by
`Check_NonSealedPublicRecordAtPublicAndProtected_DoesNotReportEqualityContract`.

**Derived record at All visibility does not report EqualityContract**:
Verifies that a derived record's `protected override` `EqualityContract`
property is also excluded. This scenario is tested by
`Check_DerivedRecordAtAllVisibility_DoesNotReportEqualityContract`.

**Hand-written EqualityContract property is still reported**: Verifies that
a hand-written, non-compiler-generated property named `EqualityContract` on
a normal (non-record) class is still reported as undocumented, confirming
the exclusion is scoped to compiler-generated members only, not to the name.
This scenario is tested by
`Check_HandWrittenEqualityContractProperty_IsStillReported`.

**Listed record synthesized members are not reported**: Scope the scan to the records of the `MemberListingShapes`
fixture (positional records, a derived record, a generic record, two record structs, and a record with hand-written
record members) at `All` with obsolete APIs included. Expected: no undocumented item names a `Deconstruct`, an
`Equals`, or an operator, although the documentation lists the synthesized ones. This scenario is tested by
`DocumentationCoverageChecker_Check_RecordSynthesizedMembers_NotReported`.

**Documented field-like event does not report its backing field**: Verifies
that a field-like event's compiler-generated backing field (which shares the
event's exact name) is not separately reported as an undocumented `Field`
when the event itself carries a `<summary>`. This scenario is tested by
`Check_DocumentedFieldLikeEvent_DoesNotReportBackingField`.

**GeneratedRegex method with only remarks is not reported**: Verifies that a
`[GeneratedRegex]`-generated partial method, whose compiled XML doc carries
only a `<remarks>` (the source generator having replaced the author's
`<summary>`), is not reported as undocumented because it carries
`GeneratedCodeAttribute`. This scenario is tested by
`Check_GeneratedRegexMethodWithOnlyRemarks_IsNotReported`.

**Hand-written method with only remarks is still reported**: Verifies that a
hand-written method with only a `<remarks>` (no `GeneratedCodeAttribute`) is
still reported as undocumented, confirming the `<remarks>` fallback is
scoped to generated-code members only. This scenario is tested by
`Check_HandWrittenMethodWithOnlyRemarks_IsStillReported`.

**Delegate members are not reported (non-generic, All tier)**: Arrange the `ServiceEvent`
delegate with no XML docs, scoped by exclude patterns. Act by calling `Check` at
`ApiVisibility.All`. Expected: `CheckedCount` is 1 and the single violation has kind `Type`.
Tested by `Check_DelegateAtAllVisibility_DoesNotReportSynthesizedMembers`.

**Delegate members are not reported (generic delegate)**: Arrange the generic
`SampleTransform<TInput, TResult>` delegate with no XML docs. Act by calling `Check` at `All`.
Expected: `CheckedCount` is 1 and the single violation has kind `Type`. Tested by
`Check_GenericDelegateAtAllVisibility_DoesNotReportSynthesizedMembers`.

**Delegate members are not reported (Public tier)**: Arrange `ServiceEvent` with no XML docs.
Act by calling `Check` at `ApiVisibility.Public`. Expected: `CheckedCount` is 1 and the single
violation has kind `Type`. Tested by
`Check_DelegateAtPublicVisibility_DoesNotReportSynthesizedMembers`.

**Documented delegates report zero violations**: Arrange both fixture delegates with a
`<summary>` for each type and none for their synthesized members. Act by calling `Check` at `All`.
Expected: `CheckedCount` is 2 and no violation is reported. Tested by
`Check_DocumentedDelegates_ReportsZeroViolations`.

**Unresolved inheritdoc counts as documented**: Arrange hand-written XML where
`InnerNamespaceClass.Compute(int)` carries only a bare `<inheritdoc/>`. Act by calling `Check`.
Expected: the method is not reported. Tested by `Check_UnresolvedInheritDoc_CountsAsDocumented`.

**Documented explicit interface members report zero violations**: Arrange the explicit-implementation fixtures
(`ExplicitNestedImpl`, `ExplicitShapeImpl`, `ExplicitGenericHost<T>`, `ExplicitValueImpl`, `GenericMathVector`,
and `ConvertibleShape`) with the real XML documentation. Act by calling `Check` at `All`. Expected: more than
twenty items are checked and none is reported, because the explicit members are found by the compiler's IDs.
Tested by `Check_DocumentedExplicitInterfaceMembers_ReportsNoViolation`.

**Explicit implementations are checked like their interface members**: Scope the scan to the explicit-visibility
fixtures with their compiled XML documentation. Expected: at `Public`, 11 items are checked (the host, its public
nested interface and its two members, the implementer and its two explicit members of the public interface, the
`<inheritdoc/>`-documented `IGenericContract<string>.Run` with its type, and `IMixedAccessContract.Run` with its
type) and none is reported; at `PublicAndProtected` the undocumented explicit implementation of the protected
interface is reported as `Method: ApiMark.DotNet.Fixtures.ExplicitVisibilityHost.Implementer.IProtectedHook.Hook()`.
Tested by `DocumentationCoverageChecker_Check_ExplicitImplementationsAtPublicTier_CheckedWhenInterfaceVisible` and
`DocumentationCoverageChecker_Check_UndocumentedExplicitImplementationAtPublicAndProtected_Reported`.

**Extension block members are checked under the compiler's name**: Arrange the `ExtensionBlockShapes` fixture and
its real XML documentation at the `Public` tier. Expected: 26 items are checked (the type, two classic methods, and
23 public extension members; no block and no implementation method) and only
`ApiMark.DotNet.Fixtures.ExtensionBlocks.ExtensionBlockShapes.extension(ExtensionReceiver).Undocumented()` is
reported, as a method. With documentation for the type only, at the `All` tier, 27 items are checked, the internal
member, the nullable-receiver property (`extension(string?).IsBlank`, a property), and both same-named properties
of different blocks (`extension(string?).Size` and `extension(ref int).Size`) are reported, and no reported
name contains an accessor or grouping type name. Tested by
`DocumentationCoverageChecker_Check_ExtensionBlockMembers_ReportsUndocumentedMemberByCompilerName` and
`DocumentationCoverageChecker_Check_ExtensionBlockMembersAtAllTier_ChecksInternalMembersAndProperties`.

**Undocumented static constructor at the All tier**: Arrange `DocUndocumentedStatic`, whose only undocumented member is
its static constructor, scoped with exclude patterns. Expected: one item, the method
`ApiMark.DotNet.Fixtures.DocElements.DocUndocumentedStatic.static DocUndocumentedStatic()`. Tested by
`DocumentationCoverageChecker_Check_UndocumentedStaticConstructorAtAllTier_IsReported`.

**Static constructors below the All tier or synthesized**: Arrange `DocUndocumentedStatic` and `DocImplicitStatic`.
Expected: nothing at `PublicAndProtected`, and no `DocImplicitStatic` item at `All`. Tested by
`DocumentationCoverageChecker_Check_StaticConstructorBelowAllTierOrSynthesized_IsNotChecked`.
