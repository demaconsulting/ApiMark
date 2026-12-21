## Clang

### Verification Approach

Clang is verified in ApiMark through integration tests in `test/ApiMark.Cpp.Tests/` that exercise
the header-parsing capabilities used by `ApiMark.Cpp`. The verification focus is the subset of
capabilities the product depends on: discovering a clang executable on the host system, producing a
parseable JSON AST from C++ header files, including per-declaration source file provenance,
exposing structured Doxygen doc comment nodes, and providing sufficient type and member metadata for
documentation generation. Evidence is collected from automated integration tests that compare
generated documentation behavior against representative fixture headers.

### Test Scenarios

**Header files parse and produce an API entrypoint**: Verifies that clang can be discovered,
invoked with the required flags, and that the resulting JSON AST is parsed successfully to produce
the top-level `api.md` entrypoint file. Tested by
`CppGenerator_Generate_ValidHeaders_CreatesApiEntrypoint`.

**Declaration provenance identifies public API declarations**: Verifies that the source file path exposed by clang in
the JSON AST is sufficient for ClangAstParser to distinguish declarations defined in the public include roots from
system and third-party declarations. Tested by `CppGenerator_Generate_ValidHeaders_CreatesTypePageForSampleClass`.

**Type and member metadata is complete enough for documentation generation**: Verifies that clang
exposes the names, types, parameters, and access specifiers needed for ClangAstParser to produce
accurate type pages, member detail pages, and function signatures. Tested by
`CppGenerator_Generate_ValidHeaders_CreatesTypePageForSampleClass`,
`CppGenerator_Generate_ValidHeaders_CreatesEnumPage`, and
`CppGenerator_Generate_TemplateClass_CreatesTypePage`.

**Declaration heads are reported as written**: Verifies that clang reports the class key of each record, the type,
written access, `virtual`, and pack expansion of each base, the scoped keyword and fixed underlying type of each
enumeration, an enumerator initializer whose range covers it exactly (whether clang wraps it in a `ConstantExpr` or an
`ImplicitCastExpr`), and whether a namespace is inline. Tested by
`ClangAstParser_Parse_ClassKeysAndBases_ReturnsWrittenAccessVirtualAndPack`,
`ClangAstParser_Parse_EnumDeclaration_ReturnsScopedKeywordUnderlyingTypeAndInitializers`, and
`ClangAstParser_Parse_InlineNamespace_MarkedInline`.

**Function declaration details are reported**: Verifies that clang marks explicit object parameters, reports
`= default` and `= delete` as written, reports a requires-clause as an expression child whose range covers the
constraint, marks the template parameters of an abbreviated function template implicit, lists the template arguments
of a function template's explicit specialization, and reports the source span from a function's first decl-specifier
(or `template <>`) to its name, from which the specifiers and a placeholder return type are read the same in clang 18
and 22. Tested by `ClangAstParser_Parse_ExplicitObjectParameter_MarksParameter`,
`ClangAstParser_Parse_RequiresClauses_ReturnsLeadingAndTrailingAsWritten`,
`ClangAstParser_Parse_AbbreviatedFunctionTemplate_OmitsImplicitTemplateParameters`,
`ClangAstParser_Parse_FunctionTemplateSpecialization_ReturnsTemplateArguments`,
`ClangAstParser_Parse_DefaultedFunctions_MarkedDefaulted`, `ClangAstParser_Parse_DeducedReturnTypes_ReturnedAsDeclared`,
`ClangAstParser_Parse_FunctionSpecifiers_ReturnsWrittenSpecifiersOnly`, and
`ClangAstParser_Parse_FunctionHeadsWithAttributesAndMacros_ReadAsWritten`.

**Variable, data member, and attribute details are reported**: Verifies that clang reports the storage class,
`constexpr`, thread storage, `mutable`, and bit-field width of variables and data members, the source span before
their name from which `inline`, `constexpr`, and a placeholder type are read, the attribute nodes with the
`deprecated` message and ranges that cover each attribute as written, the `constinit` attribute, and literal ranges
from which a value is read as written, the same in clang 18 and 22. Tested by
`ClangAstParser_Parse_DeclarationSpecifiers_ReturnsWrittenSpecifiersOnly`,
`ClangAstParser_Parse_Attributes_ReturnsSpellingsAndDeprecationMessage`, and
`ClangAstParser_Parse_LiteralValues_ReadAsWritten`.

