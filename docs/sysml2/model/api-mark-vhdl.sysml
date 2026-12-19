package ApiMarkVhdl {
    public import ApiMarkVhdl_DocumentationCoverageChecker::*;
    public import ApiMarkVhdl_VhdlAstModel::*;
    public import ApiMarkVhdl_VhdlAstParser::*;
    public import ApiMarkVhdl_VhdlBodySkipper::*;
    public import ApiMarkVhdl_VhdlEmitterGradualDisclosure::*;
    public import ApiMarkVhdl_VhdlEmitterSingleFile::*;
    public import ApiMarkVhdl_VhdlEmitter::*;
    public import ApiMarkVhdl_VhdlGenerator::*;
    public import ApiMarkVhdl_VhdlLexer::*;
    private import OtsDependencies::*;
    private import SharedPackages::*;
    private import SoftwareItemMetadata::*;


    doc
    /*
     * ApiMarkVhdl provides VHDL language support by parsing the declarations of VHDL source files with its own lexer, body skipper, and declaration grammar on the ANTLR4 runtime and emitting Markdown documentation.
     */

    part def ApiMarkVhdlSystem {
        doc /* The ApiMarkVhdl system as a whole. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/api-mark-vhdl.md");
            verificationFiles = ("docs/verification/api-mark-vhdl.md");
            requirementFiles = ("docs/reqstream/api-mark-vhdl.yaml");
        }

        part vhdlGenerator : VhdlGenerator;
        part vhdlAstModel : VhdlAstModel;
        part vhdlAstParser : VhdlAstParser;
        part vhdlLexer : VhdlLexer;
        part vhdlBodySkipper : VhdlBodySkipper;
        part vhdlEmitter : VhdlEmitter;
        part vhdlEmitterGradualDisclosure : VhdlEmitterGradualDisclosure;
        part vhdlEmitterSingleFile : VhdlEmitterSingleFile;
        part antlr4RuntimeStandard : Antlr4RuntimeStandard;
        part fileScope : FileScope;
        part documentationCoverageChecker : DocumentationCoverageChecker;
    }
}
