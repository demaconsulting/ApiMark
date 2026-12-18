## CppAstModel

### Verification Approach

`CppAstModel` record types are unit-tested in `test/ApiMark.Cpp.Tests/CppAstModelTests.cs`
without any test doubles. Each record type is constructed directly and asserted for stored
property values, optional null defaults, value equality, and core behavioral flags.

### Test Environment

No external services, network access, clang installation, or file system access are required.
Tests run with the standard xUnit.net test runner.

### Acceptance Criteria

- Every record type stores its constructor parameters in the correct properties.
- `CppParameter.DefaultValue`, `CppDocComment.Note`, and `CppDocComment.Example` are `null`
  when omitted.
- `CppDocComment` implements value equality.
- `CppAccessibility` contains exactly `Public`, `Protected`, and `Private`.
- `CppField`, `CppFunction`, and `CppClass` expose their core behavioral flags correctly.
- `CppField.Value` defaults to `null` when omitted and stores the supplied value when
  provided.
- `CppConcept` stores its name, template parameters, template header, constraint expression,
  and deprecated flag.
- `CppVariable` stores its name, type, template parameters, qualifiers, and storage class, and
  `CppNamespaceDecl.Variables` is empty unless supplied.
- `CppNamespaceDecl.Concepts` is empty unless supplied, so the original positional constructor still works.
- `CppClass.Enums` is empty unless supplied.
- `CppClass.IsSpecialization` is `false` unless supplied.
- `CppVariable.IsSpecialization` is `false` unless supplied.
- `CppTemplateParam` stores its declaration and pack flag; `CppDocComment.TemplateParams` and
  `CppFunction.TemplateParams` are empty unless supplied.
- `CppFunction.Qualifiers` and `ExplicitSpecifier` are empty and `HasTrailingReturn`, `IsOverride`, `IsFinal`,
  `IsPure`, and `IsConversion` are `false` unless supplied, and each stores a supplied value.

### Test Scenarios

**CppFunction declarator details default to undeclared**: Verifies that a positionally constructed `CppFunction` has
empty `Qualifiers` and `ExplicitSpecifier` and `false` `HasTrailingReturn`, `IsOverride`, `IsFinal`, `IsPure`, and
`IsConversion`, so existing callers keep their meaning, and that a copy with each set (`ExplicitSpecifier` to
`explicit(true)`) reports the set values. Tested by `CppFunction_DeclaratorDetails_DefaultToUndeclared`.

**CppConcept stores its declaration parts**: Verifies that constructing `CppConcept` stores the
name, template parameters, template header, constraint expression, and deprecated flag. Tested by
`CppConcept_Construction_SetsNameTemplateAndConstraint`.

**CppDocComment note/example default to null**: Verifies that constructing `CppDocComment`
without `Note` or `Example` leaves both properties `null`, matching the documented optional
metadata contract. Tested by
`CppDocComment_NoteAndExample_WhenNotProvided_AreNull`.

**Record types store constructor parameters**: Verifies that `CppField`, `CppFunction`, and
`CppClass` each store their constructor arguments in the correct properties. Tested by
`CppField_Construction_SetsCoreProperties`, `CppFunction_Construction_SetsCoreProperties`,
and `CppClass_Construction_SetsCoreProperties`.

**CppParameter.DefaultValue is null when omitted**: Verifies that constructing a
`CppParameter` without a default value leaves `DefaultValue` as `null`. Tested by
`CppParameter_DefaultValue_WhenNotProvided_IsNull`.

**CppField.Value defaults to null when omitted**: Verifies that constructing a
`CppField` without a trailing `Value` argument leaves `Value` as `null`. Tested by
`CppField_Value_WhenNotProvided_IsNull`.

**CppField.Value stores the supplied value when provided**: Verifies that constructing a
`CppField` with an explicit `Value` argument stores it correctly. Tested by
`CppField_Value_WhenProvided_IsStored`.

**CppDocComment implements value equality**: Verifies that two `CppDocComment` instances
constructed with identical arguments compare as equal, confirming record-type value
semantics. Tested by `CppDocComment_Equality_TwoIdenticalInstances_AreEqual`.

**CppAccessibility contains Public, Protected, Private**: Verifies that the
`CppAccessibility` enum exposes exactly these three values, matching the documented
member-access contract. Tested by `CppAccessibility_Values_ArePublicProtectedPrivate`.

**CppFunction.IsDeleted flag is correctly stored**: Verifies that a `CppFunction`
constructed with `IsDeleted = false` reports that value correctly from the `IsDeleted`
property. Tested by `CppFunction_Construction_SetsCoreProperties`.

