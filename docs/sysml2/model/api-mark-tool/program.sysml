package ApiMarkTool_Program {
    private import SoftwareItemMetadata::*;

    part def Program {
        doc /* Program is the CLI entry point for ApiMarkTool; it parses command-line arguments and dispatches to the Cli and SelfTest subsystems. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Tool/Program.cs");
            testFiles = ("test/ApiMark.Tool.Tests/ProgramTests.cs");
            designFiles = ("docs/design/api-mark-tool/program.md");
            verificationFiles = ("docs/verification/api-mark-tool/program.md");
            requirementFiles = ("docs/reqstream/api-mark-tool/program.yaml");
        }
    }

    // Records the pages of a run in its page list, deletes stale pages, and refuses a page list peer
    // that is the output folder
    dependency Program to ApiMarkCore_OutputManifest::OutputManifest;

    // Resolves the output folder once through the run's trusted scope
    dependency Program to SharedPackages::FileScope;
}