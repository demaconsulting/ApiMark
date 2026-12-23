## CppEmitterGradualDisclosure

![CppEmitterGradualDisclosure Structure](ApiMarkCppView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

CppEmitterGradualDisclosure writes the multi-file Markdown layout for C++ API
documentation. It produces one library entry page, one namespace summary page,
one type page per class or nested class, one detail page per non-operator member,
and dedicated pages for enums, type aliases, concepts, and grouped operator overloads.

Every C++ name, signature, and type the emitter writes into Markdown is escaped with
`MarkdownEscaper.Escape`: page headings (`Stack\<T\>`, `operator\*(int \*)`), the link texts of
the index, namespace, and type pages, the `**Inherits**` base names (`Base\<T\>`), the namespace
and class names in the operators paragraphs, and the parameter-name and enum-value cells. Type
cells and the Returns paragraph come from `CppTypeLinkResolver.Linkify`, which already escapes
them. A pipe is left for the table writer. Using-declaration cells are code spans
(`MarkdownEscaper.CodeSpan`). Doc-comment text and the configured title and description are
Markdown and are written as they are.

Every `Linkify` call and every doc-comment layout (`CreateLayout(headingLevel, resolver, folder, externalTypes,
scope)`, whose `scope` is required so no page can silently resolve from the global namespace) passes the C++ scope
of the declaration that names the type, so an unqualified name links the type C++ finds from there outward: the
class (`CppTypePageWriteContext.Scope`) for the type page, its member rows, and its operators page; the member's
class (`CppFunctionWriteContext.Scope`) for member pages; the namespace's `QualifiedName` (empty for the global
namespace) for free-function, namespace-operator, and namespace pages; and the parent namespace or class
(`nsDisplayName`) for enum, alias, concept, and variable pages. `Widget *` on the page of `global::f` therefore links
`global::Widget`, not the global `Widget`.

### Data Model

**PathConventionRows** (private static): path-convention table shown on `api.md`.

| Symbol kind | Path pattern |
| --- | --- |
| Namespace | `{Namespace}.md` |
| Type | `{Namespace}/{TypeName}.md` |
| Member | `{Namespace}/{TypeName}/{MemberName}.md` |
| Nested type | `{Namespace}/{OuterType}/{NestedType}.md` |
| Class-scoped type alias | `{Namespace}/{TypeName}/{AliasName}.md` |
| Free function | `{Namespace}/{FunctionName}.md` |
| Enum | `{Namespace}/{EnumName}.md` |
| Type alias | `{Namespace}/{AliasName}.md` |
| Concept | `{Namespace}/{ConceptName}.md` |
| Variable | `{Namespace}/{VariableName}.md` |
| Operators (class) | `{Namespace}/{TypeName}/operators.md` |
| Operators (namespace) | `{Namespace}/operators.md` |

Every `{...}` segment is the name approved by the shared `SymbolNameRegistry` (see `CppNames`; namespace keys, type,
member, enum, alias, function, concept, and variable names), so `Foo<int>` is written as `Foo{int}.md` and a type named
`Aux` as `Aux_.md`. Relative links in tables use the same approved names while link text keeps the raw name. Names are
escaped exactly once, when registered; collisions (case twins, a class and a function with one name, a declaration named
`operators` or a namespace named `api`) are resolved up front by the registry using `-N` suffixes as a last resort. See
`docs/design/api-mark-core/file-naming-rules.md`. The global namespace has the key `global-namespace`
(`CppEmitter.GlobalNamespaceKey`), so its page is `global-namespace.md` and its folder `global-namespace/`, as in the
.NET output; a C++ identifier cannot hold `-`, so a real `namespace global` keeps `global.md` without a collision.

Declarations are qualified (signature comments, nested-type display names) with
`NamespaceDeclarations.QualifiedName`, which is empty for the global namespace, so its declarations read
`// c_api` and `// Widget::size`, never with an invented qualifier; `CppEmitter.Qualify` joins scope and name.
Headings and api.md use `DisplayName`: the namespace page is headed `{name} Namespace`, and the global namespace
page `(global namespace)`; the namespace operators paragraph says "in the global namespace".

**CppEmitterGradualDisclosure instance fields** (private): state supplied at construction.

