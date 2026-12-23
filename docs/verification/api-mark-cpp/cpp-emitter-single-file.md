## CppEmitterSingleFile

### Verification Approach

`CppEmitterSingleFile` is unit-tested in
`test/ApiMark.Cpp.Tests/CppEmitterSingleFileTests.cs` using synthetic namespace data and an
`InMemoryMarkdownWriterFactory` to capture the single output document.

### Test Environment

No external services, network access, clang installation, or file system access are required.
Tests run with the standard xUnit.net test runner.

### Acceptance Criteria

- `CppEmitterSingleFile.Emit` creates exactly one writer keyed as `("", "api")`.
- The api file contains the library-name heading and namespace headings.
- The api file emits class, free-function, enum, namespace-level type-alias, concept, and variable sections when
  present.
- Class-scoped type aliases and public nested enums appear as H{depth+3} sub-entries within their owning class section.
- Member headings respect non-default heading-depth offsets.
- A field signature line appends `= <value>` when `CppField.Value` is populated, and omits
  it otherwise.
- A field signature line puts the field name inside a function-pointer declarator and before array bounds, also with
  compact members.
- A free function or method signature puts each parameter name inside its function-pointer, array-reference, or
  member-function-pointer declarator, also with compact members.
- A member function template's section shows its template header before the signature and a Template Parameter table.
- A free-function section shows its default arguments and the C-style variadic ellipsis, a function-pointer return
  type with the qualified name and parameters inside the declarator, and a method's qualifiers inside its return
  declarator, also with compact members; headings of variadic functions end their parameter types with `...`.
- Every section (namespace, class, member, free function, enum, alias, concept, variable) writes the full
  documentation of its declaration with the shared writer, without headings: a free function gets its `**Returns:**`
  line, a member its details, labeled sections, returns, return values, exceptions, and see-also line, also as a
  compact entry, and a namespace's comment is written under its heading without a placeholder.
- The global namespace section is headed `(global namespace)` with unqualified signatures, and a namespace named
  `global` keeps its own section and qualifier.

### Test Scenarios

