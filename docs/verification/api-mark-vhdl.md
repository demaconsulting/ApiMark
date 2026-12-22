# ApiMarkVhdl

## Verification Approach

ApiMarkVhdl is verified with unit tests in `test/ApiMark.Vhdl.Tests/` that exercise
the VHDL generation pipeline using VHDL fixture files with --! doc comments
located in `test/ApiMark.Vhdl.Tests/Fixtures/`: `counter.vhd` (entity with generics,
ports, and inline doc comments), `mux.vhd` (entity with two architecture bodies),
`common_types.vhd` (package with types, constants, components, and subprograms),
`inverter_tb.vhd` (test bench entity with no generics or ports, a Test Abstract paragraph,
and `@test` tags), `sequencer.vhd` (an `@file` block and an architecture with documented,
undocumented, and nested internals), and `mode_select.vhd` (bullet, nested, and ordered lists
directly after text in the details). The
VHDL front end (VhdlLexer, VhdlBodySkipper, and the generated declaration parser on the
ANTLR4 runtime) is used as-is so verification proves the interaction between VHDL parsing,
doc comment extraction, and Markdown emission. Parser, lexer, and body-skipper unit tests
also parse short VHDL sources written inline by the tests. Emitter unit tests use
in-memory data (no file I/O) to verify output structure without invoking the parser.
Fixture files are located in the source tree via `[CallerFilePath]` resolution in
`FixturePaths`.

## Test Environment

Tests require a .NET runtime capable of running the `ApiMark.Vhdl` library and write access
to the temporary directory. No additional toolchain dependency is required — the ANTLR4
runtime is a NuGet package, and the generated lexer and parser are committed source files.

## Acceptance Criteria

- VHDL extended identifiers with Markdown-significant characters render literally in gradual and
  single-file output, and their heading ids are the slugs of the identifiers as declared.
- All ApiMarkVhdl tests pass with zero failures.
- The parser correctly extracts the entity name, generics, and ports from the counter fixture file,
  including the entity name `counter`.
- Preceding --! block comments are associated with entity declarations.
- Inline --! trailing comments are associated with port declarations and with generic declarations.
- The parser correctly extracts both architecture bodies from the mux fixture file.
- The parser correctly extracts a package declaration including types, constants,
  components, and subprograms from the common_types fixture file.
- The gradual-disclosure emitter creates an api index page and at least one entity page.
- When an entity has associated architectures, the gradual-disclosure emitter renders them
  inline on the entity detail page (not as separate files), including source-filename attribution.
- The single-file emitter creates exactly one file.
- A test bench entity documented with a Test Abstract and `@test` tags is rendered with the abstract
  as its own paragraph and the tests as a bulleted list under a Tests heading, with no empty Generics
  or Ports section and no literal `@test` text.
- A file with an `@file` block and an architecture with internals is rendered with the file
  description in the entity section and a list of only the documented architecture internals
  (types, constants, signals, labeled processes), without undocumented or nested ones and without
  literal `@file` text.
- The parser throws `InvalidOperationException` when given a file with invalid VHDL syntax in the
  structure of a parsed declaration, an invalid character or an unterminated block comment, or an
  unclosed design unit, and accepts statement-level
  errors inside design-unit bodies.
- The parser reports declaration texts verbatim, maps port directions, and accepts VHDL-2008
  declarations, documenting only constant generics.
- The methods of a protected type are documented with their signatures and `--!` documentation in both
  output formats, its body is not, and overloaded subprograms and methods are labeled with their parameter
  types.
- `DocumentationCoverageChecker` scans entities, generics, ports, packages, and
  their exported members (the VHDL public interface) for a missing
  documentation summary, at the `--enforce-docs` visibility tier; see the
  DocumentationCoverageChecker verification document under this subsystem for
  full acceptance criteria and test scenarios.

## Test Scenarios

**Parser returns entity from fixture file**: Verifies that `VhdlAstParser.Parse` returns
a non-empty entities list from the counter fixture file. Tested by
`VhdlAstParser_Parse_FixtureFile_ReturnsEntity`.

**Entity has generics**: Verifies that the counter entity has at least one generic parsed
correctly. Tested by `VhdlAstParser_Parse_FixtureFile_EntityHasGenerics`.

