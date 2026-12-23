## CppGenerator

### Verification Approach

`CppGenerator` is integration-tested in `test/ApiMark.Cpp.Tests/` using real C++ fixture
headers from `test/ApiMark.Cpp.Fixtures/include/` and the real `ClangAstParser`. Tests cover
configuration guards, ownership filtering, visibility filtering, deprecated filtering,
Doxygen rendering, output structure, operator grouping, inheritance, aliases, external-type
tracking, and single-file output.

### Test Environment

Tests require the fixture headers and a system clang installation accessible on PATH.
`CppGeneratorFixture` also generates the separate `include-cpp20` fixture root (concepts) with
`c++20` in both output formats, and once more with deprecated declarations included. It also
generates the separate `include-macros` fixture root (`MacroPublicFactory`), whose header declares unit
tests with the macros of the self-contained `macro-framework` header, passed as a system include path.
`InMemoryMarkdownWriterFactory` captures output without writing files. The link-loop and
trailing-`**` tests build their headers in a FileScope `ScratchDirectory`; the loop is a junction
on Windows and a symbolic link elsewhere, and the test is skipped where it cannot be created
(failed instead when `FILESCOPE_REQUIRE_LINKS=1`, as in CI).

### Acceptance Criteria

- All `CppGenerator` tests pass with zero failures.
- Ownership filtering includes only declarations under configured public roots and selected
  by `ApiHeaderPatterns` when patterns are present.
- Deprecated filtering occurs during parse-time namespace collection; visibility filtering is
  applied during emit-time member selection.
- Union members follow the same visibility rules as struct members: those declared before any
  access specifier are documented under `Public` visibility.
- Every visible non-operator member and regular free function receives a deterministic detail
  page unless a case-insensitive collision requires a numbered page name.
- Class operators and namespace operators are grouped onto shared operator pages.
- Intra-library type references emit Markdown links in table cells; unknown non-std types are
  tracked for External Types sections.
- Type pages show fully qualified names, deleted notation, finality, and direct inheritance.
- Public type aliases, enums, nested classes, and single-file output are documented correctly.
- C++20 concepts get their own page with the template header, constraint, and summary, are listed on
  the namespace page, and appear as sections in single-file output.
- Deprecated concepts are left out unless `IncludeDeprecated` is set, like other deprecated declarations.
- Gitignore-style `ApiHeaderPatterns` (include, exclude, re-include, last-match-wins) are
  applied correctly to restrict the documented header set; a pattern ending in `**` selects
  only header files.
- An include folder holding a link loop is searched once: the run completes, each header is
  documented once, and a warning names the link.
- An include folder and a link to it, both given, give each header to clang once, so a header
  without an include guard is documented without a redefinition error.
- An `ApiHeaderPatterns` entry without wildcards that names a missing file or a folder stops
  generation with `FileNotFoundException` naming it, before clang runs.
- Absolute `ApiHeaderPatterns` glob patterns are forwarded directly to `GlobFileCollector`
  without WorkingDirectory resolution, allowing headers outside the project tree to be
  documented.
- The constructor rejects a null `CppGeneratorOptions` argument.
- `AdditionalCompilerArguments` reach clang, so a header that needs `--target=arm-none-eabi` is
  documented with it and fails with clang's errors without it.
- Generation throws `DirectoryNotFoundException` when a configured public include root does
  not exist on disk.
- When `CppGeneratorOptions.WorkingDirectory` is null or empty, relative `ApiHeaderPatterns`
  entries are resolved from the process's current working directory instead.
- Doxygen `@code`/`@endcode` blocks are rendered as fenced `cpp` code blocks on both
  gradual-disclosure member pages and single-file output, and so are Markdown fenced and indented code blocks in the
  description and the `@details`/`@remarks` text.
- A declaration preceded only by plain comments (a separator banner, a to-do note) shows the missing-comment
  placeholder in both output formats.
- C++ text in the form of a Markdown link (`operator[](3)`) is shown as written, a link to a Doxygen `.html` page as its
  text, and the Doxygen `%` prefix is removed, in both output formats.
- A list in `@details` text reaches the generated paragraph as a Markdown list (blank line before the
  first item, one item per line) in both output formats.
- `api.md` lists all namespaces with a declaration count column for AI navigation scope.
- Classes and methods declared with test-framework macros get pages under the header that uses the
  macro, and a class after a macro use is still documented.
- Reserved-name helpers and the deleted or defaulted special members a macro generates get no pages and
  are not listed, while a deleted member written directly in a header keeps its `= delete` page, and
  hand-written constructors whose name alone is spelled through a macro keep their page.
- A macro-produced method page renders the comment written above the macro use.
- Namespace-scope variables and variable templates get their own page whose declaration reads as written
  (`inline constexpr int MaxWidgets = 16;`, `extern int WidgetCounter;`, a template header before a
  variable template), are listed with their type in a Variables table on the namespace page, appear as
  single-file sections, and follow the deprecated filter.
- A `typedef` gets an alias page in `using` form, and an alias template shows its template header before the
  `using` line on its page and in single-file output.
- Declarations inside `extern "C"` blocks are documented in the enclosing namespace, including the global
  namespace.
- Public nested enums get a page in the class folder and an Enums table on the type page, class-scope typedefs
  are listed with the type aliases, and anonymous-union members are documented as fields (a private anonymous
  member only at the `All` tier).
- Explicit and partial class template specializations get pages named with their template arguments
  (`traits{int}`, `traits{T_}`), show `template <>` or their own parameters, are listed right after the primary
  template, and explicit instantiations get no page; members named by using-declarations get pages on the
  derived type.
- Template headers show every parameter as declared and a Template Parameters table lists the `@tparam` text,
  for class, function, alias, variable, and concept templates, in both output formats.
- No page mentions the fixed-name guards a framework's initialize macros declare, while the user's methods get
  pages.
- Class fields typed as function pointers, member pointers, arrays, and pointers to arrays show the field name inside
  the declarator on their pages and in single-file output.
- Function and method parameters typed as function pointers, member-function pointers, references to arrays, and
  pointers to arrays show the parameter name inside the declarator on their pages and in single-file output.
- Functions, methods, and function-pointer types declared with a calling convention are shown with their return type
  and without the convention.
- Default arguments are shown as written (macros kept, a too-long default as `/* ... */`) and the C-style variadic
  ellipsis and parameter packs as declared, in both formats; functions returning function pointers, member-function
  pointers, or array references show the name inside the return declarator, a trailing-return function in the
  trailing form, and member signatures their qualifiers and specifiers as declared; a conversion function is
  documented on the operators page without a return type.
- Constructors, constructor templates, inherited constructors, conversion functions, and conversion templates show
  `explicit` or `explicit(expression)` as written, in both formats; conversions of templates are shown with their
  conversion type as declared (`operator T *() const`), and no output holds clang's canonical `type-parameter-D-I`.
- A function declared and then defined (also by a module-cleanup macro) is listed once and gets one page.
- Member function templates and constructor templates are listed on the type page and get pages (and single-file
  sections) with their template header and Template Parameters table; a base member template named by a
  using-declaration is documented on the derived type.
- Unnamed records and enums named by `typedef` get class and enum pages (with field pages) under the typedef name, also
  in a class; specializations of a member class template get nested class pages after their primary; explicit and
  partial variable template specializations get pages with their template header and value after their primary, in
  both formats, and instantiations get none.
- With the doc-tag fixture, the formula, detailed description with its list, HTML code and link tags, references,
  labeled blocks, parameter, return value, and exception texts are rendered identically on the gradual-disclosure page
  and in the single file, with the returns and see-also entries in each format's layout, and a see-also list naming a
  template and operators as code spans; a free function's `@return`
  text is in the single file; the `namespace fixtures::doc_tags` comment is its api.md description and is on its
  namespace page and in the single file while `fixtures` keeps no description; `using DocTagBase<DocTagDerived>::impl;`
  and `::count` take the template members' comments; and both fields of a documented anonymous union show its comment in
  both formats.