- `_emitter`: `CppEmitter` — parent emitter providing options, visibility helpers,
  comment extractors, and signature builders.
- `_namespaceDecls`: `SortedDictionary<string, CppEmitter.NamespaceDeclarations>` —
  sorted map of namespace key → declarations passed in from `CppEmitter`.
- `_cppResolver`: `CppTypeLinkResolver` — type link resolver; used to linkify type
  strings in table cells and to track external type references per page.

### Key Methods

**CppEmitterGradualDisclosure(emitter, namespaceDecls, cppResolver)** (internal constructor):
stores all three arguments as private fields. None of the parameters are null-guarded
in the constructor; the caller `CppEmitter.Emit` always supplies non-null values.

- **Emit / EmitGradualDisclosure**: `public void Emit(IMarkdownWriterFactory factory,
  EmitConfig config, IContext context)` — writes `api.md`, then iterates namespaces,
  types, nested types, free functions, enums, aliases, concepts, variables, and operator groups.

  - *Parameters*: `IMarkdownWriterFactory factory`, `EmitConfig config`,
    `IContext context`.
  - *Returns*: void.
  - *Preconditions*: `factory` must not be null.
  - *Algorithm*: calls `WriteApiPage`, then for each namespace calls
    `WriteNamespacePage`, then for each class calls `WriteTypePage` and
    `WriteNestedTypePages` (class-scoped aliases, nested enums through `WriteEnumPage` in the class folder, and
    nested classes), then calls `WriteFreeFunctionPage`,
    `WriteEnumPage`, `WriteTypeAliasPage`, `WriteConceptPage`, `WriteVariablePage`, `WriteClassOperatorsPage`, and
    `WriteNamespaceOperatorsPage` as applicable.

