package ApiMarkVhdl_VhdlAstParser {
    private import SoftwareItemMetadata::*;

    part def VhdlAstParser {
        doc /* VhdlAstParser reads a VHDL source file, pre-processes doc comments, and drives the ANTLR4 vhdl2008 grammar. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Vhdl/VhdlAst/VhdlAstParser.cs");
            testFiles = ("test/ApiMark.Vhdl.Tests/VhdlAstParserTests.cs");
            designFiles = ("docs/design/api-mark-vhdl/vhdl-ast-parser.md");
            verificationFiles = ("docs/verification/api-mark-vhdl/vhdl-ast-parser.md");
            requirementFiles = ("docs/reqstream/api-mark-vhdl/vhdl-ast-parser.yaml");
        }
    }

    // Parses VHDL-2008 sources with the ANTLR4-generated parser running on Antlr4.Runtime.Standard
    dependency VhdlAstParser to OtsDependencies::Antlr4RuntimeStandard;
}
