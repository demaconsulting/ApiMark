package ApiMarkCore_PageAnchorAllocator {
    private import SoftwareItemMetadata::*;

    part def PageAnchorAllocator {
        doc /* PageAnchorAllocator allocates the ids of the headings and explicit anchors of one Markdown
              page: headings get the GitHub ids a renderer assigns them, and anchors are numbered past
              every heading id and earlier anchor id, so no two ids of the page are equal. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.Core/PageAnchorAllocator.cs");
            testFiles = ("test/ApiMark.Core.Tests/PageAnchorAllocatorTests.cs");
            designFiles = ("docs/design/api-mark-core/page-anchor-allocator.md");
            verificationFiles = ("docs/verification/api-mark-core/page-anchor-allocator.md");
            requirementFiles = ("docs/reqstream/api-mark-core/page-anchor-allocator.yaml");
        }
    }
}
