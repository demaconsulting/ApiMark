package ApiMarkCpp_CppTypeLinkResolver {
    private import SoftwareItemMetadata::*;

    part def CppTypeLinkResolver {
        doc /* CppTypeLinkResolver resolves simplified C++ type strings to Markdown table-cell link targets. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Cpp/CppTypeLinkResolver.cs");
            testFiles = ("test/ApiMark.Cpp.Tests/CppTypeLinkResolverTests.cs");
            designFiles = ("docs/design/api-mark-cpp/cpp-type-link-resolver.md");
            verificationFiles = ("docs/verification/api-mark-cpp/cpp-type-link-resolver.md");
            requirementFiles = ("docs/reqstream/api-mark-cpp/cpp-type-link-resolver.yaml");
        }
    }

    // Escapes C++ names, signatures, and types so they render literally in Markdown
    dependency CppTypeLinkResolver to ApiMarkCore_MarkdownEscaper::MarkdownEscaper;
}
