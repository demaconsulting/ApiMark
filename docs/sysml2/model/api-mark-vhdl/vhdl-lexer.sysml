package ApiMarkVhdl_VhdlLexer {
    private import SoftwareItemMetadata::*;

    part def VhdlLexer {
        doc /* VhdlLexer is the hand-written ANTLR4 lexer grammar (with its VhdlLexerBase base class) that splits a VHDL-2008 source file into a lossless token stream, with comments, whitespace, and tool directives on channels the parser does not see. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Vhdl/VhdlAst/Grammar/VhdlLexer.g4", "src/ApiMark.Vhdl/VhdlAst/Grammar/VhdlLexerBase.cs");
            testFiles = ("test/ApiMark.Vhdl.Tests/VhdlLexerTests.cs");
            designFiles = ("docs/design/api-mark-vhdl/vhdl-lexer.md");
            verificationFiles = ("docs/verification/api-mark-vhdl/vhdl-lexer.md");
            requirementFiles = ("docs/reqstream/api-mark-vhdl/vhdl-lexer.yaml");
        }
    }

    // The generated lexer derives from the Antlr4.Runtime.Standard Lexer and runs on its character streams
    dependency VhdlLexer to OtsDependencies::Antlr4RuntimeStandard;
}
