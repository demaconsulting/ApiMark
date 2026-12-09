## ANTLR4

ANTLR4 is a parser-generator tool. In ApiMark it was used **once**, manually,
to generate C# lexer and parser source files from the `vhdl2008.g4` grammar.
Those generated files are committed to the repository and treated as ordinary
source from that point on. ANTLR4 itself is not invoked during a normal build
or CI run.

The `Antlr4.Runtime.Standard` NuGet package is the associated runtime library
that the generated parser code depends on. It is the only ANTLR4-related build
or runtime dependency.

### Purpose

ANTLR4 was chosen because the `antlr/grammars-v4` project maintains a
production-quality `vhdl2008.g4` grammar covering the full VHDL-2008 standard.
Writing an equivalent parser by hand would be prohibitively complex and brittle.
By generating the parser once and committing the result, ApiMark gains a
complete, standards-conformant VHDL parser with no ongoing tool dependency.

Regeneration would only be needed if ApiMark were extended to support a newer
VHDL language standard (e.g., VHDL-2019) and a suitable updated grammar became
available.

### Provenance and License

- **`vhdl2008.g4` grammar and the lexer, parser, and visitor generated from it**: from `antlr/grammars-v4`,
  `vhdl/vhdl2008/vhdl2008.g4`; the file header names its author and the earlier grammar it is based on (see
  `THIRD-PARTY-NOTICES.md`). License: GPL-3.0-or-later, as stated in the file header (Copyright (C) 2025 ANTLR
  Grammars).
- **`Antlr4.Runtime.Standard` 4.13.1**: <https://github.com/antlr/antlr4>. License: BSD-3-Clause (nuspec),
  Copyright (c) 2012-2020 The ANTLR Project.

The committed `vhdl2008.g4` is byte-identical to the file in `antlr/grammars-v4` at the time of this
review. The upstream repository has no top-level license file; the per-file header is therefore the
license statement. The generated C# files carry no license header of their own; they are derived from
the grammar and are subject to the same terms.

The grammar license is outside the permissive or weak-copyleft criterion in `docs/design/ots.md`, and its
compatibility with the MIT license of the ApiMark packages has not been determined. This is an open
item for the project owner. Until it is resolved, the grammar header and license pointer are shipped in
`THIRD-PARTY-NOTICES.md`, which is packed at the root of both NuGet packages (the MSBuild package bundles
the tool and therefore the parser).

### Features Used

- **Code generation (one-time)** — ANTLR4 tool was invoked once to generate
  `vhdl2008Lexer.cs`, `vhdl2008Parser.cs`, `vhdl2008Visitor.cs`,
  `vhdl2008BaseVisitor.cs`, and associated `.interp` and `.tokens` data files
  from `vhdl2008.g4`. Regeneration instructions (including the specific jar
  version) are in `src/ApiMark.Vhdl/VhdlAst/Antlr/README.md`.
- **Runtime support** — `Antlr4.Runtime.Standard` NuGet package provides the
  base classes and token-stream infrastructure that the generated code depends
  on at runtime.

### Integration Pattern

The generated files live in `src/ApiMark.Vhdl/VhdlAst/Antlr/` and are marked
`generated_code = true` in `.editorconfig` so that formatting and lint tools
skip them. `VhdlAstParser` imports the generated `vhdl2008Lexer` and
`vhdl2008Parser` classes directly; no wrapper or adapter layer is introduced.

Regeneration instructions are maintained in
`src/ApiMark.Vhdl/VhdlAst/Antlr/README.md`. That file describes the required
Java runtime, the specific ANTLR4 jar version, and the exact command to run.

### Known Compiler Suppressions

The `vhdl2008.g4` grammar contains a rule named `base`, which conflicts with
the C# `base` keyword in the generated output. `ApiMark.Vhdl.csproj` suppresses
warnings CS1041, CS1584, CS1658, and CS3021 project-wide to accommodate this;
these suppressions do not affect any hand-written source files.