**CppClass.IsFinal flag is correctly stored**: Verifies that a `CppClass` constructed with
`IsFinal = false` reports that value correctly. Tested by
`CppClass_Construction_SetsCoreProperties`.

**CppField.IsDeprecated flag**: Verifies that a `CppField` constructed with `IsDeprecated = false`
reports that value correctly from the `IsDeprecated` property. Tested by
`CppField_Construction_SetsCoreProperties`.

**CppDocComment constructor stores Params and Returns**: Verifies that constructing `CppDocComment`
with an empty params list and a returns string correctly stores both in `Params` and `Returns`.
Tested by `CppDocComment_Construction_SetsSummaryAndDetails`.

**CppFunction boolean flags default correctly**: Verifies that a `CppFunction` constructed with all
boolean flags set to `false` (IsStatic, IsVirtual, IsVariadic, IsDeprecated) reports each correctly.
Tested by `CppFunction_Construction_SetsCoreProperties`.

**CppClass.IsDeprecated flag**: Verifies that a `CppClass` constructed with `IsDeprecated = false`
reports that value correctly from the `IsDeprecated` property. Tested by
`CppClass_Construction_SetsCoreProperties`.

**CppSourceLocation stores file and line**: Verifies that `CppSourceLocation` stores the file path
in `File` and the line number in `Line` correctly. Tested by
`CppSourceLocation_Construction_SetsFileAndLine`.

**CppParamDoc stores name and description**: Verifies that `CppParamDoc` stores the parameter name
in `Name` and the description string in `Description` correctly. Tested by
`CppParamDoc_Construction_SetsNameAndDescription`.

**CppBaseType stores name**: Verifies that `CppBaseType` stores the base class name in `Name`
correctly. Tested by `CppBaseType_Construction_SetsName`.

**CppTemplateParam stores name**: Verifies that `CppTemplateParam` stores the template parameter
name in `Name` correctly. Tested by `CppTemplateParam_Construction_SetsName`.

**CppEnumValue stores name and doc**: Verifies that `CppEnumValue` stores the enumerator name in
`Name` and its optional doc comment in `Doc` correctly. Tested by
`CppEnumValue_Construction_SetsNameAndDoc`.

**CppParameter stores name and type**: Verifies that `CppParameter` stores the parameter name in
`Name` and the type string in `TypeName` correctly. Tested by
`CppParameter_Construction_SetsNameAndTypeName`.

**CppEnum stores name and values**: Verifies that `CppEnum` stores the enum name in `Name` and the
list of declared enumerator values in `Values` correctly. Tested by
`CppEnum_Construction_SetsNameAndValues`.

**CppTypeAlias stores name and underlying type**: Verifies that `CppTypeAlias` stores the alias name
in `Name` and its underlying type string in `UnderlyingTypeName` correctly. Tested by
`CppTypeAlias_Construction_SetsNameAndUnderlyingType`.

**CppNamespaceDecl stores qualified name**: Verifies that `CppNamespaceDecl` stores the
fully-qualified namespace name in `QualifiedName` correctly. Tested by
`CppNamespaceDecl_Construction_SetsQualifiedName`.

**CppNamespaceDecl concepts default**: Verifies that the original positional `CppNamespaceDecl` constructor
leaves `Concepts` empty and that one built `with { Concepts = ... }` holds them. Tested by
`CppNamespaceDecl_Concepts_DefaultsToEmptyAndStoresSuppliedConcepts`.

**CppCompilationResult stores namespaces and errors**: Verifies that `CppCompilationResult` stores
the namespace list in `Namespaces` and the error string collection in `Errors` correctly. Tested by
`CppCompilationResult_Construction_SetsNamespacesAndErrors`.

**CppVariable and the namespace Variables default**: Verifies that constructing `CppVariable` stores its
properties and that a `CppNamespaceDecl` built without variables has an empty `Variables` list, while one
built `with { Variables = ... }` holds them. Tested by
`CppVariable_Construction_SetsPropertiesAndNamespaceDefaultsToEmpty`.

**CppClass nested enums default**: Verifies that a `CppClass` built without enums has an empty `Enums` list
and one built `with { Enums = ... }` holds them. Tested by `CppClass_Enums_DefaultsToEmptyAndStoresSuppliedEnums`.

**CppClass specialization flag**: Verifies that `IsSpecialization` defaults to `false` and is kept when set.
Tested by `CppClass_IsSpecialization_DefaultsToFalse`.

**CppVariable specialization flag**: Verifies that `CppVariable.IsSpecialization` defaults to `false` and is kept when
set. Tested by `CppVariable_IsSpecialization_DefaultsToFalse`.

**CppUsingDeclaration construction**: Verifies that a `CppUsingDeclaration` keeps its name, declaration, access,
location, and doc. Tested by `CppUsingDeclaration_Construction_SetsProperties`.

