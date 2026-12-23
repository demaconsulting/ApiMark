// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.
// cspell:ignore itemint

using ApiMark.Core;
using Mono.Cecil;
using static ApiMark.DotNet.DotNetEmitter;

namespace ApiMark.DotNet;

/// <summary>
///     Mutable accumulators for the per-kind member table rows and external type references
///     collected while writing a single type page. Used to reduce the parameter count on the
///     member-processing helpers in <see cref="DotNetEmitterGradualDisclosure"/>.
/// </summary>
internal sealed class MemberRowBuckets
{
    /// <summary>Gets the accumulated constructor table rows.</summary>
    internal List<string[]> ConstructorRows { get; } = [];

    /// <summary>Gets the accumulated property table rows.</summary>
    internal List<string[]> PropertyRows { get; } = [];

    /// <summary>Gets the accumulated method table rows.</summary>
    internal List<string[]> MethodRows { get; } = [];

    /// <summary>Gets the accumulated field table rows.</summary>
    internal List<string[]> FieldRows { get; } = [];

    /// <summary>Gets the accumulated event table rows.</summary>
    internal List<string[]> EventRows { get; } = [];

    /// <summary>
    ///     Gets the accumulated member table rows of each C# 14 extension block, keyed by the block's marker
    ///     type; listed in the type page's Extension Members section under the block.
    /// </summary>
    internal Dictionary<TypeDefinition, List<string[]>> ExtensionRows { get; } = [];

    /// <summary>Gets the accumulated external type references found in type-column cells on the page.</summary>
    internal SortedSet<ExternalTypeInfo> ExternalTypes { get; } = [];

    /// <summary>Adds a member table row to the rows of an extension block.</summary>
    /// <param name="block">The block that declares the member.</param>
    /// <param name="row">The row cells: member link, type, description.</param>
    internal void AddExtensionRow(ExtensionBlock block, string[] row)
    {
        if (!ExtensionRows.TryGetValue(block.MarkerType, out var rows))
        {
            rows = [];
            ExtensionRows[block.MarkerType] = rows;
        }

        rows.Add(row);
    }
}

/// <summary>
///     Writes the complete gradual-disclosure Markdown tree for a .NET assembly:
///     one assembly index page, one namespace summary page per namespace, one type page
///     per visible type, and one detail page per visible member.
/// </summary>
/// <remarks>
///     Created exclusively by <see cref="DotNetEmitter.Emit"/> when the requested output
///     format is not <see cref="OutputFormat.SingleFile"/>.
/// </remarks>
internal sealed class DotNetEmitterGradualDisclosure
{
    /// <summary>Fenced code block / signature language identifier for C# content.</summary>
    private const string CSharpLanguageId = "csharp";

    /// <summary>Separator placed between the crumbs of a page's breadcrumb navigation paragraph.</summary>
    private const string BreadcrumbSeparator = " › ";

    /// <summary>Maximum number of types listed in the "Key Types" column of <c>api.md</c>.</summary>
    private const int KeyTypeCount = 3;

    /// <summary>Column header used for member-name table columns across type and combined pages.</summary>
    private const string MemberColumnHeader = "Member";

    /// <summary>Neutral index summary used when the overloads of a group document themselves differently.</summary>
    private const string OverloadedSummary = "Overloaded; see the member page.";

    /// <summary>
    ///     The H1 of a type's operators page, shared by the page writer and the anchor allocator
    ///     (<see cref="BuildOperatorAnchors"/>) so the allocator counts exactly the heading written.
    /// </summary>
    private const string OperatorsPageHeading = "Operators";

    /// <summary>
    ///     The heading of the External Types section at the end of a page, shared by
    ///     <see cref="WriteExternalTypesSection"/> and the operator anchor allocator
    ///     (<see cref="BuildOperatorAnchors"/>), which reserves its id.
    /// </summary>
    private const string ExternalTypesHeading = "External Types";

    /// <summary>Parent emitter providing shared helper methods and the data model.</summary>
    private readonly DotNetEmitter _emitter;

    /// <summary>Pre-parsed assembly data.</summary>
    private readonly DotNetAstModel _model;

    /// <summary>
    ///     Initializes a new <see cref="DotNetEmitterGradualDisclosure"/>.
    /// </summary>
    /// <param name="emitter">Parent emitter providing shared helpers.</param>
    /// <param name="model">Pre-parsed assembly data.</param>
    internal DotNetEmitterGradualDisclosure(DotNetEmitter emitter, DotNetAstModel model)
    {
        _emitter = emitter;
        _model = model;
    }

    /// <summary>
    ///     Builds a <see cref="CrefLinkContext"/> scoped to <paramref name="currentFolder"/>,
    ///     binding the assembly-wide <c>cref</c>-resolution pieces (<see cref="DotNetAstModel.CrefTargets"/>,
    ///     <see cref="DotNetAstModel.Resolver"/>, <see cref="DotNetAstModel.MemberPageIndex"/>) and
    ///     the "will this symbol actually be emitted" delegates to the current page's folder.
    /// </summary>
    /// <remarks>
    ///     A type is considered emitted when its XML-doc type identifier is present in
    ///     <see cref="DotNetAstModel.EmittedTypeIds"/>; a member is considered emitted when its
    ///     XML-doc member identifier is present in <see cref="DotNetAstModel.MemberPageIndex"/> —
    ///     both sets are populated once, up front, by <c>DotNetGenerator.Parse</c> using the exact
    ///     same visibility rules this emitter itself uses when actually writing pages, so no
    ///     visibility logic is duplicated here.
    ///     <para>
    ///     Callers writing a page in a different folder than the one most recently built (e.g. a
    ///     member page living one level below its type's own page) derive a new context via
    ///     <c>with { CurrentFolder = ... }</c> instead of calling this method again, since the
    ///     other fields never change within a single emit run.
    ///     </para>
    /// </remarks>
    /// <param name="currentFolder">Folder path of the Markdown file about to be rendered.</param>
    /// <returns>A <see cref="CrefLinkContext"/> scoped to <paramref name="currentFolder"/>.</returns>
    private CrefLinkContext BuildCrefLinkContext(string currentFolder) =>
        new(
            _model.CrefTargets,
            _model.Resolver,
            _model.MemberPageIndex,
            type => _model.EmittedTypeIds.Contains(BuildTypeId(type)),
            member => _model.MemberPageIndex.ContainsKey(BuildMemberId(member)),
            currentFolder);

    /// <summary>Dispatches to <see cref="EmitGradualDisclosure"/>.</summary>
    /// <param name="factory">Factory for creating per-file Markdown writers.</param>
    /// <param name="config">Output configuration; only <see cref="EmitConfig.Title"/> is used, for the index page heading.</param>
    /// <param name="context">Output channel for informational messages (unused for gradual-disclosure format).</param>
    internal void Emit(IMarkdownWriterFactory factory, EmitConfig config, IContext context)
    {
        EmitGradualDisclosure(factory, config.Title);
    }

    // =========================================================================
    // Gradual-disclosure emitter
    // =========================================================================

    /// <summary>
    ///     Emits the full gradual-disclosure Markdown tree: one assembly index page,
    ///     one namespace summary per namespace, one type page per visible type, and
    ///     one detail page per visible member.
    /// </summary>
    /// <param name="factory">Factory for creating per-file Markdown writers.</param>
    /// <param name="title">Index page heading text, or <see langword="null"/> for the default.</param>
    private void EmitGradualDisclosure(IMarkdownWriterFactory factory, string? title)
    {
        // Write the top-level assembly index page with the assembly name (or the configured title) as title
        using var apiWriter = factory.CreateMarkdown("", "api");

        apiWriter.WriteHeading(1, title ?? _model.Assembly.Name.Name + " API Reference");

        // Prefer an explicitly-supplied LibraryDescription option over the compiled
        // AssemblyDescriptionAttribute, falling back to the attribute only when the option
        // isn't supplied
        var assemblyDescription = GetAssemblyDescription(_model.Assembly, _model.Options.LibraryDescription);

        // The landing text is Markdown: its headings move below the page title (see MarkdownFragment)
        var landingHeadings = string.IsNullOrWhiteSpace(assemblyDescription)
            ? 0
            : MarkdownFragment.Parse(assemblyDescription).Write(apiWriter, 2);

        // All-namespaces table — lists every namespace so AI agents get a complete map in one
        // read; counts reflect only the types declared directly in each namespace (not children)
        var rootLinkContext = BuildCrefLinkContext("");
        var nsHeaders = new[] { "Namespace", "Types", "Key Types", DotNetEmitter.DescriptionColumnHeader };
        var nsRows = _model.AllNamespaces.Select(nsName =>
        {
            var folderPath = GetNamespaceFolderPath(nsName, _model.RootNamespaces);
            var link = $"{folderPath}.md";
            var typeCount = _model.ByNamespace.TryGetValue(nsName, out var nsTypes) ? nsTypes.Count : 0;
            var description = NamespaceRowDescription(nsName, _model.NamespaceDescriptions, _model.NamespaceFiles, _model.XmlDocs, rootLinkContext);
            return new[] { $"[{EscapeMarkdownHeading(GetNamespaceDisplayName(nsName))}]({link})", typeCount.ToString(), BuildKeyTypesCell(nsName, folderPath), description };
        });

        // After a landing text with headings, the namespace map gets a heading of its own, so it is
        // not read as part of the text's last section
        if (landingHeadings > 0)
        {
            apiWriter.WriteHeading(2, "Namespaces");
        }

        WriteStartHere(apiWriter);
        apiWriter.WriteTable(nsHeaders, nsRows);

        // File naming and path convention appendix — placed at the end of api.md so that
        // the namespace table is immediately accessible without scrolling past prose
        apiWriter.WriteHeading(2, "File Naming and Path Convention");
        apiWriter.WriteParagraph(
            "Documentation paths are derived deterministically from fully-qualified symbol names. " +
            "A generic type adds its arity in braces (`Foo{1}`), illegal characters become `_`, and when two " +
            "symbols would share a name (compared without regard to case) the plain name goes to the " +
            "namespace, then the type, then the member, and the other symbol gets a numeric suffix (`-2`) " +
            "only as a last resort.");
        var conventionHeaders = new[] { "Symbol kind", "Path pattern" };
        var conventionRows = new[]
        {
            new[] { "Root namespace", "`{Namespace}.md`" },
            new[] { "Child namespace", "`{ParentPath}/{ChildName}.md`" },
            new[] { "Type", "`{NamespacePath}/{TypeName}.md`" },
            new[] { "Nested type", "`{NamespacePath}/{TypeName}/{NestedTypeName}.md`" },
            new[] { MemberColumnHeader, "`{NamespacePath}/{TypeName}/{MemberName}.md`" },
            new[] { "Operators", "`{NamespacePath}/{TypeName}/operators.md`" },
        };
        apiWriter.WriteTable(conventionHeaders, conventionRows);

        // Write one namespace page per namespace, ordered so parents precede children
        foreach (var namespaceName in _model.AllNamespaces)
        {
            WriteNamespacePage(
                factory,
                namespaceName,
                new NamespaceDocContext(
                    _model.AllNamespaces,
                    _model.ByNamespace,
                    _model.RootNamespaces,
                    _model.NamespaceDescriptions,
                    _model.NamespaceFiles,
                    _model.XmlDocs,
                    _model.Resolver));
        }

        apiWriter.Complete();
    }

    /// <summary>
    ///     Writes the "Start here" paragraph of <c>api.md</c>, linking to the namespace that declares
    ///     the most types (the first in ordinal order on ties) so readers and agents have one obvious
    ///     entry point. Nothing is written when no namespace declares a type.
    /// </summary>
    /// <param name="apiWriter">The writer for <c>api.md</c>.</param>
    private void WriteStartHere(IMarkdownWriter apiWriter)
    {
        string? best = null;
        var bestCount = 0;
        foreach (var nsName in _model.AllNamespaces)
        {
            var count = _model.ByNamespace.TryGetValue(nsName, out var types) ? types.Count : 0;
            if (count > bestCount)
            {
                best = nsName;
                bestCount = count;
            }
        }

        if (best != null)
        {
            var link = $"{GetNamespaceFolderPath(best, _model.RootNamespaces)}.md";
            apiWriter.WriteParagraph($"**Start here:** [{EscapeMarkdownHeading(GetNamespaceDisplayName(best))}]({link})");
        }
    }

    /// <summary>
    ///     Builds the "Key Types" cell of an <c>api.md</c> namespace row: up to
    ///     <see cref="KeyTypeCount"/> linked types, documented types first and each group alphabetical.
    /// </summary>
    /// <param name="namespaceName">The namespace whose key types to list.</param>
    /// <param name="namespaceFolderPath">The namespace's folder path (the root of the type page keys).</param>
    /// <returns>The comma-separated links, or an empty string when the namespace declares no types.</returns>
    private string BuildKeyTypesCell(string namespaceName, string namespaceFolderPath)
    {
        if (!_model.ByNamespace.TryGetValue(namespaceName, out var types))
        {
            return string.Empty;
        }

        var keyTypes = types
            .OrderBy(t => string.IsNullOrEmpty(_model.XmlDocs.GetSummary(BuildTypeId(t))) ? 1 : 0)
            .ThenBy(t => StripArity(t.Name), StringComparer.Ordinal)
            .ThenBy(t => t.Name, StringComparer.Ordinal)
            .Take(KeyTypeCount)
            .Select(t => $"[{EscapeMarkdownHeading(BuildTypeDisplayName(t))}]({namespaceFolderPath}/{GetTypeFileName(t)}.md)");
        return string.Join(", ", keyTypes);
    }

