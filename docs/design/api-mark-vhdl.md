# ApiMarkVhdl

![ApiMarkVhdl Structure](ApiMarkVhdlView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

## Architecture

ApiMarkVhdl provides VHDL language support. It reads a set of VHDL source
files, parses their declarations with ApiMark's own VHDL front end (a lexer,
a body skipper, and a declaration-level parser running on the ANTLR4 runtime),
pre-processes source lines to extract --! doc comments, and produces the
Markdown output defined by the Core interfaces. The system contains the
following units:

- **VhdlGenerator** — accepts `VhdlGeneratorOptions` specifying source file glob
  patterns, invokes `GlobFileCollector` to enumerate VHDL source files, reads each
  one only inside the folders of the selected files (through a FileScope scope),
  delegates parsing to `VhdlAstParser`, and returns a `VhdlEmitter` that writes the complete
  Markdown documentation.
- **VhdlAstModel** — group of immutable record types (`VhdlEntityDecl`,
  `VhdlArchitectureDecl`, `VhdlPackageDecl`, `VhdlTypeDecl`, `VhdlConstantDecl`,
  `VhdlSignalDecl`, `VhdlProcessDecl`, `VhdlComponentDecl`, `VhdlSubprogramDecl`, `VhdlParamDecl`, `VhdlParamDoc`,
  `VhdlPortDoc`, `VhdlGenericDoc`, `VhdlRecordFieldDoc`, `VhdlOtherDecl`, `VhdlPackageInstantiation`,
  `VhdlDocComment`, and the `VhdlSubprogramKind` and `VhdlOtherDeclKind` enums) that represent the
  parsed VHDL AST.
- **VhdlAstParser** — internal parser that pre-processes source lines to
  extract --! doc comments, runs the VhdlLexer and VhdlBodySkipper over the
  file, parses the remaining declarations with the generated `VhdlDeclParser`
  (from the hand-written grammar `VhdlDeclParser.g4`), walks the parse tree to
  collect entity, architecture, and package declarations, and returns a
  `VhdlFileModel`.
- **VhdlLexer** — the hand-written ANTLR4 lexer grammar `VhdlLexer.g4` and its
  base class `VhdlLexerBase`; splits a VHDL-2008 source file into a lossless
  token stream, with comments, whitespace, and tool directives on channels the
  parser does not see.
- **VhdlBodySkipper** — internal static class that replaces the body of every
  entity, architecture, package body, configuration, and context declaration
  in the token stream with a single body token, and reports invalid characters
  and unterminated block comments anywhere in the file, as well as structural
  errors (unclosed bodies, excessive parenthesis nesting).
- **VhdlEmitter** — `IApiEmitter` implementation that validates the mandatory
  factory argument and dispatches to the appropriate format-specific emitter.
- **VhdlEmitterGradualDisclosure** — writes one file per entity and package, with architectures
  rendered inline on entity detail pages, plus an `api.md` index page.
- **VhdlEmitterSingleFile** — writes all documentation into a single `api.md`
  file using heading levels offset by `EmitConfig.HeadingDepth`.
- **DocumentationCoverageChecker** — scans parsed file models for entities,
  ports, generics, packages, and package-level exports missing a
  documentation summary, powering the opt-in `--enforce-docs` CLI flag.
  **Known v1 simplifications**: public-interface-only (VHDL has no visibility
  tiers — `Public`/`PublicAndProtected`/`All` are all accepted but behave
  identically); architecture-internal signals/processes are not checked
  (not parsed into the AST model today — a deferred future enhancement);
  CLI-only (no MSBuild support, since `ApiMarkTask` has no VHDL language
  support at all). See the VhdlGenerator DocumentationCoverageChecker design
  document.

```mermaid
flowchart TD
    VhdlGenerator --> VhdlAstParser["VhdlAstParser (internal)"]
    VhdlGenerator --> GlobFileCollector["GlobFileCollector (ApiMarkCore)"]
    GlobFileCollector --> FileScope["FileScope (Shared Package)"]
    VhdlGenerator --> |reads sources through| FileScope
    VhdlGenerator --> VhdlEmitter
    VhdlAstParser --> VhdlLexer["VhdlLexer (generated from VhdlLexer.g4)"]
    VhdlAstParser --> VhdlBodySkipper
    VhdlAstParser --> VhdlDeclParser["VhdlDeclParser (generated from VhdlDeclParser.g4)"]
    VhdlLexer --> Antlr4Runtime["Antlr4.Runtime.Standard (OTS)"]
    VhdlBodySkipper --> Antlr4Runtime
    VhdlDeclParser --> Antlr4Runtime
    VhdlAstParser --> VhdlAstModel["VhdlAstModel (records)"]
    VhdlEmitter --> VhdlEmitterGradualDisclosure
    VhdlEmitter --> VhdlEmitterSingleFile
    VhdlEmitter --> IMarkdownWriterFactory
    VhdlGenerator --> DocumentationCoverageChecker
```

