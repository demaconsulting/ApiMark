using ApiMark.Core;
using ApiMark.Vhdl.VhdlAst;

namespace ApiMark.Vhdl;

/// <summary>Gradual-disclosure emitter for VHDL API documentation.</summary>
internal sealed class VhdlEmitterGradualDisclosure
{
    private readonly VhdlEmitter _emitter;
    private readonly IReadOnlyList<VhdlFileModel> _fileModels;

    /// <summary>Initializes a new VhdlEmitterGradualDisclosure.</summary>
    /// <param name="emitter">The parent VhdlEmitter providing shared options and helpers.</param>
    /// <param name="fileModels">Parsed file models to emit.</param>
    internal VhdlEmitterGradualDisclosure(VhdlEmitter emitter, IReadOnlyList<VhdlFileModel> fileModels)
    {
        _emitter = emitter;
        _fileModels = fileModels;
    }

    /// <summary>Emits gradual-disclosure Markdown output: one file per entity/package plus an api index, with architectures rendered inline on entity pages.</summary>
    /// <param name="factory">Factory for creating per-file Markdown writers.</param>
    /// <param name="config">Only <see cref="EmitConfig.Title"/> is consumed, for the index page heading — format selection is performed upstream by VhdlEmitter.</param>
    /// <param name="context">Accepted for interface-signature consistency; not consumed by this implementation.</param>
    internal void Emit(IMarkdownWriterFactory factory, EmitConfig config, IContext context)
    {
        // Suppress unused parameter warning
        _ = context;

        // Collect all entities, architectures (with source filename), packages across all files
        var allEntities = _fileModels
            .SelectMany(f => f.Entities.Select(e => (Entity: e, FileName: Path.GetFileName(f.FilePath), f.FileDoc)))
            .ToList();
        var allArchitectures = _fileModels
            .SelectMany(f => f.Architectures.Select(a => (Arch: a, FileName: Path.GetFileName(f.FilePath))))
            .ToList();
        var allPackages = _fileModels
            .SelectMany(f => f.Packages.Select(p => (Package: p, FileName: Path.GetFileName(f.FilePath), f.FileDoc)))
            .ToList();

        // Emit api.md index page
        EmitApiIndexPage(factory, allEntities.Select(t => t.Entity).ToList(), allPackages.Select(t => t.Package).ToList(), config.Title);

        // Emit entity detail pages
        foreach (var (entity, fileName, fileDoc) in allEntities)
        {
            EmitEntityPage(factory, entity, fileName, fileDoc, allArchitectures);
        }

        // Emit package detail pages and per-subprogram detail files
        foreach (var (pkg, fileName, fileDoc) in allPackages)
        {
            EmitPackagePage(factory, pkg, fileName, fileDoc);
        }
    }

    /// <summary>
    ///     Emits the api.md index page listing all entities and packages with navigation links
    ///     to their individual detail pages.
    /// </summary>
    /// <param name="factory">Factory for creating the Markdown writer.</param>
    /// <param name="allEntities">All entity declarations across all parsed files.</param>
    /// <param name="allPackages">All package declarations across all parsed files.</param>
    /// <param name="title">
    ///     Heading text from <see cref="EmitConfig.Title"/>, or <see langword="null"/> for the
    ///     default <c>{LibraryName} API Reference</c>.
    /// </param>
    private void EmitApiIndexPage(
        IMarkdownWriterFactory factory,
        List<VhdlEntityDecl> allEntities,
        List<VhdlPackageDecl> allPackages,
        string? title)
    {
        using var writer = factory.CreateMarkdown("", "api");
        writer.WriteHeading(1, title ?? $"{_emitter.Options.LibraryName} API Reference");

        if (!string.IsNullOrWhiteSpace(_emitter.Options.Description))
        {
            writer.WriteParagraph(_emitter.Options.Description);
        }

        if (allEntities.Count > 0)
        {
            writer.WriteHeading(2, "Entities");
            var headers = new[] { "Name", VhdlEmitter.DescriptionColumnHeader };
            var rows = allEntities.Select(e =>
                new[] { $"[{MarkdownEscaper.Escape(e.Name)}]({_emitter.Names.Link(string.Empty, e)})", VhdlEmitter.GetSummary(e.Doc) ?? VhdlEmitter.NoDescriptionPlaceholder });
            writer.WriteTable(headers, rows);
        }

        if (allPackages.Count > 0)
        {
            writer.WriteHeading(2, "Packages");
            var headers = new[] { "Name", VhdlEmitter.DescriptionColumnHeader };
            var rows = allPackages.Select(p =>
                new[] { $"[{MarkdownEscaper.Escape(p.Name)}]({_emitter.Names.Link(string.Empty, p)})", VhdlEmitter.GetSummary(p.Doc) ?? VhdlEmitter.NoDescriptionPlaceholder });
            writer.WriteTable(headers, rows);
        }

        writer.Complete();
    }