**Free-function defaults and variadic ellipsis**: Verifies that the section of a variadic free function with a
default shows `void testlib::log(const char *fmt, int level = 0, ...)`. Regression test for single-file free functions
without defaults or `...` (issue #139). Tested by
`CppEmitterSingleFile_Emit_FreeFunctionDefaultsAndVariadic_ShownInSignature`.

**Function-pointer return**: Verifies that the section of a free function returning `void (*)(int)` shows
`void (*testlib::get_handler(int id))(int)`, and that a method's Returns paragraph shows `void (*)(int)`. Regression
test for `void (*)(int) testlib::get_handler(int id)` (issue #139). Tested by
`CppEmitterSingleFile_Emit_FunctionPointerReturn_NameInsideReturnDeclarator`.

**Compact qualified methods**: Verifies that with `EmitConfig.CompactMembers` the entry of a `const noexcept` method
returning `void (*)(int)` shows `void (*get(int id) const noexcept)(int)` and a variadic `const` method
`void Log(const char *format, ...) const`. Tested by
`CppEmitterSingleFile_Emit_CompactMembers_QualifiedMethod_ShowsQualifiersAndDeclaratorReturn`.

**Variadic headings**: Verifies that the headings of a variadic free function and method are
`log(const char *, int, ...)` and `Log(const char *, ...)`. Tested by
`CppEmitterSingleFile_Emit_VariadicFunction_HeadingListsEllipsis`.

**Function-pointer field declarator**: Verifies that the member section of a field typed `void (*)(int)` shows
`void (*callback)(int);`. Regression test for fields rendered as `Type name;`. Tested by
`CppEmitterSingleFile_Emit_FunctionPointerField_NameInsideDeclarator`.

**Compact array field declarator**: Verifies that with `EmitConfig.CompactMembers` the entry of a field typed
`int[4]` shows `int values[4];`. Tested by `CppEmitterSingleFile_Emit_CompactMembers_ArrayField_NameBeforeBounds`.

**Function-pointer parameter declarator**: Verifies that the section of a free function taking a `void (*)(int)`
parameter shows `void testlib::on_change(void (*cb)(int))`. Regression test for parameters rendered as `Type name`
(issue #137). Tested by `CppEmitterSingleFile_Emit_FunctionPointerParameter_NameInsideDeclarator`.

**Compact parameter declarators**: Verifies that with `EmitConfig.CompactMembers` the entry of a method taking
`int (&)[4]` and `void (testlib::Holder::*)(int)` parameters shows
`void fill(int (&values)[4], void (testlib::Holder::*handler)(int))`. Tested by
`CppEmitterSingleFile_Emit_CompactMembers_DeclaratorParameters_NameInsideDeclarator`.

**Emit concept section**: Verifies that a namespace-level concept is rendered as an H3 section with its
declaration and summary. Tested by `CppEmitterSingleFile_Emit_Concept_ContainsConceptSection`.

**Emit class section**: Verifies that class data is rendered into a dedicated class section.
Tested by `CppEmitterSingleFile_Emit_ClassData_ContainsClassSection`.

**Class section declaration line**: Verifies that a class template's section shows its qualified name with the template
parameters, the `#include`, the template header, and the declaration line with `final` and the bases, the same text as
its gradual type page. Tested by `CppEmitterSingleFile_Emit_ClassSection_ShowsDeclarationLine`.

**Nested class qualified with its enclosing class**: Verifies that a nested struct's section names it
`testlib::v1::Array::Node` and never as a namespace member. Tested by
`CppEmitterSingleFile_Emit_NestedClass_QualifiesWithEnclosingClass`.

**Enum section signature**: Verifies that an enum section shows the qualified name, the `#include`, and
`enum class Mode : unsigned char`, and the values `Off` and `On = 0x10`. Tested by
`CppEmitterSingleFile_Emit_EnumSection_ShowsSignature`.

**Inline namespace note**: Verifies that the heading of an inline namespace is directly followed by the inline-namespace
note. Tested by `CppEmitterSingleFile_Emit_InlineNamespace_WritesInlineNote`.

**Emit free-function section**: Verifies that namespace free functions are rendered into the
single-file output. Tested by
`CppEmitterSingleFile_Emit_FreeFunction_ContainsFreeFunctionSection`.

**Emit enum section**: Verifies that enum declarations are rendered into the single-file
output. Tested by `CppEmitterSingleFile_Emit_Enum_ContainsEnumSection`.

**Emit type alias section**: Verifies that namespace-level type alias declarations are
rendered into the single-file output with an H3 heading containing the alias name and a
fenced code block containing the `using` declaration and underlying type. Tested by
`CppEmitterSingleFile_Emit_TypeAlias_ContainsTypeAliasSection`.

**Emit class-scoped type alias sub-entry**: Verifies that a class-scoped `using` type alias
declaration appears as an H{depth+3} sub-entry below the owning class section, with a
signature block containing the `using` declaration and underlying type. Tested by
`CppEmitterSingleFile_Emit_ClassScopedTypeAlias_ContainsAliasSubEntry`.

**Heading depth offset**: Verifies that all heading levels — library, namespace, class, and
member — shift when a non-default heading depth is configured. Tested by
`CppEmitterSingleFile_Emit_NonDefaultHeadingDepth_OffsetsHeadings`.

**Creates exactly one writer keyed as api**: Verifies that the single-file emitter creates
exactly one Markdown writer keyed as `api` at the output root. Tested by
`CppEmitterSingleFile_Emit_MinimalData_CreatesExactlyOneWriter` and
`CppEmitterSingleFile_Emit_MinimalData_CreatesApiFileOnly`.

**Library name heading**: Verifies that the generated `api.md` contains the configured library name
as a top-level heading. Tested by
`CppEmitterSingleFile_Emit_MinimalData_ApiFileContainsLibraryNameHeading`.

**Namespace heading**: Verifies that the generated `api.md` contains a namespace section heading for
each documented namespace. Tested by
`CppEmitterSingleFile_Emit_MinimalData_ApiFileContainsNamespaceHeading`.

**Field with literal value appends `= <value>`**: Verifies that a field member section's
signature line appends `= <value>` when `CppField.Value` is populated (a
`constexpr`/literal-initialized constant). Tested by
`CppEmitterSingleFile_Emit_FieldWithLiteralValue_SignatureContainsValue`.

**Field without value omits the equals sign**: Verifies that a field member section's
signature line contains no `=` when `CppField.Value` is `null`. Tested by
`CppEmitterSingleFile_Emit_FieldWithoutValue_SignatureContainsNoEquals`.

**Custom title replaces the top heading**: Verifies that `EmitConfig.Title` is written as the
H1 top heading and that no heading contains the default `API Reference` text. Tested by
`CppEmitterSingleFile_Emit_CustomTitle_UsesTitleHeading`.

**Omitted title promotes every heading**: Verifies, at depth 1 (lowest boundary) and depth 3,
that with `EmitConfig.OmitTitle` no title is written, the first heading is the namespace at the
configured depth, the class is one level below it, and the member two levels below it. Tested
by `CppEmitterSingleFile_Emit_OmitTitle_FirstHeadingIsNamespaceAtDepth`.

**Compact members turn members into anchored entries**: Verifies that with
`EmitConfig.CompactMembers` the class stays an H3 heading, no heading is deeper than H3, and the
member is written as an entry anchored with the id of its `GetValue()` heading. Tested by
`CppEmitterSingleFile_Emit_CompactMembers_MembersAreAnchoredEntries`.

**Repeated member names get numbered anchors**: Verifies that `get()` in two classes is written
with the anchors `get` and `get-1`. Tested by
`CppEmitterSingleFile_Emit_CompactMembersRepeatedNames_GetNumberedAnchors`.

**Member named like a later type gets a unique anchor**: Verifies that the member `beta()` of a
class `Alpha` is anchored `beta-1`, because the later type heading `Beta` has the id `beta`, so
no id of the page repeats. Tested by
`CppEmitterSingleFile_Emit_CompactMemberNamedLikeLaterType_AllIdsUnique`.

**Pointer and operator members render literally**: Verifies that a class with the members
`set(const char *)` (a parameter type as clang spells it) and `operator*(int)` is written with
the entries `<a id="setconst-char-"></a>**set(const char \*)**` and
`<a id="operatorint"></a>**operator\*(int)**`: each asterisk is escaped so the bold text is not
broken, and the ids are those of the default member headings. Tested by
`CppEmitterSingleFile_Emit_CompactMembersPointerAndOperator_EscapesEntryText`.

**Concepts stay headings with compact members**: Verifies that with `EmitConfig.CompactMembers`
a namespace-level concept is still an H3 heading followed by its declaration and summary, and no
anchored entry is written, because a concept is a type-level section. Tested by
`CppEmitterSingleFile_Emit_CompactMembersConcept_StaysTypeHeadingWithDeclaration`.

**Default output has no anchors**: Verifies that without compact members the member is an H4
heading and no paragraph contains an explicit anchor. Tested by
`CppEmitterSingleFile_Emit_DefaultConfig_NoAnchorsEmitted`.

**Compact level deeper than H6 is rejected before opening**: Verifies that with
`EmitConfig.CompactMembers` and `HeadingDepth` 5, or 6 with `OmitTitle` (a type level of H7),
`Emit` throws `ArgumentOutOfRangeException` and the factory has created no writer, so no
`api.md` writer is opened and left undisposed. Tested by
`CppEmitterSingleFile_Emit_CompactMembersMemberLevelAboveH6_ThrowsWithoutOpeningWriter`.

**Emit variable section**: Verifies that a namespace-scope variable template is rendered as an H3 section
whose declaration is `template <typename T>` followed by `inline constexpr T pi;`, with its summary. Tested by
`CppEmitterSingleFile_Emit_Variable_ContainsVariableSection`.

**Variables stay headings with compact members**: Verifies that with `EmitConfig.CompactMembers` the
variable template `pi` and the `constexpr` function pointer `Callback` are still H3 headings, no
heading is deeper than H3, their declarations are `inline constexpr T pi;` (after its template header)
and `constexpr void (*Callback)(int);`, and no anchored entry is written. Tested by
`CppEmitterSingleFile_Emit_CompactMembersVariables_StayTypeHeadingsWithDeclarations`.

**Emit nested enum sub-entry**: Verifies that the nested enum `Mode` of `Runner` is an H4 heading with its
summary and a values table. Tested by `CppEmitterSingleFile_Emit_NestedEnum_ContainsEnumSubEntry`.

**Member function template section**: Verifies, with a synthetic model, that the section of the member template `as`
has the signature `// testlib::Holder::as`, `template <typename T>`, `T as()` and a `Template Parameter` table that
lists `T` with `The target type.`. Tested by
`CppEmitterSingleFile_Emit_MemberFunctionTemplate_ShowsHeaderAndTemplateParameters`.

**Using Declarations section**: Verifies, with a synthetic class with a documented public, an undocumented public, and
a private using-declaration, that the class section has an H4 `Using Declarations` heading followed by a
`Declaration`/`Description` table listing the two public declarations with the summary and the no-description
placeholder, and not the private one. Tested by `CppEmitterSingleFile_Emit_UsingDeclarations_ListedInSection`.

**The api.md page is completed**: Emits the synthetic model with and without compact members and verifies
that the single `api.md` writer was completed. Tested by
`CppEmitterSingleFile_Emit_ValidModel_CompletesPage`.

**The page starts with the duplicate-heading directive**: Emits the synthetic model with the default
options and with compact members and the title left out, and verifies that the first block of `api.md`
is `<!-- markdownlint-disable MD024 -->` and that it is written once, as for every language. Tested by
`CppEmitterSingleFile_Emit_ValidModel_StartsWithDuplicateHeadingsDirective`.

**Markdown-significant signatures render literally**: Emits the same model as the gradual test and
verifies the headings `Box\<int\>`, `operator|(Flags, Flags)`, `take(Box\<int\> \*)`, and
`operator\*(int \*)`, the member bullet `- **operator\*(int \*)**: Documented.`, the paragraph
`**Returns:** int \*`, the cells `Box\<int\> \*`, `int \*`, and `\_None`, and the using-declaration
code span with a two-backtick fence. Tested by
`CppEmitterSingleFile_Emit_MarkdownSignificantSignatures_EscapesHeadingsListsAndCells`.

**Compact anchors of escaped members**: Verifies that with compact members the entry of
`operator*(int *)` is `**operator\*(int \*)**`, escaped once, and its anchor is the GitHub slug of
the raw signature. Tested by
`CppEmitterSingleFile_Emit_CompactEscapedMembers_AnchorIsSlugOfRenderedText`.

**Free-function returns**: Verifies the `**Returns:**` line right after the summary of a free function. Tested by
`CppEmitterSingleFile_Emit_FreeFunctionWithReturn_WritesReturnsLine`.

**Member doc sections**: Verifies the order of the details, warning, parameter description, returns, return values,
exceptions, and see-also line of a method section. Tested by
`CppEmitterSingleFile_Emit_MemberWithDocSections_WritesAllSections`.

**Compact member doc sections**: Verifies that a compact member entry is followed by the same sections. Tested by
`CppEmitterSingleFile_Emit_CompactMembersWithDocSections_WritesSectionsUnderEntry`.

**Namespace comment**: Verifies the summary, details, and section under the namespace heading. Tested by
`CppEmitterSingleFile_Emit_NamespaceDoc_WritesDocUnderHeading`.

**Global namespace section**: Verifies both headings and the signatures `int c_api(int x)`, `// Widget::size`, and
`void global::in_global()`. Tested by
`CppEmitterSingleFile_Emit_GlobalNamespace_WritesGlobalNamespaceHeadingAndUnqualifiedSignatures`.

**Landing text headings at the namespace level**: Verifies that without a title at depth 2 a description's `#`
heading is at level 2 and its `###` at level 4 (the skipped level kept), before the level-2 namespace heading.
This scenario is tested by `CppEmitterSingleFile_Emit_NoTitleLandingTextWithHeadings_AtNamespaceLevel`.

**Landing heading colliding with a compact entry**: Verifies that with compact members a description heading with the
text of the first member entry makes that entry's anchor numbered past the heading id. This scenario is tested by
`CppEmitterSingleFile_Emit_CompactMembersLandingHeadingCollidesWithEntry_AnchorsUnique`.

**Namespace text from a Markdown file**: Verifies at depth 3 that a namespace's Markdown text is written right after
the H4 namespace heading with its `#` at H5 (the type level), `##` at H6, and `###` clamped at H6 (boundary). This
scenario is tested by `CppEmitterSingleFile_Emit_NamespaceFileWithHeadings_AtTypeLevel`.
