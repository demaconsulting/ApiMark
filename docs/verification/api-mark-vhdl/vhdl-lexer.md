## VhdlLexer

### Verification Approach

VhdlLexer is verified with unit tests in `test/ApiMark.Vhdl.Tests/VhdlLexerTests.cs`. The tests
create the generated `VhdlLexer` (with its hand-written base `VhdlLexerBase`) directly over an
`AntlrInputStream` built from a short VHDL string or a fixture file, call `GetAllTokens`, and assert
on the token types, texts, and channels. The ANTLR4 runtime is a real dependency; nothing is mocked,
because the unit's behavior is exactly the token stream the generated lexer produces from the grammar.

### Test Environment

Standard .NET test runner (`dotnet test`). The lossless-stream test reads the VHDL fixture files in
`test/ApiMark.Vhdl.Tests/Fixtures/`, located through `FixturePaths`. No external tools, services, or
privileged configuration are required.

### Acceptance Criteria

- Reserved words are recognized in any letter case, and VHDL-2019-only words lex as identifiers.
- Extended identifiers, decimal and based abstract literals, bit-string literals (including length and
  sign specifiers), and the VHDL-2008 delimiters are each lexed as single tokens of the expected type.
- An apostrophe after a name, a closing parenthesis or bracket, `all`, or a string literal is a tick;
  an apostrophe after an operator or delimiter starts a character literal.
- Comments are on the `COMMENTS` channel and tool directives on the hidden channel; neither appears
  among the default-channel tokens.
- An invalid character becomes an `ERROR_CHAR` token and no lexer error is raised; an unterminated string
  yields an `ERROR_CHAR` at its opening quote.
- An unterminated block comment becomes one default-channel `UNTERMINATED_COMMENT` token to the end of the
  file, while a closed block comment before it stays a `BLOCK_COMMENT` on the `COMMENTS` channel.
- For every fixture file, the concatenated token texts equal the file content.

### Test Scenarios

**Mixed-case reserved words**: Verifies that reserved words written in upper, lower, and mixed case
produce the reserved-word token types. Tested by
`VhdlLexer_GetAllTokens_MixedCaseKeywords_ReturnsKeywordTokens`.

**Extended identifier**: Verifies that an extended identifier containing an escaped backslash is one
`EXTENDED_IDENTIFIER` token that keeps its backslashes. Tested by
`VhdlLexer_GetAllTokens_ExtendedIdentifier_ReturnsSingleTokenWithBackslashes`.

**Abstract literals**: Verifies integer, real, and based literals with underscores and exponents.
Tested by `VhdlLexer_GetAllTokens_AbstractLiterals_ReturnsIntegerRealAndBasedTokens`.

**Bit-string literals**: Verifies that bit-string literals with and without a length and with signed
and unsigned bases are single `BIT_STRING` tokens. Tested by
`VhdlLexer_GetAllTokens_BitStringLiterals_ReturnsBitStringTokens`.

**Tick after a name**: Verifies, for attribute names and qualified expressions after an identifier, an
indexed name, `all`, a type mark, and an operator symbol string, that the apostrophe is a `TICK`. Tested by
`VhdlLexer_GetAllTokens_ApostropheAfterName_ReturnsTick`.

**Character literal after an operator**: Verifies, for an assignment, an aggregate, a case choice of the quote
character, and a concatenation with a space character, that the apostrophe starts a `CHARACTER` token. Tested by
`VhdlLexer_GetAllTokens_ApostropheAfterOperator_ReturnsCharacterLiteral`.

**VHDL-2008 delimiters**: Verifies the condition and matching operators, the external-name brackets,
`@`, `^`, `?`, `!`, and the PSL braces. Tested by
`VhdlLexer_GetAllTokens_Vhdl2008Delimiters_ReturnsOperatorTokens`.

**Comments channel**: Verifies that line and block comments are on the `COMMENTS` channel. Tested by
`VhdlLexer_GetAllTokens_LineAndBlockComments_UseCommentsChannel`.

**Tool directive**: Verifies that a tool directive is on the hidden channel. Tested by
`VhdlLexer_GetAllTokens_ToolDirective_UsesHiddenChannel`.

**Invalid character**: Verifies that a character that is not valid VHDL becomes an `ERROR_CHAR` token
rather than a lexer error. Tested by `VhdlLexer_GetAllTokens_InvalidCharacter_ReturnsErrorCharToken`.

**Unterminated string**: Verifies that a string with no closing quote yields an `ERROR_CHAR` token at the
column of its opening quote, followed by the ordinary tokens of its text. Tested by
`VhdlLexer_GetAllTokens_UnterminatedString_ReturnsErrorCharAtQuote`.

**Unterminated block comment**: Verifies that a `/*` with no closing `*/` becomes one
`UNTERMINATED_COMMENT` token on the default channel that runs to the end of the input, and that the
token texts still concatenate to the input. Tested by
`VhdlLexer_GetAllTokens_UnterminatedBlockComment_ReturnsUnterminatedCommentToken`.

**Closed then unclosed block comment**: Verifies that a closed block comment containing `**` and `/` stays
one `BLOCK_COMMENT` on the `COMMENTS` channel and that only the unclosed comment after it becomes an
`UNTERMINATED_COMMENT` token. Tested by
`VhdlLexer_GetAllTokens_ClosedThenUnclosedBlockComment_ReturnsCommentThenUnterminated`.

**VHDL-2019 words**: Verifies that `private` and `view` are identifiers. Tested by
`VhdlLexer_GetAllTokens_Vhdl2019Words_ReturnsIdentifiers`.

**Lossless token stream**: Verifies, for each fixture file, that the texts of all tokens on all
channels concatenate to the original file. Tested by
`VhdlLexer_GetAllTokens_FixtureFiles_ReproducesSourceText`.
