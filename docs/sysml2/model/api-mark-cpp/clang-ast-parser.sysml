package ApiMarkCpp_ClangAstParser {
    private import SoftwareItemMetadata::*;

    part def ClangAstParser {
        doc /* ClangAstParser is the internal C++ parsing unit used by CppGenerator; it invokes clang and builds the AST model from its JSON output. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Cpp/CppAst/ClangAstParser.cs", "src/ApiMark.Cpp/CppAst/ClangAstParser.SourceText.cs", "src/ApiMark.Cpp/CppAst/ClangAstParser.Streaming.cs");
            testFiles = ("test/ApiMark.Cpp.Tests/ClangAstParserTests.cs");
            designFiles = ("docs/design/api-mark-cpp/clang-ast-parser.md");
            verificationFiles = ("docs/verification/api-mark-cpp/clang-ast-parser.md");
            requirementFiles = ("docs/reqstream/api-mark-cpp/clang-ast-parser.yaml");
        }
    }

    // Runs clang -ast-dump=json on the public headers and reads the JSON AST it prints
    dependency ClangAstParser to OtsDependencies::Clang;

    // Keeps the combined header, the comment header, and clang's output in a scratch folder of its own,
    // removed without following links when parsing ends
    dependency ClangAstParser to SharedPackages::FileScope;
}
