using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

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
    ///     Returns whether a child node of a declaration is an expression (its initializer or a bit-field's width) rather
    ///     than its doc comment, an attribute (<c>[[deprecated]]</c> on an enumerator), a template argument, or a
    ///     declaration.
    /// </summary>
    /// <param name="child">The child JSON node.</param>
    /// <returns><see langword="true"/> when the child is an expression.</returns>
    private static bool IsInitializerExpression(JsonElement child)
    {
        var kind = GetKind(child);
        return kind.Length > 0 &&
            kind is not (FullCommentKind or "TemplateArgument") &&
            !kind.EndsWith("Attr", StringComparison.Ordinal) &&
            !kind.EndsWith("Decl", StringComparison.Ordinal);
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
    ///     none is written. The name must be spelled in this header (not by a macro), only whitespace and comments may
    ///     separate it from the <c>:</c> (an attribute-specifier-seq goes before the name, never after it), and the type
    ///     text must hold no comment or preprocessor line. Otherwise the reported type is used.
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

        // Only whitespace and comments may separate the name from a lone ':' (not the start of '::'); a '{' or ';'
        // there means no type is written. An attribute-specifier-seq goes before the name, so none is skipped here
        var colon = SkipWhitespaceAndComments(source, nameOffset + nameLength, source.Length);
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

    // =========================================================================
    // Template parameter defaults
    // =========================================================================

    /// <summary>
    ///     Reads the default of a template parameter as written in the header: the text after the <c>=</c> that
    ///     follows its name, through the end of its <c>range</c>, on one line (<c>tmpl&lt;int&gt;</c> for
    ///     <c>typename A = tmpl&lt;int&gt;</c>).
    /// </summary>
    /// <remarks>
    ///     clang reports no source location for the default of a type parameter, so the default is found from the
    ///     parameter's name (<c>loc</c>; for an unnamed parameter clang puts <c>loc</c> on the <c>=</c> itself): only
    ///     whitespace and comments may come before the <c>=</c> (see <see cref="SkipWhitespaceAndComments"/>), so a
    ///     comment such as <c>int /* = 9 */ N = 4</c> is not taken for it, and the default then runs to the end of the
    ///     parameter, which clang reports exactly, also when it closes on a <c>&gt;</c> split from <c>&gt;&gt;</c> (see
    ///     <see cref="TryGetEndpoint"/>). A default written over several lines is joined unless that would change its
    ///     meaning (see <see cref="ReadJoinedSourceText"/>), so a line comment, a line continuation, or an
    ///     <c>#if</c> line inside it gives <see langword="null"/>. Never throws.
    /// </remarks>
    /// <param name="node">The template parameter JSON node, whose range is written in the current header.</param>
    /// <returns>The default as written, or <see langword="null"/> when it cannot be read this way.</returns>
    private string? ReadWrittenTemplateParamDefault(JsonElement node)
    {
        if (!node.TryGetProperty("loc", out var loc) ||
            !node.TryGetProperty("range", out var range) ||
            !range.TryGetProperty("end", out var end) ||
            !TryGetEndpoint(loc, out var nameOffset, out var nameLength, out var nameFromMacro) ||
            !TryGetEndpoint(end, out var endOffset, out var endLength, out var endFromMacro) ||
            nameFromMacro ||
            endFromMacro ||
            ReadSourceBytes(_currentFile) is not { } source ||
            endOffset + endLength > source.Length)
        {
            return null;
        }

        // The '=' comes right after the name, past whitespace and comments; an unnamed parameter's loc is the '='
        var endExclusive = endOffset + endLength;
        var nameEnd = string.IsNullOrEmpty(GetName(node)) ? nameOffset : nameOffset + nameLength;
        var assignment = SkipWhitespaceAndComments(source, nameEnd, endExclusive);
        if (assignment >= endExclusive - 1 || source[assignment] != (byte)'=' || source[assignment + 1] == (byte)'=')
        {
            return null;
        }

        return ReadJoinedSourceText(source, assignment + 1, endExclusive);
    }

    /// <summary>
    ///     Returns the default of a template parameter as clang reports it, for a parameter whose text cannot be read
    ///     from the header: one a macro writes, or one inherited from a declaration that was not read.
    /// </summary>
    /// <remarks>
    ///     A type parameter's default is the type clang spells (<c>bool</c>; a macro is expanded). A non-type
    ///     parameter's default is its expression as written when the expression's own range can be read (see
    ///     <see cref="ReadDefaultArgumentText"/>), else the computed value or a simple literal (<c>0</c>); a template
    ///     template parameter's default is the text of its template-argument range. A default that cannot be
    ///     represented, or an expression longer than <see cref="MaxDefaultArgumentLength"/> characters, is
    ///     <see cref="ElidedDefaultArgument"/>, so the parameter does not look required. Never throws.
    /// </remarks>
    /// <param name="node">The template parameter JSON node, which has a <c>defaultArg</c>.</param>
    /// <param name="kind">The node kind.</param>
    /// <returns>The default.</returns>
    private string ReadReportedTemplateParamDefault(JsonElement node, string kind)
    {
        // The default is the TemplateArgument child; a type parameter's type is on its defaultArg too
        var argument = node.TryGetProperty(InnerProperty, out var inner)
            ? inner.EnumerateArray().FirstOrDefault(child => GetKind(child) == "TemplateArgument")
            : default;
        switch (kind)
        {
            case "TemplateTypeParmDecl":
                var type = node.TryGetProperty("defaultArg", out var defaultArg) ? GetQualType(defaultArg) : string.Empty;
                return type.Length > 0 ? type : ElidedDefaultArgument;

            case "NonTypeTemplateParmDecl":
                var expression = argument.ValueKind == JsonValueKind.Object
                    ? GetExpressionChildren(argument).FirstOrDefault()
                    : default;
                var text = expression.ValueKind != JsonValueKind.Object
                    ? null
                    : ReadDefaultArgumentText(expression) ?? ReadConstantExpressionValue(expression) ?? ExtractDefaultValue(expression);
                return text == null || text.Length > MaxDefaultArgumentLength ? ElidedDefaultArgument : text;

            default:
                return (argument.ValueKind == JsonValueKind.Object ? ReadRangeSourceText(argument, requireJoinable: true) : null) ?? ElidedDefaultArgument;
        }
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

    /// <summary>
    ///     What the head of a function, variable, or field declaration (the text before its name) declares, as written.
    /// </summary>
    /// <param name="Specifiers">The decl-specifier keywords written outside any group, such as <c>constexpr</c>.</param>
    /// <param name="PlaceholderType">
    ///     The placeholder type as written (<c>auto</c>, <c>decltype(auto)</c>, <c>const auto &amp;</c>): the return
    ///     type of a function or the type of a variable, or <see langword="null"/> when the type is not a placeholder
    ///     or cannot be read.
    /// </param>
    private sealed record DeclarationHead(IReadOnlySet<string> Specifiers, string? PlaceholderType);

    /// <summary>
    ///     Applies the parts of a function declaration that clang's JSON reports only in a normalized form, read as
    ///     written: the <c>inline</c>, <c>constexpr</c>, and <c>consteval</c> specifiers, <c>= default</c>, the
    ///     trailing requires-clause, a placeholder return type, and the standard attributes (see
    ///     <see cref="ReadAttributes"/>).
    /// </summary>
    /// <remarks>
    ///     clang's <c>constexpr</c> property is <c>isConstexpr()</c>, which is true for a <c>consteval</c> function and
    ///     for a defaulted special member or comparison that is only implicitly <c>constexpr</c>
    ///     (<c>Widget() = default;</c>), and its <c>immediate</c> property also marks a <c>constexpr</c> function that
    ///     escalates to an immediate one, so the specifiers are chosen with the declaration head (see
    ///     <see cref="ReadFunctionConstexprKind"/>), and a specifier a macro produces (<c>FMT_CONSTEXPR</c>) is still
    ///     shown. The <c>inline</c> property is <c>isInlineSpecified()</c>, true only for a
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
        var head = ReadDeclarationHead(node);
        var placeholder = fn.IsConstructor || fn.IsConversion || fn.HasTrailingReturn ? null : head?.PlaceholderType;
        var constexprKind = ReadFunctionConstexprKind(node, head);
        return fn with
        {
            ReturnTypeName = placeholder ?? fn.ReturnTypeName,
            IsInline = GetBoolProperty(node, "inline"),
            IsConstexpr = constexprKind == "constexpr",
            IsConsteval = constexprKind == "consteval",
            IsDefaulted = node.TryGetProperty("explicitlyDefaulted", out _) && !GetBoolProperty(node, "explicitlyDeleted"),
            TrailingRequiresClause = ReadTrailingRequiresClause(node),
            Attributes = ReadAttributes(node),
            DeprecationMessage = ReadDeprecationMessage(node),
        };
    }

    /// <summary>
    ///     Returns which of <c>constexpr</c> and <c>consteval</c> a function is declared with, from clang's flags and
    ///     the declaration head.
    /// </summary>
    /// <remarks>
    ///     clang's <c>constexpr</c> flag is set for every function declared <c>constexpr</c> or <c>consteval</c>, written
    ///     or produced by a macro, and also for a defaulted function that is only implicitly <c>constexpr</c>; without it
    ///     the function is neither, whatever the head holds (a keyword in an inactive <c>#if</c> branch). With it, a
    ///     keyword written in the head decides, so a written <c>constexpr</c> that escalates to an immediate function
    ///     stays <c>constexpr</c>. When the head writes neither, the keyword is implicit for a function declared
    ///     <c>= default</c>, so none is shown; otherwise it comes from a macro (<c>FMT_CONSTEXPR</c>,
    ///     <c>FMT_CONSTEVAL</c>) or a head that cannot be read, and clang's <c>immediate</c> flag tells them apart. Only
    ///     an instantiated function (such as a member a using-declaration brings in from a class template base) can
    ///     escalate, so only a macro-produced <c>constexpr</c> on such a member that escalates would read as
    ///     <c>consteval</c>; and a macro that produces <c>constexpr</c> on a defaulted function is not shown. Pure and
    ///     never throws.
    /// </remarks>
    /// <param name="node">The function declaration node.</param>
    /// <param name="head">The declaration head, or <see langword="null"/> when it cannot be read.</param>
    /// <returns><c>constexpr</c>, <c>consteval</c>, or <see langword="null"/> for neither.</returns>
    private static string? ReadFunctionConstexprKind(JsonElement node, DeclarationHead? head)
    {
        if (!GetBoolProperty(node, "constexpr"))
        {
            return null;
        }

        if (head?.Specifiers.Contains("consteval") == true)
        {
            return "consteval";
        }

        if (head?.Specifiers.Contains("constexpr") == true)
        {
            return "constexpr";
        }

        if (node.TryGetProperty("explicitlyDefaulted", out _))
        {
            return null;
        }

        return GetBoolProperty(node, "immediate") ? "consteval" : "constexpr";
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
            : ReadSpecializationArguments(node, []);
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
    private DeclarationHead? ReadDeclarationHead(JsonElement node)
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
        return new DeclarationHead(specifiers, FormatPlaceholderType(typeTokens));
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

    // =========================================================================
    // Attributes
    // =========================================================================

    /// <summary>
    ///     The attribute nodes shown in a declaration, by clang node kind, with the standard attribute each one stands
    ///     for.
    /// </summary>
    /// <remarks>
    ///     clang reports the same node for an attribute however it is spelled (<c>[[nodiscard]]</c>,
    ///     <c>[[gnu::warn_unused_result]]</c>, and <c>__attribute__((warn_unused_result))</c> are all a
    ///     <c>WarnUnusedResultAttr</c>), so a declaration shows the standard attribute with the same meaning.
    ///     <c>constinit</c> is a <c>ConstInitAttr</c> too, but it is a specifier, so it is read separately.
    /// </remarks>
    private static readonly Dictionary<string, string> StandardAttributeNames = new(StringComparer.Ordinal)
    {
        ["WarnUnusedResultAttr"] = "nodiscard",
        ["CXX11NoReturnAttr"] = "noreturn",
        ["NoReturnAttr"] = "noreturn",
        [DeprecatedAttrKind] = "deprecated",
        ["UnusedAttr"] = "maybe_unused",
        ["NoUniqueAddressAttr"] = "no_unique_address",
    };

    /// <summary>
    ///     Reads the standard attributes of a declaration (<c>nodiscard</c>, <c>noreturn</c>, <c>deprecated</c>,
    ///     <c>maybe_unused</c>, <c>no_unique_address</c>), in source order and without brackets, as written when the
    ///     header spells them in the standard form (<c>nodiscard("why")</c>, <c>deprecated("use g")</c>).
    /// </summary>
    /// <remarks>
    ///     The attributes come from the <c>*Attr</c> child nodes, never from scanning the declaration's head, because
    ///     clang 22 starts a declaration's range at a leading <c>[[attribute]]</c> and clang 18 after it, while the
    ///     attribute node's own range covers its name and arguments in both. An attribute clang adds itself
    ///     (<c>implicit</c>) or copies from an earlier declaration (<c>inherited</c>) is not one the declaration
    ///     writes, so it is left out. An attribute that is not spelled in the standard form here (a GNU or Microsoft
    ///     spelling, or one a macro produces) shows the standard name, with the message of <c>deprecated</c>.
    ///     Never throws.
    /// </remarks>
    /// <param name="node">The declaration JSON node.</param>
    /// <returns>The attribute spellings, such as <c>nodiscard</c>; empty when there are none.</returns>
    private IReadOnlyList<string> ReadAttributes(JsonElement node)
    {
        if (!node.TryGetProperty(InnerProperty, out var inner) || inner.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return inner.EnumerateArray()
            .Where(child =>
                StandardAttributeNames.ContainsKey(GetKind(child)) &&
                !GetBoolProperty(child, "implicit") &&
                !GetBoolProperty(child, "inherited"))
            .Select(ReadAttributeSpelling)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Reads one attribute as written in the standard form, else as the standard attribute it stands for.</summary>
    /// <param name="attribute">The attribute node, of a kind listed in <see cref="StandardAttributeNames"/>.</param>
    /// <returns>The attribute without brackets, such as <c>nodiscard("why")</c> or <c>deprecated</c>.</returns>
    private string ReadAttributeSpelling(JsonElement attribute)
    {
        var name = StandardAttributeNames[GetKind(attribute)];
        var written = ReadRangeSourceText(attribute);
        if (written != null &&
            written.StartsWith(name, StringComparison.Ordinal) &&
            (written.Length == name.Length || written[name.Length] is '(' or ' '))
        {
            return written;
        }

        return name == "deprecated" && ReadAttributeMessage(attribute) is { Length: > 0 } message
            ? $"deprecated(\"{EscapeStringLiteralText(message)}\")"
            : name;
    }

    /// <summary>
    ///     Reads the deprecation of a declaration from its <c>deprecated</c> attribute: the message, empty when the
    ///     attribute has none, or <see langword="null"/> when the declaration has no such attribute.
    /// </summary>
    /// <remarks>
    ///     clang reports the message of <c>[[deprecated("message")]]</c> (and of the GNU and Microsoft spellings) in
    ///     the <c>message</c> property of the <c>DeprecatedAttr</c> node, already unescaped, in clang 18 and 22. An
    ///     attribute copied from an earlier declaration counts, because the declaration is deprecated all the same.
    /// </remarks>
    /// <param name="node">The declaration JSON node.</param>
    /// <returns>The message, empty, or <see langword="null"/>.</returns>
    private static string? ReadDeprecationMessage(JsonElement node)
    {
        if (!node.TryGetProperty(InnerProperty, out var inner) || inner.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var attribute = inner.EnumerateArray().FirstOrDefault(child => GetKind(child) == DeprecatedAttrKind);
        return attribute.ValueKind == JsonValueKind.Object ? ReadAttributeMessage(attribute) : null;
    }

    /// <summary>Reads the <c>message</c> property of an attribute node.</summary>
    /// <param name="attribute">The attribute node.</param>
    /// <returns>The message, or an empty string when there is none.</returns>
    private static string ReadAttributeMessage(JsonElement attribute) =>
        attribute.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String
            ? message.GetString() ?? string.Empty
            : string.Empty;

    /// <summary>Escapes text for a C++ string literal: a backslash before each backslash and double quote.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The escaped text.</returns>
    private static string EscapeStringLiteralText(string text) =>
        text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);

    // =========================================================================
    // Variables and fields as written
    // =========================================================================

    /// <summary>The decl-specifiers and declared type of a variable or data member, as written.</summary>
    /// <param name="IsConstexpr">Whether the variable is declared <c>constexpr</c>.</param>
    /// <param name="IsInline">Whether <c>inline</c> is written.</param>
    /// <param name="IsConstinit">Whether <c>constinit</c> is written.</param>
    /// <param name="IsThreadLocal">Whether the variable has thread storage duration (<c>thread_local</c>).</param>
    /// <param name="PlaceholderType">The placeholder type as written (<c>auto</c>), or <see langword="null"/>.</param>
    private sealed record VariableSpecifiers(
        bool IsConstexpr,
        bool IsInline,
        bool IsConstinit,
        bool IsThreadLocal,
        string? PlaceholderType);

    /// <summary>
    ///     Reads the decl-specifiers and declared type of a <c>VarDecl</c> (a namespace-scope variable or a static data
    ///     member) or a <c>FieldDecl</c> as written.
    /// </summary>
    /// <remarks>
    ///     clang's <c>inline</c> property of a <c>VarDecl</c> is <c>isInline()</c>, which is also true for a
    ///     <c>static constexpr</c> data member that is only implicitly inline, so <c>inline</c> is read from the head of
    ///     the declaration (see <see cref="ReadDeclarationHead"/>); when the head cannot be read (the name comes from a
    ///     macro, or the header cannot be read), it is taken from the JSON only where it cannot be implicit
    ///     (<paramref name="inlineFallback"/>). clang's <c>constexpr</c> property of a variable is true exactly where
    ///     <c>constexpr</c> is declared, also by a macro the head shows only by its name (<c>FMT_CONSTEXPR</c>), and a
    ///     variable is never implicitly <c>constexpr</c>, so it is taken from the JSON. <c>constinit</c> is a
    ///     <c>ConstInitAttr</c> child and thread storage the <c>tls</c> property, in clang 18 and 22 alike. clang
    ///     reports the deduced type of a variable declared <c>auto</c> (<c>const int</c>), or <c>const auto</c> in a
    ///     template, so a placeholder written before the name replaces it.
    /// </remarks>
    /// <param name="node">The declaration node.</param>
    /// <param name="inlineFallback">Whether the declaration is <c>inline</c> when its head cannot be read.</param>
    /// <returns>The specifiers.</returns>
    private VariableSpecifiers ReadVariableSpecifiers(JsonElement node, bool inlineFallback)
    {
        var head = ReadDeclarationHead(node);
        var isConstinit = node.TryGetProperty(InnerProperty, out var inner) &&
            inner.ValueKind == JsonValueKind.Array &&
            inner.EnumerateArray().Any(child => GetKind(child) == "ConstInitAttr");
        return new VariableSpecifiers(
            GetBoolProperty(node, "constexpr"),
            head?.Specifiers.Contains("inline") ?? inlineFallback,
            isConstinit,
            node.TryGetProperty("tls", out _),
            head?.PlaceholderType);
    }

    /// <summary>Returns the expression children of a declaration: its children that are not the doc comment or an attribute.</summary>
    /// <param name="node">The declaration node.</param>
    /// <returns>The expressions in order: a bit-field's width, then the initializer.</returns>
    private static List<JsonElement> GetExpressionChildren(JsonElement node) =>
        node.TryGetProperty(InnerProperty, out var inner) && inner.ValueKind == JsonValueKind.Array
            ? inner.EnumerateArray().Where(IsInitializerExpression).ToList()
            : [];

    /// <summary>
    ///     Reads the value a variable or data member declaration shows after <c>=</c>: the literal as written for a
    ///     constant, or the whole initializer as written for a declaration with a placeholder type.
    /// </summary>
    /// <remarks>
    ///     A <c>constexpr</c> or <c>constinit</c> declaration shows its initializer only when it is a simple literal
    ///     (see <see cref="ExtractConstexprFieldValue"/>), never a computed value; the literal is shown as written
    ///     (<c>3.14159</c>, <c>0x10</c>), not as clang prints the value (<c>3.1415899999999999</c>, <c>16</c>), and
    ///     clang's value is the fallback when the header cannot be read. A declaration with a placeholder type
    ///     (<c>static constexpr auto value = V;</c>) shows its initializer as written whatever it is, because without
    ///     it the declaration is not valid C++; an initializer longer than <paramref name="maxLength"/> characters, or
    ///     one that cannot be read, is shown as <c>/* ... */</c>. A literal longer than <paramref name="maxLength"/> is
    ///     left out, because a cut literal is not valid C++.
    /// </remarks>
    /// <param name="initializer">The initializer expression node.</param>
    /// <param name="isConstant">Whether the declaration is <c>constexpr</c> or <c>constinit</c>.</param>
    /// <param name="hasPlaceholderType">Whether the declared type is a placeholder.</param>
    /// <param name="maxLength">The longest value shown, in characters.</param>
    /// <returns>The value, or <see langword="null"/> when none is shown.</returns>
    private string? ReadDeclaredValue(JsonElement initializer, bool isConstant, bool hasPlaceholderType, int maxLength)
    {
        var literal = ExtractConstexprFieldValue(initializer);
        if (hasPlaceholderType)
        {
            var text = ReadDefaultArgumentText(initializer) ?? literal ?? ElidedDefaultArgument;
            return text.Length > maxLength ? ElidedDefaultArgument : text;
        }

        if (!isConstant || literal == null)
        {
            return null;
        }

        var written = ReadDefaultArgumentText(initializer) ?? literal;
        return written.Length > maxLength ? null : written;
    }

    /// <summary>Reads the width of a bit-field as written (<c>3</c>, <c>2 + 1</c>), else as clang computed it.</summary>
    /// <remarks>
    ///     The width is the first expression child of a <c>FieldDecl</c> with <c>isBitfield</c>; its range covers the
    ///     expression after the <c>:</c> in clang 18 and 22 alike. When the text cannot be read (a macro), the
    ///     computed <c>ConstantExpr.value</c> is used.
    /// </remarks>
    /// <param name="node">The <c>FieldDecl</c> node.</param>
    /// <returns>The width, or <see langword="null"/> when the field is not a bit-field.</returns>
    private string? ReadBitWidth(JsonElement node)
    {
        if (!GetBoolProperty(node, "isBitfield") || GetExpressionChildren(node) is not [var width, ..])
        {
            return null;
        }

        return ReadRangeSourceText(width) ?? ReadConstantExpressionValue(width) ?? ElidedDefaultArgument;
    }

    /// <summary>
    ///     Restores the qualifier of each dependent template name that clang 18 writes without it in a template
    ///     argument, from the declaration as written: <c>apply&lt;template fn, T...&gt;</c> becomes
    ///     <c>apply&lt;Q::template fn, T...&gt;</c>.
    /// </summary>
    /// <remarks>
    ///     A dependent template name used as a template template argument (<c>Q::template fn</c>) is printed without
    ///     its nested-name-specifier by clang 18, which leaves <c>template fn</c>, not valid C++, while clang 22 prints
    ///     it whole; the JSON holds nothing more of it. So each such name, a <c>template</c> keyword right after
    ///     <c>&lt;</c> or <c>,</c>, is matched in order to the next <c>::template</c> of the same name in the source text
    ///     of the declaration that is not followed by an argument list, and takes that qualifier (see
    ///     <see cref="ReadDependentTemplateQualifier"/>). A type without such a name is returned at once, so the header
    ///     is read only where clang lost a qualifier; when the text cannot be read (a macro or an unreadable header) or
    ///     holds no matching name, the type is kept as clang printed it.
    /// </remarks>
    /// <param name="type">The type as clang prints it.</param>
    /// <param name="node">The declaration JSON node whose range holds the type.</param>
    /// <returns>The type with the qualifiers restored; the same instance when none is missing or none can be read.</returns>
    private string RestoreDependentTemplateQualifiers(string type, JsonElement node)
    {
        if (!type.Contains("template ", StringComparison.Ordinal))
        {
            return type;
        }

        var lost = UnqualifiedDependentTemplateNameRegex().Matches(type);
        if (lost.Count == 0 || ReadRangeSourceText(node) is not { } source)
        {
            return type;
        }

        // Pair each lost name, in order, with the next qualified one of the same name in the header
        var written = WrittenDependentTemplateNameRegex().Matches(source);
        var nextWritten = 0;
        var builder = new StringBuilder(type.Length);
        var copied = 0;
        var restored = false;
        foreach (Match match in lost)
        {
            var name = match.Groups["name"].Value;
            while (nextWritten < written.Count && written[nextWritten].Groups["name"].Value != name)
            {
                nextWritten++;
            }

            if (nextWritten == written.Count)
            {
                break;
            }

            if (ReadDependentTemplateQualifier(source, written[nextWritten++].Index) is { } qualifier)
            {
                builder.Append(type, copied, match.Index - copied).Append(qualifier).Append("::");
                copied = match.Index;
                restored = true;
            }
        }

        return !restored ? type : builder.Append(type, copied, type.Length - copied).ToString();
    }

    /// <summary>
    ///     Reads the nested-name-specifier written before the <c>::</c> of a <c>::template</c>, such as <c>Q</c>,
    ///     <c>mp_quote&lt;F&gt;</c>, or <c>::ns::Q</c>.
    /// </summary>
    /// <remarks>
    ///     The text is scanned back from the <c>::</c> over names, each with its template argument list (matched by its
    ///     angle brackets) and the <c>template</c> keyword of a dependent template component, joined by <c>::</c>, and a
    ///     leading global <c>::</c>, so <c>Q::template nested&lt;T&gt;::template fn</c> keeps
    ///     <c>Q::template nested&lt;T&gt;</c>; it stops at anything else, such as the <c>&lt;</c> or <c>,</c> before the
    ///     template argument. Pure and thread-safe.
    /// </remarks>
    /// <param name="source">The declaration text, with whitespace runs collapsed.</param>
    /// <param name="scope">The index of the <c>::</c> right before <c>template</c>.</param>
    /// <returns>The qualifier, or <see langword="null"/> when no name precedes the <c>::</c>.</returns>
    private static string? ReadDependentTemplateQualifier(string source, int scope)
    {
        var start = scope;
        var index = scope - 1;
        while (true)
        {
            // The template argument list of this component, if any
            index = SkipBackSpaces(source, index);
            if (index >= 0 && source[index] == '>')
            {
                var depth = 0;
                for (; index >= 0; index--)
                {
                    depth += source[index] switch { '>' => 1, '<' => -1, _ => 0 };
                    if (depth == 0)
                    {
                        break;
                    }
                }

                index = SkipBackSpaces(source, index - 1);
            }

            // The name of this component; without one, the qualifier ends at the component before it
            var nameEnd = index;
            while (index >= 0 && (char.IsAsciiLetterOrDigit(source[index]) || source[index] == '_'))
            {
                index--;
            }

            if (index == nameEnd)
            {
                break;
            }

            start = index + 1;

            // A dependent template component is written after the template keyword (Q::template nested<T>::)
            var before = SkipBackSpaces(source, index);
            if (EndsWithTemplateKeyword(source, before))
            {
                before = SkipBackSpaces(source, before - DependentTemplateKeyword.Length);
            }

            // Another component, or the global scope, before this one
            if (before < 1 || source[before] != ':' || source[before - 1] != ':')
            {
                break;
            }

            start = before - 1;
            index = before - 2;
        }

        // A qualifier that is only the global scope operator names nothing
        var qualifier = source[start..scope].Trim();
        return qualifier.Length == 0 || qualifier == "::" ? null : qualifier;
    }

    /// <summary>The <c>template</c> keyword that marks a dependent template name in a nested-name-specifier.</summary>
    private const string DependentTemplateKeyword = "template";

    /// <summary>
    ///     Returns whether the text ending at a position is the whole word <c>template</c>, as written before a dependent
    ///     template component of a nested-name-specifier (<c>Q::template nested&lt;T&gt;::</c>).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="end">The index of the last character of the word.</param>
    /// <returns><see langword="true"/> when the keyword ends there and no identifier character precedes it.</returns>
    private static bool EndsWithTemplateKeyword(string text, int end)
    {
        var start = end - DependentTemplateKeyword.Length + 1;
        return start >= 0 &&
               string.CompareOrdinal(text, start, DependentTemplateKeyword, 0, DependentTemplateKeyword.Length) == 0 &&
               (start == 0 || !(char.IsAsciiLetterOrDigit(text[start - 1]) || text[start - 1] == '_'));
    }

    /// <summary>Returns the index of the last character at or before a position that is not a space.</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The position to start at.</param>
    /// <returns>The index of the last non-space character, or -1.</returns>
    private static int SkipBackSpaces(string text, int index)
    {
        while (index >= 0 && text[index] == ' ')
        {
            index--;
        }

        return index;
    }

    /// <summary>
    ///     Matches a dependent template name that clang 18 prints without its qualifier as a template argument, such as
    ///     <c>template fn</c> in <c>apply&lt;template fn, T...&gt;</c>.
    /// </summary>
    /// <returns>The regular expression; group <c>name</c> is the template name.</returns>
    [GeneratedRegex(@"(?<=[<,]\s*)template (?<name>[A-Za-z_]\w*)(?=\s*(?:\.\.\.)?\s*[,>])")]
    private static partial Regex UnqualifiedDependentTemplateNameRegex();

    /// <summary>
    ///     Matches the <c>::template name</c> of a dependent template name written in a header without an argument list
    ///     after it, as a template template argument is.
    /// </summary>
    /// <returns>The regular expression; it matches from the <c>::</c>, and group <c>name</c> is the template name.</returns>
    [GeneratedRegex(@"::\s*template\s+(?<name>[A-Za-z_]\w*)\b(?!\s*<)")]
    private static partial Regex WrittenDependentTemplateNameRegex();
}
