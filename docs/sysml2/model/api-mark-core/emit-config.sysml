package ApiMarkCore_EmitConfig {
    private import SoftwareItemMetadata::*;

    part def EmitConfig {
        doc /* EmitConfig and OutputFormat together define the shared output-configuration contract passed to every emitter;
              SingleFilePage opens the one page of single-file output the same way for every language. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Core/EmitConfig.cs", "src/ApiMark.Core/OutputFormat.cs", "src/ApiMark.Core/SingleFilePage.cs");
            testFiles = ("test/ApiMark.Core.Tests/EmitConfigTests.cs", "test/ApiMark.Core.Tests/SingleFilePageTests.cs");
            designFiles = ("docs/design/api-mark-core/emit-config.md");
            verificationFiles = ("docs/verification/api-mark-core/emit-config.md");
            requirementFiles = ("docs/reqstream/api-mark-core/emit-config.yaml");
        }
    }

    // SingleFilePage creates the single page through the writer factory
    dependency EmitConfig to ApiMarkCore_IMarkdownWriterFactory::IMarkdownWriterFactory;

    // SingleFilePage returns the page writer and writes the duplicate-heading directive to it
    dependency EmitConfig to ApiMarkCore_IMarkdownWriter::IMarkdownWriter;

    // SingleFilePage wraps the page for compact members and checks the compact level
    dependency EmitConfig to ApiMarkCore_CompactHeadingMarkdownWriter::CompactHeadingMarkdownWriter;
}
