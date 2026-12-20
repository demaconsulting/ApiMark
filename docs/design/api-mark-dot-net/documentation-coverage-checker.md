## DocumentationCoverageChecker

![DocumentationCoverageChecker Structure](ApiMarkDotNetView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

`DocumentationCoverageChecker` scans a parsed .NET assembly for types and
members that lack an XML documentation `<summary>`, at a caller-supplied
visibility tier that is independent of the tier used for Markdown emission.
It powers the opt-in `--enforce-docs` CLI flag and `ApiMarkEnforceDocs`
MSBuild property, giving teams a way to enforce documentation completeness
without changing what gets emitted into the generated Markdown.

### Data Model

Reuses the shared `ApiMark.Core.DocumentationCoverageResult` and
`ApiMark.Core.UndocumentedApiItem` types (relocated from this project into
`ApiMark.Core` so that `ApiMark.Cpp` and `ApiMark.Vhdl` can share the same
result shape — see the IDocumentationCoverageCapable design document under
the ApiMarkCore subsystem).
`Kind` values produced by this checker: `Type`, `Method`, `Property`, `Field`,
`Event`. `Kind` is a plain `string` rather than an enum, since each language
checker owns its own vocabulary of declaration kinds and the sole consumer
(`Program.cs`) only interpolates it into a display string.

**"Documented" bar**: A type or member is considered documented when
`XmlDocReader.GetSummary` returns a non-null, non-whitespace string for its
XML doc member identifier, **or** — for a member carrying
`System.CodeDom.Compiler.GeneratedCodeAttribute` (detected via
`DotNetEmitter.IsGeneratedCode`) — when it has a non-empty `<remarks>`
instead. The fallback exists because some source generators (e.g. the
`[GeneratedRegex]` partial-method generator) attach their own `<remarks>` to
the generated implementation, which silently replaces the author's
`<summary>` on the defining partial declaration in the compiled XML doc —
a Roslyn/source-generator quirk that cannot be fixed at the source level.
This fallback applies to coverage checking only (`HasDocumentation`); it does
not change what the emitted Markdown shows for the member's summary — a
`[GeneratedRegex]` method can pass `--enforce-docs` via its `<remarks>` while
its generated page still shows "*No description provided.*" for the summary
(with the remarks rendered separately, by the pre-existing, unrelated
remarks-rendering code path). Checking for complete `<param>`, `<returns>`,
or `<exception>` coverage remains explicitly out of scope and is noted as a
possible future enhancement.

**Implicit default constructors**: a class or record with no explicit constructor of its
own gets a compiler-synthesized implicit parameterless constructor that has
no source location an author could attach a `<summary>` to, and which CS1591
itself does not flag. `GetVisibleMembers` excludes it from enforcement via
`DotNetEmitter.IsImplicitDefaultConstructor`, which relies on debug symbols
(portable, embedded, or Windows PDB) being loaded for the assembly (see `DotNetGenerator`'s
`ReaderParameters.ReadSymbols` usage); if no symbols are available for a
given assembly, every constructor — implicit or explicit — is enforced as
before, since the detection conservatively declines to guess without symbols
(the IL of an implicit constructor and of an empty hand-written one is
identical). The same predicate makes `DotNetEmitter.GetMemberSummary` describe
the constructor with "Initializes a new instance of the `Type` class with
default values." in the generated Markdown, so a constructor shows that
sentence exactly when this check exempts it (unless it somehow has a summary of
its own, which then wins), and an undocumented constructor that is reported here
shows the no-description placeholder there.

**Delegate types**: the members of a delegate type (constructor, `Invoke`,
`BeginInvoke`, `EndInvoke`) are compiler-synthesized and cannot carry a
`<summary>`. `GetVisibleMembers` returns no members for a type where
`DotNetEmitter.IsDelegate` is `true`; the delegate type itself is still
checked by `CheckType`.

**Static constructors**: a static constructor written in source is a candidate
member (`DotNetEmitter.IsSpecialNameNonConstructor` is `false` for it, see
`DotNetEmitter.IsDeclaredStaticConstructor`), so it is checked like any other
method and reported as `Type.static Type()`. It is always private, so only the
`All` tier checks it, exactly the tier at which the emitters list it. The static
constructor the compiler synthesizes for static field initializers (its type is
`beforefieldinit`) has no source to document and is never checked.

### Key Methods

**Check** (internal static): Scans `assembly` for types and members at or
above `visibility` that lack a non-empty XML doc `<summary>`.

- *Parameters*: `AssemblyDefinition assembly` — the parsed assembly;
  `XmlDocReader xmlDocs` — the documentation index used for summary lookups;
  `ApiVisibility visibility` — the enforcement visibility tier, independent
  of any emission visibility tier; `bool includeObsolete` — when `false`
  (the default enforcement behavior), obsolete types/members are skipped;
  `IReadOnlyList<string> excludePatterns` — wildcard patterns identifying
  namespaces/types to skip entirely, mirroring the emission exclude filter.
- *Preconditions*: `assembly` and `xmlDocs` must be non-null and already
  fully parsed/loaded.
- *Postconditions*: Returns a `DocumentationCoverageResult` describing every
  undocumented item found and the total number of items checked. Does not
  mutate `assembly` or `xmlDocs`.
- *Algorithm*: Enumerates every top-level, non-nested type that is not
  compiler-generated, is not a `NamespaceDoc` carrier, passes the enforcement
  visibility tier, the obsolete filter, and the exclude-pattern filter —
  the same filter chain `DotNetGenerator.Parse` applies for emission, but
  re-evaluated at the (possibly different) enforcement tier. Each qualifying
  type is checked via `CheckType`.
  The obsolete filter is `DotNetEmitter.IsObsolete`, so the constructors the compiler marks
  obsolete only because their type has `required` members, and the ref structs it marks obsolete
  only because they are ref structs, are checked like any other constructor or type, while a
  source `[Obsolete]` still skips the member or type.

**CheckType** (private): Checks a single type (incrementing `checkedCount`
and recording a `Type` violation when its own summary is missing), then
checks all of its visible members via `GetVisibleMembers`, then recurses into
visible nested types. Nested-type visibility uses the `IsNested*` Mono.Cecil
flags rather than the top-level `IsPublic` flag, via `IsNestedTypeVisible`.

**GetVisibleMembers** (private): Enumerates methods, properties, fields, and
events of a type that satisfy the enforcement visibility tier and the
obsolete filter, reusing `DotNetEmitter.IsSpecialNameNonConstructor`,
`IsCompilerGenerated` (applied to methods and, like `DotNetEmitter`'s own
emission-side filter, to properties — excluding a record's synthesized
`EqualityContract` property, which carries `CompilerGeneratedAttribute` and
has no source location for a `<summary>`), `IsCompilerGeneratedField` (which
also excludes a field-like event's backing field, detected via
`CompilerGeneratedAttribute` since it shares the event's exact,
angle-bracket-free name), the `value__` backing
field exclusion for enums, and `DotNetEmitter.IsImplicitDefaultConstructor`
(to exclude the compiler-synthesized implicit parameterless constructor,
which has no source location an author could attach a `<summary>` to) — the
same shape as `DotNetEmitter.GetVisibleMembers` but parameterized on the
enforcement tier instead of an emitter instance's fixed emission tier. Unlike the emitter, it keeps
excluding every compiler-generated method, so the `Deconstruct`, `Equals(T)`, `==`, and `!=` members the
compiler synthesizes for a record, which the documentation lists
(`DotNetEmitter.IsListedRecordSynthesizedMember`) with standard summaries, are never reported: C# offers no
place to document them. An undocumented indexer is reported under its display name with its parameter
types (`Ns.T.Item[int]`). For a static class with
C# 14 extension blocks it leaves out the compiler-generated implementation methods
(`DotNetExtensionBlocks.IsImplementation`), which only carry an `<inheritdoc>` to their member, and
yields the visible extension members (`DotNetEmitter.GetExtensionCandidateMembers`) instead, so an
undocumented one is reported under the name `GetMemberDisplayName` gives it, which is the compiler's
CS1591 name (`Ns.E.extension(Receiver).Member()`). The blocks themselves are never checked, because
C# does not require their documentation.

**HasDocumentation** (private): Returns whether `provider` (an
`ICustomAttributeProvider` paired with its XML doc member `id`) counts as
documented for enforcement purposes — see the "Documented" bar section
above for the summary-or-remarks-fallback rule it implements. Called from
both the type-level and member-level checks in `CheckType`.

**IsTypeVisible / IsNestedTypeVisible** (private): Re-derive a local three-way
visibility switch (`Public`, `PublicAndProtected`, `All`) for top-level and nested
types. These are intentionally re-derived rather than reused from `DotNetEmitter`,
because `DotNetEmitter`'s type-visibility methods are instance-bound to a single,
fixed emission tier, while the enforcement tier is an independent,
caller-supplied parameter that may differ from it.

**IsMemberVisible** (private): Delegates to the static
`DotNetEmitter.IsMemberVisibleAtTier(member, tier)`, the single member rule the
emitters also use, so a member is checked exactly when it would be documented at the
same tier. In particular an explicit interface implementation, which is private in
metadata, is checked when the interface member it implements is visible at the tier
(its own accessibility, the interface's, each enclosing type's, and the interface's
type arguments; see *DotNetEmitter Design*); a `<summary>` or an `<inheritdoc/>`
(explicit or with `cref`) satisfies it, as for any other member. Nothing is inherited
implicitly: like an override, an explicit implementation without either is reported.

**ToKind** (private): Maps a Mono.Cecil member definition
(`MethodDefinition`, `PropertyDefinition`, `FieldDefinition`,
`EventDefinition`) to the corresponding `Kind` string label (`"Method"`,
`"Property"`, `"Field"`, `"Event"`). Any other `IMemberDefinition` falls back to
`"Method"` (`_ => "Method"`); the member enumeration only ever yields the four
concrete kinds above, so the fallback is a defensive default that keeps the
result well-formed rather than throwing.

`HasDocumentation` also returns true when `XmlDocReader.HasInheritDoc` reports a bare `<inheritdoc/>`, so
a member whose inherited summary cannot be resolved is not reported as undocumented.

### Error Handling

`Check` does not throw for missing documentation — every undocumented item is
simply recorded in the result rather than raising an exception. Malformed or
missing summaries are treated identically: `XmlDocReader.GetSummary`
returning `null` or an empty/whitespace-only string both count as
undocumented. Any exceptions from `XmlDocReader` construction (e.g. a missing
XML doc file) occur upstream in `DotNetGenerator.Parse`, before `Check` is
ever invoked.

### Dependencies

- **Mono.Cecil** — used to enumerate assembly-level type and member metadata
  (`AssemblyDefinition`, `TypeDefinition`, `IMemberDefinition` and its
  concrete subtypes).
- **DotNetEmitter** (static predicates) — reused for compiler-generated
  detection, `NamespaceDoc`-carrier detection, obsolete detection, delegate
  detection (`IsDelegate`, used to skip the synthesized members of delegate
  types), implicit
  default constructor detection (`IsImplicitDefaultConstructor`),
  generated-code detection (`IsGeneratedCode`, for the `<remarks>` fallback),
  member-id construction (`BuildTypeId`/`BuildMemberId`), member display-name
  formatting, and the shared member visibility rule (`IsMemberVisibleAtTier`).
- **DotNetGenerator** (static helpers) — reused for exclude-pattern
  compilation (`CompileExcludePatterns`) and matching (`IsExcluded`).
- **XmlDocReader** — used to look up each candidate type/member's `<summary>`
  text via `GetSummary`.
- **ApiMark.Core** — `DocumentationCoverageResult`, `UndocumentedApiItem`.

### Callers

- **DotNetGenerator.CheckDocumentationCoverage** (implements
  `IDocumentationCoverageCapable` from `ApiMark.Core`) — the sole caller. Must
  be invoked strictly between `Parse()` returning and `Emit()` being called,
  because `DotNetEmitter.Emit` disposes the parsed `AssemblyDefinition` via a
  `using` block that wraps its entire body. Throws `InvalidOperationException`
  when called before `Parse()` or when `EnforceDocsVisibility` was not
  configured.
- **Program.ReportDocumentationCoverage** (indirectly, via
  `DotNetGenerator.CheckDocumentationCoverage`) — reports the resulting
  `DocumentationCoverageResult` to the console and sets the process exit
  code when severity is `Error` and violations were found.

### External Interfaces

N/A — this is an internal class with no external interfaces exposed beyond
its assembly. It is surfaced to end users only indirectly, through the
`--enforce-docs`/`--enforce-docs-severity` CLI options and the
`ApiMarkEnforceDocs`/`ApiMarkEnforceDocsSeverity` MSBuild properties.
