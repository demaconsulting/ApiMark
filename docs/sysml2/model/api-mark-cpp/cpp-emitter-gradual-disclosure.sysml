package ApiMarkCpp_CppEmitterGradualDisclosure {
    private import SoftwareItemMetadata::*;

    part def CppEmitterGradualDisclosure {
        doc /* CppEmitterGradualDisclosure writes the multi-file Markdown layout for C++ API documentation. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Cpp/CppEmitterGradualDisclosure.cs");
            testFiles = ("test/ApiMark.Cpp.Tests/CppEmitterGradualDisclosureTests.cs");
            designFiles = ("docs/design/api-mark-cpp/cpp-emitter-gradual-disclosure.md");
            verificationFiles = ("docs/verification/api-mark-cpp/cpp-emitter-gradual-disclosure.md");
            requirementFiles = ("docs/reqstream/api-mark-cpp/cpp-emitter-gradual-disclosure.yaml");
        }
    }

    // Escapes C++ names, signatures, and types so they render literally in Markdown
    dependency CppEmitterGradualDisclosure to ApiMarkCore_MarkdownEscaper::MarkdownEscaper;

    // Writes the library description and namespace texts as Markdown, their headings demoted below the page heading
    dependency CppEmitterGradualDisclosure to ApiMarkCore_MarkdownFragment::MarkdownFragment;
}
