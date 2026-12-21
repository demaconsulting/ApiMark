## Clang

Clang is a C/C++ compiler front-end from the LLVM project. In ApiMark, it is used exclusively
as a static parser — it is invoked via `clang -Xclang -ast-dump=json -fsyntax-only -x c++` to produce a JSON
representation of the C++ abstract syntax tree (AST) for
a set of public header files. The JSON output is then parsed by `ClangAstParser` to build
the in-memory AST used by CppGenerator.

### Purpose

Clang was chosen as the parsing backend because it produces a complete, standards-compliant C++
AST without requiring a bundled parser library. The `-ast-dump=json` flag produces a
machine-readable JSON representation of the full translation unit, including all declarations,
types, template parameters, access specifiers, doc comments, and source-file provenance. By default
clang attaches only Doxygen doc comments (`///`, `//!`, `/** */`, `/*! */`, and the trailing `///<`, `//!<`,
`/**<`, `/*!<` forms) to declarations, with their `@brief`, `@param`, and `@return` commands, and never plain
`//` or `/* */` comments. ApiMark deliberately does not pass `-fparse-all-comments`, which would attach every
comment, so copyright banners, to-do notes, and commented-out code are not published as documentation, as in
Doxygen. Using system clang eliminates the bundled libclang dependency and allows
users to control the exact compiler version used for parsing.

### Features Used

- **AST JSON dump** — `clang -Xclang -ast-dump=json -fsyntax-only -x c++` accepts a
  combined header file and produces a JSON AST on stdout. The top-level object contains an
  `"inner"` array of top-level declaration nodes, each with `"kind"`, `"name"`, `"loc"`, and
  nested `"inner"` arrays for children.
- **Source file provenance** — the `"loc"` and `"range"` fields on each node include a `"file"`
  property recording the path of the source file in which the declaration appears. This
  is the primary mechanism by which `ClangAstParser` determines which declarations belong to a
  configured public include root.
- **Location de-duplication** — clang prints a location's `"file"` only when it differs from the
  file of the previously printed location, and its `"line"` only when either differs, counting
  every location printed so far in document order (in `"loc"`, `"range"`, nested nodes,
  attributes, and comments). `ClangAstParser` replays this rule over the whole document to
  recover the file of every declaration.
- **Property order** — clang prints a node's `"id"`, `"kind"`, and `"loc"` first, and its
  `"inner"` last, after `"name"` and `"previousDecl"`. `ClangAstParser` relies on this order only
  to keep its pruned copy of the document small: a node whose properties come in another order
  is kept whole, so parsing stays correct without it.
- **Macro spelling and expansion locations** — a declaration produced by a macro expansion has a
  `"loc"` with a `"spellingLoc"` (where its tokens are written, possibly the macro's header or
  `<scratch space>` for pasted tokens) followed by an `"expansionLoc"` (where the outermost macro is
  used). `ClangAstParser` attributes the declaration to the expansion location and uses its
  `"offset"` to find the doc comment written above the macro use. The expansion location carries
  `"isMacroArgExpansion": true` when the name is a macro argument; with the spelling file this tells
  a name the macro user chose from one the framework header wrote.
- **Declaration metadata** — each node exposes its `"kind"` (`CXXRecordDecl`, `FunctionDecl`,
  `EnumDecl`, `FieldDecl`, etc.), `"name"`, `"type"`, `"access"`, `"isImplicit"`, and
  `"isDeprecated"` fields, which supply the metadata needed for documentation generation. The `"name"` of a
  `CXXConversionDecl` spells its type canonically: template parameters as `type-parameter-D-I`
  (`operator type-parameter-0-0 *`), aliases resolved (`operator unsigned long` for `operator size_type`), and, in
  clang 18, qualified names without their scope (`operator ConversionPair<...>` where clang 22 writes
  `operator fixtures::ConversionPair<...>`). Its `"type"."qualType"` keeps the declared spelling (`T *() const`,
  `size_type () const`) in both versions, except for a deduced type (`operator auto`), where it holds the deduced
  type; `ClangAstParser` names a conversion from `qualType`, and from `"name"` for a deduced one.
