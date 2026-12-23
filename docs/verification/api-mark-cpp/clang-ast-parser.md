## ClangAstParser

### Verification Approach

`ClangAstParser` is integration-tested in `test/ApiMark.Cpp.Tests/ClangAstParserTests.cs`
using real fixture headers and a real clang installation. The tests exercise argument guards,
clang invocation, AST parsing, and representative namespace/type/member extraction.

### Test Environment

Tests require fixture headers in `test/ApiMark.Cpp.Fixtures/include/` and a system clang installation accessible on
PATH. When clang is not available, integration tests are skipped. Concept tests parse the separate
`test/ApiMark.Cpp.Fixtures/include-cpp20/` root with `c++20`, because the shared root is parsed with the default C++17
standard, where `concept` is an error. Additional-argument tests parse the separate
`test/ApiMark.Cpp.Fixtures/include-arm/` root, whose header calls an ARM builtin; they skip when `clang --print-targets`
lists no `arm` target. Macro tests parse the separate `test/ApiMark.Cpp.Fixtures/include-macros/` root, whose
`MacroTestFixtures.h` declares tests with the macros of the self-contained framework header `MacroFramework.h` under
`test/ApiMark.Cpp.Fixtures/macro-framework/`. That folder is passed as a system include path and is never a public
include root, like a real test framework; the tests need neither Visual Studio nor GoogleTest. The framework header
expands a namespace from its own header, pastes tokens into reserved helper names, nests macros, and generates defaulted
and deleted special members, as the Microsoft C++ unit test framework and GoogleTest do. The fixture header also spells
one class name through its own `#define`, with hand-written special members. `CallingConventionFixtures.h` and the macro
fixture parse without errors with clang 18 (Ubuntu) and clang 22 (Windows), which print the same type spellings for
them; on targets that do not support a calling convention, clang prints only `-Wignored-attributes` warnings.
`DefaultParamFixtures.h`, `VariadicFunction.h`, and `FunctionDeclaratorFixtures.h` also give the same function type
spellings, default-argument ranges, and specifier properties with both versions, except that clang 18 qualifies the
class of a returned member pointer with its namespace; the parser writes that class relative to the enclosing
scopes, so the tests compare the whole type. The doc-comment
tests (exceptions, return values, labeled blocks, `@par` titles, formulas, HTML tags, references, namespace comments,
using-declarations of a class template base) give the same results with clang 18 and 22, although clang 18 gives the
`@throws`/`@exception` type and the `@par` title as text rather than as a command argument.

The streaming tests need no fixture files. Each creates its own folder in the temporary folder and deletes it, with
everything in it, when it ends. Four of them replace clang with a small script (a `.cmd` file on Windows, an
executable `sh` script elsewhere) that ignores its arguments and prints prepared JSON or an error; they run without
clang. The large-output stand-in prints a 10 MiB chunk of fields over a hundred times, so the output is longer than the
longest .NET string (1,073,741,791 characters); on Windows it writes through Windows PowerShell, because the `type`
command of `cmd` is too slow. The test first checks, from the sizes of the files the script prints, that the output
really is that long, and needs about 1.1 GB of free space in the temporary folder while it runs, for the parser's
temporary copy of the output. The full-disk test makes every write to the temporary file fail through the thread-local
test seam `SpoolStreamOverrideForTests`, which replaces the stream that clang's stdout is copied into. The
large-include test generates headers with thousands of declarations and parses them with real clang.

The scratch-folder tests work in a FileScope `ScratchDirectory` of their own and replace clang with a stand-in script
that records the last argument it is given (the file ApiMark gives clang) in a file of the test, then copies that file,
plants a folder link next to it (a junction on Windows, which needs no privilege, and a symbolic link elsewhere), or
fails without output; they run without clang. They are skipped when `DEMA_KEEP_TEMP` is `1`, which keeps the
scratch folder.

### Acceptance Criteria

- `Parse` rejects `null` headers with `ArgumentNullException`.
- `Parse` rejects a `null` options argument with `ArgumentNullException`.
- `Parse` rejects an empty header list with `ArgumentException`.
- `Parse` throws `InvalidOperationException` when an explicit clang path is invalid.
- Parsing the fixture headers returns a non-empty namespace set containing `fixtures`,
  `SampleClass`, and at least one member.
- `CppCompilationResult.Errors` contains only stderr error/fatal-error lines collected from
  clang (clean fixture parse produces an empty errors list).
- `Parse`, invoked directly (not via `CppGenerator.Parse`), still resolves an angle-bracket
  `#include` via a `PublicIncludeRoots` entry supplied with different casing than its on-disk
  spelling, on a case-sensitive file system.
- A `constexpr` field's single simple-literal initializer (string, integer, floating-point,
  boolean, or character, including a leading unary `+`/`-` directly over a literal, e.g.
  `-5`) is extracted into `CppField.Value` as a display string at any length; a computed expression (e.g.
  `2 * 21`) or a nested unary chain (e.g. `- -5`) leaves `CppField.Value` as `null`.
- A clang invocation that never exits is killed (along with its process tree) and reported as
  an `InvalidOperationException` carrying diagnostic detail (OS, PID, elapsed time, command
  line, and partial stdout/stderr) instead of hanging the caller indefinitely.
- The clang subprocess timeout is configurable, in precedence order: an explicit
  `CppGeneratorOptions.ClangTimeoutMilliseconds` value; the `APIMARK_CLANG_TIMEOUT_MS`
  environment variable; a built-in 120000ms (2 minute) default.
- An invalid (non-numeric or non-positive) `APIMARK_CLANG_TIMEOUT_MS` value causes `Parse` to
  throw a clear `InvalidOperationException` naming the environment variable, rather than
  silently falling back to the default or throwing an unhelpful `FormatException`.
- Members declared before any access specifier are public in a `struct` or `union` (including a
  union nested in a struct) and private in a `class`; a member after `private:` stays private.
- Every namespace-scope concept in the selected headers is returned with its template parameter names,
  its template header and constraint expression as written (multi-line text keeps its line breaks, a
  function-like macro invocation keeps its arguments, a UTF-8 byte-order mark and CRLF line endings do not
  shift or alter the text, and `[[...]]` attributes before `=` are skipped), deprecation, location, and
  doc comment.
- Additional compiler arguments reach clang after the tool's own arguments: `--target=arm-none-eabi`
  makes a header that calls an ARM builtin parse without errors (and the same header reports the
  builtin error without it), and `-std=c++20` overrides the default C++17 standard.
- A declaration produced by a macro expansion is attributed to the header where the outermost macro
  is used, and a declaration written after a macro use is still returned.
- Declarations whose names begin with two underscores or with an underscore and an uppercase letter
  are omitted; a name with an underscore and a lowercase letter is kept.
- Deleted, defaulted, or implicit constructors and assignment operators produced by a macro are
  omitted; a deleted member written directly in a header is kept, and so are defaulted and deleted
  constructors written by hand whose name alone is spelled through a macro.
- A macro-produced class, member function, field, free function, enum, or type alias without a doc
  comment of its own takes the `///` or `/** */` comment immediately above the macro use, with Doxygen
  commands interpreted; a comment separated from the macro use by a blank line is not used. Enum values
  and concepts do not take it.
- Every owned namespace-scope variable and variable template is returned with its type, `constexpr`,
  `inline`, and storage-class qualifiers, template parameters, deprecation, and doc comment; a
  `constexpr` variable keeps its simple literal value, which is left `null` for a computed initializer
  or a literal longer than 64 characters (constexpr fields have no length limit). The out-of-line
  definition of a static data member is not returned as a variable.
- A `typedef` is returned as a type alias with its underlying type, an alias template with its template
  parameters, and the implicit builtin typedefs clang declares are never returned.
- Declarations inside `extern "C"` and `extern "C++"` blocks (nested or brace-less) are returned in the
  enclosing namespace.
- A public nested enum and public class-scope `typedef` are returned with the class, and protected ones are not;
  the members of an anonymous union or struct are fields of the enclosing class with the access at the anonymous
  member, each with the anonymous member's summary as an `Anonymous union` or `Anonymous struct` section (a field
  without a comment gains no summary), and a named field of an unnamed struct type stays one field.
- Explicit and partial specializations of a namespace-scope class template are returned as specializations named
  with their template arguments as written (a partial one with its own parameters), and an explicit instantiation
  is not returned.
- A using-declaration in a class adds the named base methods and field with the using-declaration's access; the
  methods take the using-declaration's comment and the field keeps its own; a method, member function template, or
  field of a class template base (`using Base<Derived>::impl;`) takes the comment of the template's member.
- `@throws`, `@throw`, and `@exception` entries are returned named by exception type, `@retval` entries by value, and
  `@see`/`@sa` texts as see-also references, in source order; the admonition commands are returned as sections with
  their display labels in source order, a titled `@par` as a section labeled with its title and an untitled one as a
  details paragraph. The results are identical with clang 18 (Linux and macOS CI) and clang 22 (Windows), whose
  `@throws`/`@exception`/`@par` nodes differ.
- Every untagged paragraph after the summary, with its list, is a details paragraph, in source order with the
  `@details`, `@remarks`, and `@remark` text; a plain paragraph before `@brief` is the first details paragraph.
- A formula is a code span inside the text it is written in (summary, parameter, details, or the start of a comment),
  and the text after it is kept; `<tt>` and `<code>` are code spans, `<a href>` a Markdown link (in angle brackets when
  the target has parentheses; the text as written when the target has a space; the target as text when the link has
  none), an unclosed tag leaves its text; `@ref x` is `` `x` `` and `@ref x "label"` is `label (`x`)`; `@c`/`@p` keep
  balanced parentheses and `::` inside the code span.
- The doc comment of the first documented block of a namespace documents it, an undocumented namespace has none, and
  the comment of `namespace a::b` documents `b` only.
- Template parameters are returned with their declarations as written (`class T`, `unsigned long N = 4`,
  `Integral I = int`, `template <typename> class C = Box`, `typename... Ts`), a pack flag, and `@tparam`
  descriptions; function templates keep their parameters, and unnamed parameters are kept with an empty name.
- A declaration whose name is fixed by an undocumented header's macro is omitted when the same macro use declares
  something named by an argument (the test-method-initialize and module-initialize guards); argument names,
  pasted names, and fixed names of macros that name nothing by an argument are kept.
- In `@details` and `@remarks` text, bullet (`-`, `*`, `+`) and ordered (`1.`, `2)`) list items each
  start a new line, the list is preceded by a blank line when text comes before it, and nested items
  keep their indentation relative to the first item; a line not indented past the first item ends the
  list as a new paragraph, so a later list starts a new list block; wrapped prose without list items, and
  the summary, stay joined into one line.
- A function, method, parameter, field, variable, or typedef declared with a calling convention (`__cdecl`,
  `__stdcall`, `__fastcall`, `__vectorcall`, `__thiscall`, or `__attribute__((cdecl))`) is returned with its
  return type and its types without the convention.
- Each default argument is returned as written on one line (commas, parentheses, braces, string and raw string
  literals, lambdas, `sizeof`, literal suffixes, block comments, `//` inside string literals, and macro names and
  arguments kept), the literal value when its `=` comes from a macro, as written when it is exactly 64 characters
  long, and `/* ... */` when it is longer than 64 characters or, not being a simple literal, holds a line comment or
  spans a preprocessor conditional.
- The return type of a function returning a function pointer, member-function pointer, array reference, or pointer
  to a function returning a function pointer is an abstract declarator; a trailing-return declaration is flagged
  with the trailing type as its return type; the cv-qualifiers, ref-qualifier, and exception specification after the
  parameter list are returned as the qualifiers.
- `virtual`, pure, `override`, and `final` are returned as declared, and a conversion function declared in a class is
  returned as a conversion member.
- The explicit specifier of constructors, constructor templates, conversion functions, conversion templates, and
  inherited constructors is returned as written (`explicit`, or `explicit(expression)` on one line), and none for
  implicit ones; conversion functions and conversion templates are named with their conversion type as declared
  (`operator T *`, `operator size_type`), at every template depth, and a deduced one with its placeholder.
- Only Doxygen doc comments (`///`, `//!`, `/** */`, `/*! */`, and the trailing `///<`, `//!<` forms) document a
  declaration: plain `//` and `/* */` comments, lines of four or more slashes, and blocks opened with three or more
  stars give no documentation, and a plain comment next to or inside a declaration neither joins nor hides its doc
  comment.
- Markdown fenced and indented code blocks in the description and the `@details`/`@remarks` text of a doc comment are
  returned as code examples in source order with their lines as written and the fence's language (default `cpp`), not
  as prose.
- C++ text in the form of a Markdown link (`operator[](3)`, `v[i](x)`) is returned with an escaped bracket, a link to
  a relative Doxygen `.html` page as its text, and the Doxygen `%` prefix before a word is removed, outside code, while
  `50%`, printf and strftime conversions, and `\%` are kept.
- A member partial specialization whose name is spelled through a macro names clang's canonical template parameters
  after the parameters in scope at each depth.
- A namespace-scope function, function template, variable, enum, or typedef declared more than once (declaration then
  definition, an opaque enum then its definition, a repeated `typedef`, a reopened namespace, or a module-cleanup macro
  that declares a prototype and a definition) is returned once, with the definition's parameter names and doc comment,
  the declaration's default argument, the enum's values, and an `extern` variable's definition qualifiers.
- A member function template, a static member template, a constructor template, and a protected member template are
  returned once each with their template parameters as written, their access, the templated signature, and their
  `@tparam` docs, and the instantiations clang adds after them are not returned; a using-declaration naming a base
  member template adds it to the derived class with the using-declaration's access and comment.