    /// <summary>
    ///     Emits the detail page for a single VHDL entity, including its summary, file description, tests,
    ///     generics, ports, and the architectures that implement it.
    /// </summary>
    /// <param name="factory">Factory for creating the per-entity Markdown writer.</param>
    /// <param name="entity">The entity declaration to emit.</param>
    /// <param name="fileName">Base filename of the source file containing this entity declaration.</param>
    /// <param name="fileDoc">File-level documentation of that source file, or null.</param>
    /// <param name="allArchitectures">
    ///     All architecture declarations across all parsed files; filtered to those
    ///     whose entity name matches <paramref name="entity"/>.
    /// </param>
    private void EmitEntityPage(
        IMarkdownWriterFactory factory,
        VhdlEntityDecl entity,
        string fileName,
        VhdlDocComment? fileDoc,
        List<(VhdlArchitectureDecl Arch, string FileName)> allArchitectures)
    {
        using var writer = factory.CreateMarkdown(_emitter.Names.Directory(entity), _emitter.Names.Name(entity));
        writer.WriteHeading(1, MarkdownEscaper.Escape(entity.Name));

        // Attribution: kind and source file
        writer.WriteParagraph($"*Entity declared in {MarkdownEscaper.CodeSpan(fileName)}*");

        var summary = VhdlEmitter.GetSummary(entity.Doc) ?? VhdlEmitter.NoDescriptionPlaceholder;
        writer.WriteParagraph(summary);

        var details = entity.Doc?.Details;
        if (!string.IsNullOrEmpty(details))
        {
            writer.WriteParagraph(details);
        }

        VhdlEmitter.WriteFileDescription(writer, fileDoc, fileName);
        VhdlEmitter.WriteTests(writer, entity.Doc, 2);

        // Generics and Ports sections are emitted only when the entity declares at least one item
        if (entity.Generics.Count > 0)
        {
            writer.WriteHeading(2, "Generics");
            VhdlEmitter.WriteGenericsTable(writer, entity.Generics);
        }

        if (entity.Ports.Count > 0)
        {
            writer.WriteHeading(2, "Ports");
            VhdlEmitter.WritePortsTable(writer, entity.Ports);
        }

        // List architectures that implement this entity
        var archsForEntity = allArchitectures
            .Where(t => VhdlEmitter.IdentifiersEqual(t.Arch.EntityName, entity.Name))
            .ToList();
        if (archsForEntity.Count > 0)
        {
            writer.WriteHeading(2, "Architectures");
            foreach (var (arch, archFileName) in archsForEntity)
            {
                // Emit architecture as: **name** (`filename`): summary  or  **name** (`filename`)
                var archSummary = VhdlEmitter.GetSummary(arch.Doc);
                var archLabel = $"**{MarkdownEscaper.Escape(arch.Name)}** ({MarkdownEscaper.CodeSpan(archFileName)})";
                writer.WriteParagraph(!string.IsNullOrEmpty(archSummary)
                    ? $"{archLabel}: {archSummary}"
                    : archLabel);

                // Emit extended architecture details as a follow-on paragraph if present
                var archDetails = arch.Doc?.Details;
                if (!string.IsNullOrEmpty(archDetails))
                {
                    writer.WriteParagraph(archDetails);
                }

                // List the documented internals (types, constants, signals, processes); undocumented ones are omitted
                if (VhdlEmitter.FormatArchitectureInternals(arch) is { } internals)
                {
                    writer.WriteParagraph(internals);
                }
            }
        }

        writer.Complete();
    }

    /// <summary>
    ///     Emits the package detail page for a single VHDL package and spawns a per-subprogram
    ///     detail file for each subprogram declared in the package.
    /// </summary>
    /// <param name="factory">Factory for creating Markdown writers for the package page and subprogram pages.</param>
    /// <param name="pkg">The package declaration to emit.</param>
    /// <param name="fileName">Base filename of the source file containing this package declaration.</param>
    /// <param name="fileDoc">File-level documentation of that source file, or null.</param>
    private void EmitPackagePage(IMarkdownWriterFactory factory, VhdlPackageDecl pkg, string fileName, VhdlDocComment? fileDoc)
    {
        var names = _emitter.Names;
        using var writer = factory.CreateMarkdown(names.Directory(pkg), names.Name(pkg));
        writer.WriteHeading(1, MarkdownEscaper.Escape(pkg.Name));

        EmitPackageSummary(writer, pkg, fileName);
        VhdlEmitter.WriteFileDescription(writer, fileDoc, fileName);
        VhdlEmitter.WriteTests(writer, pkg.Doc, 2);
        VhdlEmitter.WritePackageMembers(writer, pkg, 2);
        EmitPackageSubprogramList(writer, pkg);

        // Emit one detail file per subprogram with full documentation, in the folder of the package page
        foreach (var s in pkg.Subprograms)
        {
            EmitSubprogramDetailPage(factory, pkg, s);
        }

        writer.Complete();
    }

