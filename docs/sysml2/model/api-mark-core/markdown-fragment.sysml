package ApiMarkCore_MarkdownFragment {
    private import SoftwareItemMetadata::*;

    part def MarkdownFragment {
        doc /* MarkdownFragment prepares a user-written Markdown document, such as a package README used as the
              landing text of api.md, to be embedded in a generated page: it finds the document's top-level ATX and
              setext headings and writes them through the page writer at the depth the page asks for, keeping their
              relative levels up to level 6, while code blocks, raw HTML, and links stay as written and heading
              syntax in block quotes and list items is escaped to text. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Core/MarkdownFragment.cs");
            testFiles = ("test/ApiMark.Core.Tests/MarkdownFragmentTests.cs");
            designFiles = ("docs/design/api-mark-core/markdown-fragment.md");
            verificationFiles = ("docs/verification/api-mark-core/markdown-fragment.md");
            requirementFiles = ("docs/reqstream/api-mark-core/markdown-fragment.yaml");
        }
    }

    // Finds the document's heading syntax with the escaper's CommonMark line scanner, so both agree on code blocks
    dependency MarkdownFragment to ApiMarkCore_MarkdownEscaper::MarkdownEscaper;

    // Writes the headings and text blocks through the page writer, so the page's anchor numbering sees every heading
    dependency MarkdownFragment to ApiMarkCore_IMarkdownWriter::IMarkdownWriter;
}
