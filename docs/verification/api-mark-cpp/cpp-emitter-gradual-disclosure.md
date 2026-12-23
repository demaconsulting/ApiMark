## CppEmitterGradualDisclosure

### Verification Approach

`CppEmitterGradualDisclosure` is unit-tested in
`test/ApiMark.Cpp.Tests/CppEmitterGradualDisclosureTests.cs` using synthetic namespace/type
structures and an `InMemoryMarkdownWriterFactory` to capture every emitted page.

### Test Environment

No external services, network access, clang installation, or file system access are required.
Tests run with the standard xUnit.net test runner.

### Acceptance Criteria

- The emitter creates the api index, namespace summary, and type pages.
- The emitter creates detail pages for visible members and free functions.
- The emitter creates enum pages, type-alias pages (namespace-level and class-scoped),
  nested-type pages, class-level operator pages, and namespace-level operator pages.
- The emitter creates a concept page with the concept's declaration and summary, and the namespace
  summary page lists the concept in a Concepts table linking to that page.
- When a concept's constraint text could not be recovered, its declaration shows the template header it
  was given (synthesized from the parameter names) and `...` for the constraint.
- The emitter creates a variable page with the variable's declaration and summary, and the namespace summary
  page lists the variable with its type in a Variables table linking to that page.
- A public nested enum gets a page in its class folder with the class-qualified name, listed in the type page's
  Enums table.
- Members whose names differ only in case get distinct pages (`-2` suffix).
- Empty namespace collections still produce an `api.md` fallback page.
- The api index page heading contains the configured library name.
- A field signature line appends `= <value>` when `CppField.Value` is populated, and omits
  it otherwise.
- A field signature line puts the field name inside a function-pointer declarator and before array bounds.
- A function or method signature puts each parameter name inside its function-pointer, array-reference, or
  member-function-pointer declarator, while the Parameters table shows the type alone.
- A member function template's page shows its template header before the signature and a Template Parameters table.
- A type page's Nested Classes table lists each specialization of a member class template right after its primary.
- A function returning a function pointer shows its name and parameters inside the return declarator, and its
  Returns section and namespace Functions row show `void (*)(int)` without an External Types section; overload
  headings and constructor and method link texts of variadic functions end their parameter types with `...`; a
  conversion function is written on the class operators page without a return type.
- **Test Scenarios additions (see below)**: legal-name emission is verified without clang.
- Every page kind (namespace, type, method, field, free function, enum, alias, concept, variable) writes the full
  documentation of its declaration: details, labeled sections, returns, return values, exceptions with linked types,
  and see-also references under their own headings; a namespace's comment is the api.md description and is written
  under the namespace page heading, and a namespace without one gets no placeholder there.
- The global namespace is written on `global-namespace.md` headed `(global namespace)` and listed in api.md by that
  name, its declarations are unqualified in signature comments and linked by their plain names, and a namespace named
  `global` keeps its own page, heading, and qualifier.
- Every page and table row resolves its type links from the C++ scope of the declaration that names the type, so an
  unqualified `Widget` in the namespace named `global` links `global::Widget`, not the global `Widget`.

### Test Scenarios

**Function-pointer return**: Verifies that the page of a free function returning `void (*)(int)` shows
`void (*get_handler(int id))(int)` and the Returns text `void (*)(int)`, and that the namespace page's Functions row
shows `void (*)(int)` with no External Types section. Regression test for issue #139. Tested by
`CppEmitterGradualDisclosure_Emit_FunctionPointerReturn_NameInsideReturnDeclarator`.

**Variadic overload link texts**: Verifies that the overload headings of `log` are `log(const char *)` and
`log(const char *, ...)`, the variadic signature ends with `void log(const char *fmt, ...)`, and the type page links
read `Widget(int, ...)`, `Log(const char *, ...)`, and `Log(const char *)`. Tested by
`CppEmitterGradualDisclosure_Emit_VariadicOverloads_LinkTextListsEllipsis`.

**Conversion function on the operators page**: Verifies that a conversion function is written on the class operators
page under the heading `operator bool()` with the signature `operator bool() const noexcept`. Tested by
`CppEmitterGradualDisclosure_Emit_ConversionFunction_OnOperatorsPageWithoutReturnType`.