- With the type-spelling fixture, no page in either format holds the fixture's path or a `lambda at` location, the
  lambda variables are declared `auto`, the member pointers read `Statics::*` (also when written with a global
  qualifier), `Inner::*`, `Thing::*`, and
  `Box<T>::*` relative to their scope with clang 18 and 22, the gradual tables link each member pointer's class with
  no External Types section, and the global namespace (`global-namespace.md`, headed
  `(global namespace)`, with unqualified signatures such as `int spelling_c_api(int x)` and `device_init`) is
  separate from the namespace named `global`, where an unqualified `Widget` links `global::Widget` and not the global
  `Widget`.

### Test Scenarios

**Inheritance signature includes base class**: Verifies that a derived class page includes its
base class in the rendered class declaration line. Tested by
`CppGenerator_Generate_InheritanceClass_EmitsBaseClassInSignature`.

**Type declaration lines in both formats**: Verifies that every class of `DeclarationFixtures.h` shows the same
signature block on its gradual page and in the single file: `struct Point`, `union Value`,
`template <typename T, std::size_t N = 4>` then `class Array` after the `#include`, `class Derived final : public
Widget`, `struct Crtp : Base<Crtp>`, `struct Mixed : private Point, protected virtual Widget`, and
`struct Pack : Bs...`. Tested by `CppGenerator_Generate_TypeDeclarations_ShownInBothFormats`.

**Typedef-named declaration lines**: Verifies that `point_t`, `number_t`, and `power_mode_t` end their signature
blocks with the typedef form in both formats. Tested by `CppGenerator_Generate_TypedefNamedTags_ShowTypedefDeclaration`.

**Enum declaration lines and values in both formats**: Verifies that `Mode`, `Flags`, `Color`, `Level`, `Phase`, and
the nested `Widget::Kind` show `enum class Mode : unsigned char`, `enum Flags : unsigned`, `enum Color`,
`enum struct Level : short`, `enum class Phase`, and `enum class Kind : char`, and the values `On = 0x10`,
`F1 = 1u << 0`, `Red = 1`,
`Low = -1`, and `First = 'a'` as written, on the gradual pages and in the single file. Tested by
`CppGenerator_Generate_EnumDeclarationsAndValues_ShownInBothFormats`.

**Nested type names in the single file**: Verifies that the single file names `Widget::Inner`, `Outer::In<int>`, and
`Array::Node<K>` (and the member `Widget::Inner::z`) with their enclosing classes, as their gradual pages do. Tested by
`CppGenerator_Generate_NestedTypeNames_QualifiedInSingleFile`.

**Inline namespace marked in both formats**: Verifies that the page and the single-file section of the inline
namespace `fixtures::declarations::v1` start with the inline-namespace note, and that its enclosing namespace has none.
Tested by `CppGenerator_Generate_InlineNamespace_MarkedInline`.

**Requires-clauses in both formats**: Verifies that `copy`, `same_size`, `Box`, `BoxOf`, and `is_boxable` show their
requires-clause on the template header line and `sink` and `Box::put` their trailing requires-clause, on the gradual
pages and in the single file. Tested by `CppGenerator_Generate_RequiresClauses_ShownAsWritten`.

**Abbreviated function templates in both formats**: Verifies that `abbreviated(Sized auto x)` and `Box::take` show no
template header and no Template Parameters section, that no signature holds an invented `<auto` parameter, and that
`mixed` shows only `template <typename T>` and one Template Parameters row. Tested by
`CppGenerator_Generate_AbbreviatedFunctionTemplate_NoInventedTemplateHeader`.

**Function template explicit specializations in both formats**: Verifies that `max_of` shows the primary template and
`template <>` then `constexpr const int & max_of<int>(const int &a, const int &b) noexcept` on its page and in the
single file. Tested by `CppGenerator_Generate_FunctionTemplateSpecialization_ShowsTemplateArguments`.

**Defaulted functions in both formats**: Verifies `Defaults() = default`, `Defaults(Defaults &&) noexcept = default`,
the deleted assignment, and `bool operator==(const Ordered &) const = default`. Tested by
`CppGenerator_Generate_DefaultedFunctions_ShowEqualsDefault`.

**Declared return types in both formats**: Verifies `auto deduced() const`, `decltype(auto) forward(int &x) const`,
`const auto & first(const int &x) const`, the free `inline auto deduced()` and `inline decltype(auto)
forward_ref(int &x)`, and `auto operator<=>(const Ordered &) const = default`. Tested by
`CppGenerator_Generate_DeducedReturnTypes_ShownAsDeclared`.

**Function specifiers in both formats**: Verifies `static constexpr int twice(int v)`, `inline int count() const`, and
`consteval int answer()`, and that no defaulted constructor is shown `constexpr`. Tested by
`CppGenerator_Generate_FunctionSpecifiers_ShownAsDeclared`.

**Explicit object parameters in both formats**: Verifies, from a C++23 header of its own, `template <typename Self>`
then `auto && get(this Self &&self)` and `int val(this Widget w)` on the member pages and in the single file, and the
single-file heading `val(this Widget)`; skipped when the installed clang rejects the header. Tested by
`CppGenerator_Generate_ExplicitObjectParameters_ShownInBothFormats`.

**Declaration specifiers in both formats**: Verifies `static inline int label;`, `static constexpr int max_value =
100;`, `static constexpr int computed;`, `mutable int cache;`, `unsigned int flags : 2 + 1;`, `static thread_local int
per_thread;`, `static constexpr auto value = V;`, `thread_local inline int g_per_thread;`, `static inline int
internal_answer()`, `constinit int counter = 0;`, and `static inline constinit int count = 7;` on the gradual pages
and in the single file. Tested by `CppGenerator_Generate_DeclarationSpecifiers_ShownAsDeclared`.

**Attributes in both formats**: Verifies `[[nodiscard]]`, `[[nodiscard("...")]]`, `[[noreturn]]`, and
`[[maybe_unused]]` on functions, a data member, and a variable, the GNU `warn_unused_result` as `[[nodiscard]]`, and,
with deprecated declarations included, `[[deprecated("use value")]]` on `legacy` with the note `> **Deprecated:** use
value`, the note `> **Deprecated**` on `oldest`, and `struct [[deprecated("use Specifiers")]] Retired` with its note.
Tested by `CppGenerator_Generate_Attributes_ShownWithDeprecationNote`.

**Literal values in both formats**: Verifies `static constexpr double pi = 3.14159;`, `static constexpr unsigned int
mask = 0x10;`, and `inline constexpr double e = 2.71828;`. Tested by
`CppGenerator_Generate_LiteralValues_ShownAsWritten`.

**Escaped doc text in both formats**: Verifies that `copy_values` shows `a angle \<T\> and a \< b && c \> d`, the code
span `` `std::vector<int> &v` ``, the emphasis `*many*`, `\# Not a heading`, and `\<h2\>Raw\</h2\>`, with no heading
added, on its page and in the single file. Tested by `CppGenerator_Generate_DocText_EscapedInBothFormats`.

**Several code blocks in both formats**: Verifies both examples of `copy_values` in order (`cpp`, then `py`). Tested by
`CppGenerator_Generate_SeveralCodeBlocks_AllShown`.

