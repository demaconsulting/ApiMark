## CppAstModel

![CppAstModel Structure](ApiMarkCppView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

CppAstModel defines the immutable record types that represent the parsed C++ AST
and extracted Doxygen comments returned by `ClangAstParser` and consumed by the
Cpp emitters.

### Data Model

| Record | Description |
| --- | --- |
| `CppAccessibility` | Enum: `Public`, `Protected`, `Private`. |
| `CppSourceLocation` | File path and line number of a declaration. |
| `CppParamDoc` | Documented parameter name and description. |
| `CppDocComment` | Parsed Doxygen comment: Summary, Details, Params, Returns, Note, Example. |
| `CppBaseType` | Direct base-class display name. |
| `CppTemplateParam` | Template parameter: name (empty when unnamed), declaration as written, pack flag. |
| `CppEnumValue` | Enumerator name and optional doc comment. |
| `CppParameter` | Function parameter: name, type name, optional default value. |
| `CppField` | Class field (members listed below the table). |
| `CppFunction` | Function or method (members listed below the table). |
| `CppClass` | Class or struct (members listed below the table). |
| `CppEnum` | Scoped or unscoped enum: name, values, deprecated flag, location, doc. |
| `CppTypeAlias` | `using` alias, `typedef`, or alias template: name, underlying type, flags, location, doc. |
| `CppUsingDeclaration` | Dependent using-declaration: name, declaration as written, accessibility, location, doc. |
| `CppConcept` | C++20 concept: name, template params, header, constraint, deprecated flag, location, doc. |
| `CppVariable` | Namespace-scope variable or variable template (members listed below the table). |
| `CppNamespaceDecl` | Namespace: qualified name, classes, functions, enums, aliases, doc, concepts, variables. |
| `CppCompilationResult` | Parsed namespaces plus clang error/fatal-error lines. |

The members of the larger model types are:

- `CppField`: name, type, accessibility, static/deprecated flags, location, doc, optional compile-time literal value.
- `CppFunction`: name, return type, parameters, accessibility, static/virtual/constructor/variadic/deprecated/deleted
  flags, location, doc.
- `CppDocComment`: also `TemplateParams` (init property, default empty) for `@tparam` entries.
- `CppFunction`: also `TemplateParams` (init property, default empty) for a function template: a free function
  template, a member function template, or a constructor or conversion template.
- `CppFunction`: also the declarator details, init properties defaulting to undeclared so existing positional
  callers keep their meaning: `Qualifiers` (default empty; the cv-qualifiers, ref-qualifier, and exception
  specification after the parameter list as clang spells them, such as `const noexcept`, `&&`, or
  `noexcept(sizeof(int) == 4)`, never a calling convention or other `__attribute__`), `HasTrailingReturn` (declared
  `auto f(...) -> R`; `ReturnTypeName` then holds `R`), `IsOverride`, `IsFinal`, `IsPure` (`= 0`), `IsConversion`
  (a conversion function, written without a return type, whose `Name` is `operator` followed by its conversion type
  as declared, such as `operator T *` or `operator size_type`), and `ExplicitSpecifier` (default empty; `explicit`, or
  `explicit(expression)` for a C++20 conditional one, as written on a constructor or conversion function).
- `CppClass`: also `Enums` (init property, default empty) for public nested enums, and `IsSpecialization` (init
  property) for an explicit or partial class template specialization, whose `Name` then holds the template
  arguments as written (`traits<int>`, `traits<T *>`).
- `CppClass`: also `UsingDeclarations` (init property, default empty) for the dependent using-declarations of a
  class template, which cannot be resolved to members.
- `CppTypeAlias`: also `TemplateParams` (init property, default empty) for an alias template.
- `CppVariable`: also `IsSpecialization` (init property, default `false`) for an explicit or partial variable template
  specialization, whose `Name` holds its template arguments as written (`size_v<int>`); an init property rather than a
  constructor parameter, so existing callers of the public record keep compiling.
- `CppVariable`: name, type, template params, constexpr/inline flags, storage class, optional literal value,
  deprecated flag, location, doc.
- `CppClass`: name, base types, template params, members, fields, nested classes, type aliases, deprecated/final flags,
  location, doc.

`CppFunction.IsDeleted` records whether the declaration was explicitly written with
`= delete`; emitters use the flag to append the `= delete` suffix so deleted
operations remain visible in generated documentation.

`CppFunction.ReturnTypeName` is the return type as an abstract declarator, the way clang spells a type
(`int`, `void (*)(int)` for a function returning a function pointer, `int (&)[3]` for one returning an array
reference); emitters put the function's name, parameters, and qualifiers inside its declarator group.
`CppFunction.IsVirtual` is `true` only where the `virtual` keyword is written; an override that omits it has
`IsOverride` instead.

`CppParameter.DefaultValue` is the default argument as written in the header, on one line (`0U`,
`std::map<int, int>{}`, `FIXTURE_SCALE(2)`); the literal value clang reports when the text cannot be read; `/* ... */`
when the default is longer than 64 characters or cannot be represented; or `null` when there is no default, so a
parameter with a default never reads as required.

`CppField.Value` is a nullable `string?` populated only when `ClangAstParser`
determines the field is `constexpr` and literal-initialized with a single simple
literal (integer, floating-point, character, boolean, or string), including a
leading unary `+`/`-` directly over a literal (e.g. `-5`); it is `null` for
computed expressions (e.g. `2 * 21`), references to other named constants,
non-`constexpr` fields, and fields with no initializer. A field literal is kept
whatever its length. Both C++ emitters append `= {Value}` to the field signature
line when it is non-null. `CppVariable.Value` follows the same rule, except that it
is also `null` for a literal longer than 64 characters (omitted rather than cut).

New members are added as `init` properties with a default (such as
`CppNamespaceDecl.Concepts`, `CppNamespaceDecl.Variables`, `CppTemplateParam.Declaration`,
and `CppTemplateParam.IsPack`), so the original positional constructors keep compiling
and binding.

`CppConcept.TemplateHeader` is always set: it is the template header as written
in the header (whitespace runs collapsed), or one synthesized from the parameter
names when the source text cannot be recovered. `CppConcept.ConstraintExpression`
is the text after `=` as written (macro invocations kept, line endings normalized
to `\n`), or `null` when it cannot be recovered; emitters then show `...`.

### Key Methods

N/A - the unit contains immutable record and enum definitions only.

### Error Handling

N/A - validation occurs in `ClangAstParser` before record construction.

### External Interfaces

N/A - in-process value model only.

### Dependencies

N/A - self-contained immutable records with no runtime dependencies beyond the BCL.

### Callers

- **ClangAstParser** — constructs all model records.
- **CppGenerator** — iterates model records when building the known-type map and
  grouping namespaces.
- **CppEmitter** — reads the model to build signatures, tables, and links.
- **CppEmitterGradualDisclosure** — reads the model to generate multi-file output.
- **CppEmitterSingleFile** — reads the model to generate single-file output.
