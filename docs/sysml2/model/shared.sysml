package SharedPackages {
    private import SoftwareItemMetadata::*;

    doc /* Shared Packages: software packages produced by other repositories of the same program and consumed by ApiMarkCore and ApiMarkTool as dependencies. */

    part def FileScope {
        doc /* Shared Package: DemaConsulting.FileScope, the output-file access of ApiMarkCore and ApiMarkTool: trusted scopes that resolve paths against a captured base folder, atomic writes of pages, page lists, and results files, a replace-on-open log stream, a block-mode scope that checks, lists, reads, and deletes in the output folder without ever following a link, containment of untrusted relative paths, real paths, and scratch folders for the self-validation and the tests. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/shared/file-scope.md");
            verificationFiles = ("docs/verification/shared/file-scope.md");
            requirementFiles = ("docs/reqstream/shared/file-scope.yaml");
        }
    }
}