**Doc comment directions, examples, and links are reported**: Verifies that clang reports the explicit direction of a
`@param[dir]`, each `@code` block as its own verbatim block, and the lines after a `\link` as verbatim lines, the
same in clang 18 and 22. Tested by `ClangAstParser_Parse_ParamDirections_Returned`,
`ClangAstParser_Parse_MultipleCodeBlocks_ReturnsEachInOrder`, and
`ClangAstParser_Parse_LinkCommand_RendersTextAndTarget`.

**Doxygen doc comments are accessible on parsed declarations**: Verifies that structured Doxygen comment data is
available on parsed declarations so ClangAstParser can render `@brief` descriptions as paragraphs in the output, that
block commands such as `@throws` carry their exception type (as a command argument in clang 22, as text in clang 18),
and that a namespace carries its comment, while plain `//` and `/* */` comments, which clang attaches only with
`-fparse-all-comments` (not passed), carry none. Tested by
`CppGenerator_Generate_TypeWithDocComment_WritesSummaryToParagraph`,
`ClangAstParser_Parse_ThrowsAndException_ReturnsExceptions`,
`ClangAstParser_Parse_NamespaceDocComment_SetsNamespaceDoc`, and `ClangAstParser_Parse_PlainComments_NotDocumentation`.

**Declaration source ranges locate the concept text**: Verifies that the byte offsets and token
lengths clang reports for a concept's name and source range, including the macro expansion location,
let ClangAstParser recover the template header and constraint expression exactly as written. Tested by
`ClangAstParser_Parse_ConceptFixture_RecordsTemplateHeaderAsWritten`,
`ClangAstParser_Parse_ConceptFixture_RecordsConstraintAsWritten`, and
`ClangAstParser_Parse_ConceptFixture_KeepsMacroInvocationInConstraint`.

**Target selection parses target-specific headers**: Verifies that clang, given `--target=arm-none-eabi`,
parses a header that calls the ARM builtin `__builtin_arm_dsb` without errors. Tested by
`ClangAstParser_Parse_TargetClangArgument_ParsesTargetSpecificHeader` (skipped when the clang build has no ARM
target).

**Macro expansion locations attribute declarations to the macro use**: Verifies that clang reports the
spelling and expansion locations of macro-produced declarations, and prints a location's file only when it
changes, so ClangAstParser attributes a class declared through a test-framework macro to the header that
uses the macro and still finds the plain class written after the macro uses. Tested by
`ClangAstParser_Parse_MacroTestClass_AttributesClassToUseSiteHeader` and
`ClangAstParser_Parse_DeclarationAfterMacroUse_ReturnsDeclaration`.

**Parse options are forwarded to clang**: Verifies that include paths and parse options provided
through CppGeneratorOptions are accepted and applied during clang invocation so headers that depend
on other include directories resolve correctly. Tested by
`CppGenerator_Generate_ValidHeaders_CreatesApiEntrypoint`.

**Declaration source ranges cover template parameters as written**: Verifies that the `range` clang reports
for each template parameter covers it exactly as written, default included, so ClangAstParser reads
`Integral I = int` and `template <typename> class C = Box`. Tested by
`ClangAstParser_Parse_TemplateParameters_RecordedAsWritten`.

**Macro argument expansion marks user-chosen names**: Verifies that clang marks a macro-produced name taken
from a macro argument with `isMacroArgExpansion` and reports the spelling file of a name written in the macro
body, so ClangAstParser omits the framework guard declared next to a user's method and keeps argument,
pasted, and the names of a macro without arguments. Tested by `ClangAstParser_Parse_MacroFrameworkGuardMethod_IsOmitted`
and `ClangAstParser_Parse_MacroArgumentPastedAndFixedOnlyNames_AreKept`.

