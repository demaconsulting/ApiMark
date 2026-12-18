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
