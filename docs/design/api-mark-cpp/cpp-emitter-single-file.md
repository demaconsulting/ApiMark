## CppEmitterSingleFile

![CppEmitterSingleFile Structure](ApiMarkCppView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

CppEmitterSingleFile writes all C++ API documentation — classes, free functions,
enums, type aliases, and concepts — into a single `api.md` file. All content is organized
using heading levels offset by `EmitConfig.HeadingDepth`: H{depth} for the library
title, H{depth+1} for each namespace, H{depth+2} for each type, free function, enum,
type alias, or concept, and H{depth+3} for individual members and class-scoped type aliases.
The library title text is `EmitConfig.Title` when one is supplied. When
`EmitConfig.OmitTitle` is set, the title is left out and the base level is
`HeadingDepth - 1`, so every other heading moves up one level and the namespace
headings are at `HeadingDepth`. When `EmitConfig.CompactMembers` is set, the `api.md`
writer is wrapped in `CompactHeadingMarkdownWriter` with the maximum heading level
`depth+2`, so namespaces and types stay headings and every H{depth+3} heading (members and
class-scoped type aliases) is written as an `<a id="{id}"></a>**{text}**` entry whose id is
unique among every heading and anchor id of the page; without the option no wrapper is created and the output is
unchanged. Type links are omitted in single-file mode to prevent anchor collisions when all
members share a single file. The path convention appendix is also omitted because it
only applies to the multi-file layout.

Every C++ name, signature, and type the emitter writes into Markdown is escaped with `MarkdownEscaper.Escape`: the
namespace, type, free-function, enum, alias, concept, variable, and member headings (`operator\*(int \*)`,
`Box\<int\>`), the member bullets, the parameter-name, parameter-type, and enum-value cells, and the type shown in a
`**Returns:**` paragraph without a description. A pipe is left for the table writer, so `operator|(Flags, Flags)` is
written as is. Using-declaration cells and the parent class of a `Nested type of` paragraph are code spans
(`MarkdownEscaper.CodeSpan`). Doc-comment text (summaries, details, notes, parameter and return descriptions, sections,
see-also prose) is Markdown and is written as it is, and so are the configured title and description. Escaping does not
change a heading id, so compact anchors and links stay stable.

### Data Model

**CppEmitterSingleFile instance fields** (private): state supplied at construction.

- `_emitter`: `CppEmitter` — parent emitter providing options, visibility helpers,
  comment extractors, and signature builders.
- `_namespaceDecls`: `SortedDictionary<string, CppEmitter.NamespaceDeclarations>` —
  sorted map of namespace key → declarations passed in from `CppEmitter`.
- `InlineLayout` (private static): the `CppDocLayout` of every section and compact member — section level 0 (no
  headings) and `CppEmitter.RenderEscapedType` as the type renderer, since type links are omitted. Every section
  writes its documentation through `CppEmitter.WriteDocumentation` with it (adding the template parameters and, for
  a function, the function), so the single file shows the same documentation, in the same order, as the
  gradual-disclosure pages.

### Key Methods

**CppEmitterSingleFile(emitter, namespaceDecls, cppResolver)** (internal constructor):
stores `emitter` and `namespaceDecls` as private fields. `cppResolver` is accepted to
satisfy the uniform constructor contract but is deliberately discarded (`_ = cppResolver`)
because type links are omitted in single-file mode to prevent anchor collisions.

**CppEmitterSingleFile.Emit** (internal): Entry point; writes all content into a
single `api.md` file.

- *Parameters*: `IMarkdownWriterFactory factory`, `EmitConfig config`,
  `IContext context`.
- *Returns*: `void`
- *Algorithm*: Calls `EmitSingleFile(factory, config)` which computes the base level
  `depth` (`HeadingDepth`, or `HeadingDepth - 1` when `OmitTitle` is set) and opens the page
  with `SingleFilePage.Open(factory, config, depth + 2)`: when `CompactMembers` is set, the
  type level `depth+2` is checked before any writer exists; one writer is created via
  `factory.CreateMarkdown("", "api")`, wrapped as described above, and starts with
  `<!-- markdownlint-disable MD024 -->`, as every language's single file does (members of the
  same name in different types and repeated section names are duplicate headings by design).
  It then writes the H{depth} title heading
  (`config.Title`, or `{LibraryName} API Reference` when it is `null`) unless
  `OmitTitle` is set, the optional library description through
  `MarkdownFragment.Write(writer, depth + 1)` (see *MarkdownFragment*; its shallowest heading at the
  namespace level, its headings through `WriteHeading` so compact anchors stay unique), and
  iterates over namespaces. Within each namespace iteration, writes an H{depth+1}
  namespace heading (`nsDecls.DisplayName`, `(global namespace)` for the global namespace; declarations are
  qualified with `nsDecls.QualifiedName`, which is empty for the global namespace, so they read unqualified), for an
  inline namespace the note of `CppEmitter.BuildInlineNamespaceNote` right under the heading, and the
  namespace's Markdown `File` through `MarkdownFragment.Write(writer, depth + 2)` (its shallowest heading at
  the type level, so its sections are siblings of the declarations) when it has one, otherwise the
  namespace's doc comment (`WriteDocumentation` without the
  placeholder; nothing when it has none), then calls `WriteSingleFileClassSection`,
  `WriteSingleFileFreeFunctionSection`, `WriteSingleFileEnumSection`,
  `WriteSingleFileTypeAliasSection`, `WriteSingleFileConceptSection` (concepts
  sorted by name, after the type aliases), and `WriteSingleFileVariableSection`
  (variables in `CppEmitter.OrderVariables` order, so a variable template specialization follows its primary, after the
  concepts).

