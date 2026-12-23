package ApiMarkDotNet_DotNetEmitterGradualDisclosure {
    private import SoftwareItemMetadata::*;

    part def DotNetEmitterGradualDisclosure {
        doc /* DotNetEmitterGradualDisclosure writes the complete gradual-disclosure Markdown layout for .NET API documentation. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.DotNet/DotNetEmitterGradualDisclosure.cs", "src/ApiMark.DotNet/DotNetNames.cs");
            testFiles = ("test/ApiMark.DotNet.Tests/DotNetEmitterGradualDisclosureTests.cs");
            designFiles = ("docs/design/api-mark-dot-net/dot-net-emitter-gradual-disclosure.md");
            verificationFiles = ("docs/verification/api-mark-dot-net/dot-net-emitter-gradual-disclosure.md");
            requirementFiles = ("docs/reqstream/api-mark-dot-net/dot-net-emitter-gradual-disclosure.yaml");
        }
    }

    // Reads the Mono.Cecil definitions it renders into the gradual-disclosure pages
    dependency DotNetEmitterGradualDisclosure to OtsDependencies::MonoCecil;

    // Allocates the overload, combined-member, and operator anchor ids of the pages it links to
    dependency DotNetEmitterGradualDisclosure to ApiMarkCore_PageAnchorAllocator::PageAnchorAllocator;

    // Writes the library description and namespace texts as Markdown, their headings demoted below the page heading
    dependency DotNetEmitterGradualDisclosure to ApiMarkCore_MarkdownFragment::MarkdownFragment;
}
