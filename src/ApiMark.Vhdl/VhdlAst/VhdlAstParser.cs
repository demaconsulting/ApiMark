// Copyright (c) DEMA Consulting
// SPDX-License-Identifier: MIT

using System.Text;
using System.Text.RegularExpressions;
using Antlr4.Runtime;
using Antlr4.Runtime.Misc;
using ApiMark.Vhdl.VhdlAst.Grammar;

namespace ApiMark.Vhdl.VhdlAst;

/// <summary>
///     Parses a VHDL source file into a <see cref="VhdlFileModel"/> using ApiMark's VHDL lexer, body
///     skipper, and declaration grammar.
/// </summary>
internal static partial class VhdlAstParser
{
    /// <summary>
    ///     The maximum number of errors kept and listed in a parse-error message, by this class and by
    ///     <see cref="VhdlBodySkipper"/>; further errors are only counted, so that a file with an error at
    ///     almost every character cannot produce an unbounded error list or message.
    /// </summary>
    internal const int MaxReportedErrors = 100;

    /// <summary>Matches an inline Doxygen emphasis command (<c>@b</c>, <c>\em</c>, ...) and its one-word argument.</summary>
    /// <returns>The compiled regular expression.</returns>
    [GeneratedRegex(@"(?<![\w\\@])[@\\](b|em|e|a|c|p)[ \t]+(\S+)")]
    private static partial Regex InlineDoxygenRegex();

    /// <summary>Matches a Markdown inline code span (kept intact during conversion).</summary>
    /// <returns>The compiled regular expression.</returns>
    [GeneratedRegex(@"(`[^`]*`)")]
    private static partial Regex CodeSpanRegex();

