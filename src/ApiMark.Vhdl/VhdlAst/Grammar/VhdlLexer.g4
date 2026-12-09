// Copyright (c) DEMA Consulting
// SPDX-License-Identifier: MIT
//
// Written independently by DEMA Consulting from the IEEE 1076-2008 language definition for ApiMark's API
// extraction; not derived from any other VHDL grammar.
//
// VHDL lexer for ApiMark. It splits a VHDL-2008 source file into tokens so that the body skipper
// (VhdlBodySkipper.cs) and the declaration parser (VhdlDeclParser.g4) can work on whole tokens instead of
// characters. Design goals:
//
//   * Lossless: every input character ends up in exactly one token, on some channel. Concatenating the
//     text of all tokens reproduces the file, and the lexer never reports a lexer error: characters that
//     are not valid VHDL become ERROR_CHAR tokens, and a block comment that is not closed becomes an
//     UNTERMINATED_COMMENT token. The body skipper reports both, anywhere in the file, before the parser runs.
//   * Comments are kept on their own channel (COMMENTS) so that they never reach the parser but are still
//     available; whitespace and tool directives go to the hidden channel.
//   * The apostrophe is classified from the previous token (see VhdlLexerBase.cs), because in VHDL a quote
//     is either the attribute / qualified-expression tick or the start of a character literal, and only the
//     lexical context tells them apart.
//
// Regenerate the C# code with the command in README.md; never edit the files in Antlr/ by hand.

lexer grammar VhdlLexer;

options {
    caseInsensitive = true;
    superClass = VhdlLexerBase;
}

// Emitted at the top of the generated lexer so that the generated file carries the project license notice.
@header {
// Copyright (c) DEMA Consulting
// SPDX-License-Identifier: MIT
}

channels { COMMENTS }

// BODY_BLOB has no lexer rule: the body skipper creates one such token for every design-unit body that it
// collapses, so the declaration parser sees a whole body as a single token.
tokens { BODY_BLOB }

// ----------------------------------------------------------------------------------------------------------
// Reserved words of VHDL-2008, including the words reserved for the embedded property specification
// language. VHDL-2019 additions (for example 'private' and 'view') are deliberately not reserved here, so
// that code using them as names still lexes as identifiers.
// ----------------------------------------------------------------------------------------------------------

ABS              : 'abs';
ACCESS           : 'access';
AFTER            : 'after';
ALIAS            : 'alias';
ALL              : 'all';
AND              : 'and';
ARCHITECTURE     : 'architecture';
ARRAY            : 'array';
ASSERT           : 'assert';
ASSUME           : 'assume';
ASSUME_GUARANTEE : 'assume_guarantee';
ATTRIBUTE        : 'attribute';
BEGIN            : 'begin';
BLOCK            : 'block';
BODY             : 'body';
BUFFER           : 'buffer';
BUS              : 'bus';
CASE             : 'case';
COMPONENT        : 'component';
CONFIGURATION    : 'configuration';
CONSTANT         : 'constant';
CONTEXT          : 'context';
COVER            : 'cover';
DEFAULT          : 'default';
DISCONNECT       : 'disconnect';
DOWNTO           : 'downto';
ELSE             : 'else';
ELSIF            : 'elsif';
END              : 'end';
ENTITY           : 'entity';
EXIT             : 'exit';
FAIRNESS         : 'fairness';
FILE             : 'file';
FOR              : 'for';
FORCE            : 'force';
FUNCTION         : 'function';
GENERATE         : 'generate';
GENERIC          : 'generic';
GROUP            : 'group';
GUARDED          : 'guarded';
IF               : 'if';
IMPURE           : 'impure';
IN               : 'in';
INERTIAL         : 'inertial';
INOUT            : 'inout';
IS               : 'is';
LABEL            : 'label';
LIBRARY          : 'library';
LINKAGE          : 'linkage';
LITERAL          : 'literal';
LOOP             : 'loop';
MAP              : 'map';
MOD              : 'mod';
NAND             : 'nand';
NEW              : 'new';
NEXT             : 'next';
NOR              : 'nor';
NOT              : 'not';
NULL_            : 'null';
OF               : 'of';
ON               : 'on';
OPEN             : 'open';
OR               : 'or';
OTHERS           : 'others';
OUT              : 'out';
PACKAGE          : 'package';
PARAMETER        : 'parameter';
PORT             : 'port';
POSTPONED        : 'postponed';
PROCEDURE        : 'procedure';
PROCESS          : 'process';
PROPERTY         : 'property';
PROTECTED        : 'protected';
PURE             : 'pure';
RANGE            : 'range';
RECORD           : 'record';
REGISTER         : 'register';
REJECT           : 'reject';
RELEASE          : 'release';
REM              : 'rem';
REPORT           : 'report';
RESTRICT         : 'restrict';
RESTRICT_GUARANTEE : 'restrict_guarantee';
RETURN           : 'return';
ROL              : 'rol';
ROR              : 'ror';
SELECT           : 'select';
SEQUENCE         : 'sequence';
SEVERITY         : 'severity';
SHARED           : 'shared';
SIGNAL           : 'signal';
SLA              : 'sla';
SLL              : 'sll';
SRA              : 'sra';
SRL              : 'srl';
STRONG           : 'strong';
SUBTYPE          : 'subtype';
THEN             : 'then';
TO               : 'to';
TRANSPORT        : 'transport';
TYPE             : 'type';
UNAFFECTED       : 'unaffected';
UNITS            : 'units';
UNTIL            : 'until';
USE              : 'use';
VARIABLE         : 'variable';
VMODE            : 'vmode';
VPROP            : 'vprop';
VUNIT            : 'vunit';
WAIT             : 'wait';
WHEN             : 'when';
WHILE            : 'while';
WITH             : 'with';
XNOR             : 'xnor';
XOR              : 'xor';