- An unnamed struct, union, or enum named by a typedef, at namespace scope or public in a class, is returned as a class
  or enum named after the typedef with its fields or values and docs, and the typedef is not also returned as an alias;
  a pointer typedef declared with it stays an alias.
- Explicit and partial specializations of a member class template are returned as nested specializations, and explicit
  and partial variable template specializations as variables marked as specializations with their values; explicit and
  implicit instantiations of a variable template, which clang 18 does not mark, are not returned.

- clang JSON output longer than the longest .NET string is parsed, and the declarations of the supplied header are
  returned with no errors.
- Thousands of declarations in a header that is not supplied contribute nothing, while the declarations of supplied
  headers that it includes inside its namespace and `extern "C"` blocks are returned in the enclosing namespace, and a
  supplied class takes the members and constructors that its using-declarations name in a base class of that header,
  with the base constructors' access.
- JSON output that ends before its root object does is reported as an `InvalidOperationException`.
- clang exiting with an error code without printing JSON is reported as an `InvalidOperationException` carrying the
  exit code and clang's error output.
- A failed write of clang's output to the temporary file, as on a full disk, is reported as an
  `InvalidOperationException` that names the temporary file and carries the write failure, not as a timeout.
- No returned type holds a source location: the names clang gives lambdas and unnamed types are reduced to their first
  word without the scope qualifier before them, whatever the path holds; a variable or static data member that holds a
  lambda has the type `auto` (`const auto` when `constexpr`), and a field of an unnamed struct type `struct (unnamed)`.
- Member-pointer types are relative to the enclosing namespaces and classes and identical with clang 18 and 22:
  `int Statics::*` (also when written fully qualified), `int other::Thing::*`, `void (Statics::*)() const`,
  `int Inner::*`, `T Box<T>::*`, and `int Versioned::*` inside an inline namespace. A global qualifier written before
  the class (`int ::conf::Statics::*`, `int ::Thing::*`) is removed in every scope, including the global namespace,
  giving clang 18's `int Statics::*` and `int Thing::*`.
- The file clang is given is in a new `apimark_clang_` folder directly under the system temporary folder, and that
  folder no longer exists after `Parse` returns or throws; a folder link left in it is removed without deleting the
  files of the folder it points to.

### Test Scenarios

**Null headers rejected**: Verifies that passing a null header list to `Parse` throws
`ArgumentNullException` immediately. Tested by
`ClangAstParser_Parse_NullHeaders_ThrowsArgumentNullException`.

**Null options rejected**: Verifies that passing a null `CppGeneratorOptions` to `Parse`
throws `ArgumentNullException` immediately. Tested by
`ClangAstParser_Parse_NullOptions_ThrowsArgumentNullException`.

**Empty headers rejected**: Verifies that passing an empty header list to `Parse` throws
`ArgumentException`. Tested by `ClangAstParser_Parse_EmptyHeaders_ThrowsArgumentException`.

**Invalid explicit clang path rejected**: Verifies that specifying a non-existent clang
executable path causes `Parse` to throw `InvalidOperationException`. Tested by
`ClangAstParser_Parse_InvalidExplicitClangPath_ThrowsInvalidOperationException`.

**Fixture headers return non-empty namespace set**: Verifies that parsing the real fixture
headers produces at least one namespace in the result, confirming the full clang invocation
and AST-walking pipeline is wired correctly. Tested by
`ClangAstParser_Parse_FixtureHeaders_ReturnsNonEmptyNamespaces`.

**Fixture headers contain the fixtures namespace**: Verifies that the parsed result includes a
namespace named `fixtures`, confirming that the ownership filter correctly selects declarations
from the supplied headers. Tested by
`ClangAstParser_Parse_FixtureHeaders_ContainsFixturesNamespace`.

**Fixtures namespace contains SampleClass**: Verifies that `SampleClass` appears in the
`fixtures` namespace, confirming that class-level declaration parsing is correct. Tested by
`ClangAstParser_Parse_FixtureHeaders_FixturesNamespaceContainsSampleClass`.

**SampleClass has at least one member**: Verifies that the parsed `SampleClass` record
contains at least one method, confirming that member-level parsing within a class is functional.
Tested by `ClangAstParser_Parse_FixtureHeaders_SampleClassHasMembers`.

**Clean fixture parse produces empty errors list**: Verifies that `CppCompilationResult.Errors`
is empty when parsing well-formed fixture headers, confirming that `CollectStderrErrors`
correctly filters out non-error output and returns no false positives. Tested by
`ClangAstParser_Parse_FixtureHeaders_ErrorsCollectionIsEmpty`.

**Direct invocation resolves a differently-cased include root**: Verifies that calling `Parse`
directly (bypassing `CppGenerator`, which would otherwise normalize `PublicIncludeRoots`
upstream) with a `PublicIncludeRoots` entry cased differently than its on-disk spelling still
successfully resolves an angle-bracket `#include` reachable only via that root's `-I` flag,
producing no error-class diagnostics. Regression test for the include root only being
normalized for the ownership check while the clang `-I` arguments read the un-normalized
options. Tested by
`ClangAstParser_Parse_CalledDirectlyWithDifferentlyCasedIncludeRoot_ResolvesAngleBracketInclude`.

**Constexpr string field has quoted value**: Verifies that a `constexpr` field whose
initializer is a simple string literal is parsed with its quoted display value stored in
`CppField.Value`. Tested by
`ClangAstParser_Parse_FixtureHeaders_ConstexprStringField_HasQuotedValue`.

**Constexpr int field has numeric value**: Verifies that a `constexpr` field whose
initializer is a simple integer literal is parsed with its plain numeric display value.
Tested by `ClangAstParser_Parse_FixtureHeaders_ConstexprIntField_HasNumericValue`.

**Constexpr computed field has null value**: Verifies that a `constexpr` field whose
initializer is a computed expression (e.g. `2 * 21`) is parsed with a `null` value,
confirming the parser never folds or evaluates compound expressions. Tested by
`ClangAstParser_Parse_FixtureHeaders_ConstexprComputedField_HasNullValue`.

**Constexpr negative int field has numeric value**: Verifies that a `constexpr` field
whose initializer is a leading unary minus directly over a simple integer literal (e.g.
`-5`) still renders a value, confirming a negative literal is treated as the literal the
user wrote directly, not a computed expression. Tested by
`ClangAstParser_Parse_FixtureHeaders_ConstexprNegativeIntField_HasNumericValue`.

**Constexpr long string field keeps full value**: Verifies that the `constexpr` field
`VarHost::LongFieldBanner`, whose string literal is longer than 64 characters, keeps its full
quoted value, confirming the length limit for namespace-scope variables does not apply to fields.
Tested by `ClangAstParser_Parse_FixtureHeaders_ConstexprLongStringField_KeepsFullValue`.

**Constexpr bool field has boolean value**: Verifies that a `constexpr` field whose
initializer is a boolean literal is parsed with its lowercase `true`/`false` display value.
Tested by `ClangAstParser_Parse_FixtureHeaders_ConstexprBoolField_HasBooleanValue`.

**Constexpr char field escapes NUL character**: Verifies that a `constexpr` field whose
initializer is a NUL character literal is parsed with its escaped `'\0'` display value,
mirroring the C# `NulSeparator` const char regression coverage. Tested by
`ClangAstParser_Parse_FixtureHeaders_ConstexprCharField_EscapesNulCharacter`.

**Constexpr floating field has decimal value**: Verifies that a `constexpr` field whose
initializer is a simple floating-point literal is parsed with clang's own decimal/scientific
spelling preserved verbatim. Tested by
`ClangAstParser_Parse_FixtureHeaders_ConstexprFloatingField_HasDecimalValue`.

**Constexpr double-negated field has null value**: Verifies that a `constexpr` field whose
initializer is a doubly-negated literal (e.g. `- -5`, a `UnaryOperator` nested over another
`UnaryOperator`) is parsed with a `null` value, confirming that only a single leading `+`/`-`
directly over a genuine literal is reconstructed and a nested unary chain is never rendered
as e.g. `--5`. Tested by
`ClangAstParser_Parse_FixtureHeaders_ConstexprDoubleNegatedField_HasNullValue`.

**Clang hang is killed and reported with diagnostics**: Verifies that a clang invocation which
never exits is killed (along with its process tree) within the applicable timeout and reported
as an `InvalidOperationException` carrying the OS, PID, elapsed time, full command line, and any
partial stdout/stderr the process had already produced, so a hang can be diagnosed from CI
output alone. Tested by `ClangAstParser_Parse_ClangHangs_ThrowsWithDiagnosticsAndKillsProcess`.

**Explicit timeout option honored without the test seam**: Verifies that
`CppGeneratorOptions.ClangTimeoutMilliseconds`, set directly on the options object (not via the
`TimeoutOverrideMillisecondsForTests` test seam), is honored by the production resolution path,
proving the configurable timeout actually reaches `RunProcess`. Tested by
`ClangAstParser_Parse_ClangTimeoutMillisecondsOption_HonoredWithoutTestSeam`.

**Environment variable overrides the default timeout**: Verifies that the
`APIMARK_CLANG_TIMEOUT_MS` environment variable is honored when
`CppGeneratorOptions.ClangTimeoutMilliseconds` is not set. Tested by
`ClangAstParser_Parse_ClangTimeoutEnvVar_OverridesDefaultTimeout`.

**Invalid environment variable value rejected**: Verifies that an invalid (non-numeric or
non-positive) `APIMARK_CLANG_TIMEOUT_MS` value produces a clear `InvalidOperationException`
naming the environment variable, instead of silently falling back to the default or throwing
an unhelpful `FormatException`. Tested by
`ClangAstParser_Parse_ClangTimeoutEnvVar_InvalidValue_ThrowsInvalidOperationException`.

**Union members default to public**: Verifies that the fields and method of a namespace-level
union declared before any access specifier are recorded as public, while a field after
`private:` is recorded as private. Regression test for union members being recorded as private
because only the `struct` class key defaulted to public. Tested by
`ClangAstParser_Parse_FixtureHeaders_UnionMembersDefaultToPublic`.

**Nested union members default to public**: Verifies that the fields of a union nested inside a
struct are recorded as public. Tested by
`ClangAstParser_Parse_FixtureHeaders_NestedUnionMembersDefaultToPublic`.

**Concepts are returned with their template parameters**: Verifies that every concept in the C++20 fixture
is returned with its template parameter names in declaration order and its source location. Tested by
`ClangAstParser_Parse_ConceptFixture_ReturnsConceptsWithTemplateParameters`.

**Concept template header recorded as written**: Verifies that the template header keeps the
`typename`/`class` spelling and non-type parameters on one line. Tested by
`ClangAstParser_Parse_ConceptFixture_RecordsTemplateHeaderAsWritten`.

**Concept constraint recorded as written**: Verifies that a multi-line `requires` expression keeps its
line breaks and simple constraints are exact. Tested by
`ClangAstParser_Parse_ConceptFixture_RecordsConstraintAsWritten`.

**Macro invocation kept in a constraint**: Verifies that a constraint spelled through a function-like macro
is recorded as `FIXTURES_IS_SMALL(T)`, not only the macro name clang reports. Tested by
`ClangAstParser_Parse_ConceptFixture_KeepsMacroInvocationInConstraint`.

**Parentheses inside macro-argument literals**: Verifies, with a temporary header, that macro constraints whose
arguments hold `)` in a string literal (`")"`), in a comment beside a character literal (`/* ) */ ')'`), and in
a raw string (`R"x()")x"`), as well as a digit separator (`char[1'000]`), are each kept whole. Tested by
`ClangAstParser_Parse_ConceptMacroWithParenthesisInLiterals_KeepsWholeInvocation`.

**Concept doc comment attached**: Verifies that a documented concept carries its `@brief` summary and an
uncommented concept has none. Tested by `ClangAstParser_Parse_ConceptFixture_AttachesDocComment`.

**Byte-order mark, CRLF, and attribute handled**: Verifies, with a temporary header saved with a UTF-8
byte-order mark and CRLF line endings, that a concept with `[[deprecated(...)]]` between its name and
`=` is recovered exactly (CRLF becomes LF) and marked deprecated. Tested by
`ClangAstParser_Parse_ConceptWithBomCrlfAndAttribute_RecoversConstraintAndDeprecation`.

**Target argument decides whether a target-specific header parses**: Verifies that with
`AdditionalCompilerArguments = ["--target=arm-none-eabi"]` the ARM fixture header parses with no
errors and its `fixtures::barrier` function is returned, while with
`AdditionalCompilerArguments = ["--target=x86_64-unknown-linux-gnu"]` clang reports
`__builtin_arm_dsb` as undeclared. Both targets are passed explicitly so the result does not depend
on clang's default target; each test skips when clang lacks its target. Tested by
`ClangAstParser_Parse_TargetClangArgument_ParsesTargetSpecificHeader` and
`ClangAstParser_Parse_X86TargetClangArgument_ReportsBuiltinError`.

**Standard argument overrides the C++ standard**: Verifies that `-std=c++20` passed as an
additional argument comes after the default `-std=c++17`, so the concept fixture parses without
errors. Tested by `ClangAstParser_Parse_StandardClangArgument_OverridesCppStandard`.

**Macro-produced class attributed to the use-site header**: Verifies that `MacroTestClass`, declared
with the fixture's test-class macro, which first expands a namespace from the framework header, is
returned with a location in `MacroTestFixtures.h` and its doc comment. Tested by
`ClangAstParser_Parse_MacroTestClass_AttributesClassToUseSiteHeader`.

**Declaration after a macro use returned**: Verifies that the plain class `PlainAfterMacro`, written
after macro uses whose last printed location was in the framework header, is returned. Regression test
for the current file drifting to the framework header. Tested by
`ClangAstParser_Parse_DeclarationAfterMacroUse_ReturnsDeclaration`.

