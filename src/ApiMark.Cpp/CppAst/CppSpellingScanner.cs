// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using System.Numerics;
using System.Text;

namespace ApiMark.Cpp.CppAst;

/// <summary>
///     Scans C++ type and expression spellings, and the header bytes they are sliced from, for template arguments,
///     brackets, and parentheses outside character and string literals, and collapses whitespace outside them.
/// </summary>
/// <remarks>
///     <para>
///         The model's string members hold C++ spellings as clang prints them (<c>Box&lt;'('&gt; (*)(int)</c>), and the
///         parser slices default arguments and template arguments from the header as written
///         (<c>R"x(q)")x"</c>). A literal may hold any bracket, parenthesis, quote, or comma, so every scanner that
///         pairs brackets in such text must step over literals whole; this class holds that single lexical rule set so
///         the parser, the emitter, and the type-link resolver agree on it.
///     </para>
///     <para>
///         A literal is recognized at its opening quote. Encoding prefixes (<c>u8</c>, <c>u</c>, <c>U</c>, <c>L</c>)
///         come before the quote and need no handling. A raw string (<c>R"delim(...)delim"</c>) is recognized only when
///         the identifier token that ends at the quote is exactly <c>R</c>, <c>u8R</c>, <c>uR</c>, <c>UR</c>, or
///         <c>LR</c>, so <c>BUFFER"x"</c> is an ordinary string after an identifier. A raw string has no escapes and
///         ends at <c>)delim"</c>; its delimiter is at most 16 characters. An ordinary literal honors backslash escapes
///         (<c>\'</c>, <c>\"</c>, <c>\\</c>). The
///         <c>'</c> of a digit separator (<c>1'000</c>, <c>0x1'F</c>) does not open a literal; a <c>'</c> after an
///         encoding prefix such as <c>u8'('</c> does. An unterminated literal ends at the end of the text, so a scan
///         always moves forward and never reads out of range.
///     </para>
///     <para>
///         Template arguments nest apart from expressions: the shared <see cref="Nesting"/> state tracks
///         template-argument depth separately from parenthesis, bracket, and brace depth, so a comparison inside
///         <c>Box&lt;(1 &gt; 2)&gt;</c>, <c>TBox&lt;int[N &gt; 1 ? 1 : 2]&gt;</c>, or the unparenthesized
///         <c>Box&lt;1 &lt; 2&gt;</c> neither opens nor closes a list, each <c>&gt;</c> of <c>&gt;&gt;</c> closes one
///         list, and <c>-&gt;</c> closes none. <see cref="FindMatchingParenthesis"/>, <see cref="SkipTemplateArguments"/>,
///         <see cref="FindTopLevel"/>, and <see cref="MaskNestedText"/> are built on it, and the parser drives it over
///         header bytes.
///     </para>
///     <para>
///         All static members are pure and thread-safe, allocate only for the copies <see cref="MaskLiterals"/>,
///         <see cref="MaskNestedText"/>, and <see cref="CollapseWhitespaceOutsideLiterals"/> return, and never throw for
///         in-range offsets.
///     </para>
/// </remarks>
internal static class CppSpellingScanner
{
    /// <summary>
    ///     The character that <see cref="MaskLiterals"/> writes over every character of a literal.
    /// </summary>
    /// <remarks>
    ///     An identifier character is used so a masked literal reads as part of a name: the declarator-group pattern
    ///     of the emitter (<c>[\w:&lt;&gt;, ]*</c>) and the parser's class-qualifier scan still accept
    ///     <c>Box&lt;___&gt;::*</c>, and no masked literal can be taken for a bracket, a parenthesis, or <c>-&gt;</c>.
    /// </remarks>
    internal const char LiteralMask = '_';

    /// <summary>
    ///     The longest delimiter a raw string literal may have, as the C++ standard specifies
    ///     (<c>R"delim(...)delim"</c>).
    /// </summary>
    private const int MaxRawStringDelimiterLength = 16;

    /// <summary>
    ///     Returns the offset just after the character or string literal whose opening quote is at an offset of a
    ///     type or expression spelling.
    /// </summary>
    /// <remarks>
    ///     Bracket scanners call it when they meet a <c>'</c> or <c>"</c>, so a bracket, parenthesis, or comma inside
    ///     a literal such as <c>'('</c> or <c>"a)b"</c> is never counted. See the class remarks for the lexical rules.
    /// </remarks>
    /// <param name="text">The spelling. May be empty.</param>
    /// <param name="quoteIndex">The offset of a <c>'</c> or <c>"</c>; any offset in <c>[0, text.Length)</c>.</param>
    /// <returns>
    ///     The offset after the closing quote, the length of the text when the literal is not closed, or -1 when the
    ///     character at <paramref name="quoteIndex"/> is not a quote or does not open a literal (a digit separator).
    /// </returns>
    internal static int SkipLiteral(ReadOnlySpan<char> text, int quoteIndex) => SkipLiteralCore(text, quoteIndex);