**Entity has ports**: Verifies that the counter entity has at least one port parsed
correctly. Tested by `VhdlAstParser_Parse_FixtureFile_EntityHasPorts`.

**Entity doc comment is parsed**: Verifies that the preceding --! block comment on the
counter entity is extracted and the Summary field is populated. Tested by
`VhdlAstParser_Parse_FixtureFile_EntityDocCommentParsed`.

**Ports have inline doc comments**: Verifies that at least one port has an inline --!
trailing comment parsed into a VhdlDocComment. Tested by
`VhdlAstParser_Parse_FixtureFile_PortsHaveInlineDocComments`.

**Mux fixture parses two architecture bodies**: Verifies that parsing `mux.vhd` returns
exactly two `VhdlArchitectureDecl` records. Tested by
`VhdlAstParser_Parse_MuxFixture_ParsesTwoArchitectures`.

**Package is returned from common_types fixture**: Verifies that parsing `common_types.vhd`
returns a `VhdlFileModel` with at least one package declaration. Tested by
`VhdlAstParser_Parse_CommonTypesFixture_ReturnsPackage`.

**Constructor null options throws**: Verifies that `VhdlGenerator(null)` throws
`ArgumentNullException`. Tested by
`VhdlGenerator_Constructor_NullOptions_ThrowsArgumentNullException`.

**Generator creates api entrypoint**: Verifies that the full pipeline produces an
`api.md` file. Tested by `VhdlGenerator_Generate_FixtureFile_CreatesApiEntrypoint`.

**Generator creates entity page**: Verifies that the full pipeline produces an entity
detail page. Tested by `VhdlGenerator_Generate_FixtureFile_CreatesEntityPage`.

**Generator renders test bench tests**: Verifies that the full pipeline, run in single-file format on
`inverter_tb.vhd`, writes the Test Abstract paragraph with a blank line between the `**Test Abstract**`
label and its text, a Tests heading with the two `@test`
descriptions as a bulleted list, no Generics or Ports heading, and no literal `@test` text. Tested by
`VhdlGenerator_Generate_InverterTbFixture_RendersTestsWithoutEmptySections`.

**Generator renders file description and architecture internals**: Verifies that the full pipeline,
run in single-file format on `sequencer.vhd`, writes the ``File `sequencer.vhd`: ...`` paragraph,
keeps the entity's own summary, lists exactly the documented enumeration and record types, constant,
signal, and labeled process of the architecture, and writes no undocumented signal or process, no
constant local to a function, no process nested in a generate, and no literal `@file` text. Tested by
`VhdlGenerator_Generate_SequencerFixture_DocumentsFileAndArchitectureInternals`.

**Generator renders doc comment lists**: Verifies that the full pipeline, run in single-file format on
`mode_select.vhd`, writes the entity details with a blank line before the bullet list and before the
ordered list, one item per line, and the nested item indented by two spaces. Tested by
`VhdlGenerator_Generate_ModeSelectFixture_RendersMarkdownLists`.

**Emitter null factory throws**: Verifies that `VhdlEmitter.Emit(null!, ...)` throws
`ArgumentNullException`. Tested by `VhdlEmitter_Emit_NullFactory_ThrowsArgumentNullException`.

**Gradual emitter creates api index page**: Verifies that the gradual disclosure emitter
creates the api index page. Tested by
`VhdlEmitterGradualDisclosure_Emit_MinimalData_CreatesApiIndexPage`.

**Gradual emitter creates entity page**: Verifies that the gradual disclosure emitter
creates an entity detail page. Tested by
`VhdlEmitterGradualDisclosure_Emit_MinimalData_CreatesEntityPage`.

**Gradual emitter api index contains library heading**: Verifies that the api index page
heading contains the library name. Tested by
`VhdlEmitterGradualDisclosure_Emit_MinimalData_ApiIndexContainsLibraryNameHeading`.

