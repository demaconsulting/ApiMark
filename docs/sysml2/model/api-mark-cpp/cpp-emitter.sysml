package ApiMarkCpp_CppEmitter {
    private import SoftwareItemMetadata::*;

    part def CppEmitter {
        doc /* CppEmitter implements IApiEmitter for C++ documentation, storing the parsed AST, dispatching to an emit strategy, and rendering the doc comments of both output formats. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Cpp/CppEmitter.cs", "src/ApiMark.Cpp/CppEmitter.Documentation.cs");
            testFiles = ("test/ApiMark.Cpp.Tests/CppEmitterTests.cs");
            designFiles = ("docs/design/api-mark-cpp/cpp-emitter.md");
            verificationFiles = ("docs/verification/api-mark-cpp/cpp-emitter.md");
            requirementFiles = ("docs/reqstream/api-mark-cpp/cpp-emitter.yaml");
        }
    }

    // Escapes C++ names, signatures, and types so they render literally in Markdown
    dependency CppEmitter to ApiMarkCore_MarkdownEscaper::MarkdownEscaper;

    // Holds a namespace's Markdown text and reads its first paragraph as the api.md description
    dependency CppEmitter to ApiMarkCore_MarkdownFragment::MarkdownFragment;
}