- **Declaration references** — a redeclaration (a definition after a prototype, an `extern` variable then its
  definition, an opaque enum then its definition, a repeated `typedef`, a reopened namespace) carries `"previousDecl"`
  with the `"id"` of the declaration before it, on `FunctionDecl`, `FunctionTemplateDecl` (and its inner
  `FunctionDecl`), `VarDecl`, `EnumDecl`, and `TypedefDecl` nodes, the same in every clang version probed.
  `ClangAstParser` follows it to document each entity once. A `TypedefDecl` that declares an unnamed record or enum
  refers to it from its first type node: clang 18 and Apple clang write an `ElaboratedType` with `ownedTagDecl`, clang
  22 a `RecordType` or `EnumType` with `decl` and `isTagOwned`; `ClangAstParser` accepts both. Each implicit
  `UsingShadowDecl` and `ConstructorUsingShadowDecl` after a `UsingDecl` in a class carries `"target"` with the
  `"id"`, `"kind"`, and `"name"` of the base declaration it names (for inheriting constructors, one per base
  constructor, including the implicit copy and move constructors). clang 22 also copies that declaration into the
  shadow's `inner`; clang 18 and Apple clang do not, so `ClangAstParser` resolves the `id`. Members carry no
  `"access"`, so the access of a base constructor is taken from the `AccessSpecDecl`s of the base class body. A
  using-declaration of a dependent base is an `UnresolvedUsingValueDecl` or `UnresolvedUsingTypenameDecl` whose
  `"name"` spells template parameters canonically (`DependentBase<type-parameter-0-0>`) in every version probed.
- **Template instantiation markers** — clang 22 marks the implicit and explicit instantiations it lists (member function
  template instantiations inside a `FunctionTemplateDecl`, variable template instantiations at namespace scope) with
  `TemplateInstantiationPattern`; clang 18 and Apple clang do not. `ClangAstParser` therefore relies on facts that hold
  in every version: the templated member is the first member child of its `FunctionTemplateDecl`, and the `loc` of a
  variable template instantiation is the primary template's name, which no template argument list follows.
  The members of a class template's implicit instantiations (listed inside its `ClassTemplateDecl`) carry no doc
  comment for methods, but have the kind, name, and `loc.offset` of the template member they were instantiated from,
  in clang 18 and 22, so a using-declaration that names one finds that member's comment.
- **Template parameter nodes** — `ClassTemplateDecl` nodes wrap `CXXRecordDecl` children and
  carry `TemplateTypeParmDecl` and `NonTypeTemplateParmDecl` children that describe template
  parameters.
- **Declaration heads** — a `CXXRecordDecl` reports its class key in `"tagUsed"` (`class`, `struct`, `union`) and
  its bases in a `"bases"` array whose entries hold `"type"."qualType"` as written (`Base<Crtp>`), `"access"` (the
  access in effect), `"writtenAccess"` (`none` when no access specifier is written), `"isVirtual"`, and
  `"isPackExpansion"`. An `EnumDecl` reports `"scopedEnumTag"` (`class`/`struct`) and `"fixedUnderlyingType"` (with
  `"qualType"` keeping an alias as written but a builtin in full, `unsigned int` for `unsigned`). An
  `EnumConstantDecl`'s initializer is its expression child, whose `"range"` covers the initializer exactly: clang 22
  wraps it in a `ConstantExpr` with the computed `"value"`, clang 18 may give an `ImplicitCastExpr` without one, so
  `ClangAstParser` reads the text through the range. A `NamespaceDecl` reports `"isInline"` (also for
  `namespace a::inline b`). All of these were verified identical in clang 18 and 22.
- **Function declaration heads** — a `ParmVarDecl` reports `"explicitObjectParameter": true` for a C++23 parameter
  declared with `this` (also inside a member `FunctionTemplateDecl`). A function reports `"explicitlyDefaulted"`
  (`"default"`, or `"deleted"` when a written `= default` is implicitly deleted) and `"explicitlyDeleted"` for a written
  `= delete`; `"inline"` is `isInlineSpecified()`, true only for a written `inline`, but `"constexpr"` is
  `isConstexpr()`, also true for a defaulted member that is only implicitly constexpr (`Widget() = default`, a
  defaulted `operator<=>`), and `"immediate"` also marks an escalated function, so `ClangAstParser` reads `constexpr`
  and `consteval` from the source between `"range"."begin"` and `"loc"`. The `"type"."qualType"` of a function with a
  placeholder return type is the deduced type (`int ()` for `auto deduced()`), read as declared from the same source
  span. A requires-clause is an expression child of the template node (after the template parameters) or of the
  function node (between the parameters and the body) whose range covers the constraint but not the `requires`
  keyword. The `TemplateTypeParmDecl` clang invents for each `auto` parameter of an abbreviated function template
  (`x:auto`) is `"isImplicit": true`. A namespace-scope explicit specialization of a function template is a
  `FunctionDecl` with `TemplateArgument` children whose `"range"."begin"` is the `template` of `template <>` and whose
  `"loc"` is the name, followed in the source by the argument list. All of these were verified identical in clang 18
  and 22, except that a declaration's `"range"."begin"` is at a leading `[[attribute]]` in clang 22 and after it in
  clang 18, so the source scans skip attributes.
