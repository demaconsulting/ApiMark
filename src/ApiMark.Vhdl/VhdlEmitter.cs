using ApiMark.Core;
using ApiMark.Vhdl.VhdlAst;

namespace ApiMark.Vhdl;

/// <summary>IApiEmitter implementation that dispatches to format-specific VHDL emitters.</summary>
internal sealed class VhdlEmitter : IApiEmitter
{
    /// <summary>Column header for description columns in tables.</summary>
    internal const string DescriptionColumnHeader = "Description";

    /// <summary>Placeholder text for members without documentation.</summary>
    internal const string NoDescriptionPlaceholder = "*No description provided.*";

    /// <summary>Heading of the section listing the @test descriptions of an entity, package, or subprogram.</summary>
    internal const string TestsHeading = "Tests";

    /// <summary>VHDL object-class keywords (SIGNAL, VARIABLE, CONSTANT, FILE) stripped from parameter mode strings by FormatParamType.</summary>
    private static readonly HashSet<string> ObjectClassKeywords =
        new(StringComparer.OrdinalIgnoreCase) { "SIGNAL", "VARIABLE", "CONSTANT", "FILE" };

    /// <summary>Generator options forwarded from VhdlGenerator.</summary>
    private readonly VhdlGeneratorOptions _options;

    /// <summary>Parsed file models to emit.</summary>
    private readonly IReadOnlyList<VhdlFileModel> _fileModels;

    /// <summary>Initializes a new VhdlEmitter with the specified options and file models.</summary>
    /// <param name="options">Generator options.</param>
    /// <param name="fileModels">Parsed file models to emit.</param>
    internal VhdlEmitter(VhdlGeneratorOptions options, IReadOnlyList<VhdlFileModel> fileModels)
    {
        _options = options;
        _fileModels = fileModels;
        Names = VhdlNames.Build(fileModels);
    }

    /// <summary>Gets the generator options.</summary>
    internal VhdlGeneratorOptions Options => _options;

    /// <summary>Gets the approved file names of every declaration.</summary>
    internal VhdlNames Names { get; }

    /// <inheritdoc/>
    public void Emit(IMarkdownWriterFactory factory, EmitConfig config, IContext context)
    {
        ArgumentNullException.ThrowIfNull(factory);
        if (_fileModels.Count == 0)
        {
            return;
        }

        if (config.Format == OutputFormat.SingleFile)
        {
            new VhdlEmitterSingleFile(this, _fileModels).Emit(factory, config, context);
        }
        else
        {
            new VhdlEmitterGradualDisclosure(this, _fileModels).Emit(factory, config, context);
        }
    }

    /// <summary>
    ///     Returns whether two VHDL identifiers name the same thing, following the case rules of
    ///     IEEE 1076-2008 section 15.4.
    /// </summary>
    /// <remarks>
    ///     Basic identifiers are case-insensitive (<c>Counter</c> and <c>COUNTER</c> are the same), while an
    ///     extended identifier, written between backslashes, is case-sensitive and is never equal to a basic
    ///     identifier (<c>\Bus\</c>, <c>\bus\</c>, and <c>bus</c> are three different names). So an identifier
    ///     that starts with a backslash is compared exactly (ordinal comparison), and two basic identifiers ignoring case.
    ///     Pure and thread-safe.
    /// </remarks>
    /// <param name="a">The first identifier as written. Must not be null.</param>
    /// <param name="b">The second identifier as written. Must not be null.</param>
    /// <returns><see langword="true"/> when the identifiers are the same VHDL name.</returns>
    internal static bool IdentifiersEqual(string a, string b) =>
        a.StartsWith('\\') || b.StartsWith('\\')
            ? string.Equals(a, b, StringComparison.Ordinal)
            : string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Gets the summary from a VhdlDocComment, or null.</summary>
    /// <param name="doc">The doc comment to extract from, or null.</param>
    /// <returns>The summary text, or null if doc is null.</returns>
    internal static string? GetSummary(VhdlDocComment? doc)
    {
        var summary = doc?.Summary;
        return string.IsNullOrEmpty(summary) ? null : summary;
    }

