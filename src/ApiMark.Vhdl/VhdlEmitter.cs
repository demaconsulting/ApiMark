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

}
