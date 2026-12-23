## DotNetGenerator

![DotNetGenerator Structure](ApiMarkDotNetView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

DotNetGenerator implements IApiGenerator for C#/.NET assemblies. It reads a
compiled .dll assembly via Mono.Cecil and pairs its type and member metadata with
documentation from the associated XML documentation file. It applies visibility
filtering, builds an inheritance chain for `<inheritdoc />` resolution, and
constructs a `DotNetAstModel` wrapped in a `DotNetEmitter` — which is responsible
for format selection and Markdown writing. The split across implementation units is:

- **DotNetGenerator.cs** — thin `IApiGenerator` that parses the assembly and
  returns a `DotNetEmitter`. Also defines the `ApiVisibility` enum and the
  `DotNetGeneratorOptions` configuration value object alongside the generator
  they configure.
- **DotNetAstModel.cs** — `DotNetAstModel` data class holding all parsed
  namespace and type data, plus the context records used during page generation.
  See DotNetAstModel Design for full details.
- **DotNetEmitter.cs** — `IApiEmitter` dispatcher and shared helper methods
  (signature builders, visibility filters, XML-doc extractors).
- **DotNetEmitterGradualDisclosure.cs** — all gradual-disclosure page writers
  (namespace, type, member, operator, and external-types pages).
- **DotNetEmitterSingleFile.cs** — all single-file page writers.
- **TypeLinkResolver.cs** — resolves Mono.Cecil type references to Markdown link
  text for use in table cells. Also defines the `ExternalTypeInfo` internal record
  that is produced and consumed by the resolver.
  See TypeLinkResolver Design for full details.
- **TypeNameSimplifier.cs** — simplifies CLR type names into idiomatic C# display
  text. See TypeNameSimplifier Design for full details.
- **XmlDocReader.cs** — reads and indexes the XML documentation file for indexed
  per-member lookups. See XmlDocReader Design for full details.
- **ExternalXmlDocResolver.cs** — locates and lazily parses the XML documentation
  files of externally referenced assemblies for cross-assembly `<inheritdoc />`
  resolution. See ExternalXmlDocResolver Design for full details.
- **CrefTargetResolver.cs** — indexes every type and member declared in the
  assembly, keyed by XML-doc identifier, so a raw `cref` attribute string can be
  resolved to the Mono.Cecil symbol it names. See CrefTargetResolver Design for
  full details.
- **DocumentationCoverageChecker.cs** — checks parsed types and members against
  the configured documentation-coverage enforcement level, reporting
  undocumented items. See DocumentationCoverageChecker Design for full details.

### Data Model

**DotNetGeneratorOptions**: Configuration value object passed to the DotNetGenerator
constructor. All properties must be set before the constructor is called.

**DotNetGeneratorOptions.AssemblyPath**: `string` — absolute or relative path to
the compiled .NET assembly (.dll) to document.

**DotNetGeneratorOptions.XmlDocPath**: `string` — path to the XML documentation
file produced by the C# compiler alongside the assembly. Must exist on disk;
DotNetGenerator throws `FileNotFoundException` if absent.

**DotNetGeneratorOptions.Visibility**: `ApiVisibility` enum — controls which members
are included in the output. Values: `Public` (public members only),
`PublicAndProtected` (public and protected members), `All` (all members regardless
of access modifier). Defaults to `PublicAndProtected`. An explicit interface implementation is
included when the interface member it implements is visible at the tier (see the shared
`DotNetEmitter.IsMemberVisibleAtTier` rule in *DotNetEmitter Design*).

**DotNetGeneratorOptions.ExternalLinks**: `IReadOnlyDictionary<string, string>` — maps an
external assembly name to the relative path or http(s) URL of its API documentation root.

**DotNetGeneratorOptions.IncludeObsolete**: `bool` — when false, types and members marked
with `[Obsolete]` are excluded from the output.

**DotNetGeneratorOptions.ExcludePatterns**: `IReadOnlyList<string>` — wildcard
(`*`) patterns identifying namespaces and types to exclude from the output.
Defaults to an empty list. Each pattern is matched (case-sensitive, ordinal)
against a candidate type's full namespace-qualified name and its containing
namespace; a match on either excludes the type.

**DotNetGeneratorOptions.EnforceDocsVisibility**: `ApiVisibility?` — nullable
enforcement visibility tier for documentation-coverage checking. Defaults to
`null` (enforcement disabled). Independent of `Visibility`; the enforcement
tier may differ from the emission tier. Used as the fallback tier when the
caller invokes `CheckDocumentationCoverage(string? enforceTier)` after `Parse`
without supplying an explicit `enforceTier` argument.

**DotNetGeneratorOptions.ReferencePaths**: `IReadOnlyList<string>` — paths to
referenced assembly DLLs (e.g. NuGet package assemblies) used to resolve
cross-assembly `<inheritdoc />` targets. Defaults to an empty list (no
cross-assembly resolution — the historical behavior). Each entry's containing
directory seeds a Mono.Cecil assembly-resolution search directory, and each
entry's own XML documentation file is consulted, via `ExternalXmlDocResolver`,
as a fallback when an `<inheritdoc />` element cannot be resolved from the
assembly currently being documented.

**DotNetGeneratorOptions.LibraryDescription**: `string?` — optional description
for the library, emitted as an introductory paragraph in `api.md`. Defaults to
`null` (no override). When set to a non-null, non-empty, non-whitespace-only
value, it takes precedence over the assembly's compiled
`AssemblyDescriptionAttribute`; the attribute is used as a fallback only when
this option is `null`, empty, or consists only of whitespace. `Parse` threads
this value unchanged into `DotNetAstModel.Options`; the actual
override-with-fallback resolution is performed by
`DotNetEmitter.GetAssemblyDescription`, called from both
`DotNetEmitterSingleFile` and `DotNetEmitterGradualDisclosure` (see their
respective designs).

**DotNetGeneratorOptions.NamespaceDocs**: `IReadOnlyDictionary<string, string>` —
Markdown namespace texts keyed by namespace name (ordinal), an alternative to a
`NamespaceDoc` class for each namespace. Defaults to empty. A blank text counts as no
text. See *Namespace doc files* below.

**ExternalTypeInfo**: See `TypeLinkResolver` design for the `ExternalTypeInfo` data record.

**DotNetAstModel** (internal sealed class): Holds all pre-parsed assembly data
bridging the parse and emit phases. See DotNetAstModel Design for the full
list of properties and context records.

### Key Methods

**DotNetGenerator constructor**: Accepts and stores a DotNetGeneratorOptions
instance for use during Parse.

- *Parameters*: `DotNetGeneratorOptions options` — fully populated options object.
- *Preconditions*: `options` must not be null.
- *Postconditions*: The generator instance is ready to call Parse.

**DotNetGenerator.Parse**: Reads the assembly and XML documentation file into
memory and returns a `DotNetEmitter` ready to emit.

- *Parameters*: `IContext context` — output channel for informational messages.
  DotNetGenerator emits two progress messages during parsing: one before opening the
  assembly (naming the assembly file) and one after type collection (reporting the
  type count and namespace count) via `IContext.WriteLine`.
- *Returns*: `IApiEmitter` — a `DotNetEmitter` holding all parsed namespace, type,
  and member data.
- *Preconditions*: `AssemblyPath` and `XmlDocPath` must exist on disk; `context`
  must not be null. `Parse` throws `ArgumentNullException` when `context` is null.
- *Postconditions*: The returned emitter holds the parsed `AssemblyDefinition`,
  namespace index, an XML documentation reader, and the inheritance-chain map built
  from Mono.Cecil metadata and passed to `XmlDocReader` for bare `<inheritdoc />`
  resolution. No output files have been written. The namespaces, the root namespaces
  (`ComputeRootNamespaces`), and the types of each namespace are sorted with `StringComparer.Ordinal`,
  so the output never depends on the culture of the machine (a culture-aware comparison puts
  `alpha` before `Beta` and an `_` name first; ordinal order puts `Beta`, then `_Gamma`, then `alpha`).
 If `BuildInheritanceChain` or `XmlDocReader` construction throws, the
 `AssemblyDefinition` is disposed before the exception propagates (resource leak
 prevention via try/catch).
- *Extension blocks*: right after reading the assembly, before the inheritance chain, the cref
  targets, the XML documentation reader, and the name registry are built, `Parse` calls
  `DotNetExtensionBlocks.For(assembly.MainModule)`, which recognizes the C# 14 extension blocks and
  rebinds the skeleton signatures of generic blocks to the blocks' own type-parameter names once per
  module (see *C# 14 extension blocks* in the DotNetEmitter design). Every later consumer reads the same
  cached analysis, so no signature is ever read before the rebinding, and the documentation IDs the
  inheritance chain and cref targets compute are unchanged by it.
- *Assembly resolver seeding*: Before reading the assembly, `Parse` constructs a
  Mono.Cecil `DefaultAssemblyResolver` and adds one search directory per distinct
  directory among `ReferencePaths` entries (`Path.GetDirectoryName`, normalized to
  its actual on-disk casing via `ApiMark.Core.PathHelpers.NormalizeCase` *before*
  being filtered by `Directory.Exists` — so a directory supplied with different
  casing than its on-disk spelling is resolved to its real casing first, rather than
  being discarded by an existence check against the literal, possibly-mismatched
  input — then deduplicated with a case-sensitive comparer shared with
  `ExternalXmlDocResolver`; see that unit's design doc for why normalizing real
  on-disk casing is used instead of an operating-system-based case-sensitivity
  guess). This resolver is passed via
  `ReaderParameters` to `AssemblyDefinition.ReadAssembly`, and is what allows
  `BuildInheritanceChain`'s `TypeReference.Resolve()` calls to succeed against
  base types/interfaces defined in externally referenced assemblies (e.g. NuGet
  package dependencies) instead of throwing `AssemblyResolutionException` —
  Mono.Cecil's default resolver does not implicitly search the target
  assembly's own folder, only directories explicitly added this way. Resolver
  ownership is transferred to the returned `DotNetAstModel`/`DotNetEmitter` on
  the success path, so the resolver is disposed alongside the parsed assembly
  once `IApiEmitter.Emit` completes; on the failure path (an exception thrown
  before the model is constructed), `Parse` disposes the resolver itself
  alongside the parsed assembly.
- *Debug symbol loading*: `ReadAssemblyWithOptionalSymbols` reads the assembly
  with `ReadSymbols = true` and a `DefaultSymbolReaderProvider(false)` (the
  `false` argument disables throwing when no PDB is found, so assemblies
  shipped without debug symbols still parse normally — just without the
  sequence-point data). Loading debug symbols (portable, embedded, or Windows PDB) here, at the single
  shared parse step, is what allows `DotNetEmitter.IsImplicitDefaultConstructor`
  to distinguish compiler-synthesized implicit default constructors from
  explicit ones later, both during `DocumentationCoverageChecker.Check` and when
  `DotNetEmitter.GetMemberSummary` gives such a constructor its standard
  description. A PDB that
  is present but does not correspond to the assembly (e.g. a stale PDB left
  over from an incremental build) makes Mono.Cecil throw
  `SymbolsNotMatchingException` rather than degrade gracefully like a missing
  PDB does; `ReadAssemblyWithOptionalSymbols` catches that specific exception
  and re-reads the assembly without symbols, so a mismatched PDB never aborts
  the whole generation run.
- *External XML doc resolver wiring*: When `ReferencePaths` is non-empty, `Parse`
  constructs an `ExternalXmlDocResolver` from it and `BuildInheritanceChain` also
  produces a per-candidate declaring-assembly-name hint dictionary
  (`AssemblyHints`), each hint holding the declaring assembly's simple name and, when the target was
  resolved, the file Mono.Cecil loaded it from. `Parse` wraps `ExternalXmlDocResolver.TryGetMember(string,
  string?, string?)` in a closure — rather than passing the method group directly — so each
  lookup can pass the target member's precomputed hint from `AssemblyHints`; the
  closure is passed as the `externalMemberLookup` argument to the `XmlDocReader`
  constructor, enabling `<inheritdoc />` elements that target external base
  types/members to resolve using that reference assembly's own XML documentation
  file, probing the hinted reference path first, then the XML documentation beside the loaded
  declaring assembly file (another assembly of a reference path's folder, such as
  `System.ObjectModel.dll` beside the targeting pack's `System.Runtime.dll`), and falling back to a full scan of
  every configured reference path when the hint is absent, stale, or does not
  resolve the member. When `ReferencePaths` is empty, no external resolver is
  constructed and `XmlDocReader` behaves exactly as before this feature.
- *NamespaceDoc processing*: After collecting all visible types, `Parse` calls
  `DotNetEmitter.IsNamespaceDocCarrier` on each type. Carrier types (those named
  `NamespaceDoc` with `internal static` modifiers) are excluded from the type
  listings passed to the emitter. The `BuildNamespaceDescription` helper selects,
  per namespace, the winning carrier's member ID for each of summary, remarks,
  and example — without rendering any text — and bundles them into a
  `NamespaceDescription`. Rendering is deferred to emission time (via
  `NamespaceDescription.GetSummary`/`GetRemarks`/`GetExampleParts`) because
  `Parse` runs before the member page index (`MemberPageIndex`)
  exists, so no `CrefLinkContext` scoped to the eventual output folder is yet
  available for resolving `<see cref>`/`<seealso cref>` references. The result is
  stored in the `NamespaceDescriptions`
  dictionary of `DotNetAstModel`, keyed by namespace name, for use when writing
  namespace pages.
- *Namespace doc files*: A namespace's text can instead come from a Markdown document in
  `DotNetGeneratorOptions.NamespaceDocs` (namespace name to text, read from the files of
  `--namespace-doc` by the Tool). A `NamespaceDoc` class and a file are two equal ways to
  write the same text. After `byNamespace` is built, the private `BuildNamespaceFiles`
  helper walks the entries in ordinal order: a blank text is skipped; a namespace that is
  not a key of `byNamespace` (no page after the visibility, obsolete, and exclude filters)
  gets `context.WriteWarning("APIMARK002", ...)` naming it, and its text is ignored; a
  namespace that also has a `NamespaceDoc` class fails the parse with
  `InvalidOperationException` naming the namespace, so neither source silently hides the
  other. Every other text is parsed once with `MarkdownFragment.Parse` (an empty fragment
  is dropped) and stored in the model's `NamespaceFiles`, keyed by namespace name. A
  namespace is therefore in at most one of `NamespaceDescriptions` and `NamespaceFiles`.
  The checks run before any name is registered or page written.
- *Visibility note*: At the top-level type enumeration stage, `PublicAndProtected`
  behaves identically to `Public` because C# does not permit protected top-level
  types. The distinction between `Public` and `PublicAndProtected` is applied at
  the member level by `DotNetEmitter`.
- *Generated-type filtering*: The first predicate of the type filter chain drops every
  type for which `DotNetEmitter.IsCompilerGenerated(TypeDefinition)` is true, at every
  visibility tier and before exclude patterns are applied: compiler-synthesized types
  (angle-bracket names), types carrying `CompilerGeneratedAttribute`, and tool-generated
  program entry points such as the Test SDK's global-namespace `AutoGeneratedProgram`
  (see *DotNetEmitter Design* for the exact rule). Because namespaces are derived from the
  filtered set, a global namespace that held only the generated entry point disappears
  from the output without an `--exclude` pattern.
- *Exclude-pattern filtering*: `Parse` compiles `ExcludePatterns` once (via a
  private `CompileExcludePatterns` helper that converts each `*`-wildcard pattern
  to an anchored, `Regex.Escape`-based regular expression) and adds one more
  `.Where` predicate to the same filter chain that already applies visibility,
  obsolete, and compiler-generated filtering. A type is excluded when a compiled
  pattern matches its full namespace-qualified name or its containing namespace.
  Because `byNamespace` and `allNamespaces` are derived exclusively from this
  filtered type set, a namespace whose every type is excluded (or otherwise
  filtered) never becomes a dictionary key and therefore never appears in any
  generated index or page — the same mechanism that already applies to
  obsolete-only namespaces when `IncludeObsolete` is false. The compiled patterns are also passed to the model
  (`DotNetAstModelArgs.ExcludePatterns`), where `DotNetEmitter.GetVisibleNestedTypes` applies them, with the obsolete
  filter, to nested types (a nested type's full name joins its declaring types with `.`, for example
  `MyLib.Outer.Inner`), so a nested type is left out of the output exactly when `--enforce-docs` skips it.
- *TypeLinkResolver scope*: `TypeLinkResolver` is constructed with `rootNamespaces` only (not all namespaces), plus
  `generateLinks: true`, the external link targets, and `documentedModule: assembly.MainModule` (the identity of the
  module being documented, so that types of other modules are never treated as intra-assembly), which constrains which
  type references can produce intra-assembly Markdown links; types whose namespace does not map to a known root
  namespace path fall back to plain text.
- *`ComputeRootNamespaces`*: shared helper reducing a namespace list to its root namespaces; used for both the
  documented assembly and each mapped external assembly. The empty (global) namespace is never treated as a prefix, so
  it is always a root and never hides other roots.
- *`BuildExternalLinkTargets`*: validates each `ExternalLinks` entry (`IsValidExternalLinkPath`), locates the DLL via
  `FindReferenceAssembly`, reads its namespaces with Mono.Cecil, and returns `ExternalLinkTarget` values keyed by
  assembly name case-insensitively; failures produce warnings and skipped mappings.
- *`FindReferenceAssembly`*: resolves each reference path with `Path.GetFullPath` and `PathHelpers.NormalizeCase`,
  accepting a path naming the DLL, a file beside it, or a directory containing it; blank paths are skipped.
- *NamespaceDoc selection*: When multiple `NamespaceDoc` carrier types exist in the same namespace,
  `BuildNamespaceDescription` selects the first non-empty summary, the first non-empty remarks, and the first non-empty
  example parts independently via `FirstOrDefault`; the historical "first non-empty summary wins" behavior is preserved
  and extended to remarks and examples.
- *Coverage-check caching*: `Parse` caches the parsed `AssemblyDefinition` and
  constructed `XmlDocReader` into private fields (`_assembly`, `_xmlDocs`) so
  that a later `CheckDocumentationCoverage(string? enforceTier)` call can reuse
  them without re-parsing the assembly or XML doc file.
- *Cref-linking indices*: `Parse` builds one `CrefTargetResolver` over the
  assembly before the `XmlDocReader`, passes it to the reader's internal
  constructor (so cref labels to methods of the assembly read like their
  headings in every output format) and to `DotNetAstModelArgs` (exposed
  as `model.CrefTargets` for gradual-disclosure linking), so the assembly is
  indexed only once. After constructing `model`, `Parse` constructs the `DotNetEmitter`, then
  calls the private `BuildCrefLinkIndices(emitter, byNamespace,
  rootNamespaces)` helper and passes its result to
  `model.SetMemberPageIndex(memberPageIndex, emittedTypeIds)`. This ordering
  is required because `MemberPageIndex`/`EmittedTypeIds` need visibility
  predicates (`ShouldIncludeMember`, `GetVisibleNestedTypes`-equivalents) that
  exist only as instance methods on `DotNetEmitter`, which is itself
  constructed from `model` — so these two indices cannot be populated until
  after the emitter exists, unlike `CrefTargets`. `BuildCrefLinkIndices`
  recursively walks every visible top-level and nested type (via the private
  `CollectTypeCrefLinkIndex` helper) adding each type's XML-doc ID to
  `emittedTypeIds` and merging
  `DotNetEmitterGradualDisclosure.BuildMemberPageIndex`'s per-type result into
  a single assembly-wide `memberPageIndex` dictionary. This preserves the
  existing one-pass `Parse` → `new DotNetEmitter(model)` → `return emitter`
  contract: no second constructor pass over `DotNetAstModel` or `DotNetEmitter`
  is introduced, only a post-construction setup call on the already-returned
  `model` instance. `Parse` then binds the resolver's page test with
  `resolver.SetDocumentedTypeFilter`, as membership in the same `emittedTypeIds`, so a member table names a type
  without a page (obsolete while obsolete APIs are not included, or excluded by a pattern) instead of linking to a
  page that is never written.

**DotNetGenerator.BuildCrefLinkIndices** (private static): Computes the
assembly-wide member-to-page index and emitted-type-id set used for `<see
cref>`/`<seealso cref>` link resolution.

- *Parameters*: `DotNetEmitter emitter` — supplies the visibility predicates;
  `IReadOnlyDictionary<string, IReadOnlyList<TypeDefinition>> byNamespace`,
  `IReadOnlyList<string> rootNamespaces` — the same namespace/type data
  already collected during `Parse`.
- *Returns*: `(IReadOnlyDictionary<string, string> MemberPageIndex,
  IReadOnlySet<string> EmittedTypeIds)` — see `DotNetAstModel.MemberPageIndex`/
  `EmittedTypeIds` for the exact field semantics.
- *Algorithm*: Iterates every visible top-level type under every root
  namespace and recursively delegates to `CollectTypeCrefLinkIndex` for each.

**DotNetGenerator.CollectTypeCrefLinkIndex** (private static): Recursively
adds one type's (and all its nested types') XML-doc ID and member-page-index
entries to the shared accumulators.

- *Parameters*: `DotNetEmitter emitter`, `TypeDefinition type`, `string
  namespaceFolderPath`, `Dictionary<string, string> memberPageIndex`,
  `HashSet<string> emittedTypeIds` — all mutated in place.
- *Algorithm*: Adds `type`'s XML-doc ID (via `DotNetEmitter.BuildTypeId`) to
  `emittedTypeIds` unconditionally (the walk only ever visits types that are
  already known to be visible/emitted, since it starts from `byNamespace`'s
  pre-filtered type lists and recurses only into `emitter`'s own
  visible-nested-type enumeration). Merges every entry returned by
  `DotNetEmitterGradualDisclosure.BuildMemberPageIndex(type,
  namespaceFolderPath, emitter.ShouldIncludeMember)` into `memberPageIndex`.
  Recurses into each visible nested type with its own nested folder path, so
  nested types at any depth are indexed identically to top-level types — this
  is the exact same grouping/visibility logic `WriteMembersSection` itself
  uses, reused rather than re-derived, per the single-source-of-truth
  refactor described in the `DotNetEmitterGradualDisclosure` design doc.

**DotNetGenerator.CheckDocumentationCoverage(string? enforceTier)**: Scans the
assembly parsed by the most recent `Parse` call for types and members lacking
an XML doc `<summary>`, at the visibility tier resolved from `enforceTier`.

- *Parameters*: `enforceTier` — the raw enforcement tier string (e.g.
  `"Public"`), or `null`/empty to fall back to
  `DotNetGeneratorOptions.EnforceDocsVisibility`.
- *Returns*: `DocumentationCoverageResult` — describing every undocumented
  item found and the total number of items checked.
- *Preconditions*: Must be called after `Parse` returns and before the
  returned `IApiEmitter.Emit` is invoked, because `Emit` disposes the parsed
  assembly once it completes. Either `enforceTier` must be a value recognized
  by `ApiVisibility`, or `DotNetGeneratorOptions.EnforceDocsVisibility` must be
  set when `enforceTier` is null or empty.
- *Postconditions*: Does not mutate the parsed assembly or XML doc index;
  may be called multiple times with the same result.
- *Exceptions*: Throws `InvalidOperationException` when called before `Parse`
  has completed successfully, or when neither `enforceTier` nor
  `EnforceDocsVisibility` is set. Throws `ArgumentException` when
  `enforceTier` is set but not a value recognized by `ApiVisibility`.
- *Delegation*: Forwards to `DocumentationCoverageChecker.Check`, passing the
  cached assembly, XML doc reader, the resolved enforcement visibility,
  `IncludeObsolete`, and `ExcludePatterns` — the enforcement tier is entirely
  independent of `Visibility` and may be evaluated differently from the
  emission filter chain. See DocumentationCoverageChecker Design for the
  scanning algorithm.

**DotNetGenerator.BuildInheritanceChain** (private static): Builds a member-ID to ordered
base-member-ID map from Mono.Cecil metadata for use during `<inheritdoc />` resolution,
alongside a per-candidate declaring-assembly-name hint map used to speed up cross-assembly
lookups.

- *Parameters*: `AssemblyDefinition assembly` — the parsed assembly whose types are traversed.
- *Returns*:
  `(IReadOnlyDictionary<string, IReadOnlyList<string>> Chain, IReadOnlyDictionary<string, DeclaringAssembly> AssemblyHints)`
  — `Chain` maps each member's XML-doc ID to an ordered list of XML-doc IDs of base/interface members that should be
  checked (in priority order) when resolving a bare `<inheritdoc />`; `AssemblyHints` maps each candidate target member
  ID appearing anywhere in `Chain` to the assembly that declares it (private `DeclaringAssembly`: its simple name and,
  when the target resolved, the path of the loaded file), when known — consumed by
  `ExternalXmlDocResolver.TryGetMember(string, string?, string?)` as a fast path for the common case where the hinted
  reference path actually contains the target; when it does not (a stale or otherwise incorrect hint), the resolver
  still falls back to scanning every remaining configured reference path in order, so a miss does not guarantee avoiding
  the full scan.
- *When it runs*: During `Parse`, before constructing `XmlDocReader`; `Chain` is passed
  directly to the `XmlDocReader` constructor, and `AssemblyHints` is captured by the
  closure passed as `XmlDocReader`'s external member lookup delegate (see *Collaborators*
  above).
- *Algorithm*: runs in two phases so a primary-assembly member's chain entry can never
  be shadowed by an external member that happens to produce an identical XML doc ID
  (XML doc IDs do not carry assembly identity):
  - **Phase 1 (authoritative)**: for every `TypeDefinition` in the assembly — including
    nested types — via `assembly.MainModule.GetTypes()`, `AddTypeMemberEntries` adds
    that type's own method/property/event entries to `chain`, always overwriting any
    existing entry for the same key (safe because XML doc IDs are unique within a
    single assembly). All primary-assembly types are marked visited before phase 2 runs.
  - **Phase 2 (non-authoritative)**: for each of the same primary-assembly types,
    `RecurseBaseTypeInheritanceEntries` walks the resolved base type and interfaces —
    even when they are defined in an externally referenced assembly (Mono.Cecil
    resolves them via the search directories configured on the assembly resolver in
    `Parse`) — however far up the hierarchy that leads, adding entries via
    `AddTypeMemberEntries`'s non-authoritative mode (`chain.TryAdd`, never overwriting).
    This recursion is what allows a second bare-inheritdoc hop, entirely within an
    externally referenced assembly, to resolve correctly; a shared visited-type set
    prevents infinite recursion and redundant reprocessing of a common ancestor type.
  - `AddTypeMemberEntries` calls `CollectMethodInheritanceTargets`,
    `CollectPropertyInheritanceTargets`, and `CollectEventInheritanceTargets`, which also
    populate `assemblyHints` for each candidate target via `DescribeDeclaringAssembly` (a resolved definition's
    module, or an override reference's scope name plus the file it resolves to).
  - An override's base-class target is the member of the **nearest** base class that declares it,
    however far up the chain (`FindInBaseChain`, which resolves each base type in turn and stops at the
    first one that cannot be resolved or after `MaxBaseTypeDepth` levels): `AddBaseClassVirtualOverride`
    for a virtual method without a new slot, `AddBaseClassPropertyOverride` and `AddBaseClassEventOverride`
    for a property or event whose accessor is virtual without a new slot (`IsOverridingAccessor`; a
    property matches by name and index parameter types, not by type, because of covariant returns; an
    event by name). So `Derived.ToString` reaches `M:System.Object.ToString` when `Base` does not override
    it, and an override of an abstract property two levels up is found.
  - Signatures are compared with `GetComparableTypeName`, which drops custom modifiers, names a method's
    own generic parameter by position (`!!0`), and replaces a type's generic parameter through a
    substitution: `CreateSubstitution` maps the parameters of a constructed base type or interface
    reference to its type arguments, rendered in the implementing type's frame and composed along the
    base chain (`C : B<string>`, `B<T> : A<List<T>>` maps `A`'s parameter to `List<string>`). So an
    implicit implementation of `IComparer<string>.Compare(T, T)` matches `Compare(string, string)` and
    names the open member, ``M:System.Collections.Generic.IComparer`1.Compare(`0,`0)``; `ResolveInterfaces`
    supplies every implemented interface with its substitution to the interface matchers. It walks the
    interface graph breadth first — the declared interfaces, then the interfaces each of them inherits — and
    composes each inherited interface's substitution through the interface it is reached by
    (`C : IDerived<string>`, `IDerived<T> : IBase<T>` maps `IBase`'s parameter to `System.String`), so an
    inherited interface is found even in metadata that does not list it flattened on the implementing type
    (the C# compiler usually does). Each constructed interface is visited once, keyed by its
    `GetComparableTypeName` in the implementing type's frame, so a flattened entry and the same interface
    reached through a derived one coincide; an unresolvable interface is skipped with the interfaces only it
    inherits.
  - Method targets are resolved using `FindMatchingMethodDefinition` (matches by name, generic arity, and parameter
    types through `ParameterTypesMatch`; an override target must be virtual) and `BuildMethodIdFromReference`
    (reconstructs the XML-doc ID, including the method's own `` ``N `` generic-arity suffix, mirroring
    `DotNetEmitter.BuildMethodId`, so a generic method's explicit-override target ID matches its own XML-doc ID
    exactly). Both builders decide whether to append the conversion operator's `~TargetType` suffix with the shared
    `DotNetEmitter.IsConversionOperatorName` test, so the checked explicit conversion (`op_CheckedExplicit`) gets the
    suffix in both, like `op_Implicit` and `op_Explicit`. Both also name an instance constructor `#ctor` and a static
    constructor `#cctor` through the shared `DotNetEmitter.GetXmlDocConstructorName`, never by the metadata name.
  - Property accessor→property mapping uses `MapAccessorReferenceToPropertyId` (includes
    an indexer's own index parameter type list, excluding the setter's trailing `value`
    parameter); event accessor→event mapping uses `MapAccessorReferenceToEventId`.
  - `BuildMethodIdFromReference`, `MapAccessorReferenceToPropertyId`, and
    `MapAccessorReferenceToEventId` name the **open** declaring type of the override reference
    (private helper `GetOpenTypeIdName`): the override of an explicit implementation of a closed
    generic interface (`IGenericSource<int>.GetItem`) is declared on the constructed interface
    `IGenericSource`1<System.Int32>`, whose parameters already refer to the type parameters
    positionally, while the interface member's own ID is `M:Ns.IGenericSource`1.GetItem`.
  - `AddInterfacePropertyImplementation` matches an implicit implementation by name, type, and
    index parameter types (substituted), and `AddInterfacePropertyImplementation` and
    `AddInterfaceEventImplementation` build the target with `DotNetEmitter.BuildMemberId`, so an
    indexer target keeps its parameter list (`P:Ns.IIndexerSource.Item(System.Int32)`).
  - The ordering rule places the base-class override first, followed by each
    explicit or implicit interface target in declaration order.
- *Known limitation*: Complex generic signatures may not always map perfectly to XML-doc
  IDs because Mono.Cecil `FullName` uses `/` for nested-type separators whereas XML-doc
  format uses `.`; resolution failures are silently treated as a no-op. `XmlDocReader`
  degrades gracefully when a lookup finds no matching chain entry. Base types/interfaces
  defined in externally referenced assemblies now resolve successfully when their
  containing directory is covered by `DotNetGeneratorOptions.ReferencePaths` (see the
  assembly resolver seeding note in `Parse` above); the `AssemblyResolutionException`
  catch in `FindInBaseChain`, `ResolveInterfaces`, and `DescribeDeclaringAssembly` remains
  only as a defensive fallback for references that are genuinely unresolvable (e.g. an
  unrestored or missing dependency, or one whose directory was not supplied via
  `ReferencePaths`) — it is no longer the expected common case for external bases.
- *Known limitation*: `AddTypeMemberEntries` only calls
  `CollectMethodInheritanceTargets`, `CollectPropertyInheritanceTargets`, and
  `CollectEventInheritanceTargets` — it never adds a chain entry for the type
  declaration itself. A bare `<inheritdoc/>` placed directly on a class, interface, or
  struct is therefore never resolved, whether its base type lives in the same assembly
  or an externally referenced one. This is a pre-existing limitation of the whole
  inheritance-chain mechanism, predating and independent of cross-assembly resolution.
- *Known limitation*: The phase-1/phase-2 split only protects against a primary-assembly
  entry being overwritten by an external one. Two distinct externally referenced types
  (reached via different local types' base hierarchies) whose members happen to produce
  an identical XML doc ID can still collide with each other during phase 2 — whichever
  is reached first by `TryAdd` wins, and the other is silently not added. This mirrors
  the analogous, intentionally accepted first-wins limitation documented on
  `DotNetGenerator.TryAddAssemblyHint` and `ExternalXmlDocResolver`'s composite cache
  key: a narrow, tolerated risk rather than a correctness guarantee, since XML doc IDs
  do not carry assembly identity.

### Error Handling

`Parse` first checks whether `context` is null, throwing `ArgumentNullException` if
so. It then checks whether `AssemblyPath` exists on disk, throwing `FileNotFoundException`
if absent. It then checks whether `XmlDocPath` exists, throwing `FileNotFoundException` if
absent. Only after both checks pass does it invoke Mono.Cecil to open the assembly. Missing
XML documentation entries for a member produce empty documentation fields rather than an error.
A PDB file found alongside the assembly but not corresponding to it (a stale
incremental-build artifact) makes Mono.Cecil throw `SymbolsNotMatchingException`;
`ReadAssemblyWithOptionalSymbols` catches this specific exception and re-reads the
assembly without symbols rather than letting it abort `Parse`, so a mismatched PDB is
never fatal.
Mapped external-link problems are never fatal either. `BuildExternalLinkTargets` writes a
`Warning:` line through the context and skips the mapping when the key is blank, the value is
not a relative path or http(s) URL, a key duplicates another differing only in case, the DLL
is not found in `ReferencePaths`, or the DLL cannot be read (any exception other than
out-of-memory is caught, covering corrupt files). The affected types then fall back to the
External Types table.
A namespace that has both a `NamespaceDocs` text and a `NamespaceDoc` class fails `Parse` with
`InvalidOperationException` naming the namespace; a `NamespaceDocs` text for a namespace without a
page is never fatal: it writes coded warning `APIMARK002` (`IContext.WriteWarning`) and is ignored.
`ArgumentNullException` is thrown by the `DotNetGenerator` constructor when `options`
is null. `CheckDocumentationCoverage` throws `InvalidOperationException` when called
before `Parse` has completed successfully, or when neither the `enforceTier` argument
nor `EnforceDocsVisibility` is set, and throws `ArgumentException` when `enforceTier`
is set but not a recognized `ApiVisibility` value —
both are programming errors on the caller's part rather than data errors, so they are
not translated into an exit-code path themselves; `Program` validates
`--enforce-docs` earlier during argument parsing so these
exceptions are not expected to surface through the CLI in normal operation.

### Dependencies

- **IApiGenerator** — DotNetGenerator implements this interface from ApiMarkCore.
- **IApiEmitter** — DotNetEmitter implements this interface from ApiMarkCore.
- **IMarkdownWriterFactory** — DotNetEmitter receives an IMarkdownWriterFactory
  through Emit and calls CreateMarkdown to obtain each IMarkdownWriter. It does
  not implement IMarkdownWriter itself. (DotNetGenerator creates DotNetEmitter,
  which owns this dependency.)
- **DotNetEmitter** — provides the static helper methods `IsNamespaceDocCarrier`,
  `IsCompilerGenerated`, `IsObsolete`, and `BuildTypeId` called by DotNetGenerator
  during Parse to classify and identify types in the assembly.
- **TypeNameSimplifier** — DotNetEmitter calls TypeNameSimplifier to convert
  Mono.Cecil type references to idiomatic C# type names in output. (DotNetGenerator
  creates DotNetEmitter, which owns this dependency.)
- **XmlDocReader** — DotNetGenerator constructs an XmlDocReader from XmlDocPath during
  Parse to parse and index the XML documentation file for indexed per-member lookups,
  optionally supplying an `ExternalXmlDocResolver`-backed external member lookup
  delegate when `ReferencePaths` is non-empty, and always supplying the shared
  `CrefTargetResolver` through its internal constructor.
- **CrefTargetResolver** — constructed once during `Parse` and shared by the
  XmlDocReader and DotNetAstModel. See CrefTargetResolver Design for details.
- **MarkdownFragment** (ApiMarkCore) — parses each `NamespaceDocs` text once during `Parse`.
- **ExternalXmlDocResolver** — constructed during `Parse` when `ReferencePaths` is
  non-empty; locates and lazily parses each reference assembly's own XML
  documentation file to resolve `<inheritdoc />` targets defined outside the
  assembly currently being documented. See ExternalXmlDocResolver Design for details.
- **ApiMark.Core.PathHelpers** — `NormalizeCase`/`Comparer` resolve each distinct,
  existing `ReferencePaths` directory to its actual on-disk casing before
  deduplication, so two spellings of the same directory that differ only in case
  collapse to a single search directory regardless of platform or file-system
  case sensitivity.
- **DocumentationCoverageChecker** — `CheckDocumentationCoverage` delegates to this
  unit's `Check` static method, passing the cached parsed assembly, XML doc reader,
  and the `EnforceDocsVisibility`/`IncludeObsolete`/`ExcludePatterns` options.
- **TypeLinkResolver** — constructed during Parse with `rootNamespaces`,
  `generateLinks: true` and the targets from `BuildExternalLinkTargets`, and stored in
  `DotNetAstModel.Resolver` for use during emission.
- **Mono.Cecil** — used to read assembly metadata without loading the assembly into
  the current process — see Mono.Cecil Integration Design. `Parse` additionally
  constructs a `Mono.Cecil.DefaultAssemblyResolver` seeded with `ReferencePaths`
  directories and passes it via `ReaderParameters` to `AssemblyDefinition.ReadAssembly`
  so that base types/interfaces in externally referenced assemblies resolve
  successfully during inheritance-chain construction.

### Callers

- **ApiMarkTask** — constructs DotNetGenerator from MSBuild properties and calls
  Parse, then Emit.
- **Program** — constructs DotNetGenerator from CLI options and calls Parse,
  then Emit.

### External Interfaces

DotNetGenerator implements `IApiGenerator` (from `ApiMark.Core`), which exposes `Parse(IContext)`
returning `IApiEmitter`. This contract is the integration point between the language-agnostic
Core pipeline and the .NET-specific parsing logic. See the ApiMarkCore system design for the
full `IApiGenerator` contract.

### Visibility Default and External Links

`DotNetGeneratorOptions.Visibility` defaults to `PublicAndProtected`; `EnforceDocsVisibility` is
independent and remains disabled unless set. `DotNetGeneratorOptions.ExternalLinks` maps a
referenced assembly name (case-insensitive) to its documentation location. A value must be a
relative path or an `http(s)` URL; other forms (`javascript:`, `file:`, rooted paths, empty
values) are rejected with a warning. The generator finds the mapped DLL in `ReferencePaths`,
derives its root namespaces, and passes the resulting targets to `TypeLinkResolver`. Mappings
that cannot be used fall back to the External Types table with a warning. Single-file output
never emits cross-page links, so it never emits external links either.

The MSBuild property `ApiMarkExternalLinks` is split on `;`, so a mapping value that itself
contains `;` cannot be expressed through MSBuild.
