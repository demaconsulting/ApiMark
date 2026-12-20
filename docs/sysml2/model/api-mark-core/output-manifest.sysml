package ApiMarkCore_OutputManifest {
    private import SoftwareItemMetadata::*;

    part def OutputManifest {
        doc /* OutputManifest keeps one output's page list (.apimark-manifest, or .apimark-manifest-<key>)
              in an output folder, recording the content of each page it lists, and deletes the pages that
              output's earlier run wrote that the current run did not write again and that are unchanged
              since it wrote them, then the folders that this leaves empty and the old temporary files of
              killed writes, never touching other files that ApiMark did not write, pages changed since,
              or a page that another output's page list in the folder names, and never reading or deleting
              through a symbolic link or junction inside the output folder. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Core/OutputManifest.cs");
            testFiles = ("test/ApiMark.Core.Tests/OutputManifestTests.cs");
            designFiles = ("docs/design/api-mark-core/output-manifest.md");
            verificationFiles = ("docs/verification/api-mark-core/output-manifest.md");
            requirementFiles = ("docs/reqstream/api-mark-core/output-manifest.yaml");
        }
    }

    // Checks every page list entry with the file name rules
    dependency OutputManifest to ApiMarkCore_SymbolNameRegistry::SymbolNameRegistry;

    // Reads, lists, checks, writes, and deletes (conditionally, emptied folders, stale temporaries) in
    // the output folder through a block-mode scope, keeps entries inside the folder, and resolves real paths
    dependency OutputManifest to SharedPackages::FileScope;

    // Reports warnings through the output channel
    dependency OutputManifest to ApiMarkCore_IContext::IContext;
}