    /// <summary>
    ///     Converts inline Doxygen emphasis commands in <paramref name="text"/> to Markdown:
    ///     <c>@b</c> to bold, <c>@em</c>/<c>@e</c>/<c>@a</c> to italic and <c>@c</c>/<c>@p</c> to
    ///     inline code. Existing backtick code spans are left untouched, and trailing punctuation of
    ///     the argument stays outside the markers.
    /// </summary>
    /// <param name="text">The documentation text.</param>
    /// <returns>The converted text.</returns>
    private static string ConvertInlineDoxygen(string text)
    {
        var segments = CodeSpanRegex().Split(text);
        var builder = new StringBuilder();
        for (var i = 0; i < segments.Length; i++)
        {
            builder.Append(i % 2 == 1 ? segments[i] : InlineDoxygenRegex().Replace(segments[i], EvaluateInlineDoxygen));
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Matches a line that consists solely of a bold or emphasis label (<c>**Label**</c>, <c>__Label__</c>,
    ///     <c>*Label*</c> or <c>_Label_</c>), optionally ending with a colon inside or outside the markers.
    /// </summary>
    /// <returns>The compiled regular expression.</returns>
    [GeneratedRegex(@"^(?:\*\*[^*\s](?:[^*]*[^*\s])?\*\*|__[^_\s](?:[^_]*[^_\s])?__|\*[^*\s](?:[^*]*[^*\s])?\*|_[^_\s](?:[^_]*[^_\s])?_):?$")]
    private static partial Regex EmphasisLabelRegex();

    /// <summary>
    ///     Matches a Markdown list item line: optional indentation, a bullet (<c>-</c>, <c>*</c>, <c>+</c>)
    ///     or an ordered marker (<c>1.</c>, <c>1)</c>), whitespace and then item text.
    /// </summary>
    /// <returns>The compiled regular expression.</returns>
    [GeneratedRegex(@"^\s*(?:[-*+]|\d{1,9}[.)])\s+\S")]
    private static partial Regex ListItemRegex();

    /// <summary>
    ///     Converts inline Doxygen commands line by line, leaving lines inside fenced code blocks untouched.
    /// </summary>
    /// <remarks>
    ///     Outside fenced code blocks, a line consisting solely of a bold or emphasis label is its own paragraph
    ///     rather than running into the text around it under Markdown soft-break rules: a blank line is inserted
    ///     before it when it directly follows a non-blank line outside a list, and after it when it is directly
    ///     followed by a non-blank line. Likewise, a blank line is
    ///     inserted before a list item that directly follows a non-blank text line outside a list, so the
    ///     list starts as its own block instead of being joined onto the preceding paragraph.
    /// </remarks>
    /// <param name="lines">The documentation lines.</param>
    /// <returns>The converted lines joined with newlines.</returns>
    private static string ConvertInlineDoxygenLines(IEnumerable<string> lines)
    {
        var inFence = false;
        var inList = false;
        var result = new List<string>();
        var source = lines.ToList();
        for (var index = 0; index < source.Count; index++)
        {
            var line = source[index];
            var trimmed = line.Trim();
            var codeMatch = CodeStartRegex().Match(trimmed);
            if (!inFence && codeMatch.Success)
            {
                // Doxygen @code / @code{.lang} opens a fenced block; default to vhdl
                inFence = true;
                inList = false;
                result.Add($"```{SanitizeCodeLanguage(codeMatch.Groups[1].Value)}");
            }
            else if (inFence && (trimmed == "@endcode" || trimmed == "\\endcode"))
            {
                inFence = false;
                result.Add("```");
            }
            else if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                // A bare opening fence gets the default language; closing fences and fences
                // that already carry an info string are kept as written.
                result.Add(!inFence && trimmed == "```" ? "```vhdl" : line);
                inFence = !inFence;
                inList = false;
            }
            else if (inFence)
            {
                result.Add(line);
            }
            else
            {
                var converted = ConvertInlineDoxygen(line);
                if (string.IsNullOrWhiteSpace(converted))
                {
                    // A blank line ends the current list
                    inList = false;
                }
                else if (ListItemRegex().IsMatch(converted))
                {
                    // A list directly after a text line needs a blank line to start its own block
                    if (!inList && result.Count > 0 && !string.IsNullOrWhiteSpace(result[^1]))
                    {
                        result.Add(string.Empty);
                    }

                    inList = true;
                }

                var isLabel = EmphasisLabelRegex().IsMatch(converted.Trim());

                // A label line directly after a non-blank line outside a list starts its own paragraph
                if (isLabel && !inList && result.Count > 0 && !string.IsNullOrWhiteSpace(result[^1]))
                {
                    result.Add(string.Empty);
                }

                result.Add(converted);

                // A label line directly followed by text becomes its own paragraph
                if (isLabel
                    && index + 1 < source.Count
                    && !string.IsNullOrWhiteSpace(source[index + 1]))
                {
                    result.Add(string.Empty);
                }
            }
        }

        return string.Join("\n", result);
    }

    /// <summary>Matches a Doxygen <c>@code</c> line with an optional <c>{.lang}</c> hint.</summary>
    [GeneratedRegex(@"^[@\\]code(?:\{\s*\.?([^\s{}]*)\s*\})?$")]
    private static partial Regex CodeStartRegex();

    /// <summary>Sanitizes a fenced-code language hint (letters, digits, <c>+#-_</c>); falls back to <c>vhdl</c>.</summary>
    /// <param name="lang">The raw hint.</param>
    /// <returns>The safe language identifier.</returns>
    private static string SanitizeCodeLanguage(string lang) =>
        lang.Length > 0 && lang.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '+' or '#' or '-')
            ? lang
            : "vhdl";

    /// <summary>Regex evaluator that renders a single matched inline command as Markdown.</summary>
    /// <param name="match">The regex match.</param>
    /// <returns>The Markdown replacement.</returns>
    private static string EvaluateInlineDoxygen(Match match)
    {
        var marker = match.Groups[1].Value switch
        {
            "b" => "**",
            "c" or "p" => "`",
            _ => "*"
        };
        var word = match.Groups[2].Value;
        var core = word.TrimEnd(',', '.', ';', ':', '!', '?', ')');
        if (core.Length == 0 || (marker == "`" && core.Contains('`')))
        {
            return match.Value;
        }

        return marker + core + marker + word[core.Length..];
    }

    /// <summary>
    ///     Parses the text of the specified VHDL file and returns a <see cref="VhdlFileModel"/> containing
    ///     all entity, architecture, and package declarations found.
    /// </summary>
    /// <remarks>
    ///     The text is parsed in three steps: <see cref="VhdlLexer"/> splits it into tokens,
    ///     <see cref="VhdlBodySkipper"/> collapses every design-unit body into one token, and the generated
    ///     <see cref="VhdlDeclParser"/> parses the remaining design-unit headers, entity generic and port
    ///     clauses, and package declarations. Statements inside bodies are not checked; only their
    ///     structure (matching <c>end</c> clauses) and their characters are. The type, subtype, constant and
    ///     signal declarations that the body skipper locates directly in an architecture's declarative part
    ///     are then parsed one at a time; a declaration the grammar does not accept is left out without an
    ///     error, because architecture bodies are not validated. The parser is not run when
    ///     the body skipper reports an error, and <see cref="VhdlDeclParserBase"/> cancels the parse when
    ///     rules nest deeper than <see cref="VhdlDeclParserBase.MaxRuleDepth"/>, so deeply nested input is
    ///     reported as an error and can never overflow the call stack.
    /// </remarks>
    /// <param name="filePath">
    ///     Absolute path of the .vhd source file; used only to name the file in error messages and in the
    ///     returned model, never read.
    /// </param>
    /// <param name="sourceText">The text of the file, already read by the caller. Must not be null.</param>
    /// <returns>A <see cref="VhdlFileModel"/> with all declarations and associated doc comments.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="filePath"/> or <paramref name="sourceText"/> is null.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the file has a syntax error in the declaration structure of a part that is parsed, an
    ///     invalid character or an unterminated block comment, a design unit that is not closed, parentheses
    ///     nested deeper than <see cref="VhdlBodySkipper.MaxParenthesisDepth"/> levels outside a body, or
    ///     declarations nested deeper than the parser's limit; the message lists the first
    ///     <see cref="MaxReportedErrors"/> errors in the order found, followed by the number of errors not
    ///     listed.
    /// </exception>
    internal static VhdlFileModel Parse(string filePath, string sourceText)
    {
        // The caller reads the file (through the scope that decides which files may be read), so the
        // parser never touches the file system
        ArgumentNullException.ThrowIfNull(filePath);
        ArgumentNullException.ThrowIfNull(sourceText);

        // Normalize all line-ending conventions (CRLF, LF, CR) to LF so that
        // line-index lookups in VhdlVisitor are consistent regardless of the
        // file's original encoding
        var lines = sourceText.ReplaceLineEndings("\n").Split('\n');

        // Collect errors from every stage so that they are thrown as one exception rather than
        // written to Console.Error by the default ANTLR listeners
        var errorListener = new CollectingErrorListener();

        // Lex the whole file. AntlrInputStream indexes UTF-16 code units, which matches the string
        // slicing done by GetSourceRange
        var lexer = new VhdlLexer(new AntlrInputStream(sourceText));
        lexer.RemoveErrorListeners();
        lexer.AddErrorListener(errorListener);
        var tokens = lexer.GetAllTokens();

        // Keep the lexer's own end-of-file token so that errors at the end of the file show it as <EOF>
        tokens.Add(lexer.NextToken());

        // Replace each design-unit body with a single token and keep the structural errors
        var collapsed = VhdlBodySkipper.Collapse(tokens);
        errorListener.AddErrors(collapsed.Errors, collapsed.ErrorCount - collapsed.Errors.Count);

        // Never run the parser on a token list the skipper rejected: it may nest deeply enough to overflow
        // the recursive parser, and the file is invalid anyway
        if (collapsed.ErrorCount > 0)
        {
            errorListener.ThrowIfErrors(filePath);
        }

        // Parse the declarations that remain
        var parser = new VhdlDeclParser(new CommonTokenStream(new ListTokenSource(collapsed.Tokens)));
        parser.RemoveErrorListeners();
        parser.AddErrorListener(errorListener);
        VhdlDeclParser.DesignFileContext tree;
        try
        {
            tree = parser.designFile();
        }
        catch (ParseCanceledException)
        {
            // VhdlDeclParserBase reported the nesting error to the listener before canceling the parse
            errorListener.ThrowIfErrors(filePath);
            throw;
        }

        errorListener.ThrowIfErrors(filePath);

        var visitor = new VhdlVisitor(sourceText, lines, tokens, collapsed.ArchitectureItems);
        visitor.Walk(tree);

        return new VhdlFileModel(filePath, visitor.Entities, visitor.Architectures, visitor.Packages)
        {
            FileDoc = visitor.ExtractFileDocComment(),
        };
    }

    /// <summary>
    ///     Walks the declaration parse tree produced by <see cref="VhdlDeclParser"/> to collect the
    ///     documented VHDL declarations.
    /// </summary>
    /// <remarks>
    ///     Only top-level entities, architectures, package declarations and package instantiations are
    ///     collected, in source order, together with the documented internals of each architecture (see
    ///     <see cref="VisitArchitecture"/>). Package bodies, configurations and contexts are accepted by the
    ///     parser but not documented. Text that is reported verbatim (types, default values, type definitions,
    ///     generic maps and signatures) is copied from the source between the first and last token of a rule,
    ///     so whitespace, case and line breaks are preserved; comments are removed from all of it except
    ///     signatures.
    /// </remarks>
    private sealed class VhdlVisitor
    {
        private readonly string _sourceText;
        private readonly string[] _lines;
        private readonly IList<IToken> _tokens;
        private readonly IReadOnlyList<VhdlArchitectureItemSpan> _architectureItems;

        /// <summary>Gets the entity declarations collected during the tree walk.</summary>
        public List<VhdlEntityDecl> Entities { get; } = [];

        /// <summary>Gets the architecture declarations collected during the tree walk.</summary>
        public List<VhdlArchitectureDecl> Architectures { get; } = [];

        /// <summary>Gets the package declarations collected during the tree walk.</summary>
        public List<VhdlPackageDecl> Packages { get; } = [];

        /// <summary>Initializes the visitor with the raw source text, split lines, and architecture items.</summary>
        /// <param name="sourceText">Full raw text of the file (used for range-based type extraction).</param>
        /// <param name="lines">Source lines array (1-based via <c>lines[lineNum - 1]</c>).</param>
        /// <param name="tokens">All lexer tokens of the file, which the architecture item spans index.</param>
        /// <param name="architectureItems">The items that the body skipper located directly in architecture bodies.</param>
        public VhdlVisitor(
            string sourceText,
            string[] lines,
            IList<IToken> tokens,
            IReadOnlyList<VhdlArchitectureItemSpan> architectureItems)
        {
            _sourceText = sourceText;
            _lines = lines;
            _tokens = tokens;
            _architectureItems = architectureItems;
        }

        /// <summary>
        ///     Collects the declarations of every design unit in the file.
        /// </summary>
        /// <param name="tree">The parse tree of the whole file (parsed without errors).</param>
        public void Walk(VhdlDeclParser.DesignFileContext tree)
        {
            foreach (var libraryUnit in tree.designUnit().Select(unit => unit.libraryUnit()))
            {
                if (libraryUnit.entityDecl() is { } entity)
                {
                    VisitEntity(entity);
                }
                else if (libraryUnit.architectureDecl() is { } architecture)
                {
                    VisitArchitecture(architecture);
                }
                else if (libraryUnit.packageDecl() is { } package)
                {
                    VisitPackage(package);
                }
                else if (libraryUnit.packageInstDecl() is { } instantiation)
                {
                    VisitPackageInstantiation(instantiation);
                }

                // Package bodies, configurations and contexts are not documented
            }
        }

        /// <summary>
        ///     Collects an entity declaration with its generics, ports and preceding doc comment.
        /// </summary>
        /// <param name="context">The entity declaration.</param>
        private void VisitEntity(VhdlDeclParser.EntityDeclContext context)
        {
            // Extract entity name
            var entityName = context.identifier().GetText();

            // Extract preceding doc comment
            var entityDoc = ExtractPrecedingDocComment(context.Start.Line);

            // Parse generics and ports via focused helpers to limit nesting depth
            var generics = ParseGenerics(context.genericClause());
            var ports = ParsePorts(context.portClause());

            Entities.Add(new VhdlEntityDecl(entityName, generics, ports, entityDoc));
        }

        /// <summary>
        ///     Parses the constant generics of an entity, component, or generic package header into a list of
        ///     <see cref="VhdlGenericDoc"/> records, one per identifier.
        /// </summary>
        /// <remarks>
        ///     Only constant generics are documented: elements with the class <c>constant</c> or no class,
        ///     and the mode <c>in</c> or no mode. VHDL-2008 generic types, subprograms and packages, and
        ///     generics written with another class or mode, are skipped.
        /// </remarks>
        /// <param name="clause">The generic clause, or <see langword="null"/> when the declaration has none.</param>
        /// <returns>
        ///     A list of <see cref="VhdlGenericDoc"/> records extracted from the generic clause,
        ///     or an empty list when no generic clause is present.
        /// </returns>
        private List<VhdlGenericDoc> ParseGenerics(VhdlDeclParser.GenericClauseContext? clause)
        {
            var generics = new List<VhdlGenericDoc>();
            if (clause == null)
            {
                return generics;
            }

            foreach (var declaration in clause.interfaceList().interfaceElement().Select(element => element.interfaceObject()))
            {
                if (declaration == null || !IsConstantGeneric(declaration))
                {
                    continue;
                }

                var typeName = GetSourceRange(declaration.subtypeText());
                var defaultValue = declaration.valueText() is { } value ? GetSourceRange(value) : null;

                // Extract inline trailing comment from the line of the last token of this declaration
                var inlineDoc = ExtractInlineTrailingComment(declaration.Stop.Line);

                foreach (var ident in declaration.identifierList().identifier())
                {
                    generics.Add(new VhdlGenericDoc(ident.GetText(), typeName, defaultValue, inlineDoc));
                }
            }

            return generics;
        }

        /// <summary>Decides whether a generic interface object is a constant generic.</summary>
        /// <param name="declaration">The interface object of a generic clause.</param>
        /// <returns><see langword="true"/> for a constant generic.</returns>
        private static bool IsConstantGeneric(VhdlDeclParser.InterfaceObjectContext declaration)
        {
            var objectClass = declaration.objectClass();
            var mode = declaration.modeKeyword();
            return (objectClass == null || objectClass.CONSTANT() != null)
                   && (mode == null || mode.IN() != null)
                   && declaration.BUS() == null;
        }

        /// <summary>
        ///     Parses all port interface declarations from an entity or component header into a list of
        ///     <see cref="VhdlPortDoc"/> records, one per identifier.
        /// </summary>
        /// <param name="clause">The port clause, or <see langword="null"/> when the declaration has none.</param>
        /// <returns>
        ///     A list of <see cref="VhdlPortDoc"/> records extracted from the port clause,
        ///     or an empty list when no port clause is present.
        /// </returns>
        private List<VhdlPortDoc> ParsePorts(VhdlDeclParser.PortClauseContext? clause)
        {
            var ports = new List<VhdlPortDoc>();
            if (clause == null)
            {
                return ports;
            }

            foreach (var element in clause.interfaceList().interfaceElement())
            {
                ports.AddRange(ParsePortInterfaceDeclaration(element));
            }

            return ports;
        }

        /// <summary>
        ///     Parses a single port interface element into zero or more <see cref="VhdlPortDoc"/> records.
        /// </summary>
        /// <remarks>
        ///     A port is a signal: the class <c>signal</c> or no class, with the direction taken from the
        ///     mode (no mode gives <c>IN</c>). A port written with the class <c>constant</c> and the mode
        ///     <c>in</c> or no mode is also reported with direction <c>IN</c>. Other forms are not valid ports
        ///     and are skipped. The default value, when one is written, is kept.
        /// </remarks>
        /// <param name="element">The interface element to parse.</param>
        /// <returns>
        ///     A list of <see cref="VhdlPortDoc"/> records — one per identifier — or an
        ///     empty list when the element is not a port.
        /// </returns>
        private List<VhdlPortDoc> ParsePortInterfaceDeclaration(VhdlDeclParser.InterfaceElementContext element)
        {
            var result = new List<VhdlPortDoc>();
            var declaration = element.interfaceObject();
            if (declaration == null)
            {
                return result;
            }

            var objectClass = declaration.objectClass();
            var mode = declaration.modeKeyword();
            string direction;
            if (objectClass == null || objectClass.SIGNAL() != null)
            {
                direction = ExtractPortDirection(mode);
            }
            else if (objectClass.CONSTANT() != null && (mode == null || mode.IN() != null) && declaration.BUS() == null)
            {
                direction = "IN";
            }
            else
            {
                return result;
            }

            var typeName = GetSourceRange(declaration.subtypeText());
            var defaultValue = declaration.valueText() is { } value ? GetSourceRange(value) : null;
            var inlineDoc = ExtractInlineTrailingComment(declaration.Stop.Line);
            foreach (var ident in declaration.identifierList().identifier())
            {
                result.Add(new VhdlPortDoc(ident.GetText(), direction, typeName, inlineDoc) { DefaultValue = defaultValue });
            }

            return result;
        }

        /// <summary>Extracts the port direction from a mode, defaulting to <c>IN</c> per VHDL-2008 §6.5.2.</summary>
        /// <param name="mode">The mode, or <see langword="null"/> when no mode was specified.</param>
        /// <returns>One of <c>IN</c>, <c>OUT</c>, <c>INOUT</c>, <c>BUFFER</c>, or <c>LINKAGE</c>.</returns>
        private static string ExtractPortDirection(VhdlDeclParser.ModeKeywordContext? mode)
        {
            if (mode?.LINKAGE() != null)
            {
                return "LINKAGE";
            }

            if (mode?.OUT() != null)
            {
                return "OUT";
            }

            if (mode?.INOUT() != null)
            {
                return "INOUT";
            }

            if (mode?.BUFFER() != null)
            {
                return "BUFFER";
            }

            return "IN";
        }

        /// <summary>
        ///     Collects an architecture declaration with its entity name, preceding doc comment and internals.
        /// </summary>
        /// <remarks>
        ///     The internals are the type, subtype, constant and signal declarations and the labeled processes
        ///     that <see cref="VhdlBodySkipper"/> located directly in this architecture's body. Each
        ///     declaration is parsed on its own with the <c>architectureItem</c> rule; one that the grammar
        ///     does not accept is left out without an error. Internals are collected whether or not they are
        ///     documented; the emitters decide which are shown.
        /// </remarks>
        /// <param name="context">The architecture declaration.</param>
        private void VisitArchitecture(VhdlDeclParser.ArchitectureDeclContext context)
        {
            var archName = context.identifier().GetText();
            var entityName = context.entityRef().GetText();
            var doc = ExtractPrecedingDocComment(context.Start.Line);

            var types = new List<VhdlTypeDecl>();
            var constants = new List<VhdlConstantDecl>();
            var signals = new List<VhdlSignalDecl>();
            var processes = new List<VhdlProcessDecl>();
            var bodyStart = context.BODY_BLOB().Symbol.StartIndex;
            foreach (var span in _architectureItems.Where(s => s.BodyStartIndex == bodyStart))
            {
                if (span.Kind == VhdlArchitectureItemKind.Process)
                {
                    var label = _tokens[span.FirstTokenIndex];
                    processes.Add(new VhdlProcessDecl(label.Text, ExtractPrecedingDocComment(label.Line)));
                }
                else
                {
                    ParseArchitectureItem(span, types, constants, signals);
                }
            }

            Architectures.Add(new VhdlArchitectureDecl(archName, entityName, doc)
            {
                Types = types,
                Constants = constants,
                Signals = signals,
                Processes = processes,
            });
        }

        /// <summary>
        ///     Parses one declaration located in an architecture body and appends it to the list that matches
        ///     its form; leaves it out when the grammar does not accept it.
        /// </summary>
        /// <remarks>
        ///     The declaration's default-channel tokens are copied (so the tokens of the file are not
        ///     modified) and parsed by a fresh <see cref="VhdlDeclParser"/> that stops at the first error.
        ///     Errors, including a parse canceled for nesting too deeply, are not reported, because
        ///     architecture bodies are not validated.
        /// </remarks>
        /// <param name="span">The location of the declaration.</param>
        /// <param name="types">Collects type and subtype declarations.</param>
        /// <param name="constants">Collects constant declarations.</param>
        /// <param name="signals">Collects signal declarations.</param>
        private void ParseArchitectureItem(
            VhdlArchitectureItemSpan span,
            List<VhdlTypeDecl> types,
            List<VhdlConstantDecl> constants,
            List<VhdlSignalDecl> signals)
        {
            var itemTokens = new List<IToken>();
            for (var i = span.FirstTokenIndex; i <= span.LastTokenIndex; i++)
            {
                if (_tokens[i].Channel == TokenConstants.DefaultChannel)
                {
                    itemTokens.Add(new CommonToken(_tokens[i]));
                }
            }

            var listener = new CollectingErrorListener();
            var parser = new VhdlDeclParser(new CommonTokenStream(new ListTokenSource(itemTokens)))
            {
                ErrorHandler = new BailErrorStrategy(),
            };
            parser.RemoveErrorListeners();
            parser.AddErrorListener(listener);
            VhdlDeclParser.ArchitectureItemContext item;
            try
            {
                item = parser.architectureItem();
            }
            catch (ParseCanceledException)
            {
                // The declaration is not one the grammar documents, or it nests too deeply
                return;
            }

            if (listener.HasErrors)
            {
                return;
            }

            if (item.typeDecl() is { } typeDecl)
            {
                AddTypeDeclaration(item, typeDecl, types);
            }
            else if (item.subtypeDecl() is { } subtypeDecl)
            {
                types.Add(new VhdlTypeDecl(
                    subtypeDecl.identifier().GetText(),
                    GetSourceRange(subtypeDecl.subtypeText()),
                    ExtractPrecedingDocComment(item.Start.Line)));
            }
            else if (item.constantDecl() is { } constantDecl)
            {
                ParseConstantDeclaration(item, constantDecl, constants);
            }
            else if (item.signalDecl() is { } signalDecl)
            {
                var typeName = GetSourceRange(signalDecl.subtypeText());
                var value = signalDecl.valueText() is { } valueText ? GetSourceRange(valueText) : null;
                var signalDoc = ExtractPrecedingDocComment(item.Start.Line);
                foreach (var ident in signalDecl.identifierList().identifier())
                {
                    signals.Add(new VhdlSignalDecl(ident.GetText(), typeName, value, signalDoc));
                }
            }
        }

        /// <summary>
        ///     Collects a package declaration with its documented items and preceding doc comment.
        /// </summary>
        /// <remarks>
        ///     The constant generics of a generic package are collected from its package header. Nested
        ///     package declarations and instantiations are package items but are not collected; only the
        ///     items of the package itself are.
        /// </remarks>
        /// <param name="context">The package declaration.</param>
        private void VisitPackage(VhdlDeclParser.PackageDeclContext context)
        {
            var pkgName = context.identifier(0).GetText();
            var doc = ExtractPrecedingDocComment(context.Start.Line);
            var generics = ParseGenerics(context.packageHeader()?.genericClause());

            var types = new List<VhdlTypeDecl>();
            var constants = new List<VhdlConstantDecl>();
            var components = new List<VhdlComponentDecl>();
            var subprograms = new List<VhdlSubprogramDecl>();
            var others = new List<VhdlOtherDecl>();

            foreach (var item in context.packageItem())
            {
                ParsePackageItem(item, types, constants, components, subprograms, others);
            }

            Packages.Add(new VhdlPackageDecl(pkgName, doc, types, constants, components, subprograms)
            {
                Generics = generics,
                OtherDeclarations = others,
            });
        }

        /// <summary>
        ///     Collects a package instantiation design unit as a package without members, holding the name
        ///     of the generic package and the generic map.
        /// </summary>
        /// <remarks>
        ///     A package instantiation is a package in its own right (other units use it with
        ///     <c>use work.name.all</c>), so it is listed and documented like a package declaration.
        /// </remarks>
        /// <param name="context">The package instantiation.</param>
        private void VisitPackageInstantiation(VhdlDeclParser.PackageInstDeclContext context)
        {
            var genericMap = context.genericMapAspect() is { } map ? GetSourceRange(map) : null;
            Packages.Add(new VhdlPackageDecl(
                context.identifier().GetText(),
                ExtractPrecedingDocComment(context.Start.Line),
                [],
                [],
                [],
                [])
            {
                Instantiation = new VhdlPackageInstantiation(context.typeMark().GetText(), genericMap),
            });
        }

        /// <summary>
        ///     Parses a single package item and appends the resulting declaration to
        ///     whichever list matches the declaration form found (full type, subtype, constant,
        ///     component, subprogram, or another documented declaration). Items matching no recognized
        ///     form are ignored.
        /// </summary>
        /// <param name="item">The package item to parse.</param>
        /// <param name="types">Collects type and subtype declarations found in the item.</param>
        /// <param name="constants">Collects constant declarations found in the item.</param>
        /// <param name="components">Collects component declarations found in the item.</param>
        /// <param name="subprograms">Collects subprogram declarations found in the item.</param>
        /// <param name="others">Collects signal, shared variable, alias, and attribute declarations found in the item.</param>
        private void ParsePackageItem(
            VhdlDeclParser.PackageItemContext item,
            List<VhdlTypeDecl> types,
            List<VhdlConstantDecl> constants,
            List<VhdlComponentDecl> components,
            List<VhdlSubprogramDecl> subprograms,
            List<VhdlOtherDecl> others)
        {
            if (item.typeDecl() is { } typeDecl)
            {
                AddTypeDeclaration(item, typeDecl, types);
            }
            else if (item.subtypeDecl() is { } subtypeDecl)
            {
                types.Add(new VhdlTypeDecl(
                    subtypeDecl.identifier().GetText(),
                    GetSourceRange(subtypeDecl.subtypeText()),
                    ExtractPrecedingDocComment(item.Start.Line)));
            }
            else if (item.constantDecl() is { } constantDecl)
            {
                ParseConstantDeclaration(item, constantDecl, constants);
            }
            else if (item.componentDecl() is { } componentDecl)
            {
                components.Add(new VhdlComponentDecl(
                    componentDecl.identifier(0).GetText(),
                    ExtractPrecedingDocComment(item.Start.Line))
                {
                    Generics = ParseGenerics(componentDecl.genericClause()),
                    Ports = ParsePorts(componentDecl.portClause()),
                });
            }
            else if (item.subprogramDecl() is { } subprogramDecl)
            {
                subprograms.Add(ParseSubprogramDecl(item, subprogramDecl.subprogramSpec()));
            }
            else
            {
                ParseOtherDeclaration(item, others);
            }
        }

        /// <summary>
        ///     Parses a signal, shared variable, alias, or attribute declaration of a package and appends one
        ///     <see cref="VhdlOtherDecl"/> per declared name; does nothing for any other item.
        /// </summary>
        /// <param name="item">The package item (its first line locates the doc comment).</param>
        /// <param name="others">Collects the parsed declarations.</param>
        private void ParseOtherDeclaration(VhdlDeclParser.PackageItemContext item, List<VhdlOtherDecl> others)
        {
            var doc = ExtractPrecedingDocComment(item.Start.Line);
            if (item.signalDecl() is { } signalDecl)
            {
                var typeName = GetSourceRange(signalDecl.subtypeText());
                var value = signalDecl.valueText() is { } valueText ? GetSourceRange(valueText) : null;
                others.AddRange(signalDecl.identifierList().identifier()
                    .Select(ident => new VhdlOtherDecl(ident.GetText(), VhdlOtherDeclKind.Signal, typeName, value, doc)));
            }
            else if (item.sharedVariableDecl() is { } variableDecl)
            {
                var typeName = GetSourceRange(variableDecl.subtypeText());
                var value = variableDecl.valueText() is { } valueText ? GetSourceRange(valueText) : null;
                others.AddRange(variableDecl.identifierList().identifier()
                    .Select(ident => new VhdlOtherDecl(ident.GetText(), VhdlOtherDeclKind.SharedVariable, typeName, value, doc)));
            }
            else if (item.aliasDecl() is { } aliasDecl)
            {
                var typeName = aliasDecl.aliasSubtypeText() is { } subtype ? GetSourceRange(subtype) : null;
                others.Add(new VhdlOtherDecl(
                    aliasDecl.aliasDesignator().GetText(),
                    VhdlOtherDeclKind.Alias,
                    typeName,
                    GetSourceRange(aliasDecl.valueText()),
                    doc));
            }
            else if (item.attributeDecl() is { } attributeDecl)
            {
                others.Add(new VhdlOtherDecl(
                    attributeDecl.identifier().GetText(),
                    VhdlOtherDeclKind.Attribute,
                    GetSourceRange(attributeDecl.typeMark()),
                    null,
                    doc));
            }
        }

        /// <summary>
        ///     Appends a full type declaration of a package or an architecture, with the elements of a record
        ///     type or the generics and methods of a protected type; leaves out an incomplete type declaration
        ///     (no <c>is</c>), which documents nothing.
        /// </summary>
        /// <param name="item">The package or architecture item that holds the declaration (its first line locates the doc comment).</param>
        /// <param name="typeDecl">The type declaration.</param>
        /// <param name="types">Collects the parsed type declarations.</param>
        private void AddTypeDeclaration(
            ParserRuleContext item,
            VhdlDeclParser.TypeDeclContext typeDecl,
            List<VhdlTypeDecl> types)
        {
            if (typeDecl.typeDefinition() is not { } definition)
            {
                return;
            }

            // Each record element is described by a --! comment at the end of its line, like a port
            var fields = new List<VhdlRecordFieldDoc>();
            foreach (var element in definition.recordElement())
            {
                var typeName = GetSourceRange(element.subtypeText());
                var fieldDoc = ExtractInlineTrailingComment(element.Stop.Line);
                fields.AddRange(element.identifierList().identifier()
                    .Select(ident => new VhdlRecordFieldDoc(ident.GetText(), typeName, fieldDoc)));
            }

            types.Add(new VhdlTypeDecl(
                typeDecl.identifier().GetText(),
                GetSourceRange(definition),
                ExtractPrecedingDocComment(item.Start.Line))
            {
                Fields = fields,
                IsProtected = definition.PROTECTED().Length > 0,
                Generics = ParseGenerics(definition.packageHeader().FirstOrDefault()?.genericClause()),
                Methods = ParseProtectedTypeMethods(definition),
            });
        }

        /// <summary>
        ///     Parses the subprogram declarations (methods) of a protected type declaration, each with the
        ///     <c>--!</c> block comment directly before it.
        /// </summary>
        /// <remarks>
        ///     A method is documented like a package subprogram, by the block of <c>--!</c> lines just above its
        ///     first line. A method that starts on the line where the type header or the previous item ends (as in
        ///     <c>type t is protected procedure p; end protected;</c>) has no lines of its own above it, so the
        ///     block there documents something else and the method gets no documentation. Subprogram instantiations
        ///     and the other items of a protected type are not collected.
        /// </remarks>
        /// <param name="definition">The type definition; anything other than a protected type yields no methods.</param>
        /// <returns>The methods, in source order.</returns>
        private List<VhdlSubprogramDecl> ParseProtectedTypeMethods(VhdlDeclParser.TypeDefinitionContext definition)
        {
            var methods = new List<VhdlSubprogramDecl>();
            var previousLine = definition.packageHeader().FirstOrDefault()?.Stop.Line ?? definition.Start.Line;
            foreach (var item in definition.protectedItem())
            {
                if (item.subprogramDecl() is { } subprogramDecl)
                {
                    var method = ParseSubprogramDecl(item, subprogramDecl.subprogramSpec());
                    methods.Add(item.Start.Line > previousLine ? method : method with { Doc = null });
                }

                previousLine = item.Stop.Line;
            }

            return methods;
        }

        /// <summary>Parses a constant declaration and appends one <see cref="VhdlConstantDecl"/> per identifier.</summary>
        /// <param name="item">The package or architecture item that holds the declaration (its first line locates the doc comment).</param>
        /// <param name="constDecl">The constant declaration.</param>
        /// <param name="constants">Collects the parsed constant declarations.</param>
        private void ParseConstantDeclaration(
            ParserRuleContext item,
            VhdlDeclParser.ConstantDeclContext constDecl,
            List<VhdlConstantDecl> constants)
        {
            // A deferred constant (no value) is documented with a null value
            var constTypeName = GetSourceRange(constDecl.subtypeText());
            var value = constDecl.valueText() is { } valueText ? GetSourceRange(valueText) : null;
            var constDoc = ExtractPrecedingDocComment(item.Start.Line);
            foreach (var ident in constDecl.identifierList().identifier())
            {
                constants.Add(new VhdlConstantDecl(ident.GetText(), constTypeName, value, constDoc));
            }
        }

        /// <summary>
        ///     Parses a subprogram specification into a <see cref="VhdlSubprogramDecl"/>,
        ///     handling both function and procedure forms.
        /// </summary>
        /// <remarks>
        ///     The name of an operator function keeps its quotes (<c>"+"</c>); the signature is the source
        ///     text of the whole specification (including <c>pure</c>/<c>impure</c>), and the return type is
        ///     the source text of the return subtype indication (type mark, resolution and constraint).
        /// </remarks>
        /// <param name="item">
        ///     The package item or protected type item that owns the subprogram; used to extract the
        ///     preceding doc comment from the source line preceding the declaration.
        /// </param>
        /// <param name="spec">The subprogram specification to parse.</param>
        /// <returns>The parsed subprogram declaration.</returns>
        private VhdlSubprogramDecl ParseSubprogramDecl(
            ParserRuleContext item,
            VhdlDeclParser.SubprogramSpecContext spec)
        {
            var designator = spec.designator();
            var subprogramName = designator.identifier()?.GetText() ?? designator.GetText();
            var isFunction = spec.FUNCTION() != null;
            var kind = isFunction ? VhdlSubprogramKind.Function : VhdlSubprogramKind.Procedure;
            var parameters = ExtractFormalParameters(spec.parameterPart());

            // The return subtype indication follows RETURN and is copied as written
            var returnType = isFunction ? GetSourceRange(spec.returnText()) : null;

            var signature = GetRawSourceRange(spec);
            var subprogramDoc = ExtractPrecedingDocComment(item.Start.Line);
            return new VhdlSubprogramDecl(subprogramName, kind, signature, parameters, returnType, subprogramDoc)
            {
                ParameterTypes = ExtractParameterTypes(spec.parameterPart()),
            };
        }

        /// <summary>
        ///     Extracts the subtype indication of every formal parameter, one per name, including file
        ///     parameters, so that overloads can be told apart by their parameter type profile.
        /// </summary>
        /// <param name="parameterPart">The formal parameter list, or null when there are no parameters.</param>
        /// <returns>The parameter subtype indications in declaration order; empty when there are none.</returns>
        private List<string> ExtractParameterTypes(VhdlDeclParser.ParameterPartContext? parameterPart)
        {
            var types = new List<string>();
            var declarations = parameterPart?.interfaceList()
                .interfaceElement()
                .Select(element => element.interfaceObject())
                .OfType<VhdlDeclParser.InterfaceObjectContext>() ?? [];
            foreach (var declaration in declarations)
            {
                var typeName = GetSourceRange(declaration.subtypeText());
                types.AddRange(declaration.identifierList().identifier().Select(_ => typeName));
            }

            return types;
        }

        /// <summary>
        ///     Extracts the source text for an ANTLR parser rule context, preserving the whitespace
        ///     and comments that the lexer keeps off the default channel.
        /// </summary>
        /// <remarks>Used for subprogram signatures, which are shown as a code block exactly as written.</remarks>
        /// <param name="ctx">The parser rule context whose source range to extract.</param>
        /// <returns>The raw source text spanning from the context's first to last token.</returns>
        private string GetRawSourceRange(ParserRuleContext ctx) =>
            _sourceText[ctx.Start.StartIndex..(ctx.Stop.StopIndex + 1)];

        /// <summary>
        ///     Extracts the source text for an ANTLR parser rule context without its comments, preserving
        ///     the whitespace and case as written.
        /// </summary>
        /// <remarks>
        ///     Types, default values and type definitions are shown inline, so a comment inside them (such as
        ///     the <c>--!</c> description of a record element, which is shown in its own column) would only
        ///     add noise. Each comment is removed and the whitespace around it is kept, so the text still
        ///     reads as one line once the emitter joins its lines.
        /// </remarks>
        /// <param name="ctx">The parser rule context whose source range to extract.</param>
        /// <returns>The source text spanning from the context's first to last token, without comments.</returns>
        private string GetSourceRange(ParserRuleContext ctx)
        {
            var start = ctx.Start.StartIndex;
            var stop = ctx.Stop.StopIndex;

            // The lexer tokens are in source order, so a binary search finds the first one in the range
            var low = 0;
            var high = _tokens.Count;
            while (low < high)
            {
                var middle = low + ((high - low) / 2);
                if (_tokens[middle].StartIndex < start)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            // Copy the text between the comments that lie inside the range
            var builder = new StringBuilder(stop + 1 - start);
            var position = start;
            for (var i = low; i < _tokens.Count && _tokens[i].StartIndex <= stop; i++)
            {
                var token = _tokens[i];
                if (token.Channel == VhdlLexer.COMMENTS)
                {
                    builder.Append(_sourceText, position, token.StartIndex - position);
                    position = token.StopIndex + 1;
                }
            }

            builder.Append(_sourceText, position, stop + 1 - position);
            return builder.ToString();
        }

        /// <summary>
        ///     Extracts structured parameter declarations from a formal parameter list.
        /// </summary>
        /// <remarks>
        ///     File parameters are not reported. The mode string joins the class keyword as written
        ///     (<c>SIGNAL</c>, <c>VARIABLE</c> or <c>CONSTANT</c>) and the direction as written
        ///     (<c>IN</c>, <c>OUT</c>, <c>INOUT</c> or <c>BUFFER</c>) with a space; each part is omitted when
        ///     it is not written, and <c>linkage</c> gives no direction.
        /// </remarks>
        /// <param name="parameterPart">The formal parameter list, or null when there are no parameters.</param>
        /// <returns>A list of <see cref="VhdlParamDecl"/> records, one per identifier.</returns>
        private List<VhdlParamDecl> ExtractFormalParameters(VhdlDeclParser.ParameterPartContext? parameterPart)
        {
            var parameters = new List<VhdlParamDecl>();
            if (parameterPart == null)
            {
                return parameters;
            }

            var declarations = parameterPart.interfaceList()
                .interfaceElement()
                .Select(element => element.interfaceObject())
                .OfType<VhdlDeclParser.InterfaceObjectContext>();
            foreach (var declaration in declarations)
            {
                var objectClass = declaration.objectClass();
                if (objectClass?.FILE() != null)
                {
                    continue;
                }

                var classKeyword = ExtractClassText(objectClass);
                var direction = ExtractModeText(declaration.modeKeyword());
                var mode = string.Join(" ", new[] { classKeyword, direction }.Where(s => !string.IsNullOrEmpty(s)));
                var typeName = GetSourceRange(declaration.subtypeText());
                var defaultValue = declaration.valueText() is { } value ? GetSourceRange(value) : null;

                foreach (var ident in declaration.identifierList().identifier())
                {
                    parameters.Add(new VhdlParamDecl(ident.GetText(), mode, typeName) { DefaultValue = defaultValue });
                }
            }

            return parameters;
        }

        /// <summary>
        ///     Converts an object class into its upper-case keyword (SIGNAL, VARIABLE or CONSTANT),
        ///     returning an empty string when no class is written.
        /// </summary>
        /// <param name="objectClass">The object class, or null when no class is written.</param>
        /// <returns>Upper-case class keyword, or an empty string.</returns>
        private static string ExtractClassText(VhdlDeclParser.ObjectClassContext? objectClass)
        {
            if (objectClass?.SIGNAL() != null)
            {
                return "SIGNAL";
            }

            if (objectClass?.VARIABLE() != null)
            {
                return "VARIABLE";
            }

            return objectClass?.CONSTANT() != null ? "CONSTANT" : string.Empty;
        }

        /// <summary>
        ///     Converts a mode into a direction string (IN, OUT, INOUT, or BUFFER),
        ///     returning an empty string when no mode is written or the mode is <c>linkage</c>.
        /// </summary>
        /// <param name="mode">The mode, or null when no direction is specified.</param>
        /// <returns>Upper-case direction text, or an empty string.</returns>
        private static string ExtractModeText(VhdlDeclParser.ModeKeywordContext? mode)
        {
            if (mode?.OUT() != null)
            {
                return "OUT";
            }

            if (mode?.INOUT() != null)
            {
                return "INOUT";
            }

            if (mode?.BUFFER() != null)
            {
                return "BUFFER";
            }

            // IN is the default and seldom written explicitly; include it when present
            return mode?.IN() != null ? "IN" : string.Empty;
        }

        /// <summary>
        ///     Walks backward from the line immediately preceding <paramref name="declarationLine"/>,
        ///     collecting consecutive lines that begin with <c>--!</c> (after trimming leading whitespace),
        ///     and parses them into a <see cref="VhdlDocComment"/>.
        /// </summary>
        /// <remarks>
        ///     A block that contains an <c>@file</c> line documents the file (see
        ///     <see cref="ExtractFileDocComment"/>), never the declaration below it.
        /// </remarks>
        /// <param name="declarationLine">1-based line number of the declaration token.</param>
        /// <returns>Parsed doc comment, or null if no preceding --! lines are found or they hold an @file tag.</returns>
        private VhdlDocComment? ExtractPrecedingDocComment(int declarationLine)
        {
            var commentLines = new List<string>();
            var line = declarationLine - 1;
            while (line >= 1 && GetDocCommentText(line) is { } text)
            {
                commentLines.Add(text);
                line--;
            }

            if (commentLines.Exists(l => IsFileTag(l.TrimStart())))
            {
                return null;
            }

            commentLines.Reverse();
            return ParseDocCommentLines(Dedent(commentLines));
        }

        /// <summary>
        ///     Extracts the file-level documentation: the first contiguous block of <c>--!</c> lines that
        ///     contains an <c>@file</c> line, with the <c>@file</c> lines removed.
        /// </summary>
        /// <returns>The parsed doc comment, or null when the file has no <c>@file</c> block.</returns>
        public VhdlDocComment? ExtractFileDocComment()
        {
            for (var line = 1; line <= _lines.Length; line++)
            {
                if (GetDocCommentText(line) is not { } text || !IsFileTag(text.TrimStart()))
                {
                    continue;
                }

                // Expand to the whole contiguous block around the @file line
                var first = line;
                while (first > 1 && GetDocCommentText(first - 1) is not null)
                {
                    first--;
                }

                var commentLines = new List<string>();
                for (var current = first; current <= _lines.Length && GetDocCommentText(current) is { } blockText; current++)
                {
                    commentLines.Add(blockText);
                }

                return ParseDocCommentLines(Dedent(commentLines));
            }

            return null;
        }

        /// <summary>
        ///     Gets the text of a <c>--!</c> doc comment line, without the prefix. Whitespace after the
        ///     prefix is kept so <see cref="Dedent"/> can preserve relative indentation (nested list
        ///     items, indented code).
        /// </summary>
        /// <param name="line">1-based line number.</param>
        /// <returns>The comment text, or null when the line is not a <c>--!</c> line.</returns>
        private string? GetDocCommentText(int line)
        {
            var trimmed = _lines[line - 1].TrimStart(); // 0-indexed array, 1-based line number
            if (!trimmed.StartsWith("--!", StringComparison.Ordinal))
            {
                return null;
            }

            return trimmed[3..];
        }

        /// <summary>
        ///     Removes the indentation common to all non-blank lines of a doc comment block, so the
        ///     usual <c>--! text</c> style yields unindented text while deeper indentation (for example
        ///     a nested list item) is kept relative to the rest of the block.
        /// </summary>
        /// <param name="lines">The comment line texts without the <c>--!</c> prefix.</param>
        /// <returns>The dedented lines; whitespace-only lines become empty.</returns>
        private static List<string> Dedent(List<string> lines)
        {
            var indents = lines
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .Select(l => l.Length - l.TrimStart().Length)
                .ToList();
            var common = indents.Count > 0 ? indents.Min() : 0;
            return lines
                .Select(l => string.IsNullOrWhiteSpace(l) ? string.Empty : l[common..])
                .ToList();
        }

        /// <summary>
        ///     Scans the raw source line at <paramref name="portLine"/> for an inline <c>--!</c>
        ///     comment and returns a minimal <see cref="VhdlDocComment"/> from it.
        /// </summary>
        /// <param name="portLine">1-based line number of the declaration token.</param>
        /// <returns>A doc comment whose Summary is the inline text, or null if none found.</returns>
        private VhdlDocComment? ExtractInlineTrailingComment(int portLine)
        {
            if (portLine < 1 || portLine > _lines.Length)
            {
                return null;
            }

            var rawLine = _lines[portLine - 1];
            var idx = rawLine.LastIndexOf("--!", StringComparison.Ordinal);
            if (idx < 0)
            {
                return null;
            }

            var text = rawLine[(idx + 3)..].TrimStart();
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            return new VhdlDocComment(ConvertInlineDoxygen(text), null, []);
        }

        /// <summary>
        ///     Finds where the parameter name ends in the text that follows an <c>@param</c> tag.
        /// </summary>
        /// <remarks>
        ///     A basic identifier ends at the first space. An extended identifier (IEEE 1076-2008 section 15.4.3)
        ///     starts with a backslash and may itself contain spaces, so it ends just after its closing backslash;
        ///     a doubled backslash inside it is an escaped backslash, not the closing one. An extended identifier
        ///     with no closing backslash is malformed and falls back to the first-space rule.
        /// </remarks>
        /// <param name="rest">The trimmed text after <c>@param </c>. Must not be null.</param>
        /// <returns>
        ///     The length of the parameter name, or <c>rest.Length</c> when the whole text is the name.
        /// </returns>
        private static int FindParamNameEnd(string rest)
        {
            if (rest.StartsWith('\\'))
            {
                // Scan for the closing backslash, stepping over each doubled backslash
                var i = 1;
                while (i < rest.Length)
                {
                    if (rest[i] != '\\')
                    {
                        i++;
                    }
                    else if (i + 1 < rest.Length && rest[i + 1] == '\\')
                    {
                        i += 2;
                    }
                    else
                    {
                        return i + 1;
                    }
                }
            }

            var spaceIdx = rest.IndexOf(' ');
            return spaceIdx < 0 ? rest.Length : spaceIdx;
        }

        /// <summary>
        ///     Parses a list of --! comment lines into a structured <see cref="VhdlDocComment"/>,
        ///     recognizing <c>@brief</c>, <c>@param</c>, <c>@return</c>, and <c>@test</c> tags.
        /// </summary>
        /// <remarks>
        ///     Each <c>@test</c> line adds one entry to <see cref="VhdlDocComment.Tests"/> and is removed
        ///     from the details text; a <c>@test</c> line without text is dropped, and so is every
        ///     <c>@file</c> line.
        /// </remarks>
        /// <param name="lines">Dedented comment line texts (without the --! prefix).</param>
        /// <returns>A <see cref="VhdlDocComment"/> or null when <paramref name="lines"/> is empty.</returns>
        private static VhdlDocComment? ParseDocCommentLines(List<string> lines)
        {
            if (lines.Count == 0)
            {
                return null;
            }

            string? summary = null;
            string? returns = null;
            var paramDocs = new List<VhdlParamDoc>();
            var tests = new List<string>();
            var bodyLines = new List<string>();

            foreach (var line in lines)
            {
                // Tags are recognized regardless of the line's indentation
                var tagLine = line.TrimStart();
                if (tagLine.StartsWith("@brief ", StringComparison.Ordinal))
                {
                    summary = ConvertInlineDoxygen(tagLine["@brief ".Length..].Trim());
                }
                else if (tagLine.StartsWith("@param ", StringComparison.Ordinal))
                {
                    var rest = tagLine["@param ".Length..].Trim();
                    var nameEnd = FindParamNameEnd(rest);
                    if (nameEnd < rest.Length)
                    {
                        var paramName = rest[..nameEnd];
                        var paramDesc = ConvertInlineDoxygen(rest[nameEnd..].Trim());
                        paramDocs.Add(new VhdlParamDoc(paramName, paramDesc));
                    }
                    else if (rest.Length > 0)
                    {
                        // @param with name but no description — preserve the name with empty description
                        paramDocs.Add(new VhdlParamDoc(rest, string.Empty));
                    }
                }
                else if (tagLine.StartsWith("@return ", StringComparison.Ordinal))
                {
                    returns = ConvertInlineDoxygen(tagLine["@return ".Length..].Trim());
                }
                else if (IsTestTag(tagLine))
                {
                    // One test description per @test line; a tag without text documents nothing and is dropped
                    var testText = tagLine["@test".Length..].Trim();
                    if (testText.Length > 0)
                    {
                        tests.Add(ConvertInlineDoxygen(testText));
                    }
                }
                else if (IsFileTag(tagLine))
                {
                    // The @file name only marks the file-level block; it is not part of the documentation text
                }
                else
                {
                    bodyLines.Add(line);
                }
            }

            // If no @brief tag, use the first non-empty body line as the summary
            if (summary == null)
            {
                var firstLine = bodyLines.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l));
                // A leading code block opener (@code / ``` ) is never a summary; leave the block to the details
                if (firstLine != null
                    && !CodeStartRegex().IsMatch(firstLine.Trim())
                    && !firstLine.TrimStart().StartsWith("```", StringComparison.Ordinal))
                {
                    summary = ConvertInlineDoxygen(firstLine.Trim());
                    bodyLines.Remove(firstLine);
                }
            }

            // Remaining body lines become the details text
            var detailText = ConvertInlineDoxygenLines(bodyLines.SkipWhile(l => string.IsNullOrWhiteSpace(l))).Trim();
            string? details = !string.IsNullOrEmpty(detailText) ? detailText : null;

            return new VhdlDocComment(summary, details, paramDocs, returns) { Tests = tests };
        }

        /// <summary>Determines whether a doc comment line is a <c>@test</c> tag, with or without text.</summary>
        /// <param name="line">The comment line text without the --! prefix and leading whitespace.</param>
        /// <returns>True when the line is <c>@test</c> alone or followed by whitespace; false otherwise (for example <c>@tests</c>).</returns>
        private static bool IsTestTag(string line) =>
            line.StartsWith("@test", StringComparison.Ordinal)
            && (line.Length == "@test".Length || char.IsWhiteSpace(line["@test".Length]));

        /// <summary>Determines whether a doc comment line is an <c>@file</c> tag, with or without a file name.</summary>
        /// <param name="line">The comment line text without the --! prefix and leading whitespace.</param>
        /// <returns>True when the line is <c>@file</c> alone or followed by whitespace; false otherwise.</returns>
        private static bool IsFileTag(string line) =>
            line.StartsWith("@file", StringComparison.Ordinal)
            && (line.Length == "@file".Length || char.IsWhiteSpace(line["@file".Length]));
    }

