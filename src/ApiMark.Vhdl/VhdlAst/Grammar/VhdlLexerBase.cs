// Copyright (c) DEMA Consulting
// SPDX-License-Identifier: MIT

using Antlr4.Runtime;

namespace ApiMark.Vhdl.VhdlAst.Grammar;

/// <summary>
///     Base class of the generated <see cref="VhdlLexer"/> that supplies the lexical context needed to tell
///     an attribute tick from the start of a character literal.
/// </summary>
/// <remarks>
///     In VHDL an apostrophe is either the tick of an attribute name or qualified expression
///     (<c>clk'event</c>, <c>t'('0')</c>) or the opening quote of a character literal (<c>'0'</c>). The
///     characters alone do not decide it; the token in front of the apostrophe does. A tick can only follow
///     something that ends a name. This class remembers the type of the last token emitted on the default
///     channel and exposes <see cref="PreviousTokenEndsName"/> for the predicate of the lexer's
///     <c>CHARACTER</c> rule. The class is public only because the ANTLR C# target generates a public lexer
///     that derives from it. An instance is not thread-safe; create one lexer per input.
/// </remarks>
public abstract class VhdlLexerBase : Lexer
{
    /// <summary>
    ///     Type of the last token emitted on the default channel, or <c>0</c> before the first one.
    /// </summary>
    private int _previousType;

    /// <summary>
    ///     Initializes the lexer over the specified character stream.
    /// </summary>
    /// <param name="input">The characters to lex. Must not be null.</param>
    /// <param name="output">Writer for ANTLR diagnostic output.</param>
    /// <param name="errorOutput">Writer for ANTLR error output.</param>
    protected VhdlLexerBase(ICharStream input, TextWriter output, TextWriter errorOutput)
        : base(input, output, errorOutput)
    {
    }

    /// <summary>
    ///     Emits a token and records its type when it is on the default channel.
    /// </summary>
    /// <remarks>
    ///     Comments, whitespace and tool directives are on other channels and are therefore transparent
    ///     for the tick decision: <c>clk --comment</c> followed by a tick on the next line is still a tick.
    /// </remarks>
    /// <param name="token">The token being emitted.</param>
    public override void Emit(IToken token)
    {
        if (token.Channel == TokenConstants.DefaultChannel)
        {
            _previousType = token.Type;
        }

        base.Emit(token);
    }

    /// <summary>
    ///     Resets the lexer to the start of its input and forgets the previous token.
    /// </summary>
    public override void Reset()
    {
        _previousType = 0;
        base.Reset();
    }

    /// <summary>
    ///     Gets a value indicating whether an apostrophe at the current position is a tick rather than the
    ///     start of a character literal.
    /// </summary>
    /// <remarks>
    ///     A tick follows a token that can end a name: an identifier, an extended identifier, a closing
    ///     parenthesis or bracket (indexed names and signatures), the reserved word <c>all</c>
    ///     (<c>p.all'length</c>), or a string literal used as an operator symbol prefix.
    /// </remarks>
    /// <returns><see langword="true"/> when the apostrophe is a tick; otherwise <see langword="false"/>.</returns>
    protected bool PreviousTokenEndsName() =>
        _previousType is VhdlLexer.IDENTIFIER
            or VhdlLexer.EXTENDED_IDENTIFIER
            or VhdlLexer.RPAREN
            or VhdlLexer.RBRACKET
            or VhdlLexer.ALL
            or VhdlLexer.STRING;
}