    /// <summary>Emits the attribution line, summary, and optional extended details for a package.</summary>
    /// <param name="writer">Markdown writer to emit into.</param>
    /// <param name="pkg">The package declaration to emit.</param>
    /// <param name="fileName">Base filename of the source file containing this package declaration.</param>
    private static void EmitPackageSummary(IMarkdownWriter writer, VhdlPackageDecl pkg, string fileName)
    {
        // Attribution: kind and source file
        writer.WriteParagraph($"*Package declared in {MarkdownEscaper.CodeSpan(fileName)}*");

        // Emit package summary paragraph
        var summary = VhdlEmitter.GetSummary(pkg.Doc);
        writer.WriteParagraph(!string.IsNullOrEmpty(summary) ? summary : VhdlEmitter.NoDescriptionPlaceholder);

        // Emit extended package details as a second paragraph if present
        var pkgDetails = pkg.Doc?.Details;
        if (!string.IsNullOrEmpty(pkgDetails))
        {
            writer.WriteParagraph(pkgDetails);
        }
    }

    /// <summary>Emits the subprograms section as linked paragraphs pointing to per-subprogram detail files.</summary>
    /// <param name="writer">Markdown writer to emit into.</param>
    /// <param name="pkg">The package declaration whose subprograms are emitted.</param>
    private void EmitPackageSubprogramList(IMarkdownWriter writer, VhdlPackageDecl pkg)
    {
        if (pkg.Subprograms.Count == 0)
        {
            return;
        }

        var pageDirectory = _emitter.Names.Directory(pkg);
        writer.WriteHeading(2, "Subprograms");
        foreach (var s in pkg.Subprograms)
        {
            // Paragraph: linked name and kind label — subfolder path so the reader can navigate
            var detailFile = _emitter.Names.Link(pageDirectory, s);
            var kindText = s.Kind == VhdlSubprogramKind.Function ? "Function" : "Procedure";
            writer.WriteParagraph($"**[{MarkdownEscaper.Escape(s.Name)}]({detailFile})** — *{kindText}*");

            // Summary paragraph
            var subSummary = VhdlEmitter.GetSummary(s.Doc) ?? VhdlEmitter.NoDescriptionPlaceholder;
            writer.WriteParagraph(subSummary);
        }
    }

    /// <summary>
    ///     Emits the per-subprogram detail file for a single VHDL subprogram within a package,
    ///     including attribution, summary, tests, parameters, return type, and signature.
    /// </summary>
    /// <param name="factory">Factory for creating the per-subprogram Markdown writer.</param>
    /// <param name="pkg">The owning package declaration, used for attribution.</param>
    /// <param name="s">The subprogram declaration to emit.</param>
    private void EmitSubprogramDetailPage(
        IMarkdownWriterFactory factory,
        VhdlPackageDecl pkg,
        VhdlSubprogramDecl s)
    {
        using var subWriter = factory.CreateMarkdown(_emitter.Names.Directory(s), _emitter.Names.Name(s));
        subWriter.WriteHeading(1, MarkdownEscaper.Escape(s.Name));

        // Attribution: kind and owning package name
        var kindText = s.Kind == VhdlSubprogramKind.Function ? "Function" : "Procedure";
        subWriter.WriteParagraph($"*{kindText} in {MarkdownEscaper.CodeSpan(pkg.Name)}*");

        // Summary paragraph
        var subSummary = VhdlEmitter.GetSummary(s.Doc) ?? VhdlEmitter.NoDescriptionPlaceholder;
        subWriter.WriteParagraph(subSummary);

        // Optional extended details paragraph
        var subDetails = s.Doc?.Details;
        if (!string.IsNullOrEmpty(subDetails))
        {
            subWriter.WriteParagraph(subDetails);
        }

        VhdlEmitter.WriteTests(subWriter, s.Doc, 2);

        // Parameters table if the subprogram has parsed formal parameters
        if (s.Parameters.Count > 0)
        {
            subWriter.WriteHeading(2, "Parameters");
            VhdlEmitter.WriteParametersTable(subWriter, s);
        }

        // Returns section if this is a function (ReturnType is non-null)
        if (s.ReturnType != null)
        {
            subWriter.WriteHeading(2, "Returns");
            subWriter.WriteParagraph(s.Doc?.Returns ?? VhdlEmitter.NoDescriptionPlaceholder);
        }

        // Signature section is always emitted as a fenced vhdl code block
        subWriter.WriteHeading(2, "Signature");
        subWriter.WriteSignature("vhdl", s.Signature);
        subWriter.Complete();
    }
}
