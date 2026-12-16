// Copyright (c) DEMA Consulting
// SPDX-License-Identifier: MIT

using Antlr4.Runtime;
using ApiMark.Vhdl.VhdlAst.Grammar;

namespace ApiMark.Vhdl.VhdlAst;

/// <summary>
///     Result of <see cref="VhdlBodySkipper.Collapse"/>: the token list for the declaration parser and the
///     errors found while collapsing.
/// </summary>
/// <param name="Tokens">
///     The input tokens of all channels, in order, with every collapsed design-unit body replaced by one
///     <see cref="VhdlLexer.BODY_BLOB"/> token.
/// </param>
/// <param name="Errors">
///     The first <see cref="VhdlAstParser.MaxReportedErrors"/> errors found, in the form <c>line L:C message</c>
///     (1-based line, 0-based column, the same form as ANTLR syntax errors): first every invalid character and
///     unterminated block comment in the file, then the structural errors. Further errors are only counted in
///     <paramref name="ErrorCount"/>, so that a file with an error at almost every character cannot make the
///     list grow without bound. Empty when the file has no invalid tokens and the bodies are well formed.
/// </param>
/// <param name="ErrorCount">
///     The total number of errors found, including those not kept in <paramref name="Errors"/>.
/// </param>
/// <param name="ArchitectureItems">
///     The type, subtype, constant and signal declarations directly in the declarative part of each
///     architecture body, and the labeled processes directly in its statement part, in source order. Items
///     nested in subprograms, blocks, generates, processes or other constructs are not reported.
/// </param>
internal sealed record VhdlBodySkipResult(
    IList<IToken> Tokens,
    IReadOnlyList<string> Errors,
    int ErrorCount,
    IReadOnlyList<VhdlArchitectureItemSpan> ArchitectureItems);

/// <summary>The kind of an item located directly in an architecture body by <see cref="VhdlBodySkipper"/>.</summary>
internal enum VhdlArchitectureItemKind
{
    /// <summary>A type, subtype, constant or signal declaration in the architecture's declarative part.</summary>
    Declaration,

    /// <summary>A labeled process statement in the architecture's statement part.</summary>
    Process,
}

/// <summary>
///     The location of one item directly in an architecture body, found by <see cref="VhdlBodySkipper.Collapse"/>.
/// </summary>
/// <param name="BodyStartIndex">
///     The character start index of the architecture body, which equals the
///     <see cref="IToken.StartIndex"/> of the <see cref="VhdlLexer.BODY_BLOB"/> token that replaces it.
/// </param>
/// <param name="Kind">The kind of item.</param>
/// <param name="FirstTokenIndex">
///     Index in the input token list of the first token of the item: the reserved word that starts a
///     declaration, or the label of a process.
/// </param>
/// <param name="LastTokenIndex">
///     Index in the input token list of the last token of the item: the semicolon that ends a declaration, or
///     the label of a process (the same as <paramref name="FirstTokenIndex"/>).
/// </param>
internal sealed record VhdlArchitectureItemSpan(
    int BodyStartIndex,
    VhdlArchitectureItemKind Kind,
    int FirstTokenIndex,
    int LastTokenIndex);

/// <summary>
///     Replaces the body of every entity, architecture, package body, configuration and context declaration
///     in a VHDL token stream with a single <see cref="VhdlLexer.BODY_BLOB"/> token.
/// </summary>
/// <remarks>
///     <para>
///         ApiMark documents declarations, not behavior. The statements and expressions in design-unit bodies
///         are the largest and most ambiguous part of VHDL, so instead of parsing them this class finds where
///         each body ends by matching its <c>end</c> clauses with a stack of the constructs that an
///         <c>end</c> can close (if, case, loop, process, block, generate, record, physical units, protected
///         types, components, subprogram bodies, nested packages and block configurations). The matching
///         only locates the end of the body and is tolerant: a typed <c>end</c> closes the nearest matching
///         construct (discarding the constructs opened after it) and is ignored when none is open, and a bare
///         <c>end</c> closes the innermost construct. The declaration parser (<c>VhdlDeclParser.g4</c>) then
///         only has to describe design-unit headers, entity generic and port clauses, and package declarations.
///     </para>
///     <para>
///         Entity headers (the generic and port clauses) and package declarations are passed through
///         unchanged because their content is documented. Everything outside a recognized design-unit header
///         (context clauses, package declarations and instantiations, and anything unexpected) is also passed
///         through, so the parser reports it when it is not valid.
///     </para>
///     <para>
///         While it scans an architecture body, the class also records where each item directly in the body
///         is: a <c>type</c>, <c>subtype</c>, <c>constant</c> or <c>signal</c> declaration that starts the
///         body or follows a semicolon in the declarative part (before the first <c>begin</c> outside any
///         construct), and the label of each labeled <c>process</c> or <c>postponed process</c> statement in
///         the statement part. "Directly" means outside parentheses with no construct open, so the
///         declarations and processes of subprogram bodies, blocks, generates, processes and protected bodies
///         are not recorded, and neither is an entity class after a colon (<c>attribute a of s : signal</c>).
///         A declaration is recorded from its reserved word to the semicolon (or the end clause, for record,
///         physical and protected types) that ends it, unless it nests parentheses deeper than
///         <see cref="MaxParenthesisDepth"/>. The body is still collapsed into one token; the recorded items
///         let <c>VhdlAstParser</c> parse each declaration on its own.
///     </para>
///     <para>
///         The class reports, rather than silently recovers from, a body that is not closed before the end of
///         the file, a design-unit <c>end</c> that arrives while a construct is still open, an end clause that
///         is not terminated by its semicolon, a generic or port clause in an entity header that is not
///         followed by <c>(</c> or is repeated or out of order (which would otherwise be collapsed with the body
///         instead of being checked), an invalid character or an unterminated block comment anywhere
///         in the file (reported first), and parentheses nested deeper than <see cref="MaxParenthesisDepth"/>
///         in the tokens passed to the parser (a guard for the recursive parser rule that matches
///         parenthesized text). <c>VhdlAstParser</c> does not run the parser when this class reports an error.
///         Only the first <see cref="VhdlAstParser.MaxReportedErrors"/> errors are kept and the rest are counted,
///         so memory use does not grow with the number of errors.
///         The forward scans visit each token a bounded number of times, and the stack of open constructs
///         visits each entry a bounded number of times, so the work is linear in the number of tokens.
///         Stateless and thread-safe.
///     </para>
/// </remarks>
internal static class VhdlBodySkipper
{
    /// <summary>
    ///     Deepest parenthesis nesting accepted in text that is passed to the parser.
    /// </summary>
    /// <remarks>
    ///     The parser matches parenthesized text with a recursive rule; a limit far above real code (which
    ///     rarely nests more than ten levels) keeps a hostile input from overflowing the stack. The limit
    ///     applies to the default-channel tokens passed to the parser (collapsed bodies are not limited), and
    ///     <c>VhdlAstParser</c> does not run the parser when <see cref="Collapse"/> reports errors.
    /// </remarks>
    internal const int MaxParenthesisDepth = 256;