**Generated test class name returned**: Verifies that the class the fixture's GoogleTest-style test
macro generates for `(MacroSuite, MacroCase)` is returned as `MacroSuite_MacroCase_Test` with the
comment above the macro use. Tested by
`ClangAstParser_Parse_MacroTestCase_ReturnsGeneratedClassName`.

**Reserved identifiers omitted**: Verifies that `__ReservedHelper` and the nested `_ReservedDetail`
are omitted while `_lowercaseCount` and `GetValue` are kept. Tested by
`ClangAstParser_Parse_ReservedIdentifiers_OmitsDeclarations`.

**Reserved macro helper omitted**: Verifies that no `__GetTestMethodInfo_*` helper of a test method
macro is returned while the test method `DocumentedTestMethod` is. Tested by
`ClangAstParser_Parse_MacroTestClass_OmitsReservedHelperMethod`.

**Macro-generated special members omitted**: Verifies that `MacroSuite_MacroCase_Test` has no
constructor and no `operator=` although the macro declares a defaulted constructor and deleted copy and
move constructors and assignment operators. Tested by
`ClangAstParser_Parse_MacroTestCase_OmitsGeneratedSpecialMembers`.

**User-written deleted member kept**: Verifies that the deleted copy constructor written directly in
`PlainAfterMacro` is returned and marked deleted. Tested by
`ClangAstParser_Parse_UserWrittenDeletedMemberAfterMacroUse_KeepsMember`.

**Hand-written special members with a macro-spelled name kept**: Verifies that `RenamedByMacro`, whose
name is spelled through a `#define` in `MacroTestFixtures.h`, keeps its hand-written defaulted
constructor and deleted copy constructor, because their `= default` and `= delete` tokens are written
in the header rather than produced by the macro. Regression test for members being hidden when only
their name came from a macro. Tested by
`ClangAstParser_Parse_HandWrittenSpecialMembersWithMacroSpelledName_KeepsMembers`.

**Comment above a macro use documents the method**: Verifies that `DocumentedTestMethod`, to which
clang attaches no comment, takes the `///` comment above its test-method macro line, with the
`@brief` summary and the `@return` text. Tested by
`ClangAstParser_Parse_MacroTestMethod_UsesCommentAboveMacroUse`.

**Block comment above a macro use**: Verifies that a `/** @brief ... */` comment above a macro use
documents `BlockDocumentedTestMethod`. Tested by
`ClangAstParser_Parse_MacroTestMethodWithBlockComment_UsesBlockComment`.

**Separated comment not used**: Verifies that a comment separated from the macro use by a blank line
leaves `UndocumentedTestMethod` without documentation. Tested by
`ClangAstParser_Parse_MacroTestMethodSeparatedFromComment_HasNoDoc`.

**Comment above a macro use documents other declaration kinds**: Verifies, for each declaration
path that takes the use-site comment besides classes and methods, that a declaration whose name a
macro pastes from its argument takes the comment above the macro use and that the same macro used
without a comment produces an undocumented declaration: the data member `MacroCounters::retryCount`
(with `undocumentedCount`), the free function `RegisterAlpha` with its `@return` text (with
`RegisterUndocumented`), the enum `WidgetKind` (with `UndocumentedKind`), and the type alias
`WidgetHandle` (with `UndocumentedHandle`). Tested by
`ClangAstParser_Parse_MacroProducedField_UsesCommentAboveMacroUse`,
`ClangAstParser_Parse_MacroProducedFreeFunction_UsesCommentAboveMacroUse`,
`ClangAstParser_Parse_MacroProducedEnum_UsesCommentAboveMacroUse`, and
`ClangAstParser_Parse_MacroProducedTypeAlias_UsesCommentAboveMacroUse`.

**Lists in details rendered as Markdown lists**: Verifies that the issue example
(`@details Supported formats:` followed by `- plain text`), plus a nested `  - nested` item and `1.`/`2)`
ordered items, gives the details `Supported formats:\n\n- plain text\n  - nested\n1. JSON\n2) YAML`, and
that a `@remarks` block holding only `*`/`+` items gives `* first\n+ second` with no leading blank line.
Tested by `ClangAstParser_Parse_DetailsWithList_RendersMarkdownList`.

**List items starting with inline nodes**: Verifies that the `@details` items `- @c json`, `- <b>xml</b>`
and `1. @p x`, which clang splits into a bare marker text node and the inline node, stay three list items
after `Formats:` and a blank line, rendered with code and bold emphasis, also when the previous item ends
with an inline node.
Tested by `ClangAstParser_Parse_DetailsListItemsStartingWithInlineNodes_RendersMarkdownList`.

**Two lists separated by prose**: Verifies that in one `@details` block an indented line continues its
item (`- a wrapped a`), that unindented prose after a list, also when it starts with `@b`, becomes its own
paragraph after a blank line, and that a second list after that prose starts a new list block after a
blank line without reusing the first list's base indentation.
Tested by `ClangAstParser_Parse_DetailsWithTwoListsSeparatedByProse_RendersTwoListBlocks`.

**Wrapped details prose stays one line**: Verifies that `@details` prose wrapped over three lines with
extra inner spaces is joined into one single-spaced line, and that a brief whose second line starts with
`- ` is still one summary line. Tested by `ClangAstParser_Parse_DetailsWithoutList_StaysSingleLine`.

**Known integration-only gap**: Non-zero exit and malformed JSON paths are not isolated by the
current implementation without adding a process seam, so those behaviors remain covered only by
real-process integration when reproducible in environment-specific failure cases.

**Namespace variable qualifiers and value**: Verifies that `MaxWidgets` in `VariableFixtures.h` is
returned with type `const int`, `constexpr` and `inline` set, no storage class, value `16`, and its
summary. Tested by `ClangAstParser_Parse_NamespaceVariable_ReturnsQualifiersAndValue`.

**Extern variable**: Verifies that `WidgetCounter` is returned with storage class `extern` and no value.
Tested by `ClangAstParser_Parse_ExternVariable_ReturnsStorageClass`.

**Computed and long literal values omitted**: Verifies that the computed `ComputedWidgets` and the
`LongBanner` literal (longer than 64 characters) have no value while `DefaultWidgetName` keeps `"widget"`. Tested by
`ClangAstParser_Parse_ComputedAndLongLiteralVariables_HaveNullValue`.

**Variable template parameters**: Verifies that the variable template `Pi` is returned with its
parameter `T` and its summary. Tested by `ClangAstParser_Parse_VariableTemplate_ReturnsTemplateParameters`.

**Out-of-line static member definition**: Verifies that `inline int VarHost::count = 0;` is not
returned as a variable while `count` stays a field of `VarHost`. Tested by
`ClangAstParser_Parse_OutOfLineStaticMemberDefinition_IsNotVariable`.

**Deprecated variable**: Verifies that `[[deprecated]]` `OldMaxWidgets` is marked deprecated. Tested by
`ClangAstParser_Parse_DeprecatedVariable_IsMarkedDeprecated`.

**Typedef returned as a type alias**: Verifies that `typedef void (*callback_t)(int);` in
`TypeAliasFixtures.h` is returned with underlying type `void (*)(int)`, no template parameters, and its
summary. Tested by `ClangAstParser_Parse_Typedef_ReturnsTypeAlias`.

**Alias template parameters**: Verifies that `vec_t` is returned with underlying type `std::vector<T>`,
template parameter `T`, and its summary. Tested by `ClangAstParser_Parse_AliasTemplate_ReturnsTemplateParameters`.

**Dependent template name arguments keep their qualifier**: Verifies, on an inline header, that the alias templates
`apply_q`, `apply_quote`, `apply_nested`, and `apply_deep` have the underlying types `apply<Q::template fn, T...>`,
`apply<quote<F>::template fn, T...>`, `apply<Q::template nested<int>::template fn, T...>`, and
`apply<meta::quote<Q::template outer>::template inner<T...>::template fn, T...>`. Regression test for clang 18, which
prints `Q::template fn` there as `template fn`, and for the restored qualifier that stopped at an earlier `template`
keyword (`nested<int>::template fn`). Tested by `ClangAstParser_Parse_DependentTemplateNameArgument_KeepsQualifier`.

**Implicit builtin typedefs omitted**: Verifies that no returned alias in any namespace has a name that
starts with `__` (such as `__int128_t`), while `callback_t` is returned. Tested by
`ClangAstParser_Parse_TypedefFixture_OmitsImplicitBuiltinTypedefs`.

**Global extern "C" block**: Verifies that `device_init`, declared in the guarded `extern "C" {`
block of `ExternCFixtures.h`, is returned in the global namespace with its summary. Tested by
`ClangAstParser_Parse_ExternCBlock_FunctionBelongsToGlobalNamespace`.

**Nested and brace-less linkage specifications**: Verifies that `CLinkageRecord` (in an `extern "C"` block
inside `fixtures`), `cpp_inside` (in an `extern "C++"` block nested in it), and `c_single` (a brace-less
`extern "C"` declaration) belong to `fixtures`. Tested by
`ClangAstParser_Parse_NestedLinkageBlocks_MembersBelongToEnclosingNamespace`.

**Public nested enum**: Verifies that `ScopedValue` in `ClassScopeFixtures.h` has the nested enum `Kind` with
the values `Integer` and `Double` and its summary, and not the protected `Hidden`. Tested by
`ClangAstParser_Parse_NestedEnum_ReturnsPublicEnumOnly`.

**Class-scope typedef**: Verifies that the public `typedef int int_type;` is returned as an alias with
underlying type `int`, next to the `using` alias `size_type`, and the protected `protected_type` is not.
Tested by `ClangAstParser_Parse_ClassScopeTypedef_ReturnsPublicAliases`.

**Anonymous members flattened**: Verifies that `i` and `d` of the anonymous union are public fields of
`ScopedValue` (with the doc comment of `i`), that `hidden` of the private anonymous struct is a private
field, and that `struct { int x; } named;` yields the single field `named` and no field `x`. Tested by
`ClangAstParser_Parse_AnonymousMembers_FlattenedIntoEnclosingClass`.

**Class template specializations**: Verifies that `SpecializationFixtures.h` yields the primary `traits`,
the explicit specialization `traits<int>` (no parameters, its own summary), the partial specialization
`traits<T *>` (parameter `T`), and `traits<traits<int>>` (nested `>>`), but not the explicit instantiation
`traits<long>`. Tested by `ClangAstParser_Parse_ClassTemplateSpecializations_ReturnsExplicitAndPartialOnly`.

**Using-declarations add base members**: Verifies that `UsingDerived`, a private `UsingBase` subclass, has two
public `run` overloads documented by the using-declaration's comment (one keeping its `count` parameter) and a
public field `value` with its own comment. Tested by
`ClangAstParser_Parse_UsingDeclarations_AddBaseMembersWithUsingAccess`.

**Template parameters recorded as written**: Verifies that `Buffer` in
`include-cpp20/fixtures/TemplateParamFixtures.h` has the declarations `class T`, `unsigned long N = 4`,
`Integral I = int`, `template <typename> class C = Box`, and `typename... Ts` (the last a pack) and the
`@tparam` entries `T` and `N`. Tested by `ClangAstParser_Parse_TemplateParameters_RecordedAsWritten`.

**Function template parameters and docs**: Verifies that `larger` has the parameter `typename T` and the
`@tparam` text `The value type.`. Tested by `ClangAstParser_Parse_FunctionTemplate_RecordsTemplateParametersAndDocs`.

**Unnamed template parameters kept**: Verifies that `UnnamedTag` has the unnamed parameters `typename` and
`int = 0`. Tested by `ClangAstParser_Parse_UnnamedTemplateParameters_AreKept`.

**Template parameter defaults ending in split angle brackets**: Verifies, in an inline header, that defaults closing
on the first `>` of a `>>` token are kept as written: `typename A = box<int>`, `typename A = box<box<box<int>>>`,
`typename A = box<T>` with no space before `struct`, `typename A = box<decltype(1 >> 2)>` with a real shift,
`int /* = 9 */ N = (1 > 2)` with a comment before the name, and `char C = '>'` and
`typename A = box<decltype(">>")>` with literals. Regression test for defaults that were dropped (`typename A`), as
for the JSON library's `basic_json`. Tested by
`ClangAstParser_Parse_TemplateParameterDefaultsEndingInSplitAngles_RecordedAsWritten`.

**Template parameter defaults on an earlier declaration**: Verifies, in an inline header, that a class template
defined without defaults shows those of its forward declaration as written
(`template <typename K, typename V> class Map = pair_map`, `class Flag = bool`, `int N = 3`,
`typename A = alloc<Flag>`), that a default a macro writes on the forward declaration is shown as clang reports it
(`typename T = long`), and that a default with an `#if` inside it, on a forward declaration or a definition, is shown
as clang reports it (`int M = 2`), as is one with a line continuation (`int M = /* ... */`), while a line comment
after a default does not affect it (`typename T = int`). Regression test for defaults lost on definitions
(`table<>` relied on them) and for directives joined into one line. Tested by
`ClangAstParser_Parse_TemplateParameterDefaultsOnEarlierDeclaration_ShownOnDefinition`.

**Macro-written template parameters**: Verifies, in an inline header, that a non-type parameter an
`FMT_ENABLE_IF`-style macro writes ends with `enable_if_t<(sizeof(To) >= sizeof(From)), int> = 0`, that a template
template parameter a macro writes is `template <typename U, typename V> class Pair`, and that defaults a macro names
or follows are kept (`typename T = long`, `typename U = int`). Regression test for parameters rebuilt without their
default and as `template <...> class Pair`. Tested by
`ClangAstParser_Parse_MacroWrittenTemplateParameters_KeepDefaultsAndParameterLists`.

