# ApiMarkCore

## Verification Approach

ApiMark.Core is verified with unit tests in `test/ApiMark.Core.Tests/` that exercise the
core output-contract interfaces and the output-folder guarantees in isolation. Tests use in-memory
test doubles from `test/ApiMark.Core.TestHelpers/` to confirm that callers can invoke
the full range of structured operations through the `IApiGenerator` and
`IMarkdownWriter` interfaces in a predictable sequence without depending on a specific
renderer or generator implementation. Additional system tests verify that a page path a
generator names, or a page list entry, can never lead a write or a deletion outside the output
folder. No MSBuild or external process involvement is required.

## Test Environment

N/A - standard test environment using the .NET test runner is sufficient for ApiMark.Core
unit tests.

## Acceptance Criteria

- All ApiMark.Core unit tests pass with zero failures.
- `IApiGenerator` implementations satisfy the contract and can be invoked through the
  interface reference.
- `IContext` implementations capture informational messages in `Lines` and error messages
  in `Errors` with no cross-channel contamination.
- `IMarkdownWriterFactory` can create writers for root and subfolder paths.
- `IMarkdownWriter` structured operations (headings, paragraphs, code blocks, tables,
  links) are forwarded with the correct values and sequence.
- A page path that would leave the output folder is rejected before anything is written,
  and a page list entry outside the output folder is never deleted.
- On a compact single-file page every heading id and every explicit anchor id is unique.
- Escaped code-derived text keeps the GitHub slug of the raw text, and escaped table cells keep one
  cell per column.
- An embedded Markdown document written below a page title through the file writer leaves one top
  heading, its own headings nested below it, its code block unchanged, and LF line endings only.
- `GlobFileCollector` collects files matching glob patterns: empty patterns return
  empty; bare-star segments apply language-extension filtering; absolute patterns work
  independently of working directory; exclusions remove files; non-existent roots
  return empty without throwing; results are sorted and deduplicated.
- `IDocumentationCoverageCapable` implementations satisfy the contract and can be
  invoked through the interface reference; `DocumentationCoverageResult` correctly
  derives `UndocumentedCount` and `HasViolations` from the supplied item list.

## Test Scenarios

**IContext contract routes messages to the correct channel**: Verifies that the
`IContext` interface contract is correctly implemented — informational messages reach
`Lines`, error messages reach `Errors`, and no cross-contamination occurs between
channels. This scenario is tested by `IContext_WriteLine_CapturesMessage_InLines`,
`IContext_WriteError_CapturesMessage_InErrors`, and
`InMemoryContext_WriteLineAndWriteError_RouteToSeparateChannels`.

**Generator contract is satisfied**: Verifies that a language-generator implementation
compiles against the `IApiGenerator` interface and can be invoked through an interface
reference, confirming the contract is correctly defined for downstream generators to
fulfill. This scenario is tested by
`ApiMarkCore_GeneratorContract_SupportedLanguage_CanBeInvoked`.

**Writer factory creates root and subfolder writers**: Verifies that
`IMarkdownWriterFactory` can create writers for both the root path and a subfolder
path, confirming that the factory contract supports the full output hierarchy required
by generators. This scenario is tested by
`ApiMarkCore_WriterFactory_CanCreate_RootAndSubfolderWriters`.

**Markdown writer contract renders consistently**: Verifies that structured content
operations (headings, paragraphs, code blocks, tables, links) are forwarded through
the `IMarkdownWriter` contract with the correct values and without loss of
structure. This scenario is tested by
`InMemoryMarkdownWriter_Write_AllOperations_RecordsInOrder`.

**Output stays inside the output folder**: Verifies that a page path whose folder or file
name is `..`, escapes through `..` segments, or names a drive is rejected with
`ArgumentException` before anything is written, and that page list entries that are rooted,
escape the folder, or are not pages are ignored and never deleted (requirement
`ApiMarkCore-KeepOutputInsideOutputFolder`). This scenario is tested by
`ApiMarkCore_WriterFactory_PagePathOutsideOutputFolder_IsRejected` and
`OutputManifest_Update_UnsafeEntries_NeverDeletesOutsideOrNonPageFiles`.

**GlobFileCollector discovers files via glob patterns**: Verifies that GlobFileCollector
correctly collects files matching inclusion patterns, applies language-extension filtering
for bare-star segments, supports absolute path patterns, removes files matched by
exclusion patterns, returns empty results for non-existent roots without throwing, and
returns a sorted, deduplicated list. These scenarios are tested by the
`GlobFileCollector_Collect_*` test cases in `GlobFileCollectorTests`.