    /// <summary>
    ///     Formats a subprogram parameter type for display, combining direction and type name
    ///     while stripping object class keywords (SIGNAL, VARIABLE, CONSTANT, FILE) that are
    ///     implementation details not relevant to API consumers.
    /// </summary>
    /// <param name="param">The parameter declaration to format.</param>
    /// <returns>
    ///     The direction-prefixed type string (e.g. <c>OUT STD_LOGIC_VECTOR</c>), or just the
    ///     type name when no explicit direction is present.
    /// </returns>
    internal static string FormatParamType(VhdlParamDecl param)
    {
        var direction = string.Join(
            " ",
            param.Mode.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(t => !ObjectClassKeywords.Contains(t)));
        return string.IsNullOrEmpty(direction) ? param.TypeName : $"{direction} {param.TypeName}";
    }

    /// <summary>Gets the kind label of a subprogram as shown next to its name: <c>Function</c> or <c>Procedure</c>.</summary>
    /// <param name="kind">The subprogram kind.</param>
    /// <returns>The kind label.</returns>
    internal static string GetKindText(VhdlSubprogramKind kind) =>
        kind == VhdlSubprogramKind.Function ? "Function" : "Procedure";

    /// <summary>
    ///     Builds the label that tells an overloaded subprogram apart from the other subprograms of the same name:
    ///     the name, the parameter types in parentheses, and for a function the return type, such as
    ///     <c>log(string, natural)</c> or <c>to_slv(integer) return std_logic_vector</c>.
    /// </summary>
    /// <remarks>
    ///     VHDL tells overloads apart by their parameter and result type profile (IEEE 1076-2008 section 4.5.1), so
    ///     the label lists exactly those types, as written, in the order of the parameters: file parameters are
    ///     included and modes and object classes are not, and a function's return type is included because
    ///     functions may be overloaded on it alone. This is the form the C++ emitter uses for its overload labels,
    ///     with the VHDL <c>return</c> clause added. Whitespace runs in the types are collapsed to one space. A
    ///     hand-built model without <see cref="VhdlSubprogramDecl.ParameterTypes"/> falls back to the types of
    ///     <see cref="VhdlSubprogramDecl.Parameters"/>. Stateless and thread-safe.
    /// </remarks>
    /// <param name="subprogram">The subprogram to label.</param>
    /// <returns>The unescaped label.</returns>
    internal static string BuildOverloadLabel(VhdlSubprogramDecl subprogram)
    {
        var types = subprogram.ParameterTypes.Count > 0
            ? subprogram.ParameterTypes
            : subprogram.Parameters.Select(p => p.TypeName).ToList();
        var label = $"{subprogram.Name}({string.Join(", ", types.Select(CollapseWhitespace))})";
        return subprogram.ReturnType is { } returnType ? $"{label} return {CollapseWhitespace(returnType)}" : label;
    }

    /// <summary>
    ///     Builds the label shown for each subprogram of one list (the subprograms of a package or the methods of
    ///     a protected type) in headings, link texts, and list items: the plain name, or the overload label (see
    ///     <see cref="BuildOverloadLabel"/>) when another subprogram of the list has the same name.
    /// </summary>
    /// <remarks>
    ///     Names are compared by the VHDL identifier rules (<see cref="IdentifiersEqual"/>), so <c>Add</c> and
    ///     <c>add</c> are overloads of each other. A subprogram that is not overloaded keeps its plain name, so
    ///     its headings and anchors are unchanged. Stateless and thread-safe.
    /// </remarks>
    /// <param name="subprograms">The subprograms of one declarative region, in source order.</param>
    /// <returns>The unescaped labels, one per subprogram, in the same order.</returns>
    internal static IReadOnlyList<string> BuildSubprogramLabels(IReadOnlyList<VhdlSubprogramDecl> subprograms) =>
        subprograms
            .Select(s => subprograms.Count(other => IdentifiersEqual(other.Name, s.Name)) > 1 ? BuildOverloadLabel(s) : s.Name)
            .ToList();

    /// <summary>
    ///     Writes the Tests section of an entity, package, or subprogram: a <c>Tests</c> heading followed by
    ///     a bulleted list with one item per <c>@test</c> description, in source order.
    /// </summary>
    /// <param name="writer">Markdown writer to emit into.</param>
    /// <param name="doc">The doc comment holding the test descriptions, or null.</param>
    /// <param name="level">Heading level of the Tests heading.</param>
    /// <remarks>Writes nothing when <paramref name="doc"/> is null or has no test descriptions.</remarks>
    internal static void WriteTests(IMarkdownWriter writer, VhdlDocComment? doc, int level)
    {
        if (doc == null || doc.Tests.Count == 0)
        {
            return;
        }

        writer.WriteHeading(level, TestsHeading);
        writer.WriteParagraph(FormatTestsList(doc.Tests));
    }

