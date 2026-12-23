## CppEmitter

### Verification Approach

`CppEmitter` is unit-tested in `test/ApiMark.Cpp.Tests/CppEmitterTests.cs` without invoking
clang. Tests construct controlled namespace/type data and capture output with an
`InMemoryMarkdownWriterFactory`.

### Test Environment

No external services, network access, clang installation, or file system access are required.
Tests run with the standard xUnit.net test runner.

### Acceptance Criteria

- `CppEmitter.Emit` rejects a null factory.
- Gradual-disclosure dispatch produces multiple files.
- Single-file dispatch produces exactly one `api` file.
- File names come from the shared registry: illegal characters, template brackets, and reserved device names become
  legal forms once, and collisions are resolved up front.
- A concept with the same name as a function gets its own page after the function (kind order class, enum, alias,
  function, concept).
- A variable with the same name as a concept gets its own page after the concept (kind order class, enum, alias,
  function, concept, variable).
- `BuildClassDeclaration` renders non-final, final, and inherited class declarations correctly, with the class key
  as declared, each base with only the access and `virtual` written in the header and the ellipsis of a pack
  expansion, and a typedef-named record in the typedef form; `BuildEnumDeclaration` renders `enum`, the scoped
  keyword, and the fixed underlying type, and a typedef-named enumeration in the typedef form.
- `BuildClassSignature` writes the qualified-name comment, the `#include` (when known), the template header, and the
  declaration line in that order; `BuildEnumSignature` writes the comment, the `#include`, and the declaration line;
  `BuildEnumValueRow` writes an enumerator with its initializer as written, escaped; `BuildInlineNamespaceNote` names
  the enclosing namespace of an inline namespace (or the global namespace) and is `null` for other namespaces.
- `BuildVariableDeclaration` writes the storage class, `inline`, and `constexpr`, drops the top-level `const` a
  `constexpr` variable implies, binds a pointer to its name, and puts the name inside a function-pointer,
  member-pointer, or array declarator; `BuildTemplateHeader` writes `template <...>` (with a requires-clause on the
  same line), `template <>` for an explicit specialization, and nothing for a declaration that is not a template;
  `BuildTypeAliasDeclaration` writes `using Name = Type` with an alias template's header on the line before.
- `BuildFieldDeclaration` puts a field's name inside its function-pointer, member-pointer, array, or pointer-to-array
  declarator, keeps the `const` clang reports for a pointer field not marked `constexpr`, and appends a literal value;
  it writes the attributes and specifiers in one order, drops the `const` a `constexpr` member implies, and writes a
  bit-field's width.
- `BuildMethodSignature` puts each parameter name inside its function-pointer, member-function-pointer,
  array-reference, or array-pointer declarator, after a type whose template arguments hold a function pointer, and
  before a default value, and writes an unnamed parameter as its type alone.
- `BuildFunctionDeclaration` writes a member function template's header on its own line before the signature.
- `BuildMethodSignature` puts the name, parameters, and qualifiers of a function returning a function pointer,
  member-function pointer, array reference, or pointer to a function returning a function pointer inside the return
  type's declarator, keeps a plain or template return type in front, writes qualifiers after the parameter list,
  `static`/`virtual` first, then the explicit specifier as given, then `inline` and `constexpr` or `consteval`, the
  template arguments of an explicit specialization after the name, `this` before an explicit object parameter, a
  placeholder return type as given, and the trailing requires-clause, `override`/`final`, and
  `= 0`/`= delete`/`= default` last, a
  trailing-return declaration in the trailing form, and a constructor or conversion function without a return type;
  `BuildFunctionDeclaration` writes `template <>` before an explicit specialization and the requires-clause on the
  template header line, and declares a given
  (qualified) name inside the declarator, also when the member pointer's class has a parenthesized template argument
  such as `Box<(1 > 2)>`.
- `BuildParameterDeclarator` puts the ellipsis of a pack of function or array pointers before the name inside the
  group, and `BuildParameterTypeList` ends the parameter types of a variadic function with `...` and keeps the `this`
  of an explicit object parameter.
- `BuildVariableDeclaration` writes `template <>` before an explicit variable template specialization and the own
  parameters before a partial one; `OrderVariables` places each variable template specialization after its primary.
- Template headers show each parameter's declaration as written (`typename Name` without one), the display suffix
  marks packs with `...`, and the Template Parameters section lists named parameters with their `@tparam` text.
- `WriteCombinedMemberPage` emits one shared page for all overloads of a member name.
- `WriteCombinedMemberPage` rejects a `members` list containing fewer than two elements with `ArgumentException`.
- `GetIncludePath` returns a root-relative path when the source file is under a configured public root; returns the full
  normalized path when no root matches.
