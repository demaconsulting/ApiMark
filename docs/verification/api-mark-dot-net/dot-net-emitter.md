<!-- cspell:ignore notnull -->

## DotNetEmitter

### Verification Approach

`DotNetEmitter` is unit-tested in `test/ApiMark.DotNet.Tests/` by parsing a
real fixture assembly and then calling `Emit` with an
`InMemoryMarkdownWriterFactory`. Tests verify format dispatch (gradual-disclosure
vs. single-file), null-factory rejection, and namespace path computation. No
internal production components are mocked beyond the in-memory factory. The C# 14
extension-block support (`DotNetExtensionBlocks` and the extension helpers) is tested in
`DotNetEmitterExtensionBlockTests` against the `ExtensionBlockShapes` fixture, which is compiled
with C# 14 for the .NET targets only; its documentation-ID tests compare with the compiler's own
XML documentation file, and its exact-output tests also cover both sub-emitters. The signature attributes
(`DotNetSignatureAttributes`) are tested in `DotNetEmitterSignatureAttributeTests` against the
`AttributeShapes` fixture (C# 14, .NET targets only), by exact signatures of both sub-emitters and by direct
calls of the signature builders.

### Test Environment

Tests require the compiled fixture assembly, its XML documentation file, and
the `InMemoryMarkdownWriterFactory` from `ApiMark.Core.TestHelpers`. No external
service or network dependency is needed.

### Acceptance Criteria

- All `DotNetEmitter` tests pass with zero failures.
- Passing a null factory to `Emit` throws `ArgumentNullException` before any I/O.
- Passing a null config to `Emit` throws `ArgumentNullException` before any I/O.
- Passing a null context to `Emit` throws `ArgumentNullException` before any I/O.
- `OutputFormat.GradualDisclosure` produces more than one Markdown writer.
- `OutputFormat.SingleFile` produces exactly one writer keyed `api`.
- `GetNamespaceFolderPath` returns the full dotted name for a root namespace and
  a slash-separated path for a child namespace.
- `GetNamespaceFolderPath` returns the full dotted name when no root namespace matches.
- `BuildTypeSignature` includes the `abstract` modifier for abstract non-sealed classes.
- `BuildTypeSignature` includes the `sealed` modifier for sealed non-abstract classes.
- `BuildTypeSignature` includes the `static` modifier for static classes (abstract and sealed in IL).
- `IsNamespaceDocCarrier` returns `true` for a class named `NamespaceDoc` that is internal and static.
- `IsNamespaceDocCarrier` returns `false` for a regular public class.
- `BuildPropertyAccessors` does not prefix accessors that share the property's declared
  accessibility (e.g., a protected property with protected get and set renders as
  `protected { get; set; }` without redundant prefixes).
- `BuildPropertyAccessors` emits `init;` for init-only (C# 9+) property setters.
- `ToXmlDocTypeName` converts Cecil generic type names (e.g. ``List`1``) to XML doc member-ID format (e.g. `List{T}`) so
  XML doc lookups use the correct key format.
- `ToXmlDocTypeName` converts Cecil byref type names (trailing `&`, used for `ref`/`out`/`in` parameters) to XML doc
  member-ID format (trailing `@`) so XML doc lookups use the correct key format.
- `IsImplicitDefaultConstructor` returns `true` for a compiler-synthesized implicit default
  constructor (with or without field/property initializers, including the public one of a
  record, the protected one of an abstract class, and the one of a generic class), whatever
  expressions the initializers use (`switch` expressions, lambdas, `?:`, `??`, collection
  expressions, an object initializer that sets a field of another instance of the type,
  initializers split across the files of a partial class, initializers under `#line hidden` next
  to a visible one, and a class wholly under `#line hidden`), and also when an initializer writes
  through the field's address (`ldflda` then `initobj`). It returns `false` for
  an explicit parameterless constructor (empty, expression-bodied, with a `switch` expression body,
  with `: base()` or `: this(...)`, in another file of a partial class, wholly under `#line hidden`
  in a type with visible initializers, or with only its signature under `#line hidden` and a body
  that assigns a field, with or without initializers), for a constructor wholly under `#line hidden`
  that chains with `: this(...)`, for a parameterless primary constructor, for a struct's
  parameterless constructor, for a constructor whose sequence points are all hidden, and for a
  constructor that takes a parameter.
- An undocumented compiler-generated parameterless constructor is described as "Initializes a
  new instance of the `Type` class with default values." (`record` for a record) in gradual and
  single-file output when debug symbols are loaded, also when the type's initializers use `switch`
  expressions; an undocumented hand-written parameterless constructor, and any constructor when
  symbols are absent, keeps the no-description placeholder.
- `IsImplicitDefaultConstructor` does not throw when a constructor stores a field whose
  declaring type is unresolvable (e.g. an external assembly not supplied via
  `ReferencePaths`), and classifies such a constructor as not implicit.
- `IsImplicitDefaultConstructor` returns `false` for a bodyless constructor (e.g. one whose
  implementation attributes mark it `InternalCall`, simulating a
  metadata-only/reference-assembly stub or an `extern`/P/Invoke-declared constructor), regardless of its sequence-point
  data.
- `BuildFieldSignature` appends `" = " + FormatConstantValue(field.Constant)` to the signature
  for a field with `HasConstant == true`, including enum members rendered via their underlying
  numeric constant.
- `BuildMethodSignature` renders parameter default values (including `[DateTimeConstant]`,
  `[DefaultParameterValue]`, decimals, enums as `Type.Member` or `(Type)n`, nullable enums, and
  `default`), and operator signatures render them the same way; display and file names never do.
- Every C# operator metadata name maps to its C# syntax: checked operators carry the `checked`
  keyword (`operator checked +`, `explicit operator checked byte`), `op_UnsignedRightShift` reads
  `>>>`, and the C# 14 compound-assignment and instance increment and decrement operators read
  `+=`, `checked ++`, and so on with instance signatures (no `static`); names with no C# syntax are
  returned unchanged. A checked explicit conversion's member ID carries its `~TargetType` suffix.
- NaN and infinite `double`/`float` constants render as named members, and a malformed
  `[DecimalConstant]` never throws.
- `BuildTypeSignature` renders `record`, `record struct`, `readonly`/`ref` struct modifiers, and
  suppresses only the implicit record `IEquatable<Self>`.
- Generic methods render type parameters, `class`/`struct`/`unmanaged`/type/`new()` constraints, and
  `notnull`; unconstrained parameters render no clause.
- Nullable annotations render per type position (generic arguments, arrays, parameters, returns,
  properties, fields, events) honoring the inherited `NullableContext` and leaving oblivious
  code unannotated.
- The empty (global) namespace renders with the `global-namespace` folder, the
  `(global namespace)` display name, and as a sibling root that hides no other root.
- By-reference parameters render `out`, `ref`, `in`, or `ref readonly`, and by-reference returns
  render `ref` or `ref readonly`, including on virtual and interface members whose types carry a
  `modreq(InAttribute)` custom modifier; no custom-modifier text appears in signatures or display
  names.
- `BuildMethodId` drops custom modifiers so the ID of a virtual method with an `in` parameter equals
  the compiler's XML documentation member ID (`T@`).
- `BuildMemberId` writes a constructed nested generic parameter or conversion target with each type's
  own arguments (``Outer{`0}.Slot{`1}``), so every member of a generic type nested in a generic type has
  the compiler's XML documentation member ID, including an array or by-reference parameter of such a type
  (``Outer{`0}.Slot{`1}[]``, ``Outer{`0}.Slot{`1}@``); metadata whose arity markers do not account for the
  arguments keeps the flattened form.
- `BuildMemberId` names a static constructor `#cctor` (`M:Ns.T.#cctor`), the compiler's XML documentation
  member ID, so its authored summary is found.
- `IsCompilerGenerated(TypeDefinition)` returns `true` for a type carrying `CompilerGeneratedAttribute`,
  for the Test SDK's global-namespace `AutoGeneratedProgram` entry point, and for an entry-point type
  carrying `GeneratedCodeAttribute`; it returns `false` for a developer's own `Program` entry point
  and for an `AutoGeneratedProgram` type that is not the module entry point.
- A static constructor written in source is a candidate member named and declared `static Type()`; a synthesized one
  is not a candidate.
- `IsRecordPrimaryConstructor` recognizes a primary constructor, including a derived positional record's, by the
  compiler-generated `Deconstruct` the record itself declares with matching `out` parameters, and rejects the
  hand-written constructor of a non-positional record derived from a positional one.

### Test Scenarios

**Null factory throws ArgumentNullException**: Verifies that calling
`DotNetEmitter.Emit` with a null factory throws `ArgumentNullException` before
any I/O is attempted. This scenario is tested by
`DotNetEmitter_Emit_NullFactory_ThrowsArgumentNullException`.

**Null config throws ArgumentNullException**: Verifies that calling
`DotNetEmitter.Emit` with a null config throws `ArgumentNullException` before
any I/O is attempted. This scenario is tested by
`DotNetEmitter_Emit_NullConfig_ThrowsArgumentNullException`.

**Null context throws ArgumentNullException**: Verifies that calling
`DotNetEmitter.Emit` with a null context throws `ArgumentNullException` before
any I/O is attempted. This scenario is tested by
`DotNetEmitter_Emit_NullContext_ThrowsArgumentNullException`.

**ToXmlDocTypeName converts Cecil-encoded type names to XML doc IDs**: Verifies
that `DotNetEmitter.ToXmlDocTypeName` converts Cecil-encoded generic
instantiations (using angle brackets) to the XML doc ID encoding (using curly
braces), normalizes nested-type separators from `/` to `.`, and converts
byref parameter types (trailing `&`, used for `ref`/`out`/`in` parameters) to
the XML doc ID trailing `@` encoding. This scenario is tested by
`DotNetEmitter_ToXmlDocTypeName_ConvertsCecilEncodingToXmlDocId`.

**By-reference keywords render without custom modifiers**: Verifies that `BuildMethodSignature`
renders the `out`, `ref`, and `in` keywords for the non-virtual `ByRefParameterClass` members and a
`ref` return before the return type, and that the virtual and interface members of the
`InParameterShapes` fixture — whose `in`/`ref readonly` types the compiler wraps in
`modreq(InAttribute)` — render `in InParameterEvent e`, `ref readonly InParameterEvent e`, and a
`ref readonly InParameterEvent` return, with the display name `Handle(in InParameterEvent)`. This
scenario is tested by `DotNetEmitter_BuildMethodSignature_OutParameter_RendersOutKeywordAndPlainTypeName`,
`DotNetEmitter_BuildMethodSignature_RefParameter_RendersRefKeywordAndPlainTypeName`,
`DotNetEmitter_BuildMethodSignature_InParameter_RendersInKeywordAndPlainTypeName`,
`DotNetEmitter_BuildMethodSignature_RefReturningMethod_RendersRefKeywordBeforeReturnType`,
`DotNetEmitter_BuildMethodSignature_VirtualInParameter_RendersInKeywordWithoutModifier`,
`DotNetEmitter_BuildMethodSignature_VirtualRefReadonlyParameter_RendersRefReadonlyKeyword`,
`DotNetEmitter_BuildMethodSignature_VirtualRefReadonlyReturn_RendersRefReadonlyKeyword`, and
`DotNetEmitter_BuildMethodDisplayName_InterfaceInParameter_RendersInKeywordWithoutModifier`.

**By-reference properties keep their keyword**: Verifies that `BuildMemberSignature` renders the `RefReturnShapes`
properties as `public ref int Value { get; }` and `public ref readonly int ReadOnlyValue { get; }`, and the method
as `public ref readonly int GetReadOnlyRef()`. Tested by
`DotNetEmitter_BuildMemberSignature_RefReturningMembers_KeepRefKeyword`.

**Ref fields keep their keyword**: Verifies that `BuildMemberSignature` renders the `RefFieldShapes` fields as
`public ref int Value`, `public ref readonly int ReadOnlyValue`, `public readonly ref int FixedValue`, and
`public readonly ref readonly int FixedReadOnlyValue`. Tested by
`DotNetEmitter_BuildMemberSignature_RefFields_KeepRefKeyword`.

**Scoped parameters keep their keyword**: Arrange the `ScopedParameterShapes` fixture (built for .NET 7 or later).
Expected: the signatures read `TakeScopedRef(scoped ref int value)`, `TakeScopedSpan(scoped Span<int> values)`, and
`TakeScopedIn(scoped in int value)`, and the overload headings `TakeScopedRef(scoped ref int)` and so on, while the
unscoped `TakeRef(ref int value)` has none; the documentation IDs (`TakeScopedRef(System.Int32@)`,
`TakeScopedSpan(System.Span{System.Int32})`) do not change. The implicitly scoped `params` spans (built for .NET 9 or
later) show no `scoped`: the signatures read `TakeParamsSpan(params ReadOnlySpan<int> values)` and
`TakeParamsMutableSpan(params Span<int> values)`, the headings `TakeParamsSpan(params ReadOnlySpan<int>)` and
`TakeParamsMutableSpan(params Span<int>)`, and the IDs are `TakeParamsSpan(System.ReadOnlySpan{System.Int32})` and
`TakeParamsMutableSpan(System.Span{System.Int32})`. Tested by
`DotNetEmitter_BuildMethodSignature_ScopedParameters_RenderScopedKeyword`.

**Member IDs of in parameters match the compiler's XML doc IDs**: Verifies that `BuildMethodId`
for the virtual `InParameterDevice.BeginContent(in InParameterEvent)` returns
`M:ApiMark.DotNet.Fixtures.InParameterDevice.BeginContent(ApiMark.DotNet.Fixtures.InParameterEvent@)`,
the ID the compiler writes to the fixture's XML documentation. This scenario is tested by
`DotNetEmitter_BuildMethodId_VirtualInParameter_MatchesCompilerXmlDocId`.

**Member IDs of nested generic members match the compiler's XML doc IDs**: Verifies that `BuildMemberId` for every
member of the fixture `CrefNestedHost<TOuter>.Slot<TInner>` (`Put`, `Map<TResult>`, both conversion operators,
`CopyFrom` of the closed `CrefNestedHost<int>.Slot<string>`, `Attach` of the non-generic nested `Tag`, and the indexer)
and of `Slot<TInner>.Cell<TLeaf>` (`Fill<TExtra>` and its conversion) is one of the member IDs read from the fixture's
compiler-written XML documentation file, including
``M:ApiMark.DotNet.Fixtures.CrefNestedHost`1.Slot`1.op_Implicit(ApiMark.DotNet.Fixtures.CrefNestedHost{`0}.Slot{`1})~`1``;
that `ToXmlDocTypeName` of constructed references to another assembly's nested types yields
``Ext.Outer{System.Int32}.Inner{System.String}`` and ``Ext.Outer{System.Int32}.Plain``; and that an instantiation
whose names carry no arity markers keeps the flattened ``Ext.Odd{System.Int32}``. This scenario is tested by
`DotNetEmitter_BuildMemberId_NestedGenericMembers_MatchCompilerXmlDocIds`,
`DotNetEmitter_ToXmlDocTypeName_ExternalNestedGenericInstance_AttachesArgumentsPerSegment`, and
`DotNetEmitter_ToXmlDocTypeName_GenericInstanceWithoutArityMarkers_KeepsFlattenedArguments`.

**Member IDs of arrays and references of nested generics match the compiler's XML doc IDs**: Verifies that
`BuildMemberId` for the fixture `CrefNestedHost<TOuter>.Slot<TInner>.Rack` methods `Store(Slot<TInner>[])` and
`Swap(ref Slot<TInner>)` writes
``M:ApiMark.DotNet.Fixtures.CrefNestedHost`1.Slot`1.Rack.Store(ApiMark.DotNet.Fixtures.CrefNestedHost{`0}.Slot{`1}[])``
and
``M:ApiMark.DotNet.Fixtures.CrefNestedHost`1.Slot`1.Rack.Swap(ApiMark.DotNet.Fixtures.CrefNestedHost{`0}.Slot{`1}@)``,
each one of the member IDs read from the fixture's compiler-written XML documentation file, so the array and
by-reference suffixes follow the per-segment arguments. This scenario is tested by
`DotNetEmitter_BuildMemberId_NestedGenericArrayAndByRefParameters_MatchCompilerXmlDocIds`.

**Member ID of a static constructor matches the compiler's XML doc ID**: Verifies that `BuildMemberId` for the
documented static constructor of the fixture `StaticFixtureClass` writes
`M:ApiMark.DotNet.Fixtures.StaticFixtureClass.#cctor`, one of the member IDs read from the fixture's
compiler-written XML documentation file, and that the constructor's authored summary is found under it. This
scenario is tested by `DotNetEmitter_BuildMemberId_StaticConstructor_MatchesCompilerXmlDocId`.

**Hiding in and ref readonly methods are matched without custom modifiers**: Verifies that the
non-virtual `InParameterHidingDevice.BeginContent(in InParameterEvent)` and
`Observe(ref readonly InParameterEvent)` — whose parameters lack the `modreq(InAttribute)` carried by
the virtual base methods they hide — render the `new` modifier, and that `CollectInheritedMembers`
does not list the hidden base methods while still listing the unhidden `GetCurrent`. This scenario is
tested by `DotNetEmitter_BuildMethodSignature_HidingInAndRefReadonlyMethods_RendersNewModifier` and
`DotNetEmitter_CollectInheritedMembers_HiddenInParameterMethods_AreNotListed`.

**Generated types are recognized; user entry points are not**: Verifies
`IsCompilerGenerated(TypeDefinition)` against the `CompilerGeneratedMarkedClass` fixture and against
small executable modules synthesized in memory with Mono.Cecil (a test-SDK entry point cannot be
produced by the fixture libraries): the global-namespace `AutoGeneratedProgram` entry point and an
entry-point type marked `GeneratedCode` are generated, while an ordinary `Program` entry point and an
`AutoGeneratedProgram` that is not the entry point are not. This scenario is tested by
`DotNetEmitter_IsCompilerGenerated_TypeWithCompilerGeneratedAttribute_ReturnsTrue`,
`DotNetEmitter_IsCompilerGenerated_TestSdkAutoGeneratedProgramEntryPoint_ReturnsTrue`,
`DotNetEmitter_IsCompilerGenerated_GeneratedCodeEntryPoint_ReturnsTrue`,
`DotNetEmitter_IsCompilerGenerated_UserProgramEntryPoint_ReturnsFalse`, and
`DotNetEmitter_IsCompilerGenerated_AutoGeneratedProgramWithoutEntryPoint_ReturnsFalse`.

**GradualDisclosure format produces multiple files**: Verifies that when
`OutputFormat.GradualDisclosure` is configured the emitter produces more than one
Markdown writer. This scenario is tested by
`DotNetEmitter_Emit_GradualDisclosureFormat_ProducesMultipleFiles`.

**SingleFile format produces exactly one api file**: Verifies that when
`OutputFormat.SingleFile` is configured the emitter produces exactly one writer
keyed `api`. This scenario is tested by
`DotNetEmitter_Emit_SingleFileFormat_ProducesSingleApiFile`.

**GetNamespaceFolderPath returns the dotted name for a root namespace**: Verifies
that a namespace that is itself a configured root namespace returns its full dotted
name as the folder path. This scenario is tested by
`DotNetEmitter_GetNamespaceFolderPath_RootNamespace_ReturnsDottedName`.

**GetNamespaceFolderPath returns a slash-separated path for a child namespace**:
Verifies that a namespace that is a child of a configured root returns a
slash-separated path. This scenario is tested by
`DotNetEmitter_GetNamespaceFolderPath_ChildNamespace_ReturnsSlashSeparated`.

**GetNamespaceFolderPath returns the full name for an unknown namespace**: Verifies
that a namespace that matches no configured root returns its full dotted name as a
safe fallback. This scenario is tested by
`DotNetEmitter_GetNamespaceFolderPath_UnknownNamespace_ReturnsFullName`.

**Global namespace helpers**: Verifies that `GetNamespaceFolderPath("")` returns
`global-namespace` for any root list, that `GetImmediateChildNamespaces("")` is empty,
that `GetNamespaceDisplayName("")` returns `(global namespace)`, and that
`ComputeRootNamespaces` keeps the empty namespace as a root without hiding others.
Tested by `DotNetEmitter_GetNamespaceFolderPath_GlobalNamespace_ReturnsGlobalNamespaceFolder`,
`DotNetEmitter_GetImmediateChildNamespaces_GlobalNamespace_IsSiblingRoot`,
`DotNetEmitter_GetNamespaceDisplayName_GlobalNamespace_ReturnsPlaceholder` and
`DotNetGenerator_ComputeRootNamespaces_GlobalNamespace_IsRootAndDoesNotHideOthers`.

**TypeNameSimplifier and TypeLinkResolver with the global namespace**: Verifies that an
empty context namespace strips nothing and that a global type links to
`global-namespace/{Type}.md`. Tested by
`TypeNameSimplifier_Simplify_GlobalContextNamespace_DoesNotStripOrThrow` and
`TypeLinkResolver_Linkify_GlobalNamespaceType_LinksToGlobalNamespacePage`.

**Abstract class type signature contains abstract modifier**: Verifies that
`DotNetEmitter.BuildTypeSignature` includes the `abstract` keyword for a class that
is abstract but not sealed, so that readers can see the correct modifier at a glance.
This scenario is tested by
`DotNetEmitter_BuildTypeSignature_AbstractClass_ContainsAbstractModifier`.

**Sealed class type signature contains sealed modifier**: Verifies that
`DotNetEmitter.BuildTypeSignature` includes the `sealed` keyword for a class that is
sealed but not abstract, so the modifier is visible in generated documentation. This
scenario is tested by
`DotNetEmitter_BuildTypeSignature_SealedClass_ContainsSealedModifier`.

**Static class type signature contains static modifier**: Verifies that
`DotNetEmitter.BuildTypeSignature` includes the `static` keyword for a static class
(which compiles to abstract+sealed in IL), so the static nature of the class is
accurately reflected in generated documentation. This scenario is tested by
`DotNetEmitter_BuildTypeSignature_StaticClass_ContainsStaticModifier`.

**IsNamespaceDocCarrier returns true for NamespaceDoc class**: Verifies that
`DotNetEmitter.IsNamespaceDocCarrier` correctly identifies an `internal static class
NamespaceDoc` as a carrier type so it can be excluded from type listings and its
summary can be promoted to the namespace description. This scenario is tested by
`DotNetEmitter_IsNamespaceDocCarrier_NamespaceDocClass_ReturnsTrue`.

**IsNamespaceDocCarrier returns false for a regular class**: Verifies that
`DotNetEmitter.IsNamespaceDocCarrier` does not falsely classify a regular public
class as a carrier type. This scenario is tested by
`DotNetEmitter_IsNamespaceDocCarrier_RegularClass_ReturnsFalse`.

**Init-only property accessor renders as `init;`**: Verifies that `BuildPropertyAccessors` emits
`init;` rather than `set;` for properties declared with the C# 9 `init` accessor keyword, so
generated signatures correctly distinguish init-only properties (used by records and immutable types)
from regular settable properties. This scenario is tested by
`DotNetEmitter_BuildPropertyAccessors_InitOnlySetter_EmitsInit`.

**Shared-accessibility property accessors are not prefixed**: Verifies that `BuildPropertyAccessors`
returns `"get; set;"` (without a prefix) for a protected property whose get and set accessors are
both protected, confirming that redundant accessor prefixes are suppressed when they match the
property's declared accessibility. This scenario is tested by
`DotNetEmitter_BuildPropertyAccessors_ProtectedProperty_DoesNotPrefixAccessors`.

**GetVisibleMembers excludes a record's EqualityContract property**: Verifies that
`DotNetEmitter.GetVisibleMembers` excludes a record's compiler-synthesized `EqualityContract`
property for a sealed record (private, visible only at `ApiVisibility.All`), a non-sealed
record (protected virtual, visible at `ApiVisibility.PublicAndProtected`), and a derived record
(protected override), while still including each record's genuine, user-declared positional
property, and still including a hand-written, non-compiler-generated property that happens to
share the `EqualityContract` name. This scenario is tested by
`DotNetEmitter_GetVisibleMembers_AllVisibility_ExcludesRecordEqualityContract`.

**GetVisibleMembers excludes a field-like event's backing field**: Verifies that
`DotNetEmitter.GetVisibleMembers` excludes a field-like event's compiler-generated backing
field — which shares the event's exact name (no angle brackets) and is only distinguishable via
`CompilerGeneratedAttribute` — while still including the event itself. This scenario is tested
by `DotNetEmitter_GetVisibleMembers_AllVisibility_ExcludesFieldLikeEventBackingField`.

**IsImplicitDefaultConstructor distinguishes implicit from explicit constructors**: Verifies that
`DotNetEmitter.IsImplicitDefaultConstructor` returns `true` for a compiler-synthesized implicit
default constructor — both with no field/property initializers and with multiple initializers,
whose sequence points would otherwise be mistaken for the constructor's own body, the public
constructor of a record without a constructor, the protected constructor of an abstract class,
and the constructor of a generic class — and returns
`false` for an explicit constructor that takes a parameter, an explicit empty parameterless
constructor, an explicit expression-bodied parameterless constructor whose entire body is a
single field assignment, an explicit expression-bodied parameterless constructor whose
single source statement stores more than one field under one sequence point (a
tuple-deconstruction assignment), and an explicit constructor that stores a `protected` field
inherited from a resolvable external base class. This scenario is tested by
`DotNetEmitter_IsImplicitDefaultConstructor_DistinguishesImplicitFromExplicit`.

**IsImplicitDefaultConstructor does not throw for an unresolvable external field**: Verifies
that `DotNetEmitter.IsImplicitDefaultConstructor` does not propagate a
`Mono.Cecil.AssemblyResolutionException` when a constructor's field store targets a field
whose declaring type cannot be resolved (simulated by splicing a synthetic `stfld` instruction,
referencing a fabricated nonexistent assembly, into a real constructor's IL body), and instead
treats the store as not qualifying and classifies the constructor as not implicit. This
scenario is tested by
`DotNetEmitter_IsImplicitDefaultConstructor_UnresolvableExternalFieldDoesNotThrow`.

**IsImplicitDefaultConstructor returns false for a bodyless constructor**: Verifies that
`DotNetEmitter.IsImplicitDefaultConstructor` returns `false` for a constructor whose
implementation attributes are flipped to `InternalCall` (so `MethodDefinition.HasBody` is
`false` and it reports zero sequence points), reproducing a metadata-only/reference-assembly
stub or an `extern`/P/Invoke-declared constructor — scenarios that cannot be the
compiler-synthesized implicit default constructor, since that constructor always has an IL
body. This scenario is tested by
`DotNetEmitter_IsImplicitDefaultConstructor_BodylessConstructor_ReturnsFalse`.

**IsImplicitDefaultConstructor recognizes implicit constructors whatever the initializers use**:
Verifies that `DotNetEmitter.IsImplicitDefaultConstructor` returns `true` for the
compiler-synthesized constructor of `ImplicitDefaultConstructorSwitchClass` (`switch` expression
field and multi-line `switch` property with a `when` guard and a throw arm),
`ImplicitDefaultConstructorExpressionsClass` (one initializer per form: lambda, `?:`, `??`,
`?? throw`, collection expressions with a spread, object and collection initializers, string
interpolation, an `is` pattern, a lambda capturing a pattern variable, a query, an anonymous type,
and a multi-declarator with a nested `switch`), `ImplicitDefaultConstructorPartialClass`
(initializers in two files), the record `ImplicitDefaultConstructorSwitchRecord`, the abstract
generic `ImplicitDefaultConstructorSwitchBase<T>`, `ImplicitDefaultConstructorHiddenInitializersClass`
(a visible `switch` initializer between two initializers under `#line hidden`, whose stores share
its range), `ImplicitDefaultConstructorHiddenClass` (a class wholly under `#line hidden` with a
`switch` initializer, so the constructor stores a field but has no sequence points), and
`ImplicitDefaultConstructorSelfInitializerClass` (an initializer whose object initializer sets a
field of another instance of the same type). The extra sequence points of each initializer lie
inside its span and must not be mistaken for a constructor body. This scenario is tested by
`DotNetEmitter_IsImplicitDefaultConstructor_InitializerExpressions_ReturnsTrue`.

**IsImplicitDefaultConstructor rejects hand-written constructors among complex initializers**:
Verifies that `DotNetEmitter.IsImplicitDefaultConstructor` returns `false` for the parameterless
constructor of `ExplicitConstructorWithSwitchInitializersClass` (empty body among `switch`, lambda,
and `?:` initializers), `ExplicitSwitchBodiedConstructorClass` (`switch` expression body),
`ExplicitBaseCallConstructorClass` (`: base()`), `ExplicitThisCallConstructorClass` (`: this(1)`),
`ExplicitPartialConstructorClass` (constructor in the other file of a partial class),
`ExplicitHiddenLineConstructorClass` (constructor under `#line hidden` after a `switch`
initializer), `ExplicitHiddenSignatureConstructorClass` and
`ExplicitHiddenSignatureNoInitializersClass` (only the signature under `#line hidden`, then a
visible `=> Value = 1;` body that stores after the base call, with and without a `switch`
initializer), `ExplicitHiddenThisCallConstructorClass` (`: this(1)` wholly under `#line hidden`
in a type without initializers, which never calls the base constructor),
`ParameterlessPrimaryConstructorClass` (`class Type()`), and
`ExpressionBodiedConstructorStruct` (a struct's `=> Value = 2;`, whose only sequence point covers
one field store). This scenario is tested by
`DotNetEmitter_IsImplicitDefaultConstructor_HandWrittenConstructors_ReturnsFalse`.

**IsImplicitDefaultConstructor counts a store through the field address**: Verifies that
`DotNetEmitter.IsImplicitDefaultConstructor` returns `true` for `ImplicitDefaultConstructorClass`'s
constructor after its `Port` initializer is rewritten in place to `ldflda` then `initobj`, the shape
a Debug build emits for `= default` on a generic or struct-typed field. This scenario is tested by
`DotNetEmitter_IsImplicitDefaultConstructor_InitializerStoringThroughFieldAddress_ReturnsTrue`.

**IsImplicitDefaultConstructor rejects a constructor with only hidden sequence points**: Verifies
that `DotNetEmitter.IsImplicitDefaultConstructor` returns `false` for `ExplicitEmptyConstructorClass`'s
constructor after every sequence point is marked hidden, because only a constructor with no
sequence points at all can be the implicit one when none is visible. This scenario is tested by
`DotNetEmitter_IsImplicitDefaultConstructor_OnlyHiddenSequencePoints_ReturnsFalse`.

**BuildFieldSignature appends a quoted string constant value**: Verifies that a `const
string` field's signature line appends `= "value"` with the value double-quoted. This
scenario is tested by `DotNetEmitter_BuildFieldSignature_ConstStringField_AppendsQuotedValue`.

**BuildFieldSignature appends a numeric constant value**: Verifies that a `const int`
field's signature line appends `= <number>` as plain numeric text. This scenario is tested
by `DotNetEmitter_BuildFieldSignature_ConstIntField_AppendsNumericValue`.

**BuildFieldSignature appends a lowercase boolean constant value**: Verifies that a `const
bool` field's signature line appends `= true` or `= false` in lowercase. This scenario is
tested by `DotNetEmitter_BuildFieldSignature_ConstBoolField_AppendsLowercaseBooleanValue`.

**BuildFieldSignature escapes a NUL char constant value**: Verifies that a `const char`
field initialized to `'\0'` has its signature line append the escaped `'\0'` display form
rather than an unprintable raw character. This scenario is tested by
`DotNetEmitter_BuildFieldSignature_ConstCharField_EscapesNulCharacter`.

**FormatConstantValue escapes all remaining control characters in a string constant**:
Verifies that a string constant containing bell, backspace, form-feed, and vertical-tab
control characters has each one rendered as its named C# short escape (`\a`, `\b`, `\f`,
`\v`) rather than as a raw control byte. This scenario is tested by
`DotNetEmitter_FormatConstantValue_StringWithControlCharacters_EscapesAllOfThem`.

**FormatConstantValue falls back to a Unicode escape for an unnamed control character**:
Verifies that a control character with no named C# short escape (e.g. `DEL`, `0x7f`) is
rendered as a `\uXXXX` escape rather than as a raw control byte. This scenario is tested by
`DotNetEmitter_FormatConstantValue_UnnamedControlCharacter_FallsBackToUnicodeEscape`.

**FormatConstantValue falls back to a Unicode escape for a C1 control character**: Verifies
that a Unicode C1 control character (`U+0080`-`U+009F`, e.g. NEL `U+0085`), not just the
ASCII C0/DEL controls, is rendered as a `\uXXXX` escape rather than as a raw control byte.
This scenario is tested by
`DotNetEmitter_FormatConstantValue_C1ControlCharacter_FallsBackToUnicodeEscape`.

**FormatConstantValue escapes line separators and lone surrogates**: Arrange a string with `U+2028`,
`U+2029`, a lone high and a lone low surrogate, and a valid surrogate pair, and the chars `U+D800` and
`U+2028`. Act by calling `FormatConstantValue`. Expected: `\u2028`, `\u2029`, `\ud800`, and `\udc00`
escapes, the surrogate pair kept as it is, and `'\ud800'` and `'\u2028'`. Tested by
`DotNetEmitter_FormatConstantValue_LineSeparatorAndLoneSurrogate_Escaped`.

**FormatConstantValue writes typed literals**: Arrange `float`, `decimal`, `long`, `uint`, `ulong`,
`long?`, by-reference `long`, `int`, and `double` declared types and a value without one. Act by calling
`FormatConstantValue`. Expected: `1.5f`, `1.25m`, `5L`, `7u`, `9UL`, `3L`, `5L`, `4`, `2.5`, `5`, and
`float.NaN`. Tested by `DotNetEmitter_FormatConstantValue_TypedLiterals_AppendSuffix`.

**Enum member values carry no suffix**: Arrange the `Second` member of the `long`-based `FlagOptions`
enum. Act by calling `FormatConstantValue` with the member's declared type. Expected: `2`. Tested by
`DotNetEmitter_FormatConstantValue_EnumTypedValue_NoSuffix`.

**const decimal fields render as constants**: Arrange `LiteralShapes.Rate` (`const decimal`) and
`LiteralShapes.NotConstant` (`static readonly decimal`). Act by calling `BuildFieldSignature` and
`TryGetDecimalConstant`. Expected: the metadata shape (`static readonly` with a `DecimalConstantAttribute`
only on `Rate`), `public const decimal Rate = 1.25m`, and `public static readonly decimal NotConstant`.
Tested by `DotNetEmitter_BuildFieldSignature_ConstDecimal_RendersConstWithSuffix`.

**BuildFieldSignature appends an enum member's underlying numeric value**: Verifies that an
enum member field with an explicit numeric value has its signature line append that value
via the same `FormatConstantValue` path used for plain `const` fields, since Mono.Cecil
stores enum member constants using the enum's underlying primitive type. This scenario is
tested by
`DotNetEmitter_BuildFieldSignature_EnumMemberWithExplicitValue_AppendsUnderlyingNumericValue`.

**Default values render in method signatures**: Arrange the `DefaultValueClass` fixture
methods (bool, string, null, struct `default`, enum member, `[Optional]` with no default,
`[DefaultParameterValue]`, decimal, nullable int, char and long). Act by calling
`BuildMethodSignature`. Expected: each signature appends `= value` in C# form (`true`,
`"N0"`, `null`, `default`, `DefaultValueMode.Slow`, `default`, `7`, `1.5`, `null`, `','`/`42`).
Tested by `DotNetEmitter_BuildMethodSignature_DefaultValues_RendersDefaults`.

**Extended default values render**: Arrange the `DefaultValueExtendedClass` fixture methods
(`[DateTimeConstant]`, an enum value with no named member, a nullable enum, double and float
NaN/infinities, a negative decimal). Act by calling `BuildMethodSignature`. Expected:
`new DateTime(ticks)`, `(DefaultValueMode)5`, `DefaultValueMode.Slow`, `double.NaN` /
`double.PositiveInfinity` / `double.NegativeInfinity` (and `float.` forms), and `-0.25`. Tested by
`DotNetEmitter_BuildMethodSignature_ExtendedDefaultValues_RendersDefaults`.

**DefaultParameterValue attribute supplies a default**: Arrange synthetic optional parameters (no
metadata constant) carrying `[DefaultParameterValue]` with a direct and a boxed argument. Act by
calling `FormatParameterDefault`. Expected: `42` and `"x"`. Tested by
`DotNetEmitter_FormatParameterDefault_DefaultParameterValueAttribute_RendersValue`.

**DecimalConstant is converted safely**: Arrange synthetic `[DecimalConstant]` parameters with
unsigned arguments and a sign, signed (negative `int`) arguments, and an out-of-range scale. Act by
calling `FormatParameterDefault`. Expected: `-1.25m`, `4294967295m`, and `default` with no exception.
Tested by
`DotNetEmitter_FormatParameterDefault_DecimalConstantAttribute_HandlesSignedAndOutOfRangeArguments`.

**Operator parameter defaults render**: Arrange the `op_Addition` operator of
`OperatorsStruct` with its second parameter patched to be optional with a null constant. Act by
calling `BuildMethodSignature`. Expected: the parameter renders `right = default`. Tested by
`DotNetEmitter_BuildOperatorSignature_ParameterWithDefault_RendersDefault`.

**Every C# operator name maps to its C# syntax**: Act by calling `GetOperatorSymbol` with the
classic, C# 11 checked and unsigned-shift, and C# 14 compound-assignment, increment, and decrement
operator names, and with `op_Concatenate`, `op_Exponent`, and `op_Custom`. Expected: `checked +`,
`>>>`, `+=`, `>>>=`, `checked ++` and so on for every C# name, and the unchanged name for the
others. Tested by `DotNetEmitter_GetOperatorSymbol_CSharpOperatorName_ReturnsCSharpSymbol` and
`DotNetEmitter_GetOperatorSymbol_NonCSharpOperatorName_ReturnsName`.

**C# 14 instance operators are named and declared as instance members**: Arrange synthetic
public, special-name, instance `void` methods named after each compound-assignment, increment, and
decrement operator (the fixture project cannot compile them), with an `int value` operand where the
operator takes one, and with no inheritance modifier or with the method attributes of `virtual`,
`abstract`, `abstract override`, `override`, and `sealed override`. Act by calling `GetMethodGroupName`,
`BuildMethodDisplayName`, and `BuildMethodSignature`. Expected: `operator +=` and
`operator +=(int)`, `operator checked ++` and `operator checked ++()`, and so on; the signatures
`public void operator checked +=(int value)`, `public void operator ++()`, and
`public virtual void operator +=(int value)` (likewise `abstract`, `abstract override`, `override`,
`sealed override`), never with `static`. Tested by
`DotNetEmitter_GetMethodGroupName_CompoundAssignmentOperator_ReturnsCSharpOperatorName` and
`DotNetEmitter_BuildMethodSignature_CompoundAssignmentOperator_RendersInstanceDeclaration`.

**Checked operator signatures use the checked keyword**: Arrange the operators of
`CheckedOperatorsStruct`. Act by calling `BuildMethodSignature`. Expected: for example
`public static CheckedOperatorsStruct operator checked +(CheckedOperatorsStruct left, CheckedOperatorsStruct right)`,
`public static explicit operator checked byte(CheckedOperatorsStruct value)`, and
`public static CheckedOperatorsStruct operator >>>(CheckedOperatorsStruct value, int count)`,
while the unchecked conversion stays `public static explicit operator byte(CheckedOperatorsStruct value)`.
Tested by `DotNetEmitter_BuildMethodSignature_CheckedOperators_RenderCheckedKeyword`.

**Checked conversion member ID carries its target type**: Arrange the `op_CheckedExplicit` method
of `CheckedOperatorsStruct` and the fixture XML documentation. Act by calling `BuildMemberId`.
Expected: the ID ends in `~System.Byte` and finds the authored summary. Tested by
`DotNetEmitter_BuildMemberId_CheckedExplicitConversion_AppendsReturnType`.

**Display names omit defaults**: Arrange `DefaultValueClass.ToJson`. Act by calling
`BuildMethodDisplayName` and `BuildMethodFileName`. Expected: `ToJson(bool)` and `ToJson`. Tested
by `DotNetEmitter_BuildMethodDisplayName_DefaultValues_DoesNotIncludeDefaults`.

**Non-finite floating-point constants render as named members**: Act by calling
`FormatConstantValue` with NaN and both infinities of `double` and `float`, and an ordinary
value. Expected: `double.NaN` and so on, and `1.5` for the ordinary value. Tested by
`DotNetEmitter_FormatConstantValue_SpecialFloatingPointValues_RendersNamedMembers`.

**Record kinds render**: Arrange sealed, base, derived, generic record classes and record structs.
Act by calling `BuildTypeSignature`. Expected: `record`, `sealed record`, `record struct`,
`readonly record struct`, with the derived base in the base list. Tested by
`DotNetEmitter_BuildTypeSignature_RecordKinds_RenderRecordKeywords`.

**Struct modifiers render**: Arrange readonly, ref, readonly ref, and plain structs. Act by
calling `BuildTypeSignature`. Expected: `readonly struct`, `ref struct`, `readonly ref struct`,
`struct`. Tested by `DotNetEmitter_BuildTypeSignature_StructKinds_RenderStructModifiers`.

**Implicit record IEquatable is suppressed**: Arrange a sealed record, a record with an extra
interface, and a hand-written class implementing `IEquatable<Self>`. Act by calling
`BuildTypeSignature`. Expected: no base list for the first, `: IComparable` for the second, and
`: IEquatable<ExplicitEquatableClass>` kept for the third. Tested by
`DotNetEmitter_BuildTypeSignature_SelfEquatable_SuppressedOnlyForRecords`.

**Generic method type parameters render**: Arrange `Echo<T>` and a non-generic overload `Over`.
Act by calling `BuildMethodSignature`, `BuildMethodDisplayName`, and `BuildMethodFileName`.
Expected: `Echo<T>` appears in the signature and display name, the non-generic overload is
unchanged, and file names are unchanged. Tested by
`DotNetEmitter_BuildMethodSignature_GenericMethods_ShowTypeParameters`.

**Generic method constraints render**: Arrange methods constrained by `class, IDisposable` and
`struct`, `class, new()`, `unmanaged`, and `IComparable<T>`. Act by calling `BuildMethodSignature`.
Expected: the corresponding `where` clauses in C# order. Tested by
`DotNetEmitter_BuildMethodSignature_GenericMethods_ShowConstraints`.

**notnull constraint renders**: Arrange methods constrained by `notnull`, `notnull, new()`, and
an unconstrained one. Act by calling `BuildMethodSignature`. Expected: `where T : notnull`,
`where T : notnull, new()`, and no clause. Tested by
`DotNetEmitter_BuildMethodSignature_NotNullConstraint_RendersNotNull`.

**Per-position nullability renders**: Arrange properties, a field, an event, and methods of the
nullability fixtures (nested generics, arrays, nullable value types, an `out` parameter, a
generic `T?`, an oblivious class, and a class using context 2). Act by calling
`BuildMemberSignature`. Expected: `?` appears exactly at the annotated positions and never in
oblivious code. Tested by
`DotNetEmitter_BuildMemberSignature_NullabilityPositions_RendersAnnotations`.

**NullableContext is resolved**: Arrange a method on a context-2 type and a method on an
oblivious type. Act by calling `ResolveNullableContext`. Expected: `2` and `0`. Tested by
`DotNetEmitter_ResolveNullableContext_ResolvesInheritedContext`.

**Member type nullability cursor**: Arrange a nullable property, a non-null property, and a
nullable field. Act by calling `CreateMemberTypeNullability`. Expected: the first position reads
`2`, `1`, and `2`. Tested by `DotNetEmitter_CreateMemberTypeNullability_ReadsPrimaryTypeAnnotation`.

**Exact signatures for nullable, tuple, and params members**: Arrange the `NullableSignatureMatrix`
and `ParamsClass` fixtures (netstandard2.0 and later, nullable context 2). Act by building each
member signature. Expected: exact strings, for example `public void Reconnect(MatrixPort? newSource,
MatrixPort? newTarget)` and `public int Sum(params int[] values)`, with no `void?`. Tested by
`DotNetEmitter_BuildMemberSignature_NullableMatrixAndParams_RendersExactSignature` and
`DotNetEmitter_BuildDelegateSignature_ParamsDelegate_RendersParamsKeyword`.

**Inheritance modifiers**: Arrange `InheritanceShapes`. Expected: `virtual`, `override`,
`sealed override`, and `abstract` where applicable, and none on interface members and interface
implementations. Tested by `DotNetEmitter_BuildMemberSignature_InheritanceShapes_RendersModifiers`.

**Covariant-return overrides**: Arrange `CovariantDog.Clone`, `CovariantDog.Offspring`, and
`CovariantAnimal.Clone`. Act by calling `IsOverride`, `GetInheritanceModifiers`, and `HidesBaseMember`.
Expected: the covariant override is a new slot yet an override, ` override` and ` sealed override` for the
overrides and ` virtual` for the base, and no `new`. Tested by
`DotNetEmitter_GetInheritanceModifiers_CovariantOverride_ReturnsOverride` and
`DotNetEmitter_HidesBaseMember_CovariantOverride_ReturnsFalse`.

**Overrides in a sealed type**: Arrange `SealedOverrides`, whose `Text` getter is a source `sealed override`
and whose `Describe` is a plain override. Expected: the getter is final and reads ` sealed override`,
`Describe` is not final and reads ` override`. Tested by
`DotNetEmitter_GetInheritanceModifiers_OverrideInSealedType_SealedOnlyWhenFinal`.

**Fixed buffers, volatile fields, finalizers, and readonly members are recognized**: Arrange
`FixedBuffers.Data`, `VolatileFields.Flag`, `FinalizerWidget.Finalize`, and the `Get`/`Set` methods of
`MutableStruct` and `ImmutableStruct`. Expected: `byte` and `16` from `TryGetFixedBuffer`, `IsVolatile`
only for the volatile field, `IsFinalizer` only for the finalizer, and `IsReadOnlyMember` only for the
`readonly` method of the non-readonly struct. Tested by
`DotNetEmitter_MetadataShapes_FixedVolatileFinalizerReadOnly_Recognized`.

**Declaration fidelity signatures**: Arrange the `DeclarationFidelityShapes` fixture emitted at the All
tier. Act by reading every page's signature. Expected: exact declarations for covariant, `abstract
override`, and `sealed override` members (also in a sealed type), `fixed byte Data[16]`, arrays of arrays in
C# rank order, `in`/`out` variance, `[Flags]` and the enum underlying type, `readonly` methods, accessors,
properties, and events, `volatile` fields, suffixed constants and defaults, `const decimal`, escaped line
separators, `dynamic` and `nint`/`nuint` in every position, `~Widget()` finalizers, and `static abstract`/`static
virtual` interface members including operators. Tested by
`DotNetEmitterGradualDisclosure_Emit_DeclarationFidelity_SignaturesMatchDeclarations` and
`DotNetEmitterGradualDisclosure_Emit_StaticAbstractOperators_ShowAbstract`.

**Declaration fidelity rows and headings**: Expected: a fixed buffer row's type `fixed byte`, a finalizer
row `\~FinalizerWidget()` without accessibility and page heading `\~FinalizerWidget()`, and the rows of
jagged-array, `dynamic`, and native integer members as in their signatures. Tested by
`DotNetEmitterGradualDisclosure_Emit_DeclarationFidelity_RowsMatchSignatures` and
`DotNetEmitterGradualDisclosure_Emit_Finalizer_HeadingUsesTildeName`.

**Documentation IDs and pages stay stable**: Arrange the jagged-array, `dynamic`, native integer, and
finalizer members whose display changed. Expected: `BuildMemberId` equals the compiler's XML documentation ID
(present in the XML file), the page keeps the metadata name, and a `cref` to the member on the
`FidelityLinks` page links to that page. Tested by
`DotNetEmitterGradualDisclosure_Emit_ChangedDisplayNames_KeepDocumentationIdsAndPages`.

**Hiding and static events**: Arrange `ShapeHiding` and `StaticEventHolder`. Expected: `new` on members
that hide an accessible base member (`public new void Plain()`, `public new virtual void Resize(...)`),
no `new` on overloads or overrides, and `static` on static events. Tested by
`DotNetEmitter_BuildMemberSignature_HidingAndStaticEvent_RendersNewAndStatic` and
`DotNetEmitter_BuildMethodSignature_HidingVirtualAndOverload_RendersNewOnlyOnHider`.

**Hidden accessors**: Arrange `AccessorShapes`. Expected: private and internal setters are absent at
the public tier, protected setters appear at the protected tier, and everything appears at the all
tier. Tested by `DotNetEmitter_BuildMemberSignature_AccessorShapes_HidesNonVisibleAccessors`.

**Inherited members**: Arrange `InheritedLeaf : InheritedMiddle : InheritedGrandBase`. Act by emitting gradual
disclosure and single file. Expected: an `Inherited Members` section with one group per declaring type, listing
`MiddleMethod` and `Shared` under `InheritedMiddle` and `GrandValue` and `GrandMethod` under `InheritedGrandBase`; no
`Object` members, no overridden duplicates, and no member pages for inherited members. Tested by
`DotNetEmitterGradualDisclosure_Emit_InheritedMembers_ListedPerDeclaringTypeWithoutOverridesOrObjectMembers`,
`DotNetEmitterGradualDisclosure_Emit_InheritedMembers_DoNotCreateMemberPages`, and
`DotNetEmitterSingleFile_Emit_InheritedMembers_ListedPerDeclaringType`. A base in a missing assembly yields a note
naming `--reference-paths` (`DotNetEmitterGradualDisclosure_Emit_UnresolvableBase_RendersNoteAndDoesNotThrow`), and a
resolvable external base lists its public members
(`DotNetEmitterGradualDisclosure_Emit_ExternalBaseWithReferences_ListsExternalMembers`). Inherited members never enter
the member page index (`DocumentationCoverageChecker_Check_InheritedMembers_AreNotChecked`).

**Unresolved inheritdoc placeholder**: Arrange `ExternalInheritDocClass` with and without the
external reference. Expected: "Inherits documentation from base member." when unresolved and the real
summary when resolved. Tested by
`DotNetEmitterGradualDisclosure_Emit_InheritDoc_UnresolvedRendersPlaceholderResolvedRendersText` and
`XmlDocReader_GetEffectiveSummary_UnresolvedInheritDoc_ReturnsPlaceholder`.

**Record primary constructor summary**: Arrange `PositionalRecord`, `PositionalRecordStruct`,
`RecordWithExtraConstructor`, and `RecordWithExplicitConstructor`. Expected: the primary constructor reads
"Initializes a new instance of the `Type` record." (`record struct` for structs) while explicitly documented
constructors keep their text. Tested by
`DotNetEmitterGradualDisclosure_Emit_RecordPrimaryConstructor_UsesStandardSummary`,
`DotNetEmitterGradualDisclosure_Emit_RecordExplicitConstructor_PreservesSummary`, and
`DotNetEmitterSingleFile_Emit_RecordPrimaryConstructor_UsesStandardSummary`.

**Implicit default constructor summary**: Arrange `ImplicitDefaultConstructorClass`,
`ImplicitDefaultConstructorRecord`, `ImplicitDefaultConstructorGeneric<T>`, the abstract
`ImplicitDefaultConstructorBase`, and the `switch`-initializer types `ImplicitDefaultConstructorSwitchClass`,
`ImplicitDefaultConstructorSwitchRecord`, and the abstract generic `ImplicitDefaultConstructorSwitchBase<T>`
(emitted at `PublicAndProtected` so the protected constructors are listed), none of
which declares a constructor. Expected: the overview row and the constructor page read "Initializes a new instance of
the `ImplicitDefaultConstructorClass` class with default values." (with each type's display name, such as
`ImplicitDefaultConstructorGeneric<T>` for a generic class, and `record` for a record), and single-file output carries
the same sentence. Tested by
`DotNetEmitterGradualDisclosure_Emit_ImplicitDefaultConstructor_UsesStandardSummary` and
`DotNetEmitterSingleFile_Emit_ImplicitDefaultConstructor_UsesStandardSummary`.

**Placeholder kept for hand-written constructors and without symbols**: Arrange the fixture XML with the
documentation of `ExplicitEmptyConstructorClass`'s explicit empty constructor removed, and separately a copy of the
fixture DLL and XML without its PDB. Expected: the explicit constructor's row shows the no-description placeholder and
not the standard sentence, and without the PDB `ImplicitDefaultConstructorClass`'s constructor row shows the
placeholder. Tested by `DotNetEmitterGradualDisclosure_Emit_UndocumentedExplicitConstructor_KeepsPlaceholder` and
`DotNetEmitterGradualDisclosure_Emit_ImplicitDefaultConstructorWithoutSymbols_KeepsPlaceholder`.

**Inherited members at each tier**: Arrange `InheritedTierDerived` (base with public, protected,
protected internal, private protected, internal, and private members), the abstract chain
`InheritedAbstractBase`/`Mid`/`Leaf`, generic and nested bases, and `ExternalBaseClass` descendants. Act: emit at
`Public`, `PublicAndProtected`, and `All`. Expected: the tier selects exactly the listed members (at `All` every
non-private member, including internal and private protected), overridden members are listed once at the type
that still owns them, an external base lists its protected field only at the protected tier, an unmapped external
base is a plain-text heading, a mapped one links into the external docs, and every internal "Inherited from"
link resolves to an emitted page (a public nested base links to its nested page). Tested by
`DotNetEmitterGradualDisclosure_Emit_InheritedMembers_HonorsVisibilityTier`,
`DotNetEmitterGradualDisclosure_Emit_AbstractBase_ListsEachMemberOnceAndSkipsOverridden`,
`DotNetEmitterGradualDisclosure_Emit_ExternalBase_ProtectedTier_ListsProtectedField`,
`DotNetEmitterGradualDisclosure_Emit_ExternalBase_AllMembersOverridden_NoSection`,
`DotNetEmitterGradualDisclosure_Emit_ExternalBase_Unmapped_RendersPlainTextHeading`,
`DotNetEmitterGradualDisclosure_Emit_ExternalBase_Mapped_LinksIntoExternalDocs`,
`DotNetEmitterGradualDisclosure_Emit_GenericAndNestedBases_RenderExpectedHeadings`,
`DotNetEmitterGradualDisclosure_Emit_InheritedFromLinks_ResolveToEmittedPages`, and
`DotNetEmitterSingleFile_Emit_InheritedMembers_ProtectedTierListsProtectedMembers`.
A base type that is internal cannot be the base of a public type in C#, so that shape cannot be a fixture.

**Bases without a page are not linked**: Arrange `CompilerGeneratedMarkedDerived` (base marked
`[CompilerGenerated]`), `ObsoleteClassDerived` (obsolete base), `OldNestedDerived` (obsolete nested base
`NestedFilterOuter.OldNested`), and `InheritedTierDerived` with an exclude pattern for its base `InheritedTierBase`.
Act: emit at `All` without obsolete APIs, and at `Public` with the pattern. Expected: the headings are the code spans
`` `CompilerGeneratedMarkedClass` ``, `` `ObsoleteClass` ``, `` `OldNested` ``, and `` `InheritedTierBase` ``, and no
page is written for the excluded base. Tested by
`DotNetEmitterGradualDisclosure_Emit_BaseWithoutPage_InheritedHeadingNotLinked` and
`DotNetEmitterGradualDisclosure_Emit_ExcludedBase_InheritedHeadingNotLinked`.

**External inheritdoc end to end**: Arrange `ExternalInheritDocClass` and `ExternalTwoHopInheritDocClass` with
the external fixture DLL and its real XML file as a reference. Expected: one- and two-hop bare `inheritdoc`
resolve in both formats, and without the reference the placeholder remains. Tested by
`DotNetEmitterSingleFile_Emit_ExternalInheritDoc_ResolvesOneAndTwoHopsFromReferenceXml`,
`DotNetGenerator_Parse_ExternalBaseWithReferencePaths_ResolvesInheritedDocumentation`, and
`DotNetGenerator_Parse_ExternalBaseTwoHops_ResolvesInheritedDocumentationAcrossBothHops`.

**Namespace named api**: Verifies that a root namespace named `api` (or `Api`) maps to the folder
and page `api-` (`Api-`), and its child namespaces to `api-/Inner`, so it never overwrites the
`api.md` index. Tested by
`DotNetEmitter_GetNamespaceFolderPath_NamespaceNamedApi_IsMovedAsideFromApiIndexPage`.

**`new` modifier for every member kind**: Arrange `NewBase`/`NewDerived` at the `All` tier. Expected: constants,
fields, properties, events, and methods that hide an accessible base member of any kind show `new` (in
`public new static int Prot` order); a member named like a private base field, and a member without a base
counterpart, do not. Tested by
`DotNetEmitterGradualDisclosure_Emit_NewModifier_RenderedForEveryHidingMemberKind` and
`DotNetEmitterGradualDisclosure_Emit_NewModifier_BaseTypeMembersHaveNone`.

**Recoverable generic constraints**: Arrange `ConstraintShapes`. Expected exact clauses for `notnull`,
`unmanaged`, `struct`, `class`, `class?`, `class, new()`, `notnull, new()`, two independent parameters, `class`
with an interface, a nullable interface constraint, and none for an unconstrained parameter. Tested by
`DotNetEmitterGradualDisclosure_Emit_GenericConstraints_RenderedForEveryRecoverableShape`.

**The allows ref struct anti-constraint**: Arrange the C# 13 fixtures (built for .NET 9 or later)
`ConstraintShapes.AllowsRefStructOnly`, `InterfaceAndAllowsRefStruct`, and `NewAndAllowsRefStruct`, and the type
`AllowsRefStructBox<T>`. Expected: `where T : allows ref struct`, `where T : IDisposable, allows ref struct`,
`where TKey : class, new() where TValue : notnull, allows ref struct`, and the type signature
`public class AllowsRefStructBox<T> where T : allows ref struct`, with the anti-constraint always last. Tested by
`DotNetEmitterGradualDisclosure_Emit_GenericConstraints_RenderedForEveryRecoverableShape` and
`DotNetEmitterGradualDisclosure_Emit_AllowsRefStructTypeParameter_RenderedInTypeSignature`.

**Required-members constructors are not obsolete**: Arrange the required-member fixtures (`RequiredExportOptions`
with an implicit constructor, `RequiredConstructorsClass`, `RequiredDerivedClass`, and the positional
`RequiredRecord`) and synthetic constructors with every variation of the compiler marker. Expected: a constructor
whose only `[Obsolete]` is the compiler's required-members marker, together with
`[CompilerFeatureRequired("RequiredMembers")]`, is not obsolete; a source `[Obsolete]` on such a constructor, a
missing or different feature marker, a different message, `error: false`, a method, or a second `[Obsolete]` keep
the member obsolete. Tested by `DotNetEmitter_IsObsolete_RequiredMembersConstructorMarker_ReturnsFalse`,
`DotNetEmitter_IsObsolete_UserObsoleteOnRequiredMembersConstructor_ReturnsTrue`, and
`DotNetEmitter_IsObsolete_SyntheticMarkerVariants_OnlyCompilerPairIsNotObsolete`.

**Ref structs are not obsolete**: Arrange the ref struct fixtures (`RefStructSample`, `ReadOnlyRefStructSample`,
`RefFieldShapes`, and the source-obsolete `ObsoleteRefStructSample`) and synthetic structs with every variation of
the compiler marker. Expected: a ref struct whose only `[Obsolete]` is the compiler's ref struct marker is not
obsolete, with or without `[CompilerFeatureRequired("RefStructs")]`; a source `[Obsolete]` on a ref struct, an
ordinary struct, a different message (including the required-members one), `error: false`, or a second `[Obsolete]`
keep the type obsolete. Tested by `DotNetEmitter_IsObsolete_RefStructMarker_ReturnsFalse`,
`DotNetEmitter_IsObsolete_UserObsoleteRefStruct_ReturnsTrue`, and
`DotNetEmitter_IsObsolete_SyntheticRefStructMarkerVariants_OnlyRefStructMarkerIsNotObsolete`.

**Required members and `[SetsRequiredMembers]`**: Arrange the required-member fixtures. Expected exact signatures
`public required string Path { get; init; }`, `public required int Retries`, and
`public required string Name { get; set; }`; a positional record property has no `required`; the
`[SetsRequiredMembers]` constructor reads `[SetsRequiredMembers]` on its own line before
`public RequiredConstructorsClass(string name)` and the other constructors show no attribute. Tested by
`DotNetEmitter_BuildMemberSignature_RequiredMembers_RendersRequiredModifier` and
`DotNetEmitter_BuildMethodSignature_SetsRequiredMembersConstructor_RendersAttribute`.

**Explicit interface member IDs match the compiler**: Arrange the explicit-implementation fixtures
(`ExplicitGenericImpl`, `GenericOverrideClass`, `ExplicitIndexerClass`, `ExplicitNestedImpl` of an interface
nested in two generic types, `ExplicitShapeImpl` and `ExplicitGenericHost<T>` with `ref`/`out`/`in`, array,
two-dimensional array, and generic-method parameters, `ExplicitPointerImpl` and `ExplicitPointerHost<T>` with
pointer (`int*`, `T*`), pointer-array (`int*[]`), and by-reference pointer parameters, `ExplicitValueImpl` over
`int?`, `nint`, `int[][,]`, and a
tuple, `GenericMathVector` with explicit generic-math operators, and `ConvertibleShape` with an explicit
conversion) and the compiler's XML documentation file. Expected: the ID of every explicit member is one the
compiler wrote. Tested by `DotNetEmitter_BuildMemberId_ExplicitInterfaceMembers_MatchCompilerXmlDocIds`.

**Explicit member names are escaped as the compiler does**: Expected: `Ns.IFoo.Bar` gives `Ns#IFoo#Bar`, an
`alias::` qualifier is dropped, generic arguments use braces with commas and array ranks kept, and ordinary names
such as `op_Addition` are unchanged. Tested by
`DotNetEmitter_EscapeMetadataMemberName_ExplicitAndOrdinaryNames_MatchesCompilerEscaping`.

**Pointer types in IDs**: Arrange synthetic pointers to a type parameter, a method type parameter, and an array
of `int*`. Expected: `` `0* ``, ``` ``0* ```, and `System.Int32*[]`. Tested by
`DotNetEmitter_ToXmlDocTypeName_PointerTypes_UsePositionalNotation`.

**Explicit interface members in C# syntax**: Arrange the explicit-implementation fixtures. Expected exact signatures
such as `void IShapeSource<int>.Fill(ref int target, out int result, in int source, int[] items, int[,] grid)`,
`V IShapeSource<T>.Map<V>(V value, List<V> values)`,
`void IPointerSource<int>.Read(int* pointer, int*[] pointers, ref int* cursor)`,
`int IIndexerSource.this[int index] { get; set; }`,
`event EventHandler NestedInterfaceHost<string>.Inner<int>.INested<long>.Changed`,
`static GenericMathVector IAdditionOperators<GenericMathVector, GenericMathVector, GenericMathVector>.operator checked
+(GenericMathVector left, GenericMathVector right)`, and
`static implicit IConvertibleShape<ConvertibleShape>.operator ConvertibleShape(int value)`; headings and rows name the
members the same way without `private`; explicit and implicit implementations of interface operators are operators,
while an explicit ordinary method and a Visual Basic-only operator name are not. An explicit implementation of the
ordinary interface method `int op_Addition(int, int)` (fixture `ExplicitOperatorNamedMethodImpl`) is not an operator,
because the interface member is not a special-name method; a synthetic explicit `op_Addition` whose interface cannot be
resolved is an operator by its name. Tested by
`DotNetEmitter_BuildMemberSignature_ExplicitInterfaceMembers_RenderCSharpSyntax`,
`DotNetEmitter_GetMemberDisplayName_ExplicitInterfaceMembers_UseCSharpNames`,
`DotNetEmitter_IsOperator_ExplicitAndImplicitInterfaceOperators_ReturnsTrue`,
`DotNetEmitter_IsOperator_ExplicitOrdinaryMethodNamedLikeOperator_ReturnsFalse`, and
`DotNetEmitter_IsOperator_UnresolvedExplicitOperatorName_ReturnsTrue`.

**Indexer signatures**: Expected `public int this[int index] { get; set; }` for an implicit indexer, whose display name
is `Item[int]`. Tested by `DotNetEmitter_BuildPropertySignature_Indexer_RendersThisWithParameters`.

**Indexer display names list parameter types**: Arrange `IndexerOverloads` (indexers over `int`, `int[]`, and
`string, int`) and `SingleIndexer` (over `string?`) of the `MemberListingShapes` fixture. Act by calling
`GetMemberDisplayName`. Expected: `Item[int]`, `Item[int[]]`, `Item[string, int]`, and `Item[string?]`; the explicit
indexers read `IGenericSource<int>.Item[int]` and `IReadOnlyList<string?>.Item[int]`. Tested by
`DotNetEmitter_GetMemberDisplayName_Indexers_ListParameterTypes`,
`DotNetEmitter_GetMemberDisplayName_ExplicitInterfaceMembers_UseCSharpNames`, and
`DotNetEmitter_GetMemberDisplayName_ExplicitNullableInterfaceArguments_ShowAnnotations`.

**Record synthesized members are listed by rule**: Arrange the positional records of the `MemberListingShapes` fixture
(`ListedPoint`, the derived `ListedPoint3`, the generic `ListedPair<T>`, the `readonly record struct ListedValue`, and
the `record struct ListedMutable`). Act by calling `GetCandidateMembers`. Expected: exactly the primary constructor,
the properties, `Deconstruct`, the `Equals` that takes the record itself (`Equals(ListedPair<T>?)` for the generic
record), `operator ==`, and `operator !=`; never `<Clone>$`, the copy constructor, `EqualityContract`, `PrintMembers`,
`ToString`, `GetHashCode`, `Equals(object)`, or `ListedPoint3`'s `Equals(ListedPoint)` override. Tested by
`DotNetEmitter_GetCandidateMembers_Records_ListPublicSynthesizedMembersOnly`.

**User-declared record members are listed**: Arrange `HandWrittenRecord`, which declares a two-parameter
`Deconstruct`, `PrintMembers`, and `EqualityContract`. Expected: both `Deconstruct` overloads, `PrintMembers`, and
`EqualityContract` are listed, the synthesized `ToString` and `GetHashCode` are not. Tested by
`DotNetEmitter_GetCandidateMembers_UserDeclaredRecordMembers_Listed`.

**User-declared record overloads are listed**: Arrange `OverloadingBaseRecord`, which declares `Equals(string?)`,
`PrintMembers(StringBuilder, int)`, `Deconstruct(out int, out string)`, `ToString(string)`, and `GetHashCode(int)`
overloads. Act by calling `GetCandidateMembers`. Expected: exactly the primary constructor, `Value`, the synthesized
`Deconstruct(out int)`, `Equals(OverloadingBaseRecord?)`, `operator ==`, and `operator !=`, plus the five overloads;
never the synthesized `ToString()`, `PrintMembers(StringBuilder)`, `GetHashCode()`, or `Equals(object)`. Tested by
`DotNetEmitter_GetCandidateMembers_RecordWithUserDeclaredOverloads_ListsOverloads`.

**Derived records inherit user-declared overloads**: Arrange the gradual-disclosure and single-file output at `All`.
Expected: the `OverloadingBaseRecord` page links its overloads (`Equals` and `Deconstruct` as two-overload rows); the
Inherited Members of `OverloadingDerivedRecord` list `Deconstruct`, `Equals`, `GetHashCode`, `PrintMembers`, and
`ToString` as methods and `Value` as a property, never `EqualityContract`, in both formats;
`SealedToStringDerivedRecord` inherits the base's `sealed override ToString()`, which it does not synthesize; and
`ListedIntPair`, derived from the constructed generic `ListedPair<int>`, inherits `Deconstruct`, `First`, and `Second`
but no `Equals`, `ToString`, `GetHashCode`, `PrintMembers`, or `EqualityContract`, although its `Equals` override's
signature does not match the base's `Equals(ListedPair<T>)`. Tested by
`DotNetEmitterGradualDisclosure_Emit_DerivedRecord_InheritsUserDeclaredOverloads`,
`DotNetEmitterGradualDisclosure_Emit_DerivedFromGenericRecord_HidesSynthesizedEquals`, and
`DotNetEmitterSingleFile_Emit_DerivedRecord_InheritsUserDeclaredOverloads`.

**Record synthesized members get standard summaries**: Arrange the listed synthesized members of `ListedPoint`,
`ListedPair<T>`, `ListedValue`, and `ListedMutable`, which have no documentation. Act by calling `GetMemberSummary`
for a table cell and for a page. Expected, for both: "Deconstructs the `ListedPoint` record into its positional
parameters.", "Returns whether this `ListedPoint` record and `other` have equal values.", "Returns whether two
`ListedPoint` records have equal values." and "... different values.", `ListedPair<T>` for the generic record, and
`record struct`/`record structs` for the record structs. Tested by
`DotNetEmitter_GetMemberSummary_RecordSynthesizedMembers_StandardSummaries`.

**Record pages list the synthesized members**: Arrange the gradual-disclosure output at `All`. Expected: the
`ListedPoint` page has `Deconstruct(out int X, out int Y)` and `Equals(ListedPoint? other)` rows with the standard
summaries and an Operators row; the operators page declares `operator ==` and `operator !=` with their summaries; the
only member pages are the constructor, `X`, `Y`, `Deconstruct`, `Equals`, and `operators`; `ListedPoint3`'s `Equals`
page has only the `Equals(ListedPoint3?)` heading, and its Inherited Members list `ListedPoint`'s `Deconstruct`. Tested
by `DotNetEmitterGradualDisclosure_Emit_Record_ListsSynthesizedMembers` and
`DotNetEmitterGradualDisclosure_Emit_DerivedRecord_InheritsBaseDeconstruct`.

**Record synthesized member parameters get standard descriptions**: Arrange the listed synthesized members of
`ListedPoint`, `ListedPoint3`, `ListedPair<T>`, `ListedValue`, `ListedMutable`, and `FieldBackedRecord` (whose
positional parameter is backed by a user-declared field), whose parameters have no documentation. Act by calling
`GetParameterDescription` with the members' (empty) `<param>` entries. Expected: each `Deconstruct` `out` parameter
reads "When this method returns, contains the value of the `X` property." (also for `ListedPoint3`'s inherited `X`)
and "... of the `Value` field." for `FieldBackedRecord`; `Equals(T)`'s parameter reads "The `ListedPoint` record to
compare with this record." (`ListedPair<T>` for the generic record, `record struct` for a record struct); and `left`
and `right` of `==` and `!=` read "The first `ListedPoint` record to compare." and "The second ...". Tested by
`DotNetEmitter_GetParameterDescription_RecordSynthesizedParameters_StandardDescriptions`.

**Documented parameters keep their documentation**: Arrange `HandWrittenRecord`'s user-declared
`Deconstruct(out int value, out int doubled)`. Act by calling `GetParameterDescription` with its `<param>` entries,
then with none. Expected: "Receives the value." with the entries, and the no-description placeholder without them,
since an ordinary member gets no standard sentence. Tested by
`DotNetEmitter_GetParameterDescription_DocumentedParameter_UsesDocumentation` and
`DotNetEmitter_GetParameterDescription_UndocumentedOrdinaryParameter_Placeholder`.

**Parameters tables describe synthesized record member parameters**: Arrange the gradual-disclosure and single-file
output at `All`. Expected: the `ListedPoint/Deconstruct` page's Parameters table describes `X` and `Y` with the
standard sentences; the `HandWrittenRecord/Deconstruct` overload page describes the synthesized overload's `Value`
with the standard sentence and the user-declared overload's `value` with its `<param>` text; no table cell of a
`ListedPoint` member page shows the placeholder; and the single-file output carries the `X` property, `Value` field,
and first-`left` sentences. Tested by `DotNetEmitterGradualDisclosure_Emit_RecordDeconstruct_DescribesOutParameters`
and `DotNetEmitterSingleFile_Emit_RecordDeconstruct_DescribesOutParameters`.

**Obsolete declarations show their attribute**: Arrange the gradual-disclosure output at `All` with obsolete APIs
included. Expected exact first signature lines: `[Obsolete("gone", true)]` before `public class GoneType`,
`[Obsolete("Use Action.")]` before the delegate, `[Obsolete("Use Current.")]` before the enum member,
`[Obsolete("field")]`, `[Obsolete("old")]`, and `[Obsolete]` before the field, method, and property,
`[Obsolete("Use \"Next\" \\ later.\nSee the guide.")]` (escaped) before the event, the `DiagnosticId` and `UrlFormat`
named arguments after the message, no line on a current member, and, in an extension block, the attribute indented
with the member (`    [Obsolete("Use Twice.")]`). Without obsolete APIs no signature shows the attribute. Tested by
`DotNetEmitterGradualDisclosure_Emit_IncludeObsolete_SignaturesShowObsoleteAttribute` and
`DotNetEmitterGradualDisclosure_Emit_ExcludeObsolete_NoObsoleteMarkers`.

**Compiler obsolete markers are not shown**: Arrange `RequiredHolder`'s constructor and the `ListedSpanHolder` ref
struct, which carry the compiler's markers in metadata. Act by calling `BuildMemberSignature` and
`BuildTypeSignature`. Expected: `public RequiredHolder()` and `public ref struct ListedSpanHolder`. Tested by
`DotNetEmitter_BuildSignatures_CompilerObsoleteMarkers_NotRendered`.

**Contract attributes are shown**: Arrange the `AttributeShapes` fixture emitted at `All` in both formats.
Expected exact signatures for every allow-listed attribute: `[AttributeUsage(...)]` on an attribute class,
`[EditorBrowsable(EditorBrowsableState.Never)]` on a type, enum member, event, and C# 14 extension member,
`[Experimental("AMX0001", UrlFormat = "https://example.com/{0}")]`, each nullable-analysis attribute on its
member, parameter, or return value (`[MaybeNull]`, `[AllowNull]`, and `[DisallowNull]` on properties, where the
compiler stores them on the accessors), each caller-information attribute, `[LibraryImport(...)]`, and the public
attributes of the fixture assembly, including a generic one (`[Tagged<int>]`). Tested by
`DotNetEmitterGradualDisclosure_Emit_SignatureAttributes_SignaturesMatchDeclarations` and
`DotNetEmitterSingleFile_Emit_SignatureAttributes_SignaturesMatchGradual`.

**Attribute arguments are C# literals**: Expected: an escaped string and char (`"A \"quoted\" \\ name"`,
`'\''`), `5L`, `true`/`false`, `null`, `ShapeKind.Circle`, the flags combination
`ShapeOptions.Filled | ShapeOptions.Shadowed`, `(ShapeKind)7` for a value without a member and
`(ShapeKind)(-1)` for a negative one, `typeof(List<int>)`, `typeof(Dictionary<,>)`, and `typeof(List<int>[])`,
typed arrays (`new int[] { 3, 4 }`,
`new string[] { "x", "y" }`), boxed `object` arguments written as their value, and positional arguments before
named properties and fields. Tested by
`DotNetEmitterGradualDisclosure_Emit_SignatureAttributes_SignaturesMatchDeclarations`.

**DllImport is rebuilt from P/Invoke metadata**: Expected: `[DllImport("user32.dll")]` for a declaration with only the
library; for one with non-default settings, `[DllImport("kernel32.dll", ...)]` with `EntryPoint = "GetTickCount64"`,
`CharSet = CharSet.Unicode`, `CallingConvention = CallingConvention.Cdecl`, and `SetLastError = true` in that order and
no default setting; `ExactSpelling = true, PreserveSig = false` and
`BestFitMapping = false, ThrowOnUnmappableChar = true` for declarations setting those; and only the
`[LibraryImport(...)]` line for a source-generated P/Invoke. Tested by
`DotNetEmitterGradualDisclosure_Emit_SignatureAttributes_SignaturesMatchDeclarations` and
`DotNetEmitterSingleFile_Emit_SignatureAttributes_SignaturesMatchGradual`.

**Non-contract attributes are hidden**: Arrange a method with only an internal attribute of the assembly,
`[DebuggerStepThrough]`, `[ExcludeFromCodeCoverage]`, and `[SuppressMessage]`. Expected: its signature is the
bare declaration, and no signature of the fixture namespace shows a compiler-generated attribute (`Nullable`,
`NullableContext`, `CompilerGenerated`, `Extension`, `ExtensionMarker`, `IsReadOnly`, `ParamArray`,
`RefSafetyRules`), a tooling attribute, or any attribute name with its `Attribute` suffix. Tested by
`DotNetEmitterGradualDisclosure_Emit_SignatureAttributes_HiddenAttributesNotShown`.

**Attribute placement and order**: Expected: type and member attributes on their own lines before the
declaration, after `[Obsolete(...)]` and `[Flags]`; `[return: ...]` lines for method and delegate return values;
parameter attributes inline before the `ref`/`out` keyword and before constructor and indexer parameters
(`public string? this[[DisallowNull] string key] { get; }`); and, in an extension block, the attribute line
indented with the member. Tested by
`DotNetEmitterGradualDisclosure_Emit_SignatureAttributes_SignaturesMatchDeclarations`,
`DotNetEmitter_BuildSignatures_ObsoleteAndFlags_PrecedeOtherAttributes`, and
`DotNetEmitter_BuildMemberSignature_ConstructorAndIndexerParameters_ShowAttributesInline`.

**Headings and rows omit attributes**: Expected: the overview rows (`TryGet(string key, out string? value)`,
`Trace(string message, string member = ...)`), the page heading of `TryGet`, and the parameter type list used by
headings and cref labels contain no attribute. Tested by
`DotNetEmitterGradualDisclosure_Emit_SignatureAttributes_HeadingsAndRowsOmitAttributes` and
`DotNetEmitter_BuildMemberSignature_ConstructorAndIndexerParameters_ShowAttributesInline`.

**Single-file output matches**: Expected: the single-file output contains the same attribute signatures as the
gradual pages for an attribute class, a method attribute, an inline parameter attribute, a return-value attribute,
a rebuilt DllImport, and an extension member. Tested by
`DotNetEmitterSingleFile_Emit_SignatureAttributes_SignaturesMatchGradual`.

**Operator anchor tokens**: Expected one readable token per C# operator name (for example `plus`, `negate`,
`unary-plus`, `checked-plus`, `plus-assign`, `increment-assign`) and all tokens distinct. Tested by
`DotNetEmitter_GetOperatorAnchorToken_OperatorName_ReturnsReadableToken` and
`DotNetEmitter_GetOperatorAnchorToken_EveryCSharpOperatorName_IsUnique`.

**Markdown escaping of headings**: Expected `operator *(MarkdownPair<int>*, PointerOperand)` to become
`operator \*(MarkdownPair\<int\>\*, PointerOperand)`, and the anchor of each escaped heading (`__init__()`,
`operator *(V, V)`, `List<int>`, `Load(int _count)`) to equal the anchor of its raw text. Tested by
`DotNetEmitter_EscapeMarkdownHeading_PointerOperatorName_EscapesAsterisks` and
`DotNetEmitter_EscapeMarkdownHeading_EscapedHeading_KeepsHeadingAnchor`.

**Dollar signs and closing number signs are escaped**: Expected `Price(int[] values, string unit = "$")` to become
`Price(int[] values, string unit = "\$")`, with the array brackets unescaped, and `Tag(string s) #` to become
`Tag(string s) \#` with the slug of its raw text. Tested by
`DotNetEmitter_EscapeMarkdownHeading_DollarAndClosingHash_AreEscaped`.

**Function pointer member IDs match the compiler**: Arrange the `FunctionPointerShapes` fixture and the compiler's
XML documentation file. Expected: every member's ID is one the compiler wrote, with nothing for a function pointer
type (`M:…FunctionPointerShapes.Invoke(,,)`, ``M:…Map``1()``, `M:…Store([],@,*,System.Int32)`,
`M:…op_Addition(…FunctionPointerShapes,)`, `M:…op_Explicit(…FunctionPointerShapes)~`), and a synthetic function
pointer gives an empty string, `[]`, `@`, `*`, and `[0:,0:]` for itself, an array, a by-reference, a pointer, and a
two-dimensional array of it. Tested by `DotNetEmitter_BuildMemberId_FunctionPointerMembers_MatchCompilerXmlDocIds`
and `DotNetEmitter_ToXmlDocTypeName_FunctionPointerDecorations_WritesEmptyType`.

**Function pointer signatures**: Arrange the `FunctionPointerShapes` fixture. Expected exact signatures such as
`public void Store(delegate*<int, void>[] a, ref delegate*<int, void> r, delegate*<int, void>* p, int x)`,
`public ref delegate*<int, void> GetCallbackRef()`, and
`public static explicit operator delegate*<int, void>(FunctionPointerShapes value)`, and headings such as
`explicit operator delegate*<int, void>(FunctionPointerShapes)`. Tested by
`DotNetEmitter_BuildMemberSignature_FunctionPointerMembers_RenderCSharp` and
`DotNetEmitter_GetMemberDisplayName_FunctionPointerParameters_RenderCSharp`.

**Nullable annotations on base and interface type arguments**: Arrange `NullableEquatable`
(`NullableBase<string?>`, `IEquatable<NullableEquatable?>`, `IComparable<NullableEquatable>`), `NullableListHost`
(`IReadOnlyList<string?>`), and the oblivious `ObliviousEquatable`. Expected: the declaration
`public sealed class NullableEquatable : NullableBase<string?>, IEquatable<NullableEquatable?>,
IComparable<NullableEquatable>`; explicit member names `IEquatable<NullableEquatable?>.Equals(NullableEquatable?)`,
`IComparable<NullableEquatable>.CompareTo(NullableEquatable?)`, `IReadOnlyList<string?>.Item[int]`, and
`IEnumerable<string?>.GetEnumerator()`; the signatures `bool IEquatable<NullableEquatable?>.Equals(NullableEquatable?
other)` and `string? IReadOnlyList<string?>.this[int index] { get; }`; overview rows, page headings, and a cref label
that show the same annotations while page names stay `IEquatable{NullableEquatable}.Equals.md`; the member IDs are the
compiler's; and no `?` at all for `ObliviousEquatable`. Tested by
`DotNetEmitter_GetMemberDisplayName_ExplicitNullableInterfaceArguments_ShowAnnotations`,
`DotNetEmitter_BuildMemberSignature_ExplicitNullableInterface_ShowsAnnotation`,
`DotNetEmitter_BuildTypeSignature_NullableInterfaceAndBaseArguments_ShowAnnotations`,
`DotNetEmitter_BuildMemberId_ExplicitInterfaceMembers_MatchCompilerXmlDocIds`,
`DotNetEmitterGradualDisclosure_Emit_ExplicitNullableInterfaceMembers_RowsAndHeadingsShowAnnotations`, and
`XmlDocReader_GetSummary_ExplicitNullableInterfaceCref_ShowsAnnotation`.

**Nullable annotations in "Inherited from" headings**: Arrange `NullableInheritedMiddle` (base
`NullableInheritedBase<string?>`), `NullableInheritedLeaf` (derived from the middle class, so the annotated base is
declared by the middle class, not by the leaf), and `INullableNameSource` (base interface `INullableSource<string?>`).
Act by emitting gradual disclosure and the single file. Expected: the headings
`Inherited from [NullableInheritedBase](NullableInheritedBase{1}.md)\<string?\>` for both classes and
`Inherited from [INullableSource](INullableSource{1}.md)\<string?\>` for the interface, and the single-file
paragraph `**Inherited from NullableInheritedBase\<string?\>**` for the leaf. Tested by
`DotNetEmitterGradualDisclosure_Emit_NullableBaseArguments_InheritedHeadingsShowAnnotations` and
`DotNetEmitterSingleFile_Emit_NullableBaseArguments_InheritedHeadingShowsAnnotation`.

**Explicit implementations follow interface visibility**: Arrange `ExplicitVisibilityHost.Implementer` (explicit
implementations of nested public, protected, protected internal, private protected, and private interfaces, and an
explicit property), `DerivedImplementer.Worker` (a protected interface of a base class), `ContractImplementer` (an
internal interface and `IGenericContract<T>` over an internal and a public type), and `MixedAccessImplementer` (a
public interface with public, protected, and internal members). Expected: at `Public` only the implementations of
public interface members of public interfaces built from public types are visible; at `PublicAndProtected` also
those of protected and protected internal interfaces and protected interface members; at `All` every one; ordinary
members keep their own rule; a generic parameter is visible, an array follows its element, and a type whose assembly
cannot be loaded is visible. The explicit property shows `int IPublicHook.Level { get; set; }` at `Public`, and the
type declaration lists `IGenericContract<string>` only for `ContractImplementer` at `Public`,
`IPublicHook, IProtectedHook, IProtectedInternalHook` for `Implementer` at `PublicAndProtected`, and every interface
at `All`. Tested by `DotNetEmitter_IsMemberVisibleAtTier_ExplicitImplementations_FollowInterfaceVisibility`,
`DotNetEmitter_IsMemberVisibleAtTier_OrdinaryMembers_UseOwnAccessibility`,
`DotNetEmitter_IsTypeVisibleAtTier_SpecialAndUnresolvableTypes_FollowElementOrDefaultVisible`,
`DotNetEmitter_BuildPropertySignature_ExplicitPropertyAtPublicTier_ShowsAccessors`, and
`DotNetEmitter_BuildTypeSignature_InterfacesNotVisibleAtTier_Omitted`.

**A type declaration lists its own interface table**: Verifies that `BuildTypeSignature` renders
`public class InterfaceTableBase : IInterfaceTableContract, IInterfaceTableBaseContract` for a class that declares an
interface with a base interface, and `public class InterfaceTableDerived : InterfaceTableBase` for a class that
implements those interfaces only through its base class. Tested by
`DotNetEmitter_BuildTypeSignature_InterfaceTable_ListsDeclaredAndBaseInterfacesOnly`.

**Missing interface assemblies are looked up once**: Arrange the fixture read with an assembly resolver that knows
no assembly and counts its requests, and two type references into the same missing assembly. Act by checking the
first type at `Public` and `PublicAndProtected` and the second at `Public`. Expected: all three are visible and the
resolver was asked once, so a missing assembly costs one probe per parsed module instead of one per check (a
design property of `TryResolveReference`, kept as a regression test without a requirement). Tested by
`DotNetEmitter_IsTypeVisibleAtTier_UnresolvableAssemblyCheckedTwice_ResolverAskedOnce`.

**C# 14 extension blocks are recognized from the compiler's metadata**: Arrange the `ExtensionBlockShapes`
fixture (eight extension blocks: a named receiver with properties, methods, static members, an operator, a
compound operator, and an internal member; two generic blocks sharing one grouping type with the type-parameter
names `T` and `TItem`; a constrained generic block; a nullable, an unnamed, a second named, and a `ref` receiver,
the nullable and `ref` blocks each with a property and a method named like the other block's;
plus two classic extension methods, one named like a block member). Expected: one block per marker type in
declaration-text order; blocks extending the same type with different receiver names share a grouping type but
not a block; the unnamed receiver has an empty name; the 25 implementation methods are recognized and the classic
methods are not; a get/set property is linked to both accessor implementations; for every documented member and
accessor the computed implementation ID is an entry of the compiler's XML documentation file whose `inheritdoc`
names that member; after the analysis every member and block ID is still the compiler's; a second analysis returns
the same instance; a non-static class has no analysis; the grouping and marker types are compiler-generated and
their ID segments are recognized; the implementation methods are not candidate members; and the classic methods keep
their names, rows, and signatures. Because C# 14 compilers reject conversion operators in extension blocks
(CS9282), a further case synthesizes them with Cecil before the analysis: an `op_Implicit` skeleton returning
`string` in the `ExtensionReceiver` block and an `op_Explicit` skeleton returning `T` in the `IEnumerable<T>` block,
each with the implementation method the compiler would generate. Expected: their implementation IDs carry the
rewritten return-type suffix (`...op_Implicit(...ExtensionReceiver)~System.String` and
```...op_Explicit``1(System.Collections.Generic.IEnumerable{``0})~``0```), equal to the implementations' own IDs; the
implementations are matched to their skeletons and are not candidate members. Tested by
`DotNetExtensionBlocks_GetBlocks_StaticClassWithBlocks_ReturnsOneBlockPerMarker`,
`DotNetExtensionBlocks_GetBlocks_SameReceiverDifferentNames_ReturnsSeparateBlocks`,
`DotNetExtensionBlocks_GetBlocks_UnnamedReceiver_HasEmptyReceiverName`,
`DotNetExtensionBlocks_IsImplementation_BlockMembersAndClassicMethods_OnlyBlockImplementationsTrue`,
`DotNetExtensionBlocks_GetImplementations_GetSetProperty_ReturnsGetterAndSetter`,
`DotNetExtensionBlocks_BuildImplementationId_EveryDocumentedMember_MatchesCompilerXmlDoc`,
`DotNetExtensionBlocks_BuildImplementationId_ConversionOperators_AppendsRewrittenReturnType`,
`DotNetExtensionBlocks_For_AfterRebinding_DocumentationIdsMatchCompiler`,
`DotNetExtensionBlocks_For_ExtensionConversionOperators_MatchesAndHidesImplementations`,
`DotNetExtensionBlocks_For_CalledTwice_ReturnsSameAnalysis`,
`DotNetExtensionBlocks_ForContainer_NonStaticClass_ReturnsNull`,
`DotNetExtensionBlocks_IsExtensionArtifactSegment_GroupingMarkerAndTypeNames_OnlyArtifactsTrue`,
`DotNetEmitter_GetCandidateMembers_StaticClassWithBlocks_ExcludesImplementationMethods`,
`DotNetEmitter_IsCompilerGenerated_GroupingAndMarkerTypes_True`, and
`DotNetEmitter_ClassicExtensionMethod_NamesAndSignatureUnchanged`.

**Extension member signatures are scoped to their block**: Arrange the same fixture. Expected: a property reads
`extension(ExtensionReceiver receiver)\n{\n    public int Stored { get; set; }\n}` and a static property
`public static ExtensionReceiver Empty { get; }` inside the same block; the operators read
`public static ExtensionReceiver operator +(ExtensionReceiver left, ExtensionReceiver right)` and
`public void operator +=(int amount)`; generic members use the block's own names (`Func<T, TResult>`,
`where TOther : T`, `TItem?`); a constrained block shows `where T : class`; a `ref` receiver reads
`extension(ref int number)` and a nullable one `extension(string? text)`; and a member named like an `object`
member is never marked `new`. Tested by `DotNetExtensionBlocks_For_GenericBlocks_RebindsToBlockTypeParameterNames`,
`DotNetEmitter_BuildMemberSignature_ExtensionProperty_WrapsInExtensionScope`,
`DotNetEmitter_BuildMemberSignature_ExtensionOperators_WrapsOperatorDeclarations`,
`DotNetEmitter_BuildMemberSignature_ConstrainedGenericBlock_ShowsWhereClause`,
`DotNetEmitter_BuildMemberSignature_RefAndNullableReceivers_KeepKeywordAndAnnotation`, and
`DotNetEmitter_HidesBaseMember_GroupingTypeMemberNamedLikeObjectMember_ReturnsFalse`.

