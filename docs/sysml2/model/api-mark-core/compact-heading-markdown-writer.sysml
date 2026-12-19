package ApiMarkCore_CompactHeadingMarkdownWriter {
    private import SoftwareItemMetadata::*;

    part def CompactHeadingMarkdownWriter {
        doc /* CompactHeadingMarkdownWriter is an IMarkdownWriter decorator that writes headings below a
              maximum level as anchored bold entries with ids unique on the page, so the
              single-file emitters can keep members out of a table of contents. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Core/CompactHeadingMarkdownWriter.cs");
            testFiles = ("test/ApiMark.Core.Tests/CompactHeadingMarkdownWriterTests.cs");
            designFiles = ("docs/design/api-mark-core/compact-heading-markdown-writer.md");
            verificationFiles = ("docs/verification/api-mark-core/compact-heading-markdown-writer.md");
            requirementFiles = ("docs/reqstream/api-mark-core/compact-heading-markdown-writer.yaml");
        }
    }

    // Implements the writer contract and forwards every write to the wrapped writer
    dependency CompactHeadingMarkdownWriter to ApiMarkCore_IMarkdownWriter::IMarkdownWriter;

    // Strips heading content with the shared Markdown text helpers
    dependency CompactHeadingMarkdownWriter to ApiMarkCore_MarkdownText::MarkdownText;
    // Allocates every heading id and entry anchor id of the page
    dependency CompactHeadingMarkdownWriter to ApiMarkCore_PageAnchorAllocator::PageAnchorAllocator;
}