VhdlGenerator depends on VhdlAstParser and the ApiMarkCore interfaces.
VhdlAstParser runs a three-stage pipeline: VhdlLexer tokenizes the file,
VhdlBodySkipper collapses each design-unit body into one token, and the
generated VhdlDeclParser parses the remaining declarations into a parse tree,
which VhdlAstParser walks to produce the VhdlFileModel.

## External Interfaces

**IApiGenerator / IApiEmitter (provided)**: VhdlGenerator implements IApiGenerator
from ApiMarkCore; parsing is separated from emit via the two-stage pipeline.

- *Type*: In-process .NET public API.
- *Role*: Provider — ApiMarkTool constructs VhdlGenerator and calls the two-stage
  pipeline through the IApiGenerator / IApiEmitter interfaces.
- *Contract*: `VhdlGenerator(VhdlGeneratorOptions options)` constructs a
  configured generator; `IApiGenerator.Parse(IContext context)` parses all
  configured VHDL files and returns a `VhdlEmitter` (implements `IApiEmitter`);
  `IApiEmitter.Emit(IMarkdownWriterFactory factory, EmitConfig config, IContext context)`
  writes the full Markdown tree using the supplied factory and the format selected
  by `config`.
- *Constraints*: VhdlGeneratorOptions.LibraryName must be non-empty before calling
  Parse; Sources glob patterns must match at least one `.vhd` or `.vhdl` file at
  parse time — if no files are matched, an error is emitted via `context.WriteError`.

**ANTLR4 runtime (consumed)**: the VHDL front end runs on the
`Antlr4.Runtime.Standard` library.

- *Type*: In-process .NET library (Antlr4.Runtime.Standard NuGet package) executing
  the lexer and parser classes generated from ApiMark's own grammars.
- *Role*: Consumer — `VhdlAstParser` creates an `AntlrInputStream` from the source
  text, runs the generated `VhdlLexer`, passes the tokens through `VhdlBodySkipper`,
  feeds the result to the generated `VhdlDeclParser` through a `ListTokenSource` and
  `CommonTokenStream`, and walks the resulting parse tree explicitly.
- *Contract*: The lexer accepts any input and never raises a lexer error (invalid
  characters become error tokens); the parser accepts VHDL-2008 design-unit headers,
  entity generic and port clauses, and package declarations as defined by
  `VhdlDeclParser.g4`. Comments are kept on a separate channel, so doc comments are
  extracted by pre-processing source lines rather than from the parse tree.
- *Constraints*: The files in `VhdlAst/Grammar/Antlr/` are generated from the
  grammars and must not be modified by hand; the ANTLR4 tool version used to
  generate them must equal the runtime package version.

**IDocumentationCoverageCapable (provided)**: VhdlGenerator implements
IDocumentationCoverageCapable from ApiMarkCore.

- *Type*: In-process .NET public API.
- *Role*: Provider — ApiMarkTool calls `CheckDocumentationCoverage` when
  `--enforce-docs` is configured for the `vhdl` subcommand.
- *Contract*: `CheckDocumentationCoverage(string? enforceTier)` returns a
  `DocumentationCoverageResult` describing declarations missing a
  documentation summary, scoped to entities, ports, generics, packages, and
  package-level exports only (see the VhdlGenerator DocumentationCoverageChecker
  design document).
- *Constraints*: must be called after `Parse()`; CLI-only today — `ApiMarkTask`
  (MSBuild) has no VHDL language support and therefore never calls this
  interface.

## Dependencies

- **ApiMarkCore**: provides `IApiGenerator`, `IApiEmitter`, `EmitConfig`, `IContext`,
  `IMarkdownWriterFactory`, `GlobFileCollector`, `CompactHeadingMarkdownWriter`, and
  `MarkdownEscaper`.
- **Antlr4.Runtime.Standard**: NuGet package providing the ANTLR4 runtime that
  executes the lexer and parser generated from ApiMark's own VHDL grammars
  (`VhdlLexer.g4`, `VhdlDeclParser.g4`, written by DEMA Consulting, MIT license);
  used by VhdlLexer, VhdlBodySkipper, and VhdlAstParser. See the ANTLR4 OTS design
  document.
- **FileScope** (Shared Package): expands the `--source` patterns through
  `GlobFileCollector` without entering links to folders found while searching, and
  gives VhdlGenerator the read-only within-mode scope through which it reads the
  sources; see *FileScope*.

## Risk Control Measures

N/A - not a safety-classified software item.

## Data Flow

1. The caller (ApiMarkTool) constructs `VhdlGeneratorOptions` with
   LibraryName, Sources (glob patterns), and Description, then calls
   `VhdlGenerator.Parse(context)` to obtain a `VhdlEmitter`. The caller then
   passes an IMarkdownWriterFactory and an EmitConfig to
   `VhdlEmitter.Emit(factory, config, context)`.
2. VhdlGenerator calls `GlobFileCollector.Collect(_options.Sources, vhdlExtensions, cwd, context)`
   to build the selected-file set (each folder link not searched becomes a warning).
   If no files are matched, an error is emitted via `context.WriteError` and an empty
   `VhdlEmitter` is returned.