**Extension members are named by their receiver**: Expected display names
`extension(ExtensionReceiver).Doubled`, `extension<T>(IEnumerable<T>).Project<TResult>(Func<T, TResult>)`,
`extension(ref int).Increment()`, `extension(string?).IsBlank`,
`extension(ExtensionReceiver).operator +(ExtensionReceiver, ExtensionReceiver)`, and rows
`static Create(int value)`, `static Empty`, `Add(int amount)`, `Doubled`,
`operator +(ExtensionReceiver left, ExtensionReceiver right)`, and `internal Hidden()`. Tested by
`DotNetEmitter_GetMemberDisplayName_ExtensionMembers_PrefixesReceiver` and
`DotNetEmitter_GetMemberRowName_ExtensionMembers_MarksStaticMembersOnly`.

**Nullable reference conversion targets keep their annotation**: Arrange `NullableConversionShapes`, whose
conversions return `string?` and `List<string?>`. Expected: the headings read
`implicit operator string?(NullableConversionShapes?)` and `explicit operator List<string?>(NullableConversionShapes)`,
the anchor text `implicit operator string? NullableConversionShapes?`, matching the signature
`public static implicit operator string?(NullableConversionShapes? shape)`. Tested by
`DotNetEmitter_BuildMethodDisplayName_NullableReferenceConversion_KeepsAnnotation`.

