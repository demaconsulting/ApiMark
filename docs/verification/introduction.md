# Introduction

This document describes how each software item in ApiMark is verified — local systems and their units, and the OTS
software items and Shared Packages that the product depends on. For each item it names the test scenarios that verify
its requirements. A reviewer can confirm coverage completeness without reading test code.

## Purpose

The purpose of this document is to describe how ApiMark verification is organized so reviewers can
confirm that each software item has a defined test strategy before implementation evidence is
reviewed. The document identifies the planned verification level for each item, the expected test
environment, and the scenarios that demonstrate correct Markdown generation behavior.

## Scope

Local items:

- **ApiMarkCore**: system-level verification of the core output-contract interfaces.
- **IApiGenerator**: unit verification of the language-generator contract interface.
- **IMarkdownWriterFactory**: unit verification of the Markdown writer factory interface.
- **FileMarkdownWriterFactory**: unit verification that the file-backed factory creates
  writer instances rooted at the configured output directory, rejects path traversal, and
  replaces pages in one step without writing through a link.
- **IMarkdownWriter**: unit verification of the Markdown output interface.
- **FileMarkdownWriter**: unit verification that the file-backed writer produces correct
  Markdown syntax for all write operations.
- **CompactHeadingMarkdownWriter**: unit verification that the decorator passes shallow
  headings through, writes deeper headings as anchored bold entries with ids unique on the page,
  and forwards every other write.
- **MarkdownText**: unit verification that raw API text is escaped so it renders literally,
  with only the characters that would form Markdown syntax escaped, and that heading ids are built
  and numbered per page as GitHub builds and numbers them.
- **PageAnchorAllocator**: unit verification of GitHub slugs, renderer numbering of headings, and
  anchors numbered past every heading and earlier anchor of a page.
- **MarkdownEscaper**: unit verification that code-derived text is escaped to render literally,
  that pipes are left to the table writer, and that code spans use a fence the code cannot close.
- **IContext**: unit verification of the output-channel contract interface.
- **PathHelpers**: unit verification of the on-disk case normalization utility.
- **OutputManifest**: unit verification of the page list: recording written pages, deleting
  stale pages while keeping every folder, keeping unlisted and temporary files, rejecting unsafe entries,
  linked folders and pages replaced by links, case-only renames, undeletable pages, unreadable page
  lists, keep mode, and keyed page lists of outputs that share a folder.
- **SymbolNameRegistry**: unit verification of the symbol-name registry, file-name rules and link-path helper.
- **IApiEmitter**: unit verification of the language-emitter contract interface.
- **EmitConfig**: unit verification of the emit-configuration value object and output-format enum.
- **GlobFileCollector**: unit verification of glob-based file discovery — inclusion and exclusion
  patterns, absolute and relative path support, bare-star extension inference, non-existent root
  tolerance, and sorted deduplicated output.
- **ApiMarkCpp**: system-level verification of the C++ documentation generation pipeline.
- **CppGenerator**: unit verification of header discovery, visibility filtering, Doxygen comment
  rendering, and Markdown output generation.
- **CppAstModel**: unit verification of the C++ AST data model records that hold parsed type,
  function, and namespace information.
- **ClangAstParser**: unit verification that the clang invocation, JSON AST parsing, and
  declaration-provenance filtering produce the expected structured AST.
- **CppEmitter**: unit verification of the dispatch logic that routes to the format-specific
  C++ emitter.
- **CppEmitterGradualDisclosure**: unit verification of multi-file gradual-disclosure C++ output
  generation across namespaces, types, and member detail pages.
- **CppEmitterSingleFile**: unit verification of combined single-file C++ API reference output.
- **CppTypeLinkResolver**: unit verification that C++ type strings are resolved to correct intra-doc
  Markdown links.
- **ApiMarkDotNet**: system-level verification of the .NET documentation generation pipeline.
- **DotNetGenerator**: unit verification of type discovery, visibility filtering, per-member
  detail-page emission, and Markdown output generation.