**Concept page and namespace listing**: Verifies, with a synthetic model and no clang, that a
namespace-level concept gets a page whose signature block holds the qualified name, the template
header, and `concept Name = constraint;` with its summary, and that the namespace page lists it in
a Concepts table. Tested by `CppEmitterGradualDisclosure_Emit_Concept_CreatesConceptPage` and
`CppEmitterGradualDisclosure_Emit_Concept_NamespacePageListsConcept`.

**Concept without recoverable source text**: Verifies, with a synthetic model and no clang, that a
concept with the synthesized header `template <typename From, typename To>` and no constraint
expression gets a page whose signature block holds `concept Convertible = ...;` after that header,
together with its summary. Tested by
`CppEmitterGradualDisclosure_Emit_ConceptWithoutSourceText_ShowsPlaceholderConstraint`.

**Legal file names**: Verifies, with synthetic models and no clang, that a class named
`Foo<int>`, a class `Aux`, an enum `CON`, aliases named `a:b`, and a namespace key `aux`
produce only legal path segments (the in-memory factory does not validate, so each recorded
key is asserted explicitly), that pages exist at the sanitized paths (`Foo{int}`, `Aux_`,
`CON_`, and the namespace folder `aux_`), and that every emitted relative link resolves to a written page. Tested by
`CppEmitterGradualDisclosure_Emit_IllegalAndReservedNames_AllWrittenSegmentsAreLegal`,
`CppEmitterGradualDisclosure_Emit_IllegalAndReservedNames_PagesUseApprovedPaths`, and
`CppEmitterGradualDisclosure_Emit_IllegalAndReservedNames_AllLinksResolveToWrittenPages`.

**Links from generic and odd-named types**: Verifies, with hand-built models for `Foo<int>`,
namespace `a::b`, `Aux`, and `CON`, that links from member pages to the owning type, nested types,
siblings, and reserved-name pages are the direct relative paths to pages that were written (folders
are sanitized once), and that every link in every table cell and paragraph resolves to a written
page. Tested by `CppEmitterGradualDisclosure_Emit_GenericAndOddNames_MemberPageLinksUseApprovedPaths`
and `CppEmitterGradualDisclosure_Emit_ReservedAndGenericNames_AllLinksResolveToWrittenPages`.

**Names equal to reserved pages**: Verifies that a method or case-colliding member group named
`operators` is written to `operators-2` beside the shared `operators` page, that a class, nested
class, or free function named `operators` and a namespace named `api` (moved to `api-2`) are moved aside the same way
with matching links, and that only real operator overloads (not identifiers such as `operators`)
are routed to the operators page. Tested by
`CppEmitterGradualDisclosure_Emit_MemberNamedOperators_DoesNotOverwriteOperatorsPage`,
`CppEmitterGradualDisclosure_Emit_DeclarationsNamedLikeReservedPages_AreMovedAside`, and
`CppEmitter_IsOperatorName_DistinguishesOperatorsFromIdentifiers`.

**Class operators page**: Verifies that a class containing operator overloads produces a shared
`operators.md` page at `{namespace}/{TypeName}/operators` so all operator overloads are navigable
from a single deterministic location. Tested by
`CppEmitterGradualDisclosure_Emit_ClassOperators_CreatesOperatorsPage`.

**Enum page**: Verifies that a namespace-owned enum declaration produces its own detail page at
`{namespace}/{EnumName}` with an H1 heading matching the enum name and a values table listing all
enumerators. Tested by `CppEmitterGradualDisclosure_Emit_Enum_CreatesEnumPage`.

**Class page declaration line**: Verifies that the type page of a class template shows its qualified name with the
template parameters, the `#include`, the template header with its defaults, and the declaration line with `final` and
an unwritten base access left out, in that order, and that a nested struct's page shows `struct Node` qualified with
its enclosing class. Tested by `CppEmitterGradualDisclosure_Emit_ClassPage_ShowsDeclarationLineAfterInclude`.

