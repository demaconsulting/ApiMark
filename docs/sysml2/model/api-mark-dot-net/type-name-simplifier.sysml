package ApiMarkDotNet_TypeNameSimplifier {
    private import SoftwareItemMetadata::*;

    part def TypeNameSimplifier {
        doc /* TypeNameSimplifier converts Mono.Cecil type references into idiomatic, readable C# type names. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.DotNet/TypeNameSimplifier.cs");
            testFiles = ("test/ApiMark.DotNet.Tests/TypeNameSimplifierTests.cs");
            designFiles = ("docs/design/api-mark-dot-net/type-name-simplifier.md");
            verificationFiles = ("docs/verification/api-mark-dot-net/type-name-simplifier.md");
            requirementFiles = ("docs/reqstream/api-mark-dot-net/type-name-simplifier.yaml");
        }
    }

    // Simplifies the names of Mono.Cecil type references for display
    dependency TypeNameSimplifier to OtsDependencies::MonoCecil;
}
