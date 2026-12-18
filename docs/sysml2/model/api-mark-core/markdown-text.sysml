package ApiMarkCore_MarkdownText {
    private import SoftwareItemMetadata::*;

    part def MarkdownText {
        doc /* MarkdownText turns raw API text (type, member, parameter, and namespace names, and
              rendered default values) into inline Markdown that renders exactly as written, so
              every emitter escapes the names it writes into headings, link labels, table cells,
              and prose by one shared rule without changing any heading anchor; it also computes the
              GitHub id of a heading and numbers the ids of one page (HeadingAnchorTable), so no
              explicit anchor repeats a heading id. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Core/MarkdownText.cs", "src/ApiMark.Core/HeadingAnchorTable.cs");
            testFiles = ("test/ApiMark.Core.Tests/MarkdownTextTests.cs", "test/ApiMark.Core.Tests/HeadingAnchorTableTests.cs");
            designFiles = ("docs/design/api-mark-core/markdown-text.md");
            verificationFiles = ("docs/verification/api-mark-core/markdown-text.md");
            requirementFiles = ("docs/reqstream/api-mark-core/markdown-text.yaml");
        }
    }
}
