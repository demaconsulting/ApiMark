using System.Text.RegularExpressions;
using ApiMark.Core;
using ApiMark.Cpp.CppAst;

namespace ApiMark.Cpp;

/// <summary>
///     The shared doc-comment rendering of both output formats.
/// </summary>
/// <remarks>
///     Every page, section, and compact member of the gradual-disclosure and single-file formats writes the
///     documentation of its declaration through <see cref="WriteDocumentation"/>, so both formats show the same
///     content in the same order and cannot drift apart. Only the layout differs (see <see cref="CppDocLayout"/>).
/// </remarks>
internal sealed partial class CppEmitter
{
    /// <summary>Label of the returns section and line.</summary>
    private const string ReturnsLabel = "Returns";

    /// <summary>
    ///     Writes the documentation of a declaration in the fixed order of both formats: the summary (or the
    ///     no-description placeholder), the details, the labeled sections (<c>&gt; **Label:** text</c>, in source
    ///     order), the code example, the template parameters, the parameters and returns of a function, the
    ///     return values, the exceptions, and the see-also references.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         With a section heading level above 0 (gradual-disclosure pages), the template parameters,
    ///         parameters, returns, return values, exceptions, and see-also references each get a heading at that
    ///         level; the returns text is a paragraph and the see-also references a bullet list. With level 0
    ///         (single-file sections and compact members) no heading is written: tables are headed by their
    ///         column names, the returns text is a <c>**Returns:**</c> line, and the see-also references a
    ///         <c>**See also:**</c> line.
    ///     </para>
    ///     <para>
    ///         Doc text is Markdown and is written as it is. Code-derived text goes through
    ///         <see cref="MarkdownEscaper"/>: parameter names and return values are escaped, types (parameter,
    ///         return, and exception types) go through <see cref="CppDocLayout.RenderType"/>, and see-also
    ///         references that are C++ names are written as code spans. A function that returns a value and is not
    ///         a constructor always gets a returns entry: its <c>@return</c> text, else its rendered return type.
    ///         Stateless and thread-safe as long as the writer and the type renderer are.
    ///     </para>
    /// </remarks>
    /// <param name="writer">The Markdown writer of the current page or section.</param>
    /// <param name="doc">The doc comment, or <see langword="null"/> when the declaration has none.</param>
    /// <param name="layout">The layout and the declaration-specific parts (template parameters, function).</param>
    internal static void WriteDocumentation(IMarkdownWriter writer, CppDocComment? doc, CppDocLayout layout)
    {
        // The summary, or the placeholder that marks an undocumented declaration
        if (!string.IsNullOrEmpty(doc?.Summary))
        {
            writer.WriteParagraph(doc.Summary);
        }
        else if (layout.WritePlaceholder)
        {
            writer.WriteParagraph(NoDescriptionPlaceholder);
        }

        // The prose of the comment: details, labeled sections, and the example
        if (!string.IsNullOrEmpty(doc?.Details))
        {
            writer.WriteParagraph(doc.Details);
        }

        foreach (var section in doc?.Sections ?? [])
        {
            writer.WriteParagraph(section.Text.Length > 0
                ? $"> **{section.Label}:** {section.Text}"
                : $"> **{section.Label}**");
        }

        if (!string.IsNullOrEmpty(doc?.Example))
        {
            writer.WriteCodeBlock(doc.ExampleLanguage, doc.Example);
        }

        // The tables and references of the declaration
        WriteTemplateParametersSection(writer, layout.SectionHeadingLevel, layout.TemplateParams, doc);
        if (layout.Function is { } function)
        {
            WriteParameters(writer, function, doc, layout);
            WriteReturns(writer, function, doc, layout);
        }

        WriteNamedEntries(writer, layout.SectionHeadingLevel, "Return Values", "Return Value", "Value", doc?.ReturnValues, MarkdownEscaper.Escape);
        WriteNamedEntries(writer, layout.SectionHeadingLevel, "Exceptions", "Exception", "Exception", doc?.Exceptions, layout.RenderType);
        WriteSeeAlso(writer, layout.SectionHeadingLevel, doc?.SeeAlso);
    }

    /// <summary>Writes the parameters table of a function with at least one parameter.</summary>
    /// <param name="writer">The Markdown writer.</param>
    /// <param name="function">The function.</param>
    /// <param name="doc">The doc comment holding the <c>@param</c> descriptions, or <see langword="null"/>.</param>
    /// <param name="layout">The layout.</param>
    private static void WriteParameters(IMarkdownWriter writer, CppFunction function, CppDocComment? doc, CppDocLayout layout)
    {
        if (function.Parameters.Count == 0)
        {
            return;
        }

        if (layout.SectionHeadingLevel > 0)
        {
            writer.WriteHeading(layout.SectionHeadingLevel, "Parameters");
        }

        var rows = function.Parameters.Select(p => new[]
        {
            MarkdownEscaper.Escape(p.Name),
            layout.RenderType(p.TypeName),
            doc?.Params.FirstOrDefault(d => string.Equals(d.Name, p.Name, StringComparison.Ordinal))?.Description
                ?? NoDescriptionPlaceholder,
        }).ToList();
        writer.WriteTable(["Parameter", "Type", DescriptionColumnHeader], rows);
    }