- **WriteApiPage**: `private void WriteApiPage(IMarkdownWriterFactory factory,
  SortedDictionary<string, CppEmitter.NamespaceDeclarations> namespaces, string? title)` —
  writes the library entrypoint `api.md`.
  - *Parameters*: `IMarkdownWriterFactory factory`, sorted `namespaces` dictionary, and
    `title` (`EmitConfig.Title`, passed down by `Emit`; `null` means the default).
  - *Preconditions*: `factory` must not be null.
  - *Algorithm*: creates a writer at `("", "api")`, emits the H1 title heading (`title`, or
    `{LibraryName} API Reference` when it is `null`),
    the optional library description written through `MarkdownFragment.Write(writer, 2)` (see
    *MarkdownFragment*: its shallowest heading becomes `##`, the others keep their offsets, and text
    without headings is one paragraph), a `## Namespaces` heading when the description wrote a heading
    (so the table is not read as part of its last section), the namespace summary table (Namespace, Declarations,
    Description columns; Declarations counts the namespace's classes, enums, free functions,
    type aliases, concepts, and variables; Description is `CppEmitter.GetNamespaceDescription`, the first prose
    paragraph of a namespace's Markdown text or the summary of its doc comment), and the file-naming
    path-convention appendix table. Emits a
    fallback paragraph when `namespaces` is empty.

- **WriteNamespacePage**: `private static void WriteNamespacePage(IMarkdownWriterFactory factory,
  string nsKey, CppEmitter.NamespaceDeclarations nsDecls, CppTypeLinkResolver cppResolver)` —
  writes the namespace summary page.
  - *Parameters*: `IMarkdownWriterFactory factory`, `string nsKey`, `CppEmitter.NamespaceDeclarations nsDecls`,
    `CppTypeLinkResolver cppResolver`.
  - *Preconditions*: `factory`, `nsKey`, and `nsDecls` must not be null.
  - *Algorithm*: creates a writer at `("", nsKey)`, emits an H1 namespace heading, for an inline namespace the note
    of `CppEmitter.BuildInlineNamespaceNote` (its declarations are also members of the enclosing namespace), the
    namespace's Markdown `File` through `MarkdownFragment.Write(writer, 2)` (its shallowest heading becomes `##`)
    when it has one, otherwise its doc comment
    through `CppEmitter.WriteDocumentation` without the no-description placeholder (nothing when it has none), then
    emits Types, Enums, Type
    Aliases, Concepts, Functions, Operators, and Variables sub-tables in that order (the Variables table has Variable,
    Type, and Description columns) — each sub-table is omitted when the corresponding collection is empty. Every
    sub-table has its own `##` heading, so none is read as part of the Markdown text's last section. Rows are
    sorted by name (ordinal), except that the Types table uses `CppEmitter.OrderClasses` and the Variables table
    `CppEmitter.OrderVariables`, so each class or variable template specialization sits right after its primary
    template. Accumulates external type references for the trailing External Types section.

- **WriteTypePage**: `private void WriteTypePage(CppTypePageWriteContext ctx)` — writes a
  type page for a single C++ class or struct.
  - *Parameters*: `CppTypePageWriteContext ctx` — bundles factory, namespace key, namespace
    display name, class, and resolver.
  - *Preconditions*: `ctx` must not be null; `ctx.Class` must not be null.
  - *Algorithm*: creates a writer at `(nsKey, className)`, emits an H1 heading with the display name, the signature
    block (`WriteClassSignatureBlock`: qualified name comment, `#include` directive, template header, and class
    declaration line), the documentation and Template Parameters section (`CppEmitter.WriteDocumentation`), base-types
    paragraph,
    then calls `WriteClassMemberTables`. If the class has no visible members, no nested classes, no type aliases, no
    nested enums, and no visible using-declarations, returns after emitting the heading, signature block,
    documentation, base-types paragraph, and External Types section; otherwise proceeds to `WriteClassMemberTables`.

- **WriteMemberPage**: `private static void WriteMemberPage(IMarkdownWriterFactory factory,
  string nsKey, string nsDisplayName, CppClass cls, object member, string fileName,
  CppTypeLinkResolver cppResolver)` — writes the detail page for a single class member.
  - *Parameters*: `IMarkdownWriterFactory factory`, `string nsKey`, `string nsDisplayName`,
    `CppClass cls`, `object member` (either `CppFunction` or `CppField`), `string fileName`,
    `CppTypeLinkResolver cppResolver`.
  - *Preconditions*: `factory`, `cls`, and `member` must not be null; `member` must be a
    `CppFunction` or `CppField`.
  - *Algorithm*: creates a writer at `("{nsKey}/{cls.Name}", fileName)`, dispatches to
    `WriteFunctionPage` or `WriteFieldPage` based on the concrete type of `member`, then
    calls `WriteExternalTypesSection`.

- **WriteEnumPage**: `private void WriteEnumPage(IMarkdownWriterFactory factory,
  string nsKey, string nsDisplayName, CppEnum cppEnum)` — writes the detail page for a
  single C++ enum.
  - *Parameters*: `IMarkdownWriterFactory factory`, `string nsKey`, `string nsDisplayName`,
    `CppEnum cppEnum`.
  - *Preconditions*: `factory` and `cppEnum` must not be null.
  - *Algorithm*: creates a writer at `(nsKey, cppEnum.Name)`, emits an H1 heading, the signature block of
    `CppEmitter.BuildEnumSignature` (qualified-name comment, `#include` directive when the location is known, and the
    declaration line with the scoped keyword and underlying type), the documentation
    (`CppEmitter.WriteDocumentation`), a Values table if the enum has enumerators (rows from
    `CppEmitter.BuildEnumValueRow`, each enumerator with its initializer as written, such as `On = 0x10`), and the
    External Types section.

- **WriteTypeAliasPage**: `private void WriteTypeAliasPage(IMarkdownWriterFactory factory,
  string nsKey, string nsDisplayName, CppTypeAlias alias, CppTypeLinkResolver cppResolver)` —
  writes a documentation page for a `using` type alias declaration.
  - *Parameters*: `IMarkdownWriterFactory factory`, `string nsKey`, `string nsDisplayName`,
    `CppTypeAlias alias`, `CppTypeLinkResolver cppResolver`.
  - *Preconditions*: `factory` and `alias` must not be null.
  - *Algorithm*: creates a writer at `(nsKey, alias.Name)`, emits an H1 heading, the qualified-name comment, optional
    `#include` directive, and the `using {name} = {underlying}` declaration in a signature block, then the documentation
    and Template Parameters section (`CppEmitter.WriteDocumentation`), and the External Types section. Calls
    `cppResolver.Linkify` on the underlying type to track any external type references.

- **WriteVariablePage**: `private void WriteVariablePage(IMarkdownWriterFactory factory,
  string parentKey, string nsDisplayName, CppVariable variable, CppTypeLinkResolver cppResolver)` —
  writes a documentation page for a namespace-scope variable or variable template.
  - *Preconditions*: `factory` and `variable` must not be null.
  - *Algorithm*: creates a writer at the approved `CppNames.VariableKey` path, emits an H1
    heading and a signature block with the qualified-name comment, the optional `#include`
    line, and `CppEmitter.BuildVariableDeclaration`, then the documentation and Template Parameters section
    (`CppEmitter.WriteDocumentation`), and the External Types section for the variable type.

- **WriteConceptPage**: `private void WriteConceptPage(IMarkdownWriterFactory factory,
  string parentKey, string nsDisplayName, CppConcept concept)` — writes a documentation page
  for a C++20 concept.
  - *Parameters*: `IMarkdownWriterFactory factory`, `string parentKey` (namespace registry key),
    `string nsDisplayName`, `CppConcept concept`.
  - *Preconditions*: `factory` and `concept` must not be null.
  - *Algorithm*: creates a writer at the approved `CppNames.ConceptKey` path, emits an H1
    heading, a signature block with the qualified-name comment, optional `#include` directive,
    and `CppEmitter.BuildConceptDeclaration` (template header and constraint), then the documentation and Template
    Parameters section (`CppEmitter.WriteDocumentation`), and the External Types section.

- **WriteNestedTypePages**: `private void WriteNestedTypePages(IMarkdownWriterFactory factory,
  string parentKey, string parentDisplayName, CppClass cls, CppTypeLinkResolver cppResolver)` —
  recursively writes class-scoped type-alias pages and nested class pages.
  - *Parameters*: `IMarkdownWriterFactory factory`, `string parentKey`, `string parentDisplayName`,
    `CppClass cls`, `CppTypeLinkResolver cppResolver`.
  - *Preconditions*: `factory` and `cls` must not be null.
  - *Algorithm*: computes the class folder key as `{parentKey}/{cls.Name}`, writes one alias page
    per entry in `cls.TypeAliases`, writes one type page per entry in `cls.NestedClasses`, and
    recurses into each nested class.

- **WriteClassMemberTables**: `private void WriteClassMemberTables(IMarkdownWriter writer,
  CppTypePageWriteContext ctx, IReadOnlyList<CppFunction> operatorMethods,
  List<string[]> ctorRows, List<string[]> methodRows, List<string[]> fieldRows,
  SortedSet<CppExternalTypeInfo> externalTypes)` — emits all member sub-tables onto the type page.
  - *Parameters*: writer, ctx, operator methods list, pre-built row lists for constructors,
    methods, and fields, and accumulated external types.
  - *Algorithm*: emits Constructors, Methods, Fields, Operators, Nested Classes, and Type Aliases
    sub-tables in canonical order, each only when the corresponding collection is non-empty. The Nested Classes rows are
    ordered by `CppEmitter.OrderClasses`, so a specialization of a member class template follows its primary.
    Then emits a Using Declarations table (Declaration in a code span, Description) of the visible dependent
    using-declarations in declaration order; they name no resolvable member, so they get no pages.
    Calls `WriteClassOperatorsPage` when operator methods are present. Appends the External Types
    section at the end.

- **ProcessClassConstructorMember**: `private static void ProcessClassConstructorMember(
  CppTypePageWriteContext ctx, CppFunction ctor, IReadOnlyDictionary<string, List<object>>
  caseInsensitiveGroups, HashSet<string> writtenKeys, List<string[]> ctorRows)` — processes a
  single constructor, writing its page and appending the table row.
  - *Parameters*: ctx, the constructor, the case-insensitive groups map, a set of already-written
    page keys, and the row accumulator.
  - *Algorithm*: computes the lowercase key and group; if the page has not been written, writes a
    single member page or a combined collision page; appends the constructor row with parameter
    types in the link text.

- **ProcessClassMethodMember**: `private static void ProcessClassMethodMember(
  CppTypePageWriteContext ctx, CppFunction method, IReadOnlyDictionary<string, List<object>>
  caseInsensitiveGroups, HashSet<string> writtenKeys, List<string[]> methodRows,
  SortedSet<CppExternalTypeInfo> externalTypes)` — processes a single regular method,
  writing its page and appending the table row.
  - *Parameters*: ctx, the method, case-insensitive groups, written-key tracker, row
    accumulator, and external-types set.
  - *Algorithm*: same as `ProcessClassConstructorMember` for page writing; linkifies the return
    type via the resolver and appends a row with member link, return type, and summary.

- **ProcessClassFieldMember**: `private static void ProcessClassFieldMember(
  CppTypePageWriteContext ctx, CppField field, IReadOnlyDictionary<string, List<object>>
  caseInsensitiveGroups, HashSet<string> writtenKeys, List<string[]> fieldRows,
  SortedSet<CppExternalTypeInfo> externalTypes)` — processes a single visible field,
  writing its page and appending the table row.
  - *Parameters*: ctx, the field, case-insensitive groups, written-key tracker, row
    accumulator, and external-types set.
  - *Algorithm*: same as `ProcessClassMethodMember`; linkifies the field type and appends a
    row with member link, type, and summary.

- **WriteClassSignatureBlock**: `private void WriteClassSignatureBlock(IMarkdownWriter writer,
  CppClass cls, string qualifiedClassName)` — emits the fenced C++ signature block for a class.
  - *Parameters*: `IMarkdownWriter writer`, `CppClass cls`, `string qualifiedClassName`.
  - *Algorithm*: writes `CppEmitter.BuildClassSignature` with the include path of `cls.Location`
    (`GetIncludePathOrNull`): the qualified name comment, the `#include` directive when the location is known, the
    template header, and the class declaration line (class key, `final`, and the bases as written). Every class
    gets the block, also one without a location (then without the `#include`).

- **WriteClassBaseTypesParagraph**: `private static void WriteClassBaseTypesParagraph(
  IMarkdownWriter writer, CppClass cls)` — emits the `**Inherits**: …` paragraph when the class
  has base types.
  - *Parameters*: `IMarkdownWriter writer`, `CppClass cls`.
  - *Algorithm*: returns immediately if `cls.BaseTypes` is empty; otherwise collects simplified
    base type names and emits a bold Inherits paragraph.

- **WriteFunctionPage / WriteFunctionContent**: `private static void WriteFunctionPage(...)` and
  `internal static void WriteFunctionContent(IMarkdownWriter writer, CppFunction method,
  CppFunctionWriteContext ctx)` — write the H1 heading and body for a class method page.
  - *Parameters*: writer, method, context bundling namespace, class name, resolver, folder,
    external types, and heading level.
  - *Algorithm*: emits a qualified-name comment + signature block (`CppEmitter.BuildFunctionDeclaration`, so a
    member function template or constructor template shows its template header first, and each parameter name sits
    inside its declarator, as in `void fill(int (&values)[4])`), then `CppEmitter.WriteDocumentation` with the
    method as the layout's function and the parameters heading level as its section level: the documentation, the
    Template Parameters table of a template, the Parameters table, Returns (not for a constructor), Return Values,
    Exceptions, and See Also.

- **WriteFieldPage / WriteFieldContent**: `private static void WriteFieldPage(...)` and
  `internal static void WriteFieldContent(IMarkdownWriter writer, CppField field,
  CppFunctionWriteContext ctx)` — write the H1 heading and body for a class field page.
  - *Parameters*: writer, field, and the member context (namespace display name, class name, resolver, folder,
    external types, heading level).
  - *Algorithm*: emits a qualified-name comment + field declaration and the documentation
    (`CppEmitter.WriteDocumentation`). The declaration is `CppEmitter.BuildFieldDeclaration`: the field name inside
    its declarator (`void (*callback)(int);`, `int values[4];`) followed by `= {Value}` when
    `CppField.Value` is non-null (i.e. the field is a `constexpr`/literal-initialized
    constant).

- **WriteFreeFunctionPage / WriteFreeFunctionContent**: `private void WriteFreeFunctionPage(
  IMarkdownWriterFactory factory, string nsKey, string nsDisplayName, CppFunction fn,
  CppTypeLinkResolver cppResolver)` and the corresponding content helper — write the detail page
  for a namespace-level free function.
  - *Parameters*: factory, namespace key and display name, function, resolver.
  - *Algorithm*: creates a writer at `(nsKey, sanitizedFunctionName)`, emits a qualified-name
    comment + `#include` + signature block (`CppEmitter.BuildFunctionDeclaration`, with each parameter name inside
    its declarator, as in `void on_change(void (*cb)(int))`), then `CppEmitter.WriteDocumentation` with the function
    as the layout's function: the documentation, Template Parameters, Parameters (the parameter type alone in the
    Type column), Returns, Return Values, Exceptions, and See Also. Appends External Types section.