**Framework guard method omitted**: Verifies that `MacroTestClass` has no `*_ONLY_ONE_*` member while
`Setup`, declared by the same test-method-initialize macro use, is returned with the comment above
the macro use. Tested by `ClangAstParser_Parse_MacroFrameworkGuardMethod_IsOmitted`.

**Framework guard function omitted**: Verifies that the namespace has no `*_ONLY_ONE_*` function while
`ModuleSetup` is returned. Tested by `ClangAstParser_Parse_MacroFrameworkGuardFunction_IsOmitted`.

**User-chosen macro names kept**: Verifies that the argument-named getter `width`, the pasted setter
`set_width`, and the fixed-name `TestCount` of a macro without arguments are returned. Tested by
`ClangAstParser_Parse_MacroArgumentPastedAndFixedOnlyNames_AreKept`.

**Calling conventions omitted from return types**: Verifies that `cc_start`, `cc_name`, `cc_fast`, `cc_vector`,
`cc_attribute`, and `cc_pointer` in `CallingConventionFixtures.h` have the return types `int`, `const char *`,
`long`, `double`, `int`, and `int *`, and that `cc_start` keeps its summary. Regression test for return types such as
`int () __attribute__`. Tested by `ClangAstParser_Parse_CallingConventionFunctions_ReturnTypeWithoutConvention`.

**Calling conventions omitted from methods**: Verifies that the `__thiscall` method `Get` and the static `__stdcall`
method `Make` of `CallingConventionWidget` return `int`. Tested by
`ClangAstParser_Parse_CallingConventionMethods_ReturnTypeWithoutConvention`.

**Calling conventions omitted from function-pointer types**: Verifies that the parameter of `cc_register`, the
variable `cc_handler`, the typedef `cc_callback_t`, and the field `on_change` all have the type `void (*)(int)`.
Tested by `ClangAstParser_Parse_CallingConventionPointerTypes_OmitConvention`.