    /// <summary>
    ///     Text of a <see cref="VhdlLexer.BODY_BLOB"/> token as shown in parser error messages.
    /// </summary>
    /// <remarks>
    ///     A placeholder keeps error messages short; the token's start and stop indexes still give the exact
    ///     source range of the collapsed body.
    /// </remarks>
    internal const string BodyTokenText = "<design unit body>";

    /// <summary>Constructs that an <c>end</c> clause can close.</summary>
    private enum ConstructKind
    {
        /// <summary>An <c>if</c> statement or an if-generate statement.</summary>
        If,

        /// <summary>A <c>case</c> statement or a case-generate statement.</summary>
        Case,

        /// <summary>A loop statement.</summary>
        Loop,

        /// <summary>A process statement.</summary>
        Process,

        /// <summary>A block statement.</summary>
        Block,

        /// <summary>A for-generate statement (or a generate whose kind was not recognized).</summary>
        Generate,

        /// <summary>A record type definition.</summary>
        Record,

        /// <summary>A physical type definition.</summary>
        Units,

        /// <summary>A protected type declaration or body.</summary>
        Protected,

        /// <summary>A component declaration.</summary>
        Component,

        /// <summary>A subprogram body.</summary>
        Subprogram,

        /// <summary>A nested package declaration or package body.</summary>
        Package,

        /// <summary>A block or component configuration inside a configuration declaration.</summary>
        ForConfiguration,
    }

    /// <summary>How the body of a design unit is scanned.</summary>
    private enum BodyMode
    {
        /// <summary>Entity, package body and context bodies.</summary>
        Normal,

        /// <summary>Architecture bodies, scanned like <see cref="Normal"/> bodies while their items are recorded.</summary>
        Architecture,

        /// <summary>Configuration bodies, where every <c>for</c> opens a block or component configuration.</summary>
        Configuration,
    }

    /// <summary>
    ///     Collapses the design-unit bodies in a lexed VHDL file.
    /// </summary>
    /// <remarks>
    ///     The input is not modified. Tokens outside the collapsed bodies (on all channels) are copied to the
    ///     result in order; the comments and whitespace inside a collapsed body are dropped with it. Each body
    ///     token has the start index, line and column of the first default-channel token of the body and the
    ///     stop index of the semicolon that ends the design unit.
    /// </remarks>
    /// <param name="tokens">
    ///     All tokens produced by <see cref="VhdlLexer"/> for one file, in order (as returned by
    ///     <c>Lexer.GetAllTokens</c>, optionally followed by the end-of-file token, which is copied to the
    ///     result). Must not be null.
    /// </param>
    /// <returns>The collapsed token list and the errors found.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="tokens"/> is null.</exception>
    internal static VhdlBodySkipResult Collapse(IList<IToken> tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        var scanner = new Scanner(tokens);
        scanner.Run();
        return new VhdlBodySkipResult(scanner.Output, scanner.Errors, scanner.ErrorCount, scanner.ArchitectureItems);
    }

    /// <summary>
    ///     An open construct on the stack of <see cref="Scanner.SkipBody"/>.
    /// </summary>
    /// <param name="Kind">The kind of construct.</param>
    /// <param name="Line">Line of the token that opened the construct, for error messages.</param>
    private sealed record OpenConstruct(ConstructKind Kind, int Line)
    {
        /// <summary>
        ///     Gets or sets a value indicating whether an <see cref="ConstructKind.If"/> or
        ///     <see cref="ConstructKind.Case"/> entry is a generate statement rather than a sequential
        ///     statement.
        /// </summary>
        /// <remarks>
        ///     Set only through <see cref="ConstructStack.MarkTopGenerate"/>, which keeps the stack's
        ///     per-class counts up to date.
        /// </remarks>
        public bool IsGenerate { get; set; }

        /// <summary>Gets a value indicating whether the construct is any kind of generate statement.</summary>
        public bool IsAnyGenerate => IsGenerate || Kind == ConstructKind.Generate;

        /// <summary>
        ///     Gets the class of end clause that closes the construct: <see cref="ConstructKind.Generate"/>
        ///     for any generate statement (closed by <c>end generate</c>), otherwise <see cref="Kind"/>.
        /// </summary>
        public ConstructKind MatchClass => IsAnyGenerate ? ConstructKind.Generate : Kind;
    }

    /// <summary>
    ///     The state of the item recording during the scan of one architecture body.
    /// </summary>
    /// <param name="bodyStartIndex">The character start index of the body's first token.</param>
    private sealed class ArchitectureItemState(int bodyStartIndex)
    {
        /// <summary>Gets the character start index of the body's first token.</summary>
        public int BodyStartIndex { get; } = bodyStartIndex;

        /// <summary>Gets or sets a value indicating whether the scan has reached the statement part.</summary>
        public bool InStatements { get; set; }

        /// <summary>
        ///     Gets or sets the position of the reserved word that starts the declaration being scanned, or
        ///     <c>-1</c> when none is pending.
        /// </summary>
        public int PendingDeclaration { get; set; } = -1;

        /// <summary>Gets or sets the deepest parenthesis nesting seen in the pending declaration.</summary>
        public int PendingDepth { get; set; }
    }

    /// <summary>
    ///     The stack of open constructs of one body scan, with a count of its entries in each match class.
    /// </summary>
    /// <remarks>
    ///     A typed end clause closes the nearest entry of one match class (<see cref="OpenConstruct.MatchClass"/>)
    ///     and every entry above it. The counts let <see cref="PopTo"/> and <see cref="Contains"/> answer in
    ///     constant time when no entry matches, and when one does, the search visits only the entries it
    ///     removes. Each entry is therefore visited a bounded number of times however deeply a body nests and
    ///     however many end clauses match nothing, which keeps the skipper linear in the number of tokens.
    /// </remarks>
    private sealed class ConstructStack
    {
        /// <summary>The open constructs, innermost last.</summary>
        private readonly List<OpenConstruct> _entries = [];

        /// <summary>Number of entries in each match class, indexed by <see cref="ConstructKind"/>.</summary>
        private readonly int[] _counts = new int[Enum.GetValues<ConstructKind>().Length];

        /// <summary>Gets the innermost open construct, or <see langword="null"/> when none is open.</summary>
        public OpenConstruct? Top => _entries.Count > 0 ? _entries[^1] : null;