**Plain comments in both formats**: Verifies that `fixtures::doc_tags::plain_commented`, preceded by a `/////` banner
around a plain `// Section` line and a plain `// TODO` line, shows `*No description provided.*` and none of the comment
text on its page and in its single-file section. Regression test (#187). Tested by
`CppGenerator_Generate_PlainComments_WritePlaceholder`.

**Markdown code blocks in both formats**: Verifies that `markdown_examples` shows its fenced ```` ```cpp ```` block and
its indented block as two `cpp` code blocks in source order, and the prose `Call it like this:` and `Or include the
header first:` without fences, on its page and in its single-file section. Regression test (#187). Tested by
`CppGenerator_Generate_MarkdownCodeBlocks_RenderedAsCodeBlocks`.

**C++ prose and percent prefix in both formats**: Verifies that `prose_literal` shows `Equivalent to operator\[](3).`,
`Read the guide first. The Matrix class is 50% faster.` (the link to `group__Foo.html` as its text, the `%` prefix
removed), and the see-also name `` `operator[](int)` ``, on its page and in its single-file section. Regression test
(#187). Tested by `CppGenerator_Generate_CppProseAndPercentPrefix_RenderedLiterally`.

**Parameter directions in both formats**: Verifies the `Direction` column with `in`, `out`, and `in, out`. Tested by
`CppGenerator_Generate_ParameterDirections_Shown`.

**Link commands in both formats**: Verifies `Draws with the specifiers (`Specifiers`).`. Tested by
`CppGenerator_Generate_LinkCommand_Shown`.

**Using-declarations of template base members are not reported**: Verifies that `--enforce-docs All` over the doc-tag
fixture reports no member of `DocTagDerived`. Tested by `Check_UsingDeclarationOfTemplateBase_NotReported`.

**Union members appear under Public visibility**: Verifies that a union's field and method
declared before any access specifier receive member pages and are listed on the union's type
page under `Public` visibility. Tested by
`CppGenerator_Generate_PublicVisibility_IncludesUnionMembers`.

**Additional compiler arguments reach clang**: Verifies that a generator over the ARM fixture root
with `AdditionalCompilerArguments = ["--target=arm-none-eabi"]` writes the `fixtures/barrier`
page. Skipped when clang has no ARM target. Tested by
`CppGenerator_Generate_AdditionalCompilerArguments_DocumentsTargetSpecificHeader`.

**Target-specific header fails for another target**: Verifies that a generator over the ARM
fixture root with `AdditionalCompilerArguments = ["--target=x86_64-unknown-linux-gnu"]` throws
`InvalidOperationException` from `Parse`, reporting clang errors in public headers. The target is
passed explicitly so the result does not depend on clang's default target. Skipped when clang has
no x86-64 target. Tested by
`CppGenerator_Generate_TargetSpecificHeaderWithX86TargetArgument_ThrowsClangErrors`.

**Concepts are documented in both formats**: Verifies that the concepts of the C++20 fixture get pages
whose signature holds `template <class T, int MaxBytes>` and `concept SmallerThan = sizeof(T) <= MaxBytes;`
with the summary, are listed in a Concepts table on the namespace page, and appear as single-file
sections that keep macro invocations. Tested by `CppGenerator_Generate_Concept_CreatesConceptPage`,
`CppGenerator_Generate_ConceptPage_ContainsDeclarationAndSummary`,
`CppGenerator_Generate_NamespacePage_ListsConcepts`, and `CppGenerator_SingleFile_Concept_AppearsInOutput`.

**Deprecated concepts follow the deprecated filter**: Verifies that the `[[deprecated]]` concept
`RetiredSmall` of the C++20 fixture root has no page and no Concepts-table row when `IncludeDeprecated`
is false, and gets a page when it is true. Tested by
`CppGenerator_Generate_IncludeDeprecatedFalse_ExcludesDeprecatedConcept` and
`CppGenerator_Generate_IncludeDeprecatedTrue_IncludesDeprecatedConcept`.

**Private union member is filtered by visibility**: Verifies that a union field declared after
`private:` is excluded under `Public` visibility and documented under `All`. Tested by
`CppGenerator_Generate_PublicVisibility_ExcludesPrivateUnionMember`.

**Case-collision members get separate pages**: Verifies that members whose names differ only by
case are emitted on separate detail pages, `Name` and `name-2`. Tested by
`CppGenerator_Generate_CaseCollisionClass_FirstCaseTwinKeepsPlainName` and
`CppGenerator_Generate_CaseCollisionClass_SecondCaseTwinGetsNumberedPage`.

**Namespace operators share one page**: Verifies that namespace-level operator overloads are
combined onto one operators page. Tested by
`CppGenerator_Generate_NamespaceFreeOperator_CreatesNamespaceOperatorsPage`.

**Class-scoped type aliases are documented**: Verifies that class-level aliases receive pages and
are listed from the owning class page. Tested by
`CppGenerator_Generate_ClassScopedTypeAlias_CreatesAliasPage` and
`CppGenerator_Generate_ClassScopedTypeAlias_ListedOnClassPage`.

**CWD-relative header patterns are supported**: Verifies that relative `ApiHeaderPatterns` are
resolved from the current working directory. Tested by
`CppGenerator_Generate_ApiHeaderPatterns_CwdRelativePattern_OnlyMatchingFilesDocumented` and
`CppGenerator_Generate_ApiHeaderPatterns_CwdRelativeExclusionPattern_ExcludesMatchingFiles`.

**Null context rejected by Parse**: Verifies that passing a null `IContext` to
`CppGenerator.Parse` throws `ArgumentNullException` before any file I/O is attempted.
Tested by `CppGenerator_Parse_NullContext_ThrowsArgumentNullException`.

**Null options rejected by constructor**: Verifies that constructing a `CppGenerator`
with a null `CppGeneratorOptions` argument throws `ArgumentNullException` immediately,
satisfying the include-root/parse-options acceptance requirement's guard against a
missing configuration object. Tested by
`CppGenerator_Constructor_NullOptions_ThrowsArgumentNullException`.

**Nonexistent include root rejected during generation**: Verifies that a configured
`PublicIncludeRoots` entry that does not exist on disk causes generation to throw
`DirectoryNotFoundException`, satisfying the include-root/parse-options acceptance
requirement's guard against a misconfigured include root. Tested by
`CppGenerator_Generate_NonexistentIncludeRoot_ThrowsDirectoryNotFoundException`.

**Differently-cased include root still resolves on a case-sensitive file system**:
Verifies that a `PublicIncludeRoots` entry naming an existing directory with different
casing than its real on-disk spelling is normalized to its actual on-disk casing before
`Directory.Exists` validation and before being passed to clang as a `-I` argument,
rather than being rejected (or made unresolvable to clang) before normalization gets a
chance to run — satisfying the include-root/parse-options acceptance requirement's
case-normalization guarantee. Uses a real, on-disk copy of the fixture headers under a
deliberately different-cased directory name so the test does not require a
case-sensitive host to run; however, it only proves the fix is actually exercised
(rather than trivially passing regardless of the fix) on a case-sensitive file system
such as the CI matrix's `ubuntu-latest` runner — on a case-insensitive host the OS
itself resolves the differently-cased path, so this test alone cannot distinguish fixed
from unfixed behavior there. Tested by
`CppGenerator_Generate_IncludeRootHasDifferentCasingThanOnDisk_StillGeneratesDocumentation`.

**CWD-relative header patterns fall back to the current working directory**: Verifies
that a relative `ApiHeaderPatterns` entry is resolved from
`CppGeneratorOptions.WorkingDirectory` when set, and falls back to
`Directory.GetCurrentDirectory()` when `WorkingDirectory` is null, so relative patterns
remain usable without requiring callers to set `WorkingDirectory` explicitly. Tested by
`CppGenerator_Generate_ApiHeaderPatterns_CwdRelativePattern_OnlyMatchingFilesDocumented`,
`CppGenerator_Generate_ApiHeaderPatterns_CwdRelativeExclusionPattern_ExcludesMatchingFiles`,
and
`CppGenerator_Generate_ApiHeaderPatterns_NullWorkingDirectory_FallsBackToCurrentDirectory`.

**Ownership filtering limited to configured public roots**: Verifies that only declarations
whose source file falls under a configured `PublicIncludeRoot` appear in the generated
output. Tested by `CppGenerator_Generate_ValidHeaders_CreatesTypePageForSampleClass` and
`CppGenerator_Generate_ApiHeaderPatterns_TransitiveInclude_ExcludesNonSelectedSymbols`.

**Deleted notation on type pages**: Verifies that a method declared `= delete` is annotated
as deleted on its generated page. Tested by
`CppGenerator_Generate_DeletedCopyConstructor_EmitsDeleteSuffix` and
`CppGenerator_Generate_DeletedCopyAssignmentOperator_EmitsDeleteSuffix`.

**Class operator overloads produce a shared operators page**: Verifies that all operator
overloads for a class are grouped onto a single `operators.md` page rather than individual
colliding pages. Tested by `CppGenerator_Generate_ClassWithOperators_CreatesOperatorsPage`.

**Operators page contains each operator entry**: Verifies that every declared operator
overload appears as a heading on the shared operators page so readers can locate a specific
overload. Tested by `CppGenerator_Generate_ClassWithOperators_OperatorsPageContainsOperatorEntry`.

**Type page links to operators page**: Verifies that the owning class's type page contains a
table cell linking to the shared `operators.md` page so readers can navigate to it. Tested by
`CppGenerator_Generate_ClassWithOperators_TypePageLinksToOperatorsPage`.

**Final class emits final keyword in signature**: Verifies that the type page for a `final`
class includes the `final` keyword in its signature block. Tested by
`CppGenerator_Generate_FinalClass_EmitsFinalKeywordInSignature`.

**api.md lists namespaces with declaration count**: Verifies that `api.md` contains a namespace
table where each row includes the namespace name and a declarations count column. Tested by
`CppGenerator_Generate_ApiMd_ListsNamespacesWithTypeCount`.

**No ApiHeaderPatterns documents all headers**: Verifies that when `ApiHeaderPatterns` is
empty, all recognized header files under the include roots are documented. Tested by
`CppGenerator_Generate_NoApiHeaderPatterns_DocumentsAllHeaders`.

**Include pattern restricts to matching files**: Verifies that a positive `ApiHeaderPatterns`
entry restricts documentation to headers matching that pattern. Tested by
`CppGenerator_Generate_ApiHeaderPatterns_IncludePattern_OnlyMatchingFilesDocumented`.

**Exclude pattern removes matching files**: Verifies that a `!`-prefixed exclusion pattern
removes the named header from the documented set while leaving other headers present. Tested by
`CppGenerator_Generate_ApiHeaderPatterns_ExcludePattern_ExcludesMatchingFiles`.

**Re-include after exclude uses last-match-wins semantics**: Verifies that a header first
excluded and then re-included by a later positive pattern is documented, confirming gitignore-style
last-match-wins semantics. Tested by
`CppGenerator_Generate_ApiHeaderPatterns_ReInclude_GitignoreSemantics_IncludesReIncludedHeader`.

**Exclude without re-include permanently excludes header**: Verifies that an exclusion pattern
without a subsequent re-include permanently removes the header from the documented set. Tested by
`CppGenerator_Generate_ApiHeaderPatterns_ExcludeWithoutReInclude_ExcludesHeader`.

**Trailing `**` pattern ignores non-header files**: Verifies that `ApiHeaderPatterns = ["include/**"]`
with a text file that is not C++ beside the header documents the header without giving the text file
to clang (which would fail on it). Tested by
`CppGenerator_Generate_TrailingDoubleStarPattern_IgnoresNonHeaderFiles`.

**Include folder with a link loop**: Verifies that with `include/loop` linking back to `include` and no
`ApiHeaderPatterns`, generation completes, the class page is written once, and a warning names the
link. Tested by `CppGenerator_Generate_IncludeFolderWithLinkLoop_DocumentsEachHeaderOnce`.

**Missing header named without wildcards stops the parse**: Verifies that with `include/w.h`
present and the `ApiHeaderPatterns` `include/w.h` and `include/typo.h`, `Parse` throws
`FileNotFoundException` whose message names `include/typo.h`, before clang runs. Tested by
`CppGenerator_Generate_ApiHeaderPatterns_MissingNamedHeader_ThrowsFileNotFoundException`.

**Header folder named without wildcards stops the parse**: Verifies that with
`include/detail/w.h` present and the `ApiHeaderPatterns` entry `include/detail`, `Parse` throws
`FileNotFoundException` whose message names `'include/detail'` and `use 'include/detail/**'`,
before clang runs. Tested by
`CppGenerator_Generate_ApiHeaderPatterns_NamedFolder_ThrowsFileNotFoundException`.

**Include folder and a link to it**: Verifies that with `include_alias` a folder link to
`include`, both given as include folders and a header without an include guard below them,
generation completes without a redefinition error and the class page is written once. Tested by
`CppGenerator_Generate_IncludeFolderAndLinkToIt_DocumentsEachHeaderOnce`.

**Single-file output writes one api.md**: Verifies that selecting `OutputFormat.SingleFile`
produces exactly one writer keyed `api` containing all namespace and type documentation in a
flat heading hierarchy. Tested by `CppGenerator_Generate_SingleFileOutput_WritesSingleApiMarkdown`.

**Code example block on member page**: Verifies that a Doxygen `@code`/`@endcode` block on a
method produces a fenced `cpp` code block on the gradual-disclosure member page. Tested by
`CppGenerator_Generate_MethodWithCodeExample_EmitsCodeBlockOnMemberPage`.

**Code example block in single-file output**: Verifies that a Doxygen `@code`/`@endcode` block
on a method produces a fenced `cpp` code block in single-file output. Tested by
`CppGenerator_SingleFile_MethodWithCodeExample_EmitsCodeBlock`.

**Intra-library return type emits Markdown link in table cell**: Verifies that a method whose
return type is a known intra-library type produces a Markdown hyperlink in the Returns column of
the Methods table. Tested by
`CppGenerator_Generate_IntraLibraryReturnType_EmitsMarkdownLinkInReturnsCell`.

**Each case-collision member page documents one member**: Verifies that each case twin page has
its own title and documents only that member. Tested by
`CppGenerator_Generate_CaseCollisionClass_EachPageDocumentsOneMember`.

**External type reference emits External Types section**: Verifies that when a documented type
references a non-library, non-`std` external type in its member table cells, the generated output
for that type page includes an `External Types` section listing the external type. Tested by
`CppGenerator_Generate_ExternalTypeReference_EmitsExternalTypesSection`.

**Absolute header pattern documents matching file**: Verifies that an absolute-path
`ApiHeaderPatterns` entry selects the specified header for documentation without WorkingDirectory
resolution. Tested by
`CppGenerator_Generate_ApiHeaderPatterns_AbsolutePattern_DocumentsMatchingFile`.

**Macro test class gets a type page**: Verifies that `MacroTestClass`, declared with a test-class
macro, has a type page that lists `DocumentedTestMethod`. Tested by
`CppGenerator_Generate_MacroTestClass_CreatesTypePage`.

**Generated test class gets a type page**: Verifies that the class a GoogleTest-style test macro
generates has a page under its generated name `MacroSuite_MacroCase_Test`. Tested by
`CppGenerator_Generate_MacroTestCase_CreatesTypePage`.

**Class after a macro use gets a type page**: Verifies that the plain class `PlainAfterMacro`,
written after macro uses, has a type page. Tested by
`CppGenerator_Generate_ClassAfterMacroUse_CreatesTypePage`.

**Reserved macro helper not documented**: Verifies that no page key and no table cell of any page
mentions a `__GetTestMethodInfo_*` helper. Tested by
`CppGenerator_Generate_MacroTestClass_OmitsReservedHelperMethod`.

**Generated special members not documented**: Verifies that `MacroSuite_MacroCase_Test` has neither a
constructor page nor an operators page. Tested by
`CppGenerator_Generate_MacroTestCase_OmitsGeneratedSpecialMembers`.

**User-written deleted constructor documented**: Verifies that the `PlainAfterMacro` constructor page
shows the deleted copy constructor with `= delete`. Tested by
`CppGenerator_Generate_ClassAfterMacroUse_KeepsUserDeletedCopyConstructor`.

**Hand-written constructors with a macro-spelled name documented**: Verifies that the `RenamedByMacro`
constructor page, for a class whose name is spelled through a `#define`, lists both its hand-written
defaulted constructor and its deleted copy constructor. Tested by
`CppGenerator_Generate_HandWrittenSpecialMembersWithMacroSpelledName_KeepsConstructorPage`.

**Comment above a macro use rendered**: Verifies that the `DocumentedTestMethod` page renders the
summary of the comment written above its macro use. Tested by
`CppGenerator_Generate_MacroTestMethod_RendersCommentAboveMacroUse`.

**Namespace-scope variables are documented**: Verifies, over `VariableFixtures.h`, that the namespace
page lists `MaxWidgets` and `Pi` in a Variables table; that the `MaxWidgets` page shows
`inline constexpr int MaxWidgets = 16;` and its summary; that `DefaultWidgetName`,
`WidgetCounter`, and `ComputedWidgets` read `inline constexpr const char *DefaultWidgetName = "widget";`,
`extern int WidgetCounter;`, and `constexpr int ComputedWidgets;`; that `Pi` shows
`template <typename T>` before `inline constexpr T Pi;`; that the deprecated `OldMaxWidgets` has a page
only when deprecated declarations are included; and that single-file output has a `MaxWidgets` section.
Tested by `CppGenerator_Generate_NamespacePage_ListsVariables`,
`CppGenerator_Generate_VariablePage_ContainsDeclarationAndSummary`,
`CppGenerator_Generate_VariablePages_ShowDeclarationsAsWritten`,
`CppGenerator_Generate_VariableTemplatePage_ContainsTemplateHeader`,
`CppGenerator_Generate_DeprecatedVariable_ExcludedByDefault`, and
`CppGenerator_SingleFile_Variable_AppearsInOutput`.

**Typedefs and alias templates are documented**: Verifies that the `callback_t` page shows
`using callback_t = void (*)(int)`, that the `vec_t` page and its single-file section show
`template <typename T>` before `using vec_t = std::vector<T>`. Tested by
`CppGenerator_Generate_TypedefPage_RendersUsingForm`,
`CppGenerator_Generate_AliasTemplatePage_ContainsTemplateHeader`, and
`CppGenerator_SingleFile_AliasTemplate_AppearsWithTemplateHeader`.

**Linkage specification members are documented**: Verifies that the global namespace page lists
`device_init` from a global `extern "C"` block, that `global/device_init` is written, and that
`CLinkageRecord` from an `extern "C"` block inside `fixtures` gets the page `fixtures/CLinkageRecord`.
Tested by `CppGenerator_Generate_ExternCDeclarations_DocumentedInEnclosingNamespace`.

**Class-scope enums, typedefs, and anonymous members**: Verifies that the `ScopedValue` page lists
`[Kind](ScopedValue/Kind.md)` in an Enums table and `int_type` with its aliases, never the protected `Hidden`;
that `fixtures/ScopedValue/Kind` is written with the comment `// fixtures::ScopedValue::Kind`; that the
anonymous-union fields `i` and `d` get field pages, while `hidden` gets one only at the `All` tier; and that
single-file output has an H4 `Kind` section with its values. Tested by
`CppGenerator_Generate_NestedEnumAndTypedef_ListedOnTypePage`,
`CppGenerator_Generate_AnonymousMembers_DocumentedAsFields`, and
`CppGenerator_SingleFile_NestedEnum_AppearsInOutput`.

**Specializations documented alongside the primary**: Verifies that `fixtures/traits{int}` (heading
`traits<int>`, signature with `template <>`), `fixtures/traits{T_}` (signature with `template <typename T>`),
and `fixtures/traits{traits{int}}` are written, that `fixtures/traits{long}` is not, and that the namespace
Types table lists `traits` first among the `traits` rows. Tested by
`CppGenerator_Generate_ClassTemplateSpecializations_DocumentedAlongsidePrimary`.

**Using-declaration members on the derived type**: Verifies that `fixtures/UsingDerived/run` and
`fixtures/UsingDerived/value` are written. Tested by `CppGenerator_Generate_UsingDeclarations_ListedOnDerivedTypePage`.

**Template parameters as declared**: Verifies that the `Buffer` page signature holds
`template <class T, unsigned long N = 4, Integral I = int, template <typename> class C = Box, typename... Ts>`,
its heading is `Buffer<T, N, I, C, Ts...>`, and its Template Parameters table lists `N` with `The capacity.` and
`Ts` with the placeholder; that `Stack` shows `template <typename T>` and `The element type.`; that `larger`,
`IntBuffer`, and `UnnamedTag` show `template <typename T>`, `template <unsigned long Capacity>`, and
`template <typename, int = 0>`; that `larger`, `IntBuffer`, `zero_of`, and `Integral` list their `@tparam`
text; and that single-file output shows the `larger` template header and a `Template Parameter` table. Tested
by `CppGenerator_Generate_TemplateClassPage_ShowsParametersAsDeclared`,
`CppGenerator_Generate_StackPage_ShowsTemplateParameterDoc`,
`CppGenerator_Generate_OtherTemplatePages_ShowTemplateParameters`, and
`CppGenerator_SingleFile_FunctionTemplate_ShowsTemplateParameters`.

**Class-scoped alias template in single-file output**: Verifies that single-file output shows the
`ScopedValue::pair_type` alias template with its `template <typename T>` header and a `Template Parameter`
table that lists `T` with its `@tparam` text, as a namespace-scope alias template has. Tested by
`CppGenerator_SingleFile_ClassAliasTemplate_ShowsTemplateParameters`.

**Framework guards do not appear**: Verifies that no page key, table cell, signature, or heading of the macro
fixture output contains `_ONLY_ONE_`, and that `fixtures/MacroTestClass/Setup` and `fixtures/ModuleSetup`
are written. Tested by `CppGenerator_Generate_MacroFrameworkGuards_DoNotAppear`.

**Manual check against the real CppUnitTest.h (not automated)**: The committed tests use the self-contained
`macro-framework` header, so the rule was also checked once against the Microsoft C++ unit test framework of
Visual Studio 2026 (18 Enterprise). A temporary header (outside the repository) used `TEST_MODULE_INITIALIZE`,
`TEST_MODULE_CLEANUP`, `TEST_CLASS`, `TEST_CLASS_INITIALIZE`, `TEST_CLASS_CLEANUP`, `TEST_METHOD_INITIALIZE`,
`TEST_METHOD_CLEANUP`, and `TEST_METHOD`, and was documented with
`apimark cpp --includes <tmp> --output <tmp>/out --clang-arg -isystem --clang-arg "<VS>/VC/Auxiliary/VS/UnitTest/include"`
(clang 22.1.8). Result: `YOU_CAN_ONLY_DESIGNATE` appears in no output file, and `module_setup`,
`module_cleanup`, `class_setup`, `class_cleanup`, `method_setup`, `method_cleanup`, and `sets_value` are all
documented with the comments above their macro uses. A second check with a header holding
`TEST_MODULE_INITIALIZE(module_setup)`, `TEST_MODULE_CLEANUP(module_cleanup)`, and a `TEST_CLASS` (after the
calling-convention and redeclaration fixes) gave one Functions row and one page for each of `module_setup` and
`module_cleanup`, each with the signature `void module_setup()` or `void module_cleanup()` and its comment, and no
`__attribute__` or `YOU_CAN_ONLY_DESIGNATE` in any output file. To repeat it, locate Visual Studio with
`vswhere -latest -property installationPath` and search the output with `Select-String YOU_CAN_ONLY_DESIGNATE`.

**Details list reaches the generated page**: Verifies that a header with the issue example
(`@details Supported formats:` followed by `- plain text` and `- JSON`) produces the paragraph
`Supported formats:\n\n- plain text\n- JSON` in both gradual-disclosure and single-file output, so the emitters
do not join the items again. Tested by `CppGenerator_Generate_DetailsWithList_EmitsMarkdownList`.

**Field declarators read as written**: Verifies that the `DeclaratorHolder` field pages end with
`void (*callback)(int);`, `int values[4];`, `DeclaratorTarget::*method)(int);`, `DeclaratorTarget::*member;`,
`int (*table)[3];`, `const char *names[2];`, and `void (*handlers[4])(int);`, that the `constexpr` fields show
`void (*const noop)(int)` and `const int sizes[2]`, that the fields whose `DeclaratorBox` template arguments hold a
function or array pointer end with `DeclaratorBox<void (*)(int)> callbacks;`,
`DeclaratorBox<int, int (*)(char *)> cleanup;`, and `DeclaratorBox<int (*)[3]> rows;` (and the variable with
`DeclaratorBox<void (*)(int)> g_declarator_callbacks;`), and that single-file output shows the same declarations. The
member-pointer assertions compare only the tail, because older clang versions qualify the class
(`fixtures::DeclaratorTarget`). Regression test for fields rendered as `Type name;`. Tested by
`CppGenerator_Generate_FieldDeclarators_NameInsideDeclarator` and
`CppGenerator_SingleFile_FieldDeclarators_NameInsideDeclarator`.

**Parameter declarators read as written**: Verifies that the page of `on_declarator_change` shows
`void on_declarator_change(void (*cb)(int), int (*rows)[3], int *legacy,` followed by the
`DeclaratorBox<void (*)(int)> callbacks` parameter (the array parameter `int legacy[2]` as the pointer clang adjusts
it to, and the function pointer inside template arguments left in the type), that its Parameters table shows the type
`void (*)(int)` for `cb`, that the page of `DeclaratorTarget::apply` shows `void apply(int (&values)[3], void (` and
ends with `DeclaratorTarget::*handler)(int))`, and that single-file output shows the same signatures. Class names are
compared around their qualifier, because older clang versions qualify them. Regression test for parameters rendered as
`Type name` (issue #137). Tested by `CppGenerator_Generate_ParameterDeclarators_NameInsideDeclarator` and
`CppGenerator_SingleFile_ParameterDeclarators_NameInsideDeclarator`.

**Calling conventions left out**: Verifies that the pages of `cc_start`, `cc_name`, `cc_pointer`, `cc_callback_t`,
`cc_handler`, `CallingConventionWidget::Get`, and `CallingConventionWidget::on_change` end with `int cc_start()`,
`const char * cc_name(int id)`, `int * cc_pointer()`, `using cc_callback_t = void (*)(int)`,
`extern void (*cc_handler)(int);`, `int Get() const`, and `void (*on_change)(int);`, that no signature or table cell of
those pages contains `__attribute__`, and that single-file output shows `long fixtures::cc_fast(int a, int b)`.
Regression test for return types rendered as `int () __attribute__`. Tested by
`CppGenerator_Generate_CallingConventionFunctions_ShowSignatureWithoutConvention` and
`CppGenerator_SingleFile_CallingConventionFunction_ShowsReturnType`.

**Default arguments shown as written**: Verifies that the `defaults_as_written` page shows the defaults
`std::map<int, int>{}`, `")"`, `R"(a)b)"`, `default_area(2, 3)`, `[](int x) { return x; }`, `sizeof(int) * 4`, and
`2 + 3`, that `defaults_from_macros` shows `FIXTURE_DEFAULT_LEVEL` and `FIXTURE_SCALE(2)`, `default_from_macro_equals`
shows `5`, `long_default` shows `/* ... */`, and the `VariadicLogger` constructor ends with
`VariadicLogger(int level = 0, ...)`. Regression test for dropped defaults (issue #139). Tested by
`CppGenerator_Generate_DefaultArguments_ShownAsWritten`.

**Single-file defaults and variadic functions**: Verifies that single-file output shows
`uint32_t fixtures::crc32(const uint8_t *data, uint32_t length, uint32_t seed = 0U)`, `factor = 1.5f`, the macro
defaults, `int fixtures::Format(const char *format, ...)` under the heading `Format(const char *, ...)`, the `const`
variadic method `Log`, and the packs `Args &&... args` and `Ts (*...callbacks)(int)`. Regression test for single-file
free functions without defaults or `...` (issue #139). Tested by
`CppGenerator_SingleFile_DefaultArgumentsAndVariadic_ShownInSignature`.

**Function declarator returns**: Verifies that the pages of `declarator_handler`, `declarator_method`,
`declarator_row`, `declarator_factory`, `declarator_trailing`, and the `operator()` of `DeclaratorReturnWidget` end with
`void (*declarator_handler(int id))(int)`, `DeclaratorReturnTarget::*declarator_method())(int)`,
`int (&declarator_row())[3]`, `void (*(*declarator_factory(int kind))(double))(char)`,
`auto declarator_trailing(int id) -> void (*)(int)`, and `void (*operator()(int id))(int)`, that the namespace page
shows the return types `void (*)(int)` and `int (&)[3]`, and that no External Types row is split out of a
member-pointer return. Regression test for `void (*)(int) get_handler(int id)` (issue #139). Tested by
`CppGenerator_Generate_FunctionDeclaratorReturns_NameInsideReturnDeclarator`.

**Single-file function declarator returns**: Verifies that single-file output shows
`void (*fixtures::declarator_handler(int id))(int)`, `int (&fixtures::declarator_row())[3]`,
`void (*(*fixtures::declarator_factory(int kind))(double))(char)`,
`auto fixtures::declarator_trailing(int id) -> void (*)(int)`, and a `declarator_method` signature ending with
`DeclaratorReturnTarget::*fixtures::declarator_method())(int)`. Tested by
`CppGenerator_SingleFile_FunctionDeclaratorReturns_NameInsideReturnDeclarator`.

**Literal template arguments shown as declared**: Verifies that the pages of the `LiteralTemplateArgumentFixtures.h`
declarations end with `LiteralBox<'('> (*literal_open_handler(int id))(double)` (and the `')'`, `'<'`, and `U')'`
variants), `void literal_take_open(LiteralBox<'('> (*callback)(int))`,
`void literal_take_row(LiteralBox<')'> (&row)[3])`, `void literal_take_char(decltype(')') c)`,
`void literal_take_text(decltype("a)b") text)`, `void literal_flush() noexcept(sizeof(LiteralBox<')'>) > 0)`,
`auto literal_trailing(int id) -> LiteralBox<'('> (*)(int)`, and `literal_defaults` with its nine defaults as written;
that the field pages end with `LiteralBox<'('> (*open_field)(int);` and `LiteralBox<')'> (*rows)[2];`, the method page
with `LiteralBox<')'> (*handler(int id) const noexcept)(int)`, and the variable page holds
`inline LiteralBox<')'> (*literal_callback)(int)`; that the operators page has the headings `operator LiteralBox<'('>()`
and `operator LiteralBox<'<'>()` and the signatures `explicit operator LiteralBox<'('>() const` and
`operator LiteralBox<'<'>() const`; that the specialization pages are headed `LiteralBox<'>'>` and `LiteralBox<')'>`;
and that the namespace page shows the return and variable types `LiteralBox<'('> (*)(int)`,
`LiteralBox<'('> (*)(double)`, and `LiteralBox<')'> (*)(int)` without links. Regression test for literals holding
brackets or parentheses, which garbled these signatures and names. Tested by
`CppGenerator_Generate_LiteralTemplateArguments_ShownAsDeclared`.

**Single-file literal template arguments**: Verifies that single-file output shows
`LiteralBox<'('> (*fixtures::literal_open_handler(int id))(double)`,
`LiteralBox<'>'> (*fixtures::literal_greater_handler(int id))(double)`,
`void fixtures::literal_take_row(LiteralBox<')'> (&row)[3])`,
`void fixtures::literal_flush() noexcept(sizeof(LiteralBox<')'>) > 0)`, the field `open_field`, the conversion
`explicit operator LiteralBox<'('>() const`, and `literal_defaults` with its defaults as written, and the headings
`literal_take_char(decltype(')'))`, `LiteralBox<'>'>`, `LiteralBox<')'>`, and `operator LiteralBox<'<'>()`. Tested by
`CppGenerator_SingleFile_LiteralTemplateArguments_ShownAsDeclared`.

**Comparison template arguments shown as declared**: Verifies that the pages of the
`ComparisonTemplateArgumentFixtures.h` declarations show the array fields `ComparisonBox<(1 > 2)> greater_row[2];`,
`ComparisonBox<(1 < 2)> less_row[2];`, `ComparisonNumberBox<(comparison_shift >> 1)> shift_row[2];`,
`ComparisonPairBox<int, (3 > 2)> pair_row[2];`, `ComparisonTypeBox<ComparisonBox<(1 > 2)>> nested_row[2];`,
`ComparisonBox<1 < 2> unparenthesized_row[2];`, `ComparisonNumberBox<1 << 2> shifted_row[2];`,
`ComparisonBox<comparison_low <= comparison_high> less_equal_row[2];`, and
`ComparisonTypeBox<int[N > 1 ? 1 : 2]> greater_row[2];`, the variable
`inline ComparisonBox<(1 > 2)> comparison_values[2];`, the function pointers `(*greater_callback)(int)` and
`ComparisonTypeBox<int[N < 2 ? 1 : 2]> (*less_callback)(int);`, the methods `take_less`, `less_handler`,
`greater_method`, `take_unparenthesized`, and `configure` (with its defaults `(comparison_low < comparison_high)` and
`(comparison_low > comparison_high)`), and the free functions `comparison_unparenthesized_handler`, `comparison_row`,
and `comparison_take` (with its default `(comparison_low < comparison_high) ? 1 : 2`) with the names inside their
declarators; that the four `ComparisonSelector` specialization pages are headed with their arguments as written; and
that the parameter table of `take_less` shows `ComparisonTypeBox<int[N < 2 ? 1 : 2]> (*)(int)` without a link.
Regression test for the single depth counter that put names after array bounds, and for brackets and unparenthesized `<`
that hid declarator groups, linked declarator types, and cut specialization names. Tested by
`CppGenerator_Generate_ComparisonTemplateArguments_ShownAsDeclared`.

**Single-file comparison template arguments**: Verifies that single-file output shows the fields `greater_row`,
`unparenthesized_row`, and `less_callback` and the variable `comparison_values` with their names at the declarator
position, `ComparisonBox<1 < 2> (*fixtures::comparison_unparenthesized_handler(int id))(double)`,
`ComparisonBox<(1 > 2)> (&fixtures::comparison_row())[2]`, `comparison_take` with its default as written, and the
methods `less_handler` and `greater_method` with the names inside their declarators, and the specialization headings
`ComparisonSelector<ComparisonTypeBox<int[2 > 1]>>`, `ComparisonSelector<ComparisonBox<bool{2 > 1}>>`, and
`ComparisonSelector<ComparisonNumberBox<1 << 2>>`. Tested by
`CppGenerator_SingleFile_ComparisonTemplateArguments_ShownAsDeclared`.

**String template arguments shown as declared**: Verifies that the C++20 pages end with
`TextBox<"a)b"> (*text_close_handler(int id))(double)`, `TextBox<"x\"(y"> (*text_escaped_handler(int id))(double)`,
`TextBox<","> (*text_comma_handler(int id))(double)`, `Utf8LiteralBox<u8'('> (*utf8_open_handler(int id))(double)`,
`void text_take(TextBox<"a)b"> (*callback)(int))`, and
`void text_defaults(TextBox<"a)b"> box = TextBox<"a)b">{}, TextBox<","> comma = TextBox<",">{})`. Tested by
`CppGenerator_Generate_StringTemplateArguments_ShownAsDeclared`.

**Qualifiers and specifiers shown as declared**: Verifies that the member pages of `DeclaratorReturnWidget` and
`DeclaratorReturnDerived` end with `void (*handler(int id) const noexcept)(int)`,
`virtual void (*virtual_handler(int id) const)(int) = 0`, `virtual int value() const`,
`void (*deleted_handler(int id))(int) = delete`, `auto trailing_handler(int id) const -> void (*)(int)`,
`int (&row() &&)[3]`, `static void (*static_handler(int id = 4))(int)`, `void flush() noexcept(sizeof(int) == 4)`,
`void (*virtual_handler(int id) const)(int) override`, and `int value() const final`. Tested by
`CppGenerator_Generate_FunctionQualifiersAndSpecifiers_ShownAsDeclared`.

**Conversion functions documented with operators**: Verifies that the `DeclaratorReturnWidget` operators page has the
heading `operator bool()` and the signature `operator bool() const noexcept`, and that the type page's member tables
do not list it. Regression test for non-template conversion functions, which were not documented. Tested by
`CppGenerator_Generate_ConversionFunctions_DocumentedWithOperators`.

**Explicit specifiers shown**: Verifies that the `fixtures/ExplicitWidget/ExplicitWidget` constructor page has
signatures ending with `explicit ExplicitWidget(int value)`, `explicit ExplicitWidget(short s)`, `template <typename T>`
and `explicit ExplicitWidget(T *pointer)`, and `ExplicitWidget(double value)` (no `explicit`); that its operators page
has `explicit operator bool() const`, `virtual explicit operator long() const`, `template <typename T>` and
`explicit operator T *() const`, and `operator int() const`; that the inherited constructors of `ExplicitDerived` show
`explicit ExplicitDerived(int value)` and `ExplicitDerived(double value)`; and that single-file output has the same
signatures after their `// fixtures::...` comment lines. Regression test for the explicit specifier, which was never
shown. Tested by `CppGenerator_Generate_ExplicitSpecifiers_ShownOnConstructorsAndConversions` and
`CppGenerator_SingleFile_ExplicitSpecifiers_ShownOnConstructorsAndConversions`.

**Conditional explicit shown as written**: Verifies that the C++20 `ConditionalBox` constructor page has a signature
starting `explicit(sizeof(T) > 4) ConditionalBox` and ending `(T value)`, and its operators page a signature ending
with `explicit(sizeof(T) == 4) operator bool() const`. Regression test for the explicit specifier, which was never
shown. Tested by `CppGenerator_Generate_ConditionalExplicit_ShownAsWritten`.

**Conversion templates shown with declared types**: Verifies that the `ConversionWidget` operators page has the
headings `operator T *()` and `operator size_type()` and the signature
`// fixtures::ConversionWidget::operator T *`, `template <typename T>`, `operator T *() const`; that the `ConversionBox`
operators page has the headings `operator U *()` and `operator ConversionPair<T, U>()` and a signature ending with
`operator pointer() const`; and that single-file output has the headings `operator T *()` and
`operator ConversionPair<T, U>()` and the same `ConversionWidget` signature. Regression test for conversion names in
clang's canonical spelling (`operator type-parameter-0-0 *()`). Tested by
`CppGenerator_Generate_ConversionTemplates_ShowDeclaredTypeNames` and
`CppGenerator_SingleFile_ConversionTemplates_ShowDeclaredTypeNames`.

**No canonical template parameter names in any output**: Verifies that no page key, heading, signature, paragraph,
code block, link, or table cell written for the C++17 fixtures (gradual and single-file) or the C++20 fixtures
(gradual) contains `type-parameter-`. Regression guard for canonical names leaking through conversion functions of
templates. Tested by `CppGenerator_Generate_AllOutput_NoCanonicalTemplateParameterNames`.

**Function declared twice documented once**: Verifies that `ModuleCleanup`, which the macro fixture's module-cleanup
macro declares twice, has one row in the `fixtures` namespace tables and one page whose signature ends with
`void ModuleCleanup()` and which has no per-overload H2 section, and that single-file output has one
`redeclared_sum(int, int)` heading. Regression test for `TEST_MODULE_*` functions listed twice. Tested by
`CppGenerator_Generate_MacroModuleCleanup_DocumentedOnce` and `CppGenerator_SingleFile_RedeclaredFunction_AppearsOnce`.

**Extern variable shown as defined**: Verifies that `redeclared_counter`, declared `extern int redeclared_counter;` and
then defined `inline int redeclared_counter = 3;`, shows a signature ending with `inline int redeclared_counter;` on
its page and in single-file output. Regression test for the merged entry claiming the variable is defined elsewhere.
Tested by `CppGenerator_Generate_ExternThenInlineVariable_ShowsDefinition`.

**Member function templates documented**: Verifies that the `TemplateMemberWidget` page lists
`[as()](TemplateMemberWidget/as.md)`, that the `as` page ends with `template <typename T>` and `T as() const` and lists
`T` with `The target type.`, that the constructor page ends with `template <typename U>` and
`explicit TemplateMemberWidget(U value)`, that `fixtures/TemplateMemberDerived/as` is written, and that the protected
`protected_as` has no page at the Public tier; and that single-file output shows `template <typename T, int N = 2>`
before `static T make(T seed)` with a `Template Parameter` table listing `T` with its `@tparam` text and `N` with the
placeholder. Regression test for member function templates being skipped. Tested by
`CppGenerator_Generate_MemberFunctionTemplates_DocumentedOnTypePage` and
`CppGenerator_SingleFile_MemberFunctionTemplate_ShowsTemplateParameters`.

**Typedef-named records documented**: Verifies that the `point_t` page has a Fields section and the `point_t/x` page
ends with `int x;`, that `number_t/f` and `TypedefRecordHost/cell_t/a` are written, that the `power_mode_t` page lists
`power_on`, and that the `multi_ptr_t` alias page ends with `using multi_ptr_t = struct multi_t *`. Regression test for
the fields of `typedef struct { ... } name;` being skipped. Tested by
`CppGenerator_Generate_TypedefNamedRecords_DocumentedAsClasses`.

**Member class template specializations documented**: Verifies that `SpecializationHost/inner{int}` shows `template <>`
and has the field page `number`, that `SpecializationHost/inner{T_}` shows `template <typename T>`, and that the
`SpecializationHost` Nested Classes table lists `inner`, `inner<T*>`, then `inner<int>`. Tested by
`CppGenerator_Generate_MemberClassTemplateSpecializations_DocumentedAsNestedClasses`.

**Variable template specializations documented**: Verifies that the `spec_size_v{int}` page ends with `template <>` and
`constexpr int spec_size_v<int> = 4;`, that `spec_size_v{T_}` ends with `template <typename T>` and
`constexpr int spec_size_v<T*> = 8;`, that `spec_size_v{long}` and `spec_size_v{char}` are not written, that the
namespace Variables table lists `spec_size_v`, `spec_size_v<T*>`, then `spec_size_v<int>`, and that single-file output
shows the `spec_size_v<int>` declaration. Tested by
`CppGenerator_Generate_VariableTemplateSpecializations_DocumentedAfterPrimary` and
`CppGenerator_SingleFile_VariableTemplateSpecialization_AppearsInOutput`.

**Type using-declarations documented as aliases**: Verifies that the `UsingTypeDerived` page has a Type Aliases table
with four rows, one being `value_type` with its summary, and that the `UsingTypeDerived/value_type` page ends with
`using value_type = UsingTypeBase::value_type`. Regression test for `using Base::type;` being dropped. Tested by
`CppGenerator_Generate_TypeUsingDeclarations_ListedAsTypeAliases`.

**Inherited constructors documented**: Verifies that the Constructors table of the `UsingTypeDerived` page lists
`UsingTypeDerived(int` and `UsingTypeDerived(T` entries and no entry named `UsingTypeBase`. Regression test for
inheriting constructors being dropped. Tested by `CppGenerator_Generate_InheritedConstructors_ListedOnDerivedTypePage`.

**Dependent using-declarations shown as written**: Verifies that the `DependentDerived` page has a Using Declarations
table listing `using DependentBase<T>::run;`, `using typename DependentBase<T>::value_type;`, and
`using DependentBase<T>::DependentBase;`, and that the single-file `DependentDerived` section has a Using
Declarations table listing `using DependentBase<T>::run;`. Tested by
`CppGenerator_Generate_DependentUsingDeclarations_ShownAsWritten` and
`CppGenerator_SingleFile_DependentUsingDeclarations_ShownAsWritten`.

**Doc tags in both formats**: Verifies that every supported command and inline markup of `documented_tags` renders
the same text on its page and in the single file. Tested by
`CppGenerator_Generate_DocTags_GradualAndSingleFileRenderSameText`.

**Single-file free-function returns**: Verifies `**Returns:** The ratio of the two values.` in the single file.
Tested by `CppGenerator_Generate_FreeFunctionReturn_SingleFileWritesReturns`.

**See-also template and operator names**: Verifies that `@see std::map<int, char>, operator<<, operator()` on
`free_ratio` is the gradual list item ``- `std::map<int, char>`, `operator<<`, `operator()` `` and the single-file
line ``**See also:** `std::map<int, char>`, `operator<<`, `operator()` ``, with clang's split text joined and the
list split only between names. Tested by `CppGenerator_Generate_SeeAlsoTemplateAndOperatorNames_RenderedAsCodeSpans`.

**Namespace comment**: Verifies the api.md descriptions of `fixtures::doc_tags` and `fixtures` and the comment on the
namespace page and in the single file. Tested by `CppGenerator_Generate_NamespaceDoc_ShownInApiIndexAndNamespacePage`.

**Using-declaration of a class template base**: Verifies the comments of `DocTagDerived::impl` and
`DocTagDerived::count`. Tested by `CppGenerator_Generate_UsingDeclarationOfTemplateBase_TakesBaseMemberDoc`.

**Anonymous union comment**: Verifies the `Anonymous union` section on the `i` and `f` pages and twice in the single
file. Tested by `CppGenerator_Generate_AnonymousUnionDoc_ShownWithEachField`.

**No host path**: Verifies that no page of the gradual or single-file output contains the fixture include path or
`lambda at`, and that the lambda variables are declared `auto`. Tested by
`CppGenerator_Generate_LambdaVariable_NoHostPathInAnyPage`.

**Member pointers**: Verifies the member-pointer signatures of the type-spelling fixture, including `rooted_member`,
written `int ::fixtures::spelling::Statics::*` and shown `int Statics::*rooted_member;`. Tested by
`CppGenerator_Generate_MemberPointerTypes_WrittenRelativeToScope`.

**Member-pointer classes linked**: Verifies that the gradual tables of the type-spelling fixture link the class of
each member pointer (`int [Statics](Statics.md)::\*`, also for `rooted_member`, `int [Thing](Thing.md)::\*`,
`int [Inner](Inner.md)::\*`,
`T [Box](Box.md)\<T\>::\*`, `int [Versioned](Versioned.md)::\*`, the `Method` alias, and the `apply` parameter), that
the Statics, Inner, Box, apply, and Versioned pages have no External Types section, and that the single file writes
`int Statics::\*` for the parameter. Regression test for the External Types rows with no type and the namespace
`int Statics`. Tested by `CppGenerator_Generate_MemberPointerTypes_LinkClassWithoutExternalTypes`.

**Namespace named global**: Verifies the separate `global` and `global-namespace` pages, their api.md rows, and the
unqualified signature of a global function. Tested by
`CppGenerator_Generate_NamespaceNamedGlobal_SeparateFromGlobalNamespace` and
`CppGenerator_Generate_ExternCDeclarations_DocumentedInEnclosingNamespace`.

**Unqualified type in the namespace named global**: Verifies that `void f(Widget* widget)` in `namespace global`, next
to a global `struct Widget`, writes the parameter row `widget` | `[Widget](Widget.md) \*` on the page `global/f`
(linking `global::Widget`, as C++ looks the name up) with no External Types section, and that both `Widget` classes
get their pages. Regression test for the link to the global `Widget`. Tested by
`CppGenerator_Generate_NamespaceNamedGlobal_UnqualifiedTypeLinksEnclosingNamespaceType`.

**Namespace doc files**: Verifies with headers written to a scratch folder that a `NamespaceDocs` text for a
namespace without a doc comment (`plain::inner`) is written on its namespace page with its headings demoted and that
its first paragraph is its `api.md` description without any warning; that a text for a namespace with a doc comment
fails the parse with an `InvalidOperationException` naming it; and that a text for a namespace without declarations
of its own and one for a .NET-style name each write a `Warning APIMARK002` line naming the name. These scenarios are
tested by `CppGenerator_Generate_NamespaceDoc_WrittenOnPageAndInIndex`,
`CppGenerator_Parse_NamespaceDocAndDocComment_ThrowsNamingNamespace`, and
`CppGenerator_Parse_NamespaceDocForUndocumentedNamespace_WarnsApimark002`.