- `GetIncludePath` rejects a null `sourceFile` with `ArgumentNullException`.
- `WriteExternalTypesSection` writes an H2 "External Types" heading and a table row per entry when the set is non-empty;
  writes nothing when the set is empty.
- `WriteDocumentation` writes a declaration's documentation in one fixed order (summary or placeholder, details,
  labeled sections, example, template parameters, parameters, returns, return values, exceptions, see also): under
  headings in the heading layout, and as column-headed tables and `**Returns:**`/`**See also:**` lines without
  headings in the inline layout; a value-returning non-constructor function always gets a returns entry (its text,
  else its rendered type); exception and parameter types go through the layout's type renderer, values and names are
  escaped, empty descriptions get the placeholder, and see-also references that are C++ names are code spans; a
  missing comment writes only the placeholder, or nothing for a namespace layout.

### Test Scenarios

**Concept named like a function**: Verifies that a concept and a free function with one name each get a page, the
function keeping the plain name and the concept receiving `-2`. Tested by
`CppNames_ConceptSameNameAsFunction_IsSeparatedAfterFunction`.

**Registry-based file names**: Verifies that file names come from the shared registry: illegal characters are replaced
once, collisions are separated, and every link resolves. Tested by
`CppNames_ClassEnumAliasFunctionSameName_AreSeparatedInKindOrder`, `CppNames_CaseTwinClasses_SecondGetsSuffix`,
`CppNames_ReservedNames_AreNeverTaken`, `CppNames_TemplateAndDeviceNames_AreEscapedOnce`,
`CppNames_QualifiedNamespaceKey_IsOneEscapedSegment`, `CppNames_AngleTemplateAndLiteralBraceNames_AreDistinctPages`,
`CppEmitter_NestedTemplateInEscapedNamespace_LinkTargetEqualsWrittenPath`,
`CppEmitter_OverloadedFreeFunctions_ShareOnePageWithEveryOverload`,
`CppEmitter_ClassAndFunctionSameName_BothPagesWrittenAndLinked`,
`CppEmitter_CollisionModel_AllPagesUniqueLegalAndLinksResolve`, and `CppEmitter_CollisionModel_IsDeterministic`.

**Null factory rejection**: Verifies that passing null to `CppEmitter.Emit` throws
`ArgumentNullException` before any I/O occurs. Tested by
`CppEmitter_Emit_NullFactory_ThrowsArgumentNullException`.

**GradualDisclosure dispatch produces multiple files**: Verifies that requesting
`OutputFormat.GradualDisclosure` results in more than one writer being created. Tested by
`CppEmitter_Emit_GradualDisclosureFormat_ProducesMultipleFiles`.

**SingleFile dispatch produces exactly one api file**: Verifies that requesting
`OutputFormat.SingleFile` creates exactly one writer keyed as `api`. Tested by
`CppEmitter_Emit_SingleFileFormat_ProducesSingleApiFile`.

**Registry names are legal and unique**: Verified by `CppNames_*` and `CppEmitter_CollisionModel_*` tests.

**BuildClassDeclaration with final class**: Verifies that the `final` keyword is appended to the
class declaration when `CppClass.IsFinal` is true. Tested by
`CppEmitter_BuildClassDeclaration_FinalClass_AppendsFinalKeyword`.

**BuildClassDeclaration with base types**: Verifies that base class names are appended to
the class declaration line in the form `class X : public Base`. Tested by
`CppEmitter_BuildClassDeclaration_WithBaseTypes_AppendsInheritanceList`.

**BuildClassDeclaration non-final no-base**: Verifies that a non-final class with no base types
produces a declaration string containing only the class keyword and name. Tested by
`CppEmitter_BuildClassDeclaration_NonFinalNoBase_ReturnsJustClassName`.

**BuildClassDeclaration class key and unwritten access**: Verifies that a struct and a union show their class key and
that a base written without an access specifier is shown without one (`struct Crtp : Base<Crtp>`). Tested by
`CppEmitter_BuildClassDeclaration_StructWithUnwrittenAccess_OmitsAccess`.

**BuildClassDeclaration virtual and pack bases**: Verifies that a private base, a protected virtual base, and a pack
expansion are shown as written (`struct Mixed : private Point, protected virtual Widget, Bs...`). Tested by
`CppEmitter_BuildClassDeclaration_VirtualAndPackBases_RendersAsWritten`.

**BuildClassDeclaration typedef-named record**: Verifies that an unnamed record named by a typedef is shown as
`typedef struct { ... } point;`. Tested by `CppEmitter_BuildClassDeclaration_TypedefNamedRecord_WritesTypedefForm`.

