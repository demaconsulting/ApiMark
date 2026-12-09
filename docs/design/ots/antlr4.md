## ANTLR4

ANTLR4 is a parser generator. It has two parts, and ApiMark uses both:

- The **ANTLR4 tool** (a Java program) generates C# lexer and parser classes from grammar files. ApiMark
  runs it manually, on a developer machine, to generate code from its own VHDL grammars `VhdlLexer.g4`
  and `VhdlDeclParser.g4`. The generated files are committed, so the tool is not invoked during a normal
  build or CI run and Java is not needed to build ApiMark.
- The **`Antlr4.Runtime.Standard` NuGet package** is the runtime library that the generated code runs on.
  It ships with ApiMark and is the only ANTLR4 dependency of the build.

The grammars themselves are not OTS. They were written by DEMA Consulting for ApiMark, are licensed under
the MIT License, and are designed and verified as part of the ApiMarkVhdl system (see *VhdlLexer* and
*VhdlAstParser*); `src/ApiMark.Vhdl/VhdlAst/Grammar/PROVENANCE.md` records how they were written.

### Purpose

ANTLR4 was chosen because it turns a compact, reviewable grammar into a fast, well-tested lexer and
parser, so ApiMark only has to maintain the grammar and not the recognition code. Its C# target produces
plain source files with no runtime code generation, its runtime is a small managed library under a
permissive license, and the generated classes expose a parse tree that ApiMark walks directly.

ApiMark keeps the grammar small: the lexer covers the whole VHDL-2008 token set, while the parser grammar
covers only the declarations that ApiMark documents. Design-unit bodies are collapsed into one token by
the hand-written body skipper before parsing, so the generated parser never needs to describe VHDL
statements.

### Provenance and License

- **`Antlr4.Runtime.Standard`**: published by the ANTLR Project, <https://github.com/antlr/antlr4>.
  License: BSD-3-Clause, as declared by the license expression in the nuspec of the referenced package
  version; copyright "Copyright (c) 2012-2020 The ANTLR Project. All rights reserved." The notice is
  reproduced in `THIRD-PARTY-NOTICES.md`, which is packed at the root of both NuGet packages.
- **ANTLR4 tool**: from the same project and under the same license. It is used only on developer
  machines to generate code and is never redistributed.
- **VHDL grammars and the code generated from them**: DEMA Consulting, MIT License. Each grammar emits
  the ApiMark license header into its generated C# file through its `@header` action.

### Features Used

Tool features (used by the grammars):

- **`caseInsensitive` lexer option** — VHDL reserved words and identifiers are matched without regard to
  letter case.
- **`superClass` option** — the generated `VhdlLexer` derives from the hand-written `VhdlLexerBase`,
  which supplies the context for the tick rule, and the generated `VhdlDeclParser` derives from the
  hand-written `VhdlDeclParserBase`, which limits how deeply parser rules can nest.
- **Semantic predicate** — the character-literal rule is guarded by `PreviousTokenEndsName()` so that an
  apostrophe after a name is lexed as a tick.
- **Custom channels** — comments go to a `COMMENTS` channel; whitespace and tool directives go to the
  hidden channel.
- **`tokens` block** — declares the `BODY_BLOB` token type that has no lexer rule; the body skipper
  creates tokens of this type.
- **`tokenVocab` option** — the parser grammar `VhdlDeclParser.g4` uses the token types of the lexer.
- **`@header` action** — puts the MIT license header into the generated files.
- **C# target options** — `-package` sets the namespace, and `-no-visitor -no-listener` suppresses the
  visitor and listener classes, which ApiMark does not use.

Runtime features (used by `VhdlLexer`, `VhdlBodySkipper`, and `VhdlAstParser`):

- **`AntlrInputStream`** — character stream over the source text, indexed in UTF-16 code units so that
  token start and stop indexes can slice the original string.
- **`Lexer`, `Lexer.GetAllTokens`, `Lexer.Emit`, `Lexer.Reset`** — the base class of the generated
  lexer and the calls used to tokenize a whole file.
- **`IToken` and `CommonToken`** — token type, channel, text, line, column, and start and stop indexes;
  the body skipper creates `CommonToken` instances for collapsed bodies.
- **`ListTokenSource` and `CommonTokenStream`** — feed the collapsed token list to the generated parser.
- **`Parser` and `ParserRuleContext`** — the generated parser and its parse-tree contexts, whose `Start`
  and `Stop` tokens locate the source text of a declaration. `VhdlDeclParserBase` overrides the virtual
  `Parser.EnterRule`, `Parser.ExitRule`, and `Parser.Reset` methods to count nested rules.
- **`ParseCanceledException`** — thrown by `VhdlDeclParserBase` to stop a parse whose rules nest too
  deeply; it is not a `RecognitionException`, so the generated rule methods do not catch it.
- **`IAntlrErrorListener<int>` and `IAntlrErrorListener<IToken>`** — collect lexer and parser syntax errors
  instead of writing them to the console.

### Integration Pattern

The grammars and the hand-written base classes `VhdlLexerBase.cs` and `VhdlDeclParserBase.cs` live in
`src/ApiMark.Vhdl/VhdlAst/Grammar/`. The
generated files (`VhdlLexer` and `VhdlDeclParser`, each as `.cs`, `.interp`, and `.tokens`) live in
`src/ApiMark.Vhdl/VhdlAst/Grammar/Antlr/`, are compiled into `ApiMark.Vhdl.dll`, and are never edited
by hand. The `.interp` and `.tokens` files are tool outputs kept for regeneration; they are not embedded
or read at run time.

The README in the `Grammar/` folder gives the regeneration command. It requires Java and an ANTLR4 tool jar whose
version equals the version of the referenced `Antlr4.Runtime.Standard` package, because the generated code (including
its serialized state machine) is made for the runtime of the same version. A reviewer can regenerate the files and
compare them with the committed ones to confirm that they match the grammars.

`VhdlAstParser` creates the runtime objects for each file; they hold no unmanaged resources, so nothing needs to be
disposed. No wrapper or adapter layer is introduced: `VhdlLexerBase` derives from the runtime `Lexer` class,
`VhdlDeclParserBase` derives from the runtime `Parser` class, and the
generated classes are used directly by `VhdlBodySkipper` and `VhdlAstParser`.

### Known Compiler Suppressions

The generated classes are marked `[CLSCompliant(false)]` while the assembly declares no CLS compliance,
which raises CS3021. `src/ApiMark.Vhdl/VhdlAst/Grammar/Antlr/.editorconfig` sets the severity of
CS3021 to none and marks the files as generated code, for the generated files only. The generated code
contains its own pragmas for the remaining warnings of the ANTLR4 C# template. No project-wide warning
suppression is needed, and hand-written code is not affected.
