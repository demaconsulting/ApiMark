using ApiMark.Core;
using ApiMark.Vhdl.VhdlAst;

namespace ApiMark.Vhdl;

/// <summary>Single-file emitter for VHDL API documentation.</summary>
internal sealed class VhdlEmitterSingleFile
{
    private readonly VhdlEmitter _emitter;
    private readonly IReadOnlyList<VhdlFileModel> _fileModels;

    /// <summary>Initializes a new VhdlEmitterSingleFile.</summary>
    /// <param name="emitter">The parent VhdlEmitter providing shared options and helpers.</param>
    /// <param name="fileModels">Parsed file models to emit.</param>
    internal VhdlEmitterSingleFile(VhdlEmitter emitter, IReadOnlyList<VhdlFileModel> fileModels)
    {
        _emitter = emitter;
        _fileModels = fileModels;
    }

    /// <summary>Emits all VHDL documentation into a single api.md file.</summary>
    /// <param name="factory">Factory for creating Markdown writers.</param>
    /// <param name="config">
    ///     Emit configuration: heading depth, title text, whether the title is omitted, and whether
    ///     members are compact. With
    ///     <see cref="EmitConfig.OmitTitle"/> the title is left out and every other heading moves up
    ///     one level, so the Entities and Packages headings are at the configured depth. With
    ///     <see cref="EmitConfig.CompactMembers"/> the sections of each entity and package
    ///     (Generics, Ports, Architectures, Types, Constants, Other Declarations, Components, and subprograms) are
    ///     written as anchored bold entries instead of headings.
    /// </param>
    /// <param name="context">Accepted for interface-signature consistency; not consumed by this implementation.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown before <c>api.md</c> is created when <see cref="EmitConfig.CompactMembers"/> is set
    ///     and the entity/package level is deeper than H6.
    /// </exception>
    internal void Emit(IMarkdownWriterFactory factory, EmitConfig config, IContext context)
    {
        // Suppress unused parameter warning
        _ = context;

        var depth = config.OmitTitle ? config.HeadingDepth - 1 : config.HeadingDepth;

        var allEntities = _fileModels
            .SelectMany(f => f.Entities.Select(e => (Entity: e, FileName: Path.GetFileName(f.FilePath), f.FileDoc)))
            .ToList();
        var allArchitectures = _fileModels
            .SelectMany(f => f.Architectures.Select(a => (Arch: a, FileName: Path.GetFileName(f.FilePath))))
            .ToList();
        var allPackages = _fileModels
            .SelectMany(f => f.Packages.Select(p => (Package: p, FileName: Path.GetFileName(f.FilePath), f.FileDoc)))
            .ToList();

        // With compact members every heading below the entity/package level (depth+2) is written
        // as an anchored bold entry instead. The compact level is validated before opening so an
        // invalid level never creates or leaks the api.md writer.
        if (config.CompactMembers)
        {
            CompactHeadingMarkdownWriter.ValidateMaxHeadingLevel(depth + 2);
        }

        var fileWriter = factory.CreateMarkdown("", "api");
        using var writer = config.CompactMembers
            ? new CompactHeadingMarkdownWriter(fileWriter, depth + 2)
            : fileWriter;

        // Emit a markdownlint disable directive for MD024 (duplicate headings) because
        // API documentation legitimately repeats section names such as "Generics", "Ports",
        // and "Architectures" under each entity, and subprogram names across packages.
        writer.WriteParagraph("<!-- markdownlint-disable MD024 -->");

        if (!config.OmitTitle)
        {
            writer.WriteHeading(depth, config.Title ?? $"{_emitter.Options.LibraryName} API Reference");
        }

        if (!string.IsNullOrWhiteSpace(_emitter.Options.Description))
        {
            writer.WriteParagraph(_emitter.Options.Description);
        }

        // Entities section
        if (allEntities.Count > 0)
        {
            writer.WriteHeading(depth + 1, "Entities");
            foreach (var (entity, fileName, fileDoc) in allEntities)
            {
                EmitEntitySection(writer, entity, fileName, fileDoc, allArchitectures, depth);
            }
        }

        // Packages section
        if (allPackages.Count > 0)
        {
            writer.WriteHeading(depth + 1, "Packages");
            foreach (var (pkg, fileName, fileDoc) in allPackages)
            {
                EmitPackageSection(writer, pkg, fileName, fileDoc, depth);
            }
        }

        writer.Complete();
    }