- **WriteClassOperatorsPage**: `private void WriteClassOperatorsPage(IMarkdownWriterFactory
  factory, string nsKey, string nsDisplayName, CppClass cls, IReadOnlyList<CppFunction>
  operators, CppTypeLinkResolver cppResolver)` — writes the combined operator overloads page for
  a class.
  - *Parameters*: factory, namespace key and display name, class, list of operator methods,
    resolver.
  - *Preconditions*: `operators` must not be empty.
  - *Algorithm*: creates a writer at `("{nsKey}/{cls.Name}", "operators")`, emits an H1
    heading, optional qualified name + `#include` signature block, a description paragraph, then
    an H2 section per operator with its full function content. Conversion functions (`operator bool`) are operators
    and are written here, their signature without a return type. Appends External Types section.

- **WriteNamespaceOperatorsPage**: `private void WriteNamespaceOperatorsPage(IMarkdownWriterFactory
  factory, string nsKey, string nsDisplayName, IReadOnlyList<CppFunction> operators,
  CppTypeLinkResolver cppResolver)` — writes the combined operator overloads page for a
  namespace.
  - *Parameters*: factory, namespace key and display name, list of operator free functions,
    resolver.
  - *Preconditions*: `operators` must not be empty.
  - *Algorithm*: creates a writer at `(nsKey, "operators")`, emits an H1 heading, optional
    qualified name + `#include` signature block, a namespace description paragraph, then an H2
    section per operator using `WriteFreeFunctionContent`. Appends External Types section.

