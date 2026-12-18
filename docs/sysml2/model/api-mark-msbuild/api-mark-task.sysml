package ApiMarkMsbuild_ApiMarkTask {
    private import SoftwareItemMetadata::*;

    part def ApiMarkTask {
        doc /* ApiMarkTask is the MSBuild task entry point for ApiMarkMsbuild; it is a thin trampoline that only maps MSBuild properties and items to ApiMarkTool arguments, fires ApiMarkTool out-of-process, and relays its output and exit code to MSBuild, with no file-system inspection, link handling, or documentation logic beyond locating and launching the tool. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.MSBuild/ApiMarkTask.cs");
            testFiles = ("test/ApiMark.MSBuild.Tests/ApiMarkTaskTests.cs");
            designFiles = ("docs/design/api-mark-msbuild/api-mark-task.md");
            verificationFiles = ("docs/verification/api-mark-msbuild/api-mark-task.md");
            requirementFiles = ("docs/reqstream/api-mark-msbuild/api-mark-task.yaml");
        }
    }
}