**Emitter contract is callable through the interface**: Verifies that a language-emitter
implementation compiles against the `IApiEmitter` interface and that `Emit` can be
invoked through an interface reference, producing either multi-file or single-file output
depending on `EmitConfig.Format`. This scenario is tested by
`IApiEmitter_Emit_WithGradualDisclosure_ProducesMultipleFiles` and
`IApiEmitter_Emit_WithSingleFile_ProducesSingleApiMd`.

**Emit configuration defaults are correct**: Verifies that `EmitConfig` defaults to
`OutputFormat.GradualDisclosure` for `Format` and `1` for `HeadingDepth`, and that
out-of-range heading depths are rejected. This scenario is tested by
`EmitConfig_DefaultFormat_IsGradualDisclosure`, `EmitConfig_DefaultHeadingDepth_IsOne`,
`EmitConfig_HeadingDepth_BelowMinimum_ThrowsArgumentOutOfRangeException`, and
`EmitConfig_HeadingDepth_AboveMaximum_ThrowsArgumentOutOfRangeException`.

**Compact member entries have unique ids**: Verifies that the compact heading writer writes
headings below its maximum level as anchored bold entries, and that on a compact page every
heading id a renderer assigns and every anchor id is unique, checked against an independent
GitHub slugger (requirements `ApiMarkCore-CompactHeadingMarkdownWriter-ProvideCompactMemberEntries`
and `ApiMarkCore-PageAnchorAllocator-ProvidePageAnchorIds`). This scenario is tested by
`CompactHeadingMarkdownWriter_WriteHeading_BelowMaxLevel_WritesAnchoredBoldEntry` and
`ApiMarkCore_CompactPage_HeadingsAndAnchors_AllIdsUnique`.

**Escaping keeps ids and table cells intact**: Verifies that escaping C++ signatures, templates,
edge underscores, and VHDL extended identifiers never changes their GitHub slug, and that table
cells holding an escaped identifier and a code span with pipes, written through the file writer,
stay one cell per column (requirement `ApiMarkCore-MarkdownEscaper-ProvideMarkdownEscaping`). This
scenario is tested by `ApiMarkCore_MarkdownEscaping_EscapedHeading_KeepsSlugOfRawText` and
`ApiMarkCore_MarkdownEscaping_TableThroughFileWriter_WritesOneCellPerColumn`.

**Embedded Markdown nests below the page heading**: Writes a page title and then a README with a
byte order mark, CRLF line endings, `#` and `##` headings, and a fenced `#` comment through the real
file writer factory, and compares the exact page text: the README's headings at `##` and `###`, the
fence unchanged, and `\n` line endings only (requirement
`ApiMarkCore-MarkdownFragment-ProvideEmbeddedMarkdown`). This scenario is tested by
`ApiMarkCore_EmbeddedMarkdown_ReadmeThroughFileWriter_NestsBelowPageHeading`.

**Consistent page text form**: Opens a single-file page with compact members through the real file
writer factory, writes a heading, a type heading, a paragraph with `\r\n`, a member heading, and a
table with an empty cell, and compares the exact bytes of `api.md`: the duplicate-heading directive
first, `\n` line endings only, one blank line between blocks, `| |` for the empty cell, and one final
`\n` (requirement `ApiMarkCore-WriteConsistentPageText`). The expectation uses `\n` literals, so the
test checks the same bytes on Windows and Linux. This scenario is tested by
`ApiMarkCore_SingleFilePage_ThroughFileWriter_WritesLintCleanPage`.

**Documentation-coverage capability contract is satisfied**: Verifies that a
language-generator implementation compiles against the
`IDocumentationCoverageCapable` interface and can be invoked through an
interface reference, confirming the contract is correctly defined for
`DotNetGenerator`, `CppGenerator`, and `VhdlGenerator` to fulfill. This
scenario is tested by
`ApiMarkCore_DocumentationCoverageContract_SupportedLanguage_CanBeInvoked`.

**DocumentationCoverageResult derives counts correctly**: Verifies that
`DocumentationCoverageResult.UndocumentedCount` and `HasViolations` are
correctly derived from the supplied `UndocumentedApiItem` list, both when
violations are present and when the list is empty. This scenario is tested by
`DocumentationCoverageResult_WithUndocumentedItems_DerivesCountsCorrectly` and
`DocumentationCoverageResult_WithNoUndocumentedItems_HasViolationsIsFalse`.
