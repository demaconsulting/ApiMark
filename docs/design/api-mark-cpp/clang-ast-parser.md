## ClangAstParser

![ClangAstParser Structure](ApiMarkCppView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

ClangAstParser is the internal C++ parsing unit used by `CppGenerator`. It builds
a temporary combined header, invokes `clang -ast-dump=json`, walks the returned
`TranslationUnitDecl`, and converts owned declarations into `CppAstModel`
records.

### Data Model

**CppCompilationResult**: immutable result returned by `Parse`.

- `Namespaces`: `IReadOnlyList<CppNamespaceDecl>` — parsed namespaces that contain
  owned declarations.
- `Errors`: `IReadOnlyList<string>` — stderr lines classified as `: error:` or
  `: fatal error:` by `CollectStderrErrors`.

**NamespaceBuilder** (private inner class): mutable namespace accumulator used
while walking the JSON AST.

**_sourceCache** (private field): `Dictionary<string, byte[]?>` of header bytes
read while recovering concept source text, keyed by the path clang reports;
`null` records an unreadable file. Lives for one `Parse` call.

### Key Methods

#### Process orchestration

- **Parse** (`IReadOnlyList<string> headers`, `CppGeneratorOptions options`) →
  `CppCompilationResult` — validates the header list, resolves clang, builds the
  temporary combined header, runs the process, parses the JSON document, and returns
  `CppCompilationResult`.

  - *Preconditions*: `headers` must not be null or empty; each entry must be
    non-whitespace. `options` must not be null.
  - *Postconditions*: returned `Namespaces` contains only declarations from the
    supplied header files; `Errors` contains only stderr `error` or `fatal error`
    lines.
- **FindClangExecutable** — resolves clang from explicit path, environment,
  PATH, `xcrun clang`, or Windows LLVM discovery.
- **RunProcess** — launches the clang subprocess and concurrently drains
  stdout (JSON AST) and stderr on background tasks to prevent pipe-buffer
  deadlock; bounds the wait by a timeout resolved in precedence order (test
  seam > `CppGeneratorOptions.ClangTimeoutMilliseconds` > `APIMARK_CLANG_TIMEOUT_MS`
  environment variable > built-in 120000ms default) and kills the process tree,
  throwing `InvalidOperationException` when the process cannot be started, does
  not exit within the resolved timeout, or exits non-zero with no usable JSON
  present.
- **BuildArguments** — assembles the ordered clang argument list: AST-dump and
  input-type flags, `-std=`, `-I` roots, `-isystem` paths, `-D` defines, then the
  `AdditionalCompilerArguments` verbatim and in order (so they can override earlier
  flags, since clang honors the last `-std=`, or add flags such as `--target=`), and
  finally the header path. The arguments go through `ProcessStartInfo.ArgumentList`,
  so no shell quoting applies.
- **CollectStderrErrors** — filters stderr to `error` and `fatal error` lines
  only.

#### AST walking

- **WalkTranslationUnit** — starts traversal at the root `inner` array.
- **WalkNodes** — updates current-file tracking and dispatches each child node by
  `kind` (`NamespaceDecl`, `ClassTemplateDecl`, `CXXRecordDecl`, `EnumDecl`,
  `TypeAliasDecl`, `FunctionDecl`, `FunctionTemplateDecl`, `ConceptDecl`); other
  kinds are skipped.
- **WalkNamespace** — extends the namespace qualification and recurses.
- **WalkClassTemplate** — collects template parameters before delegating the
  primary `CXXRecordDecl`.

#### Declaration parsers

- **ParseClass / BuildClass** — build `CppClass` records, including methods,
  fields, nested classes, aliases, deprecation, `final`, and direct base types.
  Members declared before any access specifier take the default access of the
  class key in `tagUsed`: public for `struct` and `union`, private for `class`.
  Nested records go through the same method, so nested unions follow the same rule.
  Base-type extraction uses two paths: clang 18+ top-level `bases` array first,
  and older-clang `CXXBaseSpecifier` children through `HandleCxxBaseSpecifier`
  when the top-level array is absent.
- **HandleNestedCxxRecord** — parses public nested class definitions.
- **HandleClassTemplate** — parses public nested class templates.
- **HandleTypeAliasInClass** — parses public class-scoped aliases.
- **ParseFreeFunction** — unwraps `FunctionTemplateDecl` when needed and builds
  namespace-level `CppFunction` records.
- **ParseEnum** — builds `CppEnum` and enumerator records, including per-value
  comments.
- **ParseTypeAlias** — builds namespace-level `CppTypeAlias` records.
- **ParseConcept** — builds namespace-level `CppConcept` records for C++20
  `ConceptDecl` nodes (concepts may only be declared at namespace scope): template
  parameter names from `TemplateTypeParmDecl`, `NonTypeTemplateParmDecl`, and
  `TemplateTemplateParmDecl` children, the doc comment from `FullComment`, and
  deprecation from `isDeprecated` or a `DeprecatedAttr` child. clang exposes the
  constraint only as an expression tree, so the template header and constraint
  text are recovered by `ReadConceptSourceText`. When that fails, the header is
  synthesized as `template <typename A, typename B>` from the parameter names and
  the constraint is `null`; parsing never fails because of it.
- **ReadConceptSourceText** — reads the selected header's bytes once per parse
  (cached in `_sourceCache`; unreadable files cache `null`) and slices them by the
  byte offsets clang reports, which count from the start of the file as stored,
  including any UTF-8 byte-order mark, so slicing bytes before decoding UTF-8 is
  exact and CRLF files need no special handling. The template header is the text
  from `range.begin` (the `template` keyword) to `loc` (the concept name), without
  the trailing `concept` keyword and with whitespace runs collapsed to one space.
  The constraint is the text from the end of the name to
  `range.end.offset + range.end.tokLen`, trimmed, after skipping any leading
  `[[...]]` attribute groups and the `=` sign, with CRLF normalized to LF.
  `TryGetEndpoint` prefers an endpoint's `expansionLoc` (where a macro is written)
  and rejects an endpoint that names a file other than the current header. When the
  end is inside a macro expansion, clang reports only the macro name, so
  `ExtendThroughMacroArguments` extends the slice through a following balanced
  `(...)` argument list (parentheses in string literals are not recognized). A
  concept name produced by a macro, an endpoint in another file, out-of-range
  offsets, or a missing `=` yield `null` for the affected part.
- **ParseMethod** — builds `CppFunction` records for constructors and methods,
  including `IsDeleted` and default parameters.
- **ParseField** — builds `CppField` records for instance and static members.
  `VarDecl` nodes (static class members) and `FieldDecl` nodes are both inspected
  for a `constexpr` flag (`node.constexpr`); when the field is `constexpr`, the
  sole non-comment/non-attribute child of `inner` (the initializer expression, if
  any) is passed to `ExtractConstexprFieldValue` and the resulting display string
  (or `null`) is stored as `CppField.Value`. Non-`constexpr` initializers are never
  inspected, since they are not guaranteed to be compile-time constant.
- **ExtractConstexprFieldValue** — recursively unwraps pure pass-through wrapper
  nodes clang inserts around literals (`ImplicitCastExpr`, `ConstantExpr`,
  `MaterializeTemporaryExpr`, `ExprWithCleanups`), then renders a display string
  for the following literal kinds: `IntegerLiteral`/`FloatingLiteral`/`StringLiteral`
  (clang's own pre-formatted `value` JSON string), `CXXBoolLiteralExpr` (via
  `ExtractBoolLiteralDefaultValue`), `CharacterLiteral` (via
  `ExtractCharacterLiteralValue`), and `UnaryOperator` (via
  `ExtractConstexprUnaryLiteralValue`). Any other node kind — e.g. `BinaryOperator`
  (a computed expression such as `2 * 21`) or `DeclRefExpr` (a reference to another
  named constant) — yields `null`, so the rendering feature never displays a
  folded or reconstructed value for anything other than the literal the user wrote
  directly.
- **ExtractConstexprUnaryLiteralValue** — reconstructs a leading `+`/`-` operator
  applied directly to a literal operand (e.g. `-5`) as the display string
  `"{op}{operandValue}"`, but only when the operand — after resolving its kind
  through `UnwrapPassThroughKind` — is not itself a `UnaryOperator`; this rejects
  a nested unary chain such as `- -5` (which would otherwise reconstruct as the
  misleading `--5`, readable as a C++ decrement expression rather than a
  double-negation) before delegating the actual value extraction to a recursive
  call to `ExtractConstexprFieldValue`. Any other unary opcode, or one wrapping a
  non-literal/computed operand (e.g. `-(2 * 21)`), yields `null` so compound
  expressions are never rendered as if they were literals.
- **UnwrapPassThroughKind** — resolves the `kind` of a node after unwrapping the
  same pure pass-through wrapper kinds that `ExtractConstexprFieldValue` unwraps,
  without extracting a value; used solely by `ExtractConstexprUnaryLiteralValue`
  to detect a nested `UnaryOperator` operand.
- **ExtractCharacterLiteralValue** — converts the clang-reported numeric code
  point of a `CharacterLiteral` node into a single-quoted C++-style display
  string: `0` renders as `'\0'`, and `\n`/`\r`/`\t`/`\\`/`'` render as their named
  escape forms; printable ASCII (32–126) renders as the bare character (e.g.
  `'A'`); anything else renders as the bare decimal code point as text (to avoid
  misrepresenting non-ASCII code points). Returns `null` when the `value` property
  is absent or not a JSON number.
- **ParseParameter / ExtractDefaultValue** — extract parameter shapes and simple
  default-argument display strings.
- **ParseAccessSpec** — converts clang access specifiers to `CppAccessibility`.

#### Comment and text handling

- **ParseFullComment** — converts `FullComment` nodes into `CppDocComment`.
- **HandleBlockCommandComment** — processes `@brief`, `@details`, `@remarks`,
  `@return`, `@returns`, and `@note`.
- **HandleParamCommandComment** — extracts `@param` entries.
- **CollectText / CollectTextNodes** — flatten text-comment content; render `InlineCommandComment`
  (`b` → `**`, `em`/`e`/`a` → `*`, `c`/`p` → backticks, trailing punctuation kept outside markers, the
  argument word is never dropped) and flat `HTMLStartTagComment`/`HTMLEndTagComment` pairs for
  `b`/`strong`/`i`/`em` (each tag instance is tracked on a stack so nested same-family tags match
  one-for-one; unmatched end tags are ignored and unclosed tags have their markers removed).
- **CollectVerbatimBlockText** — captures `@code` blocks as multi-line examples. clang exposes
  `@code{.py}` as a first verbatim line `{.py}`; it is removed from the code and its language,
  sanitized to letters, digits, and `+#-_`, is stored in the `CppDocComment.ExampleLanguage` init
  property (default
  `cpp`). Emitters pass it to `WriteCodeBlock`.
- **NormalizeSingleLine** — collapses multi-line text to a single paragraph line.

#### Type and location helpers

- **ExtractReturnType** — scans the function `qualType` string from right to left
  to find the outermost parameter-list opening parenthesis, allowing template
  return types such as `std::pair<int, int> (int)` to be reduced to
  `std::pair<int, int>`.
- **UpdateCurrentFile / GetCurrentSourceLocation** — preserve source-file and line
  context across clang nodes that omit `loc.file`.
- **IsOwned** — enforces the selected-header plus include-root ownership rule.
  Uses `ApiMark.Core.PathHelpers.NormalizeCase` to resolve the source file, and
  `ApiMark.Core.PathHelpers.NormalizeCaseDirectory` to resolve each configured public
  include root, to their actual on-disk casing (rather than guessing case sensitivity
  from the operating system); `NormalizeCaseDirectory` guarantees each normalized root
  ends with exactly one trailing separator and never corrupts a bare filesystem root
  (e.g. `C:\` or `/`) into an ambiguous drive-relative or empty path the way a manual
  trim-then-normalize composition would. The method then checks the
  root-prefix match via `StringComparison.Ordinal` (the same case-sensitive
  comparison `PathHelpers.Comparer` exposes) and the selected-headers membership
  check via the `PathHelpers.Comparer`-backed `_selectedHeaders` set, so header
  path matching is correct regardless of the build host's file-system case
  sensitivity. Both the per-declaration ownership result (keyed by the
  as-supplied, non-normalized source file) and the normalized public include
  roots (computed once by the constructor) are memoized, since `_currentFile`
  commonly repeats across many consecutive declarations. `Parse` normalizes
  `CppGeneratorOptions.PublicIncludeRoots` once up front — before building the
  clang `-I` arguments — and passes both the resulting `normalizedOptions` and
  the same `directoryEntryCache` instance into this constructor, so re-deriving
  `_normalizedPublicIncludeRoots` here is a cheap, already-cached no-op (every
  directory segment was already enumerated and cached during `Parse`'s own
  normalization pass) rather than a fresh re-scan. This also keeps the
  constructor correct on its own if it is ever invoked with un-normalized
  options and a fresh cache directly.
- **GetKind / GetName / GetQualType / GetNsBuilder / BuildNamespaces** — JSON and
  namespace-builder utilities.

### Error Handling

- `ArgumentNullException` — thrown when `headers` or `options` is null.
- `ArgumentException` — thrown when `headers` is empty or contains null/whitespace
  entries.
- `InvalidOperationException` — thrown when clang cannot be found, when clang exits
  non-zero and produces no usable JSON, or when stdout is not valid JSON.
- Temporary combined-header cleanup occurs in a `finally` block regardless of
  success or failure.

### External Interfaces

#### clang (consumed)

- *Type*: out-of-process OTS CLI tool.
- *Role*: consumer.
- *Contract*: launches clang as a subprocess via `RunProcess`, captures stdout
  (JSON AST) and stderr, and maps a non-zero exit code with no usable JSON to
  `InvalidOperationException`.
- *Constraints*: must be discoverable at runtime.

### Dependencies

- **CppGeneratorOptions** — supplies include roots, defines, standard, clang path,
  clang subprocess timeout, and additional compiler arguments.
- **CppAstModel** — destination record model for parsed output.
- **System.Text.Json** — used for JSON parsing and traversal.
- **PathHelpers** — `NormalizeCase` and `NormalizeCaseDirectory` resolve source files and
  public include roots to their actual on-disk casing for the ownership check.

### Callers

- **CppGenerator** — sole caller of `ClangAstParser.Parse`.
