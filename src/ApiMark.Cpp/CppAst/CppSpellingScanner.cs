// Copyright (c) DemaConsulting LLC. All rights reserved.
// Licensed under the MIT License.

using System.Numerics;
using System.Text;

namespace ApiMark.Cpp.CppAst;

/// <summary>
///     Scans C++ type and expression spellings, and the header bytes they are sliced from, for brackets and
///     parentheses outside character and string literals, and collapses whitespace outside them.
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
///         All members are pure and thread-safe, allocate only for the copies <see cref="MaskLiterals"/> and
///         <see cref="CollapseWhitespaceOutsideLiterals"/> return, and never throw for in-range offsets.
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
    ///     parentheses and stepping over literals whole.
    /// </summary>
    /// <remarks>
    ///     Used to step over a parenthesized expression, type specifier, or parameter list whole, so
    ///     <c>decltype(')')</c> and <c>noexcept(sizeof(Box&lt;')'&gt;) &gt; 0)</c> close at their last <c>)</c>.
    /// </remarks>
    /// <param name="text">The spelling.</param>
    /// <param name="open">The offset of the opening <c>(</c>; any offset in <c>[0, text.Length)</c>.</param>
    /// <returns>The offset of the matching <c>)</c>, or -1 when it is not closed.</returns>
    internal static int FindMatchingParenthesis(ReadOnlySpan<char> text, int open)
    {
        var depth = 0;
        var i = open;
        while (i < text.Length)
        {
            var c = text[i];

            // A literal may hold parentheses: step over it whole
            if (c is '\'' or '"' && SkipLiteral(text, i) is var literalEnd and >= 0)
            {
                i = literalEnd;
                continue;
            }

            if (c == '(')
            {
                depth++;
            }
            else if (c == ')' && --depth == 0)
            {
                return i;
            }

            i++;
        }

        return -1;
    }

    /// <summary>
    ///     Returns the offset just after the <c>&gt;</c> that closes the template-argument list opened at an offset of
    ///     a spelling, stepping over parenthesized expressions and literals whole.
    /// </summary>
    /// <remarks>
    ///     A <c>&gt;</c> inside <c>(N &gt; 2)</c> or inside a literal such as <c>'&gt;'</c> or <c>"a&gt;b"</c> does not
    ///     close the list, and a <c>(</c> inside a literal such as <c>'('</c> does not open an expression, so
    ///     <c>Box&lt;'('&gt;</c>, <c>Box&lt;'&gt;'&gt;</c>, and <c>Box&lt;(1 &gt; 2)&gt;</c> are each skipped whole.
    /// </remarks>
    /// <param name="text">The spelling.</param>
    /// <param name="open">The offset of the opening <c>&lt;</c>; any offset in <c>[0, text.Length)</c>.</param>
    /// <returns>The offset after the closing <c>&gt;</c>, or the length of the text when it is not closed.</returns>
    internal static int SkipTemplateArguments(ReadOnlySpan<char> text, int open)
    {
        var depth = 0;
        var i = open;
        while (i < text.Length)
        {
            var c = text[i];

            // A literal may hold any bracket: step over it whole
            if (c is '\'' or '"' && SkipLiteral(text, i) is var literalEnd and >= 0)
            {
                i = literalEnd;
                continue;
            }

            // A parenthesized expression may hold a comparison: step over it whole
            if (c == '(')
            {
                var close = FindMatchingParenthesis(text, i);
                if (close < 0)
                {
                    return text.Length;
                }

                i = close + 1;
                continue;
            }

            if (c == '<')
            {
                depth++;
            }
            else if (c == '>' && --depth == 0)
            {
                return i + 1;
            }

            i++;
        }

        return text.Length;
    }

    /// <summary>
    ///     Returns the offset of the first occurrence of a character outside angle brackets, parentheses, and literals
    ///     in a spelling.
    /// </summary>
    /// <remarks>
    ///     Used to find the array bounds of a type at the top level, so <c>std::unique_ptr&lt;int[]&gt;</c> has none and
    ///     <c>Box&lt;')'&gt;[2]</c> has them at its last <c>[</c>.
    /// </remarks>
    /// <param name="text">The spelling.</param>
    /// <param name="target">The character to find; it should not be a quote.</param>
    /// <returns>The offset, or -1 when the character does not occur at the top level.</returns>
    internal static int FindTopLevel(ReadOnlySpan<char> text, char target)
    {
        var depth = 0;
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];

            // A literal may hold any bracket or the target itself: step over it whole
            if (c is '\'' or '"' && SkipLiteral(text, i) is var literalEnd and >= 0)
            {
                i = literalEnd;
                continue;
            }

            if (c is '<' or '(')
            {
                depth++;
            }
            else if (c is '>' or ')')
            {
                depth--;
            }
            else if (c == target && depth == 0)
            {
                return i;
            }

            i++;
        }

        return -1;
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
        if (quote is not ('\'' or '"') || (quote == '\'' && IsDigitSeparator(text, quoteIndex)))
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
    ///     Returns whether the <c>'</c> at an offset is a digit separator (as in <c>1'000</c> or <c>0x1'F</c>) rather
    ///     than the opening quote of a character literal.
    /// </summary>
    /// <remarks>
    ///     The quote is a separator when the preprocessing-number token holding it starts with a digit, or with a
    ///     <c>.</c> followed by a digit. The token is found by walking back over letters, digits, <c>_</c>, <c>.</c>,
    ///     and <c>'</c>, and its first character is checked rather than only the one before the quote, so the encoding
    ///     prefix of <c>u8'('</c>, which ends in a digit, still opens a literal.
    /// </remarks>
    /// <typeparam name="T">The code unit: <see cref="char"/> or <see cref="byte"/>.</typeparam>
    /// <param name="text">The code units.</param>
    /// <param name="quoteIndex">The offset of the <c>'</c>.</param>
    /// <returns><see langword="true"/> when the quote is inside a number.</returns>
    private static bool IsDigitSeparator<T>(ReadOnlySpan<T> text, int quoteIndex)
        where T : unmanaged, IBinaryInteger<T>
    {
        // Walk back over the preprocessing-number characters to the start of the token
        var start = quoteIndex;
        while (start > 0 && (IsIdentifierCharacter(At(text, start - 1)) || At(text, start - 1) is '.' or '\''))
        {
            start--;
        }

        // A number starts with a digit, or with a '.' followed by a digit
        if (start == quoteIndex)
        {
            return false;
        }

        var first = At(text, start);
        return char.IsAsciiDigit(first) ||
            (first == '.' && start + 1 < quoteIndex && char.IsAsciiDigit(At(text, start + 1)));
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