    /// <summary>
    ///     Computes the description cell value of a namespace row in an index table: the first prose
    ///     paragraph of the namespace's Markdown file, or the description of its <c>NamespaceDoc</c>
    ///     class (see <see cref="NamespaceTableDescription"/>), otherwise the
    ///     <see cref="DotNetEmitter.NoDescriptionPlaceholder"/>.
    /// </summary>
    /// <param name="namespaceName">The namespace of the row.</param>
    /// <param name="descriptions">The namespace descriptions from <c>NamespaceDoc</c> classes.</param>
    /// <param name="files">The namespace texts from Markdown files.</param>
    /// <param name="xmlDocs">Documentation index used to fetch a <c>NamespaceDoc</c> class's text.</param>
    /// <param name="linkContext">Cross-reference linking context scoped to the table's containing page.</param>
    /// <returns>The single-line description cell value.</returns>
    private static string NamespaceRowDescription(
        string namespaceName,
        IReadOnlyDictionary<string, NamespaceDescription> descriptions,
        IReadOnlyDictionary<string, MarkdownFragment> files,
        XmlDocReader xmlDocs,
        CrefLinkContext linkContext)
    {
        if (files.TryGetValue(namespaceName, out var file))
        {
            return file.Summary ?? DotNetEmitter.NoDescriptionPlaceholder;
        }

        return descriptions.TryGetValue(namespaceName, out var description)
            ? NamespaceTableDescription(description, xmlDocs, linkContext)
            : DotNetEmitter.NoDescriptionPlaceholder;
    }

    /// <summary>
    ///     Computes the description cell value for a namespace row in a single-row Markdown
    ///     table: the summary when present, otherwise the remarks collapsed to a single line,
    ///     otherwise the <see cref="DotNetEmitter.NoDescriptionPlaceholder"/>.
    /// </summary>
    /// <remarks>
    ///     Remarks may span multiple paragraphs, so they are collapsed to a single line to keep
    ///     the one-row table cell well-formed. Summary text is already single-line by convention.
    /// </remarks>
    /// <param name="desc">The namespace description whose summary or remarks to render.</param>
    /// <param name="xmlDocs">Documentation index used to fetch the summary/remarks text.</param>
    /// <param name="linkContext">
    ///     Cross-reference linking context scoped to the table's containing page, so a
    ///     <c>&lt;see cref&gt;</c> in the namespace summary/remarks links the same way it
    ///     would in a type's own description.
    /// </param>
    /// <returns>The single-line description cell value.</returns>
    private static string NamespaceTableDescription(NamespaceDescription desc, XmlDocReader xmlDocs, CrefLinkContext linkContext)
    {
        // Prefer the summary, falling back to single-line remarks, then the placeholder
        var summary = desc.GetSummary(xmlDocs, linkContext);
        if (!string.IsNullOrEmpty(summary))
        {
            return summary;
        }

        var remarks = desc.GetRemarks(xmlDocs, linkContext);
        if (!string.IsNullOrEmpty(remarks))
        {
            return CollapseToSingleLine(remarks);
        }

        return DotNetEmitter.NoDescriptionPlaceholder;
    }

