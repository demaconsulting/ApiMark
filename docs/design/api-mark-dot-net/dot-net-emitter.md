<!-- cspell:ignore notnull -->

## DotNetEmitter

![DotNetEmitter Structure](ApiMarkDotNetView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

DotNetEmitter implements `IApiEmitter` and acts as a dispatcher between the
two format-specific sub-emitters: `DotNetEmitterGradualDisclosure` and
`DotNetEmitterSingleFile`. It reads `EmitConfig.Format` and forwards the
factory, config, and context to the appropriate sub-emitter. It also provides
shared static helper methods (type signature builders, visibility filters,
and namespace path helpers) used by both sub-emitters.

The breadth of this static helper surface (paths, visibility, IDs, signatures, constant
escaping, nullability, and symbol classification) is intentional and left as a single unit:
every helper is a small pure function over Mono.Cecil definitions that both sub-emitters, the
generator, and the coverage checker share, and splitting them would only add indirection
without isolating any state or changing a dependency direction.

### Data Model

**DotNetEmitter** holds a single `DotNetAstModel` reference (the `Model`
property), which is the pre-parsed assembly data provided by
`DotNetGenerator.Parse`. No other mutable state is held; all format-specific
behavior is delegated to the sub-emitter instances. The per-module analysis of
C# 14 extension blocks (`DotNetExtensionBlocks`, see *C# 14 extension blocks*
below) is cached outside the instance, keyed weakly by the module, and holds the
blocks of each static class, the block of every skeleton member and accessor, and
the implementation methods of every extension member; it is built once and never
changed afterwards. The signature-attribute helper (`DotNetSignatureAttributes`, see
*Signature attributes* below) holds only two immutable sets of attribute full names
(the contract allow-list and the four null-state attributes the compiler moves from a
property to its accessors), built once in static initializers and never changed.

The class also defines five `internal const` string values shared by both
sub-emitters (the first three below plus `GlobalNamespaceFolder` and
`GlobalNamespaceDisplayName`, used by `GetNamespaceFolderPath` and
`GetNamespaceDisplayName` for the empty global namespace):

- *DescriptionColumnHeader*: `"Description"` — column header for all generated
  Markdown tables.
- *NoDescriptionPlaceholder*: `"*No description provided.*"` — placeholder
  emitted when no XML doc summary is available, and also used as the fallback
  cell value in parameter tables when a parameter has neither `<param>` text nor a
  standard record-member sentence (see *Record synthesized members*).
- *ConstructorMethodName*: `".ctor"` — the .NET metadata method name used for
  all instance constructors.
- *StaticConstructorMethodName*: `".cctor"` — the .NET metadata method name of a
  type's static constructor.

### Key Methods

**DotNetEmitter.Emit** (public, implements IApiEmitter): Emits the complete
Markdown documentation tree in the format specified by `config.Format`.

- *Parameters*: `IMarkdownWriterFactory factory` — factory for creating per-file
  Markdown writers; must not be null. `EmitConfig config` — output configuration.
  `IContext context` — forwarded to the selected sub-emitter.
- *Returns*: `void`
- *Algorithm*: Validates that `factory`, `config`, and `context` are not null (throws
  `ArgumentNullException` for any null argument); opens a `using (Model.Assembly)` /
  `using (Model.AssemblyResolver)` block to ensure both are disposed together once emit
  completes (whether it completes normally or by throwing) — the resolver may still be
  consulted for lazy metadata resolution for as long as the assembly is alive, so it must
  share the same disposal scope; if `config.Format == OutputFormat.SingleFile`, creates
  and calls `DotNetEmitterSingleFile.Emit`; otherwise creates and calls
  `DotNetEmitterGradualDisclosure.Emit`.
- *Known limitation*: this disposal makes each `DotNetEmitter` instance single-use —
  once `Emit` returns (or throws), a second call on the same instance would operate on a
  disposed `AssemblyDefinition`/`IAssemblyResolver`. This is a narrower guarantee than
  `IApiEmitter`'s documented intent that the same parsed data can drive multiple output
  formats without re-parsing. It is an accepted, pre-existing tradeoff (the single-Emit
  disposal of `Model.Assembly` predates cross-assembly `<inheritdoc/>` support and was
  only extended here to also cover `Model.AssemblyResolver`): the only current caller
  (`ApiMark.Tool`'s `Program.Main`) invokes `Emit` exactly once per parsed model, and
  eagerly releasing the Mono.Cecil-held file handles as soon as emit completes is
  preferable to holding them open for a process's entire remaining lifetime on the
  chance a caller might want a second format later.

**DotNetEmitter.GetNamespaceFolderPath** (internal static): Computes the
file-system folder path for a namespace, treating the root namespace as atomic.

- *Parameters*: `string namespaceName`, `IReadOnlyList<string> rootNamespaces`.
- *Returns*: `string` — the folder path. For a root namespace the full dotted
  name is the path segment (e.g. `ApiMark.DotNet.Fixtures`). For a child
  namespace the root prefix is kept and subsequent segments use forward slashes
  (e.g. `ApiMark.DotNet.Fixtures/Inner`). The empty (global) namespace always maps
  to the synthetic folder `global-namespace`, independent of the root list. A root segment equal to
  the reserved assembly index name `api` (case-insensitive) is moved aside as `api-`, so a root
  namespace page never overwrites `api.md`.

**DotNetEmitter.GetNamespaceDisplayName** (internal static): Returns the display name
for a namespace — `(global namespace)` for the empty namespace, otherwise the name itself.
`GetImmediateChildNamespaces("")` returns no children (the global namespace is a sibling
root) and never reports the empty namespace as a child.

**DotNetEmitter.BuildTypeSignature** (internal static): Builds a human-readable
C# declaration signature for a type definition.

- *Parameters*: `TypeDefinition type`, `string contextNamespace`, `ApiVisibility visibility` (optional,
  default `All`; decides which interfaces are listed).
- *Returns*: `string` — e.g. `public class Name`, `public abstract class Name`,
  `public interface Name<T>`, or `public class Name : BaseClass, IInterface`.
- *Algorithm*:
  1. A delegate type (`IsDelegate`) is dispatched to `BuildDelegateSignature` and returns
     immediately, after the `[Obsolete]` line of an obsolete delegate and its contract attribute lines
     (step 6); `BuildDelegateSignature` adds the `[return: ...]` lines and the inline parameter attributes
     of the delegate's `Invoke` method (see *Signature attributes*).
  2. `IsRecordType` is evaluated once. The keyword is `interface`, `enum`, `record struct` or
     `struct` (value types), or `record` or `class`.
  3. *Modifier selection*: for value types other than enums, the modifier prefix is `readonly`
     (type carries `IsReadOnlyAttribute`) followed by `ref` (type carries `IsByRefLikeAttribute`).
     For the `class` and `record` keywords only: `IsAbstract && IsSealed` → `static`
     (C# static classes compile to abstract+sealed); `IsAbstract` → `abstract`; `IsSealed` →
     `sealed`; otherwise none. Interfaces and enums receive no modifier. Records therefore
     participate in class modifier selection (`public sealed record`), and record structs
     receive the struct modifiers (`public readonly record struct`).
  4. The name is the arity-stripped type name plus `<T, ...>` for generic parameters.
  5. The base list holds the direct base type (omitting `System.Object`, `System.ValueType`,
     `System.Enum`, and `System.MulticastDelegate`) followed by the interfaces of the type's own
     interface table: the interfaces it declares and their base interfaces (metadata cannot tell
     which ones source spelled out), but not the interfaces it implements only through its base
     class, which the base class's own signature lists. For a record, the interface `IEquatable<Self>` (checked by
     `IsSelfEquatable`) is skipped because the compiler implies it and source never spells it out;
     hand-written classes and other interfaces on a record are kept. Each name keeps the nullable
     annotations of its type arguments (`Base<string?>`, `IEquatable<Foo?>`): the compiler writes the
     base class's flags (and tuple names) on the type definition itself, read by
     `CreateBaseTypeNullability`, and each interface's flags on its implementation entry, read by
     `CreateInterfaceNullability`; both fall back to the type's own `NullableContext`
     (`ResolveNullableContext`), and the base or interface position itself is never annotated.
     The optional `ApiVisibility visibility` parameter (default `All`; the emitters pass their tier)
     leaves out every interface that `IsTypeVisibleAtTier` rejects — an internal, private, or private
     protected interface, or one built from such a type, below `All` — as Microsoft Learn does. The
     base class needs no filter: C# requires it to be at least as accessible as the type (CS0060).
  6. The result is `public {modifiers}{keyword} {name}[ : {bases}]`, preceded by the contract attribute lines
     of the type (`DotNetSignatureAttributes.BuildAttributeLines`, see *Signature attributes*), before them the
     `[Flags]` line of a flags enum and, before every other line, the `[Obsolete(...)]` line of an obsolete
     type (`BuildObsoleteAttributeLine`, see *Obsolete classification*).

**Shared Helper Methods** (internal static): DotNetEmitter exposes shared helper
methods consumed by DotNetEmitterGradualDisclosure and DotNetEmitterSingleFile.
These helpers are grouped by concern:

- *Namespace path helpers* — `GetNamespaceFolderPath`, `GetImmediateChildNamespaces`,
  `SplitPath`: compute namespace folder paths and enumerate direct child namespaces.
- *Visibility filters* — `IsTypeDocumented`, `GetVisibleNestedTypes`, `IsMemberVisible`,
  `IsMemberVisibleAtTier`, `IsTypeVisibleAtTier`,
  `IsMemberPublic`, `IsMemberPublicOrProtected`, `IsPropertyPublicOrProtected`,
  `GetCandidateMembers`, `GetVisibleMembers`, `ShouldIncludeMember`: determine
  which types and members are included based on the configured visibility level
  and `IncludeObsolete` flag. `IsMemberVisible` applies the static
  `IsMemberVisibleAtTier(member, tier)` at the emission tier; `DocumentationCoverageChecker`
  applies the same method at the enforcement tier, so both use one rule. `All` includes every
  member; `Public` requires a public member and `PublicAndProtected` also accepts `protected`
  and `protected internal`. An explicit interface implementation is private in metadata, so
  instead it is visible when the interface member it implements is (private
  `IsExplicitImplementationVisibleAtTier`): the interface type must pass `IsTypeVisibleAtTier`
  and the implemented interface method, resolved from the override of the member (or of its
  getter, setter, or add accessor), must itself be public (`Public`) or public, `protected`, or
  `protected internal` (`PublicAndProtected`) — a C# 8 interface can declare non-public
  members. `IsTypeVisibleAtTier` is recursive: a generic parameter is visible; a generic
  instance needs its open type and every type argument; arrays, pointers, by-reference types,
  and modifiers follow their element; a function pointer follows its return and parameter types;
  any other type is resolved (local or from another assembly) and the type and each type it is
  nested in must be public, or, at `PublicAndProtected`, nested `protected` or `protected internal`
  (`IsDeclaringChainVisibleAtTier`). Fallbacks: a type or interface member whose assembly cannot be
  loaded is treated as visible (only public types of another assembly can normally be implemented;
  `--reference-paths` supplies the assembly); the missing assembly is looked up only once per parsed
  module (see `TryResolveReference` under Error Handling). The table below shows the result for the fixture
  cases:

  | Implemented interface member | Public | PublicAndProtected | All |
  | --- | --- | --- | --- |
  | of a public (nested public) interface, or of `IList<string?>` | yes | yes | yes |
  | of a nested `protected` or `protected internal` interface | no | yes | yes |
  | of a `private`, `private protected`, or `internal` interface | no | no | yes |
  | of `IEquatable<Hidden>` with an internal `Hidden` | no | no | yes |
  | a `protected` member of a public interface | no | yes | yes |
  | an `internal` member of a public interface | no | no | yes |

  `GetVisibleNestedTypes` always excludes
  compiler-generated nested types (the cached-lambda class, closures/display
  classes, async/iterator state machines, etc.), even at `ApiVisibility.All`:
  they carry no source-level documentation, and several of their names contain
  characters (`<`, `>`, `|`) that are invalid in Windows file paths, which would
  otherwise break output generation. Like the generator does for top-level types, it also leaves out an
  obsolete nested type unless `IncludeObsolete` is set (`IsObsolete`, so a nested ref struct that only the
  compiler marks obsolete stays) and a nested type matched by an exclude pattern
  (`DotNetGenerator.IsExcluded` with `DotNetAstModel.ExcludePatterns`, compiled once by `Parse`); a type it
  leaves out takes its own nested types with it. `DocumentationCoverageChecker` applies the same filters at
  every nesting level, so the nested types that get pages are exactly the ones `--enforce-docs` checks. Every
  nested page, Nested Types row (gradual and single-file), `IsTypeDocumented` answer, and emitted-type id (and so
  every type and `cref` link) derives from this list. `GetCandidateMembers` returns the
  structurally eligible superset of a type's methods, properties, fields, and
  events — before any visibility/obsolete policy is applied — and is itself
  consumed both by `GetVisibleMembers` (`GetVisibleMembers(type) =>
  GetCandidateMembers(type).Where(ShouldIncludeMember)`) and directly by
  `DotNetEmitterGradualDisclosure.BuildMemberPageIndex`, which needs the same
  structural superset to build its cref-linking member-page index.
  `GetCandidateMembers` excludes compiler-generated methods and properties — most
  notably a record's synthesized `EqualityContract` property (used by the
  generated `Equals` to distinguish types in an inheritance hierarchy), which
  has no source line to attach a `<summary>` to — via `IsCompilerGenerated`, with one exception:
  the public API the compiler synthesizes for a record that C# code calls by name
  (`IsListedRecordSynthesizedMember`, see *Record synthesized members* below) is kept, so the page
  writer, the cref-link index, the name registry (`DotNetNames`), the single-file output, and the
  inherited-members table all list the same record members.
