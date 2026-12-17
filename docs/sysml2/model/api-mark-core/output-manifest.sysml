package ApiMarkCore_OutputManifest {
    private import SoftwareItemMetadata::*;

    part def OutputManifest {
        doc /* OutputManifest keeps the page list (.apimark-manifest) of an output folder and deletes the
              pages an earlier run wrote that the current run did not write again, never touching files
              that ApiMark did not write. */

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