    /// <summary>
    ///     Collapses every run of whitespace (including line breaks) in <paramref name="text"/>
    ///     to a single space so multi-paragraph text fits in a single Markdown table cell.
    /// </summary>
    /// <param name="text">The text to collapse to a single line.</param>
    /// <returns>The text with all whitespace runs replaced by single spaces.</returns>
    private static string CollapseToSingleLine(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    ///     Emits a sequence of structured example parts, rendering code parts as fenced code
    ///     blocks tagged with each part's language (default C#) and prose parts as paragraphs.
    /// </summary>
    /// <param name="writer">The Markdown writer to emit into.</param>
    /// <param name="parts">The example parts to render, each flagged as code or prose.</param>
    private static void WriteExampleParts(IMarkdownWriter writer, IEnumerable<(bool IsCode, string Content, string Language)> parts)
    {
        foreach (var (isCode, content, language) in parts)
        {
            if (isCode)
            {
                writer.WriteCodeBlock(language, content);
            }
            else
            {
                writer.WriteParagraph(content);
            }
        }
    }

    // =========================================================================
    // Namespace page writer
    // =========================================================================

    /// <summary>
    ///     Writes the Markdown summary page for a single namespace, listing its immediate
    ///     child namespaces and the types declared directly in it.
    /// </summary>
    /// <param name="factory">Factory for creating output writers.</param>
    /// <param name="namespaceName">The full namespace name to document.</param>
    /// <param name="ctx">Bundled namespace documentation context shared across all namespace page writes.</param>
    private void WriteNamespacePage(
        IMarkdownWriterFactory factory,
        string namespaceName,
        NamespaceDocContext ctx)
    {
        var folderPath = GetNamespaceFolderPath(namespaceName, ctx.RootNamespaces);
        SplitPath(folderPath, out var subFolder, out var shortName);

        using var nsWriter = factory.CreateMarkdown(subFolder, shortName);
        nsWriter.WriteHeading(1, EscapeMarkdownHeading(GetNamespaceDisplayName(namespaceName)));
        WriteNamespaceBreadcrumb(nsWriter, namespaceName, subFolder, ctx.AllNamespaces, ctx.RootNamespaces);

        // Namespace prose and the child-namespace table both live in subFolder, so a single
        // link context scoped there is correct for both.
        var namespacePageLinkContext = BuildCrefLinkContext(subFolder);

        // Emit the namespace documentation: the namespace's Markdown file, with its headings below
        // the page heading (see MarkdownFragment), or the text of its NamespaceDoc class — summary,
        // then remarks, then structured example parts, mirroring the type-level rendering used
        // elsewhere. A namespace never has both (DotNetGenerator rejects that)
        var fileHeadings = 0;
        if (ctx.NamespaceFiles.TryGetValue(namespaceName, out var namespaceFile))
        {
            fileHeadings = namespaceFile.Write(nsWriter, 2);
        }
        else if (ctx.NamespaceDescriptions.TryGetValue(namespaceName, out var nsDescription))
        {
            var summary = nsDescription.GetSummary(ctx.XmlDocs, namespacePageLinkContext);
            if (!string.IsNullOrEmpty(summary))
            {
                nsWriter.WriteParagraph(summary);
            }

            var remarks = nsDescription.GetRemarks(ctx.XmlDocs, namespacePageLinkContext);
            if (!string.IsNullOrEmpty(remarks))
            {
                nsWriter.WriteParagraph(remarks);
            }

            WriteExampleParts(nsWriter, nsDescription.GetExampleParts(ctx.XmlDocs, namespacePageLinkContext));
            WriteOptionalParagraph(nsWriter, FormatSeeAlso(nsDescription.GetSeeAlso(ctx.XmlDocs, namespacePageLinkContext)));
        }

        // List immediate child namespaces (gradual disclosure — one level at a time), in ordinal order
        var children = GetImmediateChildNamespaces(namespaceName, ctx.AllNamespaces)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        if (children.Count > 0)
        {
            var childNsHeaders = new[] { "Namespace", DotNetEmitter.DescriptionColumnHeader };
            var childNsRows = children.Select(child =>
            {
                var childFolderPath = GetNamespaceFolderPath(child, ctx.RootNamespaces);
                SplitPath(childFolderPath, out _, out var childShortName);
                var link = $"{shortName}/{childShortName}.md";
                var childDesc = NamespaceRowDescription(child, ctx.NamespaceDescriptions, ctx.NamespaceFiles, ctx.XmlDocs, namespacePageLinkContext);
                return new[] { $"[{EscapeMarkdownHeading(child)}]({link})", childDesc };
            });

            // After a namespace text with headings, each table gets a heading of its own, so it is
            // not read as part of the text's last section
            if (fileHeadings > 0)
            {
                nsWriter.WriteHeading(2, "Namespaces");
            }

            nsWriter.WriteTable(childNsHeaders, childNsRows);
        }

        // List types declared directly in this namespace
        if (!ctx.ByNamespace.TryGetValue(namespaceName, out var nsTypes) || nsTypes.Count == 0)
        {
            nsWriter.Complete();
            return;
        }

        var typeHeaders = new[] { "Type", DotNetEmitter.DescriptionColumnHeader };
        var typeRows = nsTypes.Select(t =>
        {
            var typeMemberId = BuildTypeId(t);
            var summary = ctx.XmlDocs.GetEffectiveSummary(typeMemberId, namespacePageLinkContext) ?? DotNetEmitter.NoDescriptionPlaceholder;
            var typeDisplayName = EscapeMarkdownHeading(BuildTypeDisplayName(t));
            var link = $"{shortName}/{GetTypeFileName(t)}.md";
            return new[] { $"[{typeDisplayName}]({link})", summary };
        });
        if (fileHeadings > 0)
        {
            nsWriter.WriteHeading(2, "Types");
        }

        nsWriter.WriteTable(typeHeaders, typeRows);

        foreach (var type in nsTypes)
        {
            var typeCtx = new TypePageWriteContext(factory, namespaceName, folderPath, type, ctx.XmlDocs, ctx.Resolver, BuildCrefLinkContext(folderPath), _model.Options.Visibility);
            WriteTypePage(typeCtx);
        }

        nsWriter.Complete();
    }

    // =========================================================================
    // Breadcrumb
    // =========================================================================

    /// <summary>
    ///     Writes the navigation paragraph of a namespace page:
    ///     <c>[API Reference](relative api.md) › [Parent](relative) › ThisNamespace</c>.
    /// </summary>
    /// <remarks>
    ///     Only ancestors that have their own page (are present in <paramref name="allNamespaces"/>)
    ///     are linked, outermost first; the current namespace is shown as plain text because it is
    ///     the page itself. Links are relative to <paramref name="currentFolder"/>.
    /// </remarks>
    /// <param name="writer">The writer positioned directly after the page heading.</param>
    /// <param name="namespaceName">The namespace being documented.</param>
    /// <param name="currentFolder">The folder of the namespace page being written.</param>
    /// <param name="allNamespaces">All namespaces of the assembly.</param>
    /// <param name="rootNamespaces">The root namespaces of the assembly.</param>
    private static void WriteNamespaceBreadcrumb(
        IMarkdownWriter writer,
        string namespaceName,
        string currentFolder,
        IReadOnlyList<string> allNamespaces,
        IReadOnlyList<string> rootNamespaces)
    {
        string Relative(string key) =>
            LinkPath.Relative(currentFolder, key + ".md");

        var crumbs = new List<string> { $"[API Reference]({Relative("api")})" };
        crumbs.AddRange(allNamespaces
            .Where(n => n.Length > 0 && namespaceName.StartsWith(n + ".", StringComparison.Ordinal))
            .OrderBy(n => n.Length)
            .Select(n => $"[{EscapeMarkdownHeading(n)}]({Relative(GetNamespaceFolderPath(n, rootNamespaces))})"));
        crumbs.Add(EscapeMarkdownHeading(GetNamespaceDisplayName(namespaceName)));
        writer.WriteParagraph(string.Join(BreadcrumbSeparator, crumbs));
    }

    /// <summary>
    ///     Writes a single navigation paragraph of the form
    ///     <c>[API Reference](rel) › [Namespace](rel) › [Outer](rel) › [Type](rel)</c>
    ///     immediately after a page's H1 heading. The API Reference crumb is always present, including
    ///     for global-namespace types.
    /// </summary>
    /// <remarks>
    ///     Links are relative to <paramref name="currentFolder"/> and computed from the same page
    ///     keys the emitter uses to create pages (namespace page <c>{nsFolder}.md</c>, type page
    ///     <c>{nsFolder}/{Outer}/{Type}.md</c>), so every crumb resolves to an emitted page. The
    ///     type itself is included only when <paramref name="includeType"/> is true (member pages);
    ///     type pages already show the type as their H1.
    /// </remarks>
    /// <param name="writer">The writer positioned directly after the page heading.</param>
    /// <param name="typeFolderPath">The folder that contains the type's own page.</param>
    /// <param name="type">The type that owns (or is) the page.</param>
    /// <param name="currentFolder">The folder of the page being written.</param>
    /// <param name="includeType">Whether the final crumb is the type itself.</param>
    private static void WriteBreadcrumb(IMarkdownWriter writer, string typeFolderPath, TypeDefinition type, string currentFolder, bool includeType)
    {
        var chain = new List<TypeDefinition>();
        for (var current = type; current != null; current = current.DeclaringType)
        {
            chain.Insert(0, current);
        }

        // Drop the nested-type folder segments to recover the namespace folder
        var segments = typeFolderPath.Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
        var nsFolder = string.Join('/', segments.Take(Math.Max(0, segments.Count - (chain.Count - 1))));

        string Relative(string key) =>
            LinkPath.Relative(currentFolder, key + ".md");

        var crumbs = new List<string> { $"[API Reference]({Relative("api")})" };
        if (nsFolder.Length > 0)
        {
            crumbs.Add($"[{EscapeMarkdownHeading(GetNamespaceDisplayName(chain[0].Namespace))}]({Relative(nsFolder)})");
        }

        var key = nsFolder;
        var linked = includeType ? chain.Count : chain.Count - 1;
        for (var i = 0; i < linked; i++)
        {
            key = key.Length > 0 ? $"{key}/{GetTypeFileName(chain[i])}" : GetTypeFileName(chain[i]);
            crumbs.Add($"[{EscapeMarkdownHeading(BuildTypeDisplayName(chain[i]))}]({Relative(key)})");
        }

        writer.WriteParagraph(string.Join(BreadcrumbSeparator, crumbs));
    }

    // =========================================================================
    // Type page writer
    // =========================================================================

    /// <summary>
    ///     Writes the Markdown page for a single type, including a members table and
    ///     links to complex member pages.
    /// </summary>
    /// <param name="ctx">The type-page context encapsulating factory, namespace, type, and resolver.</param>
    private void WriteTypePage(TypePageWriteContext ctx)
    {
        using var typeWriter = ctx.Factory.CreateMarkdown(ctx.NamespaceFolderPath, GetTypeFileName(ctx.Type));
        typeWriter.WriteHeading(1, EscapeMarkdownHeading(BuildTypeDisplayName(ctx.Type)));
        WriteBreadcrumb(typeWriter, ctx.NamespaceFolderPath, ctx.Type, ctx.NamespaceFolderPath, includeType: false);

        WriteTypeHeaderSections(typeWriter, ctx);

        // Delegates carry their signature in the declaration and document its parameters, return
        // value, and exceptions on the type page itself —
        // the compiler-injected Invoke/BeginInvoke/EndInvoke methods and the synthetic
        // (object, IntPtr) constructor are implementation noise that should never appear
        // in public API docs, analogous to how enum backing fields are suppressed. A C#
        // delegate declaration cannot itself contain nested types, but nothing prevents an
        // assembly from a non-C# compiler from attaching nested types to a delegate-derived
        // type at the IL level, and DotNetGenerator.CollectTypeCrefLinkIndex indexes any
        // visible nested type unconditionally, so the Nested Types section below must still
        // run even here to avoid a dangling cref link.
        if (IsDelegate(ctx.Type))
        {
            WriteDelegateSections(typeWriter, ctx);
        }
        else
        {
            var (members, operatorMethods) = CollectTypePageMembers(ctx.Type);
            if (members.Count > 0 || operatorMethods.Count > 0)
            {
                var buckets = new MemberRowBuckets();
                ProcessTypeMembers(ctx, members, buckets);

                // Emit grouped sub-tables in the canonical order: Constructors, Properties, Methods, Fields, Events.
                // Each section is only emitted when at least one member of that kind is present.
                WriteMemberRowSections(typeWriter, buckets);

                // Emit Operators section when the type has operator overloads — all operators share
                // a single page to prevent file-name collisions between op_Addition, op_Subtraction, etc.
                // The operators of C# 14 extension blocks share the page but are listed under their block
                if (operatorMethods.Count > 0)
                {
                    WriteTypeOperatorsSection(typeWriter, ctx, operatorMethods);
                }

                // Emit one section per C# 14 extension block, after the type's own members
                WriteExtensionMembersSection(typeWriter, ctx, buckets, operatorMethods);

                // Emit the External Types section when any non-standard external types were referenced
                WriteExternalTypesSection(typeWriter, buckets.ExternalTypes);
            }

            // Inherited members are listed (never paged) after the type's own members
            WriteInheritedMembersSection(typeWriter, ctx);
        }

        // Emit Nested Types section when the type has visible nested types — each nested type
        // receives a dedicated page under the containing type's folder so the documentation
        // hierarchy mirrors the C# type hierarchy. This runs even when the containing type has
        // no own members/operators (including delegates), since a type can be a pure
        // namespace-like container for nested types; the cref-link index
        // (DotNetGenerator.CollectTypeCrefLinkIndex) recurses into nested types unconditionally
        // and must match this to avoid dangling cref links.
        WriteNestedTypesSection(typeWriter, ctx);
        typeWriter.Complete();
    }

    /// <summary>
    ///     Writes the C# signature, summary, remarks, structured example blocks, <c>**See also:**</c>
    ///     line, and Type Parameters table that make up the header of a type page.
    /// </summary>
    /// <param name="typeWriter">The Markdown writer for the type page.</param>
    /// <param name="ctx">The type-page context.</param>
    private static void WriteTypeHeaderSections(IMarkdownWriter typeWriter, TypePageWriteContext ctx)
    {
        // Emit the C# declaration signature so readers can see the type kind, modifiers, and direct inheritance
        var typeSignature = BuildTypeSignature(ctx.Type, ctx.NamespaceName, ctx.Visibility);
        typeWriter.WriteSignature(CSharpLanguageId, typeSignature);

        var typeMemberId = BuildTypeId(ctx.Type);

        // Fetch remarks first so the placeholder decision below can see whether remarks
        // content will be shown even when summary is absent (see WriteTypeHeaderSections remarks).
        var typeSummary = ctx.XmlDocs.GetEffectiveSummaryMarkdown(typeMemberId, ctx.LinkContext);
        var typeRemarks = ctx.XmlDocs.GetRemarks(typeMemberId, ctx.LinkContext);

        // Always emit a summary paragraph — use the placeholder only when BOTH summary and
        // remarks are absent; a remarks-only member already has visible description content
        // immediately below, so the placeholder would be redundant and misleading noise.
        if (!string.IsNullOrEmpty(typeSummary))
        {
            typeWriter.WriteParagraph(typeSummary);
        }
        else if (string.IsNullOrEmpty(typeRemarks))
        {
            typeWriter.WriteParagraph(DotNetEmitter.NoDescriptionPlaceholder);
        }

        if (!string.IsNullOrEmpty(typeRemarks))
        {
            typeWriter.WriteParagraph(typeRemarks);
        }

        // Emit structured example blocks for this type
        WriteExampleParts(typeWriter, ctx.XmlDocs.GetExampleBlocks(typeMemberId, ctx.LinkContext));

        // The <seealso> references close the type's description, before any section heading
        WriteOptionalParagraph(typeWriter, FormatSeeAlso(ctx.XmlDocs.GetSeeAlso(typeMemberId, ctx.LinkContext)));

        // Document each generic type parameter the type declares (name and <typeparam> text)
        var ownTypeParameters = GetOwnGenericParameters(ctx.Type);
        if (ownTypeParameters.Count > 0)
        {
            typeWriter.WriteHeading(2, "Type Parameters");
            typeWriter.WriteTable(
                TypeParameterTableHeaders,
                BuildTypeParameterRows(ownTypeParameters, ctx.XmlDocs.GetTypeParameters(typeMemberId, ctx.LinkContext)));
        }
    }

    /// <summary>
    ///     Writes the Parameters, Returns, and Exceptions sections of a delegate type page from the
    ///     <c>&lt;param&gt;</c>, <c>&lt;returns&gt;</c>, and <c>&lt;exception&gt;</c> elements of the
    ///     delegate's own documentation entry, followed by the External Types section for the
    ///     parameter types.
    /// </summary>
    /// <remarks>
    ///     A delegate has no member sections, so its invocation is documented on the type page under
    ///     H2 headings, after Type Parameters. The Parameters table is the one a method page writes
    ///     (see <see cref="WriteParameterTable"/>), with linked types and <c>ref</c>/<c>out</c>/<c>in</c>/
    ///     <c>params</c> keywords. Each section is written only when it has content.
    /// </remarks>
    /// <param name="typeWriter">The Markdown writer for the delegate's type page.</param>
    /// <param name="ctx">The type-page context of the delegate.</param>
    private static void WriteDelegateSections(IMarkdownWriter typeWriter, TypePageWriteContext ctx)
    {
        var typeMemberId = BuildTypeId(ctx.Type);
        var externalTypes = new SortedSet<ExternalTypeInfo>();
        if (GetDocumentedParameters(ctx.Type).Parameters.Count > 0)
        {
            typeWriter.WriteHeading(2, "Parameters");
            WriteParameterTable(
                typeWriter,
                ctx.Type,
                typeMemberId,
                new MethodDocContext(ctx.NamespaceName, ctx.XmlDocs, ctx.Resolver, ctx.NamespaceFolderPath, externalTypes, ctx.LinkContext, ctx.Visibility));
        }

        var returns = ctx.XmlDocs.GetReturns(typeMemberId, ctx.LinkContext);
        if (!string.IsNullOrEmpty(returns))
        {
            typeWriter.WriteHeading(2, "Returns");
            typeWriter.WriteParagraph(returns);
        }

        var exceptions = ctx.XmlDocs.GetExceptionDetails(typeMemberId);
        if (exceptions.Count > 0)
        {
            typeWriter.WriteHeading(2, "Exceptions");
            WriteExceptionTable(typeWriter, exceptions);
        }

        WriteExternalTypesSection(typeWriter, externalTypes);
    }

    /// <summary>
    ///     Collects the visible members of <paramref name="type"/> ordered with constructors
    ///     first then by ordinal name, separating operator overload methods (which share a
    ///     single <c>operators.md</c> page) from the remaining members.
    /// </summary>
    /// <remarks>
    ///     The visible members of the type's C# 14 extension blocks are collected with the type's own members,
    ///     so one set of page-allocation decisions (single, overload, and collision pages, and the operators
    ///     page) covers the whole folder; their table rows are then routed to the block sections.
    /// </remarks>
    /// <param name="type">The type whose members to collect.</param>
    /// <returns>The non-operator members and the operator methods, each deterministically ordered.</returns>
    private (List<IMemberDefinition> Members, List<MethodDefinition> OperatorMethods) CollectTypePageMembers(TypeDefinition type)
    {
        // Collect visible members: constructors first, then by shown name, compared by ordinal value so
        // the order never depends on the machine's culture
        var allMembers = OrderMembers(_emitter.GetVisibleMembers(type)
                .Concat(GetExtensionCandidateMembers(type).Where(_emitter.ShouldIncludeMember)))
            .ToList();

        // Separate operator overloads: all operators share a single operators.md page
        // and are not processed through the per-member collision/overload logic below
        var operatorMethods = OrderOperators(allMembers.OfType<MethodDefinition>().Where(IsOperator));

        var members = allMembers
            .Where(m => !(m is MethodDefinition md && IsOperator(md)))
            .ToList();

        return (members, operatorMethods);
    }

    /// <summary>
    ///     Orders the operators of a type the way the operators page lists them: by metadata name,
    ///     then parameter count, then parameter types, then return type (conversions from one source
    ///     type differ only in it).
    /// </summary>
    /// <remarks>
    ///     Shared by <see cref="CollectTypePageMembers"/> (the page writer) and
    ///     <see cref="BuildMemberPageIndex"/> (the cref-link index), so the numbering of repeated
    ///     operator anchors (see <see cref="BuildOperatorAnchors"/>) is the same in both.
    /// </remarks>
    /// <param name="operators">The operator methods of one type.</param>
    /// <returns>The operators in page order.</returns>
    private static List<MethodDefinition> OrderOperators(IEnumerable<MethodDefinition> operators) =>
        operators
            .OrderBy(m => m.Name, StringComparer.Ordinal)
            .ThenBy(m => m.Parameters.Count)
            .ThenBy(m => string.Join(",", m.Parameters.Select(p => p.ParameterType.FullName)), StringComparer.Ordinal)
            .ThenBy(m => m.ReturnType.FullName, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    ///     Assigns every operator on a type's operators page its own anchor: the heading slug of
    ///     <see cref="DotNetEmitter.BuildOperatorAnchorText"/>, which names the operator
    ///     (<c>operator-plus-vector-vector</c>, <c>operator-multiply-vector-vector</c>), unique among
    ///     every id of the page.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A heading's own slug drops the operator symbol, so operators that differ only in their
    ///         symbol would share it; the token keeps them apart. The page writes each anchor as an
    ///         <c>&lt;a id&gt;</c> right before the operator's heading, and the cref-link index uses the
    ///         same map, so links and anchors always agree.
    ///     </para>
    ///     <para>
    ///         The renderer numbers only the headings of the page, never an explicit anchor, so the
    ///         page's ids are allocated in one <see cref="PageAnchorAllocator"/> in two passes: first every
    ///         heading the page writes, in page order (the H1, each operator's H2, and the External
    ///         Types heading, whose id is reserved whether or not the section is written), which gives
    ///         each heading exactly the id the renderer gives it; then the explicit anchors, in page
    ///         order. An explicit anchor keeps its base id when it is free and is otherwise numbered
    ///         <c>-1</c>, <c>-2</c>, … past every heading id and every earlier anchor, so it can neither
    ///         repeat the id of another heading (the anchor of <c>operator -(V)</c>, base
    ///         <c>operator-negate-v</c>, against the heading <c>operator +(Negate, V)</c>) nor of another
    ///         operator whose anchor text coincides (parameter types that differ only in punctuation,
    ///         such as <c>int</c> and <c>int[]</c>). An explicit anchor never equals its own heading's
    ///         slug, because the operator token and, for a conversion, the space before the type always
    ///         differ.
    ///     </para>
    /// </remarks>
    /// <param name="orderedOperators">The type's operators in page order (see <see cref="OrderOperators"/>).</param>
    /// <returns>The anchor of each operator, without the leading <c>#</c>.</returns>
    internal static IReadOnlyDictionary<MethodDefinition, string> BuildOperatorAnchors(IReadOnlyList<MethodDefinition> orderedOperators)
    {
        // First pass: every heading of the page, in page order, takes the id the renderer gives it
        var table = new PageAnchorAllocator();
        var headings = orderedOperators
            .Select(op => EscapeMarkdownHeading(BuildMethodDisplayName(op)))
            .Prepend(OperatorsPageHeading)
            .Append(ExternalTypesHeading);
        foreach (var heading in headings)
        {
            table.AddHeading(heading);
        }

        // Second pass: each explicit anchor, in page order, is numbered past every id already taken
        var anchors = new Dictionary<MethodDefinition, string>();
        foreach (var op in orderedOperators)
        {
            anchors[op] = table.AddAnchor(EscapeMarkdownHeading(BuildOperatorAnchorText(op)));
        }

        return anchors;
    }

    /// <summary>
    ///     Computes the anchor of every overload section on a shared overload page: the id GitHub gives
    ///     the overload's H2 heading, numbered in page order after the page's H1.
    /// </summary>
    /// <remarks>
    ///     An overload heading's slug drops all punctuation, so overloads whose parameter types differ
    ///     only in punctuation (<c>Process(int)</c> and <c>Process(int[])</c>, <c>T</c> and
    ///     <c>T[]</c>, <c>int</c> and <c>int?</c>) share one slug, and a parameterless overload
    ///     (<c>Process()</c>) shares the slug of the page's H1 (<c>Process</c>). GitHub keeps the first
    ///     occurrence and appends <c>-1</c>, <c>-2</c>, … to each repeat (<c>process-1</c>), so the same
    ///     numbering here, by the page's <see cref="PageAnchorAllocator"/>, makes every link land on its
    ///     own overload. An anchor that collides with no earlier heading is the plain heading slug,
    ///     unchanged. The page writes no explicit anchor: <see cref="WriteMethodOverloadPage"/> writes the
    ///     H1 and then one H2 per overload in exactly this order, with exactly these texts, and no other
    ///     heading before the trailing External Types section, so these are the ids the renderer
    ///     assigns. The cref-link index (<see cref="BuildMemberPageIndex"/>) uses this map. Every slug is
    ///     <see cref="PageAnchorAllocator.Slug"/>, GitHub's own rule for every character, so a name with
    ///     a combining mark, a letter number such as <c>Ⅻ</c>, connector punctuation such as <c>‿</c>, or
    ///     <c>İ</c> gets the id the renderer gives it.
    /// </remarks>
    /// <param name="orderedOverloads">The overload group in page order (see <see cref="GetOrderedOverloads"/>); at least one element.</param>
    /// <returns>The anchor of each overload, without the leading <c>#</c>.</returns>
    internal static IReadOnlyDictionary<MethodDefinition, string> BuildOverloadAnchors(IReadOnlyList<MethodDefinition> orderedOverloads)
    {
        // The H1 (the group name) comes first and keeps its plain slug, so it is counted first
        var table = new PageAnchorAllocator();
        table.AddHeading(EscapeMarkdownHeading(GetMethodGroupName(orderedOverloads[0])));

        // Each overload's H2 follows in page order
        var anchors = new Dictionary<MethodDefinition, string>();
        foreach (var overload in orderedOverloads)
        {
            anchors[overload] = table.AddHeading(EscapeMarkdownHeading(BuildMethodDisplayName(overload)));
        }

        return anchors;
    }

    /// <summary>
    ///     Computes the anchor of every member section on a combined member page (see
    ///     <see cref="WriteCombinedMemberPage"/>): the id GitHub gives the member's H2 heading, numbered in
    ///     page order after the page's H1.
    /// </summary>
    /// <remarks>
    ///     Follows <see cref="BuildOverloadAnchors"/>: a heading's slug drops all punctuation, so sections
    ///     whose headings differ only in punctuation (<c>Item[int] (Property)</c> and
    ///     <c>Item[int[]] (Property)</c>) share one slug, which the page's <see cref="PageAnchorAllocator"/>
    ///     numbers as GitHub does (<c>itemint-property</c>, <c>itemint-property-1</c>). The page writes no
    ///     explicit anchor: it writes the H1 and then one H2 per member in exactly this order, with exactly
    ///     these texts, and no other heading before the trailing External Types section, so these are the
    ///     ids the renderer assigns. The type page rows (<see cref="ProcessCollisionMember"/>) and the
    ///     cref-link index (<see cref="BuildMemberPageIndex"/>) both use this map, so every section of a
    ///     shared page, every indexer overload included, has its own anchor that rows and links agree on.
    /// </remarks>
    /// <param name="lowerKey">The page's file name key, which is also its H1 heading.</param>
    /// <param name="group">The members of the page in page order; at least one element.</param>
    /// <returns>The anchor of each member, without the leading <c>#</c>.</returns>
    internal static IReadOnlyDictionary<IMemberDefinition, string> BuildCombinedPageAnchors(string lowerKey, IReadOnlyList<IMemberDefinition> group)
    {
        // The H1 (the page key) comes first and keeps its plain slug, so it is counted first
        var table = new PageAnchorAllocator();
        table.AddHeading(EscapeMarkdownHeading(lowerKey));

        // Each member's H2 follows in page order
        return group.ToDictionary(member => member, member => table.AddHeading(GetCombinedSectionHeading(member)));
    }

    /// <summary>
    ///     Returns the Markdown text of a member's H2 heading on a combined member page: its display name and
    ///     its kind (<c>extension(string?).Size (Property)</c>, <c>Item[string, int] (Property)</c>), escaped for a heading.
    /// </summary>
    /// <remarks>
    ///     Shared by <see cref="WriteCombinedMemberPage"/> (the page) and <see cref="BuildCombinedPageAnchors"/>
    ///     (its anchors), so the anchors can never be computed from a heading text the page does not write.
    /// </remarks>
    /// <param name="member">The member of the combined page.</param>
    /// <returns>The escaped heading text.</returns>
    private static string GetCombinedSectionHeading(IMemberDefinition member) =>
        EscapeMarkdownHeading($"{GetMemberDisplayName(member)} ({GetMemberKindLabel(member)})");

    /// <summary>
    ///     Groups <paramref name="members"/> by case-insensitive sanitized file name and
    ///     processes each member exactly once, writing individual, overload, or combined
    ///     pages as appropriate and accumulating table rows into <paramref name="buckets"/>.
    /// </summary>
    /// <param name="ctx">The type-page context.</param>
    /// <param name="members">Non-operator visible members of the type, already ordered.</param>
    /// <param name="buckets">Row accumulators and external-type tracker for the type page.</param>
    private static void ProcessTypeMembers(TypePageWriteContext ctx, List<IMemberDefinition> members, MemberRowBuckets buckets)
    {
        // Shared with BuildMemberPageIndex (the cref-link index) so both always agree on which
        // members share a page — see GroupMembersByFileName's remarks.
        var caseInsensitiveGroups = GroupMembersByFileName(members, ctx.Type);

        // Track which lowercase keys have had their member page written so collision groups
        // are documented exactly once while their table rows are still emitted individually
        var writtenLowerKeys = new HashSet<string>(StringComparer.Ordinal);

        // Emit one page per unique lowercase key and one table row per visible member.
        // Members whose sanitized file names collide case-insensitively share a combined page
        // named after the lowercase key; all their table rows link to that shared page.
        foreach (var member in members)
        {
            var lowerKey = GetSanitizedMemberFileName(member, ctx.Type);
            var group = caseInsensitiveGroups[lowerKey];

            if (group.Count == 1)
            {
                ProcessSingleMember(ctx, member, buckets);
            }
            else if (IsPureMethodOverloadGroup(group, ctx.Type))
            {
                if (!writtenLowerKeys.Add(lowerKey))
                {
                    continue;
                }

                ProcessOverloadGroup(ctx, group, buckets);
            }
            else
            {
                ProcessCollisionMember(ctx, member, group, lowerKey, writtenLowerKeys, buckets);
            }
        }
    }

    /// <summary>
    ///     Emits grouped sub-tables for a type page in the canonical order: Constructors,
    ///     Properties, Methods, Fields, Events. Each section is only emitted when at least
    ///     one member of that kind is present.
    /// </summary>
    /// <param name="typeWriter">The Markdown writer for the type page.</param>
    /// <param name="buckets">The accumulated per-kind member table rows.</param>
    private static void WriteMemberRowSections(IMarkdownWriter typeWriter, MemberRowBuckets buckets)
    {
        if (buckets.ConstructorRows.Count > 0)
        {
            typeWriter.WriteHeading(2, "Constructors");

            // Constructors omit the Type/Returns column — they have no meaningful return type
            typeWriter.WriteTable(new[] { MemberColumnHeader, DotNetEmitter.DescriptionColumnHeader }, buckets.ConstructorRows);
        }

        if (buckets.PropertyRows.Count > 0)
        {
            typeWriter.WriteHeading(2, "Properties");
            typeWriter.WriteTable(new[] { MemberColumnHeader, "Type", DotNetEmitter.DescriptionColumnHeader }, buckets.PropertyRows);
        }

        if (buckets.MethodRows.Count > 0)
        {
            typeWriter.WriteHeading(2, "Methods");

            // Use "Returns" instead of "Type" for the method type column — more accurate for return values
            typeWriter.WriteTable(new[] { MemberColumnHeader, "Returns", DotNetEmitter.DescriptionColumnHeader }, buckets.MethodRows);
        }

        if (buckets.FieldRows.Count > 0)
        {
            typeWriter.WriteHeading(2, "Fields");
            typeWriter.WriteTable(new[] { MemberColumnHeader, "Type", DotNetEmitter.DescriptionColumnHeader }, buckets.FieldRows);
        }

        if (buckets.EventRows.Count > 0)
        {
            typeWriter.WriteHeading(2, "Events");
            typeWriter.WriteTable(new[] { MemberColumnHeader, "Type", DotNetEmitter.DescriptionColumnHeader }, buckets.EventRows);
        }
    }

    /// <summary>
    ///     Writes the shared operators page for <paramref name="operatorMethods"/> and the
    ///     Operators summary section linking to it from the type page.
    /// </summary>
    /// <remarks>
    ///     The operators of C# 14 extension blocks are documented on the same page but listed under their
    ///     block (see <see cref="WriteExtensionMembersSection"/>), so the Operators section is written only
    ///     when the type declares operators of its own; a static class, which cannot, keeps its page as before.
    /// </remarks>
    /// <param name="typeWriter">The Markdown writer for the type page.</param>
    /// <param name="ctx">The type-page context.</param>
    /// <param name="operatorMethods">The type's operator overload methods; must be non-empty.</param>
    private static void WriteTypeOperatorsSection(IMarkdownWriter typeWriter, TypePageWriteContext ctx, List<MethodDefinition> operatorMethods)
    {
        WriteTypeOperatorsPage(ctx, operatorMethods);
        if (operatorMethods.All(op => TryGetExtensionBlock(op, out _)))
        {
            return;
        }

        typeWriter.WriteHeading(2, "Operators");
        typeWriter.WriteTable(
            new[] { MemberColumnHeader, DotNetEmitter.DescriptionColumnHeader },
            new[] { new[] { $"[Operators]({GetTypeFileName(ctx.Type)}/operators.md)", "Operator overloads" } });
    }

    /// <summary>
    ///     Writes the "Extension Members" section of a static class: one sub-section per visible C# 14
    ///     extension block with its declaration, documentation, type parameters, receiver, and member table.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Each block is headed by its declaration without constraints
    ///         (<c>### extension(ExtensionReceiver receiver)</c>), followed by its full C# declaration, the
    ///         block's summary, remarks, examples, and <c>**See also:**</c> line (written under the compiler's documentation ID of the
    ///         block; no placeholder is written when they are missing, because C# does not require block
    ///         documentation), a Type Parameters table for a generic block, and a Receiver table for a named
    ///         receiver. The member table lists the rows <see cref="ProcessTypeMembers"/> routed to the block
    ///         (their pages were allocated together with the type's own members), then the block's operators,
    ///         which link to their anchors on the type's operators page (see <see cref="BuildOperatorAnchors"/>).
    ///     </para>
    ///     <para>
    ///         Nothing is written for a type without visible extension blocks, so every other page is
    ///         unchanged. External types referenced by the receiver and type cells are added to the page's
    ///         accumulator.
    ///     </para>
    /// </remarks>
    /// <param name="typeWriter">The Markdown writer for the type page.</param>
    /// <param name="ctx">The type-page context.</param>
    /// <param name="buckets">The row accumulators; the extension rows were filled by <see cref="ProcessTypeMembers"/>.</param>
    /// <param name="operatorMethods">All visible operators of the type, in operators-page order.</param>
    private void WriteExtensionMembersSection(
        IMarkdownWriter typeWriter,
        TypePageWriteContext ctx,
        MemberRowBuckets buckets,
        List<MethodDefinition> operatorMethods)
    {
        var blocks = _emitter.GetVisibleExtensionBlocks(ctx.Type);
        if (blocks.Count == 0)
        {
            return;
        }

        typeWriter.WriteHeading(2, "Extension Members");
        var operatorAnchors = BuildOperatorAnchors(operatorMethods);
        foreach (var block in blocks)
        {
            // Declaration heading and signature, then the block's own documentation (optional in C#)
            typeWriter.WriteHeading(3, EscapeMarkdownHeading(BuildExtensionDeclaration(block, ctx.NamespaceName, includeConstraints: false)));
            typeWriter.WriteSignature(CSharpLanguageId, BuildExtensionDeclaration(block, ctx.NamespaceName, includeConstraints: true));
            var blockId = BuildTypeId(block.MarkerType);
            var summary = ctx.XmlDocs.GetEffectiveSummaryMarkdown(blockId, ctx.LinkContext);
            if (!string.IsNullOrEmpty(summary))
            {
                typeWriter.WriteParagraph(summary);
            }

            var remarks = ctx.XmlDocs.GetRemarks(blockId, ctx.LinkContext);
            if (!string.IsNullOrEmpty(remarks))
            {
                typeWriter.WriteParagraph(remarks);
            }

            WriteExampleParts(typeWriter, ctx.XmlDocs.GetExampleBlocks(blockId, ctx.LinkContext));
            WriteOptionalParagraph(typeWriter, FormatSeeAlso(ctx.XmlDocs.GetSeeAlso(blockId, ctx.LinkContext)));

            // The block's type parameters and receiver, documented by the block's <typeparam> and <param>
            if (block.MarkerType.HasGenericParameters)
            {
                typeWriter.WriteTable(
                    TypeParameterTableHeaders,
                    BuildTypeParameterRows(block.MarkerType.GenericParameters, ctx.XmlDocs.GetTypeParameters(blockId, ctx.LinkContext)));
            }

            if (block.HasNamedReceiver)
            {
                typeWriter.WriteTable(
                    ReceiverTableHeaders,
                    [BuildReceiverRow(block, ctx.XmlDocs, ctx.LinkContext, (type, nullability) =>
                        ctx.Resolver.Linkify(type, ctx.NamespaceFolderPath, ctx.NamespaceName, buckets.ExternalTypes, nullability))]);
            }

            // The member rows routed to this block, then its operators (documented on the operators page)
            var rows = buckets.ExtensionRows.TryGetValue(block.MarkerType, out var routed) ? routed.ToList() : [];
            foreach (var op in operatorMethods.Where(op => block.Members.Contains(op)))
            {
                var returnType = GetMemberTypeRefKeyword(op) + ctx.Resolver.Linkify(op.ReturnType, ctx.NamespaceFolderPath, ctx.NamespaceName, buckets.ExternalTypes, CreateMemberTypeNullability(op));
                var opSummary = GetMemberSummary(op, ctx.XmlDocs, ctx.LinkContext, multiLine: false) ?? DotNetEmitter.NoDescriptionPlaceholder;
                rows.Add([$"[{EscapeMarkdownHeading(GetMemberRowName(op))}]({GetTypeFileName(ctx.Type)}/{OperatorsPageName}.md#{operatorAnchors[op]})", returnType, opSummary]);
            }

            if (rows.Count > 0)
            {
                typeWriter.WriteTable(new[] { MemberColumnHeader, "Type", DotNetEmitter.DescriptionColumnHeader }, rows);
            }
        }
    }

    /// <summary>
    ///     Writes the "Inherited Members" section: one sub-table per base type (nearest first)
    ///     listing the public/protected members the type inherits but does not redeclare.
    /// </summary>
    /// <remarks>
    ///     Display-only — inherited members get no pages and never enter the cref link indices.
    ///     A base type whose assembly cannot be resolved yields a note instead of a table, so the
    ///     section never throws and tells the reader how to include the missing members.
    /// </remarks>
    /// <param name="typeWriter">The Markdown writer for the type page.</param>
    /// <param name="ctx">The type-page context.</param>
    private void WriteInheritedMembersSection(IMarkdownWriter typeWriter, TypePageWriteContext ctx)
    {
        var groups = _emitter.CollectInheritedMembers(ctx.Type);
        if (groups.Count == 0)
        {
            return;
        }

        typeWriter.WriteHeading(2, "Inherited Members");
        foreach (var group in groups)
        {
            var baseName = LinkifyInheritedDeclaringType(ctx, group);
            if (group.IsUnresolved)
            {
                typeWriter.WriteParagraph(
                    $"Members inherited from {baseName} are not listed because its assembly could not be resolved. " +
                    "Supply the assembly with `--reference-paths` to include them.");
                continue;
            }

            typeWriter.WriteHeading(3, $"Inherited from {baseName}");
            typeWriter.WriteTable(
                new[] { MemberColumnHeader, "Kind" },
                group.Members.Select(m => new[] { EscapeMarkdownHeading(m.Name), m.Kind }));
        }
    }

    /// <summary>
    ///     Renders a base type reference for an "Inherited from" heading: a link when the type has
    ///     a page (intra-assembly and emitted, or an externally mapped type), plain text otherwise.
    /// </summary>
    /// <remarks>
    ///     A base type without a page is written as a code span of its raw simplified name
    ///     (<c>`InternalBase&lt;int&gt;`</c>): a backslash is literal inside a code span, so the name is
    ///     not Markdown-escaped there. Either form keeps the nullable annotations of the type arguments
    ///     as the naming type declares them (<c>Base&lt;string?&gt;</c>), read through
    ///     <see cref="DotNetEmitter.CreateInheritedDeclaringTypeNullability"/>.
    /// </remarks>
    /// <param name="ctx">The type-page context.</param>
    /// <param name="group">The inherited-member group whose base type is named.</param>
    /// <returns>Markdown text naming the base type.</returns>
    private string LinkifyInheritedDeclaringType(TypePageWriteContext ctx, InheritedMemberGroup group)
    {
        var declaringType = group.DeclaringType;
        var nullability = CreateInheritedDeclaringTypeNullability(group);

        // A base class of the documented assembly without a page (internal, generated, obsolete, or
        // excluded) must not produce a dead link; a base class of another assembly is left to the
        // resolver, which links it only into the mapped documentation of its assembly
        if (declaringType.GetElementType() is TypeDefinition local &&
            local.Module == _model.Assembly.MainModule &&
            !_emitter.IsTypeDocumented(local))
        {
            return $"`{TypeNameSimplifier.Simplify(declaringType, ctx.NamespaceName, nullability)}`";
        }

        // Throw-away accumulator: base types must not appear in the page's External Types table
        return ctx.Resolver.Linkify(declaringType, ctx.NamespaceFolderPath, ctx.NamespaceName, new SortedSet<ExternalTypeInfo>(), nullability);
    }

    /// <summary>
    ///     Writes the Nested Types summary table and recursively writes a dedicated page for
    ///     each visible nested type of <paramref name="ctx"/>'s type, when any exist.
    /// </summary>
    /// <param name="typeWriter">The Markdown writer for the type page.</param>
    /// <param name="ctx">The type-page context.</param>
    private void WriteNestedTypesSection(IMarkdownWriter typeWriter, TypePageWriteContext ctx)
    {
        var visibleNestedTypes = _emitter.GetVisibleNestedTypes(ctx.Type).ToList();
        if (visibleNestedTypes.Count == 0)
        {
            return;
        }

        typeWriter.WriteHeading(2, "Nested Types");
        var nestedTypeHeaders = new[] { "Type", DotNetEmitter.DescriptionColumnHeader };
        var nestedTypeRows = visibleNestedTypes.Select(nested =>
        {
            var nestedTypeId = BuildTypeId(nested);
            var nestedSummary = ctx.XmlDocs.GetEffectiveSummary(nestedTypeId, ctx.LinkContext) ?? DotNetEmitter.NoDescriptionPlaceholder;
            var nestedDisplayName = EscapeMarkdownHeading(BuildTypeDisplayName(nested));
            var nestedLink = $"{GetTypeFileName(ctx.Type)}/{GetTypeFileName(nested)}.md";
            return new[] { $"[{nestedDisplayName}]({nestedLink})", nestedSummary };
        });
        typeWriter.WriteTable(nestedTypeHeaders, nestedTypeRows);

        // Recursively write a dedicated page for each visible nested type under the
        // containing type's folder, mirroring the C# type nesting hierarchy
        var nestedFolderPath = $"{ctx.NamespaceFolderPath}/{GetTypeFileName(ctx.Type)}";
        foreach (var nested in visibleNestedTypes)
        {
            WriteTypePage(new TypePageWriteContext(ctx.Factory, ctx.NamespaceName, nestedFolderPath, nested, ctx.XmlDocs, ctx.Resolver, BuildCrefLinkContext(nestedFolderPath), _model.Options.Visibility));
        }
    }

    // =========================================================================
    // Member page writers
    // =========================================================================

    /// <summary>
    ///     Writes the detailed Markdown page for a single complex member, including
    ///     signature, parameters, returns, exceptions, remarks, and examples.
    /// </summary>
    /// <remarks>
    ///     Method members delegate to <see cref="WriteMethodDocumentation"/>; all other
    ///     member kinds use a direct signature/summary/sections layout. External type
    ///     references found in parameter type cells are accumulated and emitted in a
    ///     trailing section via <see cref="WriteExternalTypesSection"/>.
    /// </remarks>
    /// <param name="ctx">The type-page context containing factory, namespace, type, and resolver.</param>
    /// <param name="member">The member whose page is being written.</param>
    /// <param name="memberId">Pre-computed XML doc member identifier for <paramref name="member"/>.</param>
    private static void WriteMemberPage(
        TypePageWriteContext ctx,
        IMemberDefinition member,
        string memberId)
    {
        var sanitizedName = GetSanitizedMemberFileName(member, ctx.Type);
        var memberCurrentFolder = $"{ctx.NamespaceFolderPath}/{GetTypeFileName(ctx.Type)}";
        var memberLinkContext = ctx.LinkContext with { CurrentFolder = memberCurrentFolder };
        using var memberWriter = ctx.Factory.CreateMarkdown(memberCurrentFolder, sanitizedName);

        var displayName = GetMemberDisplayName(member);
        memberWriter.WriteHeading(1, EscapeMarkdownHeading(displayName));
        WriteBreadcrumb(memberWriter, ctx.NamespaceFolderPath, ctx.Type, memberCurrentFolder, includeType: true);

        if (member is MethodDefinition method)
        {
            // Method pages use the resolver for parameter type cells
            var externalTypes = new SortedSet<ExternalTypeInfo>();
            WriteMethodDocumentation(memberWriter, method, memberId, new MethodDocContext(ctx.NamespaceName, ctx.XmlDocs, ctx.Resolver, memberCurrentFolder, externalTypes, memberLinkContext));
            WriteExternalTypesSection(memberWriter, externalTypes);
            memberWriter.Complete();
            return;
        }

        WriteNonMethodMemberContent(memberWriter, member, memberId, new MethodDocContext(ctx.NamespaceName, ctx.XmlDocs, ctx.Resolver, memberCurrentFolder, new SortedSet<ExternalTypeInfo>(), memberLinkContext, ctx.Visibility));
        memberWriter.Complete();
    }

    /// <summary>
    ///     Writes a single consolidated Markdown page for a pure method overload group — all methods
    ///     sharing the same base name and therefore the same sanitized file name.
    /// </summary>
    /// <remarks>
    ///     Each overload is distinguished by an H2 heading showing its full parameter signature via
    ///     <see cref="DotNetEmitter.BuildMethodDisplayName"/>. External type references are accumulated
    ///     across all overloads and emitted as a shared External Types section at the bottom of the page.
    ///     The H1 and the H2 headings are written in the order and with the texts
    ///     <see cref="BuildOverloadAnchors"/> numbers, so the ids a renderer gives the H2 headings are the
    ///     anchors cross-reference links use.
    /// </remarks>
    /// <param name="ctx">
    ///     The type-page context containing the factory, namespace, type, resolver, and cross-reference context;
    ///     the link context is re-scoped internally to this overload page's folder via a
    ///     <see langword="with"/> expression.
    /// </param>
    /// <param name="overloads">Ordered list of overload methods (at least one element).</param>
    private static void WriteMethodOverloadPage(
        TypePageWriteContext ctx,
        List<MethodDefinition> overloads)
    {
        var (factory, namespaceName, namespaceFolderPath, type, xmlDocs, resolver, linkContext, _) = ctx;
        var sanitizedName = BuildMethodFileName(overloads[0], type);
        var overloadCurrentFolder = $"{namespaceFolderPath}/{GetTypeFileName(type)}";
        var overloadLinkContext = linkContext with { CurrentFolder = overloadCurrentFolder };
        using var memberWriter = factory.CreateMarkdown(overloadCurrentFolder, sanitizedName);

        memberWriter.WriteHeading(1, EscapeMarkdownHeading(GetMethodGroupName(overloads[0])));
        WriteBreadcrumb(memberWriter, namespaceFolderPath, type, overloadCurrentFolder, includeType: true);

        // Accumulate external types across all overloads on this shared page
        var externalTypes = new SortedSet<ExternalTypeInfo>();
        foreach (var overload in overloads)
        {
            memberWriter.WriteHeading(2, EscapeMarkdownHeading(BuildMethodDisplayName(overload)));
            WriteMethodDocumentation(memberWriter, overload, BuildMemberId(overload), new MethodDocContext(namespaceName, xmlDocs, resolver, overloadCurrentFolder, externalTypes, overloadLinkContext));
        }

        WriteExternalTypesSection(memberWriter, externalTypes);
        memberWriter.Complete();
    }

    /// <summary>
    ///     Writes the combined operator overloads page for a type, placing all operator
    ///     methods onto a single <c>operators.md</c> page to prevent file-name collisions.
    /// </summary>
    /// <remarks>
    ///     Operator names such as <c>operator +</c>, <c>operator -</c>, and <c>operator *</c>
    ///     would produce unsafe or ambiguous file names when written individually. Grouping
    ///     them onto a single deterministic page resolves the collision and makes the operators
    ///     section a stable navigation target for both human readers and AI agents. The page writes the
    ///     H1, each operator's H2, and the trailing External Types heading in exactly the order and
    ///     with exactly the texts <see cref="BuildOperatorAnchors"/> counts, so the explicit anchor
    ///     before each heading never repeats the id the renderer gives any heading of the page.
    /// </remarks>
    /// <param name="ctx">
    ///     The type-page context containing the factory, namespace, declaring type, resolver, and
    ///     cross-reference context; the link context is re-scoped internally to the operators
    ///     page's folder via a <see langword="with"/> expression.
    /// </param>
    /// <param name="operators">
    ///     The ordered list of operator methods to document. All elements must satisfy
    ///     <see cref="DotNetEmitter.IsOperator"/>. Must contain at least one element.
    /// </param>
    private static void WriteTypeOperatorsPage(
        TypePageWriteContext ctx,
        IReadOnlyList<MethodDefinition> operators)
    {
        var (factory, namespaceName, namespaceFolderPath, type, xmlDocs, resolver, linkContext, _) = ctx;
        var operatorsCurrentFolder = $"{namespaceFolderPath}/{GetTypeFileName(type)}";
        var operatorsLinkContext = linkContext with { CurrentFolder = operatorsCurrentFolder };
        using var writer = factory.CreateMarkdown(operatorsCurrentFolder, "operators");
        writer.WriteHeading(1, OperatorsPageHeading);
        WriteBreadcrumb(writer, namespaceFolderPath, type, operatorsCurrentFolder, includeType: true);

        var externalTypes = new SortedSet<ExternalTypeInfo>();
        var anchors = BuildOperatorAnchors(operators);
        foreach (var op in operators)
        {
            // An explicit anchor naming the operator precedes its heading, whose own slug would
            // drop the operator symbol (see BuildOperatorAnchors)
            writer.WriteParagraph($"<a id=\"{anchors[op]}\"></a>");
            writer.WriteHeading(2, EscapeMarkdownHeading(BuildMethodDisplayName(op)));
            WriteMethodDocumentation(writer, op, BuildMemberId(op), new MethodDocContext(namespaceName, xmlDocs, resolver, operatorsCurrentFolder, externalTypes, operatorsLinkContext));
        }

        WriteExternalTypesSection(writer, externalTypes);
        writer.Complete();
    }

    /// <summary>
    ///     Writes a combined Markdown page for a group of members whose names collide on
    ///     case-insensitive file systems, placing all members on a single page named after
    ///     the shared lowercase key.
    /// </summary>
    /// <remarks>
    ///     This handles the members that share one registry-approved file name without forming a method
    ///     overload group: the overloads of an indexer, which share the metadata name <c>Item</c>, and
    ///     same-named members of different C# 14 extension blocks. All of them
    ///     are documented together under H2 sub-headings that show both the exact display name
    ///     and the member kind (e.g., <c>Item[int] (Property)</c>; see
    ///     <see cref="GetCombinedSectionHeading"/>). The H1 and the H2 headings are written in the order and
    ///     with the texts <see cref="BuildCombinedPageAnchors"/> numbers, so the ids a renderer gives the H2
    ///     headings are the anchors the type page rows and cross-reference links use.
    /// </remarks>
    /// <param name="ctx">The type-page context containing factory, namespace, type, and resolver.</param>
    /// <param name="lowerKey">
    ///     The shared lowercase file name key. Used as both the page file name and the H1
    ///     page heading so the combined page has a stable, predictable address.
    /// </param>
    /// <param name="members">
    ///     The ordered list of members whose sanitized file names collide on case-insensitive
    ///     file systems. Must contain at least two elements.
    /// </param>
    private static void WriteCombinedMemberPage(
        TypePageWriteContext ctx,
        string lowerKey,
        IReadOnlyList<IMemberDefinition> members)
    {
        var combinedCurrentFolder = $"{ctx.NamespaceFolderPath}/{GetTypeFileName(ctx.Type)}";
        var combinedLinkContext = ctx.LinkContext with { CurrentFolder = combinedCurrentFolder };
        using var writer = ctx.Factory.CreateMarkdown(combinedCurrentFolder, lowerKey);

        // The shared lowercase key serves as the page heading so every member in the group
        // can be found at the same predictable path regardless of filesystem case-sensitivity
        writer.WriteHeading(1, EscapeMarkdownHeading(lowerKey));
        WriteBreadcrumb(writer, ctx.NamespaceFolderPath, ctx.Type, combinedCurrentFolder, includeType: true);

        // Accumulate external types across all members on this shared page
        var externalTypes = new SortedSet<ExternalTypeInfo>();

        foreach (var member in members)
        {
            writer.WriteHeading(2, GetCombinedSectionHeading(member));

            var memberId = BuildMemberId(member);
            if (member is MethodDefinition method)
            {
                // Reuse the method documentation writer so formatting is consistent
                // with single-method pages and overload pages
                WriteMethodDocumentation(writer, method, memberId, new MethodDocContext(ctx.NamespaceName, ctx.XmlDocs, ctx.Resolver, combinedCurrentFolder, externalTypes, combinedLinkContext, ctx.Visibility));
            }
            else
            {
                WriteNonMethodMemberContent(writer, member, memberId, new MethodDocContext(ctx.NamespaceName, ctx.XmlDocs, ctx.Resolver, combinedCurrentFolder, externalTypes, combinedLinkContext, ctx.Visibility));
            }
        }

        WriteExternalTypesSection(writer, externalTypes);
        writer.Complete();
    }

    // =========================================================================
    // Member page index (cref cross-reference linking support)
    // =========================================================================

    /// <summary>
    ///     Computes, without writing any Markdown, the page key (relative path without the
    ///     <c>.md</c> extension) that each emitted member of <paramref name="type"/> will be
    ///     written to, reproducing the same overload-group/operator/case-collision/single-member
    ///     page-grouping decisions that <see cref="ProcessTypeMembers"/> makes when it actually
    ///     writes those pages.
    /// </summary>
    /// <remarks>
    ///     Used by <c>DotNetGenerator.Parse</c> to build the global member-to-page index consulted
    ///     by <see cref="TypeLinkResolver.LinkifyResolvedMember"/> when rendering a <c>&lt;see
    ///     cref&gt;</c>/<c>&lt;seealso cref&gt;</c> reference to a member. The grouping rules
    ///     reproduced here (ordering, case-insensitive collision detection, pure-overload-group
    ///     detection, operator segregation) are intentionally kept parallel to — rather than
    ///     sourced from a single shared implementation with — <see cref="ProcessTypeMembers"/>,
    ///     <see cref="ProcessOverloadGroup"/>, and <see cref="ProcessCollisionMember"/>: those
    ///     methods interleave table-row accumulation and immediate page writing in an order that
    ///     does not separate cleanly into a reusable "decide groups" step without a much larger,
    ///     higher-risk rewrite of an already-shipped, fixture-tested code path. Instead, this
    ///     function's correctness is independently verified by an end-to-end integration test
    ///     (see <c>DotNetEmitterGradualDisclosureTests</c>) asserting that every page key this
    ///     function returns matches an actually-written Markdown file for the test fixtures.
    ///     <para>
    ///         The members of the type's C# 14 extension blocks are indexed with the type's own members,
    ///         exactly as <see cref="CollectTypePageMembers"/> collects them, and the documentation ID of
    ///         each of their compiler-generated implementation methods is mapped to the same page (and
    ///         anchor), because a <c>cref</c> written in static-call syntax (<c>E.M(R, int)</c>) compiles to
    ///         that ID.
    ///     </para>
    /// </remarks>
    /// <param name="type">The type whose member pages to index.</param>
    /// <param name="namespaceFolderPath">
    ///     The file-system folder path for the namespace containing <paramref name="type"/> (or,
    ///     for a nested type, the containing type's own folder — i.e. the same value that would be
    ///     passed as <c>TypePageWriteContext.NamespaceFolderPath</c> when writing
    ///     <paramref name="type"/>'s own page).
    /// </param>
    /// <param name="isMemberEmitted">
    ///     Predicate deciding whether a given member will actually be emitted — typically bound to
    ///     <see cref="DotNetEmitter.ShouldIncludeMember"/> for the active visibility/obsolete
    ///     settings. Members for which this returns <see langword="false"/> are omitted entirely
    ///     from the result.
    /// </param>
    /// <returns>
    ///     A map from each emitted member's XML-doc identifier (see
    ///     <see cref="DotNetEmitter.BuildMemberId"/>) to its page key (a forward-slash-separated
    ///     relative path, without the <c>.md</c> extension). Empty when <paramref name="type"/> is
    ///     a delegate (delegates never emit member pages — see <see cref="WriteTypePage"/>) or has
    ///     no emitted members.
    /// </returns>
    internal static IReadOnlyDictionary<string, string> BuildMemberPageIndex(
        TypeDefinition type,
        string namespaceFolderPath,
        Func<IMemberDefinition, bool> isMemberEmitted)
    {
        var index = new Dictionary<string, string>(StringComparer.Ordinal);

        // Delegates never reach ProcessTypeMembers/CollectTypePageMembers at all — WriteTypePage
        // returns immediately after the header sections for a delegate type (see IsDelegate check).
        if (IsDelegate(type))
        {
            return index;
        }

        var typeFolder = $"{namespaceFolderPath}/{GetTypeFileName(type)}";

        // Mirror CollectTypePageMembers: constructors first, then by shown name (OrderMembers); operators
        // segregated onto their own shared "operators" page; C# 14 extension members allocated
        // together with the type's own members.
        var allMembers = OrderMembers(DotNetEmitter.GetCandidateMembers(type)
                .Concat(GetExtensionCandidateMembers(type))
                .Where(isMemberEmitted))
            .ToList();

        var operatorMethods = OrderOperators(allMembers.OfType<MethodDefinition>().Where(IsOperator));
        foreach (var (op, anchor) in BuildOperatorAnchors(operatorMethods))
        {
            index[BuildMemberId(op)] = $"{typeFolder}/{OperatorsPageName}#{anchor}";
        }

        var members = allMembers
            .Where(m => !(m is MethodDefinition md && IsOperator(md)))
            .ToList();

        // Shared with ProcessTypeMembers via GroupMembersByFileName, and with ProcessOverloadGroup
        // via DecideGroupPageFileName/GetOrderedOverloads, so the index can never desync from the
        // page names the writer actually produces.
        foreach (var (lowerKey, group) in GroupMembersByFileName(members, type))
        {
            var pageFileName = DecideGroupPageFileName(group, lowerKey, type);
            var pageKey = $"{typeFolder}/{pageFileName}";
            foreach (var (groupMember, anchor) in BuildGroupAnchors(group, lowerKey, type))
            {
                // A shared page holds one H2 section per member, so link to that section
                index[BuildMemberId(groupMember)] = anchor == null ? pageKey : $"{pageKey}#{anchor}";
            }
        }

        // A cref written in static-call syntax (E.M(R, int), E.get_P(R)) names the compiler-generated
        // implementation of an extension member, which has no page of its own: link it to the member's
        // page (or section) too
        if (DotNetExtensionBlocks.ForContainer(type) is { } extensionBlocks)
        {
            foreach (var member in allMembers.Where(m => TryGetExtensionBlock(m, out _)))
            {
                var target = index[BuildMemberId(member)];
                foreach (var implementation in extensionBlocks.GetImplementations(member))
                {
                    index.TryAdd(BuildMemberId(implementation), target);
                }
            }
        }

        return index;
    }

    // =========================================================================
    // Member processing helpers
    // =========================================================================

    /// <summary>
    ///     Groups <paramref name="members"/> by case-insensitive sanitized file name.
    /// </summary>
    /// <remarks>
    ///     Shared by <see cref="BuildMemberPageIndex"/> (the cref-link index) and
    ///     <see cref="ProcessTypeMembers"/> (the actual page writer) so both always agree on
    ///     which members share a page.
    /// </remarks>
    /// <param name="members">The members to group (non-operator members of a single type).</param>
    /// <param name="type">The declaring type, required by <see cref="GetSanitizedMemberFileName"/>.</param>
    /// <returns>A map from lowercase sanitized file name to the members sharing that name.</returns>
    private static Dictionary<string, List<IMemberDefinition>> GroupMembersByFileName(
        IReadOnlyList<IMemberDefinition> members,
        TypeDefinition type)
    {
        var groups = new Dictionary<string, List<IMemberDefinition>>(StringComparer.Ordinal);
        foreach (var member in members)
        {
            var lowerKey = GetSanitizedMemberFileName(member, type);
            if (!groups.TryGetValue(lowerKey, out var list))
            {
                list = [];
                groups[lowerKey] = list;
            }

            list.Add(member);
        }

        return groups;
    }

    /// <summary>
    ///     Deterministically orders a pure method overload group so the first entry is always
    ///     the chosen representative (used for the shared overload page's file name and
    ///     heading, and for the summary table row).
    /// </summary>
    /// <remarks>
    ///     Shared by <see cref="BuildMemberPageIndex"/>, <see cref="DecideGroupPageFileName"/>,
    ///     and <see cref="ProcessOverloadGroup"/> so the representative selection can never
    ///     diverge between the cref-link index and the actual overload page written to disk. A static
    ///     constructor comes after every instance constructor, so it is never the representative of the
    ///     constructors' page.
    /// </remarks>
    /// <param name="group">All members of a pure method overload group.</param>
    /// <returns>The group's methods, ordered with the representative first.</returns>
    private static List<MethodDefinition> GetOrderedOverloads(IReadOnlyList<IMemberDefinition> group) =>
        group
            .Cast<MethodDefinition>()
            .OrderBy(GetConstructorOrder)
            .ThenBy(m => m.GenericParameters.Count)
            .ThenBy(m => m.Parameters.Count)
            .ThenBy(m => string.Join(",", m.Parameters.Select(p => p.ParameterType.FullName)), StringComparer.Ordinal)
            .ToList();

    /// <summary>
    ///     Decides the single shared page file name (without extension) that every member of
    ///     <paramref name="group"/> links to.
    /// </summary>
    /// <remarks>
    ///     Shared by <see cref="BuildMemberPageIndex"/> (the cref-link index) and
    ///     <see cref="ProcessOverloadGroup"/>/<see cref="ProcessCollisionMember"/> (the actual
    ///     page writer), so a future change to this decision automatically applies to both and
    ///     cannot cause a cref link to point at a page different from the one actually written.
    /// </remarks>
    /// <param name="group">All members sharing <paramref name="lowerKey"/>.</param>
    /// <param name="lowerKey">The shared lowercase sanitized file name key for the group.</param>
    /// <param name="type">The declaring type, required by <see cref="GetSanitizedMemberFileName"/>.</param>
    /// <returns>The page file name (without extension) for the group.</returns>
    private static string DecideGroupPageFileName(List<IMemberDefinition> group, string lowerKey, TypeDefinition type)
    {
        if (group.Count == 1)
        {
            return GetSanitizedMemberFileName(group[0], type);
        }

        if (IsPureMethodOverloadGroup(group, type))
        {
            return GetSanitizedMemberFileName(GetOrderedOverloads(group)[0], type);
        }

        return lowerKey;
    }

    /// <summary>
    ///     Returns, for every member of a page group, the anchor of its section on the group's shared page, or
    ///     <see langword="null"/> when the member has a page of its own.
    /// </summary>
    /// <remarks>
    ///     Used by <see cref="BuildMemberPageIndex"/> (the cref-link index) with the same anchor maps the page
    ///     writer uses for the same page: <see cref="BuildOverloadAnchors"/> for a pure method overload group,
    ///     <see cref="BuildCombinedPageAnchors"/> for any other shared page (see
    ///     <see cref="ProcessCollisionMember"/>), so a link can never name a section the page does not have.
    /// </remarks>
    /// <param name="group">All members sharing <paramref name="lowerKey"/>, in page order.</param>
    /// <param name="lowerKey">The shared lowercase sanitized file name key for the group.</param>
    /// <param name="type">The declaring type, required by <see cref="GetSanitizedMemberFileName"/>.</param>
    /// <returns>Each member with its section anchor, or <see langword="null"/> for a single-member page.</returns>
    private static IEnumerable<(IMemberDefinition Member, string? Anchor)> BuildGroupAnchors(
        List<IMemberDefinition> group,
        string lowerKey,
        TypeDefinition type)
    {
        if (group.Count == 1)
        {
            return [(group[0], null)];
        }

        if (IsPureMethodOverloadGroup(group, type))
        {
            return BuildOverloadAnchors(GetOrderedOverloads(group)).Select((IMemberDefinition, string?) (pair) => (pair.Key, pair.Value));
        }

        return BuildCombinedPageAnchors(lowerKey, group).Select(pair => (pair.Key, (string?)pair.Value));
    }

    /// <summary>
    ///     Returns <see langword="true"/> when all members in <paramref name="group"/> are
    ///     <see cref="MethodDefinition"/> instances that share the same exact (case-sensitive)
    ///     sanitized file name, indicating they form a pure method overload group rather than a
    ///     case-insensitive collision between members of different kinds or different names.
    /// </summary>
    /// <param name="group">
    ///     The candidate group of members that share the same lowercase key.
    ///     Must not be null or empty.
    /// </param>
    /// <param name="type">
    ///     The declaring type, required by <see cref="GetSanitizedMemberFileName"/>.
    /// </param>
    /// <returns>
    ///     <see langword="true"/> when every member is a <see cref="MethodDefinition"/> and all
    ///     have the same exact file name; <see langword="false"/> otherwise.
    /// </returns>
    private static bool IsPureMethodOverloadGroup(
        List<IMemberDefinition> group,
        TypeDefinition type)
    {
        // All members must be methods — mixed kinds are never pure overload groups
        if (!group.All(m => m is MethodDefinition))
        {
            return false;
        }

        // All methods must share the same exact (case-sensitive) file name; if they differ
        // only in case they form a collision rather than a classical overload group
        var firstFileName = GetSanitizedMemberFileName(group[0], type);
        return group.All(m =>
            string.Equals(GetSanitizedMemberFileName(m, type), firstFileName, StringComparison.Ordinal));
    }

    /// <summary>
    ///     Returns the human-readable kind label for a member as it should appear in the
    ///     parenthetical qualifier on a combined member page heading
    ///     (e.g., <c>"Field"</c> or <c>"Property"</c>).
    /// </summary>
    /// <param name="member">The member whose kind label to determine.</param>
    /// <returns>A short English noun naming the member kind.</returns>
    private static string GetMemberKindLabel(IMemberDefinition member) => member switch
    {
        FieldDefinition => "Field",
        PropertyDefinition => "Property",
        EventDefinition => "Event",
        MethodDefinition m when IsConstructorMember(m) => "Constructor",
        MethodDefinition => "Method",
        _ => MemberColumnHeader,
    };

    /// <summary>
    ///     Processes a single member (no name collisions) by writing its individual detail page
    ///     and appending the appropriate row to one of the per-kind row accumulators.
    /// </summary>
    /// <remarks>
    ///     Called when a member's sanitized file name is unique within its type (no
    ///     case-insensitive collision). Writes the page immediately and adds the table row
    ///     to the correct bucket based on the member's runtime kind.
    /// </remarks>
    /// <param name="ctx">The type-page context containing factory, namespace, type, and resolver.</param>
    /// <param name="member">The single member to document.</param>
    /// <param name="buckets">Row accumulators and external-type tracker for the current type page.</param>
    private static void ProcessSingleMember(
        TypePageWriteContext ctx,
        IMemberDefinition member,
        MemberRowBuckets buckets)
    {
        var memberId = BuildMemberId(member);
        var memberSummary = GetMemberSummary(member, ctx.XmlDocs, ctx.LinkContext, multiLine: false) ?? DotNetEmitter.NoDescriptionPlaceholder;
        var memberTypeRef = GetMemberTypeRef(member);
        var memberTypeName = memberTypeRef != null
            ? GetMemberTypeRefKeyword(member) + ctx.Resolver.Linkify(memberTypeRef, ctx.NamespaceFolderPath, ctx.NamespaceName, buckets.ExternalTypes, CreateMemberTypeNullability(member))
            : string.Empty;
        var memberDisplayName = EscapeMarkdownHeading(GetMemberRowName(member));
        var sanitizedName = GetSanitizedMemberFileName(member, ctx.Type);
        var memberPageLink = $"{GetTypeFileName(ctx.Type)}/{sanitizedName}.md";

        // A C# 14 extension member is listed under its block, whatever its kind
        if (TryGetExtensionBlock(member, out var block))
        {
            WriteMemberPage(ctx, member, memberId);
            buckets.AddExtensionRow(block, [$"[{memberDisplayName}]({memberPageLink})", memberTypeName, memberSummary]);
            return;
        }

        if (member is MethodDefinition singleMethod)
        {
            WriteMemberPage(ctx, singleMethod, memberId);
            var isConstructor = IsConstructorMember(singleMethod);
            if (isConstructor)
            {
                buckets.ConstructorRows.Add(new[] { $"[{memberDisplayName}]({memberPageLink})", memberSummary });
            }
            else
            {
                buckets.MethodRows.Add(new[] { $"[{memberDisplayName}]({memberPageLink})", memberTypeName, memberSummary });
            }
        }
        else
        {
            WriteMemberPage(ctx, member, memberId);
            switch (member)
            {
                case PropertyDefinition:
                    buckets.PropertyRows.Add(new[] { $"[{memberDisplayName}]({memberPageLink})", memberTypeName, memberSummary });
                    break;
                case FieldDefinition:
                    buckets.FieldRows.Add(new[] { $"[{memberDisplayName}]({memberPageLink})", memberTypeName, memberSummary });
                    break;
                case EventDefinition:
                    buckets.EventRows.Add(new[] { $"[{memberDisplayName}]({memberPageLink})", memberTypeName, memberSummary });
                    break;
            }
        }
    }

    /// <summary>
    ///     Processes a pure method overload group (all methods share the same exact file name)
    ///     by writing a single shared overload page and adding one representative table row.
    /// </summary>
    /// <remarks>
    ///     Called on the first encounter of each overload group key. Subsequent members
    ///     in the same group are skipped by the caller via a <c>writtenLowerKeys</c> guard.
    ///     The representative overload is the method with the fewest generic and value
    ///     parameters (deterministic selection). A group that holds a C# 14 extension member (an extension
    ///     method named like a classic method or another block's method) still gets one shared page, but each
    ///     overload gets its own row linking to its section, in the Methods table or under its block (see
    ///     <see cref="AddOverloadRows"/>).
    /// </remarks>
    /// <param name="ctx">The type-page context containing factory, namespace, type, and resolver.</param>
    /// <param name="group">All members sharing the same lowercase key (all must be MethodDefinition).</param>
    /// <param name="buckets">Row accumulators and external-type tracker for the current type page.</param>
    private static void ProcessOverloadGroup(
        TypePageWriteContext ctx,
        IReadOnlyList<IMemberDefinition> group,
        MemberRowBuckets buckets)
    {
        var constructorRows = buckets.ConstructorRows;
        var methodRows = buckets.MethodRows;
        var externalTypes = buckets.ExternalTypes;

        // Shared with BuildMemberPageIndex (the cref-link index) and DecideGroupPageFileName so
        // the representative selection — and therefore the page file name — can never diverge.
        var orderedOverloads = GetOrderedOverloads(group);

        // An overload group with extension members lists every overload under its own heading
        if (orderedOverloads.Any(o => TryGetExtensionBlock(o, out _)))
        {
            WriteMethodOverloadPage(ctx, orderedOverloads);
            AddOverloadRows(ctx, orderedOverloads, buckets);
            return;
        }

        var representative = orderedOverloads[0];

        // Use the shared summary only when every overload documents itself identically; otherwise
        // the first overload's text would describe the whole group wrongly, so use neutral text
        // (an overload without a summary also forces the neutral text, never the "no description" placeholder)
        var overloadSummaries = orderedOverloads
            .Select(o => GetMemberSummary(o, ctx.XmlDocs, ctx.LinkContext, multiLine: false))
            .ToList();
        var allSharedAndPresent = overloadSummaries.All(s => !string.IsNullOrEmpty(s))
            && overloadSummaries.Distinct(StringComparer.Ordinal).Count() == 1;
        var representativeSummary = OverloadedSummary;
        if (overloadSummaries.Count == 1)
        {
            representativeSummary = overloadSummaries[0] ?? DotNetEmitter.NoDescriptionPlaceholder;
        }
        else if (allSharedAndPresent)
        {
            representativeSummary = overloadSummaries[0]!;
        }

        // List every distinct return type in overload order (not just the representative's) so
        // overloads such as ToAvalonia(Point)/ToAvalonia(Rect) do not appear to all return one type
        var returnTypeTexts = orderedOverloads
            .Select(o => (Overload: o, TypeRef: GetMemberTypeRef(o)))
            .Where(x => x.TypeRef != null)
            .Select(x => GetMemberTypeRefKeyword(x.Overload) + ctx.Resolver.Linkify(x.TypeRef!, ctx.NamespaceFolderPath, ctx.NamespaceName, externalTypes, CreateMemberTypeNullability(x.Overload)))
            .Distinct(StringComparer.Ordinal);
        var representativeTypeName = string.Join(", ", returnTypeTexts);
        var overloadDisplayName = EscapeMarkdownHeading(GetAccessibilityPrefix(representative) + GetMethodGroupDisplayName(representative, orderedOverloads.Count));
        var overloadFileName = GetSanitizedMemberFileName(representative, ctx.Type);
        var memberLink = $"{GetTypeFileName(ctx.Type)}/{overloadFileName}.md";
        var isConstructorGroup = IsConstructorMember(representative);

        WriteMethodOverloadPage(ctx, orderedOverloads);

        if (isConstructorGroup)
        {
            constructorRows.Add(new[] { $"[{overloadDisplayName}]({memberLink})", representativeSummary });
        }
        else
        {
            methodRows.Add(new[] { $"[{overloadDisplayName}]({memberLink})", representativeTypeName, representativeSummary });
        }
    }

    /// <summary>
    ///     Adds one row per overload of a shared overload page that holds C# 14 extension members: each row
    ///     links to the overload's own section and goes to the Methods table, or, for an extension member, to
    ///     its block's table.
    /// </summary>
    /// <remarks>
    ///     A single representative row would list members of different blocks (or a classic method and an
    ///     extension member) under one table, so every overload is listed where it belongs instead. The anchors
    ///     are <see cref="BuildOverloadAnchors"/>, the map the cref-link index uses for the same page.
    /// </remarks>
    /// <param name="ctx">The type-page context.</param>
    /// <param name="orderedOverloads">The overloads in page order (see <see cref="GetOrderedOverloads"/>).</param>
    /// <param name="buckets">Row accumulators and external-type tracker for the current type page.</param>
    private static void AddOverloadRows(TypePageWriteContext ctx, List<MethodDefinition> orderedOverloads, MemberRowBuckets buckets)
    {
        var anchors = BuildOverloadAnchors(orderedOverloads);
        var pageLink = $"{GetTypeFileName(ctx.Type)}/{GetSanitizedMemberFileName(orderedOverloads[0], ctx.Type)}.md";
        foreach (var overload in orderedOverloads)
        {
            var summary = GetMemberSummary(overload, ctx.XmlDocs, ctx.LinkContext, multiLine: false) ?? DotNetEmitter.NoDescriptionPlaceholder;
            var typeName = GetMemberTypeRef(overload) is { } typeRef
                ? GetMemberTypeRefKeyword(overload) + ctx.Resolver.Linkify(typeRef, ctx.NamespaceFolderPath, ctx.NamespaceName, buckets.ExternalTypes, CreateMemberTypeNullability(overload))
                : string.Empty;
            string[] row = [$"[{EscapeMarkdownHeading(GetMemberRowName(overload))}]({pageLink}#{anchors[overload]})", typeName, summary];
            if (TryGetExtensionBlock(overload, out var block))
            {
                buckets.AddExtensionRow(block, row);
            }
            else
            {
                buckets.MethodRows.Add(row);
            }
        }
    }

    /// <summary>
    ///     Processes one member from a case-insensitive collision group, writing the shared
    ///     combined page on first encounter and adding the member's individual row to the
    ///     appropriate per-kind accumulator.
    /// </summary>
    /// <remarks>
    ///     A collision occurs when members share one registry-approved file name without forming a method
    ///     overload group, such as the indexers of a type, which all have the name <c>Item</c>. All such
    ///     members share a single page named after the key; each still contributes its own row to the
    ///     sub-table on the containing type page, linking to its own section of that page (see
    ///     <see cref="BuildCombinedPageAnchors"/>).
    /// </remarks>
    /// <param name="ctx">The type-page context containing factory, namespace, type, and resolver.</param>
    /// <param name="member">The member to process.</param>
    /// <param name="group">All members sharing the same lowercase collision key.</param>
    /// <param name="lowerKey">The shared lowercase file name key.</param>
    /// <param name="writtenLowerKeys">Tracks keys whose combined page has already been written.</param>
    /// <param name="buckets">Row accumulators and external-type tracker for the current type page.</param>
    private static void ProcessCollisionMember(
        TypePageWriteContext ctx,
        IMemberDefinition member,
        IReadOnlyList<IMemberDefinition> group,
        string lowerKey,
        HashSet<string> writtenLowerKeys,
        MemberRowBuckets buckets)
    {
        var anchor = BuildCombinedPageAnchors(lowerKey, group)[member];
        var memberLink = $"{GetTypeFileName(ctx.Type)}/{lowerKey}.md#{anchor}";

        if (writtenLowerKeys.Add(lowerKey))
        {
            WriteCombinedMemberPage(ctx, lowerKey, group);
        }

        // Every member in the collision group still contributes its own row to the
        // appropriate sub-table, all linking to the shared combined page
        var memberSummary = GetMemberSummary(member, ctx.XmlDocs, ctx.LinkContext, multiLine: false) ?? DotNetEmitter.NoDescriptionPlaceholder;
        var memberTypeRef = GetMemberTypeRef(member);
        var memberTypeName = memberTypeRef != null
            ? GetMemberTypeRefKeyword(member) + ctx.Resolver.Linkify(memberTypeRef, ctx.NamespaceFolderPath, ctx.NamespaceName, buckets.ExternalTypes, CreateMemberTypeNullability(member))
            : string.Empty;
        var memberDisplayName = EscapeMarkdownHeading(GetMemberRowName(member));

        // A C# 14 extension member is listed under its block, whatever its kind
        if (TryGetExtensionBlock(member, out var block))
        {
            buckets.AddExtensionRow(block, [$"[{memberDisplayName}]({memberLink})", memberTypeName, memberSummary]);
            return;
        }

        switch (member)
        {
            case MethodDefinition m:
                var isConstructor = IsConstructorMember(m);
                if (isConstructor)
                {
                    buckets.ConstructorRows.Add(new[] { $"[{memberDisplayName}]({memberLink})", memberSummary });
                }
                else
                {
                    buckets.MethodRows.Add(new[] { $"[{memberDisplayName}]({memberLink})", memberTypeName, memberSummary });
                }

                break;
            case PropertyDefinition:
                buckets.PropertyRows.Add(new[] { $"[{memberDisplayName}]({memberLink})", memberTypeName, memberSummary });
                break;
            case FieldDefinition:
                buckets.FieldRows.Add(new[] { $"[{memberDisplayName}]({memberLink})", memberTypeName, memberSummary });
                break;
            case EventDefinition:
                buckets.EventRows.Add(new[] { $"[{memberDisplayName}]({memberLink})", memberTypeName, memberSummary });
                break;
        }
    }

    /// <summary>
    ///     Writes the signature, summary, index parameters (for an indexer), value (for a property or
    ///     indexer), returns, exceptions, remarks, example, and see-also sections for a single non-method
    ///     member into <paramref name="writer"/>.
    /// </summary>
    /// <remarks>
    ///     Extracted from <see cref="WriteCombinedMemberPage"/> to reduce its cognitive
    ///     complexity. Covers all member kinds except <see cref="MethodDefinition"/>, which
    ///     is handled by <see cref="WriteMethodDocumentation"/>.
    /// </remarks>
    /// <param name="writer">The Markdown writer for the containing combined page.</param>
    /// <param name="member">The non-method member to document.</param>
    /// <param name="memberId">Pre-computed XML doc member identifier for <paramref name="member"/>.</param>
    /// <param name="ctx">Bundled documentation context providing XmlDocs and namespace name.</param>
    private static void WriteNonMethodMemberContent(
        IMarkdownWriter writer,
        IMemberDefinition member,
        string memberId,
        MethodDocContext ctx)
    {
        var signature = BuildMemberSignature(member, ctx.NamespaceName, ctx.Visibility);
        writer.WriteSignature(CSharpLanguageId, signature);

        // Fetch remarks first so the placeholder decision below can account for it
        // (see the remarks on WriteTypeHeaderSections for the placeholder-suppression rationale).
        var summary = ctx.XmlDocs.GetEffectiveSummaryMarkdown(memberId, ctx.LinkContext);
        var remarks = ctx.XmlDocs.GetRemarks(memberId, ctx.LinkContext);
        if (!string.IsNullOrEmpty(summary))
        {
            writer.WriteParagraph(summary);
        }
        else if (string.IsNullOrEmpty(remarks))
        {
            writer.WriteParagraph(DotNetEmitter.NoDescriptionPlaceholder);
        }

        // An extension property of a generic block shows the block's type parameters, and an instance
        // extension property its receiver
        var typeParameterRows = BuildMemberTypeParameterRows(member, ctx.XmlDocs, ctx.LinkContext);
        if (typeParameterRows.Count > 0)
        {
            writer.WriteTable(TypeParameterTableHeaders, typeParameterRows);
        }

        WriteReceiverTable(writer, member, ctx);

        // An indexer documents its index parameters like a method
        WriteParameterTable(writer, member, memberId, ctx);

        // A property or indexer documents its value where a method documents its return value
        WriteOptionalParagraph(writer, FormatValue(member, ctx.XmlDocs.GetValue(memberId, ctx.LinkContext)));

        WriteOptionalParagraph(writer, FormatReturns(ctx.XmlDocs.GetReturns(memberId, ctx.LinkContext)));

        WriteExceptionTable(writer, ctx.XmlDocs.GetExceptionDetails(memberId));

        if (!string.IsNullOrEmpty(remarks))
        {
            writer.WriteParagraph(remarks);
        }

        WriteExampleParts(writer, ctx.XmlDocs.GetExampleBlocks(memberId, ctx.LinkContext));
        WriteOptionalParagraph(writer, FormatSeeAlso(ctx.XmlDocs.GetSeeAlso(memberId, ctx.LinkContext)));
    }

    /// <summary>
    ///     Writes the complete documentation body for a single method or constructor into
    ///     <paramref name="memberWriter"/>, including signature, summary, parameter table,
    ///     returns, exceptions, remarks, example, and see-also sections.
    /// </summary>
    /// <remarks>
    ///     Shared by <see cref="WriteMemberPage"/>, <see cref="WriteMethodOverloadPage"/>,
    ///     <see cref="WriteTypeOperatorsPage"/>, and <see cref="WriteCombinedMemberPage"/> so
    ///     that all method-documentation paths produce identically structured output.
    /// </remarks>
    /// <param name="memberWriter">The Markdown writer to emit content into.</param>
    /// <param name="method">The method whose documentation to write.</param>
    /// <param name="memberId">Pre-computed XML doc member identifier for <paramref name="method"/>.</param>
    /// <param name="ctx">Bundled documentation context shared across all members on the current page.</param>
    private static void WriteMethodDocumentation(
        IMarkdownWriter memberWriter,
        MethodDefinition method,
        string memberId,
        MethodDocContext ctx)
    {
        var signature = BuildMemberSignature(method, ctx.NamespaceName);
        memberWriter.WriteSignature(CSharpLanguageId, signature);

        // Fetch remarks first so the placeholder decision below can account for it
        // (see the remarks on WriteTypeHeaderSections for the placeholder-suppression rationale).
        var summary = GetMemberSummary(method, ctx.XmlDocs, ctx.LinkContext, multiLine: true);
        var remarks = ctx.XmlDocs.GetRemarks(memberId, ctx.LinkContext);
        if (!string.IsNullOrEmpty(summary))
        {
            memberWriter.WriteParagraph(summary);
        }
        else if (string.IsNullOrEmpty(remarks))
        {
            memberWriter.WriteParagraph(DotNetEmitter.NoDescriptionPlaceholder);
        }

        // The type parameters of an extension member's block come before the method's own
        var typeParameterRows = BuildMemberTypeParameterRows(method, ctx.XmlDocs, ctx.LinkContext);
        if (typeParameterRows.Count > 0)
        {
            memberWriter.WriteTable(TypeParameterTableHeaders, typeParameterRows);
        }

        WriteReceiverTable(memberWriter, method, ctx);
        WriteParameterTable(memberWriter, method, memberId, ctx);

        WriteOptionalParagraph(memberWriter, FormatReturns(ctx.XmlDocs.GetReturns(memberId, ctx.LinkContext)));

        WriteExceptionTable(memberWriter, ctx.XmlDocs.GetExceptionDetails(memberId));

        if (!string.IsNullOrEmpty(remarks))
        {
            memberWriter.WriteParagraph(remarks);
        }

        WriteExampleParts(memberWriter, ctx.XmlDocs.GetExampleBlocks(memberId, ctx.LinkContext));
        WriteOptionalParagraph(memberWriter, FormatSeeAlso(ctx.XmlDocs.GetSeeAlso(memberId, ctx.LinkContext)));
    }

    /// <summary>
    ///     Writes the Receiver table of an instance C# 14 extension member: the receiver's name, its linked
    ///     type, and the block's <c>&lt;param&gt;</c> description.
    /// </summary>
    /// <remarks>
    ///     Writes nothing for a static extension member and for every other member (see
    ///     <see cref="DotNetEmitter.GetExtensionReceiverBlock"/>), so all other pages are unchanged. External
    ///     types found in the type cell are added to the context's accumulator.
    /// </remarks>
    /// <param name="writer">The Markdown writer for the current page.</param>
    /// <param name="member">The member being documented.</param>
    /// <param name="ctx">Bundled documentation context shared across all members on the current page.</param>
    private static void WriteReceiverTable(IMarkdownWriter writer, IMemberDefinition member, MethodDocContext ctx)
    {
        if (GetExtensionReceiverBlock(member) is not { } block)
        {
            return;
        }

        writer.WriteTable(
            ReceiverTableHeaders,
            [BuildReceiverRow(block, ctx.XmlDocs, ctx.LinkContext, (type, nullability) =>
                ctx.Resolver.Linkify(type, ctx.CurrentFolder, ctx.NamespaceName, ctx.ExternalTypes, nullability))]);
    }

    /// <summary>
    ///     Writes the Parameters table of a method, indexer, or delegate: each parameter's declaration (with any
    ///     default), its linked type with its <c>ref</c>/<c>out</c>/<c>in</c> and <c>params</c>
    ///     keywords, and its description (see <see cref="DotNetEmitter.GetParameterDescription"/>).
    /// </summary>
    /// <remarks>
    ///     Shared by <see cref="WriteMethodDocumentation"/>, <see cref="WriteNonMethodMemberContent"/>, and
    ///     <see cref="WriteDelegateSections"/> so an indexer's index parameters and a delegate's parameters
    ///     are documented exactly like a method's parameters. Writes
    ///     nothing for a member without parameters (see <see cref="DotNetEmitter.GetDocumentedParameters"/>).
    ///     External types found in the type cells are added to the context's accumulator. The name cell,
    ///     with any default value, is escaped as a whole (see <see cref="DotNetEmitter.EscapeMarkdownHeading"/>),
    ///     so a name such as <c>_count</c> or a string default such as <c>"[a](b)"</c> renders literally.
    /// </remarks>
    /// <param name="writer">The Markdown writer for the current page.</param>
    /// <param name="member">The method, indexer, or delegate type whose parameters to document; any other member writes nothing.</param>
    /// <param name="memberId">Pre-computed XML doc member identifier for <paramref name="member"/>.</param>
    /// <param name="ctx">Bundled documentation context shared across all members on the current page.</param>
    private static void WriteParameterTable(IMarkdownWriter writer, IMemberDefinition member, string memberId, MethodDocContext ctx)
    {
        var (parameters, nullableOwner) = GetDocumentedParameters(member);
        if (parameters.Count == 0)
        {
            return;
        }

        var paramDocs = ctx.XmlDocs.GetParams(memberId, ctx.LinkContext);
        var paramHeaders = new[] { "Parameter", "Type", DotNetEmitter.DescriptionColumnHeader };

        // Linkify parameter types — resolver tracks external types and emits links for intra-assembly types
        var paramRows = parameters.Select(p =>
        {
            var desc = GetParameterDescription(member, p, paramDocs);
            var typeName = GetRefKindKeyword(p) + GetParamsKeyword(p) + ctx.Resolver.Linkify(p.ParameterType, ctx.CurrentFolder, ctx.NamespaceName, ctx.ExternalTypes, CreateNullability(p.CustomAttributes, nullableOwner));
            return new[] { EscapeMarkdownHeading(WithDefault(p.Name, p)), typeName, desc };
        });
        writer.WriteTable(paramHeaders, paramRows);
    }

    /// <summary>
    ///     Writes the "External Types" section at the end of a generated Markdown page,
    ///     listing all non-standard types referenced in table cells on that page.
    /// </summary>
    /// <remarks>
    ///     The section is emitted only when <paramref name="externalTypes"/> is non-empty.
    ///     Rows are sorted alphabetically by simplified name because <see cref="SortedSet{T}"/>
    ///     preserves the order defined by <see cref="ExternalTypeInfo.CompareTo"/>.
    /// </remarks>
    /// <param name="writer">The Markdown writer for the current page.</param>
    /// <param name="externalTypes">
    ///     The set of external types accumulated during table row generation. May be empty.
    /// </param>
    private static void WriteExternalTypesSection(IMarkdownWriter writer, SortedSet<ExternalTypeInfo> externalTypes)
    {
        if (externalTypes.Count == 0)
        {
            return;
        }

        writer.WriteHeading(2, ExternalTypesHeading);
        writer.WriteTable(
            ["Type", "Namespace"],
            externalTypes.Select(t => new[] { t.SimplifiedName, EscapeMarkdownHeading(t.Namespace) }));
    }
}
