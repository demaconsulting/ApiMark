## VhdlLexer

![VhdlLexer Structure](ApiMarkVhdlView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

VhdlLexer splits a VHDL-2008 source file into tokens for VhdlBodySkipper and the
declaration parser. Its token stream is lossless: every input character belongs to
exactly one token, so concatenating the token texts reproduces the file, and the
lexer never raises a lexer error.

The unit consists of the hand-written ANTLR4 lexer grammar
`src/ApiMark.Vhdl/VhdlAst/Grammar/VhdlLexer.g4` and the hand-written base class
`src/ApiMark.Vhdl/VhdlAst/Grammar/VhdlLexerBase.cs`. The C# lexer generated from the
grammar (`Grammar/Antlr/VhdlLexer.cs`, a `public partial class VhdlLexer` in the
namespace `ApiMark.Vhdl.VhdlAst.Grammar`) derives from `VhdlLexerBase` and is never
edited by hand.

### Data Model

Token vocabulary defined by `VhdlLexer.g4` (options `caseInsensitive = true` and
`superClass = VhdlLexerBase`):

- **Reserved words**: one token type per VHDL-2008 reserved word, including the
  words reserved for the embedded property specification language (for example
  `assume`, `cover`, `sequence`, `vunit`). Words reserved only by VHDL-2019 (for
  example `private` and `view`) are not reserved and lex as `IDENTIFIER`.
- **Delimiters**: the VHDL-2008 single and compound delimiters, including the
  matching operators (`?=`, `?/=`, `?<`, `?<=`, `?>`, `?>=`), the condition operator
  `??`, the external-name brackets `<<` and `>>`, `@`, `^`, and `?`. `!` is lexed as
  `BAR` (the standard replacement for `|`). `{` and `}` are lexed so that embedded
  PSL in bodies can be skipped.
- **Literals**: `INTEGER`, `REAL`, `BASED_INTEGER`, `BASED_REAL`, `BIT_STRING`
  (optional length, optional `u`/`s`, base `b`/`o`/`x`/`d`), `STRING` (with doubled
  quotes), and `CHARACTER`.
- **Identifiers**: `IDENTIFIER` (lenient: Latin-1 letters, doubled and trailing
  underscores accepted) and `EXTENDED_IDENTIFIER` (backslash-delimited, doubled
  backslash as escape).
- **Channels**: `LINE_COMMENT` and `BLOCK_COMMENT` are sent to the `COMMENTS`
  channel; `TOOL_DIRECTIVE` (a backtick to the end of the line) and `WS` are sent to
  the hidden channel. All other tokens, including `ERROR_CHAR` and
  `UNTERMINATED_COMMENT`, are on the default channel.
- **`ERROR_CHAR`**: any other single character, on the default channel.
- **`UNTERMINATED_COMMENT`**: a block comment that is not closed before the end of
  the file, from its `/*` to the end of the file, as one token on the default
  channel. The rule (`'/*' (~'*' | '*'+ ~[*/])* '*'* EOF`) cannot cross `*/`, so a
  closed comment is always the longer `BLOCK_COMMENT` match, and the first unclosed
  `/*` consumes the rest of the file in one pass instead of every `/*` scanning it
  again.
- **`BODY_BLOB`**: a token type declared in the `tokens` block with no lexer rule;
  VhdlBodySkipper creates tokens of this type.

`VhdlLexerBase` state:

- `_previousType` (`int`) — type of the last token emitted on the default channel,
  `0` before the first one. Tokens on other channels do not change it, so comments
  and whitespace are transparent for the tick decision.

### Key Methods

**VhdlLexer rules** (generated): `NextToken` and `GetAllTokens` (inherited from the
runtime `Lexer`) return tokens according to the grammar. ANTLR chooses the longest
match, and the first listed rule on equal length, so reserved words win over
`IDENTIFIER` and `x"FF"` is a `BIT_STRING` rather than an identifier followed by a
string.

**CHARACTER rule and tick decision**: `CHARACTER : '\'' {!PreviousTokenEndsName()}? ~[\r\n] '\''`.
An apostrophe after a token that can end a name is a `TICK`; otherwise an apostrophe,
one character, and an apostrophe form a `CHARACTER`. The predicate is placed after the
opening quote so that it is evaluated only when an apostrophe is seen; placed first,
it would stop the lexer from caching decisions and slow lexing substantially.

**VhdlLexerBase.Emit(IToken token)** (public override): Records `token.Type` in
`_previousType` when the token is on the default channel, then calls the base
implementation.

**VhdlLexerBase.Reset()** (public override): Sets `_previousType` to `0` and resets
the base lexer.

**VhdlLexerBase.PreviousTokenEndsName()** (protected): Returns true when the previous
default-channel token is `IDENTIFIER`, `EXTENDED_IDENTIFIER`, `RPAREN`, `RBRACKET`,
`ALL`, or `STRING` (for example `clk'event`, `a(3)'length`, `p.all'path_name`,
`"and"'path_name`), and false otherwise (for example `:= '0'` and `('0', '1')`).

- *Preconditions*: called from the predicate of the `CHARACTER` rule.
- *Postconditions*: no state change.

### Provenance

`VhdlLexer.g4` and `VhdlLexerBase.cs` were written by DEMA Consulting as a clean-room
implementation and are licensed under the MIT License. They were written from
knowledge of the VHDL-2008 language and from ApiMark's own hand-written code, tests,
and documentation, without access to the third-party grammar previously used by
ApiMark (which was removed before the work began) or to any other published VHDL
grammar. The statement of sources is kept in
`src/ApiMark.Vhdl/VhdlAst/Grammar/PROVENANCE.md`.

### Error Handling

The lexer never reports an error. Invalid input becomes tokens on the default
channel instead:

- A character that no other rule matches becomes an `ERROR_CHAR` token.
- An unterminated string or bit-string literal (`STRING` and `BIT_STRING` need their
  closing quote on the same line) falls back to an `ERROR_CHAR` at its opening quote,
  followed by the ordinary tokens of its text. An unterminated character literal
  falls back to a `TICK`, and an unterminated extended identifier to an `ERROR_CHAR`
  at its backslash.
- An unterminated block comment becomes one `UNTERMINATED_COMMENT` token from its
  `/*` to the end of the file.

VhdlBodySkipper reports every `ERROR_CHAR` and `UNTERMINATED_COMMENT` token, anywhere
in the file, before any other check, and VhdlAstParser does not run the declaration
parser after a skipper error.

### Dependencies

- **Antlr4.Runtime.Standard** (NuGet OTS) — `Lexer` (base class of
  `VhdlLexerBase`), `ICharStream`, `IToken`, and `TokenConstants`.
- **ANTLR4 tool** (OTS, developer machines only) — generates `VhdlLexer.cs`,
  `VhdlLexer.interp`, and `VhdlLexer.tokens` from the grammar; see the ANTLR4 OTS
  design and `src/ApiMark.Vhdl/VhdlAst/Grammar/README.md`.

### Callers

- **VhdlAstParser** — creates a `VhdlLexer` over an `AntlrInputStream` for each file
  and calls `GetAllTokens`.
- **VhdlBodySkipper** — uses the generated token type constants (for example
  `VhdlLexer.END`, `VhdlLexer.BODY_BLOB`) and the vocabulary for error messages.
- **VhdlDeclParser** (generated) — uses the lexer's token types through
  `tokenVocab = VhdlLexer`.