**Enum page declaration and initializers**: Verifies that an enum page shows `enum class Mode : unsigned char` after
the `#include` and the values `Off` and `On = 0x10`. Tested by
`CppEmitterGradualDisclosure_Emit_EnumPage_ShowsDeclarationAndInitializers`.

**Inline namespace note**: Verifies that the first paragraph of an inline namespace's page names the enclosing
namespace whose members its declarations also are. Tested by
`CppEmitterGradualDisclosure_Emit_InlineNamespace_WritesInlineNote`.

**Type alias page**: Verifies that both namespace-level and class-scoped `using` type alias
declarations produce their own pages at `{namespace}/{AliasName}` and
`{namespace}/{ClassName}/{AliasName}` respectively, each containing the `using` declaration in a
signature block. Tested by `CppEmitterGradualDisclosure_Emit_TypeAlias_CreatesTypeAliasPage`.

**Nested class page**: Verifies that a class nested inside a public outer class produces its own
page at `{namespace}/{OuterType}/{NestedType}` so readers can navigate to it directly from the
outer class page. Tested by
`CppEmitterGradualDisclosure_Emit_NestedClass_CreatesNestedClassPage`.

**Case-twin members**: Verifies that two members whose names differ only in case get distinct pages
(the second gets a -2 suffix) so they never collide on case-insensitive file systems. Tested by
`CppEmitterGradualDisclosure_Emit_CaseTwinMembers_GetDistinctPages`.

**Empty namespace fallback**: Verifies that when the namespace collection is empty the emitter
still produces an `api.md` page containing a fallback paragraph so the output is never completely
empty. Tested by
`CppEmitterGradualDisclosure_Emit_EmptyNamespaces_ApiPageContainsFallbackParagraph`.

**Member detail page**: Verifies that a visible class method produces its own detail page at
`{namespace}/{TypeName}/{MemberName}` with an H1 heading and a signature block, confirming that
the member page emission path is wired correctly. Tested by
`CppEmitterGradualDisclosure_Emit_MethodMember_CreatesMemberDetailPage`.

**Free-function page**: Verifies that a namespace-level free function produces its own page at
`{namespace}/{FunctionName}` with a signature block, confirming that the free-function emission
path is separate from the class-member path. Tested by
`CppEmitterGradualDisclosure_Emit_FreeFunction_CreatesFreeFunctionPage`.

**Api index page creation**: Verifies that the emitter creates the api index page. Tested by
`CppEmitterGradualDisclosure_Emit_MinimalData_CreatesApiIndexPage`.

**Namespace page creation**: Verifies that a namespace summary page is created for each
namespace. Tested by `CppEmitterGradualDisclosure_Emit_MinimalData_CreatesNamespacePage`.

**Type page creation**: Verifies that a type page is created for each documented class.
Tested by `CppEmitterGradualDisclosure_Emit_MinimalData_CreatesTypePage`.

**Library name heading**: Verifies that the api index page heading contains the library
name. Tested by
`CppEmitterGradualDisclosure_Emit_MinimalData_ApiIndexContainsLibraryNameHeading`.

**Namespace operators page**: Verifies that namespace-level operator overloads are grouped
onto a shared `{namespace}/operators.md` page. Tested by
`CppEmitterGradualDisclosure_Emit_NamespaceOperators_CreatesOperatorsPage`.

**Field with literal value appends `= <value>`**: Verifies that a field page's signature
line appends `= <value>` when `CppField.Value` is populated (a `constexpr`/literal-initialized
constant). Tested by
`CppEmitterGradualDisclosure_Emit_FieldWithLiteralValue_SignatureContainsValue`.

**Field without value omits the equals sign**: Verifies that a field page's signature line
contains no `=` when `CppField.Value` is `null`. Tested by
`CppEmitterGradualDisclosure_Emit_FieldWithoutValue_SignatureContainsNoEquals`.

**Function-pointer field declarator**: Verifies, with a synthetic model, that the page of a field typed
`void (*)(int)` shows `void (*callback)(int);`. Regression test for fields rendered as `Type name;`. Tested by
`CppEmitterGradualDisclosure_Emit_FunctionPointerField_NameInsideDeclarator`.

