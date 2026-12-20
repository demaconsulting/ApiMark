package ApiMarkDotNet_XmlDocReader {
    private import SoftwareItemMetadata::*;

    part def XmlDocReader {
        doc /* XmlDocReader reads and indexes a .NET XML documentation file for fast lookup of member documentation. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/ApiMark.DotNet/XmlDocReader.cs", "src/ApiMark.DotNet/CrefLinkContext.cs");
            testFiles = ("test/ApiMark.DotNet.Tests/XmlDocReaderTests.cs");
            designFiles = ("docs/design/api-mark-dot-net/xml-doc-reader.md");
            verificationFiles = ("docs/verification/api-mark-dot-net/xml-doc-reader.md");
            requirementFiles = ("docs/reqstream/api-mark-dot-net/xml-doc-reader.yaml");
        }
    }

    // Resolves and links cref targets, labeling a resolved method from its Mono.Cecil metadata with the emitter's heading formatter
    dependency XmlDocReader to ApiMarkDotNet_CrefTargetResolver::CrefTargetResolver;
    dependency XmlDocReader to ApiMarkDotNet_TypeLinkResolver::TypeLinkResolver;
    dependency XmlDocReader to ApiMarkDotNet_DotNetEmitter::DotNetEmitter;
    dependency XmlDocReader to OtsDependencies::MonoCecil;

    // Escapes cref labels written as prose in the compact form so they render literally in Markdown,
    // and escapes the heading syntax of doc prose so it never adds a heading to a page
    dependency XmlDocReader to ApiMarkCore_MarkdownEscaper::MarkdownEscaper;
}