**WriteSingleFileClassSection** (private): Emits an H{depth+2} section for a
class, given the qualified name of its enclosing scope (the namespace, or the enclosing class of a nested class).

- Writes the class name heading, optional parent-context note for nested types,
  the signature block of `CppEmitter.BuildClassSignature` (the qualified name with the template parameters of a class
  template, as on the gradual type page, the `#include` directive when the location is known, the template header, and
  the declaration line), the documentation and template parameter table
  (`WriteDocumentation`), a compact member bullet list, H{depth+3} sections for each visible
  member via `WriteSingleFileMemberSection`, H{depth+3} sub-entries for each
  class-scoped type alias (with the Template Parameters table of an alias template) and (through
  `WriteSingleFileClassEnums`, with the signature, documentation, and values table)
  each public nested enum, an H{depth+3} Using Declarations table (through
  `WriteSingleFileClassUsingDeclarations`) of the visible dependent using-declarations as written, and peer
  H{depth+2} sections for nested classes (in `CppEmitter.OrderClasses` order, so a
  specialization of a member class template follows its primary).
- **Design decision**: a nested class is written with the class's qualified name as its enclosing scope, so the
  qualified-name comments of the nested class and of its members, aliases, and enums name it with its enclosing
  classes (`conf::Widget::Inner`, `conf::Outer::In<int>`), the same text as its gradual page. The scope used to stay
  the namespace, which named a nested type as if it were declared in the namespace (`conf::Inner`).

**WriteSingleFileFreeFunctionSection** (private static): Emits an H{depth+2}
section for a free function, including parameter types in the heading,
a fenced-code signature block (template header first for a function template), then `WriteDocumentation` with the
function: the documentation, the template parameter table, the parameters table, the `**Returns:**` line (which the
section used to leave out), the return values, exceptions, and see-also line. Class, alias, variable, and concept
sections also write the template parameter table through `WriteDocumentation`.
The heading is `CppEmitter.BuildOverloadLabel` (`log(const char *, int, ...)`), and the
signature block is `CppEmitter.BuildFunctionDeclaration` with the namespace-qualified name as the declared name
(`void (*probe::get_handler(int id))(int)`, `void probe::log(const char *fmt, int level = 0, ...)`), so a free
function shows the same default arguments, variadic ellipsis, qualifiers, and return declarators as every other
signature. **Design decision**: the section used its own signature builder, which dropped default arguments and
the ellipsis and wrote a function-pointer return type before the name; it was removed so one builder serves every
path.

**WriteSingleFileEnumSection** (private): Emits a section for a C++ enum at a given heading level (H{depth+2} at
namespace scope, H{depth+3} for a nested enum through `WriteSingleFileClassEnums`): the heading, the signature block of
`CppEmitter.BuildEnumSignature` (qualified name in its namespace or class, `#include` directive, and declaration line),
the documentation, and a values table of `CppEmitter.BuildEnumValueRow` rows (each enumerator with its initializer as
written), the same content as the gradual enum page.

**WriteSingleFileTypeAliasSection** (private static): Emits an H{depth+2} section
for a namespace-level C++ type alias.

- *Algorithm*: Writes the alias name as an H{depth+2} heading, a fenced `cpp` code block containing the qualified-name
  comment and the `CppEmitter.BuildTypeAliasDeclaration` declaration (template header first for an alias template), and
  the documentation (`WriteDocumentation`). Mirrors the content produced by `WriteTypeAliasPage` in
  gradual-disclosure mode.