        /// <summary>Opens a construct.</summary>
        /// <param name="construct">The construct.</param>
        public void Push(OpenConstruct construct)
        {
            _entries.Add(construct);
            _counts[(int)construct.MatchClass]++;
        }

        /// <summary>Marks the innermost construct (an if or case entry) as a generate statement.</summary>
        public void MarkTopGenerate()
        {
            var top = _entries[^1];
            _counts[(int)top.MatchClass]--;
            top.IsGenerate = true;
            _counts[(int)top.MatchClass]++;
        }

        /// <summary>Gets a value indicating whether an entry of the match class is open.</summary>
        /// <param name="matchClass">The match class.</param>
        /// <returns><see langword="true"/> when at least one entry of the class is open.</returns>
        public bool Contains(ConstructKind matchClass) => _counts[(int)matchClass] > 0;

        /// <summary>
        ///     Removes the nearest entry of the match class, together with everything opened after it; does
        ///     nothing when no entry of the class is open.
        /// </summary>
        /// <param name="matchClass">The match class of the construct being closed.</param>
        public void PopTo(ConstructKind matchClass)
        {
            if (!Contains(matchClass))
            {
                return;
            }

            ConstructKind removed;
            do
            {
                removed = PopTop().MatchClass;
            }
            while (removed != matchClass);
        }

        /// <summary>Removes the innermost entry.</summary>
        /// <returns>The removed entry.</returns>
        public OpenConstruct PopTop()
        {
            var top = _entries[^1];
            _entries.RemoveAt(_entries.Count - 1);
            _counts[(int)top.MatchClass]--;
            return top;
        }
    }

    /// <summary>
    ///     Single-use worker holding the state of one <see cref="Collapse"/> call.
    /// </summary>
    private sealed class Scanner
    {
        /// <summary>All input tokens, on all channels.</summary>
        private readonly IList<IToken> _tokens;

        /// <summary>The default-channel tokens, which are the only ones that carry structure.</summary>
        private readonly List<IToken> _code;

        /// <summary>For each entry of <see cref="_code"/>, its index in <see cref="_tokens"/>.</summary>
        private readonly List<int> _codeIndex;

        /// <summary>Index in <see cref="_tokens"/> of the next token to copy to the output.</summary>
        private int _nextToCopy;

        /// <summary>
        ///     Initializes a scanner over the specified tokens.
        /// </summary>
        /// <param name="tokens">
        ///     All tokens of the file, in order, optionally followed by the end-of-file token (which is not
        ///     scanned and is copied to the output).
        /// </param>
        public Scanner(IList<IToken> tokens)
        {
            _tokens = tokens;
            _code = [];
            _codeIndex = [];
            for (var i = 0; i < tokens.Count; i++)
            {
                if (tokens[i].Channel == TokenConstants.DefaultChannel && tokens[i].Type != TokenConstants.EOF)
                {
                    _code.Add(tokens[i]);
                    _codeIndex.Add(i);
                }
            }
        }

        /// <summary>Gets the output token list.</summary>
        public List<IToken> Output { get; } = [];

        /// <summary>
        ///     Gets the first <see cref="VhdlAstParser.MaxReportedErrors"/> errors found (invalid tokens first,
        ///     then structural errors).
        /// </summary>
        public List<string> Errors { get; } = [];

        /// <summary>Gets the total number of errors found, including those not kept in <see cref="Errors"/>.</summary>
        public int ErrorCount { get; private set; }

        /// <summary>Gets the items found directly in architecture bodies, in source order.</summary>
        public List<VhdlArchitectureItemSpan> ArchitectureItems { get; } = [];

        /// <summary>
        ///     Records an error: keeps it when fewer than <see cref="VhdlAstParser.MaxReportedErrors"/> errors are
        ///     kept, and counts it in every case, so that memory use stays bounded however many errors a file has.
        /// </summary>
        /// <param name="error">The error, formatted as <c>line L:C message</c>.</param>
        private void AddError(string error)
        {
            ErrorCount++;
            if (Errors.Count < VhdlAstParser.MaxReportedErrors)
            {
                Errors.Add(error);
            }
        }

        /// <summary>
        ///     Scans the file: passes through everything outside design-unit bodies and collapses each body.
        /// </summary>
        public void Run()
        {
            // Invalid tokens are the root cause of any later structural error, so they are reported first
            ReportInvalidTokens();

            var depth = 0;
            var position = 0;
            while (position < _code.Count)
            {
                // Design-unit headers are only recognized outside parentheses
                if (depth == 0)
                {
                    var bodyStart = MatchUnitHeader(position, out var unit, out var mode);
                    if (bodyStart >= 0)
                    {
                        position = CollapseBody(_code[position], bodyStart, unit!, mode);
                        continue;
                    }
                }

                depth = NextDepth(_code[position], depth);
                position++;
            }

            // Copy whatever follows the last body (trailing comments and whitespace included)
            CopyUpTo(_tokens.Count);
            CheckNesting();
        }

        /// <summary>
        ///     Reports, once, parentheses nested deeper than <see cref="MaxParenthesisDepth"/> in the tokens
        ///     passed to the parser.
        /// </summary>
        /// <remarks>
        ///     The check runs over the finished output rather than while scanning, so it covers every region
        ///     the parser sees (context clauses, design-unit headers, entity generic and port clauses, package
        ///     declarations and any unrecognized text) independently of how the regions were found. Only
        ///     default-channel tokens are considered, which are exactly the tokens the parser reads; collapsed
        ///     bodies are single tokens and contain no parentheses.
        /// </remarks>
        private void CheckNesting()
        {
            var depth = 0;
            foreach (var token in Output)
            {
                if (token.Channel != TokenConstants.DefaultChannel)
                {
                    continue;
                }

                depth = NextDepth(token, depth);
                if (depth > MaxParenthesisDepth)
                {
                    AddError(
                        $"line {token.Line}:{token.Column} parentheses are nested deeper than {MaxParenthesisDepth} levels");
                    return;
                }
            }
        }

