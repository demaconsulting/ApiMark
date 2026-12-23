## CppGenerator

![CppGenerator Structure](ApiMarkCppView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

CppGenerator implements `IApiGenerator` for C++ libraries. It collects the public
headers selected by `CppGeneratorOptions.ApiHeaderPatterns`, invokes
`ClangAstParser` on a temporary combined header, groups the resulting owned
namespace declarations, and returns a `CppEmitter` that can write either the
single-file or gradual-disclosure Markdown output.

### Data Model

**CppGeneratorOptions**: Configuration value object passed to the constructor.

- `Description`: `string` — optional library description emitted on `api.md`.
- `LibraryName`: `string` — library name used in the top-level heading.
- `PublicIncludeRoots`: `IReadOnlyList<string>` — include roots used both for clang
  `-I` arguments and canonical `#include` path derivation. The longest matching
  root wins when roots overlap. `Parse` normalizes each entry to its actual
  on-disk casing before any use, so an entry supplied with different casing than
  its on-disk spelling still resolves correctly on a case-sensitive file system.
- `ApiHeaderPatterns`: `IList<string>` — ordered gitignore-style include/exclude
  patterns used to select the documented public headers. Relative patterns are
  resolved from `WorkingDirectory` or the process CWD when `WorkingDirectory` is
  null. Absolute patterns are forwarded directly to `GlobFileCollector` without
  WorkingDirectory resolution, allowing headers outside the project tree to be
  selected. A pattern ending in `*` or `**` selects only header files.
- `WorkingDirectory`: `string?` — optional working-directory anchor for resolving
  relative `ApiHeaderPatterns`; default `null`, which means the current process
  working directory is used.
- `SystemIncludePaths`: `IReadOnlyList<string>` — system include directories passed
  to clang for type resolution only.
- `Defines`: `IReadOnlyList<string>` — preprocessor definitions forwarded as `-D`
  arguments.
- `CppStandard`: `string` — language standard passed to clang (e.g. `c++17`,
  `c++20`); defaults to `c++17`.
- `ClangPath`: `string?` — optional explicit clang path. When null or empty,
  discovery falls back to `APIMARK_CLANG_PATH`, PATH, `xcrun clang`, and Windows
  LLVM discovery.
- `ClangTimeoutMilliseconds`: `int?` — optional timeout (milliseconds) for the clang
  subprocess; defaults to `null`, meaning the `APIMARK_CLANG_TIMEOUT_MS` environment
  variable, then a built-in 120000ms default, applies.
- `AdditionalCompilerArguments`: `IReadOnlyList<string>` — raw trailing clang
  arguments used as an escape hatch for toolchain-specific switches (for example
  `--target=arm-none-eabi`). Passed to clang verbatim, in order, after every
  argument derived from the other options, so they can override them (such as
  `-std=`). Set from the tool's `--clang-arg` option and the MSBuild
  `ApiMarkClangArgs` property.
- `Visibility`: `ApiVisibility` — class-member visibility filter consumed later by
  `CppEmitter` during emission.
- `IncludeDeprecated`: `bool` — parse-time declaration filter controlling whether
  deprecated classes, free functions, enums, type aliases, concepts, and variables are retained.
- `EnforceDocsVisibility`: `ApiVisibility?` — optional documentation-coverage
  enforcement tier, independent of `Visibility` (which controls emission).
  Defaults to `null` (enforcement disabled). See the CppGenerator
  DocumentationCoverageChecker design document.
- `NamespaceDocs`: `IReadOnlyDictionary<string, string>` — Markdown namespace texts keyed by
  C++ qualified name (`mylib::io`, ordinal), an equal alternative to a Doxygen comment on the
  namespace. Defaults to empty; a blank text counts as no text. `WithPublicIncludeRoots` copies it.

### Key Methods

**CppGenerator constructor**: validates and stores a `CppGeneratorOptions`
instance for later parsing.

- *Parameters*: `CppGeneratorOptions options`.
- *Preconditions*: `options` must not be null; `LibraryName` must be non-empty;
  `PublicIncludeRoots` must contain at least one entry.
- *Postconditions*: the generator is ready to call `Parse`.

**CppGenerator.Parse**: collects the selected headers, invokes clang, applies the
parse-time deprecated filter, builds the known-type map, and returns a
`CppEmitter`.

- *Parameters*: `IContext context` — output channel for parse diagnostics.
- *Returns*: `IApiEmitter` implemented by `CppEmitter`.
- *Preconditions*: `context` must not be null; when `ApiHeaderPatterns` is empty,
  each configured public include root must exist on disk.
- *Postconditions*: the returned emitter contains all owned namespaces, classes,
  free functions, enums, type aliases, concepts, and namespace-scope variables from the selected headers; deprecated
  declarations are excluded during `CollectResultNamespace` when
  `IncludeDeprecated` is false; class-member visibility filtering is deferred to
  `CppEmitter` helper methods at emit time. The parsed namespace declarations are
  additionally cached on the generator instance so `CheckDocumentationCoverage`
  can be called afterward without re-parsing.
- *Algorithm*: Each `PublicIncludeRoots` entry is first normalized to its actual
  on-disk casing (`ApiMark.Core.PathHelpers.NormalizeCaseDirectory`, using a
  `directoryEntryCache` shared across every root) so a root supplied with
  different casing than its on-disk spelling still resolves correctly on a
  case-sensitive file system; unlike a manual trim-then-normalize composition,
  `NormalizeCaseDirectory` never corrupts a bare filesystem root (e.g. `C:\` or `/`)
  into an ambiguous drive-relative or empty path.
  A shallow copy of the options with the normalized
  roots substituted is then used for the remainder of `Parse`, including header
  discovery and the clang invocation, so both observe identical, correctly-cased
  roots. `CollectHeaderFiles(options, context)` builds the selected header set: without
  `ApiHeaderPatterns` it checks that every root exists (`DirectoryNotFoundException`
  otherwise) and calls `GlobFileCollector.CollectBelow` with the roots and the header
  extensions, which walks each root as the base of its own search (so a root name is
  never read as a pattern, and a root that is itself a link is searched) without
  entering links to folders found below it; with `ApiHeaderPatterns` it calls
  `GlobFileCollector.Collect` with the patterns and the working directory, which throws
  `FileNotFoundException` before clang runs when a pattern without wildcards names a
  missing file or a folder. Each folder
  link that is not searched is written to `context` as a `Warning:` line, so a link loop
  cannot hang the run or document a header twice, and a header reached through two
  include folders that are one folder (one is a link to the other) is collected once
  (`GlobFileCollector` keeps one name per file identity), so a header without an
  include guard is not given to clang twice. `ClangAstParser` then writes a
  combined header that includes every selected file;
  `ClangAstParser.Parse` returns `CppCompilationResult`; `CheckForErrors`
  separates public-header failures from system-header diagnostics;
  `CollectResultNamespace` groups declarations by namespace key (the qualified name with `::` replaced by `.`, or
  `CppEmitter.GlobalNamespaceKey` for the global namespace, whose display name is `(global namespace)` and whose
  qualified name stays empty, so its declarations are never qualified); `AttachNamespaceFiles`
  then walks `NamespaceDocs` in ordinal order against the namespaces that have a page (matched by
  qualified name; the global namespace is never matched): a blank text is skipped, a name without a
  page writes coded warning `APIMARK002` through `IContext.WriteWarning` and is ignored, a namespace
  that also has a doc comment fails `Parse` with `InvalidOperationException` naming it, and every
  other text is parsed with `MarkdownFragment.Parse` and set as `NamespaceDeclarations.File`; the known-type
  map is flattened from namespaces, nested classes, and type aliases; a
  `CppTypeLinkResolver` and `CppEmitter` (constructed with the same
  normalized-roots options) are returned. The constructed `CppTypeLinkResolver`
  accumulates references to external (non-library, non-`std`) types encountered
  during `CppEmitter` execution; the emitter renders them in an `External Types`
  section on each affected page.

**CppGenerator.CheckDocumentationCoverage** (`IDocumentationCoverageCapable`):
scans the namespace declarations cached by the most recent `Parse` call for
declarations lacking a Doxygen summary, at a caller-supplied enforcement tier
independent of `Visibility`. See the CppGenerator DocumentationCoverageChecker
design document for the scan algorithm.

- *Parameters*: `string? enforceTier` — the enforcement tier
  (`"Public"`/`"PublicAndProtected"`/`"All"`), or `null`/empty to fall back to
  `CppGeneratorOptions.EnforceDocsVisibility`.
- *Returns*: a `DocumentationCoverageResult` describing every undocumented
  declaration found.
- *Preconditions*: must be called after `Parse` has completed successfully.
- *Postconditions*: does not mutate any cached parse state; may be called
  multiple times with different tiers.

### External Interfaces

#### IApiGenerator (provided)

- *Type*: in-process .NET interface.
- *Role*: provider.
- *Contract*: `Parse(IContext)` returns an `IApiEmitter` (implemented by `CppEmitter`).
- *Constraints*: `options` must not be null; `LibraryName` must be non-empty;
  `PublicIncludeRoots` must contain at least one entry.

#### IDocumentationCoverageCapable (provided)

- *Type*: in-process .NET interface (ApiMarkCore).
- *Role*: provider.
- *Contract*: `CheckDocumentationCoverage(string? enforceTier)` returns a
  `DocumentationCoverageResult`.
- *Constraints*: must be called after `Parse` has completed successfully; throws
  `ArgumentException` for an unrecognized `enforceTier` value and
  `InvalidOperationException` when called before `Parse` or when no tier is
  configured via either the parameter or `CppGeneratorOptions.EnforceDocsVisibility`.

#### IContext (consumed)

- *Type*: in-process .NET interface.
- *Role*: consumer.
- *Contract*: output channel for parse diagnostics and progress messages.
- *Constraints*: must not be null.

### Error Handling

- `ArgumentNullException` — thrown by the constructor when `options` is null; thrown
  by `Parse` when `context` is null.
- `ArgumentException` — thrown by the constructor when `LibraryName` is empty or
  `PublicIncludeRoots` is empty; thrown by `CheckDocumentationCoverage` when
  `enforceTier` is set but not a recognized `ApiVisibility` value.
- `DirectoryNotFoundException` — thrown when a configured include root does not
  exist and default header enumeration is used.
- `ArgumentException` — propagated from `GlobFileCollector` when an
  `ApiHeaderPatterns` entry cannot be parsed; the message names the pattern.
- `FileNotFoundException` — propagated from `GlobFileCollector` when an
  `ApiHeaderPatterns` entry without wildcards names a file that does not exist or
  names a folder; thrown before clang runs, and the message names each such pattern.
- `InvalidOperationException` — propagated when clang cannot be located, emits no
  usable JSON, or public headers produce hard parse failures; thrown by
  `CheckDocumentationCoverage` when called before `Parse`, or when neither
  `enforceTier` nor `CppGeneratorOptions.EnforceDocsVisibility` is set; thrown by `Parse`,
  naming the namespace, when a namespace has both a `NamespaceDocs` text and a doc comment.
- A `NamespaceDocs` text for a qualified name without a namespace page is not an error: it
  writes coded warning `APIMARK002` and is ignored.

### Dependencies

- **IApiGenerator** — implemented from ApiMarkCore.
- **IDocumentationCoverageCapable** — implemented from ApiMarkCore.
- **MarkdownFragment** (ApiMarkCore) — parses each `NamespaceDocs` text once during `Parse`.
- **CppAstModel** — immutable record types received from `ClangAstParser` and
  stored while building the known-type map and grouping namespaces.
- **GlobFileCollector** — performs gitignore-style header selection and the link-safe
  search below the include roots (through the FileScope Shared Package).
- **ClangAstParser** — parses the selected headers into `CppCompilationResult`.
- **CppEmitter** — returned by `Parse` to emit Markdown output.
- **PathHelpers** — `NormalizeCaseDirectory` resolves each `PublicIncludeRoots` entry to
  its actual on-disk casing before existence checks, header discovery, and clang invocation.
- **CppTypeLinkResolver** — constructed from the flattened known-type map and
  passed into `CppEmitter`.
- **DocumentationCoverageChecker** — performs the actual documentation-coverage
  scan on behalf of `CheckDocumentationCoverage`.
- **clang** — consumed indirectly through `ClangAstParser`.

### Callers

- **Program** — constructs `CppGenerator` from CLI or MSBuild options, calls
  `Parse` before invoking `IApiEmitter.Emit`, and — when `--enforce-docs` is
  configured — calls `CheckDocumentationCoverage` between `Parse` and `Emit`
  via the `IDocumentationCoverageCapable` interface.