- **Variables, data members, and attributes** — a `VarDecl` reports `"storageClass"`, `"constexpr"` as declared, and
  `"tls"` for thread storage, but `"inline"` is `isInline()`, also true for a `static constexpr` data member that is
  only implicitly inline, so `ClangAstParser` reads `inline` and `constexpr` from the source span before the name. A
  `FieldDecl` reports `"mutable"` and `"isBitfield"`, with the width as its first expression child, whose range covers
  the width as written. The `"type"."qualType"` of a variable declared `auto` is the deduced type (`const int`, or
  `const auto` in a template). Attributes are child nodes: `WarnUnusedResultAttr` (`[[nodiscard]]`, also the GNU
  `warn_unused_result`), `CXX11NoReturnAttr`, `DeprecatedAttr` with its `"message"`, `UnusedAttr`
  (`[[maybe_unused]]`), `NoUniqueAddressAttr`, and `ConstInitAttr` (`constinit`), whose ranges cover the attribute name
  and arguments (`nodiscard("why")`); `"implicit"` and `"inherited"` mark attributes clang adds or copies from an
  earlier declaration. A literal initializer's range covers the literal as written, while its `"value"` is clang's
  printing (`3.1415899999999999` for `3.14159`, `16` for `0x10`). All of these were verified identical in clang 18 and
  22. On a Windows (MSVC) target clang ignores `[[no_unique_address]]` (it expects `[[msvc::no_unique_address]]`), so
  no node is reported there.
- **Doc comment details** — a `ParamCommandComment` reports `"direction"` (`in`, `out`, `in,out`) with `"explicit":
  true` only when written; each `@code` block is its own `VerbatimBlockComment`; `\link` is a `VerbatimBlockComment`
  named `link` with an empty `"closeName"`, whose `VerbatimBlockLineComment` children are every later line of the
  comment (clang never recognizes `\endlink`). `TextComment` nodes are split at `<` and `&`, also inside backtick code
  spans. All of these were verified identical in clang 18 and 22.
- **Unnamed-entity and member-pointer spellings** — clang names a lambda's closure type and an unnamed type after
  its source location, with the absolute path of the header: `ns::(lambda at C:\src\p.hpp:18:19)`; clang 18 writes
  `(unnamed struct at ...)` where clang 22 writes `(unnamed at ...)`. clang 18 also writes the class of a member
  pointer fully qualified without inline namespaces (`int conf::Statics::*`) where clang 22 keeps it as written
  (`int Statics::*`); a template class (`Box<T>::*`) and a class of another namespace are the same in both.
  `ClangAstParser` removes the locations and writes member-pointer classes relative to the enclosing scopes.
- **Doc comment nodes** — `FullComment`, `ParagraphComment`, `BlockCommandComment`,
  `ParamCommandComment`, and `TextComment` sub-nodes within each declaration carry the
  structured Doxygen documentation comment content. Inline markup is `InlineCommandComment` (with `args`; `@ref x`
  is one with name `ref`, and the quoted label of `@ref x "label"` is the start of the next `TextComment`) and
  `HTMLStartTagComment`/`HTMLEndTagComment` (with `attrs` as `[["name", n], ["value", v]]` pairs). A formula
  (`\f$...\f$`, `\f[...\f]`) is a `VerbatimBlockComment` named `f$`/`f[` that ends the paragraph it is
  written in; the text after it is a new top-level `ParagraphComment`. A `NamespaceDecl` carries its comment as a
  `FullComment` child too; for `namespace a::b` both `a` and `b` (marked `isNested`) carry the same comment.
  A paragraph has a `TextComment` per source line, and clang also splits a line's text at `<` and `&`
  (`std::vector<int>` is `' std::vector'`, `'<int'`, `'>'`); only a text node on a new source line carries a
  `line` in its `loc` (see the location rule above).
  clang 18 and 22 print these nodes identically, except that clang 22 gives the exception type of
  `@throws`/`@exception` and the title of `@par` in the command's `args`, while clang 18 leaves them as the first
  text of the command's paragraph (a `@par` title starts right after the command name, on its line).