3. VhdlGenerator reads each file through a read-only FileScope scope in the within
   link mode rooted at the real folders of the selected files that are not links; a
   file whose real location is outside them is reported via `context.WriteError` and
   not read. It then calls `VhdlAstParser.Parse(filePath, sourceText)` for each file read.
   `VhdlAstParser` pre-processes the source lines to build
   a line-number-to-comment mapping, tokenizes the file with VhdlLexer,
   collapses the design-unit bodies with VhdlBodySkipper, parses the remaining
   declarations with the generated VhdlDeclParser, and walks the parse tree to
   collect `VhdlEntityDecl`, `VhdlArchitectureDecl`, and `VhdlPackageDecl` records.
   The type, subtype, constant, and signal declarations and labeled processes that
   VhdlBodySkipper locates directly in each architecture body are parsed one at a
   time into the architecture's internals (an item that does not parse is left out),
   and the first `--!` block with an `@file` tag becomes the file's documentation.
4. `VhdlAstParser` returns a `VhdlFileModel` containing all declarations
   found in the file, with associated doc comments extracted from --! annotations.
   When the file contains syntax errors, `VhdlAstParser.Parse` throws
   `InvalidOperationException`; `VhdlGenerator` catches the exception per file,
   emits an error message via `context.WriteError`, and continues parsing the
   remaining files, so a single malformed file does not abort the entire run.
5. VhdlGenerator collects all VhdlFileModel results and constructs a
   `VhdlEmitter` wrapping the options and file models.
6. When Emit is called, VhdlEmitter dispatches to `VhdlEmitterGradualDisclosure`
   or `VhdlEmitterSingleFile` based on `config.Format`.
7. For gradual disclosure: `factory.CreateMarkdown("", "api")` creates the index
   page; `factory.CreateMarkdown("", entityName)` creates each entity page (with
   architectures rendered inline); `factory.CreateMarkdown("", packageName)` creates
   each package page.
8. For single-file: `factory.CreateMarkdown("", "api")` is the only file created.
9. In both formats every VHDL name, including an extended identifier such as `\my*name\`, is
   escaped with `MarkdownEscaper` before it is written into a heading, link text, bold entry, or
   table cell, and types, values, definitions, and file names are code spans, so they render as
   declared and table cells stay on one line. Gradual pages are addressed by file name and carry
   no anchors; on a single-file page a heading id is the GitHub slug of the identifier as shown
   (`\bus*\` gets `bus`), numbered `-1`, `-2` on repeats, and escaping never changes it.
   Architectures are matched to entities with the VHDL identifier rules: basic identifiers
   without regard to case, extended identifiers exactly.

## Design Constraints

- Platform: .NET class library.
- Input reads: a source file is read only when its real location is inside, at any
  depth, the real folder of a selected source file that is not a link, so no pattern
  widens what may be read; links to folders found while expanding the patterns are not
  searched.
- Parse environment: VhdlLexer keeps comments on a separate channel that the
  parser does not see; doc comment extraction is performed by pre-processing
  source lines independently of the parse step.
- The files generated by ANTLR4 in `VhdlAst/Grammar/Antlr/` are never edited
  by hand; they are regenerated from `VhdlLexer.g4` and `VhdlDeclParser.g4` with the
  command in `VhdlAst/Grammar/README.md`.
- Syntax-error scope: design-unit headers, entity generic and port clauses, and
  package declarations are parsed and errors in their declaration structure are
  reported; type and value texts are matched as verbatim token runs and are checked
  only for valid characters and balanced parentheses.
  Design-unit bodies are only scanned for their end: `end` clauses are matched
  tolerantly, and the only body errors reported are a unit that is not closed
  before the end of the file and a unit end clause that arrives while a construct
  is still open.
  Invalid characters and unterminated block comments are reported anywhere in the
  file; statement-level errors inside bodies are not reported.
- Nesting limits: parentheses nested more than 256 levels outside design-unit
  bodies (VhdlBodySkipper) and parser rules nested more than 1,000 levels
  (`VhdlDeclParserBase`, for example deeply nested package declarations) are
  reported as errors, so a hostile file is skipped instead of overflowing the call
  stack.
- Error list limit: a parse-error message lists at most the first 100 errors of a
  file, followed by the number of errors not listed; only those first errors are
  kept in memory and the rest are counted.
- Unsupported language variants: PSL verification units (`vunit`, `vmode`,
  `vprop`), VHDL-AMS, VHDL-2019 additions (`view`, `'record`, conditional
  analysis), and the VHDL-87 replacement characters. VHDL-2019 formal generic type
  definitions (`type T is (<>)`, `type T is private`, ...) are accepted and not
  documented.
- VHDL identifiers are case-insensitive; entity and architecture names are preserved
  as-is from the source file for file naming.
- v1 scope: entities, architectures, packages, and package instantiations are documented;
  package bodies, configurations, and component declarations inside architectures are
  out of scope.