- *Type/member classification* — `IsOperator`, `IsSpecialNameNonConstructor`,
  `IsCompilerGeneratedField`, `IsDelegate`, `IsExtensionMethod`,
  `IsCompilerGenerated(ICustomAttributeProvider)`, `IsCompilerGenerated(TypeDefinition)`, `IsToolGeneratedEntryPoint`,
  `IsGeneratedCode(ICustomAttributeProvider)`, `IsImplicitDefaultConstructor`,
  `IsObsolete`, `IsListedRecordSynthesizedMember`, `IsNamespaceDocCarrier`: categorize types
  and members to drive conditional rendering paths. `IsSpecialNameNonConstructor` is true for
  every special-name method that is neither a constructor written in source nor an operator: property
  and event accessors, and the static constructor (`.cctor`) the compiler synthesizes to run static
  field initializers. `IsDeclaredStaticConstructor` tells the two kinds of static constructor apart:
  the C# compiler marks a type `beforefieldinit` exactly when it declares no static constructor, so a
  `.cctor` of a type without that flag was written in source. A declared static constructor is
  therefore a candidate member, listed with the constructors (`IsConstructorMember`, ordered after the
  instance constructors by `GetConstructorOrder`, also in `GetOrderedOverloads`, so it is never the
  representative of the constructors' page) and coverage-checked; it is always private, so only the
  `All` tier shows it. It is named `static Type` (`GetMethodGroupName`), so its heading and row read
  `static Widget()`, `GetAccessibilityPrefix` gives it no `private`, `BuildMethodSignature` declares it
  `static Widget()`, `GetMemberTypeRef` gives it no type (like an instance constructor), and
  `DotNetNames.RawMemberName` names it after the type, so it shares the constructors' page. `OrderMembers` is the one
  listing order of a type's (or an extension block's) members, shared by both emitters and the cref-link page index:
  `GetConstructorOrder`, then the ordinal order of the declared C# name without parameters (`GetDeclaredMemberName`,
  the start of the member's heading and row, so an explicit interface implementation sorts as
  `IJsonLineInfo.LineNumber`, not under its metadata name `MyLib.Json.IJsonLineInfo.LineNumber`), then the
  metadata name to break ties between explicit implementations whose shown names read alike. `IsCompilerGeneratedField`
  treats a field as compiler-generated when its name contains angle brackets
  (auto-property and primary-constructor-property backing fields) *or* it
  carries `CompilerGeneratedAttribute` — the latter check is required for a
  field-like event's backing field, which is named exactly like the event
  itself (no angle brackets) and is otherwise indistinguishable from a
  hand-written field sharing that name. `IsCompilerGenerated(TypeDefinition)` is the
  single type-exclusion predicate shared by `DotNetGenerator`, `DotNetNames`,
  `GetVisibleNestedTypes`, and `DocumentationCoverageChecker`; it treats a type as generated when
  its name contains angle brackets (closures, state machines, `<>c`), when it carries
  `CompilerGeneratedAttribute`, or when `IsToolGeneratedEntryPoint` accepts it.
  `IsToolGeneratedEntryPoint` covers the program entry point that build tooling adds to
  test projects: Microsoft.NET.Test.Sdk compiles an internal `AutoGeneratedProgram`
  class into the global namespace of every test assembly, marked only with
  `ExcludeFromCodeCoverageAttribute` (too common on hand-written types to be a signal),
  so attributes alone cannot identify it. The predicate therefore first requires the
  type to declare the module's entry point (`ModuleDefinition.EntryPoint`), which
  limits it to at most one type per assembly and never matches a library type, and then
  accepts it when it is the top-level global-namespace `AutoGeneratedProgram` or carries
  `GeneratedCodeAttribute` (the standard marker other entry-point generators may use).
  A developer's own `Program` class is not matched. `IsGeneratedCode` checks for
  `System.CodeDom.Compiler.GeneratedCodeAttribute`, which source generators
  (e.g. the `[GeneratedRegex]` partial-method generator) attach to their
  generated members; besides its use by `IsToolGeneratedEntryPoint` it is consumed by
  `DocumentationCoverageChecker` to accept a `<remarks>` as documentation for such
  members. `IsImplicitDefaultConstructor` is
  consumed by `DocumentationCoverageChecker` (to exempt the compiler-synthesized
  implicit parameterless constructor from `--enforce-docs`) and by `GetMemberSummary`
  (to describe that constructor with a standard sentence instead of the no-description
  placeholder; see below), so the Markdown and the coverage check always agree. Its algorithm:
  an instance, parameterless constructor is classified as implicit only when its type is not a
  value type, the module has loaded debug symbols, and its sequence points map onto field and
  property initializers. Each visible initializer folded into a constructor contributes one
  sequence point spanning the whole initializer; every extra point the initializer emits (one
  per `switch` arm, the `switch` expression itself, a duplicate at the `switch` join in Debug
  builds) lies inside that span in the same document, hidden points appear at branch joins,
  and lambda, query, and anonymous-type bodies compile to separate methods. The method keeps
  the *outermost* visible points (those whose span no other visible point's span contains;
  spans are compared by document URL, then line and column at both ends, and of two identical
  spans the one at the later IL offset counts as nested). It then partitions the IL at those
  points, the first range starting at offset 0, and requires every range to contain at least
  one store to an instance field of its own declaring type, and no sequence point (hidden or
  not) after the last of those stores. A store is a `stfld`, or a `ldflda` (a Debug build
  compiles `= default` on a generic or struct-typed field to `ldflda` then `initobj`). A range
  can hold more than one store: an initializer under `#line hidden` has no visible point, so
  its store joins the range of the neighboring visible initializer, and an object initializer
  can set a field of another instance of the same type (`Next = new Node { Value = 1 }`).
  Every hand-written class constructor with a visible signature fails this check: its
  signature and base or `this` call carry an outermost sequence point, and its body's
  braces or expression carry more after that call. The call's range stores no field of the
  type unless an argument's object initializer sets one on another instance
  (`: base(new Foo { V = 1 }.V)`), since the arguments cannot reference `this`; even then
  the body's points follow that store, so a store-free range or the
  no-point-after-the-last-store condition rejects the constructor (a `: this(...)` call is
  also rejected by the base-call rule below). The no-point-after-the-last-store condition
  rejects a hand-written constructor wholly under `#line hidden` in a type with visible
  initializers, whose hidden base-call and brace points follow the last store. Hidden points
  between initializers are allowed, because one initializer's setup (such as allocating the
  closure for a pattern variable that a lambda captures) can come after the previous
  initializer's store and before the next initializer's own point. A constructor with no
  visible sequence point is implicit only when it has no sequence points at all: the
  implicit constructor of a type whose instance initializers are all under `#line hidden`
  (or that has none) stores its fields without any point. Before any of the sequence-point
  checks, the constructor's IL must contain a `call` to a constructor of its base class, and
  every own-field store must come before that call: C# runs field initializers before the
  base call and a constructor body after it, and the implicit constructor has no body. The
  private helper `GetBaseConstructorCallOffset` finds the first such `call`, comparing the
  callee's declaring type with the declaring type's `BaseType` by the full name of the generic
  type definition (`GetElementType()`, so a generic base such as `Base<T>` matches through its
  generic instance) without resolving either reference, so an external base type that was
  not supplied cannot make it throw. A `call` (rather than an object creation) of a base
  class constructor can only be the base call on `this`, because the base of a class is
  never a value type. This rule rejects a constructor that chains with `: this(...)` (it
  calls its own type's constructor, never the base one) and a hand-written body that stores
  a field even when `#line hidden` hides the signature and base call (for example
  `#line hidden` before `public Foo()` and `#line default` before `=> X = 1;`), where the
  hidden base-call point would otherwise join the previous initializer's range or the body's
  store would look like one initializer. It also rejects a single statement that stores more
  than one field (e.g. a tuple-deconstruction assignment), which is why a range may hold
  several stores. A struct or record struct is rejected before any of this: C# never
  synthesizes its parameterless constructor (one in metadata was always written in source),
  and a struct constructor makes no base call, so a hand-written `public S() => X = 1;` would
  otherwise look like one initializer. Without loaded symbols (`ModuleDefinition.HasSymbols`
  is `false`) the method conservatively returns `false` rather than guessing: in a Release
  build the implicit constructor and a hand-written `public Foo() { }` compile to
  byte-identical IL (`ldarg.0; call base .ctor; ret`), so no IL-only rule can tell them apart.
  Portable, embedded, and Windows PDBs all provide the sequence points. Static classes have no
  instance constructor, and a type with a primary constructor that takes parameters has no
  parameterless one. A parameterless primary constructor (`class Foo()`) is written in source
  and is classified as hand-written by its own sequence point. A record's compiler-generated
  copy constructor carries `CompilerGeneratedAttribute` and is filtered out before this check.
  One inherent limitation remains: a hand-written parameterless constructor can be classified
  as implicit only when it is entirely under `#line hidden` in a class or record with no
  visible instance field or property initializers, calls a base class constructor (implicitly
  or with `: base(...)`), and its body directly writes, or takes the address of, no instance
  field declared by its own type (taking an address includes calling a method on a
  struct-typed field or passing the field by `ref`; writes to static or inherited fields, or
  made through a property setter, a called method or a lambda, do not count). In IL terms, no
  `stfld` or `ldflda` of an instance field of the declaring type follows the base call;
  a static field store is not counted, and the separate methods of lambdas and called methods
  are not scanned. Such a constructor has no sequence points, and any own-field store it
  makes comes before the base call (from a hidden initializer or a base-call argument),
  exactly like the implicit constructor. The private helpers are
  `GetFieldInitializationOffsets` (the store offsets), `GetBaseConstructorCallOffset` (the
  base-call offset), `IsNestedIn` (span containment), and `HasInitializationInRange` (the
  at-least-one-store-per-range check). A qualifying store is one whose field belongs to the
  constructor's own declaring type, as determined by the private helper
  `IsFieldOfDeclaringType(FieldReference, TypeDefinition)`: it compares `field.DeclaringType`
  to the constructor's declaring type by reference first, then falls back to resolving
  `field.DeclaringType` and comparing the resolved definition (fields of a generic type are
  referenced through the generic instance, so they match only after resolution) — mirroring how
  `DotNetGenerator`'s base-type inheritance walk treats type resolution. That resolution
  is wrapped in a try/catch for `Mono.Cecil.AssemblyResolutionException`, because a field
  inherited from a base type in an assembly that isn't supplied via `ReferencePaths` (e.g.
  a `protected` field on an external base class) is a legitimate, already-tolerated
  scenario elsewhere in the codebase; an unresolvable field is simply treated as not
  belonging to the declaring type (i.e. not a qualifying store) rather than letting the
  exception abort `--enforce-docs` checking for the whole assembly. A compiler-synthesized
  implicit default constructor always emits an IL body (at minimum, a call to the base class
  constructor), so the method returns `false` for any constructor whose
  `MethodDefinition.HasBody` is `false` (e.g. a metadata-only/reference-assembly stub, or an
  `extern`/P/Invoke-declared constructor) before even inspecting sequence points — such a
  constructor is never the compiler-synthesized one, regardless of how many (necessarily
  zero) sequence points it reports.
