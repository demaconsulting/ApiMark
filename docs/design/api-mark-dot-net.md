# ApiMarkDotNet

![ApiMarkDotNet Structure](ApiMarkDotNetView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

## Architecture

ApiMarkDotNet provides C#/.NET language support. It reads a compiled .NET assembly
and its associated XML documentation file, then produces the Markdown output
defined by the Core interfaces. The system contains eleven units:

- **DotNetGenerator** — reads the assembly via Mono.Cecil, processes XML doc
  comments, applies visibility filtering, builds an inheritance chain map from
  assembly metadata, and returns a DotNetEmitter ready for emission. The
  inheritance chain map is used solely to resolve bare `<inheritdoc />`
  elements; direct base-type and interface inheritance rendered in type
  signatures is built directly from `TypeDefinition.BaseType` and
  `TypeDefinition.Interfaces`, not from the inheritance chain map.
  During `Parse`, DotNetGenerator recognizes `internal static class NamespaceDoc`
  carrier classes, excludes them from type listings, and promotes their XML
  `<summary>`, `<remarks>`, and `<example>` content to the namespace description
  dictionary. DotNetGenerator implements `ApiMark.Core.IDocumentationCoverageCapable`;
  its `CheckDocumentationCoverage(string? enforceTier)` method (called strictly
  between `Parse` and `Emit`) delegates to `DocumentationCoverageChecker` to scan
  for missing XML doc summaries at the configured enforcement visibility tier,
  falling back to `DotNetGeneratorOptions.EnforceDocsVisibility` when
  `enforceTier` is null or empty.
- **DotNetAstModel** — immutable data class holding all parsed assembly data
  (namespaces, types, XML docs, resolver, options) produced by DotNetGenerator.Parse.
  Also holds the cref cross-reference linking indices: `CrefTargets` (a
  `CrefTargetResolver`, built eagerly in the constructor since it needs only the
  assembly) and `MemberPageIndex`/`EmittedTypeIds` (populated via an internal
  post-construction call from `DotNetGenerator.Parse`, after `DotNetEmitter` exists,
  since they require the emitter's own visibility rules).
- **DotNetEmitter** — IApiEmitter dispatcher; reads EmitConfig.Format and forwards
  the call to DotNetEmitterGradualDisclosure or DotNetEmitterSingleFile. Also provides
  shared static helper methods used by both sub-emitters, including
  `BuildFieldSignature`, which appends the compiler-folded constant value (read from
  `FieldDefinition.Constant` when `HasConstant` is set) as C#-like literal source,
  covering both plain `const` fields and enum member values. Its helper
  `DotNetExtensionBlocks` recognizes C# 14 extension blocks in the compiler's metadata, so
  extension members are documented on their static class as declared, grouped by receiver.
- **DotNetEmitterGradualDisclosure** — writes the multi-file gradual-disclosure tree
  (one file per namespace and type, and one file per member except where the model
  gives case-twin members distinct registry-approved pages). Types declaring
  operator overloads receive a dedicated `operators.md` page grouping all operators
  with C# method-signature headings and summaries. Nested types appear in a
  "Nested Types" table on the containing type page and receive dedicated pages under
  the containing type's folder.
- **DotNetEmitterSingleFile** — writes all documentation into a single api.md file.
- **TypeLinkResolver** — resolves Mono.Cecil TypeReference instances to Markdown link
  text for use in table cells; also resolves already-resolved `<see cref>`/`<seealso
  cref>` targets (a `TypeDefinition` or `IMemberDefinition`) to Markdown links via
  `LinkifyResolvedType`/`LinkifyResolvedMember`, for full cref cross-reference linking.
- **CrefTargetResolver** — indexes every type and member declared in a single
  assembly, keyed by XML-doc identifier, so a raw `cref` attribute string can be
  resolved to the Mono.Cecil symbol it names. Applies no visibility filtering of
  its own; answers only whether a symbol with that identifier exists in the
  assembly, letting `XmlDocReader` distinguish "external/malformed cref" from
  "filtered out by visibility" when deciding whether to render a real link.
- **TypeNameSimplifier** — applies a deterministic set of simplification rules to
  Mono.Cecil type references to produce idiomatic C# type names in output.
- **XmlDocReader** — reads and indexes a .NET XML documentation file for fast
  member-level lookups; resolves `<inheritdoc />` references using the inheritance
  chain map supplied by DotNetGenerator. Every public rendering method is
  internally backed by a new `internal` overload accepting an optional,
  trailing `CrefLinkContext?` parameter (default `null`) bundling
  `CrefTargetResolver`, `TypeLinkResolver`, the member-page index, and
  visibility-emitted delegates — the public overloads themselves are
  unchanged, so the public API surface of `XmlDocReader` is unaffected; when
  the internal overload is supplied a context and a `<see cref>`/`<seealso
  cref>` target resolves to a symbol that will actually be emitted, the
  reference renders as a real relative Markdown link instead of its default
  code-span-only fallback.
- **ExternalXmlDocResolver** — locates and lazily parses the XML documentation
  files of externally referenced assemblies (e.g. NuGet package dependencies),
  caching both per-file results and per-(declaring-assembly-hint, member-ID)
  lookup results, so `XmlDocReader` can resolve `<inheritdoc />` targets that
  point outside the assembly currently being documented.
- **DocumentationCoverageChecker** — scans a parsed assembly for types/members
  missing an XML doc `<summary>` at a caller-supplied visibility tier that is
  independent of the emission Visibility tier, powering the opt-in
  `--enforce-docs`/`ApiMarkEnforceDocs` documentation-coverage enforcement feature.

Three support types — `ApiVisibility`, `DotNetGeneratorOptions`, and `ExternalTypeInfo` —
are defined alongside their owning units in `DotNetGenerator.cs` and `TypeLinkResolver.cs`
and are not counted as separate units.

```mermaid
flowchart TD
    DotNetGenerator --> DotNetAstModel
    DotNetGenerator --> XmlDocReader
    DotNetGenerator --> ExternalXmlDocResolver
    XmlDocReader --> ExternalXmlDocResolver
    XmlDocReader --> CrefTargetResolver
    XmlDocReader --> TypeLinkResolver
    DotNetAstModel --> CrefTargetResolver
    DotNetGenerator --> MonoCecil["Mono.Cecil (OTS)"]
    DotNetGenerator --> DocumentationCoverageChecker
    DocumentationCoverageChecker --> XmlDocReader
    DotNetEmitter --> DotNetEmitterGradualDisclosure
    DotNetEmitter --> DotNetEmitterSingleFile
    DotNetEmitter --> IMarkdownWriterFactory
    DotNetGenerator --> DotNetEmitter
    DotNetEmitterGradualDisclosure --> TypeLinkResolver
    DotNetEmitterSingleFile --> TypeLinkResolver
    DotNetEmitter --> TypeNameSimplifier
    TypeLinkResolver --> TypeNameSimplifier
    TypeLinkResolver --> DotNetEmitter
```

## External Interfaces

**IApiGenerator / IApiEmitter (provided)**: DotNetGenerator implements IApiGenerator from
ApiMarkCore; parsing is separated from emit via the two-stage pipeline.

- *Type*: In-process .NET public API.
- *Role*: Provider — ApiMarkMsbuild and ApiMarkTool construct DotNetGenerator
  and call the two-stage pipeline through the IApiGenerator / IApiEmitter interfaces.
- *Contract*: `DotNetGenerator(DotNetGeneratorOptions options)` constructs a
  configured generator; `IApiGenerator.Parse(IContext context)` reads the assembly
  and returns a `DotNetEmitter` (implements `IApiEmitter`);
  `IApiEmitter.Emit(IMarkdownWriterFactory factory, EmitConfig config, IContext context)`
  writes the full Markdown tree for the configured assembly using the supplied factory
  and the format selected by `config`.
- *Constraints*: DotNetGeneratorOptions must be fully populated before calling
  Parse; AssemblyPath and XmlDocPath must both reference files that exist on disk.

**IDocumentationCoverageCapable (provided)**: DotNetGenerator implements this
capability interface from ApiMarkCore, shared with CppGenerator and
VhdlGenerator so ApiMarkTool can enable `--enforce-docs` without a
language-specific downcast.

- *Type*: In-process .NET public API.
- *Role*: Provider — ApiMarkTool calls `CheckDocumentationCoverage` when
  `--enforce-docs` is configured, detecting the capability via
  `generator is IDocumentationCoverageCapable`.
- *Contract*: `CheckDocumentationCoverage(string? enforceTier)` returns a
  `DocumentationCoverageResult` (now defined in `ApiMark.Core`, shared across
  all three language checkers) describing types/members missing an XML doc
  `<summary>`.
- *Constraints*: must be called strictly between `Parse()` returning and
  `Emit()` being called, because `DotNetEmitter.Emit` disposes the parsed
  `AssemblyDefinition` at the end of its `using` block; throws
  `ArgumentException` for an unrecognized tier value and
  `InvalidOperationException` when called before `Parse()` or when no
  enforcement tier is configured.

**Mono.Cecil (consumed)**: DotNetGenerator uses Mono.Cecil to read assembly metadata.

- *Type*: In-process .NET public API (NuGet package).
- *Role*: Consumer — DotNetGenerator calls Mono.Cecil to enumerate types and members
  without loading the assembly into the current process.
- *Contract*: `AssemblyDefinition.ReadAssembly(path)`, type and member enumeration
  APIs, accessibility modifier inspection.
- *Constraints*: The assembly file must exist on disk and be a valid .NET assembly
  at call time; see Mono.Cecil Integration Design for details.

**IMarkdownWriterFactory (consumed)**: DotNetEmitter receives and uses an IMarkdownWriterFactory
from its caller to create each Markdown output file.

- *Type*: In-process .NET interface from ApiMarkCore.
- *Role*: Consumer — DotNetEmitter calls `CreateMarkdown` for each output file
  path it needs to write.
- *Constraints*: Must not be null at Emit call time.

**IContext (consumed)**: DotNetGenerator accepts an IContext from its caller and
emits progress messages through it during `Parse`.

- *Type*: In-process .NET interface from ApiMarkCore.
- *Role*: Consumer — `DotNetGenerator.Parse` calls `IContext.WriteLine` to emit
  two progress messages: one before opening the assembly (naming the assembly file)
  and one after type collection (reporting the type count and namespace count).
- *Constraints*: Must not be null at Parse and Emit call time.

## Dependencies

- **Mono.Cecil**: used for reading .NET assembly metadata without loading the
  assembly into the current process — see Mono.Cecil Integration Design.
- **ApiMarkCore**: `IDocumentationCoverageCapable`, `DocumentationCoverageResult`,
  and `UndocumentedApiItem` (relocated from this project so `ApiMark.Cpp` and
  `ApiMark.Vhdl` can share the same result shape).

## Risk Control Measures

N/A - not a safety-classified software item.

## Data Flow

1. The caller (ApiMarkMsbuild or ApiMarkTool) constructs DotNetGeneratorOptions
   with AssemblyPath, XmlDocPath, Visibility, IncludeObsolete, and ExcludePatterns,
   then calls
   `DotNetGenerator.Parse(context)` to obtain a `DotNetEmitter`. The caller
   then passes an IMarkdownWriterFactory and an EmitConfig to
   `DotNetEmitter.Emit(factory, config, context)`.
2. DotNetGenerator calls `AssemblyDefinition.ReadAssembly` (Mono.Cecil) to load
   type and member metadata from disk without loading the assembly into the AppDomain,
   then recognizes the module's C# 14 extension blocks (`DotNetExtensionBlocks`), which
   rebinds the members of generic blocks to the blocks' own type-parameter names once,
   before any other step reads them.
3. DotNetGenerator parses the XML documentation file and indexes entries by member
   identifier string. During this phase, `DotNetGenerator.Parse` recognizes
   `internal static class NamespaceDoc` carrier types: they are excluded from the
   visible type listing, and their XML `<summary>`, `<remarks>`, and `<example>`
   content is promoted to the namespace description dictionary keyed by namespace
   name.
4. DotNetEmitter selects the active emitter sub-component (DotNetEmitterGradualDisclosure
   or DotNetEmitterSingleFile) based on EmitConfig.Format. For gradual-disclosure output,
   DotNetEmitterGradualDisclosure calls `factory.CreateMarkdown("", "api")` and writes the
   assembly-level entrypoint file listing all namespaces.
5. For each namespace, DotNetEmitterGradualDisclosure splits the namespace folder path into a
   subfolder and short name, then calls `factory.CreateMarkdown(subFolder, shortName)` and writes
   a namespace summary listing all visible types.
6. For each visible type, DotNetEmitterGradualDisclosure writes member pages using three
   distinct page-generation strategies: (1) individual detail pages per member via
   `factory.CreateMarkdown(namespaceFolderPath, typeName)` — the default for all non-colliding
   members, where case-twin members receive distinct registry-approved pages (for example
   `Name.md` and `name-2.md`); (2) a residual combined page for any non-overload group that still
   shares one approved name (for example same-named non-method members); and (3) an operators group page
   (`operators.md`) for types that declare operator overloads, grouping all operators with C#
   method-signature headings and summaries. All members are linked from the type page. Nested
   types appear in a "Nested Types" table on the containing type page and receive dedicated
   pages under the containing type's folder via additional `factory.CreateMarkdown` calls.
7. TypeNameSimplifier is called for each type reference encountered during output
   generation, producing simplified C# type names relative to the current namespace.
8. As TypeLinkResolver resolves each table cell it accumulates non-System external type
   references into a per-file `ISet<ExternalTypeInfo>` supplied by the emitter. After
   all table rows for a page are written, DotNetEmitterGradualDisclosure emits the
   "External Types" section listing all tracked external types in alphabetical order, if
   any were collected. DotNetEmitterSingleFile does not emit External Types sections
   because single-file output is a linear document intended for human consumption (e.g.,
   PDF compilation). A global external-type list stripped of per-member context provides
   little navigational value in that format; external type information is most useful when
   scoped to the individual page on which the type appears.

9. When the caller has set `DotNetGeneratorOptions.EnforceDocsVisibility`, it calls
   `DotNetGenerator.CheckDocumentationCoverage()` after `Parse` returns and before
   calling `Emit` — this ordering is mandatory because `DotNetEmitter.Emit` disposes
   the parsed `AssemblyDefinition` at the end of its `using` block.
   `CheckDocumentationCoverage` delegates to `DocumentationCoverageChecker.Check`,
   which re-derives its own visibility/obsolete/exclude-pattern filter chain (using
   the enforcement tier, which may differ from the emission Visibility tier) and
   returns a `DocumentationCoverageResult` describing every type/member missing an
   XML doc `<summary>`. The caller (ApiMarkTool's `Program.ReportDocumentationCoverage`)
   reports the result to the console and fails the build only when severity is
   `Error` and violations were found.

10. When `DotNetGeneratorOptions.ReferencePaths` is non-empty, `DotNetGenerator.Parse`
    constructs an `ExternalXmlDocResolver` from those paths, and wraps its
    `TryGetMember(string, string?)` overload in a closure — rather than passing the
    method group directly — so each lookup supplies the target's precomputed
    declaring-assembly hint (from `BuildInheritanceChain`'s `assemblyHints` result);
    the closure is passed to `XmlDocReader` as an external member-lookup fallback,
    so `<inheritdoc />` elements that target base types/members defined in
    referenced assemblies (e.g. NuGet dependencies) resolve using the referenced
    assembly's own XML documentation file instead of being left unresolved. The
    hint lets the resolver probe only the specific reference path expected to
    contain the target first, avoiding a full scan of every configured
    reference assembly's XML documentation for the common case where that
    hinted path does contain the target. When the hinted path does not
    contain it (a stale or otherwise incorrect hint), the resolver still
    falls back to scanning every remaining configured reference path in
    order, so a miss is not guaranteed to avoid the full scan.

11. `DotNetAstModel`'s constructor builds `CrefTargets` (a `CrefTargetResolver`)
    eagerly from the assembly, since indexing every declared type/member by its
    XML-doc identifier requires nothing beyond the `AssemblyDefinition` itself.
    After `DotNetGenerator.Parse` constructs the `DotNetEmitter` (which owns the
    visibility rules needed to decide which symbols will actually be emitted), it
    calls `BuildCrefLinkIndices`, which walks the visible type tree (recursing into
    nested types via `DotNetEmitter.GetVisibleNestedTypes`) calling
    `DotNetEmitterGradualDisclosure.BuildMemberPageIndex` per type to merge a
    complete `{member XML-doc ID -> gradual-disclosure page path}` map, and records
    every visible type's own XML-doc ID into a companion `emittedTypeIds` set. Both
    results are stored on the model via `DotNetAstModel.SetMemberPageIndex`. At
    render time, `XmlDocReader` uses `CrefTargets` to resolve a raw `cref` string to
    a symbol, the `emittedTypeIds`/`MemberPageIndex` to decide whether that symbol
    will actually be emitted, and `TypeLinkResolver.LinkifyResolvedType`/
    `LinkifyResolvedMember` to build the Markdown link text when it will be.

## Design Constraints

- Platform: targets .NET 10 as a class library; no platform-specific code.
- Dependency on ApiMarkCore: depends on IApiGenerator, IApiEmitter, EmitConfig,
  IMarkdownWriterFactory, IMarkdownWriter, the MarkdownEscaper escaping rule, and the
  PageAnchorAllocator id rule from ApiMarkCore; must not duplicate their logic.
- No AppDomain loading: assemblies must be read via Mono.Cecil only — the standard
  System.Reflection API must not be used for assembly reflection.
- Visibility filter: the Visibility option (Public, PublicAndProtected, All) must be
  applied before any member is written to output.
- Exclude-pattern filter: ExcludePatterns wildcard matching is applied in the same
  filtering pass as the visibility filter, so excluded namespaces and types never
  appear in any generated index or page.

## Error Handling

- **Invalid file paths**: `DotNetGenerator.Parse` throws `FileNotFoundException` if
  `AssemblyPath` or `XmlDocPath` do not exist on disk. The exception propagates to the
  caller unchanged.
- **Null arguments**: `DotNetGenerator(DotNetGeneratorOptions)` throws
  `ArgumentNullException` if `options` is null. `DotNetGenerator.Parse(IContext)`
  throws `ArgumentNullException` if `context` is null. `IApiEmitter.Emit(factory, config,
  context)` throws `ArgumentNullException` if any of `factory`, `config`, or `context`
  is null.
- **Malformed XML documentation**: `XmlDocReader` silently ignores malformed or missing
  XML doc elements — unrecognized elements produce empty/null lookups rather than
  exceptions, so generation continues with placeholder text where doc content is absent.