- **DotNetAstModel**: unit verification of the data structure that holds pre-parsed assembly data
  between the parse and emit phases.
- **DotNetEmitter**: unit verification of the dispatch logic that selects single-file or
  gradual-disclosure output based on the configured format.
- **DotNetEmitterGradualDisclosure**: unit verification of multi-file gradual-disclosure .NET output
  generation across namespaces, types, and member detail pages.
- **DotNetEmitterSingleFile**: unit verification of combined single-file .NET API reference output.
- **TypeLinkResolver**: unit verification that Mono.Cecil type references are resolved to correct
  intra-doc Markdown links.
- **XmlDocReader**: unit verification that XML documentation files produced by the C# compiler are
  parsed and indexed correctly for use during emission.
- **TypeNameSimplifier**: unit verification of the eleven-rule CLR type-name simplification logic.
- **DocumentationCoverageChecker**: unit verification of the documentation-coverage scan that
  identifies undocumented types and members at a caller-supplied enforcement visibility tier.
- **ApiMarkVhdl**: system-level verification of the VHDL documentation generation pipeline.
- **VhdlGenerator**: unit verification of source-file discovery via glob patterns, `--!` doc-comment
  extraction, and Markdown output generation.
- **VhdlAstModel**: unit verification of the data types that represent parsed VHDL entity,
  architecture, and package declarations.
- **VhdlAstParser**: unit verification that declaration parsing (through the VHDL lexer, body skipper,
  and declaration grammar) and `--!` doc-comment extraction produce the expected structured AST, and that
  syntax errors are reported.
- **VhdlLexer**: unit verification of the VHDL-2008 token stream, channels, tick handling, and lossless
  tokenization.
- **VhdlBodySkipper**: unit verification that design-unit bodies are collapsed into single tokens and that
  structural errors are reported.
- **VhdlEmitter**: unit verification of the dispatch logic that routes to the format-specific
  VHDL emitter.
- **VhdlEmitterGradualDisclosure**: unit verification of multi-file gradual-disclosure VHDL output
  generation across entities, architectures, and packages.
- **VhdlEmitterSingleFile**: unit verification of combined single-file VHDL API reference output.
- **ApiMarkMsbuild**: system-level verification of the MSBuild task that spawns the
  ApiMark.Tool process for documentation generation.
- **ApiMarkTask**: unit verification of MSBuild property forwarding and task invocation.
- **ApiMarkTool**: system-level verification of the CLI entry point.
- **Cli**: subsystem-level verification of command-line argument parsing and context construction.
- **Context**: unit verification of argument parsing, option storage, and output routing.
- **HelpCommand**: unit verification of the built-in `help` command, the shipped help cards, and
  their printed line width.
- **SelfTest**: subsystem-level verification of the self-validation subsystem.
- **Validation**: unit verification of the self-test execution logic.
- **Program**: unit verification of CLI argument parsing, language dispatch, and error handling.

Out of scope: verification documents are not produced for the test projects themselves —
they are the means of verification, not subjects of it. Build pipeline CI configuration
and the internal implementation of OTS items and Shared Packages are also excluded.

## Folder Layout

```text
test/
├── ApiMark.Core.TestHelpers/  - in-memory test doubles for Core contracts
├── ApiMark.Core.Tests/        - unit tests for Core contracts
├── ApiMark.DotNet.Tests/      - unit tests for DotNetGenerator and TypeNameSimplifier
├── ApiMark.Cpp.Tests/         - unit tests for CppGenerator
├── ApiMark.Vhdl.Tests/        - unit tests for VhdlGenerator
├── ApiMark.MSBuild.Tests/     - unit tests for ApiMarkTask
├── ApiMark.MSBuild.PackageTests/ - integration tests for the MSBuild NuGet package
├── ApiMark.Tool.Tests/        - integration tests for the CLI tool
├── ApiMark.DotNet.Fixtures/   - multi-target fixture assembly for DotNet integration tests
└── ApiMark.Cpp.Fixtures/      - C++ fixture headers for CppGenerator integration tests
```