        /// <summary>
        ///     Recognizes a design-unit header whose body is collapsed and finds where the body starts.
        /// </summary>
        /// <remarks>
        ///     The entity generic and port clauses are part of the header (they are documented). Package
        ///     declarations and instantiations are not matched: they are passed through.
        /// </remarks>
        /// <param name="position">Position in the default-channel tokens to test.</param>
        /// <param name="unit">The unit kind and name for messages (for example <c>architecture rtl</c>).</param>
        /// <param name="mode">How the body is scanned.</param>
        /// <returns>The position of the first body token, or <c>-1</c> when no header starts here.</returns>
        private int MatchUnitHeader(int position, out string? unit, out BodyMode mode)
        {
            unit = null;
            mode = BodyMode.Normal;
            var type = TypeAt(position);
            switch (type)
            {
                case VhdlLexer.ENTITY when IsName(position + 1) && TypeAt(position + 2) == VhdlLexer.IS:
                    unit = $"entity {_code[position + 1].Text}";
                    return SkipEntityHeaderClauses(position + 3, unit);

                case VhdlLexer.ARCHITECTURE when IsName(position + 1) && TypeAt(position + 2) == VhdlLexer.OF:
                    unit = $"architecture {_code[position + 1].Text}";
                    mode = BodyMode.Architecture;
                    return FindHeaderIs(position + 3);

                case VhdlLexer.CONFIGURATION when IsName(position + 1) && TypeAt(position + 2) == VhdlLexer.OF:
                    unit = $"configuration {_code[position + 1].Text}";
                    mode = BodyMode.Configuration;
                    return FindHeaderIs(position + 3);

                case VhdlLexer.PACKAGE when TypeAt(position + 1) == VhdlLexer.BODY
                                            && IsName(position + 2)
                                            && TypeAt(position + 3) == VhdlLexer.IS:
                    unit = $"package body {_code[position + 2].Text}";
                    return position + 4;

                case VhdlLexer.CONTEXT when IsName(position + 1) && TypeAt(position + 2) == VhdlLexer.IS:
                    unit = $"context {_code[position + 1].Text}";
                    return position + 3;

                default:
                    return -1;
            }
        }

        /// <summary>
        ///     Finds the <c>is</c> that ends an architecture or configuration header (after the entity name).
        /// </summary>
        /// <remarks>
        ///     Only a name (identifiers separated by dots) may stand between <c>of</c> and <c>is</c>, as in the
        ///     parser's <c>entityRef</c> rule. Any other token ends the search, so the scan is bounded by the
        ///     length of the name; an unrecognized header is passed through and the parser reports it.
        /// </remarks>
        /// <param name="position">Position just after the reserved word <c>of</c>.</param>
        /// <returns>The position after <c>is</c>, or <c>-1</c> when the header is not recognized.</returns>
        private int FindHeaderIs(int position)
        {
            for (var p = position; p < _code.Count; p++)
            {
                var type = _code[p].Type;
                if (type == VhdlLexer.IS)
                {
                    return p + 1;
                }

                if (type is not (VhdlLexer.IDENTIFIER or VhdlLexer.EXTENDED_IDENTIFIER or VhdlLexer.DOT))
                {
                    return -1;
                }
            }

            return -1;
        }

        /// <summary>
        ///     Skips the optional generic and port clauses of an entity header, which stay visible to the parser,
        ///     and reports a malformed clause.
        /// </summary>
        /// <remarks>
        ///     <para>
        ///         An entity declarative item never starts with <c>generic</c> or <c>port</c>, so either reserved
        ///         word after <c>entity name is</c> always starts a header clause: only a clause that is absent
        ///         (the next word is neither) is skipped silently. A clause whose reserved word is not followed by
        ///         <c>(</c>, and a clause that is repeated or out of order (a <c>generic</c> clause after the
        ///         <c>port</c> clause, a second <c>generic</c> or <c>port</c> clause), would otherwise become the
        ///         start of the body and be collapsed without being checked, so they are reported. The body is
        ///         then collapsed from that reserved word as usual, so the rest of the file is still scanned, and
        ///         <c>VhdlAstParser</c> does not run the parser.
        ///     </para>
        ///     <para>
        ///         The other malformed clauses stay visible to the parser or are reported elsewhere: a clause
        ///         without the <c>;</c> after its <c>)</c> leaves the parser's <c>genericClause</c> or
        ///         <c>portClause</c> rule without its semicolon, and a clause whose parentheses are not balanced
        ///         runs to the end of the file, which is reported as a design unit that is not closed.
        ///     </para>
        /// </remarks>
        /// <param name="position">Position just after <c>entity name is</c>.</param>
        /// <param name="unit">The unit kind and name for messages.</param>
        /// <returns>The position of the first token of the entity body.</returns>
        private int SkipEntityHeaderClauses(int position, string unit)
        {
            var p = position;
            foreach (var keyword in (ReadOnlySpan<int>)[VhdlLexer.GENERIC, VhdlLexer.PORT])
            {
                if (TypeAt(p) != keyword)
                {
                    continue;
                }

                if (TypeAt(p + 1) != VhdlLexer.LPAREN)
                {
                    ReportHeaderClause(p, unit, "is not followed by '('");
                    return p;
                }

                p = SkipParenthesizedClause(p);
            }

            switch (TypeAt(p))
            {
                case VhdlLexer.GENERIC:
                    ReportHeaderClause(p, unit, "is repeated or follows the port clause");
                    break;
                case VhdlLexer.PORT:
                    ReportHeaderClause(p, unit, "is repeated");
                    break;
            }

            return p;
        }

        /// <summary>
        ///     Reports a malformed generic or port clause in the header of a design unit.
        /// </summary>
        /// <param name="p">Position of the reserved word <c>generic</c> or <c>port</c>.</param>
        /// <param name="unit">The unit kind and name for messages.</param>
        /// <param name="problem">What is wrong with the clause, completing the message.</param>
        private void ReportHeaderClause(int p, string unit, string problem)
        {
            var token = _code[p];
            var keyword = token.Type == VhdlLexer.GENERIC ? "generic" : "port";
            AddError(
                $"line {token.Line}:{token.Column} '{keyword}' clause in the header of design unit '{unit}' {problem}");
        }

        /// <summary>
        ///     Skips one <c>generic (...);</c> or <c>port (...);</c> clause.
        /// </summary>
        /// <param name="position">Position of the reserved word that starts the clause, which is followed by <c>(</c>.</param>
        /// <returns>
        ///     The position after the clause's <c>;</c>, or after its <c>)</c> when the <c>;</c> is missing (the
        ///     parser then reports it), or past the end of the tokens when the parentheses are not balanced.
        /// </returns>
        private int SkipParenthesizedClause(int position)
        {
            // Find the matching closing parenthesis; an unbalanced clause runs to the end of the file
            var depth = 0;
            var p = position + 1;
            for (; p < _code.Count; p++)
            {
                depth = NextDepth(_code[p], depth);
                if (depth == 0)
                {
                    break;
                }
            }

            p++;
            return TypeAt(p) == VhdlLexer.SEMI ? p + 1 : p;
        }

