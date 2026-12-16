package ApiMarkVhdl_VhdlBodySkipper {
    private import SoftwareItemMetadata::*;

    part def VhdlBodySkipper {
        doc /* VhdlBodySkipper replaces the body of every entity, architecture, package body, configuration, and context declaration in a VHDL token stream with a single body token, locates the type, subtype, constant, and signal declarations and labeled processes directly in each architecture body so they can be parsed one at a time, and reports unclosed bodies, malformed entity header clauses, invalid characters and unterminated block comments, and excessive parenthesis nesting. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Vhdl/VhdlAst/VhdlBodySkipper.cs");
            testFiles = ("test/ApiMark.Vhdl.Tests/VhdlBodySkipperTests.cs");
            designFiles = ("docs/design/api-mark-vhdl/vhdl-body-skipper.md");
            verificationFiles = ("docs/verification/api-mark-vhdl/vhdl-body-skipper.md");
            requirementFiles = ("docs/reqstream/api-mark-vhdl/vhdl-body-skipper.yaml");
        }
    }

    // Matches end clauses on the VhdlLexer token types and creates body tokens as Antlr4.Runtime.Standard CommonTokens
    dependency VhdlBodySkipper to ApiMarkVhdl_VhdlLexer::VhdlLexer;
    dependency VhdlBodySkipper to OtsDependencies::Antlr4RuntimeStandard;
}