    /// <summary>
    ///     Writes the returns entry of a function that returns a value and is not a constructor: the
    ///     <c>@return</c> text, else the rendered return type.
    /// </summary>
    /// <remarks>The return type is rendered even when the text is shown, so a linking renderer tracks its type.</remarks>
    /// <param name="writer">The Markdown writer.</param>
    /// <param name="function">The function.</param>
    /// <param name="doc">The doc comment, or <see langword="null"/>.</param>
    /// <param name="layout">The layout.</param>
    private static void WriteReturns(IMarkdownWriter writer, CppFunction function, CppDocComment? doc, CppDocLayout layout)
    {
        if (function.IsConstructor || string.Equals(SimplifyTypeName(function.ReturnTypeName), "void", StringComparison.Ordinal))
        {
            return;
        }

        var renderedType = layout.RenderType(function.ReturnTypeName);
        var text = !string.IsNullOrEmpty(doc?.Returns) ? doc.Returns : renderedType;
        if (layout.SectionHeadingLevel > 0)
        {
            writer.WriteHeading(layout.SectionHeadingLevel, ReturnsLabel);
            writer.WriteParagraph(text);
        }
        else
        {
            writer.WriteParagraph($"**{ReturnsLabel}:** {text}");
        }
    }

    /// <summary>
    ///     Writes a two-column table of named doc entries, such as the <c>@retval</c> values or the
    ///     <c>@throws</c> exception types, when there is at least one.
    /// </summary>
    /// <param name="writer">The Markdown writer.</param>
    /// <param name="headingLevel">The section heading level, or 0 for no heading.</param>
    /// <param name="heading">The section heading.</param>
    /// <param name="inlineColumn">The name column header without a heading (level 0).</param>
    /// <param name="column">The name column header under a heading.</param>
    /// <param name="entries">The entries, or <see langword="null"/>.</param>
    /// <param name="renderName">Renders an entry name (code-derived text) as Markdown.</param>
    private static void WriteNamedEntries(
        IMarkdownWriter writer,
        int headingLevel,
        string heading,
        string inlineColumn,
        string column,
        IReadOnlyList<CppParamDoc>? entries,
        Func<string, string> renderName)
    {
        if (entries == null || entries.Count == 0)
        {
            return;
        }

        if (headingLevel > 0)
        {
            writer.WriteHeading(headingLevel, heading);
        }

        var rows = entries.Select(e => new[]
        {
            renderName(e.Name),
            e.Description.Length > 0 ? e.Description : NoDescriptionPlaceholder,
        }).ToList();
        writer.WriteTable([headingLevel > 0 ? column : inlineColumn, DescriptionColumnHeader], rows);
    }

    /// <summary>
    ///     Writes the see-also references: a bullet list under a heading, or one <c>**See also:**</c> line.
    /// </summary>
    /// <param name="writer">The Markdown writer.</param>
    /// <param name="headingLevel">The section heading level, or 0 for no heading.</param>
    /// <param name="seeAlso">The reference texts, or <see langword="null"/>.</param>
    private static void WriteSeeAlso(IMarkdownWriter writer, int headingLevel, IReadOnlyList<string>? seeAlso)
    {
        if (seeAlso == null || seeAlso.Count == 0)
        {
            return;
        }

        var items = seeAlso.Select(FormatSeeAlso).ToList();
        if (headingLevel > 0)
        {
            writer.WriteHeading(headingLevel, "See Also");
            writer.WriteParagraph(string.Join("\n", items.Select(item => $"- {item}")));
        }
        else
        {
            writer.WriteParagraph($"**See also:** {string.Join(", ", items)}");
        }
    }

    /// <summary>
    ///     Formats one see-also reference: a comma-separated list of C++ names (<c>parse</c>,
    ///     <c>ns::Widget::resize()</c>, <c>Widget#size</c>) is written as code spans, anything else as the doc
    ///     Markdown it is.
    /// </summary>
    /// <param name="text">The reference text.</param>
    /// <returns>The Markdown of the reference.</returns>
    private static string FormatSeeAlso(string text)
    {
        var names = text.Split(',', StringSplitOptions.TrimEntries);
        return names.All(name => CppNameReferenceRegex().IsMatch(name))
            ? string.Join(", ", names.Select(MarkdownEscaper.CodeSpan))
            : text;
    }

    /// <summary>
    ///     Matches a C++ name a see-also reference can name: optionally global-qualified identifiers joined by
    ///     <c>::</c> or Doxygen's <c>#</c>, each optionally a destructor name, optionally followed by one
    ///     parameter list without nested parentheses.
    /// </summary>
    /// <returns>The compiled regular expression.</returns>
    [GeneratedRegex(@"^(?:::)?~?[A-Za-z_]\w*(?:(?:::|#)~?[A-Za-z_]\w*)*(?:\([^()\r\n]*\))?$")]
    private static partial Regex CppNameReferenceRegex();
}

/// <summary>
///     The layout <see cref="CppEmitter.WriteDocumentation"/> writes a doc comment in, and the parts of the
///     declaration it documents beyond the comment.
/// </summary>
/// <param name="SectionHeadingLevel">
///     The heading level of the template parameters, parameters, returns, return values, exceptions, and
///     see-also sections (gradual-disclosure pages), or 0 to write them without headings (single-file sections
///     and compact members).
/// </param>
/// <param name="RenderType">
///     Renders a C++ type (a parameter, return, or exception type) as Markdown: linked on gradual-disclosure
///     pages, escaped in the single file. Applied to the type as recorded, before simplification.
/// </param>
internal sealed record CppDocLayout(int SectionHeadingLevel, Func<string, string> RenderType)
{
    /// <summary>Gets the template parameters of a templated declaration; empty when it has none.</summary>
    public IReadOnlyList<CppTemplateParam> TemplateParams { get; init; } = [];

    /// <summary>Gets the function whose parameters and returns are written, or <see langword="null"/> for other declarations.</summary>
    public CppFunction? Function { get; init; }

    /// <summary>
    ///     Gets a value indicating whether the no-description placeholder is written when the comment has no
    ///     summary; <see langword="false"/> for a namespace, whose comment is optional.
    /// </summary>
    public bool WritePlaceholder { get; init; } = true;
}
