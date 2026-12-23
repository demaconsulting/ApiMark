package ApiMarkVhdl_VhdlEmitterSingleFile {
    private import SoftwareItemMetadata::*;

    part def VhdlEmitterSingleFile {
        doc /* VhdlEmitterSingleFile writes all VHDL API documentation into a single api.md file. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Vhdl/VhdlEmitterSingleFile.cs");
            testFiles = ("test/ApiMark.Vhdl.Tests/VhdlEmitterSingleFileTests.cs");
            designFiles = ("docs/design/api-mark-vhdl/vhdl-emitter-single-file.md");
            verificationFiles = ("docs/verification/api-mark-vhdl/vhdl-emitter-single-file.md");
            requirementFiles = ("docs/reqstream/api-mark-vhdl/vhdl-emitter-single-file.yaml");
        }
    }

    // Escapes VHDL names, including extended identifiers, so they render literally in Markdown
    dependency VhdlEmitterSingleFile to ApiMarkCore_MarkdownEscaper::MarkdownEscaper;

    // Writes the library description as Markdown, its headings demoted below the page heading
    dependency VhdlEmitterSingleFile to ApiMarkCore_MarkdownFragment::MarkdownFragment;
}
