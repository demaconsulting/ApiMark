using System.Text;
using System.Text.Json;

namespace ApiMark.Cpp.CppAst;

/// <summary>
///     Readers that recover parts of a declaration as written in the header from the source ranges clang reports,
///     where the JSON AST holds only a normalized or computed form: enumerator initializers, the fixed underlying
///     type of an enumeration, the decl-specifiers and placeholder return type of a function, requires-clauses, and
///     the template arguments of a function template's explicit specialization.
/// </summary>
/// <remarks>
///     clang reports a node's <c>range</c> and <c>loc</c> as byte offsets into the file as stored (see
///     <see cref="TryGetEndpoint"/>), the same in clang 18 and 22, while the values it computes differ between
///     versions (an enumerator initializer is a <c>ConstantExpr</c> with the computed <c>value</c> in clang 22, and an
///     <c>ImplicitCastExpr</c> without one in clang 18 for some initializers). Reading the text through the range
///     therefore gives the same spelling with every clang version, and the AST value is only the fallback when the
///     header cannot be read or the text comes from a macro. Like the rest of the parser, not thread-safe.
/// </remarks>
internal sealed partial class ClangAstParser
{
    /// <summary>
    ///     Reads the initializer of an enumerator as written in the header, on one line (<c>0x10</c> for
    ///     <c>On = 0x10</c>, <c>1u &lt;&lt; 0</c> for <c>F1 = 1u &lt;&lt; 0</c>).
    /// </summary>
    /// <remarks>
    ///     The initializer is the expression child of the <c>EnumConstantDecl</c> (any child that is not the doc
    ///     comment or an attribute), whatever its kind: the range covers the expression exactly in clang 18 and 22,
    ///     so the text is read with <see cref="ReadDefaultArgumentText"/>, which also checks that a lone <c>=</c>
    ///     precedes it. When the text cannot be read, the value clang computed (<c>ConstantExpr.value</c>) or a simple
    ///     literal of the expression is shown; when none is available, or the text is longer than 64 characters,
    ///     <c>/* ... */</c> stands for it so readers still see that the enumerator has an explicit value.
    /// </remarks>
    /// <param name="enumerator">The <c>EnumConstantDecl</c> JSON node.</param>
    /// <returns>The initializer, or <see langword="null"/> when the enumerator has none.</returns>
    private string? ReadEnumeratorInitializer(JsonElement enumerator)
    {
        if (!enumerator.TryGetProperty(InnerProperty, out var inner) || inner.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        // The initializer is the one child that is neither the doc comment nor an attribute
        var expression = inner.EnumerateArray().FirstOrDefault(IsInitializerExpression);
        if (expression.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        // Prefer the text as written; fall back to the computed value, then to a literal of the expression
        var text = ReadDefaultArgumentText(expression) ??
            ReadConstantExpressionValue(expression) ??
            ExtractDefaultValue(expression) ??
            ElidedDefaultArgument;
        return text.Length > MaxDefaultArgumentLength ? ElidedDefaultArgument : text;
    }

    /// <summary>
    ///     Returns whether a child node of a declaration is its initializer expression rather than its doc comment or
    ///     an attribute (<c>[[deprecated]]</c> on an enumerator).
    /// </summary>
    /// <param name="child">The child JSON node.</param>
    /// <returns><see langword="true"/> when the child is an expression.</returns>
    private static bool IsInitializerExpression(JsonElement child)
    {
        var kind = GetKind(child);
        return kind.Length > 0 &&
            kind != FullCommentKind &&
            !kind.EndsWith("Attr", StringComparison.Ordinal);
    }

    /// <summary>
    ///     Returns the value clang computed for a constant expression (the <c>value</c> of a <c>ConstantExpr</c>),
    ///     used when its text cannot be read from the header.
    /// </summary>
    /// <param name="expression">The expression JSON node.</param>
    /// <returns>The computed value, or <see langword="null"/> when the node is not a <c>ConstantExpr</c> with a value.</returns>
    private static string? ReadConstantExpressionValue(JsonElement expression) =>
        GetKind(expression) == "ConstantExpr" &&
        expression.TryGetProperty(ValueProperty, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>
    ///     Reads the fixed underlying type of an enumeration as written in the header (<c>unsigned</c> for
    ///     <c>enum Flags : unsigned</c>), else as clang reports it (<c>unsigned int</c>).
    /// </summary>
    /// <remarks>
    ///     clang reports the fixed underlying type in <c>fixedUnderlyingType.qualType</c>, keeping an alias as
    ///     written (<c>std::uint8_t</c>) but spelling a builtin type in full (<c>unsigned int</c> for
    ///     <c>unsigned</c>), and reports <c>int</c> for every scoped enumeration, whose underlying type is fixed even
    ///     when none is written. So the header decides when it can be read: the text between the <c>:</c> after the
    ///     enumeration name and the <c>{</c> or <c>;</c> that follows is the type, and no <c>:</c> after the name means
    ///     none is written. The name must be spelled in this header (not by a macro), only whitespace may separate it
    ///     from the <c>:</c>, and the type text must hold no comment or preprocessor line. Otherwise the reported type is
    ///     used.
    /// </remarks>
    /// <param name="node">The <c>EnumDecl</c> JSON node.</param>
    /// <returns>The underlying type, or <see langword="null"/> when the enumeration declares none.</returns>
    private string? ReadEnumUnderlyingType(JsonElement node)
    {
        if (!node.TryGetProperty("fixedUnderlyingType", out var fixedType) ||
            fixedType.ValueKind != JsonValueKind.Object ||
            !fixedType.TryGetProperty("qualType", out var qualType) ||
            qualType.GetString() is not { Length: > 0 } reported)
        {
            return null;
        }

        var (readable, written) = ReadEnumBaseText(node);
        return readable ? written : reported;
    }

    /// <summary>
    ///     Reads the enum-base (the type after <c>:</c>) of an enumeration from the header, on one line.
    /// </summary>
    /// <param name="node">The <c>EnumDecl</c> JSON node, whose <c>loc</c> is the enumeration name.</param>
    /// <returns>
    ///     Whether the header could be read after the name, and the type as written, or <see langword="null"/> when no
    ///     <c>:</c> follows the name (no type is written).
    /// </returns>
    private (bool Readable, string? Text) ReadEnumBaseText(JsonElement node)
    {
        if (!node.TryGetProperty("loc", out var loc) ||
            !TryGetEndpoint(loc, out var nameOffset, out var nameLength, out var nameFromMacro) ||
            nameFromMacro ||
            ReadSourceBytes(_currentFile) is not { } source)
        {
            return (false, null);
        }

        // Only whitespace may separate the name from a lone ':' (not the start of '::'); a '{' or ';' there means
        // no type is written
        var colon = SkipWhitespace(source, nameOffset + nameLength);
        if (colon < source.Length && source[colon] is (byte)'{' or (byte)';')
        {
            return (true, null);
        }

        if (colon >= source.Length - 1 || source[colon] != (byte)':' || source[colon + 1] == (byte)':')
        {
            return (false, null);
        }

        // The type runs to the '{' of the body or the ';' of an opaque declaration
        var start = colon + 1;
        var end = source.AsSpan(start).IndexOfAny((byte)'{', (byte)';');
        var text = end < 0 ? null : SliceSource(source, start, start + end);
        return string.IsNullOrWhiteSpace(text) || text.Contains('/', StringComparison.Ordinal) || text.Contains('#', StringComparison.Ordinal)
            ? (false, null)
            : (true, WhitespaceRunRegex().Replace(text.Trim(), " "));
    }

    /// <summary>Returns the offset of the first byte at or after <paramref name="start"/> that is not whitespace.</summary>
    /// <param name="source">The header bytes.</param>
    /// <param name="start">The offset to start from.</param>
    /// <returns>The offset of the first non-whitespace byte, or the length of <paramref name="source"/> when there is none.</returns>
    private static int SkipWhitespace(byte[] source, int start)
    {
        var index = Math.Max(start, 0);
        while (index < source.Length && source[index] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or (byte)'\f' or (byte)'\v')
        {
            index++;
        }

        return index;
    }

    // =========================================================================
    // Function declarations as written
    // =========================================================================

    /// <summary>The decl-specifier keywords a declaration may write before its type, which are never part of the type.</summary>
    private static readonly HashSet<string> DeclSpecifierKeywords = new(StringComparer.Ordinal)
    {
        "static", "extern", "inline", "constexpr", "consteval", "constinit", "virtual", "explicit", "friend",
        "thread_local", "mutable", "typedef",
    };

    /// <summary>The keywords whose parenthesized argument list is an attribute or alignment specifier, never part of the type.</summary>
    private static readonly HashSet<string> AttributeKeywords = new(StringComparer.Ordinal)
    {
        "__attribute__", "__declspec", "alignas",
    };

    /// <summary>The tokens that cannot be part of a placeholder return type written before a function name.</summary>
    private static readonly HashSet<string> NonPlaceholderTokens = new(StringComparer.Ordinal)
    {
        "(", ")", "[", "]", "{", "}", "->", ";", "=", "decltype", "operator",
    };

    /// <summary>One token of a declaration head, with the depth of the parentheses, brackets, and braces around it.</summary>
    /// <param name="Text">The token text.</param>
    /// <param name="Depth">The nesting depth; 0 outside any group.</param>
    private readonly record struct HeadToken(string Text, int Depth);

    /// <summary>What the head of a function declaration (the text before its name) declares, as written.</summary>
    /// <param name="Specifiers">The decl-specifier keywords written outside any group, such as <c>constexpr</c>.</param>
    /// <param name="PlaceholderReturnType">
    ///     The placeholder return type as written (<c>auto</c>, <c>decltype(auto)</c>, <c>const auto &amp;</c>), or
    ///     <see langword="null"/> when the return type is not a placeholder or cannot be read.
    /// </param>
    private sealed record FunctionHead(IReadOnlySet<string> Specifiers, string? PlaceholderReturnType);

    /// <summary>
    ///     Applies the parts of a function declaration that clang's JSON reports only in a normalized form, read as
    ///     written: the <c>inline</c>, <c>constexpr</c>, and <c>consteval</c> specifiers, <c>= default</c>, the
    ///     trailing requires-clause, and a placeholder return type.
    /// </summary>
    /// <remarks>
    ///     clang's <c>constexpr</c> property is <c>isConstexpr()</c>, which is true for a defaulted special member or
    ///     comparison that is only implicitly <c>constexpr</c> (<c>Widget() = default;</c>), and its <c>immediate</c>
    ///     property also marks a <c>constexpr</c> function that escalates to an immediate one, so both specifiers are
    ///     read from the header (see <see cref="ReadFunctionHead"/>); a specifier a macro produces, or one in a header
    ///     that cannot be read, is not shown. The <c>inline</c> property is <c>isInlineSpecified()</c>, true only for a
    ///     written <c>inline</c>, so it is taken from the JSON. <c>explicitlyDefaulted</c> is present for a written
    ///     <c>= default</c> (with the value <c>"deleted"</c> when the defaulted function is implicitly deleted, which is
    ///     still written <c>= default</c>), and <c>explicitlyDeleted</c> for a written <c>= delete</c>. clang reports
    ///     the type deduced from the body for a placeholder return type (<c>int ()</c> for <c>auto deduced()</c>), so a
    ///     placeholder written before the name replaces it, except for a constructor, a conversion function, or a
    ///     declaration with a trailing return type, whose return type is not written there.
    /// </remarks>
    /// <param name="fn">The function as built from the JSON.</param>
    /// <param name="node">The function's <c>FunctionDecl</c>, <c>CXXMethodDecl</c>, <c>CXXConstructorDecl</c>, or <c>CXXConversionDecl</c> node.</param>
    /// <returns>The function with its declaration parts as written.</returns>
    private CppFunction ApplyDeclarationAsWritten(CppFunction fn, JsonElement node)
    {
        var head = ReadFunctionHead(node);
        var placeholder = fn.IsConstructor || fn.IsConversion || fn.HasTrailingReturn ? null : head?.PlaceholderReturnType;
        return fn with
        {
            ReturnTypeName = placeholder ?? fn.ReturnTypeName,
            IsInline = GetBoolProperty(node, "inline"),
            IsConstexpr = head?.Specifiers.Contains("constexpr") == true,
            IsConsteval = head?.Specifiers.Contains("consteval") == true,
            IsDefaulted = node.TryGetProperty("explicitlyDefaulted", out _) && !GetBoolProperty(node, "explicitlyDeleted"),
            TrailingRequiresClause = ReadTrailingRequiresClause(node),
        };
    }

    /// <summary>
    ///     Marks a namespace-scope function as an explicit specialization of a function template when clang lists its
    ///     template arguments, with the argument list written after its name.
    /// </summary>
    /// <remarks>
    ///     An explicit specialization (<c>template &lt;&gt; const int &amp;max_of&lt;int&gt;(...)</c>) is a
    ///     <c>FunctionDecl</c> with <c>TemplateArgument</c> children, which an overload has not. The arguments are read
    ///     from the header (see <see cref="ReadTemplateArgumentText"/>), else built from clang's arguments; when no
    ///     <c>&lt;</c> follows the name the arguments are deduced and none are shown.
    /// </remarks>
    /// <param name="fn">The function as built from the JSON.</param>
    /// <param name="node">The <c>FunctionDecl</c> node.</param>
    /// <returns>The function, marked as a specialization when it is one.</returns>
    private CppFunction ApplyExplicitSpecialization(CppFunction fn, JsonElement node)
    {
        if (!node.TryGetProperty(InnerProperty, out var inner) ||
            !inner.EnumerateArray().Any(child => GetKind(child) == "TemplateArgument"))
        {
            return fn;
        }

        var arguments = FindTemplateArgumentOpen(node, out _) < 0
            ? null
            : ReadTemplateArgumentText(node) ?? BuildTemplateArgumentFallback(node, []);
        return fn with { IsSpecialization = true, TemplateArguments = arguments };
    }

    /// <summary>
    ///     Reads the head of a function declaration, the text from its first decl-specifier to its name: the
    ///     decl-specifier keywords and a placeholder return type, as written.
    /// </summary>
    /// <remarks>
    ///     The declaration's <c>range.begin</c> is its first token and its <c>loc</c> the name (the <c>operator</c>
    ///     keyword of an operator or conversion), in clang 18 and 22 alike, except that clang 22 starts the range at a
    ///     leading <c>[[attribute]]</c> and clang 18 after it, and an explicit specialization's range starts at its
    ///     <c>template &lt;&gt;</c>. The head is tokenized (see <see cref="TokenizeDeclarationHead"/>) without
    ///     attributes, <c>__attribute__((...))</c>, <c>__declspec(...)</c>, <c>alignas(...)</c>, the condition of
    ///     <c>explicit(...)</c>, and a leading template header, so both versions read the same tokens. A range that
    ///     starts in a macro (<c>API_EXPORT auto f()</c>) starts at the macro use, whose name and arguments are left
    ///     out. A name in a macro or a header that cannot be read gives <see langword="null"/>. Never throws.
    /// </remarks>
    /// <param name="node">The function declaration node.</param>
    /// <returns>The head, or <see langword="null"/> when it cannot be read.</returns>
    private FunctionHead? ReadFunctionHead(JsonElement node)
    {
        if (!node.TryGetProperty("range", out var range) ||
            !range.TryGetProperty("begin", out var begin) ||
            !node.TryGetProperty("loc", out var loc) ||
            !TryGetEndpoint(begin, out var beginOffset, out _, out var beginFromMacro) ||
            !TryGetEndpoint(loc, out var nameOffset, out _, out var nameFromMacro) ||
            nameFromMacro ||
            ReadSourceBytes(_currentFile) is not { } source ||
            nameOffset > source.Length ||
            beginOffset > nameOffset)
        {
            return null;
        }

        var tokens = TokenizeDeclarationHead(source, beginOffset, nameOffset);
        if (beginFromMacro)
        {
            tokens = DropLeadingMacroUse(tokens);
        }

        var specifiers = tokens
            .Where(IsDeclSpecifier)
            .Select(token => token.Text)
            .ToHashSet(StringComparer.Ordinal);
        var typeTokens = tokens
            .Where(token => !IsDeclSpecifier(token))
            .Select(token => token.Text)
            .ToList();
        return new FunctionHead(specifiers, FormatPlaceholderType(typeTokens));
    }

    /// <summary>Returns whether a head token is a decl-specifier keyword written outside any group.</summary>
    /// <param name="token">The token.</param>
    /// <returns><see langword="true"/> for a decl-specifier.</returns>
    private static bool IsDeclSpecifier(HeadToken token) =>
        token.Depth == 0 && DeclSpecifierKeywords.Contains(token.Text);

    /// <summary>Removes the macro use a declaration head starts with: its name and a parenthesized argument list.</summary>
    /// <param name="tokens">The head tokens.</param>
    /// <returns>The tokens after the macro use.</returns>
    private static List<HeadToken> DropLeadingMacroUse(List<HeadToken> tokens)
    {
        if (tokens.Count < 2 || tokens[1].Text != "(")
        {
            return tokens.Skip(1).ToList();
        }

        // The argument list closes at the first ")" back at the depth of its "("
        var close = tokens.FindIndex(2, token => token.Text == ")" && token.Depth == tokens[1].Depth);
        return close < 0 ? [] : tokens.Skip(close + 1).ToList();
    }

    /// <summary>
    ///     Splits the head of a declaration into tokens: identifiers and numbers, literals, <c>::</c>, <c>&amp;&amp;</c>,
    ///     <c>-&gt;</c>, and single punctuation characters, each with its nesting depth.
    /// </summary>
    /// <remarks>
    ///     Whitespace and comments separate tokens and are dropped; a standard attribute (<c>[[...]]</c>), the
    ///     argument list of <c>__attribute__</c>, <c>__declspec</c>, and <c>alignas</c> (with the keyword), the
    ///     condition of <c>explicit(...)</c>, and a template header (<c>template &lt;...&gt;</c>) are dropped too.
    ///     Literals are stepped over whole (see <see cref="CppSpellingScanner.SkipLiteral(ReadOnlySpan{byte}, int)"/>).
    ///     Pure and never throws.
    /// </remarks>
    /// <param name="source">The header bytes.</param>
    /// <param name="start">The offset of the first token.</param>
    /// <param name="endExclusive">The offset the head ends at (the name).</param>
    /// <returns>The tokens, in order.</returns>
    private static List<HeadToken> TokenizeDeclarationHead(byte[] source, int start, int endExclusive)
    {
        var tokens = new List<HeadToken>();
        var depth = 0;
        var index = SkipWhitespaceAndComments(source, start, endExclusive);
        while (index < endExclusive)
        {
            var (text, tokenEnd) = ReadHeadToken(source, index, endExclusive);
            var groupEnd = SkipHeadGroup(source, text, index, tokenEnd);
            if (text == "explicit")
            {
                // The keyword is a decl-specifier; its condition is dropped
                tokens.Add(new HeadToken(text, depth));
            }
            else if (groupEnd == tokenEnd && !AttributeKeywords.Contains(text) && text != "template")
            {
                // A closer belongs to the depth of its opener; an opener's contents are one level deeper
                depth -= text is ")" or "]" or "}" && depth > 0 ? 1 : 0;
                tokens.Add(new HeadToken(text, depth));
                depth += text is "(" or "[" or "{" ? 1 : 0;
            }

            index = SkipWhitespaceAndComments(source, groupEnd, endExclusive);
        }

        return tokens;
    }

    /// <summary>
    ///     Returns where the head of a declaration goes on after a token, past the group the token opens when that
    ///     group is never part of the declared type: an attribute, an attribute or alignment argument list, an
    ///     <c>explicit</c> condition, or a template header.
    /// </summary>
    /// <param name="source">The header bytes.</param>
    /// <param name="text">The token text.</param>
    /// <param name="tokenStart">The offset of the token.</param>
    /// <param name="tokenEnd">The offset just after the token.</param>
    /// <returns>The offset just after the group, or <paramref name="tokenEnd"/> when the token opens none.</returns>
    private static int SkipHeadGroup(byte[] source, string text, int tokenStart, int tokenEnd)
    {
        if (text == "[" && tokenEnd < source.Length && source[tokenEnd] == (byte)'[')
        {
            return SkipBalancedGroup(source, tokenStart, (byte)'[', (byte)']');
        }

        if (AttributeKeywords.Contains(text) || text == "explicit")
        {
            return ExtendThroughMacroArguments(source, tokenEnd);
        }

        if (text == "template")
        {
            var open = SkipWhitespaceAndComments(source, tokenEnd, source.Length);
            return open < source.Length && source[open] == (byte)'<'
                ? SkipBalancedGroup(source, open, (byte)'<', (byte)'>')
                : tokenEnd;
        }

        return tokenEnd;
    }

    /// <summary>Reads one token of a declaration head.</summary>
    /// <param name="source">The header bytes.</param>
    /// <param name="index">The offset of the token's first byte (not whitespace or a comment).</param>
    /// <param name="endExclusive">The offset the head ends at.</param>
    /// <returns>The token text and the offset just after it.</returns>
    private static (string Text, int End) ReadHeadToken(byte[] source, int index, int endExclusive)
    {
        var current = source[index];
        var next = index + 1 < endExclusive ? source[index + 1] : (byte)0;
        int end;
        if (char.IsAsciiLetterOrDigit((char)current) || current == (byte)'_')
        {
            end = index + 1;
            while (end < endExclusive && (char.IsAsciiLetterOrDigit((char)source[end]) || source[end] == (byte)'_'))
            {
                end++;
            }
        }
        else if (current is (byte)'"' or (byte)'\'' && CppSpellingScanner.SkipLiteral(source, index) is var literalEnd and >= 0)
        {
            end = Math.Min(literalEnd, endExclusive);
        }
        else
        {
            var isPair = (current, next) is ((byte)':', (byte)':') or ((byte)'&', (byte)'&') or ((byte)'-', (byte)'>');
            end = index + (isPair ? 2 : 1);
        }

        return (Encoding.UTF8.GetString(source, index, end - index), end);
    }

    /// <summary>
    ///     Returns the offset just after the group that a bracket opens, counting nested brackets of the same kind and
    ///     stepping over comments and literals whole.
    /// </summary>
    /// <param name="source">The header bytes.</param>
    /// <param name="open">The offset of the opening bracket.</param>
    /// <param name="opener">The opening bracket.</param>
    /// <param name="closer">The closing bracket.</param>
    /// <returns>The offset just after the matching closing bracket, or the end of <paramref name="source"/> when it is not closed.</returns>
    private static int SkipBalancedGroup(byte[] source, int open, byte opener, byte closer)
    {
        var depth = 0;
        var index = open;
        while (index < source.Length)
        {
            var current = source[index];
            var next = index + 1 < source.Length ? source[index + 1] : (byte)0;
            if (current == (byte)'/' && next is (byte)'/' or (byte)'*')
            {
                index = SkipPast(source, index + 2, next == (byte)'/' ? "\n"u8 : "*/"u8);
                continue;
            }

            if (current is (byte)'"' or (byte)'\'' && CppSpellingScanner.SkipLiteral(source, index) is var literalEnd and >= 0)
            {
                index = literalEnd;
                continue;
            }

            depth += current == opener ? 1 : 0;
            if (current == closer && --depth == 0)
            {
                return index + 1;
            }

            index++;
        }

        return source.Length;
    }

    /// <summary>
    ///     Formats the type tokens of a function head as a placeholder return type, the way clang spells a type
    ///     (<c>auto</c>, <c>decltype(auto)</c>, <c>const auto &amp;</c>, <c>auto &amp;&amp;</c>,
    ///     <c>std::integral auto</c>), or returns <see langword="null"/> when they are not one.
    /// </summary>
    /// <remarks>
    ///     A placeholder return type holds <c>auto</c> or <c>decltype(auto)</c>, optionally a type-constraint before
    ///     <c>auto</c>, cv-qualifiers, and pointer and reference operators. Any other group, a literal, or a trailing
    ///     <c>::</c> (a qualified name) means the head is something else, such as a declarator group
    ///     (<c>auto (*f())(int)</c>), so clang's type is kept.
    /// </remarks>
    /// <param name="tokens">The head tokens without decl-specifiers.</param>
    /// <returns>The placeholder type, or <see langword="null"/>.</returns>
    private static string? FormatPlaceholderType(List<string> tokens)
    {
        var merged = MergeDecltypeAuto(tokens);
        if (!merged.Any(token => token is "auto" or "decltype(auto)") ||
            merged.Any(token => NonPlaceholderTokens.Contains(token) || token[0] is '"' or '\'') ||
            merged[^1] == "::")
        {
            return null;
        }

        return string.Concat(merged.Select((token, index) =>
            index > 0 && NeedsSpaceBetween(merged[index - 1], token) ? " " + token : token));
    }

    /// <summary>Joins the tokens <c>decltype ( auto )</c> into the single token <c>decltype(auto)</c>.</summary>
    /// <param name="tokens">The tokens.</param>
    /// <returns>The tokens with each such sequence joined.</returns>
    private static List<string> MergeDecltypeAuto(List<string> tokens)
    {
        var merged = new List<string>(tokens.Count);
        var index = 0;
        while (index < tokens.Count)
        {
            var isDecltypeAuto = index + 3 < tokens.Count &&
                tokens[index] == "decltype" && tokens[index + 1] == "(" && tokens[index + 2] == "auto" && tokens[index + 3] == ")";
            merged.Add(isDecltypeAuto ? "decltype(auto)" : tokens[index]);
            index += isDecltypeAuto ? 4 : 1;
        }

        return merged;
    }

    /// <summary>
    ///     Returns whether a space separates two tokens of a type spelled the way clang spells it: none around
    ///     <c>::</c>, inside template argument brackets, before a comma, or after a pointer or reference operator.
    /// </summary>
    /// <param name="previous">The previous token.</param>
    /// <param name="token">The token.</param>
    /// <returns><see langword="true"/> when a space goes between them.</returns>
    private static bool NeedsSpaceBetween(string previous, string token) =>
        previous is not ("::" or "<" or "*" or "&" or "&&") &&
        token is not ("::" or "<" or ">" or ",");

    // =========================================================================
    // Requires-clauses
    // =========================================================================

    /// <summary>
    ///     Reads the requires-clause after the template header of a template declaration (a function, class, alias, or
    ///     variable template), as written on one line.
    /// </summary>
    /// <remarks>
    ///     clang reports the constraint as an expression child of the template node after the template parameters
    ///     (a <c>ConceptSpecializationExpr</c>, <c>BinaryOperator</c>, <c>ParenExpr</c>, and so on) whose range covers
    ///     the expression but not the <c>requires</c> keyword, in clang 18 and 22 alike (see
    ///     <see cref="ReadRequiresConstraint"/>).
    /// </remarks>
    /// <param name="templateInner">The <c>inner</c> array of the template node.</param>
    /// <returns>The constraint after <c>requires</c>, or <see langword="null"/> when there is none or it cannot be read.</returns>
    private string? ReadLeadingRequiresClause(JsonElement templateInner) =>
        templateInner.ValueKind != JsonValueKind.Array
            ? null
            : templateInner.EnumerateArray()
                .Where(IsConstraintCandidate)
                .Select(ReadRequiresConstraint)
                .FirstOrDefault(constraint => constraint != null);

    /// <summary>
    ///     Reads the trailing requires-clause of a function declaration (<c>void sink(T) requires (sizeof(T) &gt; 1)</c>),
    ///     as written on one line.
    /// </summary>
    /// <remarks>
    ///     clang reports the constraint as an expression child of the function node, between the parameters and the
    ///     body, in clang 18 and 22 alike (see <see cref="ReadRequiresConstraint"/>).
    /// </remarks>
    /// <param name="node">The function declaration node.</param>
    /// <returns>The constraint after <c>requires</c>, or <see langword="null"/> when there is none or it cannot be read.</returns>
    private string? ReadTrailingRequiresClause(JsonElement node) =>
        node.TryGetProperty(InnerProperty, out var inner)
            ? ReadLeadingRequiresClause(inner)
            : null;

    /// <summary>
    ///     Returns whether a child of a template or function node can be a requires-clause constraint: an expression,
    ///     not a declaration, statement, attribute, comment, template argument, or constructor initializer.
    /// </summary>
    /// <param name="child">The child JSON node.</param>
    /// <returns><see langword="true"/> when the child can be the constraint.</returns>
    private static bool IsConstraintCandidate(JsonElement child)
    {
        var kind = GetKind(child);
        return kind.Length > 0 &&
            kind is not (FullCommentKind or "TemplateArgument" or "CXXCtorInitializer") &&
            !kind.EndsWith("Decl", StringComparison.Ordinal) &&
            !kind.EndsWith("Attr", StringComparison.Ordinal) &&
            !kind.EndsWith("Stmt", StringComparison.Ordinal);
    }

    /// <summary>Reads the constraint of a requires-clause from its expression node, as written on one line.</summary>
    /// <remarks>
    ///     The expression's range covers the constraint exactly; an endpoint in a macro is the macro use, and a
    ///     function-like macro at the end is taken with its arguments (see <see cref="ExtendThroughMacroArguments"/>).
    ///     The text counts only when the <c>requires</c> keyword precedes it in the header, which tells the constraint
    ///     apart from any other expression child. A constraint over several lines is joined to one line, unless that
    ///     would change its meaning (see <see cref="CanJoinDefaultArgumentLines"/>), which gives <c>/* ... */</c>.
    ///     Never throws.
    /// </remarks>
    /// <param name="expression">The expression node.</param>
    /// <returns>The constraint, or <see langword="null"/> when the node is not one or the header cannot be read.</returns>
    private string? ReadRequiresConstraint(JsonElement expression)
    {
        if (!expression.TryGetProperty("range", out var range) ||
            !range.TryGetProperty("begin", out var begin) ||
            !range.TryGetProperty("end", out var end) ||
            !TryGetEndpoint(begin, out var beginOffset, out _, out _) ||
            !TryGetEndpoint(end, out var endOffset, out var endLength, out var endFromMacro) ||
            ReadSourceBytes(_currentFile) is not { } source ||
            beginOffset > source.Length ||
            !IsPrecededByKeyword(source, beginOffset, "requires"u8))
        {
            return null;
        }

        var endExclusive = endFromMacro ? ExtendThroughMacroArguments(source, endOffset + endLength) : endOffset + endLength;
        var text = SliceSource(source, beginOffset, endExclusive)?.Trim();
        if (string.IsNullOrEmpty(text) || !text.Contains('\n', StringComparison.Ordinal))
        {
            return string.IsNullOrEmpty(text) ? null : text;
        }

        return CanJoinDefaultArgumentLines(source, beginOffset, endExclusive)
            ? LineBreakRunRegex().Replace(text, " ")
            : ElidedDefaultArgument;
    }

    /// <summary>Returns whether a keyword, as a whole identifier, is the last token before an offset, past whitespace.</summary>
    /// <param name="source">The header bytes.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="keyword">The keyword's ASCII bytes.</param>
    /// <returns><see langword="true"/> when the keyword precedes the offset.</returns>
    private static bool IsPrecededByKeyword(byte[] source, int offset, ReadOnlySpan<byte> keyword)
    {
        var index = offset - 1;
        while (index >= 0 && source[index] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or (byte)'\f' or (byte)'\v')
        {
            index--;
        }

        var start = index + 1 - keyword.Length;
        return start >= 0 &&
            source.AsSpan(start, keyword.Length).SequenceEqual(keyword) &&
            (start == 0 || !(char.IsAsciiLetterOrDigit((char)source[start - 1]) || source[start - 1] == (byte)'_'));
    }
}