**CppClass using-declarations**: Verifies that `CppClass.UsingDeclarations` defaults to empty and that a class built
`with { UsingDeclarations = ... }` holds them. Tested by
`CppClass_UsingDeclarations_DefaultsToEmptyAndStoresSuppliedDeclarations`.
**Template parameter details and defaults**: Verifies that `CppTemplateParam` keeps `typename... Ts` and its
pack flag, that `Declaration` is `null` when omitted, and that `CppDocComment.TemplateParams` and
`CppFunction.TemplateParams` are empty by default. Tested by
`CppTemplateParam_DeclarationAndPack_StoredAndDocDefaultsEmpty`.

**Character literals are stepped over whole**: Verifies that `CppSpellingScanner.SkipLiteral` ends a character
literal holding `(`, `)`, `<`, `>`, `,`, an escaped quote, a backslash, or a double quote just after its closing
quote, with or without a `u8`, `u`, `U`, or `L` prefix. Tested by
`CppSpellingScanner_SkipLiteral_CharacterLiterals_EndAfterClosingQuote`.

**String literals are stepped over whole**: Verifies that a string literal holding `)`, `,`, an escaped quote, or an
escaped backslash, with a prefix or a user-defined suffix, ends just after its closing quote. Tested by
`CppSpellingScanner_SkipLiteral_StringLiterals_EndAfterClosingQuote`.

**Raw string literals end at their delimiter**: Verifies that a raw string with an `R`, `u8R`, `uR`, `UR`, or `LR`
prefix and a delimiter of up to 16 characters ends after `)delim"` with no escapes, and that a delimiter of 17
characters or one holding a space makes the text an ordinary string. Tested by
`CppSpellingScanner_SkipLiteral_RawStringLiterals_EndAfterDelimiter`.

**Digit separators open no literal**: Verifies that the `'` of `1'000`, `0x1'F`, `.5'0`, and `Num<1'000'000>` opens
no literal, while the `'` after the `u8` prefix, which ends in a digit, does. Tested by
`CppSpellingScanner_SkipLiteral_DigitSeparators_NotLiterals`.

**An identifier ending in R is not a raw-string prefix**: Verifies that `BUFFER"(x" ")"` and `BAR"a)b"` are lexed as
an identifier followed by an ordinary string, while `R"(x" ")"` is one raw string. Tested by
`CppSpellingScanner_SkipLiteral_IdentifierEndingInR_StringIsNotRaw`.

**Unterminated literals end at the text end**: Verifies that unterminated character, string, escaped, and raw string
literals end at the end of the text, and that a non-quote, an out-of-range offset, and an empty text open no literal,
so no scan loops or reads out of range. Tested by `CppSpellingScanner_SkipLiteral_Unterminated_EndsAtTextEnd`.

**Header bytes are lexed like spellings**: Verifies that the UTF-8 byte overload gives the same ends as the character
overload for literals holding non-ASCII characters, a raw string, a digit separator, an identifier ending in `R`, and
a `u8` prefix. Tested by `CppSpellingScanner_SkipLiteral_SourceBytes_MatchesCharacterScan`.

**Literals are masked at the same offsets**: Verifies that `MaskLiterals` replaces every character of every literal
with `_`, keeping encoding prefixes, digit separators, and the length, and returns a text without a quote as the same
instance. Tested by `CppSpellingScanner_MaskLiterals_Literals_MaskedWithSameOffsets`.

**Bracket scanners ignore literals**: Verifies that `FindMatchingParenthesis` pairs parentheses outside `')'` and
`"a)b"` and gives -1 when unclosed, that `SkipTemplateArguments` skips `Box<'('>`, `Box<'<'>`, `Box<'>'>`,
`Str<"a>b">`, and `Box<(1 > 2)>` whole, and that `FindTopLevel` finds the bounds of `Box<')'>[2]` and `Box<'['>[4]`
but none in `std::unique_ptr<int[]>`. Tested by
`CppSpellingScanner_FindMatchingParenthesis_LiteralParentheses_Skipped`,
`CppSpellingScanner_SkipTemplateArguments_LiteralBrackets_Skipped`, and
`CppSpellingScanner_FindTopLevel_LiteralBrackets_Skipped`.

**Whitespace is collapsed outside literals only**: Verifies that `CollapseWhitespaceOutsideLiterals` replaces each
whitespace run outside literals with one space and removes the runs at the ends, while the whitespace inside the
string `"a  b"`, the character literal `'\t'`, an escaped string, and a raw string is kept, a digit separator opens no
literal, and a text of only whitespace becomes empty. Tested by
`CppSpellingScanner_CollapseWhitespaceOutsideLiterals_LiteralWhitespace_Kept`.
