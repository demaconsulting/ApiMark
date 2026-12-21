## CppAstModel

![CppAstModel Structure](ApiMarkCppView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

CppAstModel defines the immutable record types that represent the parsed C++ AST
and extracted Doxygen comments returned by `ClangAstParser` and consumed by the
Cpp emitters, and the lexical rules (`CppSpellingScanner`) by which every unit scans
the C++ type and expression spellings those records hold.

### Data Model

| Record | Description |
| --- | --- |
| `CppAccessibility` | Enum: `Public`, `Protected`, `Private`. |
| `CppSourceLocation` | File path and line number of a declaration. |
| `CppParamDoc` | Documented parameter name and description, and the direction of `@param[dir]` (`null` when none). |
| `CppCodeExample` | Example of a `@code` block or Markdown code block: the code and its language (`cpp` by default). |
| `CppDocComment` | Parsed Doxygen comment: Summary, Details, Params, Returns, Examples (members listed below). |
| `CppDocSection` | Labeled block of a doc comment (`@note`, `@warning`, `@pre`, titled `@par`, ...): label and text. |
| `CppBaseType` | Direct base: name, written access (`null` if none), `virtual` and pack-expansion flags. |
| `CppTemplateParam` | Template parameter: name (empty when unnamed), declaration as written, pack flag. |
| `CppEnumValue` | Enumerator name, optional doc comment, and initializer as written (`null` when none). |
| `CppParameter` | Function parameter: name, type name, optional default value. |
| `CppField` | Class field (members listed below the table). |
| `CppFunction` | Function or method (members listed below the table). |
| `CppClass` | Class or struct (members listed below the table). |
| `CppEnum` | Scoped or unscoped enum: name, values, deprecated flag, location, doc (init members listed below). |
| `CppTypeAlias` | `using` alias, `typedef`, or alias template: name, underlying type, flags, location, doc. |
| `CppUsingDeclaration` | Dependent using-declaration: name, declaration as written, accessibility, location, doc. |
| `CppConcept` | C++20 concept: name, template params, header, constraint, deprecated flag, location, doc. |
| `CppVariable` | Namespace-scope variable or variable template (members listed below the table). |
| `CppNamespaceDecl` | Namespace: qualified name, classes, functions, enums, aliases, doc, concepts, variables. |
| `CppCompilationResult` | Parsed namespaces plus clang error/fatal-error lines. |

The members of the larger model types are:

- `CppField`: name, type, accessibility, static/deprecated flags, location, doc, optional compile-time literal value.
- `CppFunction`: name, return type, parameters, accessibility, static/virtual/constructor/variadic/deprecated/deleted
  flags, location, doc.
- `CppDocComment`: also `TemplateParams` (init property, default empty) for `@tparam` entries, and the init
  properties `Exceptions` (`@throws`/`@throw`/`@exception` entries as `CppParamDoc` named by exception type),
  `ReturnValues` (`@retval` entries named by value), `SeeAlso` (`@see`/`@sa` texts), and `Sections`
  (`CppDocSection` labeled blocks), each default empty and in source order. `Details` holds every paragraph after
  the summary, separated by blank lines, with Markdown list items on their own lines. All text is Markdown with
  inline markup already converted.
- `CppNamespaceDecl`: `Doc` holds the comment of the first documented block of the namespace in an owned header
  (`namespace a::b` documents `b` only), or `null`.
- `CppFunction`: also `TemplateParams` (init property, default empty) for a function template: a free function
  template, a member function template, or a constructor or conversion template.
- `CppFunction`: also the declarator details, init properties defaulting to undeclared so existing positional
  callers keep their meaning: `Qualifiers` (default empty; the cv-qualifiers, ref-qualifier, and exception
  specification after the parameter list as clang spells them, such as `const noexcept`, `&&`, or
  `noexcept(sizeof(int) == 4)`, never a calling convention or other `__attribute__`), `HasTrailingReturn` (declared
  `auto f(...) -> R`; `ReturnTypeName` then holds `R`), `IsOverride`, `IsFinal`, `IsPure` (`= 0`), `IsConversion`
  (a conversion function, written without a return type, whose `Name` is `operator` followed by its conversion type
  as declared, such as `operator T *` or `operator size_type`), and `ExplicitSpecifier` (default empty; `explicit`, or
  `explicit(expression)` for a C++20 conditional one, as written on a constructor or conversion function).
- `CppFunction`: also the declaration-head details, init properties defaulting to undeclared: `IsInline`,
  `IsConstexpr`, and `IsConsteval` (only where written, never implied: a defaulted constructor that is implicitly
  constexpr is not marked), `IsDefaulted` (`= default`), `IsSpecialization` and `TemplateArguments` (an explicit
  specialization of a function template and the argument list written after its name, such as `<int>`, or `null`
  when deduced), `RequiresClause` (the constraint after the template header) and `TrailingRequiresClause` (the
  constraint after the declarator), both as written on one line without the `requires` keyword.
- `CppDocComment`: `Examples` (init property, default empty), one `CppCodeExample` (`Code`, `Language`) per `@code`
  block and per Markdown fenced or indented code block of the description or the `@details`/`@remarks` text, in source
  order; `CppParamDoc`: `Direction` (init property,
  default `null`), the direction written on `@param[in]`, `@param[out]`, or `@param[in,out]` (`in`, `out`, `in,out`).
  The doc text is Markdown with `<`, `>`, and a stray `&` escaped outside code spans, and with C++ text in the form of a
  link written with `\[`.
- `CppFunction`, `CppField`, `CppVariable`, `CppClass`, and `CppEnum`: also `Attributes` (init property, default
  empty), the standard attributes without brackets in source order (`nodiscard`, `nodiscard("why")`, `noreturn`,
  `deprecated("msg")`, `maybe_unused`, `no_unique_address`), and `DeprecationMessage` (init property, default `null`),
  the message of a `deprecated` attribute, empty when it has none, `null` without the attribute.
- `CppField`: also the declaration specifiers as written, init properties defaulting to undeclared: `IsConstexpr`,
  `IsInline` (only a written `inline`, not the implicit one of a `static constexpr` member), `IsMutable`,
  `IsConstinit`, `IsThreadLocal`, and `BitWidth` (the width of a bit-field as written on one line, else `null`).
- `CppVariable`: also `IsConstinit` and `IsThreadLocal` (init properties, default `false`).
- `CppParameter`: also `IsExplicitObject` (init property, default `false`) for a C++23 explicit object parameter
  declared with `this`.
- `CppClass`: also `Enums` (init property, default empty) for public nested enums, and `IsSpecialization` (init
  property) for an explicit or partial class template specialization, whose `Name` then holds the template
  arguments as written (`traits<int>`, `traits<T *>`).
- `CppClass`: also `UsingDeclarations` (init property, default empty) for the dependent using-declarations of a
  class template, which cannot be resolved to members.
- `CppClass`: also `ClassKey` (init property, default `class`; `struct` or `union` as declared) and
  `IsTypedefNamed` (init property, default `false`) for an unnamed record named by a `typedef`, so the declaration
  line shows the class as declared.
- `CppBaseType`: also the init properties `Access` (the access specifier written for the base, or `null` when none
  is written and the class key's default applies), `IsVirtual`, and `IsPackExpansion` (`Bs...`; `Name` holds the
  pattern without the ellipsis).
- `CppEnum`: also the init properties `ScopedKeyword` (`class` or `struct` for a scoped enumeration, else `null`),
  `UnderlyingType` (the fixed underlying type as written, else as clang reports it, or `null` when none is declared),
  and `IsTypedefNamed`.
- `CppEnumValue`: also `Initializer` (init property): the initializer as written on one line (`0x10`, `1u << 0`), the
  computed value when the text cannot be read, `/* ... */` when it is longer than 64 characters, or `null` when the
  enumerator has none.
- `CppNamespaceDecl`: also `IsInline` (init property, default `false`) for a namespace declared `inline` in any of
  its declarations.
- `CppTypeAlias`: also `TemplateParams` (init property, default empty) for an alias template, and `RequiresClause`
  (init property, default `null`) for the constraint of its requires-clause; `CppClass` and `CppVariable` have the
  same `RequiresClause` for a class or variable template.
- `CppVariable`: also `IsSpecialization` (init property, default `false`) for an explicit or partial variable template
  specialization, whose `Name` holds its template arguments as written (`size_v<int>`); an init property rather than a
  constructor parameter, so existing callers of the public record keep compiling.
- `CppVariable`: name, type, template params, constexpr/inline flags, storage class, optional literal value,
  deprecated flag, location, doc.
- `CppClass`: name, base types, template params, members, fields, nested classes, type aliases, deprecated/final flags,
  location, doc.

`CppFunction.IsDeleted` records whether the declaration was explicitly written with
`= delete`; emitters use the flag to append the `= delete` suffix so deleted
operations remain visible in generated documentation.

`CppFunction.ReturnTypeName` is the return type as an abstract declarator, the way clang spells a type
(`int`, `void (*)(int)` for a function returning a function pointer, `int (&)[3]` for one returning an array
reference); emitters put the function's name, parameters, and qualifiers inside its declarator group. For a
placeholder return type it is the placeholder as declared (`auto`, `decltype(auto)`, `const auto &`), not the type
clang deduced from the body.
`CppFunction.IsVirtual` is `true` only where the `virtual` keyword is written; an override that omits it has
`IsOverride` instead.

`CppParameter.DefaultValue` is the default argument as written in the header, on one line (`0U`,
`std::map<int, int>{}`, `FIXTURE_SCALE(2)`); the literal value clang reports when the text cannot be read; `/* ... */`
when the default is longer than 64 characters or cannot be represented; or `null` when there is no default, so a
parameter with a default never reads as required.

`CppField.Value` is a nullable `string?` populated only when `ClangAstParser`
determines the field is `constexpr` or `constinit` and literal-initialized with a single simple
literal (integer, floating-point, character, boolean, or string), including a
leading unary `+`/`-` directly over a literal (e.g. `-5`), as written in the header (`0x10`, `3.14159`); it is
`null` for computed expressions (e.g. `2 * 21`), references to other named constants,
non-constant fields, and fields with no initializer. A field declared with a placeholder type (`auto`) holds its
whole initializer as written instead (or `/* ... */` when longer than 64 characters), and its `TypeName` the
placeholder, so `static constexpr auto value = V;` is valid C++. A field literal is kept
whatever its length. Both C++ emitters append `= {Value}` to the field signature
line when it is non-null. `CppVariable.Value` follows the same rule, except that it
is also `null` for a literal longer than 64 characters (omitted rather than cut).

New members are added as `init` properties with a default (such as
`CppNamespaceDecl.Concepts`, `CppNamespaceDecl.Variables`, `CppTemplateParam.Declaration`,
and `CppTemplateParam.IsPack`), so the original positional constructors keep compiling
and binding.

`CppConcept.TemplateHeader` is always set: it is the template header as written
in the header (whitespace runs collapsed), or one synthesized from the parameter
names when the source text cannot be recovered. `CppConcept.ConstraintExpression`
is the text after `=` as written (macro invocations kept, line endings normalized
to `\n`), or `null` when it cannot be recovered; emitters then show `...`.

The type spellings the records hold (`CppFunction.ReturnTypeName`, `CppParameter.TypeName`, `CppField.TypeName`,
`CppFunction.Qualifiers`) and the source text read for defaults and template arguments may hold character and string
literals, such as the `'('` of `LiteralBox<'('> (*)(int)`, the `"a)b"` of `decltype("a)b")`, or the raw string
`R"x(q)")x"`. A literal may contain any bracket, parenthesis, quote, or comma, so `CppSpellingScanner` defines how a
literal is found in such text, and every bracket scanner of the parser, the emitter, and the type-link resolver steps
over literals through it.

The same spellings hold template arguments that are expressions, which clang prints as written: a `>` comparison in
its parentheses (`ComparisonBox<(1 > 2)>[2]`), a `<`, `<<`, or `<=` comparison without parentheses
(`ComparisonBox<1 < 2>[2]`, `ComparisonNumberBox<1 << 2>[2]`), and comparisons inside array bounds or braces
(`ComparisonTypeBox<int[N > 1 ? 1 : 2]>`, `Box<bool{2 > 1}>`). So `CppSpellingScanner` also defines the nesting rules
by which every scanner tells a template-argument list from a comparison, held in the `CppSpellingScanner.Nesting`
value: three counters, advanced token by token from left to right.

- `TemplateDepth` — template-argument lists open in the current type context.
- `ExpressionDepth` — expressions open: a `(` opened inside template arguments or inside another expression, a `(`
  directly after an identifier character (`decltype(`, `noexcept(`, `sizeof(`, `_Atomic(`, `__attribute__((`), and
  every `[` and `{`. Inside an expression, `<` and `>` are operators.
- `GroupDepth` — declarator groups and parameter lists: a `(` opened in a type context with no list open. Template
  arguments are tracked again inside them (`void (*)(Box<int>)`, `(Box<(1 > 2)>::*)`).
- `IsTopLevel` — all three counters are zero.

The rules for the token at the scan position (`Advance`):

1. A character or string literal is one token (`SkipLiteral`) and changes nothing.
2. `->` is one token and changes nothing, so a trailing return closes no list.
3. A `(` opens an expression when a list or an expression is open or it follows an identifier character; otherwise a
   group.
4. A `[` or `{` opens an expression.
5. A `)`, `]`, or `}` closes the innermost expression when one is open; otherwise it closes a group, and a list still
   open inside the group was misread (a list cannot span the group's closer), so `TemplateDepth` is reset to zero.
6. Outside expressions, `<<`, `<<=`, `<=`, and `<=>` are operators, each one token. A `<` with whitespace on both
   sides, or after a number, `)`, or `]`, is less-than. Any other `<`, such as one directly after a name as clang
   prints every template-id, opens a list.
7. Outside expressions, a `>` closes one open list, so each `>` of `>>` closes one.

The spacing rule is exact for clang's spellings (verified with the clang versions in use; see the Clang OTS design),
which write every template-id with no space before its `<`. Header text may be spelled differently and is then
misread: a template-id written with spaces around its `<`, such as `Selector<Box < int > >`, reads as a less-than, so
its `>` closes the enclosing list, and `Selector<Box<N<2>>`, written without spaces around a less-than, reads like
nested template-ids and does not close. The parser, the one caller that scans header text, accepts the closing `>` only
when the declaration continues after it and otherwise falls back to clang's spelling (see the ClangAstParser design,
`ParseClassSpecialization`). `OpenTemplate` forces a `<` the caller already knows to be an opener, whatever surrounds
it.

### Key Methods

`CppSpellingScanner` is an internal static class of pure, thread-safe methods and the mutable `Nesting` value each scan
owns:

- `Nesting.Advance(text, index)`, with overloads for the UTF-16 characters of a spelling and the UTF-8 bytes of a
  header, steps over the token at `index` by the rules above and returns the offset after it, always moving forward.
  One generic implementation serves both overloads.
- `SkipLiteral(text, quoteIndex)`, with overloads for the UTF-16 characters of a spelling and the UTF-8 bytes of a
  header, returns the offset just after the literal whose opening quote is at `quoteIndex`, the end of the text when
  the literal is not closed, or -1 when the quote opens no literal. One generic implementation lexes both, reading each
  code unit as its character code, so a header slice and a clang spelling follow the same rules:
  - An encoding prefix (`u8`, `u`, `U`, `L`) comes before the quote and needs no handling.
  - A `"` opens a raw string only when the identifier token that ends at it is exactly `R`, `u8R`, `uR`, `UR`, or
    `LR`, so `BUFFER"x"` is an identifier followed by an ordinary string. The raw string's delimiter runs to the first
    `(`, at most 16 characters with no space, parenthesis, backslash, or control character, and the literal ends at
    `)delim"` with no escapes. Text that breaks the delimiter rules is lexed as an ordinary string.
  - An ordinary character or string literal honors backslash escapes (`'\''`, `"x\"(y"`, `'\\'`).
  - A `'` is a digit separator, not a literal, when the preprocessing-number token holding it (found by walking back
    over letters, digits, `_`, `.`, and `'`) starts with a digit, or with a `.` followed by a digit. The whole token is
    checked, so `1'000` and `0x1'F` are numbers while the prefix of `u8'('`, which ends in a digit, still opens a
    literal.
- `MaskLiterals(text)` returns a same-length copy in which every character of every literal, quotes included, is `_`
  (an identifier character), so a scanner that does not know about literals, such as a regular expression or an
  `IndexOf` search, can search the copy and slice the original at the same offsets. A text with no quote is returned
  unchanged, without a copy.
- `FindMatchingParenthesis(text, open)` returns the `)` matching a `(`, advancing a `Nesting` until the groups and
  expressions opened by it are closed, so brackets and braces count and angle brackets never do; -1 when it is not
  closed.
- `SkipTemplateArguments(text, open)` returns the offset after the `>` that closes a template-argument list, advancing
  a `Nesting` that starts with the list at `open` open, so parenthesized expressions (`Box<(1 > 2)>`), bounds and
  braces (`TBox<int[N > 1 ? 1 : 2]>`, `Box<bool{2 > 1}>`), unparenthesized comparisons (`Box<1 < 2>`,
  `IBox<1 << 2>`), and literals (`Box<'>'>`) are stepped over whole; the end of the text when it is not closed or a
  closer opened before the list ends it.
- `FindTopLevel(text, target)` returns the first `target` met while the `Nesting` is at the top level, outside
  template arguments, parentheses, brackets, braces, and literals (`Box<(1 > 2)>[2]` has its bounds at the last `[`);
  -1 when there is none.
- `MaskNestedText(text)` returns a same-length copy in which the literals, the content of every outermost
  template-argument list, and the content of every expression opened outside template arguments are `_`, with their
  outer delimiters kept (`Box<(1 > 2)> (*)(int)` becomes `Box<_______> (*)(int)`, `decltype(a < b)[2]` becomes
  `decltype(_____)[_]`). Any `(` left in the copy is a declarator group, a parameter list, or the opener of a type
  specifier, so the emitter and the type-link resolver search the copy and slice the original at the same offsets.
- `ReadQualifierChain(masked, star, out chainStart)` reads, in a copy returned by `MaskNestedText`, the qualifier
  chain that ends just before the `::*` at `star`: the class of a member pointer, as the start and end offsets of its
  components (identifiers, each with optional template arguments, which are masked so the `<` before a `>` is theirs)
  from the outermost (`ns`, `Box<_>`, `Inner` for `int ns::Box<_>::Inner::*`); empty when no identifier precedes the
  `::*`. A leading global `::` is not a component.
- `HasGlobalQualifier(masked, chainStart)` returns whether the chain starts with a global qualifier: a `::` just
  before `chainStart` that follows no name, template-argument list, or group (`int ::Box::*`,
  `void (::ns::Box::*)()`, but not `decltype(x)::Box::*`). clang 22 keeps a global qualifier as written in a
  member-pointer class, and it belongs to the class, not to the type before it. The parser uses both functions to
  write member-pointer classes relative to the enclosing scopes, and the type-link resolver to link the class of a
  member pointer.
- `CollapseWhitespaceOutsideLiterals(text)` returns a copy in which each whitespace run outside literals is one space
  and the runs at the ends are removed; a literal is copied whole, so the whitespace that is part of its value stays
  (`TextBox<"a  b">` is not renamed `TextBox<"a b">`). It is built in one pass with a `StringBuilder`.

### Error Handling

N/A for the records - validation occurs in `ClangAstParser` before record construction. `CppSpellingScanner` never
throws for an in-range offset: an unterminated literal ends at the end of the text, so every scan moves forward and
stops, and an offset that is not a quote or is out of range opens no literal. `Nesting.Advance` always returns an
offset after the token, and a closer with nothing open changes nothing, so malformed text (an unclosed list or a stray
closer) ends a scan at the end of the text rather than looping or failing.

### External Interfaces

N/A - in-process value model only.

### Dependencies

N/A - self-contained immutable records with no runtime dependencies beyond the BCL.

### Callers

- **ClangAstParser** — constructs all model records, splits function types and reads defaults, explicit
  specifiers, and specialization arguments with `CppSpellingScanner`, and drives `CppSpellingScanner.Nesting` over
  header bytes to read specialization arguments and over function types to find the end of their qualifiers.
- **CppGenerator** — iterates model records when building the known-type map and
  grouping namespaces.
- **CppEmitter** — reads the model to build signatures, tables, and links, and finds declarator groups
  (`MaskNestedText`) and array bounds (`FindTopLevel`) with `CppSpellingScanner`.
- **CppTypeLinkResolver** — finds declarator groups and member pointers in type spellings with
  `CppSpellingScanner.MaskNestedText` and reads the class of a member pointer with `ReadQualifierChain`.
- **CppEmitterGradualDisclosure** — reads the model to generate multi-file output.
- **CppEmitterSingleFile** — reads the model to generate single-file output.