**Array field declarator**: Verifies, with a synthetic model, that the page of a field typed `int[4]` shows
`int values[4];`. Tested by `CppEmitterGradualDisclosure_Emit_ArrayField_NameBeforeBounds`.

**Function-pointer parameter declarator**: Verifies, with a synthetic model, that the page of a free function taking
a `void (*)(int)` parameter shows `void on_change(void (*cb)(int))` and that its Parameters table shows the type
`void (*)(int)`. Regression test for parameters rendered as `Type name` (issue #137). Tested by
`CppEmitterGradualDisclosure_Emit_FunctionPointerParameter_NameInsideDeclarator`.

**Array-reference and member-pointer parameter declarators**: Verifies, with a synthetic model, that the page of a
method taking `int (&)[4]` and `void (testlib::Holder::*)(int)` parameters shows
`void fill(int (&values)[4], void (testlib::Holder::*handler)(int))`. Tested by
`CppEmitterGradualDisclosure_Emit_ArrayReferenceAndMemberPointerParameters_NameInsideDeclarator`.

**Custom title replaces the index heading**: Verifies that `EmitConfig.Title` is written as the
H1 heading of the `api.md` index page. Tested by
`CppEmitterGradualDisclosure_Emit_CustomTitle_IndexUsesTitle`.

**Variable page and namespace listing**: Verifies, with a synthetic model and no clang, that a
namespace-scope variable gets a page whose signature block is `// testlib::max_widgets` followed by
`inline constexpr int max_widgets = 16;` with its summary, and that the namespace page lists it in a
Variables table with its type. Tested by `CppEmitterGradualDisclosure_Emit_Variable_CreatesVariablePage`
and `CppEmitterGradualDisclosure_Emit_Variable_NamespacePageListsVariable`.

**Nested enum page in the class folder**: Verifies, with a synthetic model, that `Runner::Mode` gets the page
`testlib/Runner/Mode` whose signature is `// testlib::Runner::Mode`, and that the `Runner` page lists
`[Mode](Runner/Mode.md)` in an Enums table. Tested by
`CppEmitterGradualDisclosure_Emit_NestedEnum_CreatesEnumPageInClassFolder`.

**Specializations follow their primary in the Types table**: Verifies, with a synthetic model declaring
`traits`, `traits2`, `traits<int>`, and `traits<T *>`, that the namespace Types table lists `traits`,
`traits<T *>`, `traits<int>`, then `traits2`. Tested by
`CppEmitterGradualDisclosure_Emit_Specializations_FollowTheirPrimaryInTypesTable`.

**Member function template page**: Verifies, with a synthetic model, that the page of the member template `as` has the
signature `// testlib::Holder::as`, `template <typename T>`, `T as()` and a `Template Parameters` heading whose table
lists `T` with `The target type.`. Tested by
`CppEmitterGradualDisclosure_Emit_MemberFunctionTemplate_ShowsHeaderAndTemplateParameters`.

**Nested specializations follow their primary**: Verifies, with a synthetic model declaring the nested classes
`inner<int>` (a specialization), `inner2`, and `inner`, that the `Host` page's Nested Classes table lists `inner`,
`inner<int>`, then `inner2`. Tested by `CppEmitterGradualDisclosure_Emit_NestedSpecializations_FollowTheirPrimary`.

**Using Declarations table**: Verifies, with a synthetic class whose only members are a documented public, an
undocumented public, and a private using-declaration, that the type page has a `Using Declarations` heading followed by
a `Declaration`/`Description` table listing `using Base<T>::run;` with its summary and `using Base<T>::step;` with
the no-description placeholder, and not the private one. Tested by
`CppEmitterGradualDisclosure_Emit_UsingDeclarations_ListedInTable`.

**Every page is completed**: Emits the rich synthetic model (including a class without members, whose
page ends early) and the empty model (whose index page ends early) and verifies that every page writer
was completed. Tested by `CppEmitterGradualDisclosure_Emit_RichAndEmptyData_CompletesEveryPage`.

**Markdown-significant names render literally**: Emits a model with the specialization `Box<int>`,
the member `int *operator*(int *)`, the free functions `operator|(Flags, Flags)` and
`take(Box<int> *)`, the enum value `_None`, and a using-declaration containing a backtick, and
verifies that the headings are `Box\<int\>`, `operator\*(int \*)`, and `operator|(Flags, Flags)`
(the pipe is left for the table writer), the Returns paragraph is `int \*`, the Types link text is
`Box\<int\>`, the cells are `Box\<int\> \*`, `int \*`, and `\_None`, and the using-declaration
cell is a code span with a two-backtick fence. Tested by
`CppEmitterGradualDisclosure_Emit_MarkdownSignificantNames_EscapesHeadingsLinkTextAndCells`.

**Template base keeps its angle brackets**: Verifies that the page of the class template `Derived`
deriving from `Base<T>` has the heading `Derived\<T\>` and the paragraph
`**Inherits**: Base\<T\>`. Tested by
`CppEmitterGradualDisclosure_Emit_TemplateBase_InheritsShowsAngleBrackets`.

**Function doc sections**: Verifies the order of the summary, details, note, Parameters, Returns, Return Values,
Exceptions (with the linked exception type), and See Also on a free-function page. Tested by
`CppEmitterGradualDisclosure_Emit_FunctionWithDocSections_WritesExceptionsReturnValuesSeeAlsoAndLabeledBlocks`.

**Doc sections on every page kind**: Verifies the note, Exceptions heading, and see-also item on the class, method,
field, enum, alias, concept, and variable pages. Tested by
`CppEmitterGradualDisclosure_Emit_ClassFieldEnumAliasConceptVariableDocSections_Written`.

**Namespace comment**: Verifies the api.md description and the summary, details, and note under the namespace page
heading. Tested by `CppEmitterGradualDisclosure_Emit_NamespaceWithDoc_WritesDocOnNamespacePageAndApiIndex`.

**Undocumented namespace**: Verifies that the namespace page of a namespace without a comment goes from its heading
straight to its tables. Tested by
`CppEmitterGradualDisclosure_Emit_NamespaceWithoutDoc_WritesNoPlaceholderUnderHeading`.

**Global namespace page**: Verifies the heading, the unqualified signature comments of a function and a member, the
type link of a global class, and the api.md row. Tested by
`CppEmitterGradualDisclosure_Emit_GlobalNamespace_WritesGlobalNamespacePageWithUnqualifiedSignatures`.

**Namespace named global**: Verifies the separate `global` page with its qualified signature. Tested by
`CppEmitterGradualDisclosure_Emit_GlobalNamespaceAndNamespaceNamedGlobal_DoNotCollide`.

**Types resolved from the declaration's scope**: Verifies that, with a global `Widget` and a `Widget` in the
namespace named `global`, the parameter `Widget *` of `global::f` is `[Widget](Widget.md) \*` on its page and its
return type is `[Widget](global/Widget.md) \*` in the `global` namespace page's Functions table, while the
parameter `Widget` of the global `c_api` still links the global `Widget`. Regression test for the link to
`../global-namespace/Widget.md`. Tested by
`CppEmitterGradualDisclosure_Emit_NamespaceNamedGlobal_UnqualifiedTypeLinksEnclosingNamespaceType`.

**Landing text headings nest below the title**: Verifies that a library description starting at `#`, with a `#`
line inside a code fence, is written with its headings at levels 2 and 3, the fence unchanged, and a
`## Namespaces` heading before the namespace table, and that a description without headings is the same single
paragraph as before with no added heading. These scenarios are tested by
`CppEmitterGradualDisclosure_Emit_LandingTextWithHeadings_DemotedAndNamespacesHeadingAdded` and
`CppEmitterGradualDisclosure_Emit_PlainLandingText_UnchangedWithoutNamespacesHeading`.

**Namespace text from a Markdown file**: Verifies that a namespace's Markdown text is written on its namespace page
in place of its doc comment, right after the page heading with its `#` headings at level 2 and a code fence with a `#`
line unchanged, followed by the `## Types` section, and that its first prose paragraph is the namespace's description
on the api index page. This scenario is tested by
`CppEmitterGradualDisclosure_Emit_NamespaceFile_WrittenOnPageAndSummaryInIndex`.