    /// <summary>
    ///     Returns the offset just after the character or string literal whose opening quote is at an offset of the
    ///     UTF-8 bytes of a header.
    /// </summary>
    /// <remarks>
    ///     The same rules as the character overload apply, so a header slice and a clang spelling are lexed alike. A
    ///     byte of a multi-byte UTF-8 sequence is 0x80 or above and never equals an ASCII quote, backslash, or
    ///     parenthesis, so non-ASCII text inside or around a literal is scanned safely.
    /// </remarks>
    /// <param name="source">The header bytes. May be empty.</param>
    /// <param name="quoteIndex">The offset of a <c>'</c> or <c>"</c>; any offset in <c>[0, source.Length)</c>.</param>
    /// <returns>
    ///     The offset after the closing quote, the length of the bytes when the literal is not closed, or -1 when the
    ///     byte at <paramref name="quoteIndex"/> is not a quote or does not open a literal (a digit separator).
    /// </returns>
    internal static int SkipLiteral(ReadOnlySpan<byte> source, int quoteIndex) => SkipLiteralCore(source, quoteIndex);

    /// <summary>
    ///     Returns a copy of a spelling in which every character of every literal, quotes included, is replaced by
    ///     <see cref="LiteralMask"/>.
    /// </summary>
    /// <remarks>
    ///     The copy has the same length, so a scanner that does not know about literals (a regular expression, an
    ///     <c>IndexOf</c> search, or a bracket counter) can search the copy and slice the original at the same offsets:
    ///     <c>Box&lt;'('&gt; (*)(int)</c> becomes <c>Box&lt;___&gt; (*)(int)</c>. An encoding prefix stays, as it is an
    ///     identifier (<c>u8'('</c> becomes <c>u8___</c>); a digit separator is not a literal and stays.
    /// </remarks>
    /// <param name="text">The spelling. Must not be null.</param>
    /// <returns>The masked copy, or <paramref name="text"/> itself when it holds no quote.</returns>
    internal static string MaskLiterals(string text)
    {
        // Most spellings hold no literal: return them without a copy
        if (text.AsSpan().IndexOfAny('\'', '"') < 0)
        {
            return text;
        }

        // Overwrite each literal from its opening quote to its end, stepping over it whole
        var chars = text.ToCharArray();
        var i = 0;
        while (i < chars.Length)
        {
            var literalEnd = chars[i] is '\'' or '"' ? SkipLiteral(text, i) : -1;
            if (literalEnd < 0)
            {
                i++;
                continue;
            }

            chars.AsSpan(i, literalEnd - i).Fill(LiteralMask);
            i = literalEnd;
        }

        return new string(chars);
    }

    /// <summary>
    ///     Returns a copy of a spelling in which every run of whitespace outside character and string literals is
    ///     replaced by one space, with the runs at the start and end removed.
    /// </summary>
    /// <remarks>
    ///     A literal is copied whole, so the whitespace inside it, which is part of its value, is kept:
    ///     <c>noexcept(sizeof(TextBox&lt;"a  b"&gt;)  &gt; 0)</c> becomes <c>noexcept(sizeof(TextBox&lt;"a  b"&gt;) &gt; 0)</c>,
    ///     where a plain whitespace collapse would name another specialization (<c>"a b"</c>). Whitespace is any
    ///     character for which <see cref="char.IsWhiteSpace(char)"/> holds, as for the regular expression <c>\s</c>.
    /// </remarks>
    /// <param name="text">The spelling. Must not be null.</param>
    /// <returns>The collapsed and trimmed copy; empty when the text holds only whitespace.</returns>
    internal static string CollapseWhitespaceOutsideLiterals(string text)
    {
        var builder = new StringBuilder(text.Length);
        var pendingSpace = false;
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];