        /// <summary>
        ///     Collapses one design-unit body into a body token and copies the tokens in front of it.
        /// </summary>
        /// <param name="header">First token of the design-unit header, for error messages.</param>
        /// <param name="bodyStart">Position of the first body token.</param>
        /// <param name="unit">The unit kind and name for messages.</param>
        /// <param name="mode">How the body is scanned.</param>
        /// <returns>The position after the body.</returns>
        private int CollapseBody(IToken header, int bodyStart, string unit, BodyMode mode)
        {
            if (bodyStart >= _code.Count)
            {
                // Header without a body at the end of the file: nothing to collapse
                AddError($"line {header.Line}:{header.Column} design unit '{unit}' is not closed before end of file");
                return _code.Count;
            }

            var bodyEnd = SkipBody(header, bodyStart, unit, mode);

            // Copy everything before the body, then add one token spanning the body
            CopyUpTo(_codeIndex[bodyStart]);
            var first = _code[bodyStart];
            var last = _code[bodyEnd - 1];
            var blob = new CommonToken(
                Tuple.Create(first.TokenSource, first.InputStream),
                VhdlLexer.BODY_BLOB,
                TokenConstants.DefaultChannel,
                first.StartIndex,
                last.StopIndex)
            {
                Line = first.Line,
                Column = first.Column,
                Text = BodyTokenText,
            };
            Output.Add(blob);
            _nextToCopy = _codeIndex[bodyEnd - 1] + 1;
            return bodyEnd;
        }

        /// <summary>
        ///     Finds the end of a design-unit body by matching <c>end</c> clauses against open constructs.
        /// </summary>
        /// <param name="header">First token of the design-unit header, for error messages.</param>
        /// <param name="start">Position of the first body token.</param>
        /// <param name="unit">The unit kind and name for messages.</param>
        /// <param name="mode">How the body is scanned.</param>
        /// <returns>
        ///     The position after the semicolon that ends the unit (or, when that end clause has no semicolon,
        ///     the position where the clause stops), or the number of default-channel tokens when the body is
        ///     not closed (an error is then reported).
        /// </returns>
        private int SkipBody(IToken header, int start, string unit, BodyMode mode)
        {
            var stack = new ConstructStack();
            var depth = 0;

            // Only architecture bodies record the items directly in them
            var items = mode == BodyMode.Architecture ? new ArchitectureItemState(_code[start].StartIndex) : null;

            // The reserved word (for, if, elsif, else or case) that the next generate would belong to: the last
            // one seen outside parentheses since the last semicolon, begin or generate
            var introducer = TokenConstants.InvalidType;
            var p = start;
            while (p < _code.Count)
            {
                var token = _code[p];
                var type = token.Type;
                if (type == VhdlLexer.END)
                {
                    // An end clause is consumed through its semicolon; a malformed one only up to the first
                    // token that does not fit the end-clause shape, so it never swallows what follows
                    var next = MatchEndClause(p);
                    introducer = TokenConstants.InvalidType;
                    if (ApplyEnd(stack, p, unit))
                    {
                        return next;
                    }

                    // The end clause of a record, physical or protected type ends a pending declaration
                    if (items is { PendingDeclaration: >= 0 }
                        && depth == 0
                        && stack.Top is null
                        && TypeAt(next - 1) == VhdlLexer.SEMI)
                    {
                        RecordDeclaration(items, next - 1);
                    }

                    p = next;
                    continue;
                }

                depth = NextDepth(token, depth);

                // Items are tracked before the token opens a construct, so a process is seen at the top level
                if (items is not null)
                {
                    TrackArchitectureItem(items, stack, p, start, type, depth);
                }

                // Constructs only open outside parentheses (generic lists can hold subprogram specifications)
                if (depth == 0)
                {
                    OpenConstructAt(stack, p, start, mode, introducer);
                }

                if (type is VhdlLexer.SEMI or VhdlLexer.BEGIN or VhdlLexer.GENERATE)
                {
                    introducer = TokenConstants.InvalidType;
                }
                else if (depth == 0
                         && type is VhdlLexer.FOR or VhdlLexer.IF or VhdlLexer.ELSIF or VhdlLexer.ELSE or VhdlLexer.CASE)
                {
                    introducer = type;
                }

                p++;
            }

            var open = stack.Top;
            var innermost = open is not null
                ? $" ('{Describe(open.Kind)}' opened at line {open.Line} is still open)"
                : string.Empty;
            AddError(
                $"line {header.Line}:{header.Column} design unit '{unit}' is not closed before end of file{innermost}");
            return _code.Count;
        }

        /// <summary>
        ///     Records the items directly in an architecture body as the scan reaches each token.
        /// </summary>
        /// <remarks>
        ///     Only tokens outside parentheses with no construct open are considered. In the declarative part
        ///     (before the first such <c>begin</c>), a <c>type</c>, <c>subtype</c>, <c>constant</c> or
        ///     <c>signal</c> at the start of the body or after a semicolon starts a declaration, which the next
        ///     such semicolon ends. In the statement part, a <c>process</c> preceded by a label and a colon
        ///     (and optionally <c>postponed</c>) at the start of a statement is recorded at its label. The
        ///     declaration keywords and <c>process</c> read at most four previous token types, so the scan
        ///     stays linear in the number of tokens.
        /// </remarks>
        /// <param name="items">The recording state of the architecture body.</param>
        /// <param name="stack">The open constructs (not yet updated for the token).</param>
        /// <param name="p">Position of the token.</param>
        /// <param name="start">Position of the first body token.</param>
        /// <param name="type">Type of the token.</param>
        /// <param name="depth">Parenthesis depth after the token.</param>
        private void TrackArchitectureItem(ArchitectureItemState items, ConstructStack stack, int p, int start, int type, int depth)
        {
            if (items.PendingDeclaration >= 0)
            {
                items.PendingDepth = Math.Max(items.PendingDepth, depth);
            }

            if (depth != 0 || stack.Top is not null)
            {
                return;
            }

            if (items.InStatements)
            {
                if (type == VhdlLexer.PROCESS)
                {
                    RecordProcess(items, p);
                }

                return;
            }

            switch (type)
            {
                case VhdlLexer.BEGIN:
                    // The declarative part ends; a declaration without its semicolon is not recorded
                    items.InStatements = true;
                    items.PendingDeclaration = -1;
                    break;
                case VhdlLexer.SEMI when items.PendingDeclaration >= 0:
                    RecordDeclaration(items, p);
                    break;
                case VhdlLexer.TYPE or VhdlLexer.SUBTYPE or VhdlLexer.CONSTANT or VhdlLexer.SIGNAL
                    when items.PendingDeclaration < 0 && (p == start || TypeAt(p - 1) == VhdlLexer.SEMI):
                    items.PendingDeclaration = p;
                    items.PendingDepth = 0;
                    break;
            }
        }