**Default arguments as written**: Verifies that the defaults of `defaults_as_written` in `DefaultParamFixtures.h` are
returned as `std::map<int, int>{}`, `")"`, `R"(a)b)"`, `default_area(2, 3)`, `[](int x) { return x; }`,
`sizeof(int) * 4`, and `2 + 3` (written over two lines), and that `scale`, `crc32`, and `count_capped` keep `1.5f`,
`0U`, and `-1`. Regression test for defaults rebuilt from literals only, which dropped these (issue #139). Tested by
`ClangAstParser_Parse_DefaultArguments_ReturnedAsWritten`.

**Macro default arguments as written**: Verifies that `defaults_from_macros` returns the defaults
`FIXTURE_DEFAULT_LEVEL` and `FIXTURE_SCALE(2)`, not their expansions. Tested by
`ClangAstParser_Parse_MacroDefaultArguments_ReturnedAsWritten`.

**Macro-supplied equals sign falls back to the value**: Verifies that `default_from_macro_equals`, whose `= 5` comes
from `FIXTURE_DEFAULT_ARG(5)`, returns the default `5`. Tested by
`ClangAstParser_Parse_MacroSuppliedDefaultArgument_FallsBackToValue`.

**Long default argument as placeholder**: Verifies that the 73-character string default of `long_default` is returned
as `/* ... */`. Tested by `ClangAstParser_Parse_LongDefaultArgument_ReturnedAsPlaceholder`.

**Default argument length boundary**: Verifies that `boundary_defaults` returns its 64-character string default as
written and its 65-character string default as `/* ... */`. Boundary test for the 64-character limit. Tested by
`ClangAstParser_Parse_BoundaryLengthDefaultArguments_KeptUpToLimit`.

**Default argument across a preprocessor conditional**: Verifies that `default_across_directive`, whose default
`1 +` continues inside an `#ifdef` / `#else` / `#endif` block, returns `/* ... */` rather than a joined line that
mixes both branches and loses `#endif`. Regression test for an invalid one-line default. Tested by
`ClangAstParser_Parse_DefaultArgumentAcrossDirective_ReturnedAsPlaceholder`.

**Multi-line defaults with slashes**: Verifies that `defaults_with_slashes` returns `"http://x" "y"` for two adjacent
string literals written over two lines, the first holding `//`, and `1 + /* see http://x */ 2` for a sum with a block
comment holding `//`, both as written, and `/* ... */` for a sum with a line comment. Regression test for a `//`
inside a literal being taken as a line comment, which showed the concatenated value `"http://xy"`. Tested by
`ClangAstParser_Parse_MultiLineDefaultsWithSlashes_ReturnedAsWrittenUnlessLineComment`.

**Variadic functions and parameter packs**: Verifies that `Format`, the `VariadicLogger` constructor (with its default
`0`), and the `const` method `Log` are variadic, and that `FormatArgs` and `ForEachCallback` are not and keep the pack
types `Args &&...` and `Ts (*)(int)...`. Tested by `ClangAstParser_Parse_VariadicAndPackParameters_ReturnedAsDeclared`.

**Declarator return types**: Verifies that in `FunctionDeclaratorFixtures.h` `declarator_handler`, `declarator_row`,
`declarator_factory`, `handler`, `row`, and `operator()` return `void (*)(int)`, `int (&)[3]`,
`void (*(*)(double))(char)`, `void (*)(int)`, `int (&)[3]`, and `void (*)(int)`, that `declarator_method`'s return type
ends with `DeclaratorReturnTarget::*)(int)` (clang 18 qualifies the class), and that `flush`, declared
`noexcept(sizeof(int) == 4)`, returns `void`. Regression test for return types such as `void (*(int))` (issue #139).
Tested by `ClangAstParser_Parse_DeclaratorReturnTypes_ReturnTypeIsAbstractDeclarator`.

**Member pointer into a parenthesized template argument**: Verifies that `declarator_box_method`, which returns a
member-function pointer into `DeclaratorReturnBox<(1 > 2)>`, has a return type starting with `void (` and ending with
`DeclaratorReturnBox<(1 > 2)>::*)(int)`, no parameters, and no qualifiers. Regression test for the parenthesis inside
the class's template argument being taken as the parameter list, which gave the heading
`void declarator_box_method() (int)`. Tested by
`ClangAstParser_Parse_MemberPointerIntoParenthesizedTemplate_ReturnTypeIsAbstractDeclarator`.

**Trailing return types**: Verifies that `declarator_trailing` and the `const` method `trailing_handler` are flagged as
trailing-return declarations with the return type `void (*)(int)`, and that `declarator_handler` is not. Tested by
`ClangAstParser_Parse_TrailingReturnTypes_FlaggedWithDeclaredReturnType`.

**Qualifiers after the parameter list**: Verifies the qualifiers `const noexcept` (`handler`), `&&` (`row`),
`noexcept(sizeof(int) == 4)` (`flush`), `const` (`value`), and none (`deleted_handler`). Tested by
`ClangAstParser_Parse_FunctionQualifiers_ReturnedAfterParameterList`.

**Attributes among the qualifiers**: Verifies that in an inline header the free function `attributed_exit`, declared
`noexcept __attribute__((noreturn))`, has the return type `void` and the qualifiers `noexcept`, and that the method
`Stopper::stop`, declared `const noexcept __attribute__((noreturn))`, has the return type `void` and the qualifiers
`const noexcept`, without the `__attribute__((noreturn))` clang prints in their function types. Tested by
`ClangAstParser_Parse_AttributedFunctionTypes_QualifiersWithoutAttribute`.

**Virtual specifiers**: Verifies that the pure `virtual_handler` is virtual and pure, `value` virtual and not pure,
`static_handler` static, `deleted_handler` deleted, and that in `DeclaratorReturnDerived` `virtual_handler` is an
override (not virtual, not final) and `value` final (not override). Regression test for `virtual`, which was read from
an `isVirtual` key clang never writes. Tested by `ClangAstParser_Parse_VirtualSpecifiers_Returned`.

**Conversion functions**: Verifies that `operator bool` of `DeclaratorReturnWidget` is returned as one conversion
member with the return type `bool` and the qualifiers `const noexcept`, and that `operator()` is not a conversion.
Regression test for non-template conversion functions, which were not returned. Tested by
`ClangAstParser_Parse_ConversionFunction_ReturnedAsConversionMember`.

**Explicit constructors and conversions**: Verifies that in `ExplicitSpecifierFixtures.h` the `ExplicitWidget`
constructors taking `int`, `char` (`constexpr explicit`), `bool` (`explicit constexpr`), `short` (a comment between
`explicit` and the name), `long` (after the macro `FIXTURES_INLINE`), and `float` (deleted), the constructor
template, and the conversions `operator bool` (after `[[nodiscard]]`, which clang 22 includes in the range and clang
18 does not), `operator long` (after `virtual`), and the conversion template `operator T *` have the explicit
specifier `explicit`; that the constructors taking `double` and `unsigned int` (with `explicit` only in a comment) and
`operator int` have none; and that `ExplicitDerived`, which inherits the constructors, has `explicit` on the `int`
constructor and none on the `double` one; and that the `short` and `unsigned int` constructors keep the summaries of
their `///` comments, because a plain comment between the start of a declaration and its name is not a doc comment and
no longer hides the comment above it, as the `int` constructor keeps its doc comment. Regression test for the
explicit specifier, which was never returned, and (#187) for the hidden doc comments.
Tested by `ClangAstParser_Parse_ExplicitConstructorsAndConversions_ReturnExplicitSpecifier`.

**Conditional explicit**: Verifies that in the C++20 `ConditionalExplicitFixtures.h` the `ConditionalBox<T>`
constructors have the explicit specifiers `explicit(sizeof(T) > 4)`, `explicit(true)`, `explicit(false)`, and
`explicit(false)` again for `explicit /* c */ (false)` (a comment between the keyword and the condition),
`explicit((sizeof(")") == 2))` (nested parentheses around a string literal holding `)`), the two-line condition joined
as `explicit(sizeof(T) > 2 && sizeof(T) < 16)`, `explicit(/* ... */)` for a condition holding a line comment, and
`explicit(sizeof(U) != sizeof(T))` on the constructor template; that `operator bool` has `explicit(sizeof(T) == 4)`;
and that `operator long`, after `[[nodiscard("explicit is not needed")]]`, has none; and that the `short` constructor
and the three-value constructor (whose condition holds a line comment) keep the summaries of their `///` comments,
because the plain comments in them are not doc comments, as the `long` constructor keeps its doc comment.
Regression test for the explicit specifier, which was never returned, for a comment before the condition, which
gave a plain `explicit`, and (#187) for the doc comments those plain comments hid. Tested by
`ClangAstParser_Parse_ConditionalExplicit_ReturnedAsWritten`.

**Conversion templates named with declared types**: Verifies that in `ConversionTemplateFixtures.h` the conversions of
`ConversionWidget` are named `operator T *`, `operator const T &`, `operator size_type`, and `operator auto` (the
placeholder, not the deduced `int`); those of `ConversionBox<T>` `operator pointer`, `operator T`, `operator U *`, and
`operator ConversionPair<T, U>`; those of its nested class template `Inner<U>` `operator V &` and `operator U`, and of
its nested class `Node` `operator T`; those of the partial specialization `ConversionBox<T *>` `operator T *` and
`operator U`; that of `ConversionTuple<Ts...>` `operator U`; and that no member of any class in the header has a name
containing `type-parameter-`. Regression test for conversion names, which used clang's canonical spelling
(`operator type-parameter-0-0 *`, `operator unsigned long`). Tested by
`ClangAstParser_Parse_ConversionTemplates_NamedWithDeclaredTypes`.

**Literal template-argument returns**: Verifies that in `LiteralTemplateArgumentFixtures.h` the free functions
`literal_open_handler`, `literal_close_handler`, `literal_less_handler`, `literal_greater_handler`,
`literal_comma_handler`, `literal_quote_handler`, `literal_backslash_handler`, `literal_wide_handler`,
`literal_utf16_handler`, and `literal_utf32_handler` return `LiteralBox<'('> (*)(double)` and the like (with the
literal as clang spells it, escapes and prefixes kept), each with one `int` parameter and no qualifiers; that
`literal_method`'s return type starts with `void (` and ends with `LiteralBox<'('>::*)(int)`; that `literal_trailing`
is a trailing-return declaration returning `LiteralBox<'('> (*)(int)`; and that `LiteralWidget::handler` returns
`LiteralBox<')'> (*)(int)` with the qualifiers `const noexcept`. Regression test for a `(` or `)` inside a character
literal being taken for a real parenthesis, which kept the whole spelling as the return type. Tested by
`ClangAstParser_Parse_LiteralTemplateArgumentReturns_ReturnTypeIsAbstractDeclarator`.

**Literal parentheses in parameter types**: Verifies that `literal_take_open`, `literal_take_row`,
`literal_take_char`, `literal_take_text`, and `literal_defaults` return `void`, that the first four have the
parameter types `LiteralBox<'('> (*)(int)`, `LiteralBox<')'> (&)[3]`, `decltype(')')`, and `decltype("a)b")`, and
that `literal_defaults` keeps its nine parameter types. Regression test for return types such as `void)`. Tested by
`ClangAstParser_Parse_LiteralParenthesesInParameterTypes_ReturnTypeAndParametersKept`.

**Literal in an exception specification**: Verifies that `literal_flush`, declared
`noexcept(sizeof(LiteralBox<')'>) > 0)`, returns `void` with that specification whole as its qualifiers. Tested by
`ClangAstParser_Parse_LiteralInExceptionSpecification_QualifiersKept`.

**Literal template-argument conversions**: Verifies that the conversions of `LiteralWidget` are named
`operator LiteralBox<'('>` (explicit specifier `explicit`) and `operator LiteralBox<'<'>`, both `const`. Regression
test for the name `operator LiteralBox`, which clang reports in both versions. Tested by
`ClangAstParser_Parse_LiteralTemplateArgumentConversions_NamedWithDeclaredTypes`.

**Literal default arguments**: Verifies that the defaults of `literal_defaults` are returned as written:
`LiteralBox<'('>{}`, `LiteralBox<'>'>{}`, `"a)b"`, `'('`, `')'`, `'<'`, `'>'`, `","`, and `R"x(q)")x"`. Tested by
`ClangAstParser_Parse_LiteralDefaultArguments_ReturnedAsWritten`.

**Literal template-argument specializations**: Verifies that the explicit specializations `LiteralBox<'>'>` and
`LiteralBox<')'>` are returned with those names and marked as specializations, beside the primary `LiteralBox`.
Regression test for the names `LiteralBox<'>` and `LiteralBox<...>`. Tested by
`ClangAstParser_Parse_LiteralTemplateArgumentSpecializations_NamedAsWritten`.

**Comparison template-argument types spelled as written**: Verifies that in `ComparisonTemplateArgumentFixtures.h` the
fields of `ComparisonHolder` have the types `ComparisonBox<(1 > 2)>[2]`, `ComparisonBox<(1 < 2)>[2]`,
`ComparisonNumberBox<(comparison_shift >> 1)>[2]`, `ComparisonPairBox<int, (3 > 2)>[2]`,
`ComparisonTypeBox<ComparisonBox<(1 > 2)>>[2]`, `ComparisonBox<1 < 2>[2]`, `ComparisonNumberBox<1 << 2>[2]`,
`ComparisonBox<comparison_low <= comparison_high>[2]`, and `ComparisonBox<(1 > 2)> (*)(int)`, and the fields of the
class template `ComparisonBounds` the types `ComparisonTypeBox<int[N > 1 ? 1 : 2]>[2]`,
`ComparisonTypeBox<int[N < 2 ? 1 : 2]>[2]`, and `ComparisonTypeBox<int[N < 2 ? 1 : 2]> (*)(int)`. Tested by
`ClangAstParser_Parse_ComparisonTemplateArgumentTypes_SpelledAsWritten`.

**Comparison template-argument returns**: Verifies that `comparison_row` returns `ComparisonBox<(1 > 2)> (&)[2]`
with no parameters; that `comparison_less_handler`, `comparison_unparenthesized_handler`, and
`ComparisonBounds::less_handler` return `ComparisonBox<(1 < 2)> (*)(double)`, `ComparisonBox<1 < 2> (*)(double)`, and
`ComparisonBox<N < 2> (*)(double)` with one `int` parameter; that `ComparisonBounds::greater_method` returns a member
pointer ending in `ComparisonTypeBox<int[N > 1 ? 1 : 2]>::*)(int)` with no parameters and no qualifiers; and that the
parameters of `take_less`, `take_unparenthesized`, and `take_less_row` keep their declarator types. Regression test
for the unparenthesized `<` that kept the template arguments open, so the parameter list was not found, and for the
bracketed `>` that hid the member-pointer group. Tested by
`ClangAstParser_Parse_ComparisonTemplateArgumentReturns_ReturnTypeIsAbstractDeclarator`.

**Comparison template-argument specializations**: Verifies that the four explicit specializations of
`ComparisonSelector` are named `ComparisonSelector<ComparisonTypeBox<int[2 > 1]>>`,
`ComparisonSelector<ComparisonBox<bool{2 > 1}>>`, `ComparisonSelector<ComparisonBox<(1 > 2)>>`, and
`ComparisonSelector<ComparisonNumberBox<1 << 2>>`, and that the explicit specialization
`ComparisonSelector<ComparisonTypeBox < int > >` and the partial specialization
`ComparisonSelector<ComparisonTypeBox < T * > >`, whose template-ids are written with spaces around their angle
brackets, fall back to clang's arguments: `ComparisonSelector<fixtures::ComparisonTypeBox<int>>`, and
`ComparisonSelector<fixtures::ComparisonTypeBox<T *>>` (clang 22) or `ComparisonSelector<ComparisonTypeBox<T *>>`
(clang 18). Regression test for names that lost their last `>` or fell back to the canonical
`ComparisonSelector<fixtures::ComparisonNumberBox<4>>`, and for the spaced template-ids that were named
`ComparisonSelector<ComparisonTypeBox < int>`. Tested by
`ClangAstParser_Parse_ComparisonTemplateArgumentSpecializations_NamedAsWritten`.

**Preprocessor-split specialization heads**: Verifies, in an inline header, that the partial specialization
`holder<T, N, true>`, whose base clause is chosen by an `#if`/`#else` continued over two lines after a line comment
holding a quote and a `>`, and the explicit specialization `holder<int, 2, false>`, whose `final` sits in an
`#ifdef` after a block comment and with a comment over two lines on the directive, are named with all their
arguments. Regression test for Boost's `empty_value<T, N, true>`, named `empty_value<T>`. Tested by
`ClangAstParser_Parse_PreprocessorSplitSpecializationHeads_NamedWithAllArguments`.

**Macro-qualified specialization arguments**: Verifies, in an inline header, that explicit specializations whose
arguments are qualified by a macro are named as clang resolves them (`formatter<spec::stopwatch>`,
`pair_of<int, spec::inner::lap>`, `with_default<spec::stopwatch>` with its comment dropped and its default argument
left out, and `formatter<spec::pair_of<spec::stopwatch, int>>` for a nested argument), one qualified by a namespace
alias too (`with_default<spec::inner::lap>`), while `formatter<inner::lap>`, the expression argument
`flag<(sizeof(inner::lap) > 0)>`, and the literal argument `letter<':'>` stay as written; and that a variable template
specialization (`size_v<spec::stopwatch>`) and a function template specialization (`<spec::stopwatch>`) are resolved
the same way. Regression test for `formatter<SPDLOG_NAMESPACE::stopwatch>`. Tested by
`ClangAstParser_Parse_MacroQualifiedSpecializationArguments_NamedAsClangResolves`.

**Comparison template-argument variable specializations**: Verifies that the variable template `comparison_selected`
has three specializations: `comparison_selected<ComparisonBox<(1 > 2)>>`, named as written, and the explicit and
partial specializations whose template-ids are written with spaces around their angle brackets, which fall back to
clang's arguments: `comparison_selected<fixtures::ComparisonTypeBox<int>>`, and
`comparison_selected<fixtures::ComparisonTypeBox<T *>>` (clang 22) or `comparison_selected<ComparisonTypeBox<T *>>`
(clang 18). Regression test for the spaced template-ids that were named `comparison_selected<ComparisonTypeBox < int>`.
Tested by `ClangAstParser_Parse_ComparisonTemplateArgumentVariableSpecializations_NamedAsWrittenOrByClang`.

**Comparison default arguments**: Verifies that the defaults of `ComparisonHolder::configure` are
`(comparison_low < comparison_high)` and `(comparison_low > comparison_high)`, and that `comparison_take` keeps its
callback type `ComparisonBox<(1 > 2)> (*)(int)` and the default `(comparison_low < comparison_high) ? 1 : 2`. Tested
by `ClangAstParser_Parse_ComparisonDefaultArguments_ReturnedAsWritten`.

**Apostrophes in comments inside specialization arguments**: Verifies that in an inline header the explicit
specializations `Box<'>' /* it's the last */>` and `Box<'y' // isn't a digit` (with the closing `>` on the next line)
are named `Box<'>'>` and `Box<'y'>`: the apostrophe in a comment opens no character literal, and each comment is
replaced by a space before whitespace is collapsed and trimmed inside the outer brackets, so a line comment cannot
comment out the closing `>`. Tested by
`ClangAstParser_Parse_SpecializationArgumentsWithCommentApostrophes_NamedAsWritten`.

**Whitespace inside a string specialization argument**: Verifies that in an inline C++20 header the explicit
specialization written `TextBox<  "a  b"` (with the closing `>` on the next line) is named `TextBox<"a  b">`: the
whitespace outside the literal is collapsed and trimmed, and the two spaces inside it are kept. Regression test for
the name `TextBox<"a b">`. Tested by `ClangAstParser_Parse_StringTemplateArgumentSpecialization_LiteralWhitespaceKept`.

**String template-argument returns**: Verifies that in the C++20 `StringTemplateArgumentFixtures.h`
`text_close_handler`, `text_escaped_handler`, `text_comma_handler`, and `utf8_open_handler` return
`TextBox<"a)b"> (*)(double)`, `TextBox<"x\"(y"> (*)(double)`, `TextBox<","> (*)(double)`, and
`Utf8LiteralBox<u8'('> (*)(double)`; that `text_take` returns `void` with the parameter type
`TextBox<"a)b"> (*)(int)`; and that `text_defaults` returns `void` with the parameter types `TextBox<"a)b">` and
`TextBox<",">` and the defaults `TextBox<"a)b">{}` and `TextBox<",">{}`. Tested by
`ClangAstParser_Parse_StringTemplateArgumentReturns_ReturnTypeIsAbstractDeclarator`.

**Whitespace inside a string in an exception specification**: Verifies that `text_spaced_check`, declared
`noexcept(sizeof(TextBox<"a  b">) > 0)` in the C++20 `StringTemplateArgumentFixtures.h`, returns `void` with that
specification as its qualifiers, the two spaces inside the string kept (clang 18 and 22 keep them in `qualType`).
Regression test for the qualifiers `noexcept(sizeof(TextBox<"a b">) > 0)`. Tested by
`ClangAstParser_Parse_StringTemplateArgumentInExceptionSpecification_LiteralWhitespaceKept`.

**Redeclared function returned once**: Verifies that `redeclared_sum`, declared as `int redeclared_sum(int, int = 2);`
without a comment and then defined with documented parameters `a` and `b`, is returned once with the parameter names
`a` and `b`, the default `2`, and the summary `Adds two values.`. Tested by
`ClangAstParser_Parse_RedeclaredFunction_ReturnedOnceWithLaterNamesAndDoc`.

**Redeclared variable, enum, and typedef returned once**: Verifies that the `extern` variable `redeclared_counter` and
its definition, the opaque enum `RedeclaredMode` and its definition (with the values `First` and `Second`), and the
repeated `typedef` `redeclared_handle_t` are each returned once with their summaries, and that the variable has the
qualifiers of its `inline` definition (no storage class, `IsInline` set). Tested by
`ClangAstParser_Parse_RedeclaredVariableEnumAndTypedef_ReturnedOnce`.

**Redeclared function template returned once**: Verifies that `redeclared_identity`, declared and then defined, is
returned once with the template parameter `T` and its summary. Tested by
`ClangAstParser_Parse_RedeclaredFunctionTemplate_ReturnedOnce`.

**Redeclaration in a reopened namespace**: Verifies that `redeclared_scale`, declared in one `namespace fixtures`
block and defined in a later one, is returned once with its summary. Tested by
`ClangAstParser_Parse_RedeclarationInReopenedNamespace_ReturnedOnce`.

**Module-cleanup macro returned once**: Verifies that `ModuleCleanup`, declared with the macro fixture's module-cleanup
macro, which mirrors CppUnitTest.h's `TEST_MODULE_CLEANUP` (a `__stdcall` prototype, a fixed-name guard, and the
`__stdcall` definition head), is returned once with the return type `void` and the comment above the macro use, and that
no `_ONLY_ONE_` guard is returned. Regression test for the function being listed twice. Tested by
`ClangAstParser_Parse_MacroModuleCleanup_ReturnedOnceWithVoidReturn`.

**Member function templates returned once**: Verifies that `TemplateMemberWidget` in `MemberTemplateFixtures.h` has one
`as` (return type `T`, parameter `typename T`, `@tparam` text `The target type.`), one static `make` with the
parameters `typename T` and `int N = 2` and the parameter type `T`, one constructor template with parameter `U`, and
a protected `protected_as`. The fixture's inline function instantiates `as<int>` and `make<long>`, so the test
fails if an instantiation (which clang 18 does not mark) is returned. Tested by
`ClangAstParser_Parse_MemberFunctionTemplates_ReturnedWithTemplateParameters`.

**Using-declaration of a member template**: Verifies that `TemplateMemberDerived`, a private `TemplateMemberWidget`
subclass, has a public `as` with the template parameter `T` and the using-declaration's summary. Tested by
`ClangAstParser_Parse_UsingDeclaration_MemberFunctionTemplate_AddedToDerived`.

**Typedef-named records**: Verifies that `TypedefRecordFixtures.h` yields the classes `point_t` (fields `x` and `y`
with their docs and the summary `A point in the plane.`), `number_t` (fields `i` and `f`), and `multi_t`, the enum
`power_mode_t` with the values `power_on` and `power_off`, no alias named after any of them, and the alias
`multi_ptr_t` with the underlying type `struct multi_t *`. Tested by
`ClangAstParser_Parse_TypedefNamedRecords_ReturnedAsNamedClassesAndEnum`.

**Class-scope typedef-named records**: Verifies that `TypedefRecordHost` has the nested class `cell_t` with the field
`a` and its summary, the nested enum `cell_kind_t` with the value `cell_empty`, and no type alias. Tested by
`ClangAstParser_Parse_ClassScopeTypedefNamedRecord_ReturnedAsNestedClass`.

**Typedef-named marks**: Verifies that `point_t`, `power_mode_t`, `cell_t`, and `cell_kind_t` are marked
typedef-named, `number_t` has the `union` key, and `TypedefRecordHost` is not marked. Tested by
`ClangAstParser_Parse_TypedefNamedTags_MarkedTypedefNamed`.

**Class keys and bases as written**: Verifies that the classes of `DeclarationFixtures.h` have the keys `struct`,
`union`, and `class` as declared, that `Derived` has the base `Widget` with access `public`, `Crtp` the base
`Base<Crtp>` with no access, `Mixed` the bases `private Point` and `protected virtual Widget`, and `Pack` the pack
expansion `Bs`. Tested by `ClangAstParser_Parse_ClassKeysAndBases_ReturnsWrittenAccessVirtualAndPack`.

**Enum declarations and initializers**: Verifies the scoped keyword and underlying type of `Mode` (`class`,
`unsigned char`), `Flags` (`unsigned`, as written rather than clang's `unsigned int`), `Color` (none), `Level`
(`struct`, `short`), `Phase` (`class` and no underlying type, although clang reports `int` for it), and the nested
`Kind` (`class`, `char`), and the initializers `0x10`, `1u << 0`, `1u << 1`, `1`,
`-1`, and `'a'` as written, with none for an enumerator without an initializer. Tested by
`ClangAstParser_Parse_EnumDeclaration_ReturnsScopedKeywordUnderlyingTypeAndInitializers`.

**Enum base after an attribute or comment**: Verifies that an inline header's `enum [[deprecated]] Legacy : unsigned`,
`enum class [[deprecated]] Tagged /* storage */ : unsigned`, and `Commented`, whose `: unsigned` follows a line
comment, keep the underlying type `unsigned` as written rather than clang's `unsigned int`, that
`enum class [[deprecated]] Plain /* no base */` has no underlying type although clang reports `int` for it, and that
the `deprecated` attribute is still read. Tested by
`ClangAstParser_Parse_EnumBaseAfterAttributeOrComment_ReturnsWrittenUnderlyingType`.

**Inline namespaces**: Verifies that `fixtures::declarations::v1` is marked inline and `fixtures::declarations` is not.
Tested by `ClangAstParser_Parse_InlineNamespace_MarkedInline`.

**Explicit object parameters**: Verifies, in a C++23 inline header, that the `this` parameter of the member function
template `get` and of `val` is marked an explicit object parameter, `get` keeps its `auto &&` return type, and the
ordinary parameter of `plain` is not marked; skipped when the installed clang rejects the header. Tested by
`ClangAstParser_Parse_ExplicitObjectParameter_MarksParameter`.

**Requires-clauses as written**: Verifies that in `DeclarationCpp20Fixtures.h` the leading requires-clauses of `copy`,
`same_size` (written over two lines, returned as `Sized<T> && Sized<U>`), the class template `Box`, the alias template
`BoxOf`, and the variable template `is_boxable`, and the trailing requires-clauses of `sink` and the member `Box::put`,
are returned as written, each only where it is written. Tested by
`ClangAstParser_Parse_RequiresClauses_ReturnsLeadingAndTrailingAsWritten`.

**Abbreviated function templates**: Verifies that `abbreviated(Sized auto x)` and the member `Box::take` have no
template parameters, the parameter type `Sized auto`, and that `mixed` keeps only its written parameter `T`. Tested by
`ClangAstParser_Parse_AbbreviatedFunctionTemplate_OmitsImplicitTemplateParameters`.

**Function template explicit specializations**: Verifies that `max_of<int>` is marked a specialization with the
arguments `<int>`, no template parameters, `constexpr`, and the return type `const int &`, and that the primary
`max_of` has no arguments and the parameter `T`. Tested by
`ClangAstParser_Parse_FunctionTemplateSpecialization_ReturnsTemplateArguments`.

**Defaulted functions**: Verifies that the `= default` constructors of `Defaults` and the defaulted comparison
operators of `Ordered` are marked defaulted and not `constexpr` (clang reports them `constexpr`), and the deleted
assignment is deleted and not defaulted. Tested by `ClangAstParser_Parse_DefaultedFunctions_MarkedDefaulted`.

**Declared return types**: Verifies that `auto deduced()`, `decltype(auto) forward(int &x)`, `const auto &first(...)`,
the free `deduced` and `forward_ref`, and the defaulted `auto operator<=>` return their placeholder as declared, and
`twice` keeps `int`. Tested by `ClangAstParser_Parse_DeducedReturnTypes_ReturnedAsDeclared`.

**Function specifiers as written**: Verifies that `twice` is `static constexpr`, `count` is `inline` only, a member
defined in its class is not `inline`, `max_of` is `constexpr`, the free `deduced` is `inline` only, and `answer` is
`consteval` and not `constexpr`. Tested by `ClangAstParser_Parse_FunctionSpecifiers_ReturnsWrittenSpecifiersOnly`.

**Function heads with attributes and macros**: Verifies that the placeholder return type and the `constexpr` and
`inline` specifiers are read past a leading `[[nodiscard]]`, an empty macro, an empty function-like macro, a GNU
`__attribute__`, and a `[[deprecated("use constexpr auto")]]` whose argument names keywords, that an `inline` a macro
produces is seen, and that `auto` in a comment does not count. Tested by
`ClangAstParser_Parse_FunctionHeadsWithAttributesAndMacros_ReadAsWritten`.

**Macro-produced specifiers**: Verifies, in a C++20 inline header, that a function declared through a macro that
expands to `constexpr` is `constexpr` (also after another macro that expands to `inline`), one declared through a
macro that expands to `consteval` is `consteval` and not `constexpr`, one after a macro that expands to nothing is
neither, a `constexpr` in an inactive `#if` branch of an `inline` function's head is not taken, a defaulted
constructor is not `constexpr`, and a variable declared through the `constexpr` macro is `constexpr`. Regression test
for `FMT_CONSTEXPR` functions shown without `constexpr`. Tested by
`ClangAstParser_Parse_MacroProducedSpecifiers_ReturnedAsDeclared`.

**Declaration specifiers as written**: Verifies, in a C++20 inline header, that a `static inline` data member is
`inline` and a `static constexpr` one is not (clang reports it inline), that `mutable`, `thread_local`, and
`constinit` are kept, that a bit-field's width is `2 + 1` as written, that `static constexpr auto value = V;` keeps
the type `auto` and the value `V`, that a namespace-scope `constinit` variable has the value `0`, and that a
namespace-scope `static` function is static. Tested by
`ClangAstParser_Parse_DeclarationSpecifiers_ReturnsWrittenSpecifiersOnly`.

**Attributes**: Verifies `nodiscard`, `nodiscard("why")`, `noreturn`, `deprecated` with and without a message (the
message unescaped, the spelling as written), the GNU `warn_unused_result` as `nodiscard`, no attributes on a plain
function, and the attributes of a class, a data member, an enumeration, and a variable. Tested by
`ClangAstParser_Parse_Attributes_ReturnsSpellingsAndDeprecationMessage`.

**Literal values as written**: Verifies that `3.14159`, `0x10`, `2.71828`, and `-0x1` are returned as written and a
computed `2 * 21` is not returned. Tested by `ClangAstParser_Parse_LiteralValues_ReadAsWritten`.

**Several code examples**: Verifies that two `@code` blocks are returned in order with their languages (`cpp`, `py`)
and the text between them is a details paragraph. Tested by
`ClangAstParser_Parse_MultipleCodeBlocks_ReturnsEachInOrder`.

**Empty code examples**: Verifies that an empty `@code` block and one with only `{.py}` are kept as empty examples
(`cpp` and `py`). Tested by `ClangAstParser_Parse_EmptyCodeBlocks_KeptAsEmptyExamples`.

**Parameter directions**: Verifies `in`, `out`, and `in,out` for `@param[in]`, `@param[out]`, and `@param[in,out]`, and
no direction for a plain `@param`. Tested by `ClangAstParser_Parse_ParamDirections_Returned`.

**Link commands**: Verifies that `\link Widget the widget\endlink` inside `@brief` gives `the widget (`Widget`)` with
the rest of the line and the next line in the summary and a later `@param` line as a details paragraph, that
`\link Paint \endlink` in a block comment gives the code span alone with the paragraph after a blank line kept (and
escaped), and that an unclosed `\link` ends at its line. Tested by
`ClangAstParser_Parse_LinkCommand_RendersTextAndTarget`.

**Escaped doc text**: Verifies `A angle \<T\> and a \< b && c \> d.`, that backtick code spans (also ones clang splits
at `<` and `&`), `*care*`, a Markdown link, `_this_`, `&amp;`, and list markers pass through while `@b bold` still
converts, that a stray `&b` and an unterminated span are escaped, that the clang 18 `@throws` name is not escaped, and
that a see-also text has its `<` escaped. `EscapeProseText` escapes only `<`, `>`, and an `&` that starts no entity
reference, and `UnescapeMarkdown` reverses only those escapes. Tested by
`ClangAstParser_Parse_DocText_EscapedOutsideCodeSpans`, `ClangAstParser_EscapeProseText_HtmlSignificantOnly_Escaped`,
`ClangAstParser_Parse_InlineEmphasis_RendersMarkdownEmphasis` (`Plain **raw** text.`), and
`ClangAstParser_Parse_SeeAlsoTemplateAndOperatorNames_KeepsTextAsWritten`.

**Heading syntax escaped**: Verifies that a paragraph starting with `#` and a raw `<h2>` tag are escaped while `<h3>`
in a code span is kept, and that `EscapeHeadingSyntax` escapes a leading `#` (also indented) and raw heading tags but
not inside code spans (also across lines) or fenced blocks, and leaves escaped text alone. Tested by
`ClangAstParser_Parse_DocText_HeadingSyntaxEscaped` and `ClangAstParser_EscapeHeadingSyntax_ProseOnly_EscapesHeadings`.

**Plain comments not documentation**: Verifies, in an inline header, that a `// Copyright` line above a namespace, a
`// TODO` line and a `/* plain */` block above functions, a trailing `// NOLINT(...)` on a field, and a
`// int removed;` line above a field give no doc comment; that a `// NOLINTNEXTLINE` line between a `/// Doc.` comment
and its function is not part of the summary `Doc.`; and that `///`, `//!`, `/** */`, `/*! */`, and the trailing
`///<` and `//!<` forms still give their summaries. Regression test (#187) for plain comments published as
documentation. Tested by `ClangAstParser_Parse_PlainComments_NotDocumentation`.

**Separator banners not documentation**: Verifies, in an inline header, that a `/////` banner around a plain
`// Section` line, a `/*****` star banner block, and a `//// Four slashes.` line give no doc comment, that a `/// Framed
doc.` line between two `/////` lines has the summary `Framed doc.` and no details, and that `/** Reads /usr/share/data.
*/` keeps its slash. Regression test (#187) for banner lines, which clang reads as doc comments, published as
documentation. Tested by `ClangAstParser_Parse_SeparatorBanners_NotDocumentation`.

**Star banner without a space not documentation**: Verifies, in an inline header, that `/***text */` and
`/***Banner***/` give no doc comment, while `/** *Emphasis* first. */` has the summary `*Emphasis* first.`.
Regression test (#187 review) for an extra star recognized only before whitespace. Tested by
`ClangAstParser_Parse_StarBannerWithoutSpace_NotDocumentation`.

**Star after a command is documentation**: Verifies, in an inline header, that `/// @brief *Important* operation.` and
`///@brief*Tight* operation.` keep their summaries and that a comment opening with `///@code` whose line is `*p = 1;`
returns that example. Regression test (#187 review) for a star in a command's text or code read as a star banner.
Tested by `ClangAstParser_Parse_StarAfterCommand_IsDocumentation`.

**Markdown fenced code blocks**: Verifies, in an inline header, that a ```` ```cpp ```` block holding
`std::vector<int>`, `a && b`, `'\t'`, and a blank line, and a `~~~` block without a language are returned as the code
examples (`cpp`, with their lines as written) in source order, that the details are `Before the fence.` and
``After the fence, `'\n'` stays code.`` without fences (the escape in the code span kept), and that in a `/** */`
comment a ```` ```{.py} ```` fence in the first paragraph ends the summary `Javadoc summary`, gives a `py` example, and
leaves `Text after.` as the details. Regression test (#187) for code blocks flattened into prose. Tested by
`ClangAstParser_Parse_MarkdownFencedCodeBlock_ReturnedAsExample`.

**Markdown indented code blocks**: Verifies, in an inline header, that a paragraph indented four columns past the prose
after a blank line (`#include <repro.h>` and a second line) is returned as one `cpp` example with `<` unescaped, while
an indented paragraph after a list item and a prose line wrapped with deeper indentation stay in the details.
Regression test (#187) for indented code flattened into prose. Tested by
`ClangAstParser_Parse_MarkdownIndentedCodeBlock_ReturnedAsExample`.

**Markdown indented code blocks in source columns**: Verifies, in an inline header, that in an indented `/** Creates…`
comment an unmarked second paragraph aligned with the text after the opener stays in the details with no example, and
that in a `*` comment `code();` indented four columns past ` *  Details.` is returned as the example `code();`
without a leading space. In `/**` comments indented with two tabs, an unmarked paragraph after the same two tabs and
four spaces, or after three tabs, stays in the details with no example (a tab counts as one column, as clang counts
it), and one after two tabs and eight spaces is returned as the example `code();`. Regression test (#187) for
indentation measured past the comment markers. Tested by
`ClangAstParser_Parse_MarkdownIndentedCodeBlock_MeasuredInSourceColumns`.

**Markdown indented code block in a details command**: Verifies, in an inline header, that an indented block after a
blank line in the text of `@details Details text.`, of a `@remarks` whose text starts on the next line, and of an
empty `@details` line is returned as a code example (`code_one();`, `code_two();`, `code_three();`), while the
command's text stays in the details. Regression test (#187 review) for indented code in command-owned details.
Tested by `ClangAstParser_Parse_MarkdownIndentedCodeBlock_InDetailsCommand_ReturnedAsExample`.

**C++ prose brackets not links**: Verifies, in an inline header, that `operator[](3)`, `[](3)`, and `handlers[i](x)`
are returned with an escaped bracket (`operator\[](3)`), that `[the guide](group__Foo.html#a1)` and
`<a href="classFoo.html">Foo</a>` are returned as their text, that links to `https:` targets and a code span
`` `a[i](x)` `` are kept, and that the see-also text of `@sa operator[](int)` unescapes to `operator[](int)`.
Regression test (#187) for C++ text and Doxygen page links rendered as broken links. Tested by
`ClangAstParser_Parse_CppProseBrackets_NotLinks`.

**Doxygen percent prefix removed**: Verifies, in an inline header, that `%Matrix`, `(%Eigen::Array)`, and `**%Bold**`
lose the prefix, while `50%`, `%d`, `%lu`, `%Y`, the code span `` `{:%Y}` ``, `@c %Foo`, `\%Kept`, and `%d` in a
`@code` block keep it. Regression test (#187) for the prefix shown as written. Tested by
`ClangAstParser_Parse_DoxygenPercentPrefix_Removed`.

**Doxygen prose rewrite**: Verifies that `RewriteDoxygenProse` escapes the bracket of `operator[](3)`, `[](3)`,
`v[i](x)`, `a[1][2](x)`, `f()[0](y)`, and `a\<int\>[0](x)`, but not after the raw `>` of `<b>`; leaves an escaped `\[`
and images alone; replaces links to relative `.html`
and `.htm` pages (also in angle brackets, with `#` or `?`) by their text, removing a percent prefix in that text; keeps
links with a scheme, to other files, and to anchors; removes the percent prefix only before a word that is not a
conversion and not after a letter, digit, `%`, or `\`; leaves code spans and fenced blocks alone (a blank line ends an
unclosed span); and is idempotent. Tested by `ClangAstParser_RewriteDoxygenProse_LinksAndPercent_RewrittenOutsideCode`.

**Percent prefix kept only for conversions**: Verifies that `RewriteDoxygenProse` removes the prefix of the one-letter
words `%Q` and `%K`, which are no conversion, and keeps `%d`, `%s`, `%zu`, `%Y`, `%m`, `%H`, and `%Ey`. Regression test
(#187 review) for every one-letter word keeping its prefix. Tested by
`ClangAstParser_RewriteDoxygenProse_OneLetterNonConversion_PrefixRemoved`.

**Member class template specializations**: Verifies that `SpecializationHost` has the nested primary `inner`, the
explicit specialization `inner<int>` (no parameters, the field `number`, its own summary), and the partial
specialization `inner<T*>` (parameter `T`). Tested by
`ClangAstParser_Parse_MemberClassTemplateSpecializations_ReturnedAsNestedSpecializations`.

**Macro-named member partial specialization**: Verifies that `SpecializationTemplateHost<A>` has one nested
specialization, the partial specialization of its member class template `pair_inner` whose name is spelled through the
macro `FIXTURES_SPEC_PAIR_INNER`, so its arguments cannot be read from the header, named `pair_inner<A, C *>` with the
own parameter `C`. Regression test for the fallback that renamed only depth-0 canonical parameters, and after the
specialization's own parameters, which gave `pair_inner<C, type-parameter-1-0 *>`. Tested by
`ClangAstParser_Parse_MacroNamedMemberPartialSpecialization_NamesParametersOfEachDepth`.

**Macro-written partial specialization names a dependent template-id unqualified**: Verifies, on an inline header,
that the partial specialization `type_constant` written through a macro with the argument `view<Char>` (`view` in
an enclosing inline namespace) is named `type_constant<view<Char>, Char>`, and the explicit specialization written
through a macro with `view<char>` is named `type_constant<outer::view<char>, char>`. Regression test for the name
(and page path) that clang 22 qualified and clang 18 did not. Tested by
`ClangAstParser_Parse_MacroWrittenPartialSpecialization_DependentTemplateIdUnqualified`.

**Class template constructors named without template arguments**: Verifies, on an inline header, that the
constructor of the class template `A` is named `A` and that of the partial specialization `box<U, M, true>` is named
`box`. Regression test for the names `A<T>` and, with clang 18, `box<type-parameter-0-0, M, true>`. Tested by
`ClangAstParser_Parse_ClassTemplateConstructors_NamedWithoutTemplateArguments`.

**Variable template specializations**: Verifies that `MemberSpecializationFixtures.h` yields the primary `spec_size_v`,
the explicit specialization `spec_size_v<int>` (value `4`, no parameters, its summary), and the partial specialization
`spec_size_v<T*>` (value `8`, parameter `T`), and no other `spec_size_v` entry, although the fixture also has the
explicit instantiation `spec_size_v<long>` and the implicit instantiations `spec_size_v<char>` and `spec_size_v<int*>`;
clang 18 marks neither, and the instantiation of the partial specialization takes its location and range. Tested by
`ClangAstParser_Parse_VariableTemplateSpecializations_ReturnsExplicitAndPartialOnly`.

**Using-declarations of base types**: Verifies that `UsingTypeDerived` in `UsingDeclarationFixtures.h` has the type
aliases `value_type`, `node`, `kind`, and `size_type` in declaration order, that `value_type` aliases
`UsingTypeBase::value_type` with the using-declaration's summary, that the undocumented `using UsingTypeBase::node;`
takes the summary of the base `node`, and that `size_type` aliases `UsingTypeBase::size_type`. Tested by
`ClangAstParser_Parse_TypeUsingDeclarations_ReturnedAsClassAliases`.

**Using-declaration of a base member template in another header**: Verifies that `UsingTypeDerived` has the member
`convert` that `using UsingTypeBase::convert;` names, with the template parameter `typename U` as written in
`UsingDeclarationBaseFixtures.h` (not text read from the derived class's header at the base's offsets) and the
using-declaration's summary. Tested by
`ClangAstParser_Parse_UsingDeclaration_BaseTemplateInOtherHeader_ReadsParametersFromBaseHeader`. **Inheriting
constructors**: Verifies that `UsingTypeDerived` has exactly four constructors, all named `UsingTypeDerived`: the public
`(int)` with the using-declaration's summary, the template `(T *)` with the template parameter `typename T` as written
in the base's header, the protected `(const char *)`, and its own `(int, double)` with its own summary, which hides the
inherited one, and that the base copy, move, and default constructors are not added. The fixture's inline function uses
the inherited constructors, so clang 18 and clang 22 both declare them in the derived class. Tested by
`ClangAstParser_Parse_InheritingConstructors_ListedOnDerivedWithBaseAccess`.

**Dependent using-declarations**: Verifies that `DependentDerived` has the using-declarations
`using DependentBase<T>::run;`, `using typename DependentBase<T>::value_type;`, and
`using DependentBase<T>::DependentBase;` as written, with the names `run`, `value_type`, and `DependentBase`,
public access, and the first one's summary. Tested by
`ClangAstParser_Parse_DependentUsingDeclarations_ReturnedAsWritten`.

**Pack-expansion using-declaration**: Verifies that `Overloaded<Ts...>` has the single using-declaration
`using Ts::operator()...;` with its ellipsis, which clang's range leaves out, and the name `operator()`. Tested by
`ClangAstParser_Parse_PackExpansionUsingDeclaration_KeepsEllipsis`.

**Conversion using-declaration named after the operator**: Verifies that `ConvertingDerived<T>` has the single
using-declaration `using ConvertingBase<T>::operator UsingTypeBase::size_type;` named
`operator UsingTypeBase::size_type`, not after the last `::` of the conversion type. Tested by
`ClangAstParser_Parse_ConversionUsingDeclaration_NamedAfterOperator`.

**AST output longer than the longest string**: Verifies that when a stand-in for clang prints a translation unit longer
than 1,073,741,791 characters (a class of a header that is not supplied with millions of fields, then a class of the
supplied header), `Parse` returns exactly the class `Widget` of the supplied header, at line 2, with no errors. Tested
by `ClangAstParser_Parse_AstOutputLongerThanMaximumStringLength_ReturnsOwnedDeclarations`.

**Large include that is not supplied**: Verifies, with real clang, that a generated dependency header with 3,000 classes
and 3,000 function templates contributes nothing; that the class of a supplied header included inside the dependency's
`namespace wrap` block is returned in `wrap`, and the function of one included inside its `extern "C"` block in the
global namespace; and that the supplied class `lib::Derived` has the `helper` method and the two constructors that its
using-declarations take from the dependency's base class, named `Derived`, the `(int)` one public and the
`(const char *)` one protected. Tested by `ClangAstParser_Parse_LargeUnownedInclude_ReturnsOnlyOwnedDeclarations`.

**Location before the node's id and kind**: Verifies, on synthetic clang output pruned without running clang, that a
struct of the supplied header whose `loc` comes before its `id` and `kind` keeps its members in the pruned document and
one of a header that is not supplied, printed the same way, loses them (its origin is recorded once the `id` and `kind`
are read); that the early location still moves the replayed file, so a following struct whose location prints no file is
placed in the supplied header and keeps its members; and that a struct of the header that is not supplied, printed in
clang's order, loses its members but keeps its name. Tested by
`ClangAstParser_ReadAstDocument_LocationBeforeIdAndKind_KeepsMembers`. With a stand-in for clang printing the same
output, `Parse` returns the early-`loc` struct `Widget` with its field `WidgetField` at line 1, and `Gadget`, but
neither struct of the header that is not supplied, with no errors. Tested by
`ClangAstParser_Parse_LocationBeforeIdAndKind_ReturnsOwnedClassWithMembers`.

**File path with a NUL character**: Verifies, on synthetic clang output pruned without running clang, that a struct
whose location names a path holding a NUL character (a path no file system accepts) is treated as not owned and loses
its members without an error, and that a struct of the supplied header after it keeps its members. A regression test
for a defect found by fuzzing, whose input is kept as a seed of the fuzz corpus. Tested by
`ClangAstParser_ReadAstDocument_FilePathWithNulCharacter_IsNotOwned`.

**Location values of an unexpected JSON type**: Verifies, on synthetic clang output pruned without running clang, that
an `offset` or `line` that is not a number (a string, an object, or an array) and a `file` that is not a string (a
number, `true`, `null`, an object, or an array), in a node's `loc`, its `spellingLoc` and `expansionLoc`, a `range`, or
another object probed as a location, are ignored instead of failing pruning, and that a struct of the supplied header
after them keeps its members. A regression test for a defect of the fuzz target's input class (the first campaign's
oracle accepted the exception), whose inputs are kept as seeds of the fuzz corpus. Tested by
`ClangAstParser_ReadAstDocument_LocationValuesOfUnexpectedType_AreIgnored`.

**In-memory conversion entry point**: Verifies that `ParseAstForTests` reads header text only from the in-memory sources
it is given: on synthetic clang output of `void f(int x = 1 + 2);` in a selected header that does not exist on disk, the
default argument is shown as written (`1 + 2`) when the header bytes are given, falls back to what the JSON holds when
they are not, no error is reported, and no file or folder is created at the header's path. Tested by
`ClangAstParser_ParseAstForTests_HeaderSourceInMemory_RecoversDefaultArgumentAsWritten`.

**Template member offset of an unexpected JSON type**: Verifies, on synthetic clang output converted without running
clang (`ParseAstForTests`), that a member of a class template whose location `offset` is not a number (a string, an
object, an array, `true`, or `null`) is ignored when the members of the template definition are matched with the members
of its instantiation, instead of failing the conversion: the match is built when a using-declaration of an owned class
names the instantiated member by id only, and the class is still returned with that member. A regression test for a
defect found while planning the `clang-ast` fuzz target, whose input is kept as a seed of the fuzz corpus. Tested by
`ClangAstParser_WalkTranslationUnit_TemplateMemberOffsetOfUnexpectedType_IsIgnored`.

**Range endpoint values of an unexpected JSON type**: Verifies, on synthetic clang output converted without running
clang, that a default argument whose range has an `offset` or `tokLen` that is a number but not an `int` (`1e99`,
`7.5`, `2147483648`, `1e10`), an endpoint that is a string, or an `expansionLoc` that is a number is converted with the
fallback default (`/* ... */`) instead of failing, as is an end expansion location whose offset and token length add up
to more than `int.MaxValue` (whose end would otherwise wrap to a negative offset), and that a `file` that is a number
is ignored, so the default is still
sliced from the header (`1 + 2`). A regression test for a defect found by the first `clang-ast` fuzz campaign, whose
input is kept as a seed of the fuzz corpus. Tested by
`ClangAstParser_WalkTranslationUnit_RangeEndpointValuesOfUnexpectedType_AreIgnored`.

**Node properties of an unexpected JSON type**: Verifies, on synthetic clang output converted without running clang,
that a member of an owned struct whose `kind` is an array or a number, whose `name`, `storageClass`, or `type.qualType`
is a number, whose `type` is a string, or whose `isImplicit` is a string is ignored as if the value were not printed,
and that the struct is still returned with its ordinary field. A regression test for a defect found by the first
`clang-ast` fuzz campaign, whose input is kept as a seed of the fuzz corpus. Tested by
`ClangAstParser_WalkTranslationUnit_NodePropertiesOfUnexpectedType_AreIgnored`.

**Tree of an unexpected shape**: Verifies, on synthetic clang output converted without running clang, that a root that
is a string, a number, `true`, or an array, and a root `inner` that is an object or a number, give no class instead of
failing, and that in a root `inner` that also holds a number, a string, `null`, and an array, a struct whose `inner` is
an object and a struct whose `inner` also holds a number and a string are both converted, the second with its field. A
regression test for a defect found by the first `clang-ast` fuzz campaign, whose inputs are kept as seeds of the fuzz
corpus. Tested by `ClangAstParser_WalkTranslationUnit_TreeOfUnexpectedShape_IsSkipped`.

**Namespace `inner` of an unexpected JSON type**: Verifies, on synthetic clang output converted without running clang,
that an owned namespace whose `inner` is a number, a string, an object, or `true` gives no doc comment and no
declaration instead of failing, and that the struct after it is still converted. A regression test for a defect found by
review of the `clang-ast` fuzz findings, whose input is kept as a seed of the fuzz corpus. Tested by
`ClangAstParser_WalkTranslationUnit_NamespaceInnerOfUnexpectedType_IsSkipped`.

**Boolean flags of an unexpected JSON type**: Verifies, on synthetic clang output converted without running clang, that
a flag that is not a boolean is read as not set instead of failing the conversion: an `isImplicit`, `isDeprecated`,
`variadic`, or `explicitlyDeleted` that is a string or a number on a member function and on a free function (each still
converted), an `isImplicit` or `isDeprecated` on a struct and an `isDeprecated` on an enum (each still converted), and a
`completeDefinition` that is a string or a number on a nested record, on the record of a nested class template, and on
the record of a class template; and that a member function whose `storageClass` is a number is converted. The struct
after each declaration is converted too. A regression test for a defect found by review of the `clang-ast` fuzz
findings, whose inputs are kept as seeds of the fuzz corpus. Tested by
`ClangAstParser_WalkTranslationUnit_BooleanFlagsOfUnexpectedType_AreIgnored`.

**Specialization name offset past the end of the header**: Verifies, on synthetic clang output converted without
running clang with the 15-byte header `struct Box {};` in memory, that an explicit specialization whose name offset is
100, 16, 15, or 7 is converted instead of failing (an offset past the end is treated like a header that cannot be read).
A regression test for a defect found by the first `clang-ast` fuzz campaign, whose input is kept as a seed of the fuzz
corpus. Tested by `ClangAstParser_WalkTranslationUnit_SpecializationNameOffsetPastEndOfHeader_IsTolerated`.

**Literal values of an unexpected JSON type**: Verifies, on synthetic clang output converted without running clang,
that a static constant whose initializer is an integer literal with a boolean `value`, a wrapper expression whose
`inner` is a number, or a unary operator whose `opcode` is a number, and a member function whose parameter's default
argument `inner` is an object or holds a number, or is a declaration reference to a number, a boolean literal whose
`value` is an array, or a unary operator whose `opcode` is an object over a string literal whose `value` is a number,
are converted instead of failing, with the member kept. A regression test for a defect found by the third `clang-ast`
fuzz campaign, whose input is kept as a seed of the fuzz corpus. Tested by
`ClangAstParser_WalkTranslationUnit_LiteralValuesOfUnexpectedType_AreIgnored`.

**Truncated JSON output**: Verifies that output ending inside the root object's first child is reported as an
`InvalidOperationException` whose message reports the JSON parse failure (`Failed to parse clang JSON AST output`).
Tested by `ClangAstParser_Parse_TruncatedJsonOutput_ThrowsInvalidOperationException`.

**clang fails without output**: Verifies that a stand-in for clang that prints `fake clang failure` to stderr and exits
with code 3 is reported as an `InvalidOperationException` saying that clang exited with code 3 and produced no JSON
output, followed by that error text. Tested by
`ClangAstParser_Parse_ClangFailsWithoutOutput_ThrowsInvalidOperationException`.

**Temporary file write fails**: Verifies that when every write to the temporary file fails as on a full disk while a
stand-in for clang prints 64 MiB (far more than a pipe holds, so it blocks once nothing reads its output), `Parse`
throws an `InvalidOperationException` saying that clang's JSON output could not be written to the temporary file, naming
the `apimark_ast_` file and the disk-full message, with the `IOException` as its inner exception, rather than the
timeout error. Tested by `ClangAstParser_Parse_TemporaryFileWriteFails_ThrowsInvalidOperationException`.

**clang files in a folder of their own**: Verifies that the file a stand-in for clang is given is in a folder named
`apimark_clang_…` directly under the system temporary folder, that it was the combined header including the supplied
header while clang ran, and that the folder no longer exists after `Parse` returns. Tested by
`ClangAstParser_Parse_ClangFiles_AreInOwnTemporaryFolderRemovedAfterParse`.

**Scratch folder removed after a failure**: Verifies that when the stand-in for clang fails without output, `Parse`
throws `InvalidOperationException` and the folder of the file it was given no longer exists. Tested by
`ClangAstParser_Parse_ClangFailsWithoutOutput_RemovesTemporaryFolder`.

**Link left in the scratch folder**: Verifies that a folder link that the stand-in for clang plants next to the file it
is given, pointing to a folder of the test, is removed with the scratch folder while the file in the linked folder is
kept. Tested by `ClangAstParser_Parse_LinkLeftInTemporaryFolder_RemovesLinkAndKeepsTarget`.

**Memory and run time (characterization, not a requirement)**: The bounded memory of the streaming parse is a design
property (see *ClangAstParser Design*), so no test asserts memory or time. It is characterized by hand: generate
single-file output for a header that includes GoogleTest (`#include <gtest/gtest.h>` and one `TEST`), with
`--cpp-standard c++17` and `c++20`, before and after a change, while sampling the tool process's peak working set, and
compare the output files byte for byte; also time the `ApiMark.Cpp.Tests` suite. The numbers are kept in the change's
report.

**Exceptions**: Verifies that `@throws std::out_of_range ...`, `@exception std::bad_alloc ...`, and a bare
`@throw MyError` are returned in that order named by type, the last with an empty description. Tested by
`ClangAstParser_Parse_ThrowsAndException_ReturnsExceptions`.

**Return values and see also**: Verifies that `@retval 0` and `@retval -1` are returned named by value and that
`@see close_file` and `@sa reopen_file, the user guide` are returned as written. Tested by
`ClangAstParser_Parse_RetvalAndSeeAlso_ReturnsStructuredEntries`.

**Text split within a line**: Verifies that text clang splits at `<` and `&` within one source line is joined as
written: the summary `Converts x<int&y values.`, the details list item `- returns std::vector<int> items` that keeps
the list open for the next item, and the see-also references `std::vector<int>`, `operator<<, operator()`, and
`ns::Widget::operator==(const Widget&) const`. Regression test for the spaces inserted between the split nodes and the
list ended at `<int`. Tested by `ClangAstParser_Parse_SeeAlsoTemplateAndOperatorNames_KeepsTextAsWritten`.

**Labeled blocks**: Verifies that the fourteen admonition commands are returned as sections with their labels
(`Precondition`, `To do`, ...) in source order and that `@remark` is details text. Tested by
`ClangAstParser_Parse_LabeledBlockCommands_ReturnsSectionsInSourceOrder`.

**Paragraph titles**: Verifies that `@par Thread safety` is a section labeled `Thread safety` and that `@par` followed
by a line break is a details paragraph. Tested by `ClangAstParser_Parse_ParTitle_ReturnsTitledSection`.

**Unexpected JSON in a `@par` node**: Verifies that `TryGetSameLineTitle` reads the title of a well-formed node and
returns false without throwing when the node is not an object, `inner` is not an array, the paragraph or text node is
not an object, the offset is not a number, or the text is not a string. Tested by
`ClangAstParser_TryGetSameLineTitle_UnexpectedJsonKinds_ReturnsFalse`.

**Detailed description**: Verifies that a paragraph with a list and a wrapped paragraph after `@brief` and the
`@details` text form the details in order, and that a plain comment's second paragraph is its details. Tested by
`ClangAstParser_Parse_UntaggedParagraphsAfterBrief_BecomeDetailsWithLists`.

**Paragraph before brief**: Verifies that `Plain first.` before `@brief Real brief.` is the first details paragraph.
Tested by `ClangAstParser_Parse_PlainParagraphBeforeBrief_MovesToDetails`.

**Formulas**: Verifies that `\f$x^2\f$` in a brief, `(\f$x > 0\f$)` in a parameter, `\f[ a + b \f]` in a details
paragraph, and a formula that starts a comment become code spans with the surrounding text and spacing kept. Tested by
`ClangAstParser_Parse_InlineFormula_KeepsTextAfterFormula`.

**HTML code and links**: Verifies `<tt>`, `<code>` with backticks, `<a href>` links (plain, with parentheses, with an
invalid target, with a `javascript:` target, without text), and an unclosed `<code>`. Tested by
`ClangAstParser_Parse_HtmlCodeAndLinkTags_RenderCodeSpansAndLinks`.

**References**: Verifies `@ref other "the other function"` and `\ref widget.`. Tested by
`ClangAstParser_Parse_RefCommand_RendersCodeSpanAndLabel`.

**Namespace comments**: Verifies that the first documented block of `lib` documents it and that `bare` has no doc.
Tested by `ClangAstParser_Parse_NamespaceDocComment_SetsNamespaceDoc`.

**Nested namespace definition comment**: Verifies that the comment of `namespace outer::inner` documents `outer::inner`
and not `outer`. Tested by `ClangAstParser_Parse_NestedNamespaceDefinitionDoc_AppliesToInnermostOnly`.

**Using-declaration of a class template base**: Verifies that `using Base<Derived>::impl;`, `::as`, and `::count` take
the comments of the template's method, member function template, and field. Tested by
`ClangAstParser_Parse_UsingDeclarationOfClassTemplateBaseMember_TakesTemplateMemberDoc`.

**Anonymous member comments**: Verifies that the fields of a documented anonymous union and struct carry its summary
as an `Anonymous union` or `Anonymous struct` section, and that an undocumented field gains no summary. Tested by
`ClangAstParser_Parse_AnonymousUnionDoc_AddsSectionToFlattenedFields`.

**Source locations removed**: Verifies that a Windows path with parentheses, a Linux path, both clang spellings of an
unnamed struct, an anonymous union under a qualifier, two lambdas in one type, and a type without a location are
reduced as specified. Tested by `ClangAstParser_RemoveSourceLocations_UnnamedEntityNames_KeepKindOnly`.

**Lambda variables declared auto**: Verifies `auto` for an inline variable and a static data member and `const auto`
for a `constexpr` variable. Tested by `ClangAstParser_Parse_LambdaVariable_TypeIsAutoWithoutSourcePath`.

**Unnamed field type**: Verifies `struct (unnamed)`. Tested by
`ClangAstParser_Parse_UnnamedStructFieldType_OmitsSourceLocation`.

**Member pointers relative to scope**: Verifies the field, alias, nested class, parameter, template, and inline
namespace member pointers with exact spellings, and a member pointer to a member pointer
(`int conf::Statics::* conf::Statics::*` reads `int Statics::*Statics::*`, both qualifier chains shortened). Tested by
`ClangAstParser_Parse_MemberPointerTypes_RelativeToEnclosingScope` and, for a returned member-function pointer,
`ClangAstParser_Parse_DeclaratorReturnTypes_ReturnTypeIsAbstractDeclarator`.

**Member pointers with a global qualifier**: Verifies that `int ::conf::Statics::*`, `int ::other::Thing::*`,
`int ::Thing::*`, and `void (::conf::Statics::*)(int)` inside `conf::Statics`, `int ::conf::v1::Versioned::*` inside
an inline namespace, and the global variable `int ::Thing::*global_member` read `int Statics::*`,
`int other::Thing::*`, `int Thing::*`, `void (Statics::*)(int)`, `int Versioned::*`, and `int Thing::*`, as clang 18
writes them. Regression test for `int ::Statics::*`, the invalid type left when only the enclosing scopes were
removed. Tested by `ClangAstParser_Parse_MemberPointerTypes_GlobalQualifierRemoved`.

### ClangDiscovery

`ClangDiscovery.IsAvailable` is unit-tested in
`test/ApiMark.Cpp.Tests/ClangDiscoveryTests.cs`. It shares the exact discovery logic used by
`ClangAstParser.Parse` (via the internal `TryFindClangExecutable` helper), so its return value
always matches whether `Parse` would succeed or throw for the same inputs.

- `IsAvailable(clangPath)` returns `false` (never throws) when an explicit nonexistent path is
  supplied. Tested by `ClangDiscovery_IsAvailable_WithNonexistentExplicitPath_ReturnsFalse`.
- `IsAvailable()` returns `false` (never throws) when `APIMARK_CLANG_PATH` points at a
  nonexistent path and no explicit path is supplied. Tested by
  `ClangDiscovery_IsAvailable_WithBogusEnvironmentVariable_ReturnsFalse`.
- `IsAvailable()`'s result is consistent with `ClangAstParser.Parse`'s actual behavior: when
  unavailable, `Parse` throws `InvalidOperationException` mentioning clang. Tested by
  `ClangDiscovery_IsAvailable_MatchesActualDiscoveryOutcome`.
- Doxygen inline commands and HTML `b`/`strong`/`i`/`em` render as Markdown emphasis/code spans with the
  argument word preserved and `**raw**` text untouched. Tested by
  `ClangAstParser_Parse_InlineEmphasis_RendersMarkdownEmphasis`.
- `@code{.py}` yields example language `py` with the hint line removed; an invalid hint or no hint yields
  `cpp`. Tested by `ClangAstParser_Parse_CodeBlockLanguage_HonorsHintAndDefaults`.
- `@c f()`, `@p g(x).`, `@c std::`, and ``@c a`b`` keep their parentheses and scope operator inside the code span
  with the sentence punctuation outside, and a backtick gets a longer fence. Tested by
  `ClangAstParser_Parse_InlineCodeWithParentheses_KeepsParenthesesInCodeSpan`.