// ----------------------------------------------------------------------------------------------------------
// Delimiters. Compound delimiters are listed before the single characters they start with; ANTLR picks the
// longest match anyway, so the order only documents the intent. The matching operators ('?=', '?<' and so
// on), the condition operator '??' and the external-name brackets '<<' '>>' are VHDL-2008 additions.
// ----------------------------------------------------------------------------------------------------------

ARROW       : '=>';
EXPONENT_OP : '**';
VAR_ASSIGN  : ':=';
NEQ         : '/=';
GE          : '>=';
LE          : '<=';
BOX         : '<>';
DOUBLE_LT   : '<<';
DOUBLE_GT   : '>>';
COND_OP     : '??';
MATCH_EQ    : '?=';
MATCH_NEQ   : '?/=';
MATCH_LT    : '?<';
MATCH_LE    : '?<=';
MATCH_GT    : '?>';
MATCH_GE    : '?>=';
AMP         : '&';
TICK        : '\'';
LPAREN      : '(';
RPAREN      : ')';
STAR        : '*';
PLUS        : '+';
COMMA       : ',';
MINUS       : '-';
DOT         : '.';
SLASH       : '/';
COLON       : ':';
SEMI        : ';';
LT          : '<';
EQ          : '=';
GT          : '>';
BAR         : '|' | '!';    // '!' is the standard replacement character for '|'
LBRACKET    : '[';
RBRACKET    : ']';
LBRACE      : '{';          // only used by embedded PSL; lexed so that PSL in bodies can be skipped
RBRACE      : '}';
AT          : '@';
CARET       : '^';
HASH        : '#';          // only reached when '#' is not part of a well-formed based literal
QUESTION    : '?';          // the matching 'case?' and 'select?' forms

// ----------------------------------------------------------------------------------------------------------
// Literals
// ----------------------------------------------------------------------------------------------------------

// Decimal literals; an exponent without a fraction keeps the literal an integer.
INTEGER       : Integer Exponent?;
REAL          : Integer '.' Integer Exponent?;

// Based literals such as 16#FF# and 2#1.1#E3.
BASED_INTEGER : Integer '#' BasedDigits '#' Exponent?;
BASED_REAL    : Integer '#' BasedDigits '.' BasedDigits '#' Exponent?;

// Bit-string literals with the VHDL-2008 optional length and signed/unsigned base specifiers
// (B, O, X, D, UB, UO, UX, SB, SO, SX), for example X"FF", 12UX"F_F" and 8SB"1010". The longest match makes
// x"..." a bit string rather than the identifier x followed by a string.
BIT_STRING    : Integer? ('u' | 's')? ('b' | 'o' | 'x' | 'd') '"' StringBody '"';

// String literals, including operator symbols such as "+"; a doubled quote stands for one quote.
STRING        : '"' StringBody '"';

// Character literal. The predicate sits after the opening quote on purpose: placed first, it would be
// evaluated at the start of every token and stop the lexer from caching its decisions, which is very slow.
CHARACTER     : '\'' {!PreviousTokenEndsName()}? ~[\r\n] '\'';

// ----------------------------------------------------------------------------------------------------------
// Identifiers
// ----------------------------------------------------------------------------------------------------------

// Basic identifiers. The rule is lenient (it accepts doubled and trailing underscores and the Latin-1 letters)
// so that a lexical oddity in a body does not make an otherwise readable file fail.
IDENTIFIER          : Letter (Letter | Digit | '_')*;

// Extended identifiers such as \bus name\; a doubled backslash stands for one backslash.
EXTENDED_IDENTIFIER : '\\' (~[\\\r\n] | '\\\\')+ '\\';

// ----------------------------------------------------------------------------------------------------------
// Comments, tool directives and whitespace (never seen by the parser)
// ----------------------------------------------------------------------------------------------------------

LINE_COMMENT   : '--' ~[\r\n]*       -> channel(COMMENTS);
BLOCK_COMMENT  : '/*' .*? '*/'       -> channel(COMMENTS);

// A block comment that is not closed before the end of the file becomes one token on the default channel, so
// the stream stays lossless and the body skipper reports it. The rule cannot cross '*/', so a closed comment
// is always the longer BLOCK_COMMENT match.
UNTERMINATED_COMMENT : '/*' (~'*' | '*'+ ~[*/])* '*'* EOF;

TOOL_DIRECTIVE : '`' ~[\r\n]*        -> channel(HIDDEN);
WS             : [ \t\r\n\f\u000B\u00A0]+ -> channel(HIDDEN);

// Any other character becomes a one-character token so that the token stream stays lossless; the body
// skipper reports it as an error.
ERROR_CHAR     : .;

// ----------------------------------------------------------------------------------------------------------
// Fragments
// ----------------------------------------------------------------------------------------------------------

fragment Digit       : [0-9];
fragment Letter      : [a-z\u00DF-\u00F6\u00F8-\u00FF];   // caseInsensitive adds the upper-case forms
fragment Integer     : Digit ('_'? Digit)*;
fragment BasedDigits : [0-9a-f] ('_'? [0-9a-f])*;
fragment Exponent    : 'e' [+\-]? Integer;
fragment StringBody  : ('""' | ~["\r\n])*;