    /// <summary>
    ///     Writes the tests of a single-file subprogram without a heading: a bold <c>**Tests:**</c> paragraph
    ///     followed by a bulleted list with one item per <c>@test</c> description, in source order.
    /// </summary>
    /// <param name="writer">Markdown writer to emit into.</param>
    /// <param name="doc">The doc comment holding the test descriptions, or null.</param>
    /// <remarks>
    ///     The single-file subprogram heading is the deepest heading, like a C++ or .NET member, so its
    ///     tests are labeled the same way as its <c>**Returns:**</c> paragraph instead of using a sub-heading.
    ///     Writes nothing when <paramref name="doc"/> is null or has no test descriptions.
    /// </remarks>
    internal static void WriteTestsParagraph(IMarkdownWriter writer, VhdlDocComment? doc)
    {
        if (doc == null || doc.Tests.Count == 0)
        {
            return;
        }

        writer.WriteParagraph($"**{TestsHeading}:**");
        writer.WriteParagraph(FormatTestsList(doc.Tests));
    }

    /// <summary>Formats test descriptions as a Markdown bulleted list, one item per description.</summary>
    /// <param name="tests">The test descriptions, in source order.</param>
    /// <returns>The bulleted list text.</returns>
    private static string FormatTestsList(IReadOnlyList<string> tests) =>
        string.Join("\n", tests.Select(t => $"- {t}"));

    /// <summary>
    ///     Writes the file-level description of the file that declares an entity or package: a paragraph
    ///     <c>File `name`: summary</c>, followed by the details as a paragraph when there are any.
    /// </summary>
    /// <param name="writer">Markdown writer to emit into.</param>
    /// <param name="fileDoc">The file-level doc comment (from the <c>@file</c> block), or null.</param>
    /// <param name="fileName">Base filename of the source file.</param>
    /// <remarks>Writes nothing when <paramref name="fileDoc"/> is null or has no summary.</remarks>
    internal static void WriteFileDescription(IMarkdownWriter writer, VhdlDocComment? fileDoc, string fileName)
    {
        var summary = GetSummary(fileDoc);
        if (summary == null)
        {
            return;
        }

        writer.WriteParagraph($"File {MarkdownEscaper.CodeSpan(fileName)}: {summary}");
        if (!string.IsNullOrEmpty(fileDoc!.Details))
        {
            writer.WriteParagraph(fileDoc.Details);
        }
    }

    /// <summary>
    ///     Formats the documented internals of an architecture as a bulleted list: types, constants,
    ///     signals, then labeled processes, each in source order.
    /// </summary>
    /// <remarks>
    ///     Only internals with a non-empty summary are listed; undocumented internals are an implementation
    ///     detail and are left out. The lines have the forms <c>- **name** (type `definition`): summary</c>,
    ///     <c>- **name** (constant `type` = `value`): summary</c>, <c>- **name** (signal `type` = `value`): summary</c>
    ///     (the value part only when a value is declared) and <c>- **label** (process): summary</c>; runs of
    ///     whitespace in the code texts are collapsed to single spaces so each item stays on one line. The
    ///     names are Markdown-escaped (<see cref="MarkdownEscaper.Escape"/>) and the code texts are code spans
    ///     (<see cref="MarkdownEscaper.CodeSpan"/>), so extended identifiers such as <c>\my*name\</c> and
    ///     definitions containing backticks render literally. A protected type shows <c>protected</c> as its
    ///     definition and is followed by a nested item <c>  - **name** (procedure): summary</c> or
    ///     <c>  - **name** (function): summary</c> for each documented method, the name being the overload
    ///     label when the method is overloaded (see <see cref="BuildSubprogramLabels"/>).
    /// </remarks>
    /// <param name="arch">The architecture declaration.</param>
    /// <returns>The Markdown list, or null when the architecture has no documented internals.</returns>
    internal static string? FormatArchitectureInternals(VhdlArchitectureDecl arch)
    {
        var lines = new List<string>();
        foreach (var t in arch.Types.Where(t => GetSummary(t.Doc) != null))
        {
            // A protected type names its kind, like a record in a package, and lists its documented methods below
            var definition = t.IsProtected ? "protected" : CollapseWhitespace(t.Definition);
            lines.Add($"- **{MarkdownEscaper.Escape(t.Name)}** (type {MarkdownEscaper.CodeSpan(definition)}): {t.Doc!.Summary}");
            var labels = BuildSubprogramLabels(t.Methods);
            lines.AddRange(t.Methods
                .Select((m, i) => (Method: m, Label: labels[i]))
                .Where(x => GetSummary(x.Method.Doc) != null)
                .Select(x => $"  - **{MarkdownEscaper.Escape(x.Label)}** ({GetKindText(x.Method.Kind).ToLowerInvariant()}): {x.Method.Doc!.Summary}"));
        }

        lines.AddRange(arch.Constants
            .Where(c => GetSummary(c.Doc) != null)
            .Select(c => $"- **{MarkdownEscaper.Escape(c.Name)}** (constant {FormatTypeAndValue(c.TypeName, c.Value)}): {c.Doc!.Summary}"));
        lines.AddRange(arch.Signals
            .Where(s => GetSummary(s.Doc) != null)
            .Select(s => $"- **{MarkdownEscaper.Escape(s.Name)}** (signal {FormatTypeAndValue(s.TypeName, s.DefaultValue)}): {s.Doc!.Summary}"));
        lines.AddRange(arch.Processes
            .Where(p => GetSummary(p.Doc) != null)
            .Select(p => $"- **{MarkdownEscaper.Escape(p.Label)}** (process): {p.Doc!.Summary}"));
        return lines.Count > 0 ? string.Join("\n", lines) : null;
    }