        /// <summary>
        ///     Records the pending declaration of an architecture body, which ends at a semicolon, unless it
        ///     nests parentheses deeper than <see cref="MaxParenthesisDepth"/>.
        /// </summary>
        /// <param name="items">The recording state of the architecture body, with a pending declaration.</param>
        /// <param name="semicolon">Position of the semicolon that ends the declaration.</param>
        private void RecordDeclaration(ArchitectureItemState items, int semicolon)
        {
            if (items.PendingDepth <= MaxParenthesisDepth)
            {
                ArchitectureItems.Add(new VhdlArchitectureItemSpan(
                    items.BodyStartIndex,
                    VhdlArchitectureItemKind.Declaration,
                    _codeIndex[items.PendingDeclaration],
                    _codeIndex[semicolon]));
            }

            items.PendingDeclaration = -1;
        }

        /// <summary>
        ///     Records a process statement in the statement part of an architecture body when it is labeled
        ///     (<c>label : [postponed] process</c>) and the label starts a statement.
        /// </summary>
        /// <param name="items">The recording state of the architecture body, in its statement part.</param>
        /// <param name="p">Position of the reserved word <c>process</c>.</param>
        private void RecordProcess(ArchitectureItemState items, int p)
        {
            var colon = TypeAt(p - 1) == VhdlLexer.POSTPONED ? p - 2 : p - 1;
            var label = colon - 1;
            if (TypeAt(colon) != VhdlLexer.COLON
                || !IsName(label)
                || TypeAt(label - 1) is not (VhdlLexer.SEMI or VhdlLexer.BEGIN))
            {
                return;
            }

            ArchitectureItems.Add(new VhdlArchitectureItemSpan(
                items.BodyStartIndex,
                VhdlArchitectureItemKind.Process,
                _codeIndex[label],
                _codeIndex[label]));
        }

        /// <summary>
        ///     Pushes a construct onto the stack when the token at the position opens one.
        /// </summary>
        /// <param name="stack">The open constructs.</param>
        /// <param name="p">Position of the token (outside parentheses).</param>
        /// <param name="start">Position of the first body token (the limit for looking at the previous token).</param>
        /// <param name="mode">How the body is scanned.</param>
        /// <param name="introducer">
        ///     The reserved word that a <c>generate</c> at the position belongs to (see <see cref="OpenGenerate"/>).
        /// </param>
        private void OpenConstructAt(ConstructStack stack, int p, int start, BodyMode mode, int introducer)
        {
            var type = TypeAt(p);
            var previous = p > start ? TypeAt(p - 1) : TokenConstants.InvalidType;
            var line = _code[p].Line;
            ConstructKind? kind = type switch
            {
                VhdlLexer.IF => ConstructKind.If,
                VhdlLexer.CASE => ConstructKind.Case,
                VhdlLexer.LOOP => ConstructKind.Loop,
                VhdlLexer.PROCESS => ConstructKind.Process,
                VhdlLexer.BLOCK => ConstructKind.Block,
                VhdlLexer.PROTECTED => ConstructKind.Protected,

                // 'record is the VHDL-2019 attribute, not a record type
                VhdlLexer.RECORD when previous != VhdlLexer.TICK => ConstructKind.Record,

                // After a colon these words name an entity class (attribute specification) or start an
                // instantiation ('u : component c'), neither of which has an end clause
                VhdlLexer.UNITS when previous != VhdlLexer.COLON => ConstructKind.Units,
                VhdlLexer.COMPONENT when previous != VhdlLexer.COLON => ConstructKind.Component,
                VhdlLexer.FUNCTION or VhdlLexer.PROCEDURE
                    when previous != VhdlLexer.COLON && IsSubprogramBody(p) => ConstructKind.Subprogram,
                VhdlLexer.PACKAGE when previous != VhdlLexer.COLON && IsNestedPackage(p) => ConstructKind.Package,
                VhdlLexer.FOR when mode == BodyMode.Configuration => ConstructKind.ForConfiguration,
                _ => null,
            };

            if (kind.HasValue)
            {
                stack.Push(new OpenConstruct(kind.Value, line));
            }
            else if (type == VhdlLexer.GENERATE)
            {
                OpenGenerate(stack, introducer, line);
            }
        }

        /// <summary>
        ///     Records a generate statement: an if- or case-generate marks the if/case entry that is already on
        ///     the stack, any other generate pushes a new entry.
        /// </summary>
        /// <remarks>
        ///     The kind of generate comes from its introducer, which <see cref="SkipBody"/> tracks while it scans
        ///     forward: the last <c>for</c>, <c>if</c>, <c>elsif</c>, <c>else</c> or <c>case</c> outside
        ///     parentheses since the last semicolon, <c>begin</c> or <c>generate</c> (none of which can occur in
        ///     a generate condition). The introducer is found with the same parenthesis depth as the rest of the
        ///     scan (<see cref="NextDepth"/>), so a stray parenthesis is treated the same way everywhere.
        /// </remarks>
        /// <param name="stack">The open constructs.</param>
        /// <param name="introducer">
        ///     Token type of the introducer, or <see cref="TokenConstants.InvalidType"/> when there is none.
        /// </param>
        /// <param name="line">Line of the reserved word <c>generate</c>.</param>
        private static void OpenGenerate(ConstructStack stack, int introducer, int line)
        {
            if (introducer is VhdlLexer.IF or VhdlLexer.ELSIF or VhdlLexer.ELSE or VhdlLexer.CASE
                && stack.Top?.Kind is ConstructKind.If or ConstructKind.Case)
            {
                stack.MarkTopGenerate();
                return;
            }

            stack.Push(new OpenConstruct(ConstructKind.Generate, line));
        }