**BuildClassSignature order**: Verifies that a class template's signature block is the qualified-name comment, the
`#include`, the template header with its defaults, and the declaration line, and leaves out the `#include` when the
header is unknown. Tested by `CppEmitter_BuildClassSignature_Template_IncludeThenHeaderThenDeclaration`.

**BuildEnumDeclaration forms**: Verifies `enum class Mode : unsigned char`, `enum Flags : unsigned`,
`enum struct Level`, `enum Color`, and `typedef enum { ... } mode_t;`. Tested by
`CppEmitter_BuildEnumDeclaration_ScopedWithUnderlyingType_ReturnsEnumClassLine`.

**BuildEnumSignature and values**: Verifies the enum signature block and that an enumerator with an initializer is
shown as `F1 = 1u \<\< 0` and one without as its name. Tested by
`CppEmitter_BuildEnumSignature_WithInitializers_WritesDeclarationAndValues`.

**BuildInlineNamespaceNote**: Verifies the note of a nested and a top-level inline namespace and no note for a
namespace that is not inline. Tested by `CppEmitter_BuildInlineNamespaceNote_InlineNamespace_NamesEnclosingNamespace`.

**Explicit object parameters**: Verifies that an explicit object parameter is written `this Self &&self` in the
signature of a member function template and of a plain member, and that the parameter-type list keeps `this`
(`this Self &&`, `this D, int`). Tested by `CppEmitter_BuildMethodSignature_ExplicitObjectParameter_WritesThis`.

**Requires-clauses**: Verifies that the requires-clause of a function, class, alias, and variable template is written
on the template header line, and that a trailing requires-clause follows the declarator, after a trailing return type
and before `= delete`. Tested by `CppEmitter_BuildFunctionDeclaration_RequiresClauses_WritesLeadingAndTrailing`.

**Explicit specializations**: Verifies `template <>` then `constexpr const int & max_of<int>(const int &a, const int
&b) noexcept`, the same with a namespace-qualified declared name, and no arguments when they are deduced. Tested by
`CppEmitter_BuildFunctionDeclaration_ExplicitSpecialization_WritesTemplateEmptyHeaderAndArguments`.

**Defaulted functions**: Verifies `Widget() = default`, `Widget(Widget &&) noexcept = default`, and
`auto operator<=>(const Widget &) const = default`. Tested by
`CppEmitter_BuildMethodSignature_Defaulted_AppendsEqualsDefault`.

**Function specifier order**: Verifies `static constexpr`, `static consteval` (not also `constexpr`),
`inline constexpr`, and `explicit constexpr` on a constructor. Tested by
`CppEmitter_BuildMethodSignature_Specifiers_WritesCanonicalOrder`.

**Placeholder return types**: Verifies that `auto`, `decltype(auto)`, and `const auto &` precede the name as given.
Tested by `CppEmitter_BuildMethodSignature_PlaceholderReturn_WrittenBeforeName`.

**Function attributes**: Verifies that `[[nodiscard]] [[deprecated("use g")]]` precede `static`. Tested by
`CppEmitter_BuildMethodSignature_Attributes_PrefixesAttributes`.

**Field specifiers and bit widths**: Verifies `static constexpr int max_value = 100;` (the implied `const` dropped),
`static inline int label;`, `mutable int cache;`, `unsigned int flags : 2 + 1;`, the order
`[[maybe_unused]] static thread_local inline constinit`, and `static constexpr auto value = V;`. Tested by
`CppEmitter_BuildFieldDeclaration_SpecifiersAndBitWidth_WritesAsDeclared`.

**Variable specifiers**: Verifies `constinit int counter = 0;` and `[[maybe_unused]] static thread_local inline int
g;`. Tested by `CppEmitter_BuildVariableDeclaration_ConstinitAndAttributes_Writes`.

**Class and enumeration attributes**: Verifies `struct [[deprecated("use New")]] Old` and
`enum class [[deprecated]] Mode`. Tested by `CppEmitter_BuildClassDeclaration_Attributes_FollowClassKey`. The typedef
form keeps them too (`typedef struct [[deprecated]] { ... } point_t;`, `typedef enum [[deprecated("use Mode")]] { ... }
mode_t;`). Tested by `CppEmitter_BuildClassDeclaration_TypedefNamedWithAttributes_KeepsAttributes`.

**Deprecation note**: Verifies `> **Deprecated:** use \<g\>` (the message escaped) after the summary,
`> **Deprecated**` without a message, and no note when the comment has a `@deprecated` section. Tested by
`CppEmitter_WriteDocumentation_Deprecated_WritesDeprecationNote`.