- *Obsolete classification* — `IsObsolete` reports a type or member obsolete when it carries an
  `ObsoleteAttribute`, with two exceptions. First, the C# compiler protects every instance constructor of
  a type with `required` members (including the implicit constructor, a derived type's
  constructors, and a positional record's primary constructor) from older compilers by adding
  `[Obsolete("Constructors of types with required members are not supported in this version of
  your compiler.", true)]` together with `[CompilerFeatureRequired("RequiredMembers")]`. An
  instance constructor whose only `ObsoleteAttribute` has exactly that message and `error: true`,
  and which also carries the `RequiredMembers` feature marker (private helpers
  `IsRequiredMembersConstructorMarker` and `HasCompilerFeatureRequired`), is not obsolete. The
  message alone is not enough, and a second `ObsoleteAttribute` keeps the member obsolete. When
  the source declares its own `[Obsolete]` on such a constructor the compiler omits its marker
  but still adds the feature marker, so the developer's attribute keeps the constructor obsolete.
  A developer attribute with exactly the compiler's message and `error: true` cannot be told
  apart from the marker and is treated like it. Second, the compiler marks every `ref struct`
  with `[Obsolete("Types with embedded references are not supported in this version of your
  compiler.", true)]` (plus `[CompilerFeatureRequired("RefStructs")]` where the target framework
  defines that attribute, which netstandard2.0 does not). A type with `IsByRefLikeAttribute` whose
  only `ObsoleteAttribute` has exactly that message and `error: true` (private helper
  `IsRefStructMarker`) is not obsolete, with or without the feature marker; both markers share the
  message-and-error check `IsCompilerObsoleteForm`. A ref struct the source marks `[Obsolete]` gets
  no compiler marker, so it stays obsolete. `DotNetGenerator`, `GetVisibleNestedTypes`, `GetVisibleMembers`,
  `CollectInheritedMembers`, and `DocumentationCoverageChecker` all use this predicate, so the
  documented output and the coverage check agree. The private `FindSourceObsoleteAttribute` is the one
  place that tells a source attribute from a marker: it returns the first `ObsoleteAttribute` that is
  neither marker (or the first of several, which the compiler never writes), and `IsObsolete` is whether
  it finds one. `BuildObsoleteAttributeLine` turns the same attribute into the line that begins the
  signature of a documented obsolete element (only documented with `--include-obsolete`), as in source:
  `[Obsolete]`, `[Obsolete("old")]`, `[Obsolete("gone", true)]`, with the named `DiagnosticId` and
  `UrlFormat` arguments after the positional ones, each value written by `FormatConstantValue` (so a
  message is an escaped C# string literal); a compiler marker never yields a line.
  `BuildTypeSignature` (delegates included) and `BuildMemberSignature` put it before every other line
  (`[Flags]`, the contract attribute and `[return: ...]` lines of *Signature attributes*, and
  `[SetsRequiredMembers]`), and `BuildMemberSignature` indents every line of a C# 14
  extension member's declaration inside its block.
- *ID and file-name builders* — `GetMemberDisplayName`, `BuildTypeId`, `BuildMemberId`,
  `BuildPropertyId`, `BuildMethodId`, `GetSanitizedMemberFileName`, `BuildMethodDisplayName`,
  `BuildMethodFileName`, `GetMethodGroupDisplayName`, `GetMethodGroupName`: produce
  the XML-doc member IDs, display names, and sanitized file-name segments used by
  both emitters. `BuildParameterTypeList` produces the comma-separated parameter
  types of a method exactly as its overload heading shows them (`FormatParameter`
  without names or defaults: `scoped`, `out`/`ref`/`in`/`ref readonly`, `params`, `int?`,
  `string?`; `scoped` never appears together with `params`); `BuildMethodDisplayName` (the overload heading) wraps it in
  parentheses after `GetMethodGroupName` (operator names such as
  `implicit operator double`) and the type parameters. `XmlDocReader` labels a
  `<see cref>` to a method of the documented assembly with the declaring type's
  display name followed by `BuildMethodDisplayName` (dropping the empty `()` of a
  parameterless method), so a cross-reference label and the heading it points at
  can never spell an operator name or a parameter differently. `BuildMethodId` appends
  the `~TargetType` suffix the compiler writes for every conversion operator, including
  the checked explicit conversion `op_CheckedExplicit`, as decided by
  `IsConversionOperatorName`, so the documentation of a checked conversion is found.
  `BuildMethodId` names an instance constructor `#ctor` and a static constructor `#cctor`, as the
  compiler writes them (`M:Ns.T.#cctor`), through `GetXmlDocConstructorName`, the single mapping
  that `DotNetGenerator.BuildMethodIdFromReference` shares. Every other method name, and the
  property and event name parts, go through `EscapeMetadataMemberName`, which
  reproduces the compiler's ID for an explicit interface implementation from its metadata name:
  any `alias::` qualifier is dropped and `.`, `<`, and `>` become `#`, `{`, and `}`
  (`Ns.IG<System.Int32,System.String>.M` gives `M:Ns.C.Ns#IG{System#Int32,System#String}#M`),
  keeping everything else as the compiler wrote it (commas, `System#Int32?`, `nint`, `[,][]`
  array ranks, and type-parameter names such as `IShapeSource{T}`). The ID is never rebuilt from
  the implemented interface reference, which would read differently. Ordinary names contain none
  of those characters and are unchanged. The `~TargetType` check uses the full metadata name, so an
  explicit implementation of an interface conversion (`Ns.IConv<Ns.C>.op_Implicit`) gets no
  suffix, exactly as the compiler writes it. `ToXmlDocTypeName(TypeReference)` writes a pointer
  as its converted pointed-at type followed by `*` (`` `0* `` for a pointer to a type parameter),
  and splits the arguments of a constructed nested generic type among its segments with
  `TypeNameSimplifier.SplitNestedGenericArguments`, the split the display and link text also use.
- *Explicit interface implementations and indexers* — `GetExplicitInterface` returns the
  interface an explicit implementation implements (the declaring type of the first method
  override of the member or its accessor), but only when the metadata name has a top-level dot:
  an implicit implementation of a static abstract member (a public `op_Addition`) also carries an
  override and keeps its plain name. It and `GetSimpleMemberName` reuse
  `DotNetNames.ExplicitInterface` and `DotNetNames.LastTopLevelDot`, so the display and the page
  names split a name the same way. `GetExplicitInterfaceDisplayName` simplifies the interface
  relative to the declaring namespace (`IAdditionOperators<Vector, Vector, Vector>`), with the
  nullable flags of the declaring type's own interface implementation entry for it
  (`CreateInterfaceNullability`, matched by full name, which carries no annotations), because the
  override reference and the metadata name carry none: `IEquatable<Foo?>.Equals(Foo?)`. Without a
  matching entry the name has no annotations.
  `GetMemberDisplayName`, `GetMethodGroupName`, and `GetOperatorCSharpName` name an explicit
  member as declared in C#:   `IGenericSource<int>.GetItem`, `IIndexerSource.Item[int]`,
  `IAdditionOperators<V, V, V>.operator checked +`, and, for a conversion, the interface between
  the direction keyword and `operator` (`implicit IConv<C>.operator C`, split by the private
  `SplitConversionOperatorKeywords`). `GetAccessibilityPrefix` returns nothing for an explicit
  member, so overview rows lose the metadata's `private`. `IsOperator` also accepts an explicit
  implementation whose simple name is a C# operator (`IsCSharpOperatorName`), so explicitly
  implemented generic-math operators go to the operators page; Visual Basic-only names stay
  methods. Because the explicit implementation itself never has the special-name flag, the private
  `ImplementsInterfaceOperator` also resolves the implemented interface member and requires it to be
  a special-name method, so an explicit implementation of an ordinary interface method that is only
  named like an operator (`int IFoo.op_Addition(int, int)`) stays a method; when the interface's
  assembly cannot be loaded, the name decides. An indexer (a property with parameters) keeps the name
  `Item` in file names, while its signature declares `this[int index]` (private
  helper `BuildPropertyDeclaredName`, with the parameters formatted by `FormatParameter` against the
  governing accessor). `GetMemberDisplayName` names it `Item` followed by its parameter types in
  brackets (`Item[int]`, `Item[string, int]`, `IIndexerSource.Item[int]`; private helper
  `BuildIndexerParameterSuffix`, `FormatParameter` without names or defaults against the same governing
  accessor, like `BuildParameterTypeList` for a method heading), so the headings, overview rows, single-file
  sections, cref labels, and coverage reports of a type's indexers tell them apart as method overloads are
  told apart; an indexer renamed with `IndexerNameAttribute` keeps its metadata name (`Chars[int]`).
  `GetDocumentedParameters` returns the parameters a member's Parameters table
  lists with the member that owns their nullable context: a method's parameters, an indexer's
  index parameters with the same governing accessor, or a delegate type's parameters with its
  `Invoke` method (`GetDelegateInvoke`, also used by `BuildDelegateSignature`), so both emitters
  document index parameters and delegate parameters like method parameters. A delegate's `<param>`
  elements are on its `T:` entry, which `GetParameterDescription` reads like a member's.
- *Shared paragraph builders* — `FormatReturns` (`**Returns:** text`), `FormatValue` (`**Value:** text`, for a
  property or indexer only), and `FormatSeeAlso` (`**See also:** a, b` from `XmlDocReader.GetSeeAlso`), with
  `WriteOptionalParagraph` (writes nothing for `null`) and `WriteExceptionTable` (the Exception/Description
  table), so both emitters word and order these paragraphs identically. The See also line is a paragraph, not
  a heading, so it adds no heading id and every computed anchor is unchanged.
- *Operator anchors* — `GetOperatorAnchorToken` maps every C# operator IL name to a distinct
  readable word (`plus`, `minus`, `multiply`, `divide`, `modulus`, `negate`, `unary-plus`,
  `checked-plus`, `plus-assign`, `increment`, `increment-assign`, and so on, one per name, so unary
  and binary or static and instance forms never share one); any other name maps to its lower-case
  name without `op_`. `BuildOperatorAnchorText` joins the explicit interface (if any), `operator`,
  the token, and `BuildParameterTypeList` with spaces (`operator plus Vector, Vector`); a conversion
  uses its heading words instead (`implicit operator double Money`). The gradual-disclosure emitter
  slugs this text into each operator's anchor.
- *Signature builders* — `BuildTypeSignature`, `BuildDelegateSignature`,
  `BuildMemberSignature`, `BuildMethodSignature`, `BuildPropertySignature`,
  `BuildPropertyAccessors`, `BuildFieldSignature`, `BuildEventSignature`,
  `BuildOperatorSignature`: produce the human-readable C# declaration strings
  written into code-fence blocks. Conversion operators produce signatures of the form
  `public static implicit operator TargetType(SourceType)`,
  `public static explicit operator TargetType(SourceType)`, or, for a C# 11 checked
  conversion, `public static explicit operator checked TargetType(SourceType)`, with the
  return type appearing after the `operator` keyword rather than before the method name.
  Other static operators produce `public static ReturnType operator symbol(...)`. The C# 14
  compound-assignment operators and instance increment and decrement operators are instance
  methods, so `BuildOperatorSignature` writes no `static` for them and instead the method's
  inheritance modifiers from `GetInheritanceModifiers`
  (`public void operator checked +=(int value)`, `public virtual void operator +=(int value)`).
  An explicit interface implementation is declared without accessibility, inheritance modifiers,
  `new`, `required`, or constraints (C# forbids them), keeps `static`, and names its interface
  before the member: `void IShapeSource<int>.Fill(ref int target, ...)`,
  `int IIndexerSource.this[int index] { get; set; }`, `event EventHandler IFoo<int>.Changed`,
  `static V IAdditionOperators<V, V, V>.operator checked +(V left, V right)`, and
  `static implicit IConv<C>.operator C(int value)`. Every indexer signature declares
  `this[...]` with its named parameters (`public int this[int index] { get; }`).
  `BuildFieldSignature` appends `" = " + FormatConstantValue(field.Constant, field.FieldType)` to the
  signature when `field.HasConstant` is `true`; this also covers enum member fields,
  because Mono.Cecil stores enum member constants using the enum's underlying
  primitive type, so the same formatter renders both plain `const` fields and enum
  members correctly (an enum member's declared type is the enum, so it gets no literal suffix).
  A C# `const decimal` is stored as a `static readonly` field with a `DecimalConstantAttribute`
  (metadata cannot hold a decimal constant); `TryGetDecimalConstant` recognizes that shape (a plain
  `static readonly decimal` has no such attribute) and the field renders
  `public const decimal Rate = 1.25m`. A `fixed` size buffer (`TryGetFixedBuffer`, which reads the element
  type and length from `FixedBufferAttribute`) renders as declared, `public fixed byte Data[16]`, never
  with its generated `<Data>e__FixedBuffer` type; `GetMemberTypeRef` returns the element type and
  `GetMemberTypeRefKeyword` returns `fixed `, so its row reads `fixed byte`. A `volatile` field
  (`IsVolatile`: a `modreq(IsVolatile)` on the field type) renders `volatile` after `static`
  (`GetFieldModifiers`: `public static volatile bool Ready`).
  `BuildTypeSignature` and `BuildDelegateSignature` name the type through `BuildTypeDeclarationName`,
  which writes the variance of each type parameter (`public interface IVariant<in TIn, out TOut>`,
  `public delegate TOut Factory<out TOut>()`); headings, cref labels, and file names keep
  `BuildTypeDisplayName` without variance. An enum lists its underlying type, read from its instance
  `value__` field (`GetEnumUnderlyingType`), unless it is the default `int` (`public enum Color : byte`),
  and a `[Flags]` enum is preceded by a `[Flags]` line, as in source.
  A member of a struct that is not itself `readonly` carrying `IsReadOnlyAttribute` (`IsReadOnlyMember`)
  is declared `readonly` in C# 8: a method renders `public readonly int Get()` (after the inheritance
  modifiers: `public override readonly string ToString()`); a property whose every shown accessor is
  explicitly readonly renders `public readonly int Length { get; }`, otherwise each such accessor reads
  `readonly get;`; an event with both accessors readonly renders `public readonly event ...`. The accessors
  of an auto-implemented property are implicitly readonly and also carry `[CompilerGenerated]`
  (`IsExplicitReadOnlyAccessor` excludes them), so an explicit `readonly get;` on an auto accessor cannot be
  told apart and is not shown. A finalizer (`IsFinalizer`: a protected, parameterless, non-generic
  `void Finalize()` override, which C# can only declare as a finalizer, CS0249) renders `~Widget()`;
  `GetMethodGroupName` names it `~Widget` (so its heading, row, and resolved cref label read `~Widget()`)
  and `GetAccessibilityPrefix` gives it no accessibility marker, while its file name (`Finalize`) and
  documentation ID (`M:...Widget.Finalize`) stay those of the metadata member.
  `BuildPropertySignature` and `BuildFieldSignature` write the `required`
  modifier, after any `new`, `static`, and inheritance modifiers, for a member carrying
  `RequiredMemberAttribute` (`public required string Path { get; init; }`,
  `public required int Retries`), and `BuildMethodSignature` writes a constructor carrying
  `SetsRequiredMembersAttribute` with the attribute on its own line before the declaration
  (`[SetsRequiredMembers]` then `public Options(string path)`), as in C# source. Headings,
  overview rows, and file names do not show either.
- *Constant-value formatting* — `FormatConstantValue`, `EscapeStringLiteral`,
  `EscapeCharLiteral`, `EscapeControlCharacter`: `FormatConstantValue`
  pattern-matches the boxed constant by runtime type — `null` renders as
  `"null"`; `string` renders double-quoted and escaped char-by-char via
  `EscapeStringLiteral` (handling `\\` and `"` itself, delegating every other
  character to `EscapeControlCharacter`); `char` renders single-quoted and
  escaped via `EscapeCharLiteral` (handling `\\` and `'` itself, delegating
  every other character to `EscapeControlCharacter`); `bool` renders as
  lowercase `true`/`false`; `double`/`float` NaN and the two infinities render as
  `double.NaN`, `double.PositiveInfinity`, `double.NegativeInfinity` (and the `float.`
  equivalents) because the invariant-culture text is not valid C#; and every other numeric primitive renders via
  `Convert.ToString` with `CultureInfo.InvariantCulture` followed by the C# type suffix of the
  optional declared type (`GetLiteralSuffix`, after unwrapping by-reference, custom modifiers, and
  `Nullable<T>`): `f` for `float`, `m` for `decimal`, `L` for `long`, `u` for `uint`, and `UL` for `ulong`,
  so the literal is valid C# of that type (`1.5f`, `5L`); `int`, `double`, an enum, and a value without a
  declared type get none. `EscapeStringLiteral` keeps a valid surrogate pair as it is.
  `EscapeControlCharacter` is the single shared escaping
  table used by both the string and char paths: it renders the named short
  escapes (`\0`, `\a`, `\b`, `\f`, `\n`, `\r`, `\t`, `\v`) for their
  corresponding control characters, falls back to a `\uXXXX` escape for any
  other character classified as a control character by `char.IsControl`
  (covering the full Unicode control range — ASCII C0 controls, `DEL`
  (`0x7f`), and the C1 controls `U+0080`-`U+009F`), the line and paragraph separators
  `U+2028` and `U+2029` (line terminators C# does not allow in a literal and that would break a
  Markdown line), and a lone surrogate, so that no raw control
  byte is ever embedded in generated documentation text, and otherwise
  returns the character unchanged. Mono.Cecil already decodes a lone surrogate in a metadata
  string constant to `U+FFFD`, so the surrogate escape applies to values that reach the formatter
  in another way.
- *Markdown escaping* — `EscapeMarkdownHeading` applies the shared `MarkdownEscaper.EscapeCompact` rule (see
  *MarkdownEscaper*) to raw text the emitters write into a heading, breadcrumb, link label, table cell, or prose:
  `\`, `` ` ``, `*`, `<`, `>`, `~`, and `$` always, a run of `_` unless it is between two letters or digits, `&`
  before an ASCII letter or `#`, where it could start a character reference, the first `#` of a trailing run a
  heading would strip as its closing sequence, and `[` and `]` only where they have no partner or would form a
  link, so `int[]` stays compact and a display name stays intact as a link label; line breaks become one space.
  It adds only backslashes, so the heading anchors computed from the escaped text are unchanged.
  `BuildTypeParameterRows` escapes the type-parameter
  name cell (`\_TValue`). It is applied once, to raw text, never to Markdown or to text placed in a code span.
- *Accessibility helpers* — `GetAccessibilityKeyword(MethodDefinition)`,
  `GetAccessibilityKeyword(FieldDefinition)`, `GetAccessibilityKeyword(EventDefinition)`:
  map Mono.Cecil access flags to C# keywords; property accessibility is determined
  directly from get/set accessor visibility rather than a dedicated overload.
- *Operator name helpers* — `GetOperatorCSharpName`, `GetOperatorSymbol`,
  `GetConversionOperatorKeywords`, `IsConversionOperatorName`: the single source of C#
  operator naming for headings, display names, signatures, member IDs, and the labels of
  crefs that cannot be resolved. `GetOperatorSymbol` maps every C# operator metadata name to
  its C# syntax: the classic operators, the C# 11 checked operators with the `checked`
  keyword (`op_CheckedAddition` reads `checked +`) and unsigned right shift (`>>>`), and the
  C# 14 compound-assignment, increment, and decrement operators (`+=`, `>>>=`, `checked ++`).
  Names with no C# syntax (the Visual Basic-only `op_Concatenate`, `op_Exponent`, and
  similar) are returned unchanged, so callers can tell them apart from C# operators.
  `GetConversionOperatorKeywords` names the conversion operators (`implicit operator`,
  `explicit operator`, and `explicit operator checked` for `op_CheckedExplicit`), and
  `IsConversionOperatorName` is the test both member-ID builders use for the `~TargetType`
  suffix. A checked operator's heading therefore always differs from its unchecked
  counterpart's, and so does its heading anchor. A conversion's target type is written with the
  nullable annotations of its return value (`implicit operator string?`, `explicit operator List<string?>`)
  by both `GetOperatorCSharpName` and `BuildOperatorAnchorText`, as the signature writes it; the anchor is
  unchanged by the annotation, because a heading slug drops the `?`.
- *Nullable/annotation helpers* — `GetMemberTypeRef` extracts a member's primary type
  reference; `CreateNullability`, `CreateMemberTypeNullability`, and `ResolveNullableContext`
  build `NullabilityCursor` instances from Mono.Cecil custom attribute data (see the Key Methods
  entries below).
- *Utility* — `StripArity`, `FlattenArity`, `ToXmlDocTypeName`: strip or reformat
  generic arity markers, and convert Cecil full names to XML-doc ID encoding.

**DotNetEmitter.StripArity** (internal static): Removes the generic arity suffix (e.g.
`` `1 ``) from a type name.

- *Parameters*: `string name` — the raw IL type name that may contain a backtick arity
  suffix (e.g. ``Dictionary`2``).
- *Returns*: `string` — the name with the backtick and arity digit removed entirely
  (e.g. ``Dictionary`2`` → `Dictionary`). Returns the input unchanged when no backtick is
  present.
- *Algorithm*: Locates the first backtick character in `name`; if found, returns the
  substring before it; otherwise returns the input unchanged. Does not delegate to
  `TypeNameSimplifier`; the implementation is self-contained in `DotNetEmitter`.
- *Contrast with `FlattenArity`*: `StripArity` removes the arity digit entirely (for
  display names), while `FlattenArity` replaces the backtick with brace arity
  (for filesystem-safe path segments, e.g. `Foo{1}`).

**DotNetEmitter.FlattenArity** (internal static): Converts a generic type's IL
name to a filesystem-safe form by replacing the backtick arity with brace arity.

- *Parameters*: `string name` — the raw IL type name that may contain a backtick
  arity suffix (e.g. ``Dictionary`2``).
- *Returns*: `string` — the name with the backtick arity replaced by brace arity
  (e.g. ``Dictionary`2`` → `Dictionary{2}`). Returns the input unchanged
  when no backtick is present.
- *Note*: This method delegates to `TypeNameSimplifier.FlattenArity`.
- *Used by*: Both sub-emitters when constructing folder and file paths for generic
  types, so that ``List`1`` produces a filesystem path segment `List{1}` rather than
  embedding a backtick in the path.

**DotNetEmitter.BuildPropertyAccessors** (internal static): Builds the accessor
portion of a property signature.

- *Parameters*: `PropertyDefinition prop` — the property to build accessors for.
- *Returns*: `string` — the accessor string (e.g. `get; set;`, `get; init;`,
  `get; private set;`).
- *Algorithm*: Collects `get;` (when a getter exists) and `set;` or `init;` (when a
  setter exists) into a list. For the getter, a less-permissive-than-property accessor
  prefix is included; for the setter, the keyword is `init;` when the `SetMethod`
  return type carries a `RequiredModifierType` for
  `System.Runtime.CompilerServices.IsExternalInit` (the Mono.Cecil representation of a
  C# 9+ init-only setter), otherwise `set;`. An accessor prefix is included only when
  the accessor's declared accessibility is strictly less permissive than the property's
  declared accessibility.

**DotNetEmitter.IsRecordType** (internal static): Reports whether a type was declared with the
C# `record` or `record struct` keyword.

- *Parameters*: `TypeDefinition type`.
- *Returns*: `bool`.
- *Algorithm*: Interfaces and enums are never records. A value type is a record struct when it
  declares a compiler-synthesized `PrintMembers(StringBuilder)` method; a reference type is a
  record when it declares the compiler-synthesized `<Clone>$` method.

**DotNetEmitter.FormatParameterDefault** (internal static): Renders the default value of an
optional parameter as C#-like text, or `null` when there is none.

- *Parameters*: `ParameterDefinition parameter`.
- *Returns*: `string?` — the value text, or `null` for a non-optional parameter without a constant.
- *Default-value resolution order*:
  1. A metadata constant (`HasConstant`) is rendered by `FormatParameterConstant`.
  2. Otherwise, a parameter that is not optional has no default (`null`).
  3. Otherwise the parameter's attributes are scanned in order: `[DecimalConstant]` (five
     arguments; converted by bit pattern, rendered with the invariant culture and the `m` suffix,
     `1.25m`), `[DateTimeConstant]`
     (rendered as `new DateTime(ticks)`), then `[DefaultParameterValue]` (the argument, unwrapped
     from a boxed `CustomAttributeArgument` when needed, rendered by `FormatParameterConstant`).
  4. An optional parameter with none of these renders `default`.
- *Constant rendering* (`FormatParameterConstant`): a `null` constant renders `default` for a
  non-nullable value type and `null` for a reference type or `Nullable<T>`; an enum (or
  `Nullable<enum>`) renders `EnumType.Member` when a literal with the same underlying value
  exists and `(EnumType)n` otherwise; everything else uses `FormatConstantValue` with the declared
  parameter type, so a `long`, `float`, or `long?` default carries its literal suffix. Enum
  resolution uses `TryResolve` (see Error Handling). The cast comes from `EnumCast`, which
  parenthesizes a negative value (`(EnumType)(-n)`) so the result is valid C#; attribute arguments
  use the same helper.

**DotNetEmitter.WithDefault** (internal static): Appends `= value` to a rendered parameter
declaration (`bool indented` → `bool indented = true`) using `FormatParameterDefault`, or returns
the declaration unchanged when there is no default. Used by method and operator signatures only;
display names and file names never include defaults.

**DotNetEmitter.BuildGenericConstraints** (internal static): Builds the `where` clauses for a
method's generic parameters.

- *Parameters*: `IEnumerable<GenericParameter> parameters`, `string contextNamespace`.
- *Returns*: `string` — a leading-space clause per constrained parameter, or empty.
- *Algorithm*: For each parameter, constraint parts are emitted in C# order: one of `unmanaged`
  (an `IsUnmanagedAttribute` on the parameter or a constraint modreq), `struct` (not-nullable
  value type), `class` (reference type), or `notnull` (see below); then each type constraint
  simplified by `TypeNameSimplifier` (the implicit `System.ValueType` is skipped for `struct` and
  `unmanaged`); then `new()` unless `struct` or `unmanaged` already implies it; and last, as C# requires,
  the C# 13 anti-constraint `allows ref struct` when the parameter carries the `AllowByRefLike` flag
  (`0x0020` of `GenericParameterAttributes`, which Mono.Cecil does not name; private `AllowsByRefLike`).
  A parameter with no parts produces no clause.
- *notnull*: encoded only through nullable metadata. A parameter is `notnull` when it has no
  `class`, `struct`, `unmanaged`, or non-`System.Object` type constraint and its effective
  nullable annotation is `1`: its own `NullableAttribute` when present, otherwise the inherited
  `NullableContext` of its owning method or type. An unconstrained parameter in a nullable
  context carries an explicit annotation `2` and therefore renders no clause.

**DotNetEmitter.StripCustomModifiers** (internal static): Unwraps every Mono.Cecil `IModifierType`
(`RequiredModifierType`/`OptionalModifierType`) around a type reference and returns the modified
type. The compiler wraps the by-reference type of an `in` or `ref readonly` parameter or return of a
virtual, abstract, or interface member in `modreq(InAttribute)` (Cecil full name
`T& modreq(System.Runtime.InteropServices.InAttribute)`), an init-only setter's return in
`modreq(IsExternalInit)`, and a `volatile` field's type in `modreq(IsVolatile)`; none of these
modifiers is part of the C# surface, so every by-reference check looks through them first.

**DotNetEmitter.GetSignatureTypeName** (internal static): Returns a parameter type's `FullName` after
`StripCustomModifiers`. Signature comparisons — `HidesBaseMember`/`DeclaresHiddenMember` (`new`
detection), the inherited-members signature key, and `DotNetGenerator`'s base-method lookup for
`inheritdoc` — use it because a virtual base `M(in T)` is emitted as `T& modreq(InAttribute)` while a
non-virtual derived `new M(in T)` is plain `T&`, yet C# treats the two signatures as identical.

**DotNetEmitter.GetReturnRefKeyword** and **DotNetEmitter.GetRefKindKeyword** (internal static):
`GetReturnRefKeyword(MethodReturnType)` returns empty unless the return type, after
`StripCustomModifiers`, is a `ByReferenceType`; it then returns `"ref readonly "` when the return
value carries `IsReadOnlyAttribute` and `"ref "` otherwise. `GetRefKindKeyword(ParameterDefinition)`
returns empty unless the parameter type, after `StripCustomModifiers`, is a `ByReferenceType`; it then
returns `"out "` when `IsOut`, `"ref readonly "` when the parameter carries
`RequiresLocationAttribute`, `"in "` when `IsIn`, otherwise `"ref "`. A parameter declared `scoped` (C# 11) carries
`ScopedRefAttribute`, so `GetRefKindKeyword` puts `"scoped "` before the keyword, or returns it alone for a by-value
parameter (`scoped Span<int>`). A `params` parameter (`GetParamsKeyword` non-empty) is the exception: the compiler
marks a C# 13 `params` span implicitly scoped with the same `ScopedRefAttribute`, an explicit `params scoped` cannot be
told apart from it, and `scoped params` is not valid C# (CS9350), so `GetRefKindKeyword` omits `"scoped "` and the
parameter reads `params ReadOnlySpan<int>`. `BuildMethodId` ignores the attribute, so the documentation ID is
unchanged, as in the compiler's XML file. Because `FormatParameter`
(used by signatures, overview rows, and display names) and both sub-emitters' parameter tables use
`GetRefKindKeyword` and render the type through `TypeNameSimplifier`/`TypeLinkResolver` (which also
unwrap custom modifiers), the raw modifier text never reaches the output, and the display name that
drives headings and anchors reads `BeginContent(in ScopeEvent)` rather than `BeginContent(ScopeEvent& modreq(...))`.
`GetMemberTypeRefKeyword(IMemberDefinition)` applies `GetReturnRefKeyword` to the type that `GetMemberTypeRef`
returns: a method's return value, or a property's getter return value (a `ref` property has only a getter). For a
field it applies `GetFieldRefKeyword`: a C# 11 `ref` field of a `ref struct` has a `ByReferenceType` field type, and
the compiler marks a `ref readonly` field with `IsReadOnlyAttribute` on the field itself. It is empty for
constructors, events, and setter-only properties. `BuildPropertySignature`, `BuildFieldSignature` (after the other
field modifiers, so `readonly ref readonly int X` reads as in C#, where the first `readonly` is the field's
`IsInitOnly` flag), and the Type and Returns cells of the gradual-disclosure overview tables prefix it, because the type
renderers unwrap the by-reference type, so `public ref readonly int Value { get; }` and a `ref int` cell never read as
a plain `int`.

**DotNetEmitter.IsExtensionMethod** (internal static): Returns `true` for a static method that
carries `System.Runtime.CompilerServices.ExtensionAttribute`; signature builders use it to prefix
the first parameter with `this`.

**DotNetEmitter.CreateNullability**, **CreateMemberTypeNullability**, and
**ResolveNullableContext** (internal static): `CreateNullability(attributes, owner)` returns a
`NullabilityCursor` for one type position, combining that position's own `NullableAttribute` with
the owner's inherited context (`ResolveNullableContext`). `CreateMemberTypeNullability(member)`
selects the right attribute source for a member's primary type (method return parameter,
property, field, or event). `ResolveNullableContext(owner)` searches for the context byte in this
order: the method's own `NullableContextAttribute` (methods only), the declaring type, each
enclosing type outward, the module, and the assembly (defensive), defaulting to `0` (oblivious).
The byte meanings are `0` oblivious, `1` not annotated, `2` annotated; positions whose flag is
absent or `0` render without annotations. See `NullabilityCursor` and `TypeNameSimplifier` for how
the cursor is consumed one position at a time.

**DotNetEmitter.ToXmlDocTypeName** (internal static, two overloads): Converts a Mono.Cecil
type reference to an XML documentation ID string suitable for member-key lookup in
`XmlDocReader`.

- *`string cecilFullName` overload*: Purely textual. Strips generic arity markers
  (backtick + digit(s)) from type names and replaces angle-bracket generic
  instantiation notation (found in Cecil full-name representations) with XML-doc
  `{` / `}` type-parameter format; normalizes nested-type separators from `/` (Cecil)
  to `.` (XML-doc format); converts a trailing byref `&` to `@`. Retained for callers
  (and tests) that only have a `TypeReference.FullName` string available, but cannot
  correctly resolve a generic parameter (its `FullName` is just its source name, e.g.
  `"T"`, which carries no positional information).
- *`TypeReference typeRef` overload*: Operates on the live Cecil object graph.
  Recognizes `IModifierType` (drops the custom modifier and recurses into the modified type,
  because the C# compiler never encodes custom modifiers in XML documentation member IDs — an
  `in` parameter of a virtual method is documented as `T@`, not with its `modreq(InAttribute)`),
  `ByReferenceType` (recurses into the element type, appends `@`),
  `GenericParameter` (emits XML-doc positional notation — `` `N `` for a type's own
  generic parameter at position `N`, `` ``N `` for a generic method's own parameter),
  `GenericInstanceType` (converted by the private `BuildGenericInstanceXmlDocName`: recurses
  into each generic argument so a generic parameter nested inside one, e.g. the `T` in
  `List<T>`, is also resolved positionally, then attaches the arguments to the
  declaring-type segments that own them, as the compiler writes them — Cecil lists every
  argument of a constructed nested type in one flattened list on the innermost type
  (``Outer`1/Inner`1<A,B>``), while the XML-doc ID is ``Ns.Outer{A}.Inner{B}``; the chain
  is walked from `ElementType` through `DeclaringType` to the outermost type, its namespace
  written once, and each segment takes as many arguments as the `` `N `` arity suffix of its
  own name (`GetOwnTypeArity`), a segment of arity zero getting no braces
  (``Ns.Outer{A}.Plain``); a non-nested instantiation yields the same
  ``System.Collections.Generic.List{T}`` form as before, and when the segment arities do not
  add up to the argument count — metadata the compiler would not produce — the flattened
  ``Ns.Odd{A}`` form is returned instead of misattributing arguments), and `ArrayType`
  (recurses into the element type so a generic
  parameter used as an array element, e.g. `T[]`, is also resolved positionally;
  appends `[]` for a single-dimension array or `[0:,0:,...]`, one `0:` per
  dimension, for a multi-dimensional array); a `FunctionPointerType` is written as nothing at all,
  exactly as the C# compiler writes it to the XML documentation file (`M:T.Invoke(,,)`,
  `M:T.Store([],@,*,System.Int32)`, `M:T.op_Explicit(T)~`; the `=FUNC:` form belongs to Roslyn's IDE
  `DocumentationCommentId` API and never appears in the file), while the array, by-reference, and pointer
  decorations around it are kept; falls back to the string overload for
  any other type reference kind (and for the flattened generic-instance fallback). Preferred
  whenever the Cecil `TypeReference` is available (i.e. everywhere except the
  dedicated unit test exercising the string overload directly). Because the compiler keeps no part of a
  function pointer's signature, overloads that differ only in their function pointer types share one ID;
  `XmlDocReader` keeps the first entry for an ID, so both read the same documentation, as they do in the
  compiler's own file.
- *Used by*: `BuildMethodId`, `BuildPropertyId`, and `DotNetGenerator.BuildMethodIdFromReference`
  when constructing XML-doc member IDs for method/property lookups in `XmlDocReader`; every
  member-ID consumer (`CrefTargetResolver`, `DocumentationCoverageChecker`, the member page index,
  and inheritdoc chains) therefore matches the compiler's ID for a member whose parameter or
  conversion target is a constructed nested generic type, including every conversion operator
  of a type nested in a generic type.

#### Parameter, modifier, and accessor rendering

- `FormatParameter` is the single formatter for parameters (ref kind, `params`, nullability, name,
  default, extension `this`); signatures, delegate signatures, row names, and heading names all
  use it so they cannot drift apart. Headings use the type-only form; rows and signatures use
  names and defaults. Its optional `includeAttributes` (default `false`) writes the parameter's contract
  attributes inline before it (`[NotNullWhen(true)] out string? value`, see *Signature attributes*); only the
  signature builders set it (`BuildMethodSignature`, `BuildOperatorSignature`, the indexer's
  `BuildPropertyDeclaredName`, `BuildDelegateSignature`, and the signature form of
  `BuildExtensionDeclaration`), so headings, overview rows, and cref labels never show attributes. A
  function pointer type in any position (field, property, parameter, return,
  conversion target) is rendered by `TypeNameSimplifier` in C# syntax (`delegate* unmanaged[Cdecl]<int, int>`).
- `GetInheritanceModifiers` derives `virtual`, `override`, `sealed override`, `abstract`, and
  `abstract override` from the IL flags; instance interface members, ordinary static members,
  constructors, and final newslot virtuals (interface implementations) get none. `IsOverride` recognizes
  an override: a virtual method that reuses its base slot (not `newslot`), or a C# 9 covariant-return
  override, which needs a new slot and so carries `PreserveBaseOverridesAttribute` and an explicit
  `.override` of the base-class method (an `.override` of an interface method is an interface
  implementation). A covariant override therefore reads `public override Dog Clone()`, never
  `public new virtual Dog Clone()`. An override marked `final` is `sealed override`, also in a sealed
  type: the compiler sets `final` only for a source `sealed override`. A C# 11 static abstract or static
  virtual interface member gets ` abstract` or ` virtual` after `static`
  (`public static abstract TSelf Create()`), also on operators (`BuildOperatorSignature`:
  `public static abstract TSelf operator +(TSelf left, TSelf right)`,
  `public static abstract implicit operator TSelf(int value)`).
- `HidesBaseMember` mirrors compiler warning CS0108 (an override, by `IsOverride`, never hides): a non-override method
  (same name and parameter types), property, or event with the same name as an accessible member in the resolved
  base-class chain is rendered with `new`. Unresolvable base types are skipped. Static events render `static` from their
  add/remove accessor. `BuildFieldSignature` also calls the `FieldDefinition` overload of `HidesBaseMember`, so fields
  and constants that hide an accessible base member render `new` (for example `public new static int Prot`);
  compiler-generated backing fields, enum value fields, and special-name fields never do. The remaining limits are the
  irreducible ones listed under "Irreducible limits" below.
- `GetAccessibilityPrefix` yields a marker such as `protected` for non-public members in
  overview rows. It deliberately omits `virtual`/`override`; those appear in the signature.
- `BuildMemberSignature` and `BuildPropertyAccessors` take an `ApiVisibility` (default `All`) and
  omit accessors not visible at that tier (private/internal setters at the public tier). The accessors of an
  explicit interface implementation, private in metadata, are always shown, because the implementation is only
  documented at a tier where its interface member is visible (`int IFoo.Level { get; set; }` at `Public`).

#### Inherited members, record constructors and inheritdoc placeholders

`CollectInheritedMembers` walks a type's base chain (or base interfaces for an interface) with
`TryResolve` and returns one group per declaring type, each with the `Owner` that names that type (see
Inherited Members below). It skips constructors, operators, `Finalize`,
the members the compiler synthesized for a base record other than its `Deconstruct` (private
`IsHiddenInheritedRecordMember`, which tests `CompilerGeneratedAttribute` rather than the member name; its
`Deconstruct` stays listed, because it is callable on the derived record), members invisible at the active tier,
obsolete members when not requested, and
members overridden or hidden by a more-derived type (matched by name and parameter types). In practice the
record rule hides the base's listed `Equals(Base)`: the derived record's sealed override is missed by the
signature match when the base is a constructed generic record (`Equals(ListedPair<int>)` against
`Equals(ListedPair<T>)`). The synthesized overrides a derived record redeclares (`ToString`, `GetHashCode`,
`PrintMembers`, `EqualityContract`, `Equals(Base)`) fall to the signature match, and a user-declared member of a
base record, such as an `Equals(string)`, `PrintMembers(StringBuilder, int)`, or `ToString(string)` overload or a
`sealed override ToString()` that stops the derived record from synthesizing its own, is listed like any other
inherited member. Implicit roots
(`Object`, `ValueType`, `Enum`, `MulticastDelegate`) are not listed. A base that cannot be resolved produces
an unresolved group, rendered as a note that names `--reference-paths`. The rows are written by both
emitters as an "Inherited Members" section; they never enter `MemberPageIndex`, `CrefLinkIndices`, or
documentation coverage, and the declaring type's link never adds to the External Types table.

`IsRecordPrimaryConstructor` identifies a record's parameterized instance constructor by the `Deconstruct` the
compiler synthesizes for every positional record: the record must itself declare (not inherit) an instance
`Deconstruct` carrying `CompilerGeneratedAttribute` whose parameters are all `out` and match the constructor's
parameters in count, order, name, and type (private `IsPositionalDeconstructOf`; an `in` constructor parameter is
compared by its element type). The compiler marks this method for record classes and record structs, base and
derived alike, so the primary constructor of a derived positional record (`Point3(int X, int Y, int Z) : Point(X, Y)`)
qualifies. A hand-written constructor of a non-positional record derived from a positional one
(`record Derived : Base { public Derived(int X) : base(X) { } }`) does not, although its parameter names match
inherited properties, because `Derived` declares no `Deconstruct` of its own; a hand-written `Deconstruct` carries no
`CompilerGeneratedAttribute`, and the copy constructor has no matching `Deconstruct`. A positional record whose
author declares the exact `Deconstruct` the compiler would synthesize gets none synthesized, so its primary
constructor is not recognized and keeps the copied summary. `GetMemberSummary` replaces the summary of a
recognized primary constructor, when identical to the type summary, with
"Initializes a new instance of the `{Type}` record." (`record struct` for structs). Other constructor
summaries are kept. When a member has no summary of its own and `IsImplicitDefaultConstructor` is `true`,
`GetMemberSummary` returns "Initializes a new instance of the `{Type}` class with default values." (`record`
for a record class), built by the private `BuildImplicitConstructorSummary` from `BuildTypeDisplayName` (so a
generic type reads `Cache<T>`). Abstract classes, whose generated constructor is `protected`, use the same
sentence. Every overview row, member page, and single-file section takes constructor summaries from
`GetMemberSummary`, so both emitters show the sentence. Without symbols, and for an undocumented hand-written
constructor, the summary stays empty and the emitters show the no-description placeholder.
`GetEffectiveSummary`/`GetEffectiveSummaryMarkdown` of `XmlDocReader` supply the text
"Inherits documentation from base member." for a member with an unresolved bare `<inheritdoc/>`.

#### Record synthesized members

The C# compiler marks every member it synthesizes for a record with `CompilerGeneratedAttribute`, which
otherwise hides a member. `IsListedRecordSynthesizedMember` (private `GetListedRecordMember`) keeps four of them
because callers use them by name: the instance `Deconstruct` of a positional record, the `Equals` whose single
parameter is the record itself (private `IsSelfTypedParameter`, which compares the parameter's element type with
the declaring type, so a generic record's `Equals(ListedPair<T>)` qualifies), and the static `op_Equality` and
`op_Inequality`. Only compiler-generated members of a type `IsRecordType` accepts qualify. Hidden by rule:
`<Clone>$` (an unspeakable name), the copy constructor (used only by `with` expressions), `EqualityContract` and
`PrintMembers` (protected hooks of the record pattern C# code never calls), the `ToString`, `GetHashCode`, and
`Equals(object)` overrides (the contract of the `System.Object` members), and a derived record's `Equals(Base)`
override (its parameter is the base record). A user-declared member of any of these names is not
compiler-generated and is listed as usual. In a derived record's Inherited Members the same rule applies (see
*Inherited members* above). The listed members keep their attribute, so
`DocumentationCoverageChecker` never reports them. When such a member has no documentation (C# offers no place
for it), `GetMemberSummary` describes it with the private `BuildRecordMemberSummary`: "Deconstructs the `{Type}`
record into its positional parameters.", "Returns whether this `{Type}` record and `other` have equal values.",
"Returns whether two `{Type}` records have equal values." and "… have different values." (`record struct` and
`record structs` for a record struct; `BuildTypeDisplayName` in a code span). The record's operators go to the
operators page like any other operator.

Their parameters have no documentation either, so both Parameters table renderings (see
*DotNetEmitterGradualDisclosure* and *DotNetEmitterSingleFile*) take every parameter description from the internal
`GetParameterDescription(member, parameter, paramDocs)`, in this order: the member's own `<param>` text (only a
user-declared member can carry one, so a user-declared `Deconstruct` overload keeps its documentation), else the
standard sentence of the private `BuildRecordParameterDescription`, else the no-description placeholder. The
sentences are "When this method returns, contains the value of the `{Name}` property." for each `out` parameter of
the synthesized `Deconstruct` (the compiler names it after the positional parameter, which is also the name of
the backing member); "The `{Type}` record to compare with this record." for `Equals(T)`; and "The first `{Type}`
record to compare." and "The second …" for the `left` and `right` parameters of `==` and `!=` (by position;
`record struct` for a record struct). The private `IsFieldBacked` walks the inheritance chain from the record
(base types through `TryResolve`) to the nearest type declaring a property or field of the parameter's name and
writes `field` instead of `property` when that member is a field (C# accepts a user-declared field as the backing
member); a property's compiler-generated backing field has an unspeakable name and never matches, and an
unresolvable base type ends the walk with the `property` wording. The record's primary-constructor `<param>` text
is deliberately not reused: it describes a constructor input rather than an output, and the standard sentence
keeps the output independent of whether the record documents its parameters. `DocumentationCoverageChecker`
never inspects `<param>` entries, so these descriptions can never affect `--enforce-docs`.