    /// <summary>
    ///     Formats a type and an optional value as <c>`type`</c> or <c>`type` = `value`</c>, each a code span
    ///     whose fence the text cannot close.
    /// </summary>
    /// <param name="typeName">The subtype indication.</param>
    /// <param name="value">The value expression, or null.</param>
    /// <returns>The formatted text.</returns>
    private static string FormatTypeAndValue(string typeName, string? value) =>
        string.IsNullOrEmpty(value)
            ? MarkdownEscaper.CodeSpan(CollapseWhitespace(typeName))
            : $"{MarkdownEscaper.CodeSpan(CollapseWhitespace(typeName))} = {MarkdownEscaper.CodeSpan(CollapseWhitespace(value))}";

    /// <summary>Collapses every run of whitespace (including line breaks) in a code text to one space.</summary>
    /// <param name="text">The code text.</param>
    /// <returns>The text on one line.</returns>
    private static string CollapseWhitespace(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    ///     Writes the generics table of an entity, component, or generic package: name, type, default value,
    ///     and description, one row per generic.
    /// </summary>
    /// <remarks>
    ///     The Default column is always written, so generics tables look the same everywhere; a generic
    ///     without a default value has an empty cell. Names, types, and default values are Markdown-escaped
    ///     (<see cref="MarkdownEscaper.Escape"/>) so extended identifiers render literally.
    /// </remarks>
    /// <param name="writer">Markdown writer to emit into.</param>
    /// <param name="generics">The generics to list; must not be empty.</param>
    internal static void WriteGenericsTable(IMarkdownWriter writer, IReadOnlyList<VhdlGenericDoc> generics)
    {
        var headers = new[] { "Name", "Type", "Default", DescriptionColumnHeader };
        var rows = generics.Select(g => new[]
        {
            MarkdownEscaper.Escape(g.Name),
            MarkdownEscaper.Escape(g.TypeName),
            MarkdownEscaper.Escape(g.DefaultValue ?? string.Empty),
            GetSummary(g.Doc) ?? NoDescriptionPlaceholder,
        });
        writer.WriteTable(headers, rows);
    }

    /// <summary>
    ///     Writes the ports table of an entity or component: name, direction, type, default value, and
    ///     description, one row per port.
    /// </summary>
    /// <remarks>
    ///     Ports seldom have default values, so the Default column is written only when at least one port
    ///     has one; a port without a default value then has an empty cell.
    /// </remarks>
    /// <param name="writer">Markdown writer to emit into.</param>
    /// <param name="ports">The ports to list; must not be empty.</param>
    internal static void WritePortsTable(IMarkdownWriter writer, IReadOnlyList<VhdlPortDoc> ports)
    {
        var hasDefault = ports.Any(p => p.DefaultValue != null);
        var headers = hasDefault
            ? new[] { "Name", "Direction", "Type", "Default", DescriptionColumnHeader }
            : new[] { "Name", "Direction", "Type", DescriptionColumnHeader };
        var rows = ports.Select(p =>
        {
            var name = MarkdownEscaper.Escape(p.Name);
            var direction = MarkdownEscaper.Escape(p.Direction);
            var type = MarkdownEscaper.Escape(p.TypeName);
            var description = GetSummary(p.Doc) ?? NoDescriptionPlaceholder;
            return hasDefault
                ? new[] { name, direction, type, MarkdownEscaper.Escape(p.DefaultValue ?? string.Empty), description }
                : new[] { name, direction, type, description };
        });
        writer.WriteTable(headers, rows);
    }

    /// <summary>
    ///     Writes the parameters table of a subprogram: name, type (with the direction), default value, and
    ///     the <c>@param</c> description, one row per parameter.
    /// </summary>
    /// <remarks>
    ///     The Default column is written only when at least one parameter has a default value. A parameter's
    ///     description is the <c>@param</c> tag whose name matches it under the VHDL identifier rules
    ///     (<see cref="IdentifiersEqual"/>).
    /// </remarks>
    /// <param name="writer">Markdown writer to emit into.</param>
    /// <param name="subprogram">The subprogram; must have at least one parameter.</param>
    internal static void WriteParametersTable(IMarkdownWriter writer, VhdlSubprogramDecl subprogram)
    {
        var hasDefault = subprogram.Parameters.Any(p => p.DefaultValue != null);
        var headers = hasDefault
            ? new[] { "Name", "Type", "Default", DescriptionColumnHeader }
            : new[] { "Name", "Type", DescriptionColumnHeader };
        var rows = subprogram.Parameters.Select(p =>
        {
            var name = MarkdownEscaper.Escape(p.Name);
            var type = MarkdownEscaper.Escape(FormatParamType(p));
            var description = subprogram.Doc?.Params.FirstOrDefault(pd => IdentifiersEqual(pd.Name, p.Name))?.Description
                              ?? NoDescriptionPlaceholder;
            return hasDefault
                ? new[] { name, type, MarkdownEscaper.Escape(p.DefaultValue ?? string.Empty), description }
                : new[] { name, type, description };
        });
        writer.WriteTable(headers, rows);
    }

    /// <summary>
    ///     Writes the members of a package that are shown on its page or section, other than its subprograms:
    ///     the instantiated package, then the Generics, Types, Constants, Other Declarations, and Components
    ///     sections, each only when it has content.
    /// </summary>
    /// <remarks>
    ///     Both output formats lay out a package the same way below its heading, so this layout lives here
    ///     once. Section headings are written at <paramref name="level"/>; the items of a section are
    ///     paragraphs, lists, and tables, never deeper headings.
    /// </remarks>
    /// <param name="writer">Markdown writer to emit into.</param>
    /// <param name="pkg">The package declaration whose members are emitted.</param>
    /// <param name="level">Heading level of the section headings.</param>
    /// <param name="writeMethods">
    ///     Writes the methods of a protected type, after the bold <c>**Methods:**</c> label that this method
    ///     writes; each output format lays them out its own way. When null, the methods and their label are left
    ///     out.
    /// </param>
    internal static void WritePackageMembers(
        IMarkdownWriter writer,
        VhdlPackageDecl pkg,
        int level,
        Action<VhdlTypeDecl>? writeMethods = null)
    {
        if (pkg.Instantiation is { } instantiation)
        {
            // A package instantiation has no members of its own: show what it instantiates and how
            var target = MarkdownEscaper.CodeSpan(instantiation.PackageName);
            writer.WriteParagraph(instantiation.GenericMap is { } map
                ? $"Instantiates {target} with {MarkdownEscaper.CodeSpan(CollapseWhitespace(map))}."
                : $"Instantiates {target}.");
        }

        if (pkg.Generics.Count > 0)
        {
            writer.WriteHeading(level, "Generics");
            WriteGenericsTable(writer, pkg.Generics);
        }

        WritePackageTypes(writer, pkg, level, writeMethods);
        WritePackageConstants(writer, pkg, level);

        // Only the documented signals, shared variables, aliases, and attributes are listed
        if (FormatOtherDeclarations(pkg) is { } others)
        {
            writer.WriteHeading(level, "Other Declarations");
            writer.WriteParagraph(others);
        }

        WritePackageComponents(writer, pkg, level);
    }

    /// <summary>
    ///     Formats the documented signals, shared variables, aliases, and attributes of a package as a
    ///     bulleted list, in source order.
    /// </summary>
    /// <remarks>
    ///     Like the internals of an architecture, only declarations with a non-empty summary are listed. The
    ///     lines have the forms <c>- **name** (signal `type` = `value`): summary</c>,
    ///     <c>- **name** (shared variable `type` = `value`): summary</c> (the value part only when a value is
    ///     declared), <c>- **name** (alias `type` of `name`): summary</c> (the type part only when a subtype is
    ///     declared), and <c>- **name** (attribute `type`): summary</c>.
    /// </remarks>
    /// <param name="pkg">The package declaration.</param>
    /// <returns>The Markdown list, or null when the package has no documented declaration of these kinds.</returns>
    internal static string? FormatOtherDeclarations(VhdlPackageDecl pkg)
    {
        var lines = pkg.OtherDeclarations
            .Where(d => GetSummary(d.Doc) != null)
            .Select(d => $"- **{MarkdownEscaper.Escape(d.Name)}** ({FormatOtherDeclarationKind(d)}): {d.Doc!.Summary}")
            .ToList();
        return lines.Count > 0 ? string.Join("\n", lines) : null;
    }

    /// <summary>Formats the kind, type, and value part of a signal, shared variable, alias, or attribute line.</summary>
    /// <param name="declaration">The declaration.</param>
    /// <returns>The text shown in parentheses after the name.</returns>
    private static string FormatOtherDeclarationKind(VhdlOtherDecl declaration) =>
        declaration.Kind switch
        {
            VhdlOtherDeclKind.Signal => $"signal {FormatTypeAndValue(declaration.TypeName ?? string.Empty, declaration.Value)}",
            VhdlOtherDeclKind.SharedVariable => $"shared variable {FormatTypeAndValue(declaration.TypeName ?? string.Empty, declaration.Value)}",
            VhdlOtherDeclKind.Alias => declaration.TypeName is { } aliasType
                ? $"alias {MarkdownEscaper.CodeSpan(CollapseWhitespace(aliasType))} of {MarkdownEscaper.CodeSpan(CollapseWhitespace(declaration.Value ?? string.Empty))}"
                : $"alias of {MarkdownEscaper.CodeSpan(CollapseWhitespace(declaration.Value ?? string.Empty))}",
            _ => $"attribute {MarkdownEscaper.CodeSpan(CollapseWhitespace(declaration.TypeName ?? string.Empty))}",
        };

    /// <summary>
    ///     Writes the types section of a package in paragraph-per-type format: bold name, em-dash, definition,
    ///     then summary and details, for a record type a table of its fields, and for a protected type its
    ///     generics and methods.
    /// </summary>
    /// <remarks>
    ///     A record type shows <c>record</c> as its definition: its fields are listed in a table (name, type,
    ///     and the <c>--!</c> description at the end of the field's line) instead of as source text. A protected
    ///     type shows <c>protected</c> as its definition: the generics of a VHDL-2019 generic clause follow a bold
    ///     <c>**Generics:**</c> label as a generics table (as for a component), and its methods follow a bold
    ///     <c>**Methods:**</c> label, written by <paramref name="writeMethods"/>.
    /// </remarks>
    /// <param name="writer">Markdown writer to emit into.</param>
    /// <param name="pkg">The package declaration whose types are emitted.</param>
    /// <param name="level">Heading level of the Types heading.</param>
    /// <param name="writeMethods">Writes the methods of a protected type, or null to leave them and their label out.</param>
    private static void WritePackageTypes(IMarkdownWriter writer, VhdlPackageDecl pkg, int level, Action<VhdlTypeDecl>? writeMethods)
    {
        if (pkg.Types.Count == 0)
        {
            return;
        }

        writer.WriteHeading(level, "Types");
        foreach (var t in pkg.Types)
        {
            // First paragraph: bold name, em-dash, backtick-wrapped definition; composite types name their kind
            var definition = t.Definition;
            if (t.IsProtected)
            {
                definition = "protected";
            }
            else if (t.Fields.Count > 0)
            {
                definition = "record";
            }

            writer.WriteParagraph($"**{MarkdownEscaper.Escape(t.Name)}** — {MarkdownEscaper.CodeSpan(definition)}");

            // Second paragraph: summary or placeholder
            writer.WriteParagraph(GetSummary(t.Doc) ?? NoDescriptionPlaceholder);

            // Optional extended details paragraph
            if (!string.IsNullOrEmpty(t.Doc?.Details))
            {
                writer.WriteParagraph(t.Doc.Details);
            }

            // The fields of a record type
            if (t.Fields.Count > 0)
            {
                var headers = new[] { "Name", "Type", DescriptionColumnHeader };
                var rows = t.Fields.Select(f => new[]
                {
                    MarkdownEscaper.Escape(f.Name),
                    MarkdownEscaper.Escape(f.TypeName),
                    GetSummary(f.Doc) ?? NoDescriptionPlaceholder,
                });
                writer.WriteTable(headers, rows);
            }

            // The generics and methods of a protected type, each after a bold label as for a component
            if (t.Generics.Count > 0)
            {
                writer.WriteParagraph("**Generics:**");
                WriteGenericsTable(writer, t.Generics);
            }

            if (t.Methods.Count > 0 && writeMethods != null)
            {
                writer.WriteParagraph("**Methods:**");
                writeMethods(t);
            }
        }
    }

    /// <summary>Writes the constants section of a package in paragraph-per-constant format: bold name, colon, type, optional value, then summary.</summary>
    /// <param name="writer">Markdown writer to emit into.</param>
    /// <param name="pkg">The package declaration whose constants are emitted.</param>
    /// <param name="level">Heading level of the Constants heading.</param>
    private static void WritePackageConstants(IMarkdownWriter writer, VhdlPackageDecl pkg, int level)
    {
        if (pkg.Constants.Count == 0)
        {
            return;
        }

        writer.WriteHeading(level, "Constants");
        foreach (var c in pkg.Constants)
        {
            // First paragraph: bold name, colon, backtick-wrapped type, equals and backtick-wrapped value if present
            var constHeader = string.IsNullOrEmpty(c.Value)
                ? $"**{MarkdownEscaper.Escape(c.Name)}** : {MarkdownEscaper.CodeSpan(c.TypeName)}"
                : $"**{MarkdownEscaper.Escape(c.Name)}** : {MarkdownEscaper.CodeSpan(c.TypeName)} = {MarkdownEscaper.CodeSpan(c.Value)}";
            writer.WriteParagraph(constHeader);

            // Second paragraph: summary or placeholder
            writer.WriteParagraph(GetSummary(c.Doc) ?? NoDescriptionPlaceholder);

            // Optional extended details paragraph
            if (!string.IsNullOrEmpty(c.Doc?.Details))
            {
                writer.WriteParagraph(c.Doc.Details);
            }
        }
    }

    /// <summary>
    ///     Writes the components section of a package: for each component a paragraph with the bold name and
    ///     summary, the details, and the generics and ports tables, each after a bold label.
    /// </summary>
    /// <remarks>
    ///     The component entries are not headings, so their generics and ports tables are introduced by bold
    ///     <c>**Generics:**</c> and <c>**Ports:**</c> labels instead of sub-headings; the tables are the same
    ///     as an entity's.
    /// </remarks>
    /// <param name="writer">Markdown writer to emit into.</param>
    /// <param name="pkg">The package declaration whose components are emitted.</param>
    /// <param name="level">Heading level of the Components heading.</param>
    private static void WritePackageComponents(IMarkdownWriter writer, VhdlPackageDecl pkg, int level)
    {
        if (pkg.Components.Count == 0)
        {
            return;
        }

        writer.WriteHeading(level, "Components");
        foreach (var c in pkg.Components)
        {
            // Single paragraph: bold component name em-dashed with summary to avoid standalone-bold MD036
            var compSummary = GetSummary(c.Doc) ?? NoDescriptionPlaceholder;
            writer.WriteParagraph($"**{MarkdownEscaper.Escape(c.Name)}** — {compSummary}");

            // Optional extended details paragraph
            if (!string.IsNullOrEmpty(c.Doc?.Details))
            {
                writer.WriteParagraph(c.Doc.Details);
            }

            if (c.Generics.Count > 0)
            {
                writer.WriteParagraph("**Generics:**");
                WriteGenericsTable(writer, c.Generics);
            }

            if (c.Ports.Count > 0)
            {
                writer.WriteParagraph("**Ports:**");
                WritePortsTable(writer, c.Ports);
            }
        }
    }
}