    /// <summary>
    ///     ANTLR4 error listener that collects syntax errors and can throw them as an
    ///     <see cref="InvalidOperationException"/>, preventing silent error recovery from
    ///     producing corrupt parse trees.
    /// </summary>
    /// <remarks>
    ///     Only the first <see cref="MaxReportedErrors"/> errors are kept; the rest are counted, so that
    ///     memory use stays bounded however many errors a file has.
    /// </remarks>
    private sealed class CollectingErrorListener : IAntlrErrorListener<int>, IAntlrErrorListener<IToken>
    {
        /// <summary>The first <see cref="MaxReportedErrors"/> errors, in the order found.</summary>
        private readonly List<string> _errors = [];

        /// <summary>The total number of errors, including those not kept in <see cref="_errors"/>.</summary>
        private int _errorCount;

        /// <summary>Gets a value indicating whether any error was collected.</summary>
        internal bool HasErrors => _errorCount > 0;

        /// <summary>Called by the ANTLR4 lexer when a syntax error is encountered; records the error.</summary>
        public void SyntaxError(
            TextWriter output,
            IRecognizer recognizer,
            int offendingSymbol,
            int line,
            int charPositionInLine,
            string msg,
            RecognitionException e) =>
            AddError($"line {line}:{charPositionInLine} {msg}");

