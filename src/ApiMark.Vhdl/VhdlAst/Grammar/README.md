# VHDL Grammar Sources

This folder holds the hand-written grammars of ApiMark's VHDL front end and the C# code that ANTLR
generates from them. The grammars were written by DEMA Consulting and are licensed under the MIT
License, like the rest of ApiMark; see `PROVENANCE.md` for how they were written.

## Files

Hand-written (reviewed):

- `VhdlLexer.g4` - ANTLR4 lexer grammar: case-insensitive VHDL-2008 tokens, comments on the `COMMENTS`
  channel, whitespace and tool directives on the hidden channel, an `ERROR_CHAR` token for any other
  character, and an `UNTERMINATED_COMMENT` token for a `/*` with no `*/`, so the token stream is lossless.
  The body skipper reports both kinds of invalid token.
- `VhdlLexerBase.cs` - base class of the generated lexer; tells an attribute tick from the start of a
  character literal.
- `VhdlDeclParser.g4` - ANTLR4 parser grammar for design-unit headers, entity generic and port clauses,
  and package declarations. Its `architectureItem` entry rule parses one type, subtype, constant or
  signal declaration from an architecture's declarative part, which `VhdlAstParser` runs for each item
  that the body skipper locates.
- `VhdlDeclParserBase.cs` - base class of the generated parser; cancels the parse with a reported error
  when rules nest too deeply, so that deeply nested input cannot overflow the call stack.
- `PROVENANCE.md` - clean-room statement for the grammars.
- `Antlr/.editorconfig` - marks the generated C# files as generated code and sets the analyzer
  suppression described below.

Generated (never edited, not reviewed):

- `Antlr/VhdlLexer.cs`, `Antlr/VhdlLexer.interp`, `Antlr/VhdlLexer.tokens`
- `Antlr/VhdlDeclParser.cs`, `Antlr/VhdlDeclParser.interp`, `Antlr/VhdlDeclParser.tokens`

The body skipper that sits between the lexer and the parser is hand-written C# in
`../VhdlBodySkipper.cs`, and the tree walk that builds the documentation model is in
`../VhdlAstParser.cs`.

## Do Not Edit `Antlr/`

The files in `Antlr/` are committed so that building ApiMark does not need Java or the ANTLR tool.
Never edit them by hand: change `VhdlLexer.g4` or `VhdlDeclParser.g4` and regenerate. The generated
files are excluded from review, spell checking, Markdown linting, and CodeQL; the grammars are reviewed
instead.

## Regenerating the Code

Requirements:

- Java 11 or later.
- The ANTLR complete jar of the same version as the `Antlr4.Runtime.Standard` package referenced by
  `ApiMark.Vhdl.csproj` (the tool and runtime versions must match). The jar is available from
  <https://www.antlr.org/download.html>.

Run from this folder (replace `<version>` with the runtime package version; the command is one line):

```text
java -jar antlr-<version>-complete.jar -Dlanguage=CSharp -o Antlr -lib Antlr
     -package ApiMark.Vhdl.VhdlAst.Grammar -no-visitor -no-listener VhdlLexer.g4 VhdlDeclParser.g4
```

- `-o Antlr` writes the output to `Antlr/`, and `-lib Antlr` lets the parser grammar find
  `VhdlLexer.tokens` through its `tokenVocab` option.
- `-package` puts the generated classes in the namespace of the base classes `VhdlLexerBase` and
  `VhdlDeclParserBase` (named by the `superClass` option of each grammar).
- `-no-visitor -no-listener` skips the visitor and listener classes: `VhdlAstParser` walks the tree
  directly.

Commit every changed file in `Antlr/` together with the grammar change. To check that the committed
code matches the grammars, regenerate it and run `git diff --exit-code -- Antlr` (the repository
normalizes line endings to LF).

## Suppressions

The generated classes carry `[CLSCompliant(false)]` while the assembly declares no CLS compliance,
which raises CS3021. `Antlr/.editorconfig` sets `dotnet_diagnostic.CS3021.severity = none` and
`generated_code = true` for the generated C# files only. No project-wide warning suppression is needed.