#### C# 14 extension blocks

The helper file `DotNetExtensionBlocks.cs` belongs to this unit. It holds the record `ExtensionBlock`
(the declaring static class, the compiler's grouping type, the block's marker type, the marker method,
and the block's documentable members) and the class `DotNetExtensionBlocks`, which recognizes the
extension blocks of a module.

*Metadata shape*: for every `extension<T>(Receiver r) { ... }` block the compiler emits, nested in the
static class, a special-name sealed *grouping* type with `[Extension]` (`<G>$hash`, its type parameters
renamed `$T0`, `$T1`, …, one grouping type per erased receiver type), which declares body-less *skeleton*
members (methods, properties, accessors, and operators) that each carry
`System.Runtime.CompilerServices.ExtensionMarkerAttribute("<M>$hash")`; and, nested in the grouping type, one
special-name static *marker* type per block (`<M>$hash`), which re-declares the block's type parameters with
their source names and constraints and has a single static `<Extension>$` method whose only parameter is the
receiver (its name is empty when unnamed; it carries the `ref` kind, nullability, and attributes). Blocks
with an identical declaration share one marker type, and so one sub-section on the page and one documentation
entry holding every block's `<summary>` and `<remarks>`, which `XmlDocReader` joins in declaration order (see
*XmlDocReader*, "Repeated documentation elements"). The static class holds one static *implementation*
method per skeleton method or accessor, with the block's type parameters first and, for an instance member,
the receiver as first parameter; no attribute links it to its skeleton. The XML documentation file holds the
author's documentation under the skeleton IDs (`P:E.<G>$hash.Count`), the block's under the marker type's ID,
and an `<inheritdoc cref>` to the skeleton under each implementation ID.