OTS items:

- **Mono.Cecil**: integration verification that assembly-reading and metadata APIs used by
  ApiMark.DotNet are available and interpreted correctly.
- **clang**: integration verification that the clang executable invoked by ApiMarkCpp is available
  and produces AST output that ApiMark can parse correctly.
- **DemaConsulting.TestResults**: integration verification that the test-result recording and
  serialization APIs used by the SelfTest subsystem produce correct TRX and JUnit XML output.
- **DemaConsulting.HelpCards**: integration verification that the help command, the card
  validator, and the example runner used by the Cli subsystem and its tests work with the shipped
  help cards.
- **Antlr4.Runtime.Standard**: integration verification that the ANTLR4 runtime correctly executes the
  lexer and parser generated from ApiMark's own VHDL grammars, verified indirectly through the
  VhdlLexer, VhdlBodySkipper, and VhdlAstParser test suites.
- **Microsoft.Extensions.FileSystemGlobbing**: integration verification that the glob
  pattern matching APIs used by GlobFileCollector correctly match and exclude files,
  verified indirectly through the GlobFileCollector test suite.
- **OTS tools** (BuildMark, CanvasNet, FileAssert, LintMark, Pandoc, ReqStream, ReviewMark,
  SarifMark, SonarMark, SonarScanner, SysML2Tools, TextLint, VersionMark, WeasyPrint, xUnit, and
  YamlLint): verified by the evidence they produce in CI, namely their self-validation results,
  FileAssert checks of their output, or, for xUnit, the test run itself.

Shared Packages:

- **DemaConsulting.FileScope**: verification through the tests of ApiMarkCore and ApiMarkTool that
  use its link-safe page creation, atomic page list writes, link-safe checks and deletions, path
  containment, and scratch folders.

## Companion Artifact Structure

Local items have parallel artifacts in:

- Requirements: `docs/reqstream/api-mark-core.yaml`,
  `docs/reqstream/api-mark-core/i-api-generator.yaml`,
  `docs/reqstream/api-mark-core/i-api-emitter.yaml`,
  `docs/reqstream/api-mark-core/emit-config.yaml`,
  `docs/reqstream/api-mark-core/i-context.yaml`,
  `docs/reqstream/api-mark-core/i-markdown-writer-factory.yaml`,
  `docs/reqstream/api-mark-core/i-markdown-writer.yaml`,
  `docs/reqstream/api-mark-core/path-helpers.yaml`,
  `docs/reqstream/api-mark-core/symbol-name-registry.yaml`,
  `docs/reqstream/api-mark-core/compact-heading-markdown-writer.yaml`,
  `docs/reqstream/api-mark-core/markdown-text.yaml`,
  `docs/reqstream/api-mark-core/page-anchor-allocator.yaml`,
  `docs/reqstream/api-mark-core/markdown-escaper.yaml`,
  `docs/reqstream/api-mark-core/glob-file-collector.yaml`,
  `docs/reqstream/api-mark-cpp.yaml`,
  `docs/reqstream/api-mark-cpp/cpp-generator.yaml`,
  `docs/reqstream/api-mark-cpp/cpp-ast-model.yaml`,
  `docs/reqstream/api-mark-cpp/clang-ast-parser.yaml`,
  `docs/reqstream/api-mark-cpp/cpp-emitter.yaml`,
  `docs/reqstream/api-mark-cpp/cpp-emitter-gradual-disclosure.yaml`,
  `docs/reqstream/api-mark-cpp/cpp-emitter-single-file.yaml`,
  `docs/reqstream/api-mark-cpp/cpp-type-link-resolver.yaml`,
  `docs/reqstream/api-mark-dot-net.yaml`,
  `docs/reqstream/api-mark-dot-net/dot-net-generator.yaml`,
  `docs/reqstream/api-mark-dot-net/type-name-simplifier.yaml`,
  `docs/reqstream/api-mark-dot-net/dot-net-ast-model.yaml`,
  `docs/reqstream/api-mark-dot-net/dot-net-emitter.yaml`,
  `docs/reqstream/api-mark-dot-net/dot-net-emitter-gradual-disclosure.yaml`,
  `docs/reqstream/api-mark-dot-net/dot-net-emitter-single-file.yaml`,
  `docs/reqstream/api-mark-dot-net/type-link-resolver.yaml`,
  `docs/reqstream/api-mark-dot-net/xml-doc-reader.yaml`,
  `docs/reqstream/api-mark-dot-net/documentation-coverage-checker.yaml`,
  `docs/reqstream/api-mark-vhdl.yaml`,
  `docs/reqstream/api-mark-vhdl/vhdl-generator.yaml`,
  `docs/reqstream/api-mark-vhdl/vhdl-ast-model.yaml`,
  `docs/reqstream/api-mark-vhdl/vhdl-ast-parser.yaml`,
  `docs/reqstream/api-mark-vhdl/vhdl-lexer.yaml`,
  `docs/reqstream/api-mark-vhdl/vhdl-body-skipper.yaml`,
  `docs/reqstream/api-mark-vhdl/vhdl-emitter.yaml`,
  `docs/reqstream/api-mark-vhdl/vhdl-emitter-gradual-disclosure.yaml`,
  `docs/reqstream/api-mark-vhdl/vhdl-emitter-single-file.yaml`,
  `docs/reqstream/api-mark-msbuild.yaml`,
  `docs/reqstream/api-mark-msbuild/api-mark-task.yaml`,
  `docs/reqstream/api-mark-tool.yaml`,
  `docs/reqstream/api-mark-tool/program.yaml`,
  `docs/reqstream/api-mark-tool/cli.yaml`,
  `docs/reqstream/api-mark-tool/cli/context.yaml`,
  `docs/reqstream/api-mark-tool/cli/help-command.yaml`,
  `docs/reqstream/api-mark-tool/self-test.yaml`,
  `docs/reqstream/api-mark-tool/self-test/validation.yaml`