**Calling conventions are spelled as type attributes**: Verifies that clang spells the `__cdecl`, `__stdcall`,
`__fastcall`, `__vectorcall`, `__thiscall`, and `__attribute__((cdecl))` conventions of the calling-convention
fixture as trailing type attributes that ClangAstParser can remove, and that the fixture parses without errors on
targets that do not support every convention. Tested by
`ClangAstParser_Parse_CallingConventionFunctions_ReturnTypeWithoutConvention`,
`ClangAstParser_Parse_CallingConventionMethods_ReturnTypeWithoutConvention`, and
`ClangAstParser_Parse_CallingConventionPointerTypes_OmitConvention`.

**Redeclarations reference their previous declaration**: Verifies that clang's `previousDecl` links each
redeclaration of the redeclaration fixture (a function, a variable, an opaque enum, a `typedef`, and a function
template) to the declaration before it, so ClangAstParser returns each entity once. Tested by
`ClangAstParser_Parse_RedeclaredFunction_ReturnedOnceWithLaterNamesAndDoc`,
`ClangAstParser_Parse_RedeclaredVariableEnumAndTypedef_ReturnedOnce`, and
`ClangAstParser_Parse_RedeclaredFunctionTemplate_ReturnedOnce`.

**Typedefs reference the unnamed record they declare**: Verifies that clang links each `typedef struct { ... } name;`
of the typedef-record fixture to its unnamed record or enum (`ownedTagDecl` in clang 18, `decl` with `isTagOwned`
in clang 22), so ClangAstParser documents the record under the typedef name. Tested by
`ClangAstParser_Parse_TypedefNamedRecords_ReturnedAsNamedClassesAndEnum`.

**Using-declaration shadows reference the base declaration**: Verifies that clang's `target` on each using shadow of
the using-declaration fixture names the base type or base constructor, with or without a copy of it in `inner`, so
ClangAstParser documents the base types and inherited constructors of the derived class. Tested by
`ClangAstParser_Parse_TypeUsingDeclarations_ReturnedAsClassAliases` and
`ClangAstParser_Parse_InheritingConstructors_ListedOnDerivedWithBaseAccess`.

**Dependent using-declarations have exact source ranges**: Verifies that the `range` of each unresolved
using-declaration covers it as written up to the name, so ClangAstParser shows `using DependentBase<T>::run;`.
Tested by `ClangAstParser_Parse_DependentUsingDeclarations_ReturnedAsWritten`.

**Character and string template arguments are spelled as literals**: Verifies that clang spells the character
template arguments of the literal fixture (`'('`, `')'`, `'<'`, `'>'`, `','`, `'\''`, `'\\'`, and `L`, `u`, `U`, and
`u8` prefixed ones) and the C++20 string template arguments (`"a)b"`, `"x\"(y"`, `","`) in each function type as
balanced, escaped literals, so ClangAstParser splits each return type and parameter list at the declarator's own
parentheses. Tested by `ClangAstParser_Parse_LiteralTemplateArgumentReturns_ReturnTypeIsAbstractDeclarator` and
`ClangAstParser_Parse_StringTemplateArgumentReturns_ReturnTypeIsAbstractDeclarator`.

**Expression template arguments are spelled as written**: Verifies that clang spells the template arguments of the
comparison fixture as written in the header: `ComparisonBox<(1 > 2)>[2]` and `ComparisonPairBox<int, (3 > 2)>[2]` with
the `>` comparison in its parentheses, `ComparisonBox<1 < 2>[2]`, `ComparisonNumberBox<1 << 2>[2]`, and
`ComparisonBox<comparison_low <= comparison_high>[2]` without parentheses and with spaces around the operator,
`ComparisonTypeBox<int[N > 1 ? 1 : 2]>[2]` with the comparison inside the dependent array bound, and
`ComparisonTypeBox<ComparisonBox<(1 > 2)>>[2]` with no space before each `<` and nested lists closed by `>>`; and that
the function types built from them split at the declarator's own parentheses. Tested by
`ClangAstParser_Parse_ComparisonTemplateArgumentTypes_SpelledAsWritten` and
`ClangAstParser_Parse_ComparisonTemplateArgumentReturns_ReturnTypeIsAbstractDeclarator`.
