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
- `BuildClassDeclaration` renders non-final, final, and inherited class declarations correctly.
- `BuildVariableDeclaration` writes the storage class, `inline`, and `constexpr`, drops the top-level `const` a
  `constexpr` variable implies, binds a pointer to its name, and puts the name inside a function-pointer,
  member-pointer, or array declarator; `BuildTemplateHeader` writes `template <...>`,
  `template <>` for an explicit specialization, and nothing for a declaration that is not a template;
  `BuildTypeAliasDeclaration` writes `using Name = Type` with an alias template's header on the line before.
- `BuildFieldDeclaration` puts a field's name inside its function-pointer, member-pointer, array, or pointer-to-array
  declarator, keeps the `const` clang reports for a `constexpr` pointer field, and appends a literal value.
- `BuildMethodSignature` puts each parameter name inside its function-pointer, member-function-pointer,
  array-reference, or array-pointer declarator, after a type whose template arguments hold a function pointer, and
  before a default value, and writes an unnamed parameter as its type alone.
- `BuildFunctionDeclaration` writes a member function template's header on its own line before the signature.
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
