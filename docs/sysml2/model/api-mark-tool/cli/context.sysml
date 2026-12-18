package ApiMarkTool_Context {
    private import SoftwareItemMetadata::*;

    part def Context {
        doc /* Context is the command-line argument parser and output router for ApiMarkTool. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Tool/Cli/Context.cs");
            testFiles = ("test/ApiMark.Tool.Tests/Cli/ContextTests.cs");
            designFiles = ("docs/design/api-mark-tool/cli/context.md");
            verificationFiles = ("docs/verification/api-mark-tool/cli/context.md");
            requirementFiles = ("docs/reqstream/api-mark-tool/cli/context.yaml");
        }
    }

    // Holds the run's trusted scope and opens the log file through it
    dependency Context to SharedPackages::FileScope;

    // Checks the page list key, and refuses a page list peer that is the output folder before the log
    // is opened
    dependency Context to ApiMarkCore_OutputManifest::OutputManifest;
}