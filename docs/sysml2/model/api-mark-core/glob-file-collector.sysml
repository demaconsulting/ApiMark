package ApiMarkCore_GlobFileCollector {
    private import SoftwareItemMetadata::*;

    part def GlobFileCollector {
        doc /* GlobFileCollector is a stateless utility that discovers source files from ordered gitignore-style glob patterns, and every language file below given folders, for filesystem-based generators, without following links to folders found while searching. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Core/GlobFileCollector.cs");
            testFiles = ("test/ApiMark.Core.Tests/GlobFileCollectorTests.cs");
            designFiles = ("docs/design/api-mark-core/glob-file-collector.md");
            verificationFiles = ("docs/verification/api-mark-core/glob-file-collector.md");
            requirementFiles = ("docs/reqstream/api-mark-core/glob-file-collector.yaml");
        }
    }

    // Expands the ordered include and exclude glob patterns with a loop-safe walk through a trusted scope
    // that does not enter links to folders it finds, and names the folders the patterns point at
    dependency GlobFileCollector to SharedPackages::FileScope;

    // Reports the links it did not search as warnings through the output channel
    dependency GlobFileCollector to ApiMarkCore_IContext::IContext;
}
