package ApiMarkCore_OutputManifest {
    private import SoftwareItemMetadata::*;

    part def OutputManifest {
        doc /* OutputManifest keeps one output's page list (.apimark-manifest, or .apimark-manifest-<key>)
              in an output folder, recording the content of each page it lists, and deletes the pages that
              output's earlier run wrote that the current run did not write again and that are unchanged
              since it wrote them, never touching files that ApiMark did not write, pages changed since,
              or a page that another output's page list in the folder names. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Core/OutputManifest.cs");
            testFiles = ("test/ApiMark.Core.Tests/OutputManifestTests.cs");
            designFiles = ("docs/design/api-mark-core/output-manifest.md");
            verificationFiles = ("docs/verification/api-mark-core/output-manifest.md");
            requirementFiles = ("docs/reqstream/api-mark-core/output-manifest.yaml");
        }
    }

    // Checks every page list entry with the file name rules and the safe path combiner
    dependency OutputManifest to ApiMarkCore_PathHelpers::PathHelpers;
    dependency OutputManifest to ApiMarkCore_SymbolNameRegistry::SymbolNameRegistry;

    // Reports warnings through the output channel
    dependency OutputManifest to ApiMarkCore_IContext::IContext;
}
