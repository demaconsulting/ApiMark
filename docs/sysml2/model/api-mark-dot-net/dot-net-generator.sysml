package ApiMarkDotNet_DotNetGenerator {
    private import SoftwareItemMetadata::*;

    part def DotNetGenerator {
        doc /* DotNetGenerator implements IApiGenerator for C#/.NET assemblies, reading a compiled assembly with Mono.Cecil. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.DotNet/DotNetGenerator.cs");
            testFiles = ("test/ApiMark.DotNet.Tests/DotNetGeneratorTests.cs");
            designFiles = ("docs/design/api-mark-dot-net/dot-net-generator.md");
            verificationFiles = ("docs/verification/api-mark-dot-net/dot-net-generator.md");
            requirementFiles = ("docs/reqstream/api-mark-dot-net/dot-net-generator.yaml");
        }
    }

    // Reads the compiled assembly with Mono.Cecil without loading it into the process
    dependency DotNetGenerator to OtsDependencies::MonoCecil;

    // Parses the namespace texts read from Markdown files (NamespaceDocs)
    dependency DotNetGenerator to ApiMarkCore_MarkdownFragment::MarkdownFragment;
}
