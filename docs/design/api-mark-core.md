# ApiMarkCore

![ApiMarkCore Structure](ApiMarkCoreView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

## Architecture

ApiMarkCore is a shared-contracts system. It defines the interfaces, output
conventions, and path helpers that all other systems depend on.
There is no system-level executable logic — the system exists to give callers a
single, stable definition of the two-stage generation pipeline interfaces, the
markdown-writing interfaces, and the file-based implementations that write and
clean up the output folder through the FileScope Shared Package.

```mermaid
flowchart TD
    IApiGenerator --> |Parse returns| IApiEmitter
    EmitConfig
    OutputFormat
    IContext
    IMarkdownWriterFactory
    IMarkdownWriter
    GlobFileCollector --> |expands patterns through| FileScope
    GlobFileCollector --> |warns via| IContext
    FileMarkdownWriterFactory --> |implements| IMarkdownWriterFactory
    FileMarkdownWriter --> |implements| IMarkdownWriter
    CompactHeadingMarkdownWriter --> |decorates| IMarkdownWriter
    CompactHeadingMarkdownWriter --> |strips heading content and allocates ids with| PageAnchorAllocator
    MarkdownEscaper
    MarkdownFragment --> |finds heading syntax with| MarkdownEscaper
    MarkdownFragment --> |writes headings and text through| IMarkdownWriter
    IMarkdownWriterFactory --> |creates| IMarkdownWriter
    FileMarkdownWriterFactory --> |writes through| FileScope
    FileMarkdownWriterFactory --> |validates with| FileNameRules
    OutputManifest --> |checks and deletes through| FileScope
    OutputManifest --> |validates with| FileNameRules
    OutputManifest --> |warns via| IContext
    IApiEmitter --> |Emit uses| IMarkdownWriterFactory
    IApiEmitter --> |Emit uses| EmitConfig
    IApiEmitter --> |Emit uses| IContext
    IDocumentationCoverageCapable --> |returns| DocumentationCoverageResult
    DocumentationCoverageResult --> |contains| UndocumentedApiItem
```

ApiMarkDotNet, ApiMarkCpp, and ApiMarkVhdl each implement IApiGenerator. The `Parse` method returns an `IApiEmitter` (a
private nested class) that holds the parsed symbol model. The caller then calls `IApiEmitter.Emit` with an `EmitConfig`
and `IMarkdownWriterFactory` to write the documentation tree. ApiMarkTool directly consumes IApiGenerator;
ApiMarkMsbuild spawns ApiMarkTool as a child process and never calls IApiGenerator in-process. `PathHelpers` is a public
utility — consumed in-process by ApiMarkDotNet and ApiMarkCpp for on-disk case normalization — rather than an
internal-only implementation detail. Output files are written, contained, checked, and deleted through the FileScope
Shared Package (`FileMarkdownWriterFactory`, `FileMarkdownWriter`, `OutputManifest`). GlobFileCollector
is a public static utility consumed by ApiMarkCpp and ApiMarkVhdl to discover source files using glob patterns,
expanded with the loop-safe glob of the FileScope Shared Package.
`IDocumentationCoverageCapable` is an optional capability interface implemented by `DotNetGenerator`, `CppGenerator`,
and `VhdlGenerator`; ApiMarkTool tests for it via `generator is IDocumentationCoverageCapable` to keep the
`--enforce-docs` CLI wiring language-agnostic. `OutputManifest` is a public static utility that ApiMarkTool calls
after `Emit` with the files `FileMarkdownWriterFactory` reports as written: it keeps the run's page list in the output
folder and deletes the pages that list named before that this run did not write again, but never a page that another
output's page list in the folder names.

## External Interfaces

**IApiGenerator (provided)**: First stage of the two-stage pipeline — parses
symbol data for a configured software component.

- *Type*: In-process .NET public API.
- *Role*: Provider — ApiMarkCore publishes this interface; ApiMarkDotNet,
  ApiMarkCpp, and ApiMarkVhdl implement it; ApiMarkTool consumes it directly. ApiMarkMsbuild
  spawns ApiMarkTool as a child process and does not call this interface
  in-process.
- *Contract*: `IApiEmitter Parse(IContext context)` — parses the configured
  software component and returns an `IApiEmitter` ready to emit. No output
  files are written by `Parse`.
- *Constraints*: The implementing class creates no I/O during Parse; callers
  supply a valid, configured context.

**IApiEmitter (provided)**: Second stage of the two-stage pipeline — writes
the complete Markdown documentation tree.

- *Type*: In-process .NET public API.
- *Role*: Provider — ApiMarkCore publishes this interface; language emitter
  nested classes implement it; ApiMarkTool consumes it by calling `Emit` on
  the value returned from `IApiGenerator.Parse`.
- *Contract*: `void Emit(IMarkdownWriterFactory factory, EmitConfig config,
  IContext context)` — writes the complete Markdown tree for a parsed component
  using the supplied factory and configuration. For
  `OutputFormat.GradualDisclosure`, the output MUST include a file named
  `api.md` as the fixed entrypoint plus separate namespace, type, and member
  pages. For `OutputFormat.SingleFile`, a single `api.md` file contains all
  content at the heading levels specified by `EmitConfig.HeadingDepth`.
- *Constraints*: `factory` must not be null; `config` and `context` must not
  be null.

**EmitConfig (provided)**: Immutable value object carrying output-format
configuration for the emit stage.

- *Type*: In-process .NET public API (sealed class, init-only properties).
- *Role*: Provider — ApiMarkCore publishes this type; ApiMarkTool constructs
  it from CLI options; language emitters read it inside `IApiEmitter.Emit`.
- *Contract*: `Format` (`OutputFormat`) — selects between
  `GradualDisclosure` (default) and `SingleFile`; `HeadingDepth` (`int`,
  default 1) — absolute heading level of the first heading in single-file
  output, which every other heading moves with; `Title` (`string?`, default
  `null`) — replacement text for the top heading in both formats;
  `OmitTitle` (`bool`, default `false`) — leaves the single-file top heading
  out and promotes every other heading by one level; `CompactMembers` (`bool`,
  default `false`) — writes the single-file member level as anchored entries
  instead of headings.

**SingleFilePage (public)**: Opens the one page of single-file output for every language.

- *Type*: In-process .NET public API (static class).
- *Role*: Shared utility — the single-file emitters of ApiMarkCpp, ApiMarkDotNet, and
  ApiMarkVhdl open their `api.md` writer with it, so the page starts the same way in every language.
- *Contract*: `IMarkdownWriter Open(IMarkdownWriterFactory factory, EmitConfig config, int maxHeadingLevel)`
  creates `api.md` at the output root, wraps it in `CompactHeadingMarkdownWriter` when
  `CompactMembers` is set, and writes `DuplicateHeadingsDirective`
  (`<!-- markdownlint-disable MD024 -->`) as its first block, because a whole API on one page
  repeats heading texts by design. See `docs/design/api-mark-core/emit-config.md`.
- *Constraints*: With compact members, an invalid level throws before the page is created.

**IContext (provided)**: Minimal output channel for informational and error messages.

- *Type*: In-process .NET public API.
- *Role*: Provider — ApiMarkCore publishes this interface; ApiMarkTool's `Cli.Context`
  implements it; language generators consume it via the `Parse` and `Emit`
  method parameters.
- *Contract*: `void WriteLine(string message)` — writes an informational message;
  `void WriteError(string message)` — writes an error or warning message;
  `void WriteWarning(string code, string message)` (default method) — writes the
  coded warning line `Warning {code}: {message}` through `WriteLine`, the format the
  MSBuild task turns into an MSBuild warning with that code.
- *Constraints*: All methods accept non-null strings; the implementing
  class owns all routing decisions (console, log file, in-memory capture, etc.).

**IMarkdownWriterFactory (provided)**: Factory interface for creating per-file Markdown writers.

- *Type*: In-process .NET public API.
- *Role*: Provider — ApiMarkCore publishes this interface; callers inject it into
  `IApiEmitter.Emit`; language emitters call it to open individual output files.
- *Contract*: `IMarkdownWriter CreateMarkdown(string subFolder, string name)` —
  creates and returns a writer for the file at `subFolder/name.md`. Pass an empty
  string for subFolder to create a root-level file.
- *Constraints*: The caller completes each returned IMarkdownWriter once its page is
  finished and is responsible for disposing it. The factory creates output directories as
  needed.

**IMarkdownWriter (provided)**: Per-file Markdown writing interface.

- *Type*: In-process .NET public API (IDisposable).
- *Role*: Provider — ApiMarkCore publishes this interface; language generators call
  its write methods to append structured content; implementations publish the page
  on Complete and release the file on Dispose, discarding a page that was not completed.
- *Contract*: WriteHeading, WriteSignature, WriteParagraph, WriteTable,
  WriteCodeBlock, WriteLink, and Complete methods — see IMarkdownWriter Unit Design for
  full signatures.
- *Constraints*: Each method appends content to the current output file in call
  order; callers invoke methods in document order, call Complete when the page is
  finished, and dispose the writer.

**IDocumentationCoverageCapable (provided)**: Optional capability interface for
language generators that support documentation-coverage enforcement.

- *Type*: In-process .NET public API.
- *Role*: Provider — ApiMarkCore publishes this interface; ApiMarkDotNet's
  `DotNetGenerator`, ApiMarkCpp's `CppGenerator`, and ApiMarkVhdl's
  `VhdlGenerator` implement it; ApiMarkTool consumes it via
  `generator is IDocumentationCoverageCapable` rather than downcasting to a
  specific language generator type, keeping the `--enforce-docs` CLI wiring
  language-agnostic.
- *Contract*: `DocumentationCoverageResult CheckDocumentationCoverage(string?
  enforceTier)` — scans the API surface parsed by the most recent `Parse` call
  for declarations missing a documentation summary, at the tier identified by
  `enforceTier` (or the implementation's own configured default when
  `enforceTier` is null/empty).
- *Constraints*: each implementation owns parsing and validating its own
  `enforceTier` vocabulary — .NET and C++ interpret it as a three-tier
  visibility (`Public`, `PublicAndProtected`, `All`) mapped onto their
  respective accessibility models; VHDL has no visibility concept at all, so
  it accepts the same three-word vocabulary purely for CLI consistency but
  treats all three values identically. Implementations throw
  `ArgumentException` for an unrecognized tier value and
  `InvalidOperationException` when called before `Parse` has completed or when
  no enforcement tier is configured by either the parameter or the
  implementation's own options.

**DocumentationCoverageResult / UndocumentedApiItem (provided)**: Shared,
language-agnostic result types for a documentation-coverage scan.

- *Type*: In-process .NET public API (`DocumentationCoverageResult` is a
  sealed class; `UndocumentedApiItem` is a sealed record).
- *Role*: Provider — ApiMarkCore publishes these types; every
  `IDocumentationCoverageCapable` implementation returns
  `DocumentationCoverageResult`; ApiMarkTool's
  `Program.ReportDocumentationCoverage` consumes it to print violations and
  set the process exit code.
- *Contract*: `DocumentationCoverageResult(IReadOnlyList<UndocumentedApiItem>
  undocumentedItems, int checkedCount)` — `UndocumentedItems`,
  `CheckedCount`, `UndocumentedCount`, and `HasViolations` expose the scan
  outcome. `UndocumentedApiItem(string Kind, string DisplayName)` — `Kind` is
  a plain, language-owned display label (e.g. `"Type"`, `"Function"`,
  `"Entity"`) rather than a shared enum across languages, since the only
  consumer of `Kind` (`Program.cs`) interpolates it directly into a display
  string without switching on it.
- *Constraints*: immutable once constructed; `Kind` values are not validated
  against a shared vocabulary — each language checker defines its own set.

### Utilities

**PathHelpers (public)**: Public static utility providing cross-platform on-disk case
normalization of input paths, used directly by other systems.

**SymbolNameRegistry (public)**: Registry that assigns every generated page a unique, legal
file name before any file or link is written; **FileNameRules** is its character-level
escaping and legality check, and **LinkPath** builds relative link paths. Used by the
language emitters for naming and by `FileMarkdownWriterFactory` for validation. See
`docs/design/api-mark-core/symbol-name-registry.md` and
`docs/design/api-mark-core/file-naming-rules.md`.

- *Type*: In-process .NET public API.
- *Role*: Shared utility — `ApiMark.DotNet.DotNetGenerator` and `ApiMark.DotNet.ExternalXmlDocResolver`
  use `NormalizeCase`/`Comparer` to deduplicate and compare reference-assembly
  search directories regardless of platform or file-system case sensitivity;
  `ApiMark.Cpp.CppEmitter` and `ApiMark.Cpp.CppAst.ClangAstParser` use the same
  pair to resolve include-path and ownership-filtering comparisons. See
  `docs/design/api-mark-core/path-helpers.md` for the full unit design.
- *Contract*: `string NormalizeCase(string path, Dictionary<string, string[]>? directoryEntryCache = null)`
  resolves a path to its actual on-disk casing. `StringComparer Comparer`
  exposes the case-sensitive comparer to use once paths have been normalized.
- *Constraints*: `NormalizeCase` is best-effort
  for segments that do not exist on disk, and a caller-supplied
  `directoryEntryCache` is not synchronized on the caller's behalf.

**OutputManifest (public)**: Public static utility that keeps one output's page list
(`.apimark-manifest`, or `.apimark-manifest-<key>`) in an output folder and removes that output's
stale pages.

- *Type*: In-process .NET public API.
- *Role*: Shared utility — ApiMarkTool's `Program` calls it once per run, after the emitter
  has written the pages, with `FileMarkdownWriterFactory.WrittenFiles` and the `--manifest-key`
  value; `Context` and `Validation` use its key and name checks.
- *Contract*: `const string FileName`; `const int MaxKeyLength`; `bool IsValidKey(string? key)`;
  `string GetFileName(string? key)`; `bool IsPageListFile(string fileName)`;
  `string? FindPeerSharingFolder(Scope workingDirectory, string outputDirectory, IReadOnlyCollection<string> peerDirectories)`
  returns the peer folder that is, after links, short names, and case, the output folder;
  `void Update(string outputDirectory, string? key, IReadOnlyCollection<string> writtenFiles, bool removeStale, IContext context)`
  (and the same without `key`, for the plain list) lists the written pages in the key's list and, when `removeStale` is
  `true`, deletes the pages that list named before that were not written again and that no other page list in the folder
  names, then the folders this leaves empty and the temporary files of killed writes once they are 10 minutes old.
  See `docs/design/api-mark-core/output-manifest.md`.
- *Constraints*: deletes only listed, unchanged `.md` entries that stay inside the output folder and
  are not a link or behind a link inside it (decided by a FileScope block-mode scope on the handles it
  opened, so a link that appears during the check is refused too), each only as the file whose content it
  checked; never deletes a temporary file other than FileScope's own leftovers of killed writes;
  never deletes a page another page list names; deletes no page without an earlier list, when the
  earlier list cannot be read, when another list cannot be read, or when the new list cannot be written
  (the new list is written before any page is deleted); one run at a time per folder.

**CompactHeadingMarkdownWriter (public)**: `IMarkdownWriter` decorator that writes
headings below a maximum level as `<a id="{id}"></a>**{text}**` entries, with ids unique among
every heading id and anchor id of the page, and forwards everything else to the wrapped writer.

- *Type*: In-process .NET public API.
- *Role*: Shared utility — the single-file emitters of ApiMarkCpp, ApiMarkDotNet, and
  ApiMarkVhdl have their `api.md` writer wrapped in it (by `SingleFilePage.Open`) when
  `EmitConfig.CompactMembers` is set.
- *Contract*: `CompactHeadingMarkdownWriter(IMarkdownWriter inner, int maxHeadingLevel)`;
  implements `IMarkdownWriter` and owns `inner`. `ValidateMaxHeadingLevel(int)` applies the
  constructor's level check (0 to `MaxHeadingLevelLimit`, which is 6) on its own, so a caller
  can reject a level before opening the writer to wrap. See
  `docs/design/api-mark-core/compact-heading-markdown-writer.md`.
- *Constraints*: Not thread-safe, like every `IMarkdownWriter`; one instance per file. The page
  is held in memory until `Complete`, when the entry ids are allocated and the page is written to
  `inner`.

**PageAnchorAllocator (public)**: Per-page allocator of heading and explicit anchor ids, so that
no two ids of a Markdown page are equal.

- *Type*: In-process .NET public API.
- *Role*: Shared utility — `CompactHeadingMarkdownWriter` uses it for every heading and anchor of
  a compact single-file page, and the .NET gradual-disclosure emitter for the overload,
  combined-member, and operator anchors its pages and cref links use; the language emitters can
  use it for any page that mixes headings and explicit anchors.
- *Contract*: `static string Slug(string text)` returns the GitHub (github-slugger) base id of
  raw or Markdown-escaped text; `string AddHeading(string text)` records a heading in page order
  and returns the id a renderer gives it; `string AddAnchor(string text)` returns an anchor id
  numbered past every heading id and earlier anchor id, or `""` when no anchor is to be written.
  The internal `TrimHeadingContent` strips heading content as `Slug` does, for
  `CompactHeadingMarkdownWriter`'s entry text. See `docs/design/api-mark-core/page-anchor-allocator.md`.
- *Constraints*: every heading must be added before the first anchor (`AddHeading` then throws
  `InvalidOperationException`); not thread-safe; one instance per page.

**MarkdownEscaper (public)**: Stateless static utility that makes code-derived text render
literally in Markdown and keeps Markdown prose from rendering headings.

- *Type*: In-process .NET public API.
- *Role*: Shared utility — the C++ and VHDL emitters and `CppTypeLinkResolver` escape every
  name, signature, and type they write into headings, lists, link texts, paragraphs, and table
  cells with `Escape`; the .NET emitters (through `DotNetEmitter.EscapeMarkdownHeading`) and
  `XmlDocReader` escape every name, default value, and prose cref label with `EscapeCompact`;
  `XmlDocReader` escapes the heading syntax of doc-comment prose with `EscapeHeadingSyntax`.
- *Contract*: `static string Escape(string text)` backslash-escapes the characters that would
  change the rendering, leaves `|` for the table writer and in-word `_` as written, and joins
  line breaks; `static string EscapeCompact(string text)` applies the same rules except that it
  leaves balanced square brackets not followed by `(` unescaped (escaping unpaired brackets and
  link-shaped pairs), so `int[]` stays compact and the text stays intact inside a link label;
  `static string CodeSpan(string code)` returns an inline code span with a fence the code cannot
  close. The slug of escaped text equals the slug of the raw text, so escaping never changes a
  heading id. `static string EscapeHeadingSyntax(string markdown)` adds a backslash to every ATX
  heading line and setext underline of Markdown prose outside fenced code blocks, keeping every
  other construct and every line ending, so prose never adds a heading (and heading id) to a page.
  See `docs/design/api-mark-core/markdown-escaper.md`.
- *Constraints*: `Escape`, `EscapeCompact`, and `CodeSpan` are not for doc-comment text, which is
  Markdown; apply them once, to raw text, and never to text placed in a code span.
  `EscapeHeadingSyntax` is for Markdown prose and is idempotent. All are pure and thread-safe.
  The internal `FindHeadingSyntax` exposes the same line scanner to `MarkdownFragment`.

**MarkdownFragment (public)**: Immutable parsed form of a user-written Markdown document, such as
a package README used as the landing text of `api.md`, to be embedded below a page heading.

- *Type*: In-process .NET public API (sealed class).
- *Role*: Shared utility — the six `api.md` writers of ApiMarkDotNet, ApiMarkCpp, and ApiMarkVhdl
  write the library description through it.
- *Contract*: `static MarkdownFragment Parse(string markdown)` removes a byte order mark, converts
  line endings to LF, and splits the document into its top-level ATX and setext headings and the
  text between them; `int Write(IMarkdownWriter writer, int topHeadingLevel)` writes the shallowest
  heading at `topHeadingLevel` and the others at their offsets, clamped at 6, through
  `WriteHeading`, and the text through `WriteParagraph`, and returns the number of headings
  written; `IsEmpty` and `HasHeadings` describe the document. Code blocks, raw HTML, and links are
  kept; heading syntax in block quotes and list items is escaped. See
  `docs/design/api-mark-core/markdown-fragment.md`.
- *Constraints*: pure, no I/O; a document without headings is written as one paragraph equal to
  its input. Thread-safe.

**GlobFileCollector (public utility)**: Stateless public static utility for discovering
files on the filesystem using gitignore-style glob patterns.

- *Type*: In-process .NET public API.
- *Role*: Shared utility — ApiMarkCpp and ApiMarkVhdl call it to convert caller-supplied
  `--includes`, `--api-headers`, and `--source` inputs into a deduplicated list of absolute
  file paths in a fixed order.
- *Contract*: `IReadOnlyList<string> Collect(IEnumerable<string> patterns,
  IEnumerable<string> languageExtensions, string workingDirectory, IContext context)` — evaluates
  the ordered inclusion and exclusion patterns against the filesystem and returns the matching
  absolute paths; `CollectBelow(folders, languageExtensions, context)` returns every language file
  below the given folders; `GetReadRoots(files)` names the real folders of the selected files that
  are not links, from which a caller may read them. Links to folders found while
  searching are not entered and
  are reported as `Warning:` lines through the context.
- *Constraints*: Non-existent roots are silently skipped; the last matching pattern decides and
  `!`-prefixed patterns exclude; include patterns ending in `*` or `**` select only language files;
  an invalid pattern throws `ArgumentException` naming it.

## Dependencies

ApiMarkCore depends on `DemaConsulting.FileScope` (Shared Package) via
`FileMarkdownWriterFactory`, `FileMarkdownWriter`, and `OutputManifest`, which keep page paths and
page list entries inside the output folder, create pages and check, read, write, and delete in the
output folder without following links inside it, and via `GlobFileCollector`, which expands the
input patterns with FileScope's loop-safe glob. See *FileScope* for the integration and
usage design of this Shared Package.

## Risk Control Measures

N/A - not a safety-classified software item.

## Data Flow

ApiMarkCore does not process data at runtime. Its contribution to the overall data
flow is:

1. Language generators parse symbol data by reading assembly or header files during
   `IApiGenerator.Parse`. CppGenerator and VhdlGenerator use GlobFileCollector to
   discover which source files to parse based on caller-supplied glob patterns.
2. Language emitters write Markdown content by calling IMarkdownWriter methods in
   document order inside `IApiEmitter.Emit`.
3. ApiMarkTool invokes `IApiGenerator.Parse` then `IApiEmitter.Emit` to trigger the
   full two-stage pipeline for a configured component. ApiMarkMsbuild triggers
   generation by spawning ApiMarkTool as a child process.
4. Each page is published in one step when the emitter completes its writer; a writer disposed
   without completion (an emitter that threw partway) publishes nothing, so the earlier page
   stays. ApiMarkTool passes the pages that `FileMarkdownWriterFactory` reports as published to
   `OutputManifest.Update`, which replaces the page list in one step and then deletes stale pages.

## Design Constraints

- Platform: targets a supported .NET LTS release as a class library; no platform-specific code.
- Deterministic page text: every page is written in one form on every operating system (`\n`
  line endings, one blank line between blocks, one final line ending, `| |` for an empty table
  cell), by `FileMarkdownWriter`, the one place where page text is written, so emitters need not
  normalize the text they pass (see *FileMarkdownWriter*). The page list uses `\n` too.
- No in-memory document model: Core defines only interfaces and their file-system
  implementations; language-specific generators own all in-memory state.
- Stable API surface: changes to IApiGenerator, IApiEmitter, EmitConfig,
  IMarkdownWriterFactory, or IMarkdownWriter method signatures require corresponding
  updates in all implementing systems.
