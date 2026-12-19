package ApiMarkCore_MarkdownEscaper {
    private import SoftwareItemMetadata::*;

    part def MarkdownEscaper {
        doc /* MarkdownEscaper makes code-derived text (names, signatures, types, identifiers, and
              rendered default values) render literally in Markdown headings, paragraphs, link text,
              and table cells, and writes code as inline code spans, without changing the GitHub slug
              of the text. Its compact form, used by the .NET emitters, leaves balanced square brackets
              that cannot form a link unescaped. For Markdown prose such as doc comments it escapes
              only heading syntax, so prose never adds a heading the emitters' anchors do not know. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Core/MarkdownEscaper.cs");
            testFiles = ("test/ApiMark.Core.Tests/MarkdownEscaperTests.cs");
            designFiles = ("docs/design/api-mark-core/markdown-escaper.md");
            verificationFiles = ("docs/verification/api-mark-core/markdown-escaper.md");
            requirementFiles = ("docs/reqstream/api-mark-core/markdown-escaper.yaml");
        }
    }
}