        /// <summary>
        ///     Applies an <c>end</c> clause to the stack of open constructs.
        /// </summary>
        /// <remarks>
        ///     A typed end (<c>end process</c>, <c>end generate</c>, ...) closes the nearest matching construct,
        ///     discarding the constructs opened after it, and is ignored when there is none, which covers the
        ///     VHDL-2008 <c>end for;</c> of a configuration specification in an architecture. A bare end
        ///     (<c>end;</c> or <c>end name;</c>) is ignored when a generate is on top (it ends a VHDL-2008
        ///     generate alternative), closes the unit when the stack is empty, and otherwise closes the
        ///     construct on top. Statements are not validated: these rules only locate the end of the body,
        ///     so an end clause that does not match the constructs it closes is not reported.
        /// </remarks>
        /// <param name="stack">The open constructs.</param>
        /// <param name="p">Position of the reserved word <c>end</c>.</param>
        /// <param name="unit">The unit kind and name for messages.</param>
        /// <returns><see langword="true"/> when the clause closes the design unit.</returns>
        private bool ApplyEnd(ConstructStack stack, int p, string unit)
        {
            var closerPosition = TypeAt(p + 1) == VhdlLexer.POSTPONED ? p + 2 : p + 1;
            var closer = TypeAt(closerPosition);
            switch (closer)
            {
                case VhdlLexer.IF:
                    stack.PopTo(ConstructKind.If);
                    return false;
                case VhdlLexer.CASE:
                    stack.PopTo(ConstructKind.Case);
                    return false;
                case VhdlLexer.GENERATE:
                    stack.PopTo(ConstructKind.Generate);
                    return false;
                case VhdlLexer.LOOP:
                case VhdlLexer.PROCESS:
                case VhdlLexer.BLOCK:
                case VhdlLexer.RECORD:
                case VhdlLexer.UNITS:
                case VhdlLexer.PROTECTED:
                case VhdlLexer.COMPONENT:
                case VhdlLexer.FUNCTION:
                case VhdlLexer.PROCEDURE:
                case VhdlLexer.FOR:
                    stack.PopTo(KindClosedBy(closer));
                    return false;
                case VhdlLexer.PACKAGE when stack.Contains(ConstructKind.Package):
                    stack.PopTo(ConstructKind.Package);
                    return false;
                case VhdlLexer.PACKAGE:
                case VhdlLexer.ARCHITECTURE:
                case VhdlLexer.ENTITY:
                case VhdlLexer.CONFIGURATION:
                case VhdlLexer.CONTEXT:
                    ReportOpenConstructs(stack, p, closer, unit);
                    return true;
                default:
                    var top = stack.Top;
                    if (top is null)
                    {
                        return true;
                    }

                    if (!top.IsAnyGenerate)
                    {
                        stack.PopTop();
                    }

                    return false;
            }
        }

        /// <summary>
        ///     Reports a design-unit end clause that arrives while constructs are still open.
        /// </summary>
        /// <param name="stack">The open constructs.</param>
        /// <param name="p">Position of the reserved word <c>end</c>.</param>
        /// <param name="closer">Token type of the word after <c>end</c>.</param>
        /// <param name="unit">The unit kind and name for messages.</param>
        private void ReportOpenConstructs(ConstructStack stack, int p, int closer, string unit)
        {
            var innermost = stack.Top;
            if (innermost is null)
            {
                return;
            }

            var token = _code[p];
            var closerText = VhdlLexer.DefaultVocabulary.GetLiteralName(closer)?.Trim('\'') ?? "?";
            AddError(
                $"line {token.Line}:{token.Column} 'end {closerText}' closes design unit '{unit}' while " +
                $"'{Describe(innermost.Kind)}' opened at line {innermost.Line} is still open");
        }

        /// <summary>
        ///     Reports every invalid character and every unterminated block comment in the file.
        /// </summary>
        /// <remarks>
        ///     This is the single place where invalid lexer tokens are reported. It covers every
        ///     default-channel token of the file, inside and outside design-unit bodies, so the parser (which
        ///     <c>VhdlAstParser</c> does not run after an error here) never has to recognize these tokens. An
        ///     unterminated string lexes to an <see cref="VhdlLexer.ERROR_CHAR"/> at its opening quote and is
        ///     reported as such.
        /// </remarks>
        private void ReportInvalidTokens()
        {
            foreach (var token in _code)
            {
                if (token.Type == VhdlLexer.ERROR_CHAR)
                {
                    AddError($"line {token.Line}:{token.Column} unexpected character '{token.Text}'");
                }
                else if (token.Type == VhdlLexer.UNTERMINATED_COMMENT)
                {
                    AddError($"line {token.Line}:{token.Column} unterminated block comment");
                }
            }
        }

        /// <summary>
        ///     Decides whether a <c>function</c> or <c>procedure</c> starts a subprogram body.
        /// </summary>
        /// <remarks>
        ///     <para>
        ///         A body has an <c>is</c> outside parentheses before its first semicolon; a declaration ends at
        ///         the semicolon, and an instantiation has <c>is new</c>.
        ///     </para>
        ///     <para>
        ///         The scan also stops (no body) at <c>begin</c> or <c>end</c> at any depth, at a second
        ///         <c>function</c> or <c>procedure</c> outside parentheses, and at a <c>)</c> that closes a
        ///         parenthesis opened before the reserved word. None of these can occur inside a subprogram
        ///         specification (generic subprograms are inside parentheses), so valid VHDL is unaffected,
        ///         and scans started from different reserved words never overlap, which keeps the skipper
        ///         linear in the number of tokens.
        ///     </para>
        /// </remarks>
        /// <param name="p">Position of the reserved word.</param>
        /// <returns><see langword="true"/> for a subprogram body.</returns>
        private bool IsSubprogramBody(int p)
        {
            var depth = 0;
            for (var k = p + 1; k < _code.Count; k++)
            {
                var type = _code[k].Type;
                depth = type switch
                {
                    VhdlLexer.LPAREN => depth + 1,
                    VhdlLexer.RPAREN => depth - 1,
                    _ => depth,
                };

                if (depth < 0 || type is VhdlLexer.BEGIN or VhdlLexer.END)
                {
                    return false;
                }

                if (depth != 0)
                {
                    continue;
                }

                if (type == VhdlLexer.IS)
                {
                    return TypeAt(k + 1) != VhdlLexer.NEW;
                }

                if (type is VhdlLexer.SEMI or VhdlLexer.FUNCTION or VhdlLexer.PROCEDURE)
                {
                    return false;
                }
            }

            return false;
        }

        /// <summary>
        ///     Decides whether a <c>package</c> starts a nested package declaration or body (not an
        ///     instantiation).
        /// </summary>
        /// <param name="p">Position of the reserved word <c>package</c>.</param>
        /// <returns><see langword="true"/> for a nested package declaration or body.</returns>
        private bool IsNestedPackage(int p)
        {
            if (TypeAt(p + 1) == VhdlLexer.BODY)
            {
                return IsName(p + 2) && TypeAt(p + 3) == VhdlLexer.IS;
            }

            return IsName(p + 1) && TypeAt(p + 2) == VhdlLexer.IS && TypeAt(p + 3) != VhdlLexer.NEW;
        }