*Detection* (`DotNetExtensionBlocks.For(module)`, cached per module in a `ConditionalWeakTable` and built
once under a lock): a grouping type is a nested, special-name, sealed type with `ExtensionAttribute`
that contains at least one marker type; a marker type is a nested, special-name, abstract and sealed type
with exactly one static `<Extension>$` method of one parameter. A grouping type's properties and non-accessor
methods are assigned to the marker their `ExtensionMarkerAttribute` names (matched by full name, because the
specification's `ExtensionMarkerNameAttribute` is not what compilers emit, and assemblies for older
frameworks embed an internal copy). The `<G>$`/`<M>$` name prefixes are never relied on. Each container's
blocks are ordered by their declaration text (ordinal) and then marker name. `ForContainer(type)` answers
`null` at once for every type that is not a top-level static class, and `FindBlock(member)` first checks
that the declaring type is nested and special-name, so the per-member hot paths stay cheap.

*Implementation IDs* (`BuildImplementationId`): from a skeleton with `m` own type parameters in a block of
`n`, the implementation ID is `M:{Container}.{name}[``(n+m)][({receiver,}{parameters})][~{ReturnType}]`, where
every block type-parameter position `` `k `` becomes ``` ``k ```, every member position ``` ``k ``` becomes
``` ``(k+n) ```, and the receiver (from the marker method, instance members only) is written the same way. A
conversion operator gets the `~{ReturnType}` suffix `BuildMethodId` writes, rewritten the same way; C# 14
compilers reject conversion operators in extension blocks (CS9282), so the suffix is defensive and keeps the rule
aligned with `BuildMethodId`. Matching that ID against
the container's static methods links each member to its implementations (`GetImplementations`, the getter and
setter for a property) and marks them (`IsImplementation`). An implementation that matches nothing stays an
ordinary method, and a skeleton without an implementation is still documented, so an unexpected compiler
output degrades to the previous behavior.

*Rebinding*: a generic block's skeleton signatures refer to the grouping type's `$T0` parameters, which two
blocks (`extension<T>(IEnumerable<T>)` and `extension<TItem>(IEnumerable<TItem>)`) share under different source
names. During the analysis, each skeleton's return, parameter, property, and method-constraint types are
rebuilt with the grouping's parameters replaced by the marker type's parameter at the same position (new
`GenericInstanceType`, array, by-reference, pointer, and modifier references; shared references are never
changed). Positions are kept, so every documentation ID is unchanged, and every existing signature builder
then renders the block's own names (`Func<T, TResult>`, `TItem?`). This is the only change ApiMark makes to a
loaded module; it touches only skeleton members, which nothing else renders, and `DotNetGenerator.Parse`
runs the analysis right after reading the assembly so no consumer reads a skeleton signature before it.

*Emitter helpers*:

- `GetCandidateMembers` leaves out the implementation methods; `GetExtensionCandidateMembers` lists the
  members of all blocks of a type and `GetVisibleExtensionBlocks` the blocks with members passing
  `ShouldIncludeMember` (the shared tier rule, so an `internal` extension member appears only at `All`).
  The page writers, the cref-link index, the name registry, and the coverage checker take the union of both
  enumerations.
- `TryGetExtensionBlock`, `GetDocumentingType` (the static class for an extension member), and
  `GetTopLevelNamespace` let every name, label, and coverage entry name the static class, never the grouping
  type; `BuildParameterTypeList` and `BuildMethodRowName` simplify type names against the documenting type's
  namespace.
- `BuildExtensionDeclaration` writes `extension<T>(List<T> list) where T : class` (constraints optional) from
  the marker type and method through `FormatParameter` and `BuildGenericConstraints`;
  `BuildExtensionReceiverDisplay` writes the cref-style receiver `extension<T>(IEnumerable<T>)`,
  `extension(ref int)`, `extension(string?)`.
- `BuildMethodDisplayName` and `GetMemberDisplayName` prefix an extension member with its receiver
  (`extension(ExtensionReceiver).Add(int)`, `extension(ExtensionReceiver).Doubled`), so headings, both anchor
  allocators, cref labels, and coverage reports agree with the compiler's own naming; `GetMethodGroupName`
  (an overload page's H1) has no prefix. `GetMemberRowName` writes a block's member row without the receiver
  and marks a static non-operator member `static` (`static Create(int value)`, `static Empty`).
- `BuildMemberSignature` wraps an extension member's declaration in its block
  (`extension(ExtensionReceiver receiver)\n{\n    public int Doubled { get; }\n}`); `HidesBaseMember` never
  reports `new` for a member of a grouping type.
- `BuildMemberTypeParameterRows` returns the block's type parameters (documented by the block's
  `<typeparam>`) before a method's own; `GetExtensionReceiverBlock` and `BuildReceiverRow` give the Receiver
  table (name, type with `ref` kind, block `<param>` text) of an instance member of a block with a named
  receiver.
- `IsCompilerGenerated(TypeDefinition)` also accepts the grouping and marker types by structure
  (`DotNetExtensionBlocks.IsExtensionArtifact`), so they stay hidden even without their unspeakable names.

Classic `this`-parameter extension methods take none of these paths and are rendered as before.

#### Signature attributes

The helper file `DotNetSignatureAttributes.cs` belongs to this unit. Its static class
`DotNetSignatureAttributes` decides which attributes are part of a caller's contract and writes them in C#
syntax; `BuildTypeSignature`, `BuildDelegateSignature`, `BuildMemberSignature`, and `FormatParameter` call it,
so the gradual-disclosure and single-file emitters show the same attributes without emitter-specific code.

*Show/hide rule* (`IsShown`): an attribute is shown when its type's full name is on the allow-list, whatever
assembly defines it (so a polyfill is shown too):

- `System.AttributeUsageAttribute` and `System.Runtime.InteropServices.LibraryImportAttribute`;
- the nullable-analysis attributes of `System.Diagnostics.CodeAnalysis`: `AllowNull`, `DisallowNull`,
  `MaybeNull`, `NotNull`, `MaybeNullWhen`, `NotNullWhen`, `NotNullIfNotNull`, `DoesNotReturn`,
  `DoesNotReturnIf`, `MemberNotNull`, and `MemberNotNullWhen`;
- the caller-information attributes of `System.Runtime.CompilerServices`: `CallerMemberName`,
  `CallerFilePath`, `CallerLineNumber`, and `CallerArgumentExpression`;
- `System.Diagnostics.CodeAnalysis.ExperimentalAttribute` and `System.ComponentModel.EditorBrowsableAttribute`.

An attribute is also shown when its type (the open type of a generic attribute) is a `TypeDefinition` of the
documented module, public at every nesting level (`IsTypeVisibleAtTier` at `Public`), not compiler-generated
(`IsCompilerGenerated`), and declared outside the `System`, `System.*`, and `Microsoft.CodeAnalysis*`
namespaces; the namespace guard keeps public polyfills of compiler attributes (`RequiredMemberAttribute`,
`NullableAttribute`) and embedded attributes hidden. Cecil reads a type of the module itself as its
definition, so the rule resolves no assembly. Every other attribute is hidden. `[Flags]`, `[Obsolete]`, and
`[SetsRequiredMembers]` are neither allow-listed nor assembly-defined, so the lines this unit already writes
for them are never repeated.

*DllImport*: the C# compiler stores `[DllImport]` as P/Invoke metadata, not as an attribute.
`BuildDllImport` rebuilds it from `MethodDefinition.PInvokeInfo` for a method with `IsPInvokeImpl`: the
library always, then in fixed order only the settings that differ from the C# defaults - `EntryPoint`
(when it is not the method name), `CharSet` (`Ansi`, `Unicode`, or `Auto`; not specified is the default),
`CallingConvention` (when not `Winapi`), `ExactSpelling = true`, `PreserveSig = false` (when
`IsPreserveSig` is false), `SetLastError = true`, and `BestFitMapping` and `ThrowOnUnmappableChar` (when
explicitly enabled or disabled). A method that carries `[LibraryImport]` gets no `[DllImport]` line: the
source generator may implement it as a P/Invoke with `ExactSpelling = true`, which is an implementation
detail, and the `[LibraryImport]` line states the contract the author wrote.

*Moved property attributes*: C# writes `[MaybeNull]`, `[NotNull]`, `[AllowNull]`, and `[DisallowNull]` on a
property, but the compiler emits `MaybeNull` and `NotNull` only on the getter's return value and
`AllowNull` and `DisallowNull` only on the setter's `value` parameter. `FormatMovedPropertyAttributes`
takes exactly these four from the accessors and shows them on the property, where the source writes them.

*Formatting* (`TryFormatAttribute`): the name is the simplified type name (`TypeNameSimplifier`) without the
`Attribute` suffix, keeping generic arguments (`NotNullWhen`, `Tagged<int>`). Arguments come in C# order:
constructor arguments, then named properties, then named fields (`Name = value`). Each argument is written
by its shape (`FormatArgument`):

| Shape | Output |
| --- | --- |
| boxed `object` argument | the value it holds, formatted by its own type |
| `null` | `null` |
| `System.Type` | `typeof(List<int>)`, `typeof(List<int>[])`; an open generic as `typeof(Dictionary<,>)` |
| array | `new int[] { 1, 2 }`; empty as `new int[0]` |
| enum value with a member | `EditorBrowsableState.Never` (`EnumLiteral`) |
| `[Flags]` enum value without a member | `AttributeTargets.Method \| AttributeTargets.Property` |
| enum value that no member or combination names | `(ShapeKind)7`; negative as `(ShapeKind)(-1)` |
| other primitive or string | `FormatConstantValue` (escaped strings and chars, `true`/`false`, `5L`, `1.5f`) |

A flags value is covered by members largest value first, each only when all its bits are still uncovered,
and the taken members are listed in ascending value order; a value the members cannot cover exactly is
written as a cast.

*Placement*: per declaration the lines are `[Obsolete(...)]`, `[Flags]` (enums), the rebuilt
`[DllImport(...)]`, the shown attributes in metadata (source) order one per line, the moved property
attributes, the `[return: ...]` lines (methods, operators, and a delegate's `Invoke`), `[SetsRequiredMembers]`
(constructors), and then the declaration. Parameter attributes are written inline as `[A, B] ` before the
`this`, `scoped`, ref, and `params` keywords (`FormatParameter` with `includeAttributes`). An extension member's
attribute lines are indented with it inside its block. Attributes appear only in signature blocks: headings,
overview rows, cref labels, and the extension receiver display call `FormatParameter` without
`includeAttributes`.

*Out of scope*: other accessor-level attributes (such as `[return: ...]` on a getter or attributes on
`add`/`remove`) and `[field: ...]` targets are not shown, to keep the output compact.

### Error Handling

`DotNetEmitter.Emit` throws `ArgumentNullException` when any of `factory`, `config`, or
`context` is null. All other exceptions (Mono.Cecil I/O errors, XmlDocReader errors)
propagate unchanged to the caller. Both the `AssemblyDefinition` and the
`IAssemblyResolver` are always disposed together, via nested `using` blocks, regardless
of success or failure — see the known single-use limitation noted under
**DotNetEmitter.Emit** above.

Signature rendering is deliberately tolerant of incomplete metadata and never throws for it:

- `TryResolve` wraps `TypeReference.Resolve()` and returns `null` when Mono.Cecil raises
  `AssemblyResolutionException` (for example an enum or `Nullable<T>` argument type that lives in
  an assembly not supplied via `ReferencePaths`). Default-value rendering then treats the type as
  a non-enum and renders the raw underlying constant instead of `EnumType.Member`. `TryResolve` and
  `TryResolveImplementedMethod` go through `TryResolveReference`, which records each assembly that
  failed to load (`UnresolvableAssemblies`, a weak table keyed by the referencing module, holding a
  thread-safe set of assembly full names) and answers a later reference into that assembly with
  `null` at once. The visibility rule resolves the interface of every explicit implementation on
  every call, so without the record a missing interface assembly cost a file-system probe and an
  exception per member and per call. A type forwarded to a missing assembly is still looked up each
  time, because only the missing target assembly is recorded, never the forwarding one.
- A malformed `[DecimalConstant]` attribute (overflowing, wrongly typed, or out-of-range scale
  arguments) renders the default marker `default` rather than throwing.
- A delegate with no `Invoke` method renders as `public delegate void Name()`.
- `IsImplicitDefaultConstructor` tolerates `AssemblyResolutionException` in the same way (see the
  classification helpers above).
- The extension-block analysis never throws for an unexpected shape: a grouping type without a
  marker type, a marker type without exactly one `<Extension>$` method, a skeleton whose marker name
  matches no marker, and an implementation that matches no skeleton are all left as they are, so the
  affected members are documented as before.
- An attribute whose arguments cannot be decoded is left out of the signature
  (`DotNetSignatureAttributes.TryFormatAttribute`): decoding an enum argument needs the enum's
  assembly, and when it is missing Mono.Cecil either raises `AssemblyResolutionException`, which is caught,
  or leaves `CustomAttribute.IsResolved` false. A shown attribute with wrong or missing arguments would
  misstate the contract.

### Dependencies

- **IApiEmitter** — DotNetEmitter implements this interface from ApiMarkCore.
- **EmitConfig** — DotNetEmitter reads `Format` to select the sub-emitter; `HeadingDepth` is consumed by
  `DotNetEmitterSingleFile` to offset all heading levels and is not used by `DotNetEmitterGradualDisclosure`, which
  writes separate files each beginning at H1.
- **IMarkdownWriterFactory** — received through `Emit`; forwarded to sub-emitters.
- **DotNetAstModel** — held by reference; passed to sub-emitters.
- **DotNetEmitterGradualDisclosure** — sub-emitter created and called by Emit.
- **DotNetEmitterSingleFile** — sub-emitter created and called by Emit.
- **TypeNameSimplifier** — used by `BuildTypeSignature` and related signature-builder
  helpers to produce idiomatic C# type names; `DotNetEmitter.FlattenArity` delegates
  to `TypeNameSimplifier.FlattenArity` for file-system-safe generic type name segments.
- **MarkdownEscaper** (ApiMarkCore) — `EscapeCompact`, the escaping rule `EscapeMarkdownHeading` delegates to.
- **Mono.Cecil** — DotNetEmitter uses Mono.Cecil types (`TypeDefinition`, `MethodDefinition`,
  `PropertyDefinition`, `FieldDefinition`, `EventDefinition`, `TypeReference`, `RequiredModifierType`)
  directly in the signatures and bodies of its static helper methods (signature builders,
  XML-doc ID builders, nullable annotation helpers, and member classification helpers), and
  `CustomAttribute` (constructor arguments and named properties and fields), `CustomAttributeArgument`,
  `MethodReturnType`, and `PInvokeInfo` in `DotNetSignatureAttributes`. See
  the OTS Mono.Cecil integration design (`docs/design/ots/mono-cecil.md`).

### Callers

- **DotNetGenerator.Parse** — constructs a DotNetEmitter wrapping the parsed
  DotNetAstModel and returns it to the caller as an IApiEmitter. It runs
  `DotNetExtensionBlocks.For` on the main module right after reading the assembly.
  During Parse,
  DotNetGenerator also calls four static helpers on DotNetEmitter directly:
  `IsNamespaceDocCarrier` (to identify NamespaceDoc carrier types for exclusion
  and namespace description extraction), `IsCompilerGenerated` (to exclude
  compiler-generated types from the visible type list), `IsObsolete` (to filter
  obsolete types when `IncludeObsolete` is false), and `BuildTypeId` (to construct
  the XML-doc member ID for each NamespaceDoc carrier's summary lookup).
- **DotNetEmitterGradualDisclosure** — holds a `_emitter` reference and calls
  shared static helpers (`BuildTypeSignature`, `GetNamespaceFolderPath`,
  `GetMemberDisplayName`, `FlattenArity`, `GetCandidateMembers`, and others)
  throughout gradual-disclosure emission; `GetCandidateMembers` is called
  directly by `BuildMemberPageIndex` to obtain the same structurally eligible
  member superset used by `GetVisibleMembers`.
- **DotNetEmitterSingleFile** — holds a `_emitter` reference and calls shared
  static helpers (`BuildTypeSignature`, `GetNamespaceFolderPath`,
  `GetMemberDisplayName`, and others) throughout single-file emission.
- **TypeLinkResolver** — calls the static helper `GetNamespaceFolderPath` to
  compute documentation folder paths for intra-assembly type links.
- **ApiMarkTask** — calls `Emit` on the returned IApiEmitter.
- **Program** — calls `Emit` on the returned IApiEmitter.

### External Interfaces

DotNetEmitter implements `IApiEmitter` (from `ApiMark.Core`), which exposes a single
`Emit(IMarkdownWriterFactory, EmitConfig, IContext)` method. This contract is the integration
point between the language-agnostic Core pipeline and the .NET-specific emission logic.
See the ApiMarkCore system design for the full `IApiEmitter` contract.

### Inherited Members, `new`, and Constraints

Inherited members are listed per base type, nearest first, at the configured tier: `Public` lists
public members, `PublicAndProtected` adds protected and protected internal members, and `All` lists every
non-private member (private members are never inherited). Overridden or hidden members are listed only at the
most-derived declaring type. A base type of the documented assembly is linked only when `IsTypeDocumented` is true (a
top-level type the generator listed in `ByNamespace`, or a visible nested type of a documented type); otherwise the
heading is a code span. Reading the generator's page list, rather than re-deriving a visibility rule, keeps out every
top-level type without a page: compiler-generated (left out like a nested one), obsolete while obsolete APIs are not
included, or excluded by a pattern. A base type of another assembly is left to `TypeLinkResolver`, which links it
only into the mapped documentation of its assembly. Each `InheritedMemberGroup` records its `Owner`, the type whose
metadata names the base type (the class whose base class it is, updated at every step of the base-class walk, or the
interface whose interface list holds it), and `CreateInheritedDeclaringTypeNullability` reads the type arguments'
nullable flags from that owner with `CreateBaseTypeNullability` or `CreateInterfaceNullability`, so a heading shows
`Base<string?>` as declared, also for a base of a base that only an intermediate class names.

The `new` modifier is recovered from the compiler's hiding rule (CS0108) for fields, constants,
properties, events, and methods: a method hides base methods with identical parameter types and any base
non-method of the same name; other members hide any accessible base member of the same name.
Generic constraints are rebuilt from metadata flags and attributes (`notnull`, `unmanaged`, `struct`, `class`,
`class?`, type constraints with their nullable annotation, `new()`, `allows ref struct`).

**Irreducible limits** (metadata does not record the source construct; the emitter prefers a missing
modifier over a wrong one):

- `new` on a member that hides nothing observable is not recorded, so it cannot be reproduced; and a hiding
  member whose base type cannot be resolved (missing reference assembly) is rendered without `new`.
- `internal` and `private protected` base members of another assembly are treated as inaccessible.
- A method that differs from a base method only by generic arity or modifiers (`ref` vs `out`) is matched by
  parameter-type full names only.
- `notnull` is inferred from a nullable annotation of 1 on an otherwise unconstrained parameter, so code
  compiled in a nullable-oblivious context loses it; `default` constraints on overrides and
  explicit-interface-implementation constraints are not rendered.
- Default interface method nuances (sealed or re-abstracted members) are not distinguished.
