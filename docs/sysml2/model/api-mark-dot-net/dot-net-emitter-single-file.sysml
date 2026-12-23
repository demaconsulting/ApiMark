package ApiMarkDotNet_DotNetEmitterSingleFile {
    private import SoftwareItemMetadata::*;

    part def DotNetEmitterSingleFile {
        doc /* DotNetEmitterSingleFile writes all .NET API documentation into a single Markdown file. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.DotNet/DotNetEmitterSingleFile.cs");
            testFiles = ("test/ApiMark.DotNet.Tests/DotNetEmitterSingleFileTests.cs");
            designFiles = ("docs/design/api-mark-dot-net/dot-net-emitter-single-file.md");
            verificationFiles = ("docs/verification/api-mark-dot-net/dot-net-emitter-single-file.md");
            requirementFiles = ("docs/reqstream/api-mark-dot-net/dot-net-emitter-single-file.yaml");
        }
    }

    // Reads the Mono.Cecil definitions it renders into the single-file output
    dependency DotNetEmitterSingleFile to OtsDependencies::MonoCecil;

    // Writes the library description and namespace texts as Markdown, their headings demoted below the page heading
    dependency DotNetEmitterSingleFile to ApiMarkCore_MarkdownFragment::MarkdownFragment;
}