        /// <summary>Called by the ANTLR4 parser when a syntax error is encountered; records the error.</summary>
        public void SyntaxError(
            TextWriter output,
            IRecognizer recognizer,
            IToken offendingSymbol,
            int line,
            int charPositionInLine,
            string msg,
            RecognitionException e) =>
            AddError($"line {line}:{charPositionInLine} {msg}");

        /// <summary>Adds errors found outside ANTLR (by the body skipper) to the collected errors.</summary>
        /// <param name="errors">The errors kept by the body skipper, formatted as <c>line L:C message</c>.</param>
        /// <param name="omitted">The number of further errors the body skipper counted but did not keep.</param>
        public void AddErrors(IEnumerable<string> errors, int omitted)
        {
            foreach (var error in errors)
            {
                AddError(error);
            }

            _errorCount += omitted;
        }

        /// <summary>
        ///     Throws if any syntax errors were collected. The message lists at most
        ///     <see cref="MaxReportedErrors"/> errors in the order found, followed by the number of
        ///     errors not listed.
        /// </summary>
        /// <param name="filePath">Source file path included in the exception message.</param>
        /// <exception cref="InvalidOperationException">Thrown when the file has syntax errors.</exception>
        public void ThrowIfErrors(string filePath)
        {
            if (_errorCount > 0)
            {
                // At most MaxReportedErrors errors are kept, so that a hostile file cannot produce an unbounded message
                var listed = string.Join("; ", _errors);
                var omitted = _errorCount - _errors.Count;
                var noun = omitted == 1 ? "error" : "errors";
                var summary = omitted > 0 ? $"; ... and {omitted} more {noun}" : string.Empty;
                throw new InvalidOperationException(
                    $"VHDL syntax errors in '{filePath}': {listed}{summary}");
            }
        }

        /// <summary>
        ///     Records one error: keeps it while fewer than <see cref="MaxReportedErrors"/> errors are kept, and
        ///     counts it in every case.
        /// </summary>
        /// <param name="error">The error, formatted as <c>line L:C message</c>.</param>
        private void AddError(string error)
        {
            _errorCount++;
            if (_errors.Count < MaxReportedErrors)
            {
                _errors.Add(error);
            }
        }
    }
}
