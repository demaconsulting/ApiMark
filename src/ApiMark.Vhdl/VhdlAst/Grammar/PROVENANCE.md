# Provenance of the VHDL Grammars

This statement records how ApiMark's VHDL front end was written. It covers `VhdlLexer.g4`,
`VhdlLexerBase.cs`, `VhdlDeclParser.g4`, and `VhdlDeclParserBase.cs` in this folder, the code
generated from them in `Antlr/`, and the hand-written body skipper `../VhdlBodySkipper.cs`.

## Authorship and License

The grammars and the body skipper were written by DEMA Consulting in December 2026 for ApiMark's API
extraction. They are licensed under the MIT License, the license of ApiMark (see `LICENSE` in the
repository root), and every hand-written file carries the header
`Copyright (c) DEMA Consulting` / `SPDX-License-Identifier: MIT`. The generated C# files carry the same
header through the `@header` action of each grammar.

## Clean-Room Process

The work replaced an earlier front end that was generated from a third-party VHDL grammar licensed under
the GNU General Public License (GPL-3.0-or-later). That grammar and all code generated from it were
removed from the repository before this work began, and the new grammars were written without access to
them.

Sources used:

- Knowledge of the VHDL-2008 language as defined by IEEE Std 1076-2008 (its syntax, not its text), and of
  the VHDL-2019 formal type definitions of generic types (IEEE Std 1076-2019), which the parser grammar accepts
  as verbatim text.
- ApiMark's own hand-written code, tests, and documentation, to learn which declarations ApiMark
  documents and how it reports them (`VhdlAstParser.cs`, `VhdlAstModel.cs`, the VHDL tests and test
  fixtures, and the VHDL design and user documentation).
- A prototype lexer and body scanner written earlier by DEMA Consulting.

Sources not used:

- The removed GPL grammar and any code generated from it, including copies in version-control history,
  package caches, and compiled binaries.
- Other published ANTLR VHDL grammars, including those in the `antlr/grammars-v4` repository,
  hdlConvertor, HDLParserSharp, and popas90.

A build of ApiMark with the previous front end was used only as a black-box oracle: it was run on a
local corpus of VHDL files to compare its documentation output with the output of the new front end (a
differential comparison). Its grammar, generated code, and binaries were not inspected.

## Contact with the Previous Grammar

Two limited contacts with the previous grammar are recorded here for completeness:

- An earlier DEMA Consulting research spike, which evaluated options for replacing the GPL grammar, read
  only the license comment header of that grammar, to identify its license and authors (this is recorded
  in the spike report). It did not read the grammar's rules.
- ApiMark's previous hand-written `VhdlAstParser.cs`, which was consulted to learn what ApiMark
  documents, called the parser generated from the GPL grammar through its generated context types, so it
  referred to some of that grammar's rule names. The new grammars use rule names of their own: a
  case-insensitive comparison of the 47 rule names of `VhdlDeclParser.g4` with the 13 rule names
  referenced by the previous code finds no name in common.

## Design Consequences

The grammars are structured for ApiMark's purpose rather than as a general VHDL grammar: the lexer
produces a lossless token stream, the body skipper replaces each design-unit body with a single token,
and the parser grammar describes only design-unit headers, entity generic and port clauses, and package
declarations, with rule names of its own.