    /// <summary>
    ///     Emits the heading, summary, file description, tests, generics, ports, and architectures for a
    ///     single VHDL entity into the shared single-file writer.
    /// </summary>
    /// <param name="writer">Markdown writer to emit into.</param>
    /// <param name="entity">The entity declaration to emit.</param>
    /// <param name="fileName">Base filename of the source file containing this entity declaration.</param>
    /// <param name="fileDoc">File-level documentation of that source file, or null.</param>
    /// <param name="allArchitectures">
    ///     All architecture declarations across all parsed files; filtered to those
    ///     whose entity name matches <paramref name="entity"/>.
    /// </param>
    /// <param name="depth">Base heading depth for the library root; entity heading uses depth+2.</param>
    private static void EmitEntitySection(
        IMarkdownWriter writer,
        VhdlEntityDecl entity,
        string fileName,
        VhdlDocComment? fileDoc,
        List<(VhdlArchitectureDecl Arch, string FileName)> allArchitectures,
        int depth)
    {
        writer.WriteHeading(depth + 2, MarkdownEscaper.Escape(entity.Name));

        // Attribution: kind and source file
        writer.WriteParagraph($"*Entity declared in {MarkdownEscaper.CodeSpan(fileName)}*");

        var summary = VhdlEmitter.GetSummary(entity.Doc);
        writer.WriteParagraph(!string.IsNullOrEmpty(summary) ? summary : VhdlEmitter.NoDescriptionPlaceholder);

        var details = entity.Doc?.Details;
        if (!string.IsNullOrEmpty(details))
        {
            writer.WriteParagraph(details);
        }

        VhdlEmitter.WriteFileDescription(writer, fileDoc, fileName);
        VhdlEmitter.WriteTests(writer, entity.Doc, depth + 3);

        // Generics and Ports sections are emitted only when the entity declares at least one item
        if (entity.Generics.Count > 0)
        {
            writer.WriteHeading(depth + 3, "Generics");
            VhdlEmitter.WriteGenericsTable(writer, entity.Generics);
        }

        if (entity.Ports.Count > 0)
        {
            writer.WriteHeading(depth + 3, "Ports");
            VhdlEmitter.WritePortsTable(writer, entity.Ports);
        }

        var archsForEntity = allArchitectures
            .Where(t => VhdlEmitter.IdentifiersEqual(t.Arch.EntityName, entity.Name))
            .ToList();
        if (archsForEntity.Count > 0)
        {
            writer.WriteHeading(depth + 3, "Architectures");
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
    }

    /// <summary>
    ///     Emits the heading, summary, file description, tests, instantiated package, generics, types,
    ///     constants, other declarations, components, and subprograms for a single VHDL package into the
    ///     shared single-file writer.
    /// </summary>
    /// <param name="writer">Markdown writer to emit into.</param>
    /// <param name="pkg">The package declaration to emit.</param>
    /// <param name="fileName">Base filename of the source file containing this package declaration.</param>
    /// <param name="fileDoc">File-level documentation of that source file, or null.</param>
    /// <param name="depth">Base heading depth for the library root; package heading uses depth+2.</param>
    private static void EmitPackageSection(
        IMarkdownWriter writer,
        VhdlPackageDecl pkg,
        string fileName,
        VhdlDocComment? fileDoc,
        int depth)
    {
        writer.WriteHeading(depth + 2, MarkdownEscaper.Escape(pkg.Name));

        EmitPackageSummary(writer, pkg, fileName);
        VhdlEmitter.WriteFileDescription(writer, fileDoc, fileName);
        VhdlEmitter.WriteTests(writer, pkg.Doc, depth + 3);
        VhdlEmitter.WritePackageMembers(writer, pkg, depth + 3, type => EmitProtectedTypeMethods(writer, type));

        // Emit subprograms as individual sub-sections at depth+3; overloads are labeled with their type profile
        var labels = VhdlEmitter.BuildSubprogramLabels(pkg.Subprograms);
        for (var i = 0; i < pkg.Subprograms.Count; i++)
        {
            EmitSubprogramSection(writer, pkg.Subprograms[i], labels[i], depth);
        }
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
    ///     Emits a single subprogram sub-section within a package section, laid out like a C++ or
    ///     .NET member: signature, summary, optional details, tests, parameters table, and return value.
    /// </summary>
    /// <remarks>
    ///     The subprogram heading is the deepest heading (depth+3), the same level as C++ and .NET
    ///     members, so a <c>--depth</c> that is valid for one front end is valid for all three and a
    ///     table-of-contents depth cut-off hides the same kind of content in each. The parts below the
    ///     heading are therefore a code block, paragraphs, a list, and a table instead of sub-headings.
    ///     The heading is the subprogram's label (see <see cref="VhdlEmitter.BuildSubprogramLabels"/>), so
    ///     overloads get distinct headings and anchors.
    /// </remarks>
    /// <param name="writer">Markdown writer to emit into.</param>
    /// <param name="s">The subprogram declaration to emit.</param>
    /// <param name="label">The unescaped label of the subprogram: its name, or its overload label.</param>
    /// <param name="depth">Base heading depth for the library root; subprogram heading uses depth+3.</param>
    private static void EmitSubprogramSection(IMarkdownWriter writer, VhdlSubprogramDecl s, string label, int depth)
    {
        writer.WriteHeading(depth + 3, MarkdownEscaper.Escape(label));
        WriteSubprogramBody(writer, s);
    }

    /// <summary>
    ///     Emits the methods of a protected type inside its entry in the Types section: for each method a
    ///     paragraph with its bold label and kind, followed by the same body as a package subprogram.
    /// </summary>
    /// <remarks>
    ///     The type entry sits below the Types heading at the subprogram heading level, which is already the
    ///     deepest heading, so a method is introduced by a bold <c>**label** — *Kind*</c> paragraph instead of a
    ///     heading, like a component in the Components section.
    /// </remarks>
    /// <param name="writer">Markdown writer to emit into.</param>
    /// <param name="type">The protected type whose methods are emitted.</param>
    private static void EmitProtectedTypeMethods(IMarkdownWriter writer, VhdlTypeDecl type)
    {
        var labels = VhdlEmitter.BuildSubprogramLabels(type.Methods);
        for (var i = 0; i < type.Methods.Count; i++)
        {
            var method = type.Methods[i];
            writer.WriteParagraph($"**{MarkdownEscaper.Escape(labels[i])}** — *{VhdlEmitter.GetKindText(method.Kind)}*");
            WriteSubprogramBody(writer, method);
        }
    }

    /// <summary>
    ///     Writes everything of a subprogram below its heading or label: signature, summary, optional details,
    ///     tests, parameters table, and return value.
    /// </summary>
    /// <param name="writer">Markdown writer to emit into.</param>
    /// <param name="s">The subprogram declaration to emit.</param>
    private static void WriteSubprogramBody(IMarkdownWriter writer, VhdlSubprogramDecl s)
    {
        // Signature first, as a fenced vhdl code block, matching the C++ and .NET member layout
        writer.WriteSignature("vhdl", s.Signature);

        // Summary paragraph
        var subSummary = VhdlEmitter.GetSummary(s.Doc) ?? VhdlEmitter.NoDescriptionPlaceholder;
        writer.WriteParagraph(subSummary);

        // Optional extended details paragraph
        var subDetails = s.Doc?.Details;
        if (!string.IsNullOrEmpty(subDetails))
        {
            writer.WriteParagraph(subDetails);
        }

        // Bold-labeled tests list (no heading) if the doc comment has @test descriptions
        VhdlEmitter.WriteTestsParagraph(writer, s.Doc);

        // Parameters table (no heading) if the subprogram has parsed formal parameters
        if (s.Parameters.Count > 0)
        {
            VhdlEmitter.WriteParametersTable(writer, s);
        }

        // Bold-labeled return value paragraph (no heading) if this is a function (ReturnType is non-null)
        if (s.ReturnType != null)
        {
            writer.WriteParagraph($"**Returns:** {s.Doc?.Returns ?? VhdlEmitter.NoDescriptionPlaceholder}");
        }
    }
}
