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
    ///     The operator symbols an operator function name can end in, longest first so a prefix such as <c>&lt;</c>
    ///     never hides <c>&lt;&lt;=</c>.
    /// </summary>
    private static readonly string[] OperatorSymbols =
    [
        "->*", "<=>", "<<=", ">>=",
        "()", "[]", "->", "<<", ">>", "<=", ">=", "==", "!=", "&&", "||", "++", "--",
        "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=",
        "+", "-", "*", "/", "%", "^", "&", "|", "~", "!", "=", "<", ">", ",",
    ];

    /// <summary>The fundamental type and cv keywords a conversion type may hold any number of.</summary>
    private static readonly HashSet<string> ConversionTypeKeywords = new(StringComparer.Ordinal)
    {
        "const", "volatile", "signed", "unsigned", "short", "long", "int", "char", "bool", "float", "double",
        "void", "wchar_t", "char8_t", "char16_t", "char32_t",
    };

    /// <summary>
    ///     Writes the documentation of a declaration in the fixed order of both formats: the summary (or the
    ///     no-description placeholder), the details, the labeled sections (<c>&gt; **Label:** text</c>, in source
    ///     order), the deprecation note, each code example in source order, the template parameters, the parameters and returns of a function, the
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
    ///         Doc text is Markdown, already escaped by the parser outside code spans, and is written as it is; a
    ///         parameters table gets a Direction column when a <c>@param</c> entry has a direction. Code-derived
    ///         text goes through <see cref="MarkdownEscaper"/>: parameter names and return values are escaped,
    ///         types (parameter, return, and exception types) go through <see cref="CppDocLayout.RenderType"/>, and
    ///         see-also references that are C++ names are written as code spans. A function that returns a value and
    ///         is not a constructor always gets a returns entry: its <c>@return</c> text, else its rendered return type.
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

        if (BuildDeprecationNote(doc, layout.Deprecation) is { } note)
        {
            writer.WriteParagraph(note);
        }

        foreach (var example in doc?.Examples ?? [])
        {
            writer.WriteCodeBlock(example.Language, example.Code);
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

    /// <summary>
    ///     Builds the deprecation note of a declaration with a <c>deprecated</c> attribute:
    ///     <c>&gt; **Deprecated:** message</c>, or <c>&gt; **Deprecated**</c> when the attribute has no message.
    /// </summary>
    /// <remarks>
    ///     The note is left out when the comment already has a <c>@deprecated</c> section, which says more than the
    ///     attribute. The message is code-derived text, so it is escaped.
    /// </remarks>
    /// <param name="doc">The doc comment, or <see langword="null"/>.</param>
    /// <param name="deprecation">The attribute's message, empty without one, or <see langword="null"/> without the attribute.</param>
    /// <returns>The note, or <see langword="null"/> when none is written.</returns>
    internal static string? BuildDeprecationNote(CppDocComment? doc, string? deprecation)
    {
        if (deprecation == null || (doc?.Sections.Any(section => section.Label == DeprecatedSectionLabel) ?? false))
        {
            return null;
        }

        return deprecation.Length > 0
            ? $"> **{DeprecatedSectionLabel}:** {MarkdownEscaper.Escape(deprecation)}"
            : $"> **{DeprecatedSectionLabel}**";
    }

    /// <summary>The label of the deprecation note, the same as that of a <c>@deprecated</c> section.</summary>
    private const string DeprecatedSectionLabel = "Deprecated";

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

        // The Direction column appears only when the comment gives a parameter a direction (@param[in])
        var paramDocs = function.Parameters
            .Select(p => doc?.Params.FirstOrDefault(d => string.Equals(d.Name, p.Name, StringComparison.Ordinal)))
            .ToList();
        var hasDirection = paramDocs.Exists(d => d?.Direction != null);
        var rows = function.Parameters
            .Select((p, index) => BuildParameterRow(p, paramDocs[index], hasDirection, layout))
            .ToList();
        string[] headers = hasDirection
            ? ["Parameter", "Type", "Direction", DescriptionColumnHeader]
            : ["Parameter", "Type", DescriptionColumnHeader];
        writer.WriteTable(headers, rows);
    }

    /// <summary>Builds the row of a parameter in the parameters table.</summary>
    /// <param name="parameter">The parameter.</param>
    /// <param name="paramDoc">The parameter's <c>@param</c> entry, or <see langword="null"/>.</param>
    /// <param name="hasDirection">Whether the table has a Direction column.</param>
    /// <param name="layout">The layout, whose type renderer renders the type.</param>
    /// <returns>The cells: name, type, the direction when the table has the column, and description.</returns>
    private static string[] BuildParameterRow(CppParameter parameter, CppParamDoc? paramDoc, bool hasDirection, CppDocLayout layout)
    {
        var name = MarkdownEscaper.Escape(parameter.Name);
        var type = layout.RenderType(parameter.TypeName);
        var description = paramDoc?.Description ?? NoDescriptionPlaceholder;
        return hasDirection ? [name, type, FormatDirection(paramDoc?.Direction), description] : [name, type, description];
    }

    /// <summary>Formats a parameter direction for the Direction column: <c>in</c>, <c>out</c>, <c>in, out</c>, or empty.</summary>
    /// <param name="direction">The direction as clang reports it (<c>in,out</c>), or <see langword="null"/> when none is written.</param>
    /// <returns>The cell text.</returns>
    private static string FormatDirection(string? direction) =>
        direction?.Replace(",", ", ", StringComparison.Ordinal) ?? string.Empty;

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
    ///     Formats one see-also reference: a comma-separated list of C++ names is written as code spans, anything
    ///     else as the doc Markdown it is.
    /// </summary>
    /// <remarks>
    ///     A name is what Doxygen accepts as a reference: an optionally global-qualified chain of components joined
    ///     by <c>::</c> or Doxygen's <c>#</c> (<c>parse</c>, <c>ns::Widget::resize()</c>, <c>Widget#size</c>), where a
    ///     component is an identifier, a destructor name, an identifier with template arguments
    ///     (<c>std::vector&lt;int&gt;</c>), or an operator function name (<c>operator&lt;&lt;</c>, <c>operator()</c>,
    ///     <c>operator[]</c>, <c>operator new[]</c>, <c>operator bool</c>, <c>operator const char *</c>), optionally
    ///     followed by a parameter list (nesting allowed) and its <c>const</c>, <c>volatile</c>, <c>&amp;</c>,
    ///     <c>&amp;&amp;</c>, and <c>noexcept</c> qualifiers. The list is split only at the commas between names, so
    ///     the commas of <c>std::map&lt;int, char&gt;</c>, <c>get(int, char)</c>, and <c>operator,</c> stay in their
    ///     name.
    /// </remarks>
    /// <param name="text">The reference text.</param>
    /// <returns>The Markdown of the reference.</returns>
    private static string FormatSeeAlso(string text)
    {
        // The doc text is escaped; a name is read from the text as written and shown as code
        var names = ReadCppNameList(CppAst.ClangAstParser.UnescapeMarkdown(text));
        return names != null
            ? string.Join(", ", names.Select(MarkdownEscaper.CodeSpan))
            : text;
    }

    /// <summary>Reads a see-also text as a list of C++ names separated by commas.</summary>
    /// <param name="text">The reference text.</param>
    /// <returns>The trimmed names, or <see langword="null"/> when the text is not wholly such a list.</returns>
    private static List<string>? ReadCppNameList(string text)
    {
        var names = new List<string>();
        var position = 0;
        while (true)
        {
            var start = SkipSpaces(text, position);
            var end = ReadCppName(text, start);
            if (end < 0)
            {
                return null;
            }

            names.Add(text[start..end]);
            position = SkipSpaces(text, end);
            if (position == text.Length)
            {
                return names;
            }

            if (text[position] != ',')
            {
                return null;
            }

            position++;
        }
    }

    /// <summary>
    ///     Reads a C++ name a see-also reference can name, starting at an offset: the components, the parameter list,
    ///     and its qualifiers.
    /// </summary>
    /// <param name="text">The reference text.</param>
    /// <param name="start">The offset of the name.</param>
    /// <returns>The offset after the name, or -1 when no name starts at <paramref name="start"/>.</returns>
    private static int ReadCppName(string text, int start)
    {
        // The components, optionally after a global qualifier; an operator function name is the last one
        var position = text.AsSpan(start).StartsWith("::") ? start + 2 : start;
        while (true)
        {
            position = ReadNameComponent(text, position, out var isOperator);
            if (position < 0)
            {
                return -1;
            }

            if (isOperator || !TrySkipScopeSeparator(text, ref position))
            {
                break;
            }
        }

        // The optional parameter list and its qualifiers
        if (position < text.Length && text[position] == '(')
        {
            var close = CppSpellingScanner.FindMatchingParenthesis(text, position);
            if (close < 0)
            {
                return -1;
            }

            position = SkipFunctionQualifiers(text, close + 1);
        }

        return position;
    }

    /// <summary>Steps over the <c>::</c> or <c>#</c> that joins two components of a name.</summary>
    /// <param name="text">The reference text.</param>
    /// <param name="position">The offset after a component; moved past the separator when there is one.</param>
    /// <returns><see langword="true"/> when a separator was stepped over.</returns>
    private static bool TrySkipScopeSeparator(string text, ref int position)
    {
        if (text.AsSpan(position).StartsWith("::"))
        {
            position += 2;
            return true;
        }

        if (position < text.Length && text[position] == '#')
        {
            position++;
            return true;
        }

        return false;
    }

    /// <summary>
    ///     Reads one component of a name: an identifier or destructor name with optional template arguments, or an
    ///     operator function name.
    /// </summary>
    /// <param name="text">The reference text.</param>
    /// <param name="start">The offset of the component.</param>
    /// <param name="isOperator">Set when the component is an operator function name.</param>
    /// <returns>The offset after the component, or -1 when no component starts at <paramref name="start"/>.</returns>
    private static int ReadNameComponent(string text, int start, out bool isOperator)
    {
        isOperator = false;
        var position = start < text.Length && text[start] == '~' ? start + 1 : start;
        var end = ReadIdentifier(text, position);
        if (end < 0)
        {
            return -1;
        }

        if (position == start && string.Equals(text[position..end], "operator", StringComparison.Ordinal))
        {
            isOperator = true;
            return ReadOperatorFunctionId(text, end);
        }

        // Template arguments, written without a space before them, are part of the component
        return end < text.Length && text[end] == '<' ? SkipClosedTemplateArguments(text, end) : end;
    }

    /// <summary>Steps over a template-argument list that is closed.</summary>
    /// <param name="text">The reference text.</param>
    /// <param name="open">The offset of the opening <c>&lt;</c>.</param>
    /// <returns>The offset after the closing <c>&gt;</c>, or -1 when the list is empty or not closed.</returns>
    private static int SkipClosedTemplateArguments(string text, int open)
    {
        var close = CppSpellingScanner.SkipTemplateArguments(text, open);
        return close > open + 1 && text[close - 1] == '>' ? close : -1;
    }

    /// <summary>
    ///     Steps over the rest of a type name after its first identifier: template arguments and further
    ///     <c>::</c>-joined identifiers (<c>std::basic_string&lt;char&gt;</c>).
    /// </summary>
    /// <param name="text">The reference text.</param>
    /// <param name="start">The offset just after the first identifier.</param>
    /// <returns>The offset after the type name, or -1 when a template-argument list or a component is malformed.</returns>
    private static int ReadTypeNameRest(string text, int start)
    {
        var position = start;
        while (position >= 0 && position < text.Length)
        {
            if (text[position] == '<')
            {
                position = SkipClosedTemplateArguments(text, position);
            }
            else if (text.AsSpan(position).StartsWith("::"))
            {
                position = ReadIdentifier(text, position + 2);
            }
            else
            {
                break;
            }
        }

        return position;
    }

    /// <summary>
    ///     Reads what follows the keyword <c>operator</c> of an operator function name: an operator symbol, a
    ///     <c>new</c> or <c>delete</c> (optionally <c>[]</c>), <c>co_await</c>, a literal-operator suffix
    ///     (<c>""_km</c>), or a conversion type (<c>bool</c>, <c>const char *</c>).
    /// </summary>
    /// <param name="text">The reference text.</param>
    /// <param name="start">The offset just after the keyword.</param>
    /// <returns>The offset after the operator function name, or -1 when none follows the keyword.</returns>
    private static int ReadOperatorFunctionId(string text, int start)
    {
        var position = SkipSpaces(text, start);

        // An operator symbol, longest first so '<<=' is not read as '<'
        var symbol = Array.Find(OperatorSymbols, s => text.AsSpan(position).StartsWith(s));
        if (symbol != null)
        {
            return position + symbol.Length;
        }

        // A literal operator: operator""_km or operator"" _km
        if (text.AsSpan(position).StartsWith("\"\""))
        {
            return ReadIdentifier(text, SkipSpaces(text, position + 2));
        }

        // An allocation function, co_await, or a conversion type
        var end = ReadIdentifier(text, position);
        if (end < 0)
        {
            return -1;
        }

        var word = text[position..end];
        if (word is "new" or "delete")
        {
            var brackets = SkipSpaces(text, end);
            return text.AsSpan(brackets).StartsWith("[]") ? brackets + 2 : end;
        }

        return word == "co_await" ? end : ReadConversionType(text, position);
    }

    /// <summary>
    ///     Reads the type of a conversion function name: words such as <c>const</c>, <c>unsigned</c>, and a type
    ///     name (with <c>::</c> and template arguments), then pointer and reference declarators.
    /// </summary>
    /// <remarks>
    ///     At most one word may be other than a fundamental type or cv keyword, so prose after a conversion function
    ///     name (<c>operator bool is used</c>) is not read as part of its type.
    /// </remarks>
    /// <param name="text">The reference text.</param>
    /// <param name="start">The offset of the first word.</param>
    /// <returns>The offset after the type, or -1 when no type starts at <paramref name="start"/>.</returns>
    private static int ReadConversionType(string text, int start)
    {
        var end = -1;
        var position = start;
        var hasTypeName = false;
        while (true)
        {
            var wordEnd = ReadIdentifier(text, position);
            if (wordEnd < 0)
            {
                break;
            }

            var word = text[position..wordEnd];
            var isKeyword = ConversionTypeKeywords.Contains(word);
            if (!isKeyword && hasTypeName)
            {
                break;
            }

            // A type name may be qualified and have template arguments
            if (!isKeyword)
            {
                wordEnd = ReadTypeNameRest(text, wordEnd);
                if (wordEnd < 0)
                {
                    return -1;
                }
            }

            hasTypeName |= !isKeyword;
            end = wordEnd;
            position = SkipSpaces(text, wordEnd);
        }

        if (end < 0)
        {
            return -1;
        }

        // Pointer and reference declarators, with or without spaces before them
        position = SkipSpaces(text, end);
        while (position < text.Length && text[position] is '*' or '&')
        {
            end = position + 1;
            position = SkipSpaces(text, end);
        }

        return end;
    }

    /// <summary>
    ///     Steps over the qualifiers after a parameter list: <c>const</c>, <c>volatile</c>, <c>&amp;</c>,
    ///     <c>&amp;&amp;</c>, and <c>noexcept</c>.
    /// </summary>
    /// <param name="text">The reference text.</param>
    /// <param name="start">The offset just after the parameter list.</param>
    /// <returns>The offset after the last qualifier, or <paramref name="start"/> when there is none.</returns>
    private static int SkipFunctionQualifiers(string text, int start)
    {
        var end = start;
        while (true)
        {
            var position = SkipSpaces(text, end);
            if (position < text.Length && text[position] == '&')
            {
                end = text.AsSpan(position).StartsWith("&&") ? position + 2 : position + 1;
                continue;
            }

            var wordEnd = ReadIdentifier(text, position);
            if (wordEnd < 0 || text[position..wordEnd] is not ("const" or "volatile" or "noexcept"))
            {
                return end;
            }

            end = wordEnd;
        }
    }

    /// <summary>Reads an identifier: a letter or underscore, then letters, digits, and underscores.</summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The offset of the identifier.</param>
    /// <returns>The offset after the identifier, or -1 when none starts at <paramref name="start"/>.</returns>
    private static int ReadIdentifier(string text, int start)
    {
        if (start >= text.Length || !(char.IsAsciiLetter(text[start]) || text[start] == '_'))
        {
            return -1;
        }

        var end = start + 1;
        while (end < text.Length && (char.IsAsciiLetterOrDigit(text[end]) || text[end] == '_'))
        {
            end++;
        }

        return end;
    }

    /// <summary>Returns the offset of the first character at or after an offset that is not a space or tab.</summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The offset to start at.</param>
    /// <returns>The offset, or the length of the text.</returns>
    private static int SkipSpaces(string text, int start)
    {
        var position = start;
        while (position < text.Length && text[position] is ' ' or '\t')
        {
            position++;
        }

        return position;
    }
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

    /// <summary>
    ///     Gets the message of the declaration's <c>deprecated</c> attribute, empty when the attribute has none, or
    ///     <see langword="null"/> when the declaration has no such attribute; written as a deprecation note.
    /// </summary>
    public string? Deprecation { get; init; }
}