**Gradual emitter renders architectures inline on entity page**: Verifies that when an entity
has associated architectures, the gradual-disclosure emitter renders them as an inline section
on the entity detail page rather than creating separate architecture files. Also verifies that
the architecture paragraph includes the source filename for attribution. Tested by
`VhdlEmitterGradualDisclosure_Emit_WithArchitecture_EntityPageHasInlineArchitecturesSection`
and `VhdlEmitterGradualDisclosure_Emit_WithArchitecture_ArchitectureParagraphContainsFilename`.

**Single-file emitter creates exactly one writer**: Verifies that the single-file emitter
creates exactly one Markdown file. Tested by
`VhdlEmitterSingleFile_Emit_MinimalData_CreatesExactlyOneWriter`.

**Single-file emitter creates api file only**: Verifies that the single-file emitter
creates only the api.md file. Tested by
`VhdlEmitterSingleFile_Emit_MinimalData_CreatesApiFileOnly`.

**Syntax error rejects with exception**: Verifies that `VhdlAstParser.Parse` throws
`InvalidOperationException` when the source file contains invalid VHDL syntax, preventing
silently corrupt output. Tested by
`VhdlAstParser_Parse_InvalidVhdl_ThrowsInvalidOperationException`.

**Parser language coverage**: Verifies source-text preservation, port-direction mapping, acceptance
of VHDL-2008 declarations, and that body contents are neither documented nor syntax-checked. Tested
by the VhdlAstParser, VhdlLexer, and VhdlBodySkipper unit tests listed in their verification documents
under this subsystem, for example `VhdlAstParser_Parse_TypeAndValueText_PreservedVerbatim`,
`VhdlAstParser_Parse_PortModes_DirectionMapped`,
`VhdlAstParser_Parse_PackageGenericsAndInstantiations_Accepted`, and
`VhdlAstParser_Parse_StatementErrorInBody_Accepted`.

**Counter entity name is counter**: Verifies that `VhdlAstParser.Parse` returns the entity
name `counter` from the counter fixture file, confirming that entity names are extracted
correctly from source. Tested by
`VhdlAstParser_Parse_CounterFixture_EntityNameIsCounter`.

**Counter generics have inline doc comments**: Verifies that at least one generic in the
counter fixture has a non-empty inline --! doc comment, confirming that inline trailing
comments are associated with generic declarations as well as port declarations. Tested by
`VhdlAstParser_Parse_CounterFixture_GenericsHaveInlineDocComments`.

**Documentation-coverage enforcement scans the VHDL public interface**: Verifies that
`VhdlGenerator.CheckDocumentationCoverage` reports missing summaries on entities,
generics, ports, packages, and their exported members, treats the `Public`,
`PublicAndProtected`, and `All` enforcement tiers identically (since VHDL has no
visibility concept), and never flags architecture-internal types, constants, signals, or
processes (an implementation detail, at every tier). Full test-by-test detail is documented in the
DocumentationCoverageChecker verification document under this subsystem.

**Extended identifiers render literally**: Parses a temporary `.vhd` file declaring the entity
`\my*name\` with the port `\a|b\` and verifies, in gradual and single-file output, that the
heading is `\\my\*name\\`, the port cell is `\\a|b\\` (the pipe is escaped by the table writer),
and the slug of the heading equals the slug of the identifier as declared (requirement
`ApiMarkVhdl-RenderNamesLiterally`). Tested by
`VhdlGenerator_Generate_ExtendedIdentifiers_RenderLiterally`.

**Protected type methods and overload labels**: Parses a temporary `.vhd` file holding the issue example, a
package with a protected type (a procedure, an `impure` function, and two overloaded `set` procedures, with a
comment and a default value holding `end protected`), two overloaded package procedures `log`, and a package body
with the protected type body, and verifies that the single-file output lists each method with its kind, signature,
and `--!` summary, that the gradual-disclosure package page links the methods to their pages in
`counter_pkg/counter_t/`, that the overloads are labeled `set(string)`, `set(natural)`, `log(string)`, and
`log(string, natural)` in both formats, and that nothing of the bodies is documented (requirements
`ApiMarkVhdl-DocumentProtectedTypeMethods` and `ApiMarkVhdl-DistinguishOverloads`). Tested by
`VhdlGenerator_Generate_ProtectedTypeAndOverloads_MethodsDocumentedAndLabelsDistinct`.
