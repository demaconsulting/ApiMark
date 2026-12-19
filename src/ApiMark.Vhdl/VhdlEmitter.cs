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
    ///     definitions containing backticks render literally.
    /// </remarks>
    /// <param name="arch">The architecture declaration.</param>
    /// <returns>The Markdown list, or null when the architecture has no documented internals.</returns>
    internal static string? FormatArchitectureInternals(VhdlArchitectureDecl arch)
    {
        var lines = new List<string>();
        lines.AddRange(arch.Types
            .Where(t => GetSummary(t.Doc) != null)
            .Select(t => $"- **{MarkdownEscaper.Escape(t.Name)}** (type {MarkdownEscaper.CodeSpan(CollapseWhitespace(t.Definition))}): {t.Doc!.Summary}"));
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
}