- Design: `docs/design/api-mark-core.md`, `docs/design/api-mark-core/i-api-generator.md`,
  `docs/design/api-mark-core/i-api-emitter.md`,
  `docs/design/api-mark-core/emit-config.md`,
  `docs/design/api-mark-core/i-context.md`,
  `docs/design/api-mark-core/i-markdown-writer-factory.md`,
  `docs/design/api-mark-core/i-markdown-writer.md`,
  `docs/design/api-mark-core/path-helpers.md`,
  `docs/design/api-mark-core/symbol-name-registry.md`,
  `docs/design/api-mark-core/compact-heading-markdown-writer.md`,
  `docs/design/api-mark-core/markdown-text.md`,
  `docs/design/api-mark-core/page-anchor-allocator.md`,
  `docs/design/api-mark-core/markdown-escaper.md`,
  `docs/design/api-mark-core/glob-file-collector.md`,
  `docs/design/api-mark-cpp.md`, `docs/design/api-mark-cpp/cpp-generator.md`,
  `docs/design/api-mark-cpp/cpp-ast-model.md`,
  `docs/design/api-mark-cpp/clang-ast-parser.md`,
  `docs/design/api-mark-cpp/cpp-emitter.md`,
  `docs/design/api-mark-cpp/cpp-emitter-gradual-disclosure.md`,
  `docs/design/api-mark-cpp/cpp-emitter-single-file.md`,
  `docs/design/api-mark-cpp/cpp-type-link-resolver.md`,
  `docs/design/api-mark-dot-net.md`, `docs/design/api-mark-dot-net/dot-net-generator.md`,
  `docs/design/api-mark-dot-net/type-name-simplifier.md`,
  `docs/design/api-mark-dot-net/dot-net-ast-model.md`,
  `docs/design/api-mark-dot-net/dot-net-emitter.md`,
  `docs/design/api-mark-dot-net/dot-net-emitter-gradual-disclosure.md`,
  `docs/design/api-mark-dot-net/dot-net-emitter-single-file.md`,
  `docs/design/api-mark-dot-net/type-link-resolver.md`,
  `docs/design/api-mark-dot-net/xml-doc-reader.md`,
  `docs/design/api-mark-dot-net/documentation-coverage-checker.md`,
  `docs/design/api-mark-vhdl.md`,
  `docs/design/api-mark-vhdl/vhdl-generator.md`,
  `docs/design/api-mark-vhdl/vhdl-ast-model.md`,
  `docs/design/api-mark-vhdl/vhdl-ast-parser.md`,
  `docs/design/api-mark-vhdl/vhdl-lexer.md`,
  `docs/design/api-mark-vhdl/vhdl-body-skipper.md`,
  `docs/design/api-mark-vhdl/vhdl-emitter.md`,
  `docs/design/api-mark-vhdl/vhdl-emitter-gradual-disclosure.md`,
  `docs/design/api-mark-vhdl/vhdl-emitter-single-file.md`,
  `docs/design/api-mark-msbuild.md`,
  `docs/design/api-mark-msbuild/api-mark-task.md`,
  `docs/design/api-mark-tool.md`, `docs/design/api-mark-tool/program.md`,
  `docs/design/api-mark-tool/cli.md`, `docs/design/api-mark-tool/cli/context.md`,
  `docs/design/api-mark-tool/cli/help-command.md`,
  `docs/design/api-mark-tool/self-test.md`, `docs/design/api-mark-tool/self-test/validation.md`
- Verification: `docs/verification/api-mark-core.md`,
  `docs/verification/api-mark-core/i-api-generator.md`,
  `docs/verification/api-mark-core/i-api-emitter.md`,
  `docs/verification/api-mark-core/emit-config.md`,
  `docs/verification/api-mark-core/i-context.md`,
  `docs/verification/api-mark-core/i-markdown-writer-factory.md`,
  `docs/verification/api-mark-core/i-markdown-writer.md`,
  `docs/verification/api-mark-core/path-helpers.md`,
  `docs/verification/api-mark-core/symbol-name-registry.md`,
  `docs/verification/api-mark-core/compact-heading-markdown-writer.md`,
  `docs/verification/api-mark-core/markdown-text.md`,
  `docs/verification/api-mark-core/page-anchor-allocator.md`,
  `docs/verification/api-mark-core/markdown-escaper.md`,
  `docs/verification/api-mark-core/glob-file-collector.md`,
  `docs/verification/api-mark-cpp.md`,
  `docs/verification/api-mark-cpp/cpp-generator.md`,
  `docs/verification/api-mark-cpp/cpp-ast-model.md`,
  `docs/verification/api-mark-cpp/clang-ast-parser.md`,
  `docs/verification/api-mark-cpp/cpp-emitter.md`,
  `docs/verification/api-mark-cpp/cpp-emitter-gradual-disclosure.md`,
  `docs/verification/api-mark-cpp/cpp-emitter-single-file.md`,
  `docs/verification/api-mark-cpp/cpp-type-link-resolver.md`,
  `docs/verification/api-mark-dot-net.md`,
  `docs/verification/api-mark-dot-net/dot-net-generator.md`,
  `docs/verification/api-mark-dot-net/type-name-simplifier.md`,
  `docs/verification/api-mark-dot-net/dot-net-ast-model.md`,
  `docs/verification/api-mark-dot-net/dot-net-emitter.md`,
  `docs/verification/api-mark-dot-net/dot-net-emitter-gradual-disclosure.md`,
  `docs/verification/api-mark-dot-net/dot-net-emitter-single-file.md`,
  `docs/verification/api-mark-dot-net/type-link-resolver.md`,
  `docs/verification/api-mark-dot-net/xml-doc-reader.md`,
  `docs/verification/api-mark-dot-net/documentation-coverage-checker.md`,
  `docs/verification/api-mark-vhdl.md`,
  `docs/verification/api-mark-vhdl/vhdl-generator.md`,
  `docs/verification/api-mark-vhdl/vhdl-ast-model.md`,
  `docs/verification/api-mark-vhdl/vhdl-ast-parser.md`,
  `docs/verification/api-mark-vhdl/vhdl-lexer.md`,
  `docs/verification/api-mark-vhdl/vhdl-body-skipper.md`,
  `docs/verification/api-mark-vhdl/vhdl-emitter.md`,
  `docs/verification/api-mark-vhdl/vhdl-emitter-gradual-disclosure.md`,
  `docs/verification/api-mark-vhdl/vhdl-emitter-single-file.md`,
  `docs/verification/api-mark-msbuild.md`,
  `docs/verification/api-mark-msbuild/api-mark-task.md`,
  `docs/verification/api-mark-tool.md`, `docs/verification/api-mark-tool/program.md`,
  `docs/verification/api-mark-tool/cli.md`, `docs/verification/api-mark-tool/cli/context.md`,
  `docs/verification/api-mark-tool/cli/help-command.md`,
  `docs/verification/api-mark-tool/self-test.md`,
  `docs/verification/api-mark-tool/self-test/validation.md`