        /// <summary>
        ///     Matches the end clause that starts at an <c>end</c> and finds where it stops.
        /// </summary>
        /// <remarks>
        ///     <para>
        ///         An end clause has a bounded shape: <c>end</c>, an optional closing word, an optional name,
        ///         and <c>;</c>. The closing word is one of the reserved words that an end clause can repeat
        ///         (<c>if</c>, <c>case</c> or <c>case ?</c>, <c>loop</c>, <c>generate</c>, <c>process</c> or
        ///         <c>postponed process</c>, <c>block</c>, <c>record</c>, <c>units</c>, <c>protected</c> or
        ///         <c>protected body</c>, <c>component</c>, <c>for</c>, <c>function</c>, <c>procedure</c>,
        ///         <c>package</c> or <c>package body</c>, <c>entity</c>, <c>architecture</c>,
        ///         <c>configuration</c>, <c>context</c>, or the VHDL-AMS <c>use</c>), or a basic identifier
        ///         that is followed by a name, which stands for a closing word that VhdlLexer does not reserve
        ///         (the VHDL-2019 <c>end view name;</c>, the VHDL-AMS <c>end procedural name;</c>). The name is
        ///         a label or simple name (basic or extended identifier) or an operator symbol (a string).
        ///     </para>
        ///     <para>
        ///         Any other token where the clause expects its <c>;</c> (or the end of the file) means the
        ///         semicolon is missing: the error is reported and the clause stops in front of that token, so
        ///         a malformed end clause never consumes the statements or design units after it. The match
        ///         reads at most five tokens after <c>end</c>, and <see cref="SkipBody"/> resumes at the
        ///         position returned, so no token is scanned twice.
        ///     </para>
        /// </remarks>
        /// <param name="p">Position of the reserved word <c>end</c>.</param>
        /// <returns>
        ///     The position after the semicolon, or the position of the first token that does not fit the
        ///     shape (the number of default-channel tokens at the end of the file) when the semicolon is
        ///     missing.
        /// </returns>
        private int MatchEndClause(int p)
        {
            var k = p + 1;
            switch (TypeAt(k))
            {
                case VhdlLexer.POSTPONED when TypeAt(k + 1) == VhdlLexer.PROCESS:
                    k += 2;
                    break;
                case VhdlLexer.PROTECTED or VhdlLexer.PACKAGE:
                    k += TypeAt(k + 1) == VhdlLexer.BODY ? 2 : 1;
                    break;
                case VhdlLexer.CASE:
                    k += TypeAt(k + 1) == VhdlLexer.QUESTION ? 2 : 1;
                    break;
                case VhdlLexer.IF or VhdlLexer.LOOP or VhdlLexer.GENERATE or VhdlLexer.PROCESS or VhdlLexer.BLOCK
                    or VhdlLexer.RECORD or VhdlLexer.UNITS or VhdlLexer.COMPONENT or VhdlLexer.FOR
                    or VhdlLexer.FUNCTION or VhdlLexer.PROCEDURE or VhdlLexer.ENTITY or VhdlLexer.ARCHITECTURE
                    or VhdlLexer.CONFIGURATION or VhdlLexer.CONTEXT or VhdlLexer.USE:
                    k++;
                    break;
                case VhdlLexer.IDENTIFIER when IsName(k + 1):
                    k++;
                    break;
            }

            if (IsName(k) || TypeAt(k) == VhdlLexer.STRING)
            {
                k++;
            }

            if (TypeAt(k) == VhdlLexer.SEMI)
            {
                return k + 1;
            }

            var end = _code[p];
            var found = k < _code.Count ? $"'{Abbreviate(_code[k].Text)}'" : "end of file";
            AddError($"line {end.Line}:{end.Column} end clause is not terminated by ';' (found {found})");
            return k;
        }

        /// <summary>Shortens a token text for an error message to its first line and at most 20 characters.</summary>
        /// <param name="text">The token text.</param>
        /// <returns>The shortened text, with <c>...</c> appended when anything was removed.</returns>
        private static string Abbreviate(string text)
        {
            const int maxLength = 20;
            var lineEnd = text.IndexOfAny(['\r', '\n']);
            var length = Math.Min(lineEnd < 0 ? text.Length : lineEnd, maxLength);
            return length < text.Length ? text[..length] + "..." : text;
        }

        /// <summary>
        ///     Computes the parenthesis depth after a token.
        /// </summary>
        /// <remarks>
        ///     A closing parenthesis never takes the depth below zero, so a stray <c>)</c> does not hide the
        ///     tokens that follow it.
        /// </remarks>
        /// <param name="token">The token.</param>
        /// <param name="depth">The depth before the token.</param>
        /// <returns>The depth after the token.</returns>
        private static int NextDepth(IToken token, int depth) => token.Type switch
        {
            VhdlLexer.LPAREN => depth + 1,
            VhdlLexer.RPAREN => Math.Max(0, depth - 1),
            _ => depth,
        };

        /// <summary>
        ///     Copies the input tokens from the last copy point up to (not including) an index.
        /// </summary>
        /// <param name="tokenIndex">Index in the input tokens to stop at.</param>
        private void CopyUpTo(int tokenIndex)
        {
            for (; _nextToCopy < tokenIndex; _nextToCopy++)
            {
                Output.Add(_tokens[_nextToCopy]);
            }
        }

        /// <summary>Gets the type of a default-channel token, or end-of-file past the end.</summary>
        /// <param name="p">Position in the default-channel tokens.</param>
        /// <returns>The token type.</returns>
        private int TypeAt(int p) =>
            p >= 0 && p < _code.Count ? _code[p].Type : TokenConstants.EOF;

        /// <summary>Gets a value indicating whether the token at the position is a basic or extended identifier.</summary>
        /// <param name="p">Position in the default-channel tokens.</param>
        /// <returns><see langword="true"/> for an identifier.</returns>
        private bool IsName(int p) =>
            TypeAt(p) is VhdlLexer.IDENTIFIER or VhdlLexer.EXTENDED_IDENTIFIER;

        /// <summary>Maps the reserved word of a typed end clause to the construct it closes.</summary>
        /// <param name="closer">Token type of the word after <c>end</c>.</param>
        /// <returns>The construct kind.</returns>
        private static ConstructKind KindClosedBy(int closer) => closer switch
        {
            VhdlLexer.LOOP => ConstructKind.Loop,
            VhdlLexer.PROCESS => ConstructKind.Process,
            VhdlLexer.BLOCK => ConstructKind.Block,
            VhdlLexer.RECORD => ConstructKind.Record,
            VhdlLexer.UNITS => ConstructKind.Units,
            VhdlLexer.PROTECTED => ConstructKind.Protected,
            VhdlLexer.COMPONENT => ConstructKind.Component,
            VhdlLexer.FOR => ConstructKind.ForConfiguration,
            _ => ConstructKind.Subprogram,
        };

        /// <summary>Gets the VHDL wording of a construct kind for error messages.</summary>
        /// <param name="kind">The construct kind.</param>
        /// <returns>The reserved word that opens the construct.</returns>
        private static string Describe(ConstructKind kind) => kind switch
        {
            ConstructKind.Subprogram => "subprogram",
            ConstructKind.ForConfiguration => "for",
            _ => kind.ToString().ToLowerInvariant(),
        };
    }
}