- **Comment-only invocation** — when declarations produced by macros have a doc comment above the
  macro use that clang did not attach to them, clang is run a second time with the same flags on a
  temporary header holding only those comments, each followed by a placeholder declaration, so
  their `FullComment` nodes are produced by the same Doxygen parser.
- **Declaration source ranges** — each declaration's `"loc"` and `"range"` endpoints carry the
  byte `"offset"` of a token from the start of the file as stored (including any UTF-8
  byte-order mark) and its `"tokLen"`; inside a macro expansion they carry `"spellingLoc"` and
  `"expansionLoc"` instead. `ClangAstParser` uses these on `ConceptDecl` nodes to read the
  template header and constraint expression of a C++20 concept from the header text, because
  the JSON AST has no spelling for the constraint expression, and on template parameter nodes to
  read each parameter as written (the JSON reports `class` for a constrained parameter and does
  not name its concept), and on dependent using-declarations to read them as written. It also checks whether a deleted
  or defaulted special member's `"range"` `"end"` is inside a macro expansion, to tell a member a
  macro generates from one written by hand whose name alone is spelled through a macro. No version probed has an
  explicit-specifier field on a `CXXConstructorDecl` or `CXXConversionDecl` (no key and no expression child), but
  their `"range"` `"begin"` is the first decl-specifier (never the `template <...>` header of a wrapping
  `FunctionTemplateDecl`) and `"loc"` is the name, so `ClangAstParser` reads `explicit` or `explicit(...)` from the
  text between them. clang 22 starts the range at a leading `[[attribute]]` and clang 18 after it.
- **Target selection** — a `--target=<triple>` argument passed through `--clang-arg` (for example
  `--target=arm-none-eabi`) makes clang parse the headers for that target, with its builtins and predefined
  macros, so headers for embedded or cross-compiled targets can be documented on any host.
- **Calling-convention spelling** — clang spells a declared calling convention in `"type"."qualType"` as a
  trailing type attribute, such as `int () __attribute__((cdecl))`, `int () const __attribute__((thiscall))`,
  or `void (*)(int) __attribute__((stdcall))`, whether the header wrote `__cdecl`, `__stdcall`, a macro, or
  the attribute. The spelling is the same in every clang version and for every target probed (x86 and x64
  Windows, x64 Linux, AArch64 Linux and macOS); a convention the target does not support is reported as a
  `-Wignored-attributes` warning, not an error. `ClangAstParser` removes these attributes from every type.
- **Literal spelling of template arguments** — clang spells a character template argument in `"type"."qualType"` as a
  quoted literal, never as its integer value, with its encoding prefix and with quotes and backslashes escaped
  (`LiteralBox<'('> (*(int))(double)`, `LiteralBox<'\''>`, `Utf8LiteralBox<u8'('>`), and a C++20 class-type string
  argument as an escaped string (`TextBox<"x\"(y">`); a character or string operand of `decltype` or `noexcept` is
  spelled the same way (`decltype(')')`, `noexcept(sizeof(LiteralBox<')'>) > 0)`). A raw string operand is re-spelled
  as an ordinary escaped string, and digit separators are dropped (`Num<1000>` for `Num<1'000>`). The spellings are
  byte-identical in clang 18 and 22. The quotes of such literals are therefore always balanced, so `ClangAstParser`
  steps over them whole when it looks for the parameter list and declarator groups of a function type; the
  conversion `operator LiteralBox<'('>` is named only `operator LiteralBox` in `"name"` in both versions, so its name
  is rebuilt from `qualType`.
