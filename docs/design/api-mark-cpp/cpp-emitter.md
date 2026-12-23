## CppEmitter

![CppEmitter Structure](ApiMarkCppView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

CppEmitter implements `IApiEmitter` for C++ documentation. It stores the parsed
namespace declarations, dispatches to the format-specific emitter selected by
`EmitConfig.Format`, and centralizes the shared helper methods used by both the
single-file and gradual-disclosure layouts. The unit spans two source files: `CppEmitter.cs` and the partial
`CppEmitter.Documentation.cs`, which holds the doc-comment rendering both layouts share, so the two output
formats cannot drift apart in what documentation they show.

The shared sections it writes escape every C++ name with `MarkdownEscaper.Escape`: the H1 and H2
headings of a combined member page (`\_M_get(int \*) (Method)`), the names of a Template
Parameters table, and the type and namespace cells of an External Types table.

### Data Model

**CppEmitter.NamespaceDeclarations** (internal class): mutable namespace-grouping
accumulator populated during `CppGenerator.Parse`.

- `DisplayName`: `string` — the name shown in headings and api.md: the qualified namespace name using `::`, or
  `GlobalNamespaceDisplayName` (`(global namespace)`) for the global namespace.
- `QualifiedName`: `string` — the qualifier of the namespace's declarations in signatures, comments, type links,
  and coverage reports; empty for the global namespace (defaults to `DisplayName` when not given).
- `Doc`: `CppDocComment?` — optional namespace documentation.
- `File`: `MarkdownFragment?` (settable) — the namespace text from a Markdown file
  (`CppGeneratorOptions.NamespaceDocs`), set by `CppGenerator` only for a namespace without a doc comment; the
  emitters write it in place of `Doc`.
- `IsInline`: `bool` (init) — whether the namespace is an inline namespace, copied from `CppNamespaceDecl.IsInline`;
  drives `BuildInlineNamespaceNote`.
- `Classes`: `List<CppClass>` — owned classes and structs.
- `Enums`: `List<CppEnum>` — owned enums.
- `TypeAliases`: `List<CppTypeAlias>` — owned namespace-level aliases.
- `FreeFunctions`: `List<CppFunction>` — owned free functions.
- `Concepts`: `List<CppConcept>` — owned C++20 concepts.
- `Variables`: `List<CppVariable>` — owned namespace-scope variables and variable templates.

**CppExternalTypeInfo** (internal record, defined in `CppExternalTypeInfo.cs`):
per-page external-type entry emitted in an `External Types` section — see
*CppTypeLinkResolver Data Model* for the full definition.

**CppTypePageWriteContext** (internal record): bundles per-type-page constants for
member page and table generation.

- `Factory`: `IMarkdownWriterFactory`
- `NsKey`: `string`
- `NsDisplayName`: `string`
- `Class`: `CppClass`
- `CppResolver`: `CppTypeLinkResolver`
- `Scope` (computed): `Qualify(NsDisplayName, Class.Name)` — the class's qualified name, the C++ scope from which
  the type links of the class page, its member rows, and its member pages are resolved (for a nested class,
  `NsDisplayName` is already the enclosing class's qualified name).

**CppFunctionWriteContext** (internal record): bundles member-page constants used
by `WriteFunctionContent` and `WriteFieldContent`.

- `NsDisplayName`: `string`
- `ClassName`: `string`
- `CppResolver`: `CppTypeLinkResolver`
- `CurrentFolder`: `string`
- `ExternalTypes`: `ISet<CppExternalTypeInfo>`
- `Scope` (computed): `Qualify(NsDisplayName, ClassName)` — the member's class, the C++ scope from which its type
  links are resolved.
- `ParametersHeadingLevel`: `int`

**CppEmitter instance fields** (private): state carried from construction through dispatch.

- `_options`: `CppGeneratorOptions` — generator configuration; exposed to sub-emitters via the `internal Options`
  property.
- `_namespaceDecls`: `SortedDictionary<string, NamespaceDeclarations>` — sorted map of namespace key → declarations;
  passed directly to the format-specific sub-emitter constructor.
- `_cppResolver`: `CppTypeLinkResolver` — type link resolver; forwarded to the sub-emitter constructor.
- `_includeRootDirectoryEntryCache`: `Dictionary<string, string[]>` — directory-entry cache backing
  `PathHelpers.NormalizeCase`/`NormalizeCaseDirectory`, shared across every `GetIncludePath` call for the lifetime of
  this emitter (public include roots and their on-disk contents do not change mid-generation-run). Not thread-safe;
  `CppEmitter` instances are used single-threaded per generation run.
- `_normalizedPublicIncludeRoots`: `IReadOnlyList<string>` — each configured `PublicIncludeRoots` entry, resolved once
  in the constructor to its actual on-disk casing (via `PathHelpers.NormalizeCaseDirectory`); fixed for the lifetime of
  this emitter.
- `_includePathCache`: `Dictionary<string, string>` — memoizes `GetIncludePath` results keyed by the as-supplied source
  file path, since many declarations commonly share the same source file.

### Key Methods

#### Constructor

**CppEmitter(options, namespaceDecls, cppResolver)** — stores all three arguments as private fields. Preconditions: none
of the parameters are null (null-guard not enforced by the constructor itself; the caller `CppGenerator.Parse` always
supplies non-null values).

#### Dispatch

- **CppEmitter.Emit**: `public void Emit(IMarkdownWriterFactory factory, EmitConfig
  config, IContext context)` — chooses `CppEmitterSingleFile` when
  `config.Format == OutputFormat.SingleFile`; otherwise chooses
  `CppEmitterGradualDisclosure`.
  - *IContext description*: output channel for diagnostic messages; not used by the
    emitter itself but satisfies the interface contract.
  - *Preconditions*: `factory` must not be null.
  - *Exceptions*: `ArgumentNullException` when `factory` is null.

#### Visibility filtering helpers

- **GetVisibleConstructors** — returns visible constructors after applying
  `ApiVisibility` and deprecated filtering.
- **GetVisibleMethods** — returns visible non-constructor methods after applying
  `ApiVisibility` and deprecated filtering.
- **GetVisibleFields** — returns visible fields after applying `ApiVisibility` and
  deprecated filtering.
- **GetVisibleUsingDeclarations** — returns the dependent using-declarations of a class whose access passes
  `ApiVisibility` (they carry no deprecated flag).
- **IsVisibleMember** — evaluates a single `CppAccessibility` against
  `CppGeneratorOptions.Visibility`.

#### Naming helpers

- **GlobalNamespaceKey** (`global-namespace`) and **GlobalNamespaceDisplayName** (`(global namespace)`) — the key
  (page and folder name) and the display name of the C++ global namespace, matching the .NET output. The key holds
  a `-`, which no C++ identifier can, so it never equals the key of a real namespace such as `global`.
- **Qualify(qualifier, name)** — `qualifier::name`, or `name` alone when the qualifier is empty (the global
  namespace), so no page invents a `global::` qualifier.

#### Comment extraction helpers

- **GetSummary** — returns the `@brief` or first-paragraph summary (used for table description cells and bullet
  entries).
- **GetNamespaceDescription** — returns the `Summary` (first prose paragraph) of the namespace's
  Markdown `File` when it has one, otherwise the summary of its doc comment, otherwise the standard
  no-description placeholder.

#### Shared documentation rendering (`CppEmitter.Documentation.cs`)

- **WriteDocumentation(writer, doc, layout)** — the one writer of a declaration's documentation in both formats:
  every gradual-disclosure page (namespace, type, member, combined member, operators, free function, enum, alias,
  concept, variable) and every single-file section and compact member call it once. It writes, in a fixed order:
  the summary (or `NoDescriptionPlaceholder` when `layout.WritePlaceholder`), the details, each `Sections` entry as
  `> **Label:** text` (`> **Label**` when the text is empty) in source order, the deprecation note of a `deprecated`
  attribute (`BuildDeprecationNote`: `> **Deprecated:** message`, the message escaped, or `> **Deprecated**` without
  one, from `layout.Deprecation`; left out when the comment has a `@deprecated` section, which says more), each
  `@code` example in source order
  (`WriteCodeBlock` with `CppCodeExample.Language` and `CppCodeExample.Code`), the template parameters
  (`WriteTemplateParametersSection` with
  `layout.TemplateParams`), and for a `layout.Function` its parameters table (`Parameter`, `Type`, `Description`;
  name escaped, type through `layout.RenderType`, `@param` text or the placeholder; with a `Direction` column
  before the description, `in`, `out`, or `in, out`, only when a `@param` entry has a direction,
  `BuildParameterRow`) and its returns (only when it
  is not a constructor and its simplified return type is not `void`: the `@return` text, else the rendered return
  type, which is rendered either way so a linking renderer tracks it), then the return values (value escaped),
  the exceptions (type through `layout.RenderType`), with the placeholder for an empty description, and the
  see-also references.
  - *Heading layout* (`SectionHeadingLevel` > 0, gradual pages): each of Template Parameters, Parameters,
    Returns (paragraph), Return Values (`Value`, `Description`), Exceptions (`Exception`, `Description`), and See
    Also (a `- item` bullet list) is under a heading at that level.
  - *Inline layout* (`SectionHeadingLevel` 0, single file and compact members): no headings; tables headed by
    `Template Parameter`, `Parameter`, `Return Value`, `Exception`; `**Returns:** text`; `**See also:** a, b`.
  - *See-also formatting* (`FormatSeeAlso`, `ReadCppNameList`, `ReadCppName`): a small reader takes the reference
    as names separated by commas at the top level. A name is an optional `::`, then components joined by `::` or
    Doxygen's `#` (`ReadNameComponent`: an identifier, optionally `~`, with optional template arguments closed by
    `CppSpellingScanner.SkipTemplateArguments`; or an operator function name as the last component,
    `ReadOperatorFunctionId`: a symbol from `OperatorSymbols` read longest first, `new`/`delete` with optional
    `[]`, `co_await`, a literal operator `""_suffix`, or a conversion type, `ReadConversionType`, of keywords from
    `ConversionTypeKeywords`, at most one type name, and `*`/`&` declarators), then an optional parameter list
    closed by `CppSpellingScanner.FindMatchingParenthesis` (nesting allowed) and its `const`, `volatile`, `&`,
    `&&`, and `noexcept` qualifiers (`SkipFunctionQualifiers`). Commas inside template arguments, parameter lists,
    and `operator,` therefore stay in their name. When the whole text reads as such names, each trimmed name is
    written through `MarkdownEscaper.CodeSpan`, joined by `, `; otherwise the text is the doc Markdown it is
    (`a < b`, `see f()`, `operator bool is used`). The reader is linear in the text length.
  - Doc text is Markdown (HTML-significant characters escaped by the parser) and written as it is; code-derived text
    goes through `MarkdownEscaper`. A see-also text is read as names after `ClangAstParser.UnescapeMarkdown`, so an
    escaped `std::vector\<int\>` is still the name `std::vector<int>`, and `operator\[](int)` the name
    `operator[](int)`.
- **CppDocLayout** (internal record): `SectionHeadingLevel` and `RenderType` (positional), and the init
  properties `TemplateParams`, `Function`, `WritePlaceholder` (default `true`; `false` for a namespace), and
  `Deprecation` (the `DeprecationMessage` of the declaration, passed by every class, function, member, field, enum,
  and variable page and section).
- **RenderEscapedType** (in `CppEmitter.cs`) — the single-file type renderer: `SimplifyTypeName` then
  `MarkdownEscaper.Escape`.

#### Signature builders

- **BuildMethodSignature** — the one signature builder of both output formats (every function, member, operator, and
  conversion page and section, combined member pages, and compact members), so a function reads the same
  everywhere. It takes an optional declared name (the single-file free-function sections pass the
  namespace-qualified name). Each part goes where the C++ declarator grammar puts it:

  | Part | Position | Example |
  | --- | --- | --- |
  | Attributes, each in its own brackets | first | `[[nodiscard]] [[deprecated("use g")]] int value()` |
  | `static` or `virtual` | after the attributes (never on a constructor) | `static void (*shared(int x = 4))(int)` |
  | `ExplicitSpecifier` | after `static`/`virtual`, before the declarator | `explicit(sizeof(T) > 4) Box(T value)` |
  | `inline`, then `constexpr` or `consteval` | after the explicit specifier | `static constexpr int twice(int v)` |
  | `TemplateArguments` | after the name | `max_of<int>(const int &a, const int &b)` |
  | Parameters and defaults, then `...` | after the name (`this` first if explicit object) | `get(this Self &&s)` |
  | `Qualifiers` | after the parameter list | `int value() const` |
  | Declarator-group return type | wraps the name and parameters | `int (&row() &&)[3]` |
  | Trailing return | `auto` first, `-> R` last | `auto get(int id) const -> void (*)(int)` |
  | Constructor or conversion | no return type; `explicit` as written | `explicit operator bool() const noexcept` |
  | Trailing requires-clause | after the declarator | `void sink(T value) requires (sizeof(T) > 1)` |
  | `override`, `final`, then `= 0`, `= delete`, or `= default` | last | `Widget(Widget &&) = default` |

  Parameters are written with `BuildParameterDeclarator` and each default as written; `static` wins over `virtual`.
  The method is split into `BuildSignaturePrefix` (the attributes, through `BuildAttributeSpecifiers`, and the
  specifiers), `BuildFunctionDeclarator` (return type and
  declarator), and `BuildSignatureSuffix` (what follows the declarator), each building its parts from a list, so it
  stays small as parts are added. A placeholder return type (`auto`, `decltype(auto)`) is in `ReturnTypeName` as
  declared and precedes the name like any other type.

  A return type with a declarator group is one where `FindDeclaratorGroupEnd` finds a pointer, reference, or
  member-pointer group outside template arguments (`void (*)(int)`, `void (Target::*)(int)`, `int (&)[3]`,
  `void (*(*)(double))(char)`, whose innermost group takes the name); `std::function<void (int)>` keeps the name
  after the type. Any other return type precedes the name with one space, as before (`const char * name()`).
  **Design decision**: a trailing-return declaration is shown in the trailing form because clang spells
  `auto (...) -> R` exactly when the source used a trailing return type, and the trailing type may name the
  parameters (`-> decltype(x + 1)`), so it cannot always move to the front.
- **BuildParameterDeclarator** — renders a parameter as `BuildDeclarator` of the simplified type and the name, so a
  parameter reads the same as a field (`void (*cb)(int)`, `int (&values)[4]`, `void (Widget::*handler)(int)`,
  `const char *name`), and a function pointer inside template arguments stays in the type
  (`box<void (*)(int)> callbacks`); an unnamed parameter is its type alone. clang reports an array parameter
  with the pointer type it is adjusted to, so `int values[4]` reads `int *values`. A parameter pack keeps clang's
  spelling (`Args &&... args`), except that a pack whose element type has a declarator group (clang's
  `Ts (*)(int)...`) takes the ellipsis before the name inside the group, where C++ requires it
  (`Ts (*...callbacks)(int)`). An explicit object parameter starts with `this` (`this Self &&self`). Used by
  `BuildMethodSignature`; headings and the Type column of Parameters tables show the type alone, which is valid as
  written.
- **BuildParameterTypeList** — the simplified parameter types separated by `, `, ending with `...` for a C-style
  variadic function (`const char *, int, ...`), and with `this` before an explicit object parameter
  (`this Self &&`), so it is not read as an argument. Used through `BuildOverloadLabel`, so a variadic overload is
  distinguishable.
- **BuildOverloadLabel** — the label of a function in every heading, overload link text, and compact-member entry of
  both formats (and `WriteCombinedMemberPage` headings): the name, `BuildParameterTypeList` in
  parentheses, then the cv- and ref-qualifiers that lead `CppFunction.Qualifiers` (`const`, `volatile`, `&`,
  `&&`), such as `subset() const &`. Member functions can be overloaded on those qualifiers alone, so without them
  `get()` and `get() const`, or the four `subset()` overloads of Boost variant2, had identical headings and only
  numbered anchors; the exception specification cannot tell overloads apart and is left to the signature.
- **BuildFunctionDeclaration** — the template header of a function template (`BuildTemplateHeader`, with the
  requires-clause; `template <>` for an explicit specialization) on its own line, then `BuildMethodSignature` with the
  optional declared name; just the signature for a function that is not a template (an abbreviated function template,
  whose invented template parameters the parser drops, has none). Shared by the free-function pages and sections and
  the class member pages and sections of both
  formats, so member function templates and constructor templates show their header the same way free function
  templates do.
- **BuildClassDeclaration** — renders the declaration line of a class as declared: the class key (`CppClass.ClassKey`:
  `class`, `struct`, or `union`), the attributes (`class [[deprecated]] Old`, where C++ puts them), the name, `final`,
  and the base clause, each base as written: its written access
  (none when `CppBaseType.Access` is `null`, so `struct Crtp : Base<Crtp>` is not shown as `public Base<Crtp>`),
  `virtual`, and the type, with `...` after a pack expansion (`struct Mixed : private Point, protected virtual
  Widget, Bs...`). A typedef-named record (`IsTypedefNamed`) is shown in the typedef form
  (`typedef struct { ... } point;`, with its attributes after the key: `typedef struct [[deprecated]] { ... } point;`)
  because it has no name of its own to declare.
- **BuildEnumDeclaration** — renders the declaration line of an enumeration: `enum`, the scoped keyword
  (`ScopedKeyword`, `class` or `struct`), the attributes, the name, and `:` with the fixed underlying type as written
  (`enum class Mode : unsigned char`, `enum Flags : unsigned`); a typedef-named enumeration is shown as
  `typedef enum { ... } mode_t;`.
- **BuildClassSignature / BuildEnumSignature** — the signature block of a type page and of a single-file type
  section, shared by both formats so they cannot drift: `// {qualified name}`, `#include "{path}"` when the location
  is known (`GetIncludePathOrNull`), the template header (`BuildTemplateDeclaration`, classes only), and the
  declaration line, in that order. **Design decision**: every class and enumeration shows a declaration line (it
  was shown only for a class with bases or `final`), and the template header goes right before it, never before the
  `#include`, so the last lines form a valid declaration head.
- **BuildEnumValueRow / EnumValueHeaders** — the values-table row of an enumerator, `Name = {initializer}` when
  `CppEnumValue.Initializer` is set (escaped with `MarkdownEscaper.Escape`), and its summary; shared by the enum page
  and the single-file enum sections.
- **BuildInlineNamespaceNote** — for an inline namespace (`NamespaceDeclarations.IsInline`), the paragraph
  `Inline namespace: its declarations are also members of {enclosing}.`, the enclosing namespace being the qualified
  name up to the last `::` in a code span, or `the global namespace`; `null` otherwise. Written under the namespace
  heading by both formats.
- **BuildTemplateParamDisplay** — renders `<T, U, Ts...>` (named parameters, `...` after a pack) for
  headings and qualified names; empty for a specialization, whose name already holds its arguments.
- **BuildTemplateDeclaration** — delegates to `BuildTemplateHeader` with the class's parameters and requires-clause
  (`template <>` for an explicit specialization).
- **BuildConceptDeclaration** — renders a C++20 concept as its template header and
  `concept Name = constraint;` on the next line (`...` when the constraint is
  unknown); shared by both output formats.
- **BuildTemplateHeader** — renders `template <...>` from a parameter list, each parameter shown by its
  `Declaration` as written (or `typename Name` without one), `template <>` for
  an explicit specialization, or an empty string for a declaration that is not a template;
  shared by every templated declaration. A requires-clause (`RequiresClause` of a function, class, alias, or variable
  template) follows on the same line: `template <typename T> requires std::copyable<T>`.
- **WriteTemplateParametersSection** — writes the "Template Parameters" table (`Parameter`, `Description`)
  of a templated declaration: one row per named parameter with its `@tparam` text or the no-description
  placeholder; nothing when no parameter is named. Gradual-disclosure pages pass a heading level (2, or the
  parameters level of a free function); single-file sections pass 0 and get a `Template Parameter` column
  without a heading. Used for class, free-function, alias, variable, and concept templates.
- **BuildTypeAliasDeclaration** — renders `using Name = Underlying` (a `typedef` in the equivalent
  `using` form), after the template header line for an alias template; shared by the alias page and
  both single-file alias sections.
- **BuildVariableDeclaration** — renders a namespace-scope variable as written: the template
  header line (for a variable template), then the attributes, `extern`/`static`, `thread_local`, `inline`,
  `constexpr`, `constinit`, the type, the name, and `= value` when known. For a `constexpr` variable the implied
  top-level
  `const` clang includes in the type is removed (a leading `const`, a pointer's trailing
  `const`, or the trailing `const` inside the declarator group of a function, member-function,
  or array pointer, as in `void (*const)(int)`), and a pointer or reference type binds to the
  name without a space. A reference type is left unchanged, because a reference has no
  top-level `const`: the leading `const` of `const int &` qualifies the referred-to object, and
  a group ending in a reference, as in `void (*const &)(int)`, keeps its `const`. The type and
  name are combined by `BuildDeclarator`.
- **BuildFieldDeclaration** — renders a class field as declared: the attributes, then `static`, `thread_local`,
  `inline`, `constexpr`, `constinit`, and `mutable` as set, the declarator (`BuildDeclarator` of the simplified type
  and the name: `void (*callback)(int);`, `int values[4];`, `int Target::*member;`), ` : width` for a bit-field, and
  `= value` when known. A `constexpr` member drops the top-level `const` it implies, as a variable does
  (`static constexpr int MaxCount = 42;`); any other member keeps clang's spelling (`void (*const noop)(int)`).
  `BuildVariableDeclaration` and `BuildFieldDeclaration` share `BuildDataDeclaration`. Shared by the
  gradual-disclosure field and combined member pages and the single-file member sections (including
  compact members).
- **BuildDeclarator** — inserts a name into the abstract declarator clang prints as a type: into
  the first parenthesized pointer, reference, or member-pointer group (`void (*callback)(int)`,
  `int (&arr)[4]`, `void (*(*fp)(int))(double)`), before any array bounds in that group (`void (*handlers[4])(int)`),
  otherwise before top-level array bounds
  (`int arr[4]`), otherwise after the type. A group or bounds inside template arguments belong to the argument type
  and are skipped, so `std::vector<void (*)(int)>` declares `std::vector<void (*)(int)> callbacks`. The group search
  (`FindDeclaratorGroupEnd`) runs on a copy of the type with the same offsets in which the literals, the content of
  every template-argument list, and the content of every expression are masked (`CppSpellingScanner.MaskNestedText`,
  which follows the shared nesting rules), so a bracket or parenthesis inside a literal is never paired
  (`Box<')'> (*)(int)` declares `Box<')'> (*cb)(int)`), a comparison argument, parenthesized or not or inside array
  bounds, neither hides nor fakes a group (`void (Box<(1 > 2)>::*)(int)` declares `void (Box<(1 > 2)>::*mp)(int)`,
  `Box<1 < 2> (*)(int)` declares `Box<1 < 2> (*cb)(int)`, and `void (TBox<int[N > 1 ? 1 : 2]>::*)(int)` declares
  `void (TBox<int[N > 1 ? 1 : 2]>::*mp)(int)`), a function returning such a type is shown as
  `void (Box<(1 > 2)>::*probe::mp())(int)`, and the parentheses inside a type specifier are not a group of the
  declarator (`_Atomic(void (*)(int))` declares `_Atomic(void (*)(int)) handler`). Top-level array bounds are found by
  `CppSpellingScanner.FindTopLevel`, which tracks template-argument depth apart from parenthesis and bracket depth and
  steps over literals (`Box<')'>[2]` declares `Box<')'> arr[2]`, `Box<(1 > 2)>[2]` declares `Box<(1 > 2)> values[2]`).
- **OrderClasses / OrderVariables** — order classes, or namespace-scope variables, by name (ordinal), with each class or
  variable template specialization right after its primary template (the name up to the first `<`), so `traits<int>`
  precedes `traits2`; both use the private generic `OrderByPrimaryTemplate`. `OrderClasses` also orders nested classes,
  so a specialization of a member class template follows its primary.
- **BuildVariableDeclaration** writes `template <>` before an explicit variable template specialization and its own
  parameters before a partial one (`CppVariable.IsSpecialization`).
- **SimplifyTypeName** — writes the spelled-out standard string type
  (`basic_string<char, char_traits<char>, allocator<char>>`, with or without `std::` on its default arguments) as
  `string`, as a whole name that is unqualified or qualified by `std::` (`::std::`, and `std::__1::` or
  `std::__cxx11::`, whose inline namespace is dropped); a `basic_string` of another namespace
  (`vendor::basic_string<char, ...>`) is a different type, and it and every other type are kept as declared. **Design
  decision**: it replaced every `basic_string` by `string`, which gave the invalid `std::string<Char>` and turned
  `basic_string_view<Char>` into `string_view<Char>`, which then linked to an unrelated `string_view` alias.

#### File and page helpers

- **CppNames** — builds the `SymbolNameRegistry` for the parsed model; every page and link name comes from it and is
  escaped exactly once (reserved device names get a `_` suffix; template brackets become `{`/`}`; other illegal
  characters become `_`). Collisions are resolved up front: `operators` and `api` are reserved, case twins and
  same-named declarations receive `-N` as a last resort. Namespace-level declarations with one name are separated in the
  kind order class, enum, alias, function, concept, variable (`ConceptKey` registers concept pages after functions and
  `VariableKey` variable pages after concepts). Concepts and variables are not types, so they are not added to the
  known-type map used for type links. Inside a class, nested enums are registered in the class folder after nested
  classes (so no nested-class name changes) and added to the known-type map as `Class::Enum`. The known-type map
  qualifies names with `NamespaceDeclarations.QualifiedName` (`Qualify`), so a global type is known as `Foo`. Whitespace
  is removed from registered names, so a specialization `pair<int, T>` is the page `pair{int,T}`; specializations sort
  right after their primary template (ordinal order) and are not added to the known-type map, so links resolve to the
  primary template. Tests are clang-free (synthetic models).
- **IsOperatorName** — true only for real operator overload names (`operator` followed by a symbol,
  space, or end), so identifiers such as `operators` or `operator_count` are ordinary members.
- **WriteCombinedMemberPage** — writes one shared page for overloaded members; its folder and file name
  come from the registry.
- **GetIncludePath** — derives the canonical `#include` path relative to the
  longest matching public include root.
- **GetMemberBaseName** — returns the class name for constructors and the member
  name for methods or fields; it names the member page, while headings and link texts show a constructor by its own
  name, the class name without template arguments (`box()` in `box<U, M, true>`).
- **GetIncludePath** normalizes `sourceFile` via `ApiMark.Core.PathHelpers.NormalizeCase`
  and each public include root via `ApiMark.Core.PathHelpers.NormalizeCaseDirectory`
  (rather than guessing case sensitivity from the operating system) to their actual
  on-disk casing; `NormalizeCaseDirectory` guarantees each normalized root already ends
  with exactly one trailing separator, so it is used directly as the
  `StringComparison.Ordinal` prefix for the longest-matching-root comparison — the
  same case-sensitive comparison `PathHelpers.Comparer` exposes, applied directly
  since `String.StartsWith` takes a `StringComparison` rather than a
  `StringComparer` — so include-path and page-key matching is correct
  regardless of the build host's file-system case sensitivity. Results are
  memoized per as-supplied `sourceFile` since many declarations commonly share
  the same source file within a single generation run.
- **WriteCombinedMemberPage**: `internal static void WriteCombinedMemberPage(
  IMarkdownWriterFactory factory, string nsKey, string nsDisplayName, CppClass cls,
  string lowerKey, IReadOnlyList<object> members, CppTypeLinkResolver cppResolver)` —
  writes the shared page for case-insensitive member-name collisions.
- **WriteExternalTypesSection** — writes the trailing `## External Types` table when
  at least one `CppExternalTypeInfo` entry was collected on the page.

### Error Handling

- `ArgumentNullException` — thrown by `Emit` when `factory` is null.
- `ArgumentNullException` — thrown by `GetIncludePath` when `sourceFile` is null.
- `ArgumentException` — thrown by `WriteCombinedMemberPage` when `members` contains fewer than two elements.
- All writer and factory exceptions are propagated without wrapping.

### External Interfaces

#### IApiEmitter (provided)

`CppEmitter` implements the ApiMarkCore emission contract.

- *Type*: in-process .NET interface.
- *Role*: provider.
- *Contract*: `Emit` writes the full Markdown output using the supplied factory.
- *Constraints*: callers must supply a non-null factory and a fully parsed emitter.

#### IMarkdownWriterFactory (consumed)

- *Type*: in-process .NET interface from ApiMarkCore.
- *Role*: consumer.
- *Contract*: received from the caller in `Emit`, validated (null throws
  `ArgumentNullException`), then forwarded to the format-specific sub-emitter
  (`CppEmitterGradualDisclosure` or `CppEmitterSingleFile`) to create per-page
  `IMarkdownWriter` instances.
- *Constraints*: must not be null.

### Dependencies

- **IMarkdownWriterFactory** — creates per-page writers.
- **CppEmitterGradualDisclosure** — multi-file output implementation.
- **CppEmitterSingleFile** — single-file output implementation.
- **CppTypeLinkResolver** — linkifies table-cell types and tracks external types.
- **CppAstModel** — consumes `CppClass`, `CppFunction`,
  `CppField`, `CppEnum`, and `CppTypeAlias` records.
- **PathHelpers** — `NormalizeCase` and `NormalizeCaseDirectory` resolve `GetIncludePath`'s
  source file and public include roots to their actual on-disk casing.
- **MarkdownEscaper** (ApiMarkCore) — escapes the headings of combined member pages, template
  parameter names, and External Types cells; the unit tests use the real escaper.

### Callers

- **CppGenerator** — constructs and returns `CppEmitter` from `Parse`.