Every heading and overload link text that shows a function's parameter types (constructor and method link texts, the
operators pages, free-function overload sections, and the namespace Functions table) uses
`CppEmitter.BuildOverloadLabel`, which ends the parameter types with `...` for a C-style variadic function and follows
them with the cv- and ref-qualifiers, so a variadic overload and overloads that differ only in their qualifiers
(`subset() &`, `subset() const &`) are distinguishable. A constructor link text shows the constructor's own name, the
class name without template arguments. Every signature is `CppEmitter.BuildFunctionDeclaration`, which shows default
arguments as written, the variadic ellipsis, qualifiers, specifiers, and a function-pointer or array-reference return
type with the name inside its declarator; the Returns section and column show `ReturnTypeName`, an abstract declarator
such as `void (*)(int)`, which `CppTypeLinkResolver` leaves unlinked.

### Error Handling

Every page writer is completed (`IMarkdownWriter.Complete`) once its page is fully written, on every
path that finishes the page (including the early returns of a page with nothing more to list), and
is then disposed by its `using` declaration. When writing a page throws, its writer is disposed
without completion, so that page is not published and an earlier page at its path is kept; the
exception propagates.

N/A - factory and writer exceptions are propagated without additional wrapping.

### External Interfaces

#### IMarkdownWriterFactory (consumed)

- *Type*: in-process .NET interface.
- *Role*: consumer.
- *Contract*: provides one writer per generated page.
- *Constraints*: every requested page key must be creatable.

### Dependencies

- **MarkdownFragment** (ApiMarkCore) — writes the library description (landing text) and a namespace's Markdown text with
  their headings demoted below the page heading.
- **CppEmitter** — provides shared helper methods and generator options.
- **CppTypeLinkResolver** — linkifies table-cell types and tracks external types.
- **CppAstModel** — supplies classes, functions, fields, enums, and aliases.
- **IMarkdownWriterFactory** — creates the individual output pages.
- **MarkdownEscaper** (ApiMarkCore) — escapes C++ names, signatures, and types and builds code
  spans; the unit tests use the real escaper.

### Callers

- **CppEmitter.Emit** — instantiates this unit when
  `EmitConfig.Format == OutputFormat.GradualDisclosure`.
