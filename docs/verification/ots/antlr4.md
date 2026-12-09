## ANTLR4

### Verification Approach

The ANTLR4 runtime (`Antlr4.Runtime.Standard`) is verified in ApiMark indirectly, through the unit
tests of the units that run on it: `VhdlLexerTests`, `VhdlBodySkipperTests`, and `VhdlAstParserTests`
in `test/ApiMark.Vhdl.Tests/`. These tests run the lexer and parser that ANTLR4 generated from
ApiMark's own VHDL grammars, so every one of them exercises the runtime's character stream, lexer,
token, token-source, token-stream, parser, and error-listener APIs.

The ANTLR4 tool is used only on developer machines to generate the committed C# files, so there is no
build-time tool dependency to verify. Any defect in the generated code, whether introduced at generation
time, by a mismatch between the tool and runtime versions, or by a manual edit, would make one or more
of these tests fail; the test suite is therefore the acceptance gate for the generated output.

### Provenance and License Evidence

- The runtime package license is BSD-3-Clause, verified by inspection of the license expression in the
  nuspec of the referenced `Antlr4.Runtime.Standard` package; its notice is shipped in
  `THIRD-PARTY-NOTICES.md` at the root of both packed NuGet packages.
- The VHDL grammars `VhdlLexer.g4` and `VhdlDeclParser.g4` and the code generated from them are not
  third-party: they were written by DEMA Consulting and are licensed under the MIT License. Their
  clean-room statement is `src/ApiMark.Vhdl/VhdlAst/Grammar/PROVENANCE.md`; the grammars are reviewed
  in the VhdlLexer and VhdlAstParser review sets, and the generated files carry the MIT header emitted
  by the grammars.

See `docs/design/ots/antlr4.md`.

### Test Scenarios

**Entity declarations are parsed from VHDL source**: Verifies that the generated lexer and parser,
running on the ANTLR4 runtime, process a representative VHDL fixture file and produce at least one
entity declaration with its generics and ports. This scenario is tested by
`VhdlAstParser_Parse_FixtureFile_ReturnsEntity`, `VhdlAstParser_Parse_FixtureFile_EntityHasGenerics`,
and `VhdlAstParser_Parse_FixtureFile_EntityHasPorts`.

**Token positions support doc-comment extraction**: Verifies that the tokens produced through the
runtime carry the line information needed for `VhdlAstParser` to associate `--!` doc comments with the
correct declarations. This scenario is tested by `VhdlAstParser_Parse_FixtureFile_EntityDocCommentParsed`
and `VhdlAstParser_Parse_FixtureFile_PortsHaveInlineDocComments`.

**Lexer runtime features**: Verifies the case-insensitive matching, the semantic predicate of the
character-literal rule, and the custom token channels as executed by the runtime. This scenario is
tested by the VhdlLexer unit tests, for example `VhdlLexer_GetAllTokens_MixedCaseKeywords_ReturnsKeywordTokens`,
`VhdlLexer_GetAllTokens_ApostropheAfterName_ReturnsTick`, and
`VhdlLexer_GetAllTokens_LineAndBlockComments_UseCommentsChannel`.

**Runtime-created tokens**: Verifies that a `CommonToken` created by the body skipper carries the
source range, line, and column of the collapsed text and is accepted by the generated parser through a
`ListTokenSource`. This scenario is tested by `VhdlBodySkipper_Collapse_BodyToken_CoversExactSourceRange`
and `VhdlAstParser_Parse_ArchitectureWith2008Generates_Parsed`.
