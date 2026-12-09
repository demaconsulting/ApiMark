// Copyright (c) DEMA Consulting
// SPDX-License-Identifier: MIT

using Antlr4.Runtime;
using Antlr4.Runtime.Misc;

namespace ApiMark.Vhdl.VhdlAst.Grammar;

/// <summary>
///     Base class of the generated <see cref="VhdlDeclParser"/> that limits how deeply parser rules can nest,
///     so that a hostile input is reported as a syntax error instead of exhausting the call stack.
/// </summary>
/// <remarks>
///     The generated parser is recursive descent: every rule invocation is a method call. Several rules of
///     the declaration grammar can recurse, for example nested package declarations
///     (<c>packageDecl</c> inside <c>packageItem</c>), parenthesized text (<c>parenGroup</c>) and interface
///     lists of generic subprograms. A stack overflow cannot be caught in .NET and would end the whole
///     process, so this class counts the rules that are currently entered and, when the count would exceed
///     <see cref="MaxRuleDepth"/>, reports a syntax error to the parser's error listeners and cancels the
///     parse with a <see cref="ParseCanceledException"/>. The class is public only because the ANTLR C#
///     target generates a public parser that derives from it. An instance is not thread-safe; create one
///     parser per input.
/// </remarks>
public abstract class VhdlDeclParserBase : Parser
{
    /// <summary>
    ///     Deepest nesting of parser rules accepted before the parse is canceled.
    /// </summary>
    /// <remarks>
    ///     Legitimate VHDL stays far below the limit: with the 256 parenthesis levels accepted by
    ///     <see cref="VhdlBodySkipper"/> a declaration needs about 270 rule levels. Measured on a 1 MB thread
    ///     stack, the parser overflows at about 4,400 rule levels, so the limit leaves a wide margin for
    ///     smaller stacks.
    /// </remarks>
    internal const int MaxRuleDepth = 1000;

    /// <summary>
    ///     Number of parser rules currently entered.
    /// </summary>
    private int _ruleDepth;

    /// <summary>
    ///     Initializes the parser over the specified token stream.
    /// </summary>
    /// <param name="input">The tokens to parse. Must not be null.</param>
    /// <param name="output">Writer for ANTLR diagnostic output.</param>
    /// <param name="errorOutput">Writer for ANTLR error output.</param>
    protected VhdlDeclParserBase(ITokenStream input, TextWriter output, TextWriter errorOutput)
        : base(input, output, errorOutput)
    {
    }

    /// <summary>
    ///     Enters a parser rule, or reports an error and cancels the parse when rules are nested too deeply.
    /// </summary>
    /// <param name="localctx">The context of the rule being entered (the base class's parameter name).</param>
    /// <param name="state">The ATN state of the rule.</param>
    /// <param name="ruleIndex">The index of the rule.</param>
    /// <exception cref="ParseCanceledException">
    ///     Thrown when entering the rule would exceed <see cref="MaxRuleDepth"/>; the error has already been
    ///     reported to the parser's error listeners.
    /// </exception>
    public override void EnterRule(ParserRuleContext localctx, int state, int ruleIndex)
    {
        if (_ruleDepth >= MaxRuleDepth)
        {
            var message = $"declarations are nested too deeply (parser limit of {MaxRuleDepth} levels)";
            NotifyErrorListeners(CurrentToken, message, null);
            throw new ParseCanceledException(message);
        }

        _ruleDepth++;
        base.EnterRule(localctx, state, ruleIndex);
    }

    /// <summary>
    ///     Exits the current parser rule.
    /// </summary>
    public override void ExitRule()
    {
        base.ExitRule();
        _ruleDepth--;
    }

    /// <summary>
    ///     Resets the parser to the start of its input and clears the rule depth.
    /// </summary>
    public override void Reset()
    {
        base.Reset();
        _ruleDepth = 0;
    }
}
