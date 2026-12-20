package ApiMarkVhdl_DocumentationCoverageChecker {
    private import SoftwareItemMetadata::*;

    part def DocumentationCoverageChecker {
        doc /* DocumentationCoverageChecker scans entities, entity ports/generics, architectures (own summary only), and packages (and their generics, exported types with record fields, constants, components with their generics/ports, and subprograms) for a missing documentation summary. Public-interface-only: architecture internals and package signals, shared variables, aliases, and attributes are listed when documented but are deliberately never checked, at any tier. CLI-only: no MSBuild support. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Vhdl/DocumentationCoverageChecker.cs");
            testFiles = ("test/ApiMark.Vhdl.Tests/DocumentationCoverageCheckerTests.cs");
            designFiles = ("docs/design/api-mark-vhdl/documentation-coverage-checker.md");
            verificationFiles = ("docs/verification/api-mark-vhdl/documentation-coverage-checker.md");
            requirementFiles = ("docs/reqstream/api-mark-vhdl/documentation-coverage-checker.yaml");
        }
    }
}
