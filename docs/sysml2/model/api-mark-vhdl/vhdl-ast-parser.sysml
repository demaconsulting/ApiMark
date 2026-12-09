package ApiMarkVhdl_VhdlAstParser {
    private import SoftwareItemMetadata::*;

    part def VhdlAstParser {
        doc /* VhdlAstParser reads a VHDL source file, pre-processes doc comments, runs the VHDL lexer and body skipper, parses the declarations with the parser generated from its VhdlDeclParser.g4 grammar (derived from its VhdlDeclParserBase class, a nesting guard), and builds the file model. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Vhdl/VhdlAst/VhdlAstParser.cs", "src/ApiMark.Vhdl/VhdlAst/Grammar/VhdlDeclParser.g4", "src/ApiMark.Vhdl/VhdlAst/Grammar/VhdlDeclParserBase.cs");
            testFiles = ("test/ApiMark.Vhdl.Tests/VhdlAstParserTests.cs");
            designFiles = ("docs/design/api-mark-vhdl/vhdl-ast-parser.md");
            verificationFiles = ("docs/verification/api-mark-vhdl/vhdl-ast-parser.md");
            requirementFiles = ("docs/reqstream/api-mark-vhdl/vhdl-ast-parser.yaml");
        }
    }

    // Tokenizes the file, collapses the design-unit bodies, and parses the declarations on Antlr4.Runtime.Standard
    dependency VhdlAstParser to ApiMarkVhdl_VhdlLexer::VhdlLexer;
    dependency VhdlAstParser to ApiMarkVhdl_VhdlBodySkipper::VhdlBodySkipper;
    dependency VhdlAstParser to OtsDependencies::Antlr4RuntimeStandard;
}
