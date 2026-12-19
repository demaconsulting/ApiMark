package ApiMarkCore {
    public import ApiMarkCore_CompactHeadingMarkdownWriter::*;
    public import ApiMarkCore_EmitConfig::*;
    public import ApiMarkCore_FileMarkdownWriterFactory::*;
    public import ApiMarkCore_FileMarkdownWriter::*;
    public import ApiMarkCore_GlobFileCollector::*;
    public import ApiMarkCore_IApiEmitter::*;
    public import ApiMarkCore_IApiGenerator::*;
    public import ApiMarkCore_IContext::*;
    public import ApiMarkCore_IDocumentationCoverageCapable::*;
    public import ApiMarkCore_IMarkdownWriterFactory::*;
    public import ApiMarkCore_IMarkdownWriter::*;
    public import ApiMarkCore_MarkdownText::*;
    public import ApiMarkCore_MarkdownEscaper::*;
    public import ApiMarkCore_OutputManifest::*;
    public import ApiMarkCore_PageAnchorAllocator::*;
    public import ApiMarkCore_PathHelpers::*;
    public import ApiMarkCore_SymbolNameRegistry::*;
    private import OtsDependencies::*;
    private import SharedPackages::*;
    private import SoftwareItemMetadata::*;


    doc
    /*
     * ApiMarkCore is a shared-contracts system. It defines the interfaces, output configuration, and Markdown writer helpers shared by all language generators.
     */

    part def ApiMarkCoreSystem {
        doc /* The ApiMarkCore system as a whole. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/api-mark-core.md");
            verificationFiles = ("docs/verification/api-mark-core.md");
            requirementFiles = ("docs/reqstream/api-mark-core.yaml");
        }

        part iApiGenerator : IApiGenerator;
        part iApiEmitter : IApiEmitter;
        part emitConfig : EmitConfig;
        part iContext : IContext;
        part iMarkdownWriterFactory : IMarkdownWriterFactory;
        part fileMarkdownWriterFactory : FileMarkdownWriterFactory;
        part iMarkdownWriter : IMarkdownWriter;
        part fileMarkdownWriter : FileMarkdownWriter;
        part compactHeadingMarkdownWriter : CompactHeadingMarkdownWriter;
        part markdownText : MarkdownText;
        part pageAnchorAllocator : PageAnchorAllocator;
        part markdownEscaper : MarkdownEscaper;
        part pathHelpers : PathHelpers;
        part outputManifest : OutputManifest;
        part symbolNameRegistry : SymbolNameRegistry;
        part globFileCollector : GlobFileCollector;
        part fileSystemGlobbing : FileSystemGlobbing;
        part fileScope : FileScope;
        part iDocumentationCoverageCapable : IDocumentationCoverageCapable;
    }
}