- **Expression spelling of template arguments** — clang spells an expression template argument in
  `"type"."qualType"` as written in the header, byte-identically in clang 18 and 22: a `>` comparison in its parentheses
  (`ComparisonBox<(1 > 2)>[2]`, `ComparisonPairBox<int, (3 > 2)>[2]`), a `<`, `<<`, or `<=` comparison written
  without parentheses printed without them and with a space on each side of the operator (`ComparisonBox<1 < 2>[2]`,
  `ComparisonNumberBox<1 << 2>[2]`, `ComparisonBox<comparison_low <= comparison_high>[2]`), a dependent comparison
  inside array bounds kept there (`ComparisonTypeBox<int[N > 1 ? 1 : 2]>[2]`; a non-dependent bound is folded, as
  in `ComparisonTypeBox<int[1]>`), and every template-id with no space before its `<` and nested lists closed by `>>`
  (`ComparisonTypeBox<ComparisonBox<(1 > 2)>>[2]`). `CppSpellingScanner.Nesting` relies on these spellings to tell a
  template-argument list from a comparison.
- **Clang discovery** — the parser locates the clang executable using this priority order:
  (1) `CppGeneratorOptions.ClangPath` when explicitly set;
  (2) the `APIMARK_CLANG_PATH` environment variable when set (allows project-wide or CI-wide
  configuration without repeating the path on every invocation);
  (3) `clang` on the system PATH;
  (4) `xcrun clang` on macOS if the PATH search fails;
  (5) vswhere-located LLVM clang on Windows, then `C:\Program Files\LLVM\bin\clang.exe`.
  When a path is supplied by option (1) or (2) and the file does not exist on disk, an
  `InvalidOperationException` is thrown immediately with a clear diagnostic message.
- **Clang invocation timeout** — the `clang` subprocess invocation is bounded by a configurable
  timeout, not a clang feature itself but an ApiMark-side safeguard against a hung invocation
  (e.g. a first-run Xcode license prompt blocked on stdin). The timeout is resolved using the
  same explicit-option-over-environment-variable precedence as clang discovery: (1)
  `CppGeneratorOptions.ClangTimeoutMilliseconds` when explicitly set; (2) the
  `APIMARK_CLANG_TIMEOUT_MS` environment variable when set; (3) a built-in 120000ms (2 minute)
  default. The process (and its tree) is killed and an `InvalidOperationException` is thrown
  if the timeout is exceeded.

### Integration Pattern

Clang is consumed by `ClangAstParser` in `src/ApiMark.Cpp/CppAst/ClangAstParser.cs`. The
integration follows these steps:

1. `ClangAstParser.Parse` discovers the clang executable using the priority order described
   under *Features Used* above: explicit `CppGeneratorOptions.ClangPath` → `APIMARK_CLANG_PATH`
   environment variable → `clang` on PATH → `xcrun` on macOS → vswhere / default LLVM path on Windows.
2. The parser builds a combined `#include` header file that includes every file in the configured
   public include roots (after applying `ApiHeaderPatterns` gitignore-style filters).
3. The parser constructs a clang command line: `-Xclang -ast-dump=json -fsyntax-only -x c++` followed by include
   path flags (`-I`, `-isystem`), preprocessor defines (`-D`),
   any additional compiler arguments from `--clang-arg` or `ApiMarkClangArgs` (verbatim, in order), and the
   combined header file.
4. Clang is launched via `Process.Start`; stdout is copied byte for byte into a temporary file
   while stderr is read, and the file is then read once as a stream with `Utf8JsonReader`, so
   output larger than the longest .NET string (such as a test file that includes GoogleTest
   with C++20) can be parsed. While streaming, the parser replays clang's location
   de-duplication and keeps a pruned `JsonDocument` with only the namespaces, the properties of
   namespace-scope declarations, and the children of owned declarations; it reads base classes
   in headers that are not owned back from the file only when a using-declaration needs them.
   The file needs free space of about the size of the output in the temporary folder and is
   deleted when parsing ends.
5. `ClangAstParser` walks the pruned JSON AST, collecting only nodes that satisfy both
   ownership conditions: (a) the node's `"loc.file"` falls under a configured
   public include root, and (b) the file path is present in `_selectedHeaders` —
   the set of header files resolved by `GlobFileCollector` from the
   `ApiHeaderPatterns` glob list. This two-condition filter ensures that headers
   transitively included from dependency libraries are excluded even when they
   reside under a public include root. Because clang prints `"file"` only when it changes,
   the parser replays clang's location de-duplication over the whole document while
   streaming it (step 4) to recover each declaration's file (the macro use site for
   macro-produced declarations).
6. The collected declarations are assembled into a `CppCompilationResult` and returned to
   `CppGenerator` for output generation.
