package ApiMarkDotNet_DotNetEmitter {
    private import SoftwareItemMetadata::*;

    part def DotNetEmitter {
        doc /* DotNetEmitter implements IApiEmitter and dispatches between the gradual-disclosure and single-file emitters. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.DotNet/DotNetEmitter.cs", "src/ApiMark.DotNet/DotNetExtensionBlocks.cs", "src/ApiMark.DotNet/DotNetSignatureAttributes.cs");
            testFiles = ("test/ApiMark.DotNet.Tests/DotNetEmitterTests.cs", "test/ApiMark.DotNet.Tests/DotNetEmitterExtensionBlockTests.cs", "test/ApiMark.DotNet.Tests/DotNetEmitterDeclarationFidelityTests.cs", "test/ApiMark.DotNet.Tests/DotNetEmitterMemberListingTests.cs", "test/ApiMark.DotNet.Tests/DotNetEmitterDocElementsTests.cs", "test/ApiMark.DotNet.Tests/DotNetEmitterSignatureAttributeTests.cs");
            designFiles = ("docs/design/api-mark-dot-net/dot-net-emitter.md");
            verificationFiles = ("docs/verification/api-mark-dot-net/dot-net-emitter.md");
            requirementFiles = ("docs/reqstream/api-mark-dot-net/dot-net-emitter.yaml");
        }
    }

    // Reads signatures, accessibility, and attributes from the Mono.Cecil definitions it renders
    dependency DotNetEmitter to OtsDependencies::MonoCecil;

    // Escapes .NET names and default values in the compact form so they render literally in Markdown
    dependency DotNetEmitter to ApiMarkCore_MarkdownEscaper::MarkdownEscaper;
}