- Source: `src/ApiMark.Core/`, `src/ApiMark.Cpp/`, `src/ApiMark.DotNet/`,
  `src/ApiMark.Vhdl/`, `src/ApiMark.MSBuild/`, `src/ApiMark.Tool/`
- Tests: `test/ApiMark.Core.TestHelpers/`, `test/ApiMark.Core.Tests/`, `test/ApiMark.Cpp.Tests/`,
  `test/ApiMark.DotNet.Tests/`, `test/ApiMark.Vhdl.Tests/`,
  `test/ApiMark.MSBuild.Tests/`, `test/ApiMark.MSBuild.PackageTests/`, `test/ApiMark.Tool.Tests/`
- Fixtures: `test/ApiMark.DotNet.Fixtures/`, `test/ApiMark.Cpp.Fixtures/`

OTS items have integration and usage artifacts parallel to the system folders: `docs/reqstream/ots/mono-cecil.yaml`,
  `docs/reqstream/ots/dema-consulting-test-results.yaml`, `docs/reqstream/ots/antlr4.yaml`,
  `docs/reqstream/ots/file-system-globbing.yaml`, `docs/reqstream/ots/help-cards.yaml`

- Design: `docs/design/ots/clang.md`, `docs/design/ots/mono-cecil.md`,
  `docs/design/ots/dema-consulting-test-results.md`, `docs/design/ots/antlr4.md`,
  `docs/design/ots/file-system-globbing.md`, `docs/design/ots/help-cards.md`
- Verification: `docs/verification/ots/clang.md`, `docs/verification/ots/mono-cecil.md`,
  `docs/verification/ots/dema-consulting-test-results.md`, `docs/verification/ots/antlr4.md`,
  `docs/verification/ots/file-system-globbing.md`, `docs/verification/ots/help-cards.md`

OTS tools have the same artifacts in an `ots/tools/` folder: `docs/reqstream/ots/tools/{tool-name}.yaml`,
`docs/design/ots/tools/{tool-name}.md`, and `docs/verification/ots/tools/{tool-name}.md`.

Shared Packages have the same artifacts in a `shared/` folder parallel to the system and OTS folders:
`docs/reqstream/shared/{package-name}.yaml`, `docs/design/shared/{package-name}.md`, and
`docs/verification/shared/{package-name}.md`.

Review-sets are defined in `.reviewmark.yaml`.

## References

N/A - no external specification is required to describe this repository-specific verification
baseline.