**Parameter directions**: Verifies a `Direction` column with `in, out` and an empty cell when an entry has a
direction, and no column otherwise. Tested by `CppEmitter_WriteDocumentation_ParameterDirections_AddsDirectionColumn`.

**Escaped see-also names**: Verifies that `std::vector\<int\>` is written as the code span `` `std::vector<int>` ``
and other escaped text as it is. Tested by `CppEmitter_WriteDocumentation_SeeAlsoEscapedName_WritesCodeSpan`.

The heading and inline layout tests also verify that two examples are written in order.

**WriteCombinedMemberPage for overloads**: Verifies that overloads of one member name are written
onto a single shared page. Tested by
`CppEmitter_WriteCombinedMemberPage_Overloads_ProducesSingleCombinedPage`.

**GetIncludePath returns relative path for matching root**: Verifies that a source file
residing under a configured public include root produces a root-relative, forward-slash
path. Tested by `CppEmitter_GetIncludePath_MatchingRoot_ReturnsRelativePath`.

**GetIncludePath rejects null source file**: Verifies that passing null to `GetIncludePath`
throws `ArgumentNullException` immediately, so callers that supply an invalid path receive a
clear error before any path processing is attempted. Tested by
`CppEmitter_GetIncludePath_NullSourceFile_ThrowsArgumentNullException`.

**GetIncludePath returns full path when no root matches**: Verifies that a source file not
under any configured root produces the full normalized path. Tested by
`CppEmitter_GetIncludePath_NoMatchingRoot_ReturnsFileName`.

**WriteCombinedMemberPage rejects too few members**: Verifies that a `members` list
containing only one element throws `ArgumentException`, enforcing the contract that a
combined page requires at least two members. Tested by
`CppEmitter_WriteCombinedMemberPage_TooFewMembers_ThrowsArgumentException`.

**WriteExternalTypesSection emits H2 heading with table rows**: Verifies that a non-empty
external-types set causes `WriteExternalTypesSection` to write an H2 "External Types" heading
and a table row for each entry containing the type name and namespace. Tested by
`CppEmitter_WriteExternalTypesSection_WithEntries_WritesExternalTypesSection`.

**WriteExternalTypesSection produces no output for empty set**: Verifies that an empty
external-types set causes `WriteExternalTypesSection` to write no headings and no tables.
Tested by `CppEmitter_WriteExternalTypesSection_EmptySet_WritesNothing`.

**BuildClassDeclaration final class with base types**: Verifies that a class marked both
`final` and with a public base type produces a declaration string containing both the `final`
keyword and the inheritance list in the correct order. Tested by
`CppEmitter_BuildClassDeclaration_FinalClassWithBaseTypes_AppendsFinalAndInheritance`.

**Variable named like a concept**: Verifies that a variable and a concept with one name each get a page, the
concept keeping the plain name and the variable receiving `-2`. Tested by
`CppNames_VariableSameNameAsConcept_IsSeparatedAfterConcept`.

**Variable declarations and template headers**: Verifies `extern int counter;`, `static long hits;`, and
`inline constexpr const char *name = "w";` from hand-built variables, and the template headers
`template <typename T, typename U>`, `template <>`, and the empty header. Tested by
`CppEmitter_BuildVariableDeclaration_QualifiersAndPointer_ReadAsWritten` and
`CppEmitter_BuildTemplateHeader_ParametersAndSpecialization_WritesHeader`.

**Constexpr reference keeps const**: Verifies that the `constexpr` references `const int &ref` and
`const int &&temp` keep their `const`, because it qualifies the referred-to object, not the variable.
Tested by `CppEmitter_BuildVariableDeclaration_ConstexprReference_KeepsConst`.

**Constexpr pointer groups drop the implied const**: Verifies that the `constexpr` types clang reports
as `void (*const)(int)`, `void (Widget::*const)(int) const`, and `const int (*const)[4]` are written
`constexpr void (*Callback)(int);`, `inline constexpr void (Widget::*Handler)(int) const;`, and
`constexpr const int (*Rows)[4];`, and that the reference `void (*const &)(int)` keeps its `const` as
`constexpr void (*const &Ref)(int);`. Regression test for the implied `const` being repeated inside
the declarator group. Tested by `CppEmitter_BuildVariableDeclaration_ConstexprPointerGroups_DropImpliedConst`.

**Name inserted into the declarator**: Verifies `extern void (*callback)(int);`,
`inline void (Widget::*handler)(int) const;`, `extern int (&arr)[4];`, and `extern int arr[4];` from
function-pointer, member-pointer, array-reference, and array types, and that `BuildDeclarator` writes
`int (*const fp)(int)`, `void (*(*fp)(int))(double)`, `const char *names[3]`, `void (*handlers[4])(int)`,
`void (*const grid[2][3])(int)`, and `std::unique_ptr<int[]> buffer`. Tested by
`CppEmitter_BuildVariableDeclaration_ParenthesizedAndArrayTypes_InsertsNameIntoDeclarator` and
`CppEmitter_BuildDeclarator_NestedAndQualifiedDeclarators_InsertsNameAtDeclaratorPosition`.