**WriteSingleFileConceptSection** (private static): Emits an H{depth+2} section
for a namespace-level C++20 concept.

- *Algorithm*: Writes the concept name as an H{depth+2} heading, a fenced `cpp` code
  block containing the qualified-name comment and `CppEmitter.BuildConceptDeclaration`
  (template header and constraint), and the documentation (`WriteDocumentation`). Mirrors the content of the
  gradual-disclosure concept page.

**WriteSingleFileVariableSection** (private static): Emits an H{depth+2} section
for a namespace-scope variable or variable template: the name heading, a fenced `cpp`
block with the qualified-name comment and `CppEmitter.BuildVariableDeclaration`, and the documentation
(`WriteDocumentation`). Mirrors the gradual-disclosure variable page.

**WriteSingleFileMemberSection** (private static): Emits an H{depth+3} section
for a single class member (constructor, method, or field), including a fenced-code
signature block and the documentation (`WriteDocumentation`: summary, details, labeled sections, example,
template parameters, parameters, Returns line for non-void non-constructor methods, return values, exceptions,
see also; fields too get their details, sections, and example, which they used to leave out). The signature is
`CppEmitter.BuildFunctionDeclaration` for a function (the template header first for a
member function template or constructor template),
and for a field member, the signature line is `CppEmitter.BuildFieldDeclaration`: the field name inside
its declarator (`void (*callback)(int);`, `int values[4];`) followed by `= {Value}` when
`CppField.Value` is non-null (i.e. the field is a `constexpr`/literal-initialized
constant). This is implemented by the private `WriteSingleFileFieldMemberBody` helper,
covers compact member entries too, and mirrors `WriteFieldContent`'s gradual-disclosure
rendering exactly.

**GetMemberDisplayAndSummary** (private static): Returns the display name and
one-line summary for a class member: a function is shown with `CppEmitter.BuildOverloadLabel` (so a variadic
member ends with `...`, and overloads that differ only in their cv- or ref-qualifiers get distinct headings and
anchors); a constructor is shown by its own name, the class name without template arguments.

### Error Handling

The `api.md` writer (or the `CompactHeadingMarkdownWriter` that wraps it) is completed
(`IMarkdownWriter.Complete`) once the whole document is written, and is then disposed by its `using`
declaration. When writing throws, the writer is disposed without completion, so `api.md` is not
published and an earlier `api.md` is kept; the exception propagates.

When `EmitConfig.CompactMembers` is set and the type level `depth+2` is deeper than H6
(for example `HeadingDepth` 5 or 6, or 6 with `OmitTitle`, as a library caller can configure), `Emit` throws
`ArgumentOutOfRangeException` from `CompactHeadingMarkdownWriter.ValidateMaxHeadingLevel` (through
`SingleFilePage.Open`) before `factory.CreateMarkdown` is called, so no `api.md` writer is created or left
undisposed. Otherwise CppEmitterSingleFile propagates exceptions from the factory and writer
without wrapping. No additional error handling is performed.

### External Interfaces

**IMarkdownWriterFactory (consumed)**: Received from `CppEmitter.Emit` and used, through
`SingleFilePage.Open`, to create the single `api.md` writer via `CreateMarkdown("", "api")`.

- *Type*: In-process .NET interface.
- *Role*: Consumer — exactly one writer is created for the entire output.
- *Contract*: The factory must produce a valid `IMarkdownWriter` for the single
  call; the caller `using`-disposes the writer after writing.

### Dependencies

- **MarkdownFragment** (ApiMarkCore) — writes the library description (landing text) and a namespace's Markdown text
  with their headings demoted below the page heading.
- **CppEmitter** — parent emitter providing options, visibility helpers, comment
  extractors, signature builders, and `GetIncludePath`.
- **CppAstModel** — consumes `CppClass`, `CppFunction`, `CppField`, `CppEnum`,
  and `CppTypeAlias` record types.
- **IMarkdownWriterFactory** (ApiMarkCore) — supplies the single Markdown writer.
- **SingleFilePage** (ApiMarkCore, part of *EmitConfig and OutputFormat*) — opens that writer with
  the duplicate-heading directive and the compact-members wrapper.
- **CompactHeadingMarkdownWriter** (ApiMarkCore) — wraps that writer when
  `EmitConfig.CompactMembers` is set.
- **MarkdownEscaper** (ApiMarkCore) — escapes C++ names, signatures, and types and builds code
  spans; the unit tests use the real escaper.

### Callers

- **CppEmitter.Emit** — instantiates and calls `CppEmitterSingleFile.Emit` when
  `config.Format` is `SingleFile`.
