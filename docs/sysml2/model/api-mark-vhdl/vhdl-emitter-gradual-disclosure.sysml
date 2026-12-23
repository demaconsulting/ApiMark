package ApiMarkVhdl_VhdlEmitterGradualDisclosure {
    private import SoftwareItemMetadata::*;

    part def VhdlEmitterGradualDisclosure {
        doc /* VhdlEmitterGradualDisclosure writes one Markdown file per VHDL entity and an index for gradual disclosure. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Vhdl/VhdlEmitterGradualDisclosure.cs");
            testFiles = ("test/ApiMark.Vhdl.Tests/VhdlEmitterGradualDisclosureTests.cs");
            designFiles = ("docs/design/api-mark-vhdl/vhdl-emitter-gradual-disclosure.md");
            verificationFiles = ("docs/verification/api-mark-vhdl/vhdl-emitter-gradual-disclosure.md");
            requirementFiles = ("docs/reqstream/api-mark-vhdl/vhdl-emitter-gradual-disclosure.yaml");
        }
    }

    // Escapes VHDL names, including extended identifiers, so they render literally in Markdown
    dependency VhdlEmitterGradualDisclosure to ApiMarkCore_MarkdownEscaper::MarkdownEscaper;

    // Writes the library description as Markdown, its headings demoted below the page heading
    dependency VhdlEmitterGradualDisclosure to ApiMarkCore_MarkdownFragment::MarkdownFragment;
}
