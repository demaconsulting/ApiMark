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

        // The landing text is Markdown: its headings move below the page title (see MarkdownFragment);
        // the Entities and Packages tables have headings of their own
        if (!string.IsNullOrWhiteSpace(_emitter.Options.Description))
        {
            MarkdownFragment.Parse(_emitter.Options.Description).Write(writer, 2);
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
    ///     detail file for each subprogram declared in the package and each method of its protected types.
    /// </summary>
    /// <remarks>
    ///     The methods of a protected type are listed inside its entry in the Types section, in the same linked
    ///     form as the Subprograms section, and their detail pages live in a folder named after the type inside
    ///     the package folder.
    /// </remarks>
    /// <param name="factory">Factory for creating Markdown writers for the package page and subprogram pages.</param>
    /// <param name="pkg">The package declaration to emit.</param>
    /// <param name="fileName">Base filename of the source file containing this package declaration.</param>
    /// <param name="fileDoc">File-level documentation of that source file, or null.</param>
    private void EmitPackagePage(IMarkdownWriterFactory factory, VhdlPackageDecl pkg, string fileName, VhdlDocComment? fileDoc)
    {
        var names = _emitter.Names;
        var pageDirectory = names.Directory(pkg);
        using var writer = factory.CreateMarkdown(pageDirectory, names.Name(pkg));
        writer.WriteHeading(1, MarkdownEscaper.Escape(pkg.Name));

        EmitPackageSummary(writer, pkg, fileName);
        VhdlEmitter.WriteFileDescription(writer, fileDoc, fileName);
        VhdlEmitter.WriteTests(writer, pkg.Doc, 2);
        VhdlEmitter.WritePackageMembers(writer, pkg, 2, type => WriteSubprogramLinks(writer, pageDirectory, type.Methods));
        if (pkg.Subprograms.Count > 0)
        {
            writer.WriteHeading(2, "Subprograms");
            WriteSubprogramLinks(writer, pageDirectory, pkg.Subprograms);
        }

        // Emit one detail file per subprogram with full documentation, in the folder of the package page
        var labels = VhdlEmitter.BuildSubprogramLabels(pkg.Subprograms);
        for (var i = 0; i < pkg.Subprograms.Count; i++)
        {
            EmitSubprogramDetailPage(factory, pkg.Subprograms[i], labels[i], $"in {MarkdownEscaper.CodeSpan(pkg.Name)}");
        }

        // Emit one detail file per protected type method, in the folder of the type inside the package folder
        foreach (var type in pkg.Types)
        {
            var owner = $"of protected type {MarkdownEscaper.CodeSpan(type.Name)} in {MarkdownEscaper.CodeSpan(pkg.Name)}";
            var methodLabels = VhdlEmitter.BuildSubprogramLabels(type.Methods);
            for (var i = 0; i < type.Methods.Count; i++)
            {
                EmitSubprogramDetailPage(factory, type.Methods[i], methodLabels[i], owner);
            }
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

    /// <summary>
    ///     Writes the linked entries of a list of subprograms that have detail pages: the subprograms of a
    ///     package, or the methods of a protected type.
    /// </summary>
    /// <remarks>
    ///     Each entry is a paragraph with the bold, linked label and the kind, followed by a summary paragraph.
    ///     The label is the plain name, or the overload label when the name is overloaded in the list (see
    ///     <see cref="VhdlEmitter.BuildSubprogramLabels"/>), so overloads that link to numbered pages can be told
    ///     apart without opening them.
    /// </remarks>
    /// <param name="writer">Markdown writer to emit into.</param>
    /// <param name="pageDirectory">The directory of the page that holds the links.</param>
    /// <param name="subprograms">The subprograms to list, in source order.</param>
    private void WriteSubprogramLinks(IMarkdownWriter writer, string pageDirectory, IReadOnlyList<VhdlSubprogramDecl> subprograms)
    {
        var labels = VhdlEmitter.BuildSubprogramLabels(subprograms);
        for (var i = 0; i < subprograms.Count; i++)
        {
            // Paragraph: linked label and kind label — subfolder path so the reader can navigate
            var s = subprograms[i];
            var detailFile = _emitter.Names.Link(pageDirectory, s);
            writer.WriteParagraph($"**[{MarkdownEscaper.Escape(labels[i])}]({detailFile})** — *{VhdlEmitter.GetKindText(s.Kind)}*");

            // Summary paragraph
            var subSummary = VhdlEmitter.GetSummary(s.Doc) ?? VhdlEmitter.NoDescriptionPlaceholder;
            writer.WriteParagraph(subSummary);
        }
    }

    /// <summary>
    ///     Emits the per-subprogram detail file for a single VHDL subprogram of a package or method of a
    ///     protected type, including attribution, summary, tests, parameters, return type, and signature.
    /// </summary>
    /// <param name="factory">Factory for creating the per-subprogram Markdown writer.</param>
    /// <param name="s">The subprogram declaration to emit.</param>
    /// <param name="label">The unescaped heading label: the name, or the overload label when the name is overloaded.</param>
    /// <param name="owner">
    ///     The Markdown attribution of the owner, shown after the kind: <c>in `pkg`</c> for a package
    ///     subprogram, or <c>of protected type `type` in `pkg`</c> for a method.
    /// </param>
    private void EmitSubprogramDetailPage(
        IMarkdownWriterFactory factory,
        VhdlSubprogramDecl s,
        string label,
        string owner)
    {
        using var subWriter = factory.CreateMarkdown(_emitter.Names.Directory(s), _emitter.Names.Name(s));
        subWriter.WriteHeading(1, MarkdownEscaper.Escape(label));

        // Attribution: kind and owning package (and protected type) name
        subWriter.WriteParagraph($"*{VhdlEmitter.GetKindText(s.Kind)} {owner}*");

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