            // A whitespace run becomes one space, written only when more text follows it
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = builder.Length > 0;
                i++;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            // A literal keeps its whitespace: copy it whole
            var literalEnd = c is '\'' or '"' ? SkipLiteral(text, i) : -1;
            var end = literalEnd >= 0 ? literalEnd : i + 1;
            builder.Append(text, i, end - i);
            i = end;
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Returns the offset of the <c>)</c> that matches the <c>(</c> at an offset of a spelling, counting nested
    ///     parentheses, brackets, and braces and stepping over literals whole.
    /// </summary>
    /// <remarks>
    ///     Used to step over a parenthesized expression, type specifier, or parameter list whole, so
    ///     <c>decltype(')')</c>, <c>noexcept(sizeof(Box&lt;')'&gt;) &gt; 0)</c>, <c>(Box&lt;(1 &gt; 2)&gt;, int)</c>, and
    ///     <c>(a &lt; b)</c> close at their last <c>)</c>. The scan follows the <see cref="Nesting"/> rules, so it
    ///     agrees with every other scanner of this class; angle brackets never change the parenthesis count.
    /// </remarks>
    /// <param name="text">The spelling.</param>
    /// <param name="open">The offset of the opening <c>(</c>; any offset in <c>[0, text.Length)</c>.</param>
    /// <returns>The offset of the matching <c>)</c>, or -1 when it is not closed.</returns>
    internal static int FindMatchingParenthesis(ReadOnlySpan<char> text, int open)
    {
        // Step over the opening parenthesis, then advance until the parentheses and brackets opened by it are closed
        var nesting = default(Nesting);
        var i = nesting.Advance(text, open);
        while (i < text.Length)
        {
            var c = text[i];
            var next = nesting.Advance(text, i);
            if (c == ')' && nesting.GroupDepth + nesting.ExpressionDepth == 0)
            {
                return i;
            }

            i = next;
        }

        return -1;
    }

    /// <summary>
    ///     Returns the offset just after the <c>&gt;</c> that closes the template-argument list opened at an offset of
    ///     a spelling, stepping over expressions and literals whole.
    /// </summary>
    /// <remarks>
    ///     The scan follows the <see cref="Nesting"/> rules: a <c>&gt;</c> inside <c>(N &gt; 2)</c>,
    ///     <c>int[N &gt; 1 ? 1 : 2]</c>, <c>bool{2 &gt; 1}</c>, or a literal such as <c>'&gt;'</c> does not close the
    ///     list; an unparenthesized <c>1 &lt; 2</c>, <c>1 &lt;&lt; 2</c>, or <c>a &lt;= b</c> opens none; each
    ///     <c>&gt;</c> of <c>&gt;&gt;</c> closes one list; and <c>p-&gt;x</c> closes nothing. So
    ///     <c>Box&lt;'('&gt;</c>, <c>Box&lt;(1 &gt; 2)&gt;</c>, <c>Box&lt;1 &lt; 2&gt;</c>, and
    ///     <c>TBox&lt;Box&lt;(1 &gt; 2)&gt;&gt;</c> are each skipped whole. The <c>&lt;</c> at
    ///     <paramref name="open"/> always opens the list, whatever surrounds it.
    /// </remarks>
    /// <param name="text">The spelling.</param>
    /// <param name="open">The offset of the opening <c>&lt;</c>; any offset in <c>[0, text.Length)</c>.</param>
    /// <returns>
    ///     The offset after the closing <c>&gt;</c>, or the length of the text when it is not closed (including when a
    ///     <c>)</c>, <c>]</c>, or <c>}</c> opened before the list ends it first).
    /// </returns>
    internal static int SkipTemplateArguments(ReadOnlySpan<char> text, int open)
    {
        // The known opener starts the list; advance until the list is closed
        var nesting = default(Nesting);
        nesting.OpenTemplate();
        var i = open + 1;
        while (i < text.Length)
        {
            var c = text[i];
            i = nesting.Advance(text, i);
            if (nesting.TemplateDepth == 0)
            {
                return c == '>' ? i : text.Length;
            }
        }

        return text.Length;
    }

    /// <summary>
    ///     Returns the offset of the first occurrence of a character outside template arguments, parentheses,
    ///     brackets, braces, and literals in a spelling.
    /// </summary>
    /// <remarks>
    ///     Used to find the array bounds of a type at the top level, so <c>std::unique_ptr&lt;int[]&gt;</c> has none,
    ///     <c>Box&lt;')'&gt;[2]</c> has them at its last <c>[</c>, and <c>Box&lt;(1 &gt; 2)&gt;[2]</c>,
    ///     <c>Box&lt;1 &lt; 2&gt;[2]</c>, and <c>TBox&lt;int[N &gt; 1 ? 1 : 2]&gt;[2]</c> have them after the template
    ///     arguments. The scan follows the <see cref="Nesting"/> rules, so template-argument depth and
    ///     parenthesis, bracket, and brace depth are tracked apart.
    /// </remarks>
    /// <param name="text">The spelling.</param>
    /// <param name="target">The character to find; it should not be a quote.</param>
    /// <returns>The offset, or -1 when the character does not occur at the top level.</returns>
    internal static int FindTopLevel(ReadOnlySpan<char> text, char target)
    {
        var nesting = default(Nesting);
        var i = 0;
        while (i < text.Length)
        {
            // The target counts only where nothing is open; a literal holding it is stepped over whole by Advance
            if (text[i] == target && nesting.IsTopLevel)
            {
                return i;
            }

            i = nesting.Advance(text, i);
        }

        return -1;
    }

    /// <summary>
    ///     Returns a copy of a spelling in which the literals, the content of every outermost template-argument list,
    ///     and the content of every expression opened outside template arguments are replaced by
    ///     <see cref="LiteralMask"/>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The copy has the same length, so a scanner that searches it for declarator structure (a regular
    ///         expression, an <c>IndexOf</c> search) can slice the original at the same offsets. The outer
    ///         <c>&lt;</c> and <c>&gt;</c> of a template-argument list and the outer delimiters of an expression are
    ///         kept: <c>Box&lt;(1 &gt; 2)&gt; (*)(int)</c> becomes <c>Box&lt;_______&gt; (*)(int)</c>,
    ///         <c>decltype(a &lt; b)[2]</c> becomes <c>decltype(_____)[_]</c>, and <c>Box&lt;'('&gt;</c> becomes
    ///         <c>Box&lt;___&gt;</c>.
    ///     </para>
    ///     <para>
    ///         Every <c>(</c> left in the copy is therefore a declarator group, a parameter list, or the opener of a
    ///         type specifier such as <c>decltype(</c> or <c>_Atomic(</c>, never a parenthesis of a template argument or
    ///         of an expression. The scan follows the <see cref="Nesting"/> rules.
    ///     </para>
    /// </remarks>
    /// <param name="text">The spelling. Must not be null.</param>
    /// <returns>The masked copy, the same length as <paramref name="text"/>.</returns>
    internal static string MaskNestedText(string text)
    {
        var chars = text.ToCharArray();
        var nesting = default(Nesting);
        var i = 0;
        while (i < chars.Length)
        {
            // Advance one token, noting whether it starts or ends outside every template list and expression
            var isLiteral = chars[i] is '\'' or '"' && SkipLiteral(text, i) >= 0;
            var outsideBefore = nesting.TemplateDepth == 0 && nesting.ExpressionDepth == 0;
            var next = nesting.Advance(text, i);
            var outsideAfter = nesting.TemplateDepth == 0 && nesting.ExpressionDepth == 0;

            // A literal, or a token wholly inside a template list or an expression, is masked; an outer opener or
            // closer and the declarator text around them are kept
            if (isLiteral || (!outsideBefore && !outsideAfter))
            {
                chars.AsSpan(i, next - i).Fill(LiteralMask);
            }

            i = next;
        }

        return new string(chars);
    }

    /// <summary>
    ///     Reads the qualifier chain that ends just before a <c>::*</c> of a masked type spelling: the class of a member
    ///     pointer, as its components (identifiers, each optionally followed by template arguments) from the outermost.
    /// </summary>
    /// <remarks>
    ///     The chain of <c>int ns::Box&lt;_&gt;::Inner::*</c> has the components <c>ns</c>, <c>Box&lt;_&gt;</c>, and
    ///     <c>Inner</c>. A leading global qualifier (<c>::Box::*</c>) is not a component and stays before the chain
    ///     (see <see cref="HasGlobalQualifier"/>). The parser uses it to write member-pointer classes relative to the enclosing scopes, and the type-link
    ///     resolver to link the class of a member pointer. Pure and thread-safe.
    /// </remarks>
    /// <param name="masked">The spelling masked by <see cref="MaskNestedText"/>, so template arguments are masked.</param>
    /// <param name="star">The offset of the <c>::*</c>, in <c>[0, masked.Length)</c>.</param>
    /// <param name="chainStart">The offset where the chain starts; <paramref name="star"/> when there is no chain.</param>
    /// <returns>The start and end offsets of each component, outermost first; empty when no chain precedes the <c>::*</c>.</returns>
    internal static List<(int Start, int End)> ReadQualifierChain(string masked, int star, out int chainStart)
    {
        var components = new List<(int Start, int End)>();
        var end = star;
        chainStart = star;
        while (true)
        {
            // A component's template arguments are masked, so the matching < is the last one before its >
            var position = end;
            if (position > 0 && masked[position - 1] == '>')
            {
                position = masked.LastIndexOf('<', position - 1);
                if (position < 0)
                {
                    break;
                }
            }

            var identifierEnd = position;
            while (position > 0 && (char.IsLetterOrDigit(masked[position - 1]) || masked[position - 1] == '_'))
            {
                position--;
            }

            if (position == identifierEnd)
            {
                break;
            }

            components.Insert(0, (position, end));
            chainStart = position;
            if (position < 2 || masked[position - 1] != ':' || masked[position - 2] != ':')
            {
                break;
            }

            end = position - 2;
        }

        return components;
    }

    /// <summary>
    ///     Returns whether the qualifier chain read by <see cref="ReadQualifierChain"/> starts with a global qualifier:
    ///     a <c>::</c> just before it that follows no name, as in <c>int ::Box::*</c> or <c>void (::ns::Box::*)()</c>.
    /// </summary>
    /// <remarks>
    ///     clang 22 keeps a global qualifier as written in a member-pointer class (<c>int ::ns::Widget::*</c>), and it is
    ///     part of the class, not of the type before it. A <c>::</c> after a name, a template-argument list, or a group
    ///     (<c>decltype(x)::Box::*</c>) is not a global qualifier. Pure and thread-safe.
    /// </remarks>
    /// <param name="masked">The spelling masked by <see cref="MaskNestedText"/>.</param>
    /// <param name="chainStart">The offset where the chain starts, as returned by <see cref="ReadQualifierChain"/>.</param>
    /// <returns><see langword="true"/> when the two characters before <paramref name="chainStart"/> are a global <c>::</c>.</returns>
    internal static bool HasGlobalQualifier(string masked, int chainStart)
    {
        if (chainStart < 2 || chainStart > masked.Length || masked[chainStart - 1] != ':' || masked[chainStart - 2] != ':')
        {
            return false;
        }

        // A :: that follows a name, template arguments, or a group qualifies what is before it, so it is not global
        if (chainStart == 2)
        {
            return true;
        }

        var before = masked[chainStart - 3];
        return !(char.IsLetterOrDigit(before) || before is '_' or '>' or ')' or ']' or ':');
    }

    /// <summary>
    ///     The nesting state of a left-to-right scan of a C++ type or expression spelling, or of the header bytes it is
    ///     sliced from: the template-argument lists, expressions, and declarator groups open at the scan position.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Every bracket scanner of the C++ front end advances one of these token by token, so the parser, the
    ///         emitter, and the type-link resolver share one rule set. Template-argument depth is tracked apart from
    ///         parenthesis, bracket, and brace depth, because a <c>&gt;</c> inside <c>Box&lt;(1 &gt; 2)&gt;</c> is a
    ///         comparison while the <c>&gt;</c> after it closes the list; a single counter for both would end
    ///         <c>Box&lt;(1 &gt; 2)&gt;[2]</c> one level too deep.
    ///     </para>
    ///     <para>
    ///         The rules, for the token at the scan position (see <see cref="Advance(ReadOnlySpan{char}, int)"/>):
    ///     </para>
    ///     <list type="number">
    ///       <item>A character or string literal is one token and changes nothing (see <see cref="SkipLiteral(ReadOnlySpan{char}, int)"/>).</item>
    ///       <item><c>-&gt;</c> is one token and changes nothing, so a trailing return closes no list.</item>
    ///       <item>
    ///         A <c>(</c> opens an expression when a template-argument list or an expression is open, or when it
    ///         follows an identifier character (<c>decltype(</c>, <c>noexcept(</c>, <c>sizeof(</c>, <c>_Atomic(</c>,
    ///         <c>__attribute__((</c>); otherwise it opens a declarator group or a parameter list, inside which template
    ///         arguments are tracked again (<c>void (*)(Box&lt;int&gt;)</c>, <c>(Box&lt;(1 &gt; 2)&gt;::*)</c>).
    ///       </item>
    ///       <item>A <c>[</c> or <c>{</c> always opens an expression, so <c>int[N &gt; 1 ? 1 : 2]</c> and <c>bool{2 &gt; 1}</c> nest.</item>
    ///       <item>
    ///         A <c>)</c>, <c>]</c>, or <c>}</c> closes the innermost expression when one is open; otherwise it closes a
    ///         declarator group, and any template-argument list still open was misread (a list cannot span the
    ///         group's closer), so its depth is reset to zero. A closer with nothing open changes nothing.
    ///       </item>
    ///       <item>
    ///         Outside expressions, <c>&lt;&lt;</c>, <c>&lt;&lt;=</c>, <c>&lt;=</c>, and <c>&lt;=&gt;</c> are operators,
    ///         each one token. A <c>&lt;</c> with whitespace on both sides, or after a number, <c>)</c>, or <c>]</c>, is
    ///         less-than; clang prints <c>Box&lt;1 &lt; 2&gt;</c>, <c>IBox&lt;1 &lt;&lt; 2&gt;</c>, and
    ///         <c>Box&lt;a &lt;= b&gt;</c> without parentheses. Any other <c>&lt;</c>, such as one directly after a
    ///         name as clang prints every template-id, opens a template-argument list.
    ///       </item>
    ///       <item>Outside expressions, a <c>&gt;</c> closes one open template-argument list, so each <c>&gt;</c> of <c>&gt;&gt;</c> closes one.</item>
    ///       <item>Inside an expression, <c>&lt;</c> and <c>&gt;</c> are operators and change nothing.</item>
    ///     </list>
    ///     <para>
    ///         The spacing rule for <c>&lt;</c> is exact for clang's spellings, which write every template-id with no
    ///         space before its <c>&lt;</c>. Header text may be spelled differently and then is misread: a template-id
    ///         written with spaces around its <c>&lt;</c> (<c>S&lt;V &lt; int &gt; &gt;</c>) reads as a less-than, so
    ///         its <c>&gt;</c> closes the enclosing list, and <c>S&lt;Box&lt;N&lt;2&gt;&gt;</c>, written without
    ///         spaces, reads like nested template-ids and does not close. A caller that scans header text checks what
    ///         follows the closing <c>&gt;</c> and falls back to clang's spelling when the list was misread (see
    ///         <c>ClangAstParser.ReadTemplateArgumentText</c>). The value is a mutable state owned by one scan; it is
    ///         not thread-safe, and each scan uses its own.
    ///     </para>
    /// </remarks>
    internal record struct Nesting
    {
        /// <summary>Gets the number of template-argument lists open in the current type context.</summary>
        public int TemplateDepth { get; private set; }

        /// <summary>
        ///     Gets the number of expressions open: parentheses, brackets, and braces in which <c>&lt;</c> and
        ///     <c>&gt;</c> are operators.
        /// </summary>
        public int ExpressionDepth { get; private set; }

        /// <summary>
        ///     Gets the number of declarator groups and parameter lists open: parentheses opened in a type context
        ///     with no template-argument list open.
        /// </summary>
        public int GroupDepth { get; private set; }

        /// <summary>Gets a value indicating whether nothing is open at the scan position.</summary>
        public readonly bool IsTopLevel => TemplateDepth == 0 && ExpressionDepth == 0 && GroupDepth == 0;

        /// <summary>
        ///     Opens a template-argument list for a <c>&lt;</c> the caller already knows to be an opener, such as the
        ///     one that starts the scan of <see cref="SkipTemplateArguments"/>, whatever whitespace surrounds it.
        /// </summary>
        public void OpenTemplate() => TemplateDepth++;

        /// <summary>
        ///     Steps over the token at an offset of a spelling and updates the depths by the rules in the type
        ///     remarks.
        /// </summary>
        /// <param name="text">The spelling.</param>
        /// <param name="index">The offset of the token; must be in <c>[0, text.Length)</c>.</param>
        /// <returns>The offset just after the token; always greater than <paramref name="index"/>.</returns>
        public int Advance(ReadOnlySpan<char> text, int index) => AdvanceCore(text, index);

        /// <summary>
        ///     Steps over the token at an offset of the UTF-8 bytes of a header and updates the depths by the same rules
        ///     as the character overload.
        /// </summary>
        /// <param name="source">The header bytes.</param>
        /// <param name="index">The offset of the token; must be in <c>[0, source.Length)</c>.</param>
        /// <returns>The offset just after the token; always greater than <paramref name="index"/>.</returns>
        public int Advance(ReadOnlySpan<byte> source, int index) => AdvanceCore(source, index);

        /// <summary>
        ///     Steps over one token of a sequence of UTF-16 characters or UTF-8 bytes; the single implementation of the
        ///     rules for both overloads of <see cref="Advance(ReadOnlySpan{char}, int)"/>.
        /// </summary>
        /// <typeparam name="T">The code unit: <see cref="char"/> or <see cref="byte"/>.</typeparam>
        /// <param name="text">The code units.</param>
        /// <param name="index">The offset of the token.</param>
        /// <returns>The offset just after the token.</returns>
        private int AdvanceCore<T>(ReadOnlySpan<T> text, int index)
            where T : unmanaged, IBinaryInteger<T>
        {
            var c = At(text, index);
            switch (c)
            {
                case '\'' or '"' when SkipLiteralCore(text, index) is var literalEnd and >= 0:
                    // A literal may hold any bracket: step over it whole
                    return literalEnd;

                case '-' when index + 1 < text.Length && At(text, index + 1) == '>':
                    // An arrow is one token and closes no template-argument list
                    return index + 2;

                case '(':
                    // A parenthesis is an expression inside arguments or after a name; otherwise a group
                    if (TemplateDepth > 0 || ExpressionDepth > 0 || (index > 0 && IsIdentifierCharacter(At(text, index - 1))))
                    {
                        ExpressionDepth++;
                    }
                    else
                    {
                        GroupDepth++;
                    }

                    return index + 1;

                case '[' or '{':
                    ExpressionDepth++;
                    return index + 1;

                case ')' or ']' or '}':
                    Close();
                    return index + 1;

                case '<' when ExpressionDepth == 0:
                    return AdvanceLess(text, index);

                case '>' when ExpressionDepth == 0 && TemplateDepth > 0:
                    TemplateDepth--;
                    return index + 1;

                default:
                    return index + 1;
            }
        }

        /// <summary>
        ///     Closes the innermost expression, or else the innermost declarator group, dropping any template-argument
        ///     list left open inside the group.
        /// </summary>
        private void Close()
        {
            if (ExpressionDepth > 0)
            {
                ExpressionDepth--;
                return;
            }

            // A list cannot span the closer of the group it was opened in: its '<' was a comparison
            TemplateDepth = 0;
            if (GroupDepth > 0)
            {
                GroupDepth--;
            }
        }

        /// <summary>
        ///     Steps over a <c>&lt;</c> outside expressions: an operator token (<c>&lt;&lt;</c>, <c>&lt;&lt;=</c>,
        ///     <c>&lt;=</c>, <c>&lt;=&gt;</c>), a less-than, or the opener of a template-argument list.
        /// </summary>
        /// <typeparam name="T">The code unit: <see cref="char"/> or <see cref="byte"/>.</typeparam>
        /// <param name="text">The code units.</param>
        /// <param name="index">The offset of the <c>&lt;</c>.</param>
        /// <returns>The offset just after the token.</returns>
        private int AdvanceLess<T>(ReadOnlySpan<T> text, int index)
            where T : unmanaged, IBinaryInteger<T>
        {
            // An operator spelled with '<' is one token and opens nothing
            var second = index + 1 < text.Length ? At(text, index + 1) : '\0';
            if (second is '<' or '=')
            {
                var third = index + 2 < text.Length ? At(text, index + 2) : '\0';
                return index + ((second, third) is ('<', '=') or ('=', '>') ? 3 : 2);
            }

            // A spaced '<', or one after a number or a closer, is less-than; any other opens a list
            var previous = index > 0 ? At(text, index - 1) : '\0';
            var isLessThan = (IsAsciiWhiteSpace(previous) && IsAsciiWhiteSpace(second)) ||
                previous is ')' or ']' ||
                FollowsNumber(text, index);
            if (!isLessThan)
            {
                TemplateDepth++;
            }

            return index + 1;
        }

        /// <summary>
        ///     Returns whether a character is ASCII whitespace: a space, tab, line feed, carriage return, vertical tab,
        ///     or form feed.
        /// </summary>
        /// <remarks>
        ///     Only ASCII is accepted because a UTF-8 byte read as a character (see <see cref="At{T}"/>) may equal a
        ///     non-ASCII whitespace character such as U+00A0 while being part of a multi-byte sequence.
        /// </remarks>
        /// <param name="c">The character.</param>
        /// <returns><see langword="true"/> for ASCII whitespace.</returns>
        private static bool IsAsciiWhiteSpace(char c) => c is ' ' or '\t' or '\n' or '\r' or '\v' or '\f';
    }

    /// <summary>
    ///     Lexes the literal whose opening quote is at an offset of a sequence of UTF-16 characters or UTF-8 bytes.
    /// </summary>
    /// <remarks>
    ///     One generic implementation serves both overloads of <see cref="SkipLiteral(ReadOnlySpan{char}, int)"/>, so
    ///     the lexical rules exist only once; each unit is read as a character code (see <see cref="At{T}"/>), which
    ///     for ASCII is the same in both encodings.
    /// </remarks>
    /// <typeparam name="T">The code unit: <see cref="char"/> or <see cref="byte"/>.</typeparam>
    /// <param name="text">The code units.</param>
    /// <param name="quoteIndex">The offset of the possible opening quote.</param>
    /// <returns>The offset after the literal, the length when it is not closed, or -1 when no literal opens there.</returns>
    private static int SkipLiteralCore<T>(ReadOnlySpan<T> text, int quoteIndex)
        where T : unmanaged, IBinaryInteger<T>
    {
        // Only a quote can open a literal, and the quote of a digit separator does not
        if ((uint)quoteIndex >= (uint)text.Length)
        {
            return -1;
        }

        var quote = At(text, quoteIndex);
        if (quote is not ('\'' or '"') || (quote == '\'' && FollowsNumber(text, quoteIndex)))
        {
            return -1;
        }

        // A raw string has no escapes and ends at its own terminator
        if (quote == '"' && IsRawStringPrefix(text, quoteIndex) && SkipRawStringLiteral(text, quoteIndex) is var rawEnd and >= 0)
        {
            return rawEnd;
        }

        // An ordinary literal ends at the next unescaped quote of the same kind
        var i = quoteIndex + 1;
        while (i < text.Length)
        {
            var c = At(text, i);
            if (c == quote)
            {
                return i + 1;
            }

            i += c == '\\' ? 2 : 1;
        }

        return text.Length;
    }

    /// <summary>
    ///     Returns the offset just after a raw string literal whose opening quote, after its <c>R</c> prefix, is at an
    ///     offset.
    /// </summary>
    /// <remarks>
    ///     The delimiter is the text between the quote and the first <c>(</c>: at most
    ///     <see cref="MaxRawStringDelimiterLength"/> characters, none of them a space, parenthesis, backslash, or control
    ///     character. Text that breaks these rules is not a raw string, and the caller lexes it as an ordinary string.
    /// </remarks>
    /// <typeparam name="T">The code unit: <see cref="char"/> or <see cref="byte"/>.</typeparam>
    /// <param name="text">The code units.</param>
    /// <param name="quoteIndex">The offset of the opening quote.</param>
    /// <returns>
    ///     The offset after the closing <c>)delim"</c>, the length when it is not closed, or -1 when the text after
    ///     the quote has no valid delimiter.
    /// </returns>
    private static int SkipRawStringLiteral<T>(ReadOnlySpan<T> text, int quoteIndex)
        where T : unmanaged, IBinaryInteger<T>
    {
        // Read the delimiter up to the opening parenthesis
        var open = quoteIndex + 1;
        while (open < text.Length && At(text, open) != '(')
        {
            var c = At(text, open);
            if (open - quoteIndex - 1 >= MaxRawStringDelimiterLength || c is ' ' or ')' or '\\' or < ' ' or '\x7F')
            {
                return -1;
            }

            open++;
        }

        if (open >= text.Length)
        {
            return -1;
        }

        // The literal ends at the first ")delim\"" after the opening parenthesis
        var delimiter = text[(quoteIndex + 1)..open];
        for (var i = open + 1; i + delimiter.Length + 1 < text.Length; i++)
        {
            if (At(text, i) == ')' &&
                text.Slice(i + 1, delimiter.Length).SequenceEqual(delimiter) &&
                At(text, i + delimiter.Length + 1) == '"')
            {
                return i + delimiter.Length + 2;
            }
        }

        return text.Length;
    }

    /// <summary>
    ///     Returns whether the identifier token that ends just before a <c>"</c> is a raw string prefix: exactly
    ///     <c>R</c>, <c>u8R</c>, <c>uR</c>, <c>UR</c>, or <c>LR</c>.
    /// </summary>
    /// <remarks>
    ///     The whole token is compared, not only the last character, so <c>BUFFER"x"</c> (an identifier followed by an
    ///     ordinary string) is not taken for a raw string.
    /// </remarks>
    /// <typeparam name="T">The code unit: <see cref="char"/> or <see cref="byte"/>.</typeparam>
    /// <param name="text">The code units.</param>
    /// <param name="quoteIndex">The offset of the <c>"</c>.</param>
    /// <returns><see langword="true"/> when the quote opens a raw string literal.</returns>
    private static bool IsRawStringPrefix<T>(ReadOnlySpan<T> text, int quoteIndex)
        where T : unmanaged, IBinaryInteger<T>
    {
        // Walk back over the identifier characters to the start of the token
        var start = quoteIndex;
        while (start > 0 && IsIdentifierCharacter(At(text, start - 1)))
        {
            start--;
        }

        // Compare the token with the five prefixes; its last character must be R
        return (quoteIndex - start) switch
        {
            1 => At(text, start) == 'R',
            2 => At(text, start) is 'u' or 'U' or 'L' && At(text, start + 1) == 'R',
            3 => At(text, start) == 'u' && At(text, start + 1) == '8' && At(text, start + 2) == 'R',
            _ => false,
        };
    }

    /// <summary>
    ///     Returns whether the token that ends just before an offset is a preprocessing number, so the character at the
    ///     offset continues or follows a number: a <c>'</c> there is a digit separator (as in <c>1'000</c> or
    ///     <c>0x1'F</c>) rather than the opening quote of a character literal, and a <c>&lt;</c> there is a less-than
    ///     operator (as in <c>1&lt;2</c>) rather than the opener of a template-argument list.
    /// </summary>
    /// <remarks>
    ///     The token is a number when it starts with a digit, or with a <c>.</c> followed by a digit. The token is
    ///     found by walking back over letters, digits, <c>_</c>, <c>.</c>, and <c>'</c>, and its first character is
    ///     checked rather than only the one before the offset, so the encoding prefix of <c>u8'('</c>, which ends in a
    ///     digit, still opens a literal, and the name <c>Box2&lt;int&gt;</c> still opens a list.
    /// </remarks>
    /// <typeparam name="T">The code unit: <see cref="char"/> or <see cref="byte"/>.</typeparam>
    /// <param name="text">The code units.</param>
    /// <param name="index">The offset of the character after the token.</param>
    /// <returns><see langword="true"/> when a number ends just before the offset.</returns>
    private static bool FollowsNumber<T>(ReadOnlySpan<T> text, int index)
        where T : unmanaged, IBinaryInteger<T>
    {
        // Walk back over the preprocessing-number characters to the start of the token
        var start = index;
        while (start > 0 && (IsIdentifierCharacter(At(text, start - 1)) || At(text, start - 1) is '.' or '\''))
        {
            start--;
        }

        // A number starts with a digit, or with a '.' followed by a digit
        if (start == index)
        {
            return false;
        }

        var first = At(text, start);
        return char.IsAsciiDigit(first) ||
            (first == '.' && start + 1 < index && char.IsAsciiDigit(At(text, start + 1)));
    }

    /// <summary>Returns whether a character can be part of an identifier or a preprocessing number: an ASCII letter, a digit, or <c>_</c>.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for an identifier character.</returns>
    private static bool IsIdentifierCharacter(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';

    /// <summary>
    ///     Returns the code unit at an offset as a <see cref="char"/>, so the lexer compares UTF-16 characters and
    ///     UTF-8 bytes against the same ASCII constants.
    /// </summary>
    /// <remarks>
    ///     A UTF-8 byte of 0x80 or above becomes a character of the same value, which never equals an ASCII
    ///     delimiter, quote, or identifier character.
    /// </remarks>
    /// <typeparam name="T">The code unit: <see cref="char"/> or <see cref="byte"/>.</typeparam>
    /// <param name="text">The code units.</param>
    /// <param name="index">The offset; must be in range.</param>
    /// <returns>The code unit as a character.</returns>
    private static char At<T>(ReadOnlySpan<T> text, int index)
        where T : unmanaged, IBinaryInteger<T> =>
        (char)ushort.CreateTruncating(text[index]);
}
