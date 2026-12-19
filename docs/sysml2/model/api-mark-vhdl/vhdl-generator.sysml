package ApiMarkVhdl_VhdlGenerator {
    private import SoftwareItemMetadata::*;

    part def VhdlGenerator {
        doc /* VhdlGenerator is the public entry point for VHDL API documentation generation. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Vhdl/VhdlGenerator.cs", "src/ApiMark.Vhdl/VhdlGeneratorOptions.cs");
            testFiles = ("test/ApiMark.Vhdl.Tests/VhdlGeneratorTests.cs");
            designFiles = ("docs/design/api-mark-vhdl/vhdl-generator.md");
            verificationFiles = ("docs/verification/api-mark-vhdl/vhdl-generator.md");
            requirementFiles = ("docs/reqstream/api-mark-vhdl/vhdl-generator.yaml");
        }
    }

    // Expands the --source patterns and names the folders they point at
    dependency VhdlGenerator to ApiMarkCore_GlobFileCollector::GlobFileCollector;

    // Reads each selected source through a read-only within-mode scope rooted at the real paths of
    // those folders, so a link to a file elsewhere is not read
    dependency VhdlGenerator to SharedPackages::FileScope;
}
