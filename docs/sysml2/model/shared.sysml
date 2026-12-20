package SharedPackages {
    private import SoftwareItemMetadata::*;

    doc /* Shared Packages: software packages produced by other repositories of the same program and consumed by ApiMarkCore, ApiMarkTool, ApiMarkCpp, and ApiMarkVhdl as dependencies. */

    part def FileScope {
        doc /* Shared Package: DemaConsulting.FileScope, the output-folder access of ApiMarkCore and ApiMarkTool where a link could redirect it: trusted scopes that resolve paths against a captured base folder, atomic writes of pages (relaxed durability) and page lists, a block-mode scope that writes, checks, lists, reads, and deletes in the output folder without ever following a link and names a link it refuses, the deletion of a stale page only as the file whose content was checked, the race-safe deletion of emptied folders and of the stale temporary files of killed writes, containment of untrusted relative paths, real paths, and scratch folders for the self-validation and the tests; and the input side of ApiMarkCore, ApiMarkCpp, and ApiMarkVhdl: the loop-safe glob expansion of the C++ and VHDL input patterns that does not enter links to folders it finds, a read-only within-mode scope that reads the VHDL sources only inside the folders of the selected files, and the private scratch folder of the files created for clang. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/shared/file-scope.md");
            verificationFiles = ("docs/verification/shared/file-scope.md");
            requirementFiles = ("docs/reqstream/shared/file-scope.yaml");
        }
    }
}