**Static constructor names and candidacy**: Arrange `DocWidget`'s declared static constructor and `DocImplicitStatic`'s
synthesized one. Expected: the declared one's signature, display name, and row name are all `static DocWidget()`,
`IsDeclaredStaticConstructor` is true for it and false for the synthesized one, and only the declared one is a
candidate member. Tested by `DotNetEmitter_BuildMethodSignature_StaticConstructor_ReadsStaticTypeName`.

**Derived record primary constructor summary**: Arrange the three-parameter constructors of `DocPoint3` and of
`ListedPoint3`, both derived positional records. Expected: `IsRecordPrimaryConstructor` is true and
`GetMemberSummary` returns ``Initializes a new instance of the `DocPoint3` record.`` (and `ListedPoint3`). Tested by
`DotNetEmitter_GetMemberSummary_DerivedRecordPrimaryConstructor_UsesStandardSummary`.

**Primary constructor detection by compiler-generated Deconstruct**: Arrange the positional records `DocPoint`,
`DocPoint3`, `ListedPoint`, `ListedPoint3`, `ListedPair<T>`, and `RecordConstructors.Base`, and the record structs
`ListedValue` (readonly) and `ListedMutable`. Expected: each declares a `Deconstruct` carrying
`CompilerGeneratedAttribute` whose parameters are all `out`, and `IsRecordPrimaryConstructor` is true for the
constructor with the same parameter names. Tested by
`DotNetEmitter_IsRecordPrimaryConstructor_PositionalRecord_MatchesCompilerGeneratedDeconstruct`. Arrange
`HandWrittenRecord`, which declares its own two-parameter `Deconstruct`. Expected: the hand-written `Deconstruct`
carries no `CompilerGeneratedAttribute`, the synthesized one does, and the primary constructor is still recognized.
Tested by `DotNetEmitter_IsRecordPrimaryConstructor_HandWrittenDeconstruct_IsNotCompilerGenerated`.

**Non-positional derived record constructor keeps its summary**: Arrange `RecordConstructors.Derived`, a
non-positional record derived from the positional `Base(int X)` with the hand-written constructor
`Derived(int X) : base(X)`, whose summary "Own summary." equals the type summary, and the hand-written
constructors of `RecordWithExplicitConstructor` and `RecordWithExtraConstructor`. Expected: `Derived` declares no
`Deconstruct`, `IsRecordPrimaryConstructor` is false for all three constructors, and `GetMemberSummary` and the
gradual constructor page show "Own summary." rather than the standard sentence. Tested by
`DotNetEmitter_GetMemberSummary_NonPositionalDerivedRecordConstructor_KeepsOwnSummary`.