**Field declarations with declarators**: Verifies that `BuildFieldDeclaration` writes `void (*callback)(int);`,
`int values[4];`, `void (Target::*method)(int);`, `int Target::*member;`, `int (*table)[3];`,
`void (*const noop)(int) = nullptr;`, and `const int MaxCount = 42;` from hand-built fields. Regression test for
fields rendered as `Type name;`. Tested by `CppEmitter_BuildFieldDeclaration_DeclaratorTypes_InsertsNameIntoDeclarator`.

**Parameter declarators in signatures**: Verifies that `BuildMethodSignature` writes
`void on_change(void (*cb)(int), void (Widget::*handler)(int), int (&values)[4], int (*rows)[3], const char *name, box<void (*)(int)> callbacks, void (*)(double), int, void (*fallback)(int) = nullptr)`
from hand-built parameters, so names sit inside their declarators, a function pointer inside template arguments stays in
the type, unnamed parameters show their type alone, and a default value follows the declarator. Regression test for
parameters rendered as `Type name` (issue #137). Tested by
`CppEmitter_BuildMethodSignature_DeclaratorParameters_NameInsideDeclarator`.

**Function-pointer and array-reference returns**: Verifies that `BuildMethodSignature` writes
`void (*get_handler(int id))(int)`, `void (Target::*method())(int)`, `int (&row())[3]`,
`void (*(*factory(int kind))(double))(char)`, `std::function<void (int)> make()`, and `const char * name()`.
Regression test for `void (*)(int) get_handler(int id)` (issue #139). Tested by
`CppEmitter_BuildMethodSignature_DeclaratorReturnTypes_NameInsideReturnDeclarator`.

**Qualifiers and specifiers in grammar positions**: Verifies that `BuildMethodSignature` writes
`void (*get(int id) const noexcept)(int)`, `virtual void (*pick(int id) const)(int) = 0`,
`void (*pick(int id) const)(int) override final`, `void (*del(int id))(int) = delete`, `int (&row() &&)[3]`,
`static void (*shared(int x = 4))(int)`, and `int value() const final`. Tested by
`CppEmitter_BuildMethodSignature_QualifiersAndSpecifiers_WrittenInGrammarPositions`.

**Trailing return types**: Verifies that a trailing-return declaration is written as
`auto fetch(int id) const -> void (*)(int)` and `auto next(T x) -> decltype(x + 1)`. Tested by
`CppEmitter_BuildMethodSignature_TrailingReturn_WrittenInTrailingForm`.

**Standard string types written as declared**: Verifies that `auto make(const Char *s) -> std::basic_string<Char>`,
`std::basic_string<wchar_t> wide()`, and `void use(basic_string_view<Char> v)` keep their types, that the
parameter-type list of `use` is `basic_string_view<Char>`, and that a function returning the spelled-out
`std::basic_string<char, std::char_traits<char>, std::allocator<char>>` is written as `std::string name()`, through
`std::__cxx11::` as `std::string text()`, and unqualified as `string raw()`, while
`vendor::basic_string<char, char_traits<char>, allocator<char>>` is kept.
Regression test for the replacement of every `basic_string` by `string`, which gave `std::string<Char>` and
linked `basic_string_view<Char>` to an unrelated `string_view` alias, and for `vendor::basic_string` written as
`vendor::string`. Tested by
`CppEmitter_BuildMethodSignature_BasicStringTypes_WrittenAsDeclared`.

**Conversion functions and variadic constructors**: Verifies that a conversion function is written
`operator bool() const noexcept` and a variadic constructor with a default `Logger(int level = 0, ...)`, both
without a return type. Tested by `CppEmitter_BuildMethodSignature_ConversionFunction_OmitsReturnType`.

**Explicit specifiers**: Verifies that the explicit specifier is written before the declarator, after `virtual`:
`explicit Widget(int v)`, `explicit Widget(float) = delete`, `explicit(sizeof(int) == 4) operator long() const`,
`virtual explicit operator int() const`, and, through `BuildFunctionDeclaration`, `template <typename T>\nexplicit
Widget(T *p)` with the template header on its own line. Regression test for the explicit specifier, which was never
shown. Tested by `CppEmitter_BuildMethodSignature_ExplicitSpecifier_WrittenBeforeDeclarator`.

**Declared names inside the declarator**: Verifies that `BuildFunctionDeclaration` writes
`void (*probe::get_handler(int id))(int)`, `void probe::log(const char *fmt, int level = 0, ...)`, and
`template <typename T>\nT (*ns::make())(int)` for a given qualified name. Tested by
`CppEmitter_BuildFunctionDeclaration_DeclaredName_UsedInsideDeclarator`.

**Pack declarators**: Verifies that `BuildParameterDeclarator` writes `Ts (*...callbacks)(int)`,
`Ts (&...rows)[3]`, `Ts (*...)(int)` for an unnamed pack, and `Args &&... args`. Tested by
`CppEmitter_BuildParameterDeclarator_PackWithDeclarator_EllipsisBeforeName`.

**Parameter-type lists**: Verifies that `BuildParameterTypeList` writes `const char *, int, ...`, `...` for a
variadic function without parameters, `const std::string &, void (*)(int)`, and an empty string for no parameters.
Tested by `CppEmitter_BuildParameterTypeList_Variadic_EndsWithEllipsis`.

**Declarators inside template arguments left in the type**: Verifies that `BuildDeclarator` writes
`std::vector<void (*)(int)> callbacks`, `std::unique_ptr<FILE, int (*)(FILE *)> file`,
`std::map<int, void (*)()> handlers`, `box<int (*)[4]> rows`, and `box<box<void (&)(int)>> nested`, that a
declarator group after the template arguments still takes the name (`box<void (*)(int)> (*make)(int)`,
`void (*accept)(box<void (*)(int)>)`), that `BuildFieldDeclaration` writes `box<void (*)(int)> callbacks;`,
`box<int, int (*)(char *)> cleanup;`, and `box<int (*)[3]> rows;`, and that `BuildVariableDeclaration` writes
`extern box<void (*)(int)> g_callbacks;` and drops the implied `const` of a `constexpr` such variable from the front
of the type. Regression test for the name being placed inside a function pointer of a template argument. Tested by
`CppEmitter_BuildDeclarator_DeclaratorsInsideTemplateArguments_NameAfterType`,
`CppEmitter_BuildFieldDeclaration_DeclaratorTypes_InsertsNameIntoDeclarator`, and
`CppEmitter_BuildVariableDeclaration_DeclaratorsInsideTemplateArguments_NameAfterType`.

**Parenthesized template arguments in declarators**: Verifies that `BuildDeclarator` writes
`void (Box<(1 > 2)>::*mp)(int)`, `Box<(3 > 2)> (*make)(int)`, and `Box<(1 > 2)> box`, and that
`BuildFunctionDeclaration` writes `void (Box<(1 > 2)>::*probe::mp())(int)` for a function returning a member-function
pointer into `Box<(1 > 2)>`. Regression test for the parenthesis of the template argument hiding the member-pointer
group, which put the name after the whole type. Tested by
`CppEmitter_BuildDeclarator_ParenthesizedTemplateArgument_InsertsNameAtDeclaratorPosition`.

**Literal template arguments in declarators**: Verifies that `BuildDeclarator` writes `Box<'('> (*cb)(int)`,
`Box<')'> (*cb)(int)`, `Box<')'> (&row)[3]`, `Box<'<'> (*cb)(int)`, `Box<'>'> (*cb)(int)`, `Box<','> (*cb)(int)`,
`Str<"a)b"> (*cb)(int)`, `Str<","> (*cb)(int)`, `void (Box<'('>::*mp)(int)`, `Box<')'> arr[2]`, `Box<'['> arr[4]`,
`Box<'('> box`, and `decltype(')') c`. Regression test for a bracket or parenthesis inside a character or string
literal, which put the name after the whole type or misplaced the array bounds. Tested by
`CppEmitter_BuildDeclarator_LiteralTemplateArguments_NameInsideDeclaratorGroup`.

**Literal template arguments in signatures**: Verifies that `BuildMethodSignature` writes
`Box<'('> (*get(int id))(double)` and `Str<"a)b"> (*get(int id))(double)`, that `BuildFunctionDeclaration` writes
`Box<')'> (*probe::get(int id) const noexcept)(int)`, that a function with parameters of such types and defaults
holding literals is written
`void take(Box<')'> (*cb)(int), Box<'('> box = Box<'('>{}, const char *text = "a)b", const char *comma = ",", char close = ')')`,
and that `BuildParameterDeclarator` writes the pack `Box<'('> (*...cbs)(int)`. Regression test for the name written
after the whole return type. Tested by
`CppEmitter_BuildMethodSignature_LiteralTemplateArgumentReturn_NameInsideReturnDeclarator`.

**Comparison template arguments in declarators**: Verifies that `BuildDeclarator` puts the name before the bounds of the
arrays `Box<(1 > 2)>[2]`, `Box<(1 < 2)>[2]`, `Box<(a >> 1)>[2]`, `std::array<int, (3 > 2)>[2]`,
`Box<Inner<(1 > 2)>>[2]`, `TBox<int[N > 1 ? 1 : 2]>[2]`, `Box<1 < 2>[2]`, `IBox<1 << 2>[2]`, and `decltype(a < b)[2]`
(`Box<(1 > 2)> values[2]`); inside the group of `TBox<int[N < 2 ? 1 : 2]> (*)(int)`, `Box<1 < 2> (*)(int)`,
`void (TBox<int[N > 1 ? 1 : 2]>::*)(int)`, `Box<(1 > 2)> (*)(int)`, `Box<(1 < 2)> (*)(int)`, and `Box<(1 > 2)> (&)[2]`;
and after `_Atomic(void (*)(int))`, whose parentheses belong to the type specifier (`_Atomic(void (*)(int)) handler`, an
intentional change from the invalid `_Atomic(void (*handler)(int))`). Regression test for the single depth counter that
put the name after the whole array type, and for the unparenthesized `<` or bracketed `>` that hid a group. Tested by
`CppEmitter_BuildDeclarator_ComparisonTemplateArguments_NameAtDeclaratorPosition`.

**Comparison template-argument arrays in fields and variables**: Verifies that `BuildFieldDeclaration` writes
`Box<(1 > 2)> values[2];` and `BuildVariableDeclaration` writes `inline Box<1 < 2> values[2];`. Regression test for
`Box<(1 > 2)>[2] values;`. Tested by
`CppEmitter_BuildFieldDeclaration_ComparisonTemplateArgumentArrays_NameBeforeBounds`.

**Comparison template arguments in return declarators**: Verifies that `BuildFunctionDeclaration` writes
`Box<(1 > 2)> (&ns::f())[2]`, `Box<(1 > 2)> (*ns::f(int id))(int)`, and
`void (TBox<int[N > 1 ? 1 : 2]>::*ns::f())(int)`. Regression test for the bracketed `>` that hid the member-pointer
group. Tested by `CppEmitter_BuildFunctionDeclaration_ComparisonTemplateArgumentReturns_NameInsideReturnDeclarator`.

**Comparison parameters and defaults**: Verifies that `BuildMethodSignature` writes
`void f(Box<(1 > 2)> (*cb)(int), int x = (a < b))`. Tested by
`CppEmitter_BuildMethodSignature_ComparisonParametersAndDefaults_WrittenAsDeclared`.

**Specializations ordered after their primary**: Verifies that `OrderClasses` orders `alpha`, `traits`,
`traits<T *>`, `traits<int>`, `traits2`. Tested by `CppEmitter_OrderClasses_Specializations_FollowTheirPrimary`.

**Alias declarations**: Verifies `using callback_t = void (*)(int)` for a plain alias and
`template <typename T>` followed by `using vec_t = std::vector<T>` for an alias template. Tested by
`CppEmitter_BuildTypeAliasDeclaration_PlainAndTemplate_WritesUsingForm`.

**Nested enum named like a nested class**: Verifies that a nested enum and a nested class with one name get
pages in the class folder, the class keeping the plain name and the enum receiving `-2`. Tested by
`CppNames_NestedEnumSameNameAsNestedClass_IsSeparatedAfterClass`.

**Specialization page names**: Verifies that `pair<int, T>` and `pair<T *, U>` are the pages `lib/pair{int,T}`
and `lib/pair{T_,U}`, and that the known type `lib::pair` still links to the primary `lib/pair`. Tested by
`CppNames_ClassTemplateSpecializations_UseBracedArgumentsWithoutWhitespace`.

**Specialization template headers**: Verifies `template <>` for an explicit specialization, `template <typename T>`
for a partial one, and no parameter suffix. Tested by
`CppEmitter_BuildTemplateDeclaration_Specialization_WritesSpecializationHeader`.

**Template parameters as declared**: Verifies that `BuildTemplateHeader` writes
`template <class T, std::size_t N = 4, typename U, typename, typename... Ts>` and the display suffix is
`<T, N, U, Ts...>`, and that `WriteTemplateParametersSection` writes a `Template Parameters` heading and rows for
`T` (its `@tparam` text) and `N` (the placeholder) but nothing when no parameter is named. Tested by
`CppEmitter_BuildTemplateHeader_DeclaredParameters_ShownAsWritten` and
`CppEmitter_WriteTemplateParametersSection_NamedParameters_WritesTable`.

**Member template declaration**: Verifies that `BuildFunctionDeclaration` writes `template <typename T>` and `T as()`
on two lines for a member function template and `int get()` alone for a plain member. Tested by
`CppEmitter_BuildFunctionDeclaration_MemberTemplate_WritesHeaderLine`.

**Variable template specialization declarations**: Verifies `template <>` followed by `constexpr int size_v<int> = 4;`
and `template <typename T>` followed by `constexpr int size_v<T*> = 8;`. Tested by
`CppEmitter_BuildVariableDeclaration_Specialization_WritesEmptyTemplateHeader`.

**Variable specializations ordered after their primary**: Verifies that `OrderVariables` orders `alpha`, `size_v`,
`size_v<T*>`, `size_v<int>`, `size_v2`. Tested by `CppEmitter_OrderVariables_Specializations_FollowTheirPrimary`.

**Combined member page headings are escaped**: Verifies that a combined page for two overloads of
`_M_get` taking `int *` and `Box<int> &` has the H1 `\_M_get` and the H2 headings
`\_M_get(int \*) (Method)` and `\_M_get(Box\<int\> &) (Method)`. Tested by
`CppEmitter_WriteCombinedMemberPage_MarkdownSignificantSignatures_EscapesHeadings`.

**Qualifier-only overloads have distinct headings**: Verifies that a combined page for four overloads of `subset`
with the qualifiers `&`, `const &`, `&& noexcept`, and `const && noexcept(true)` has the H2 headings
`subset() & (Method)`, `subset() const & (Method)`, `subset() && (Method)`, and `subset() const && (Method)`,
without the exception specification. Regression test for the identical `subset() (Method)` headings. Tested by
`CppEmitter_WriteCombinedMemberPage_QualifierOnlyOverloads_HeadingsShowQualifiers`.

**External Types cells are escaped**: Verifies that the External Types rows for `_Impl` in
`__detail` and `Holder<T>` in `acme` are `\_Impl` / `\_\_detail` and `Holder\<T\>` / `acme`. Tested by
`CppEmitter_WriteExternalTypesSection_UnderscoredOrTemplateType_EscapesCells`.

**Heading layout order**: Verifies the full sequence of operations for a comment that fills every slot, with every
table and reference section under a level-2 heading. Tested by
`CppEmitter_WriteDocumentation_HeadingLayout_WritesSectionsInOrder`.

**Inline layout without headings**: Verifies the same content and order without headings, with escaped types,
`Template Parameter`/`Return Value`/`Exception` column headers, and one-line returns and see-also entries. Tested by
`CppEmitter_WriteDocumentation_InlineLayout_WritesLabelsWithoutHeadings`.

**Returns without text**: Verifies that a value-returning function without `@return` shows its rendered type and
that a `void` function and a constructor get no returns entry. Tested by
`CppEmitter_WriteDocumentation_ReturnsWithoutText_WritesRenderedTypeOnlyForValueReturningFunctions`.

**See-also names**: Verifies qualified names with parameters, comma-separated names, a destructor, Doxygen's `#`
member separator, and prose (`see f()`). Tested by `CppEmitter_WriteDocumentation_SeeAlsoNames_RenderedAsCodeSpans`.

**See-also template and operator names**: Verifies that `std::vector<int>`,
`std::map<std::string, std::vector<int>>` (one name despite its comma), `operator<<`, `operator()`, `operator[]`,
`operator,`, `operator bool`, `operator const char *`, `operator new[]`, `operator""_km`,
`ns::Widget::operator==(const Widget&) const`, `Box<int, char>::get(int, char) const &&`, and
`f(void (*)(int)) noexcept` are code spans, and that `a < b`, `see f()`, `operator bool is used`, the unclosed
`std::vector<int`, and `the *guide*` stay prose. Regression test for the list split at every comma and operator and
template names written as prose. Tested by
`CppEmitter_WriteDocumentation_SeeAlsoTemplateAndOperatorNames_RenderedAsCodeSpans`.

**Missing comment**: Verifies the placeholder-only output and the empty output of a namespace layout. Tested by
`CppEmitter_WriteDocumentation_NullDoc_WritesPlaceholderOnly`.

**Exception types rendered**: Verifies that exception types go through the type renderer while return values are
escaped and empty descriptions get the placeholder. Tested by
`CppEmitter_WriteDocumentation_ExceptionTypes_UseTypeRenderer`.

**Namespace description from a Markdown file**: Verifies that `GetNamespaceDescription` gives the first prose paragraph
of a namespace's Markdown file, the summary of its doc comment when it has no file, and the placeholder for a file
without prose. This scenario is tested by `CppEmitter_GetNamespaceDescription_FileOrDocComment_UsesFileSummaryFirst`.
