package SharedPackages {
    private import SoftwareItemMetadata::*;

    doc /* Shared Packages: software packages produced by other repositories of the same program and consumed by ApiMarkCore and ApiMarkTool as dependencies. */

    part def FileScope {
        doc /* Shared Package: DemaConsulting.FileScope, the output-folder access of ApiMarkCore and ApiMarkTool where a link could redirect it: trusted scopes that resolve paths against a captured base folder, exclusive creation of page temporary files, atomic writes of page lists, a block-mode scope that creates, checks, lists, reads, and deletes in the output folder without ever following a link, containment of untrusted relative paths, real paths, and scratch folders for the self-validation and the tests. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/shared/file-scope.md");
            verificationFiles = ("docs/verification/shared/file-scope.md");
            requirementFiles = ("docs/reqstream/shared/file-scope.yaml");
        }
    }
}
