# C++ Documentation

<!-- cspell:ignore nullptr -->

## Prerequisites

C++ documentation generation requires `clang` to be installed.

- **Windows**: Install [LLVM](https://releases.llvm.org/) or add "C++ Clang tools for Windows"
  via the Visual Studio Installer.
- **macOS**: Install Xcode Command Line Tools: `xcode-select --install`
- **Linux**: Install via your package manager, e.g. `sudo apt install clang` or
  `sudo dnf install clang`.

### Clang Executable Discovery

ApiMark locates the clang executable using the following priority order:

1. `--clang-path <path>` — explicit path, used as-is (must exist on disk).
2. `APIMARK_CLANG_PATH` environment variable — set this in CI or shell profiles
   to configure clang project-wide without repeating the path on every invocation.
3. `clang` on the system `PATH`.
4. `xcrun clang` — macOS only, selects the active Xcode SDK automatically.
5. vswhere-located LLVM clang / `C:\Program Files\LLVM\bin\clang.exe` — Windows only.

### Clang Invocation Timeout

The clang subprocess invocation is bounded by a timeout, so a hung invocation (e.g. a first-run
Xcode license prompt blocked on stdin) fails fast with a diagnostic error instead of hanging the
build indefinitely. ApiMark resolves the timeout using the following priority order:

1. `--clang-timeout-ms <ms>` — explicit value, in milliseconds (minimum `1000`).
2. `APIMARK_CLANG_TIMEOUT_MS` environment variable — set this in CI or shell profiles to
   configure the timeout project-wide without repeating the value on every invocation.
3. Built-in default of `120000` (2 minutes).

Large C++ projects with a slow clang invocation can raise the default via `--clang-timeout-ms`,
`ApiMarkClangTimeoutMs`, or the `APIMARK_CLANG_TIMEOUT_MS` environment variable.

### Temporary Space for Clang Output

ApiMark writes the files it creates for clang (a header that includes every selected header, a
header of doc comments when macros need one, and clang's output) into a new folder of its own,
named `apimark_clang_…`, in the temporary folder (`TEMP` on Windows, `TMPDIR` on Linux and macOS),
and reads clang's output from there, so memory use stays small however much clang prints. On Linux
and macOS only you can read the folder. It is deleted with everything in it when parsing ends, also
after a failure, without following a link inside it. Set the environment variable `DEMA_KEEP_TEMP`
to `1` to keep the folder and the headers in it for inspection; clang's output is always deleted
when parsing ends. Most headers need a few hundred megabytes at most, but a header that includes a
large framework can need more: a test file that includes GoogleTest needs
about 1 GB with `--cpp-standard c++20`. When the temporary folder runs out of space, the tool
reports an error that names the file; free some space, or point `TEMP` or `TMPDIR` at a folder
with more.

## CLI Options

```text
apimark cpp [options]
```

| Option | Description |
| --- | --- |
| `--includes <path>` | Include directory for clang `-I` (repeatable, required) |
| `--api-headers <pattern>` | Glob pattern for documented headers; supports `!` exclusions (repeatable, ordered) |
| `--output <dir>` | Output directory for Markdown files (required) |
| `--format <value>` | Output format: `gradual` (file-per-type) or `single-file` (single `api.md`); default `gradual` |
| `--library-name <name>` | Library name in the top heading (default: output directory name); see also `--title` |
| `--library-description <d>` | Optional description for the library `api.md` introduction |
| `--library-description-file <path>` | Read that description from a UTF-8 Markdown file |
| `--namespace-doc <ns=path>` | Text of namespace `ns` (C++ qualified name) from a Markdown file; repeatable |
| `--defines <values>` | Comma-separated preprocessor definitions (e.g. `MYLIB_API=,NDEBUG`) |
| `--cpp-standard <std>` | C++ language standard passed to Clang (default: `c++17`) |
| `--clang-path <path>` | Path to clang executable (default: auto-discovered, see *Prerequisites*) |
| `--clang-timeout-ms <ms>` | Timeout in milliseconds for the clang subprocess (default: `120000`; see below) |
| `--clang-arg <arg>` | Argument passed to clang verbatim, such as `--target=arm-none-eabi` (repeatable; see below) |
| `--visibility <value>` | Visibility filter: `Public`, `PublicAndProtected`, `All` (default: `Public`) |
| `--include-obsolete` | Include deprecated members in generated output |
| `--enforce-docs <value>` | Enable documentation-coverage enforcement (default: disabled; see below) |
| `--enforce-docs-severity <value>` | Severity when undocumented items are found (default: `Warning`; see below) |

Option details:

- `--clang-timeout-ms <ms>`: if the timeout is exceeded, the clang process (and its tree) is killed and a diagnostic
  error is raised.
- `--clang-arg <arg>`: passes one argument to clang; repeat it for more (see *Passing Arguments to Clang*).
- `--enforce-docs <value>`: enables documentation-coverage enforcement at the given visibility tier: `Public`,
  `PublicAndProtected`, or `All`.
- `--enforce-docs-severity <value>`: `Warning` (report only) or `Error` (fail the build).

## Passing Arguments to Clang

Headers written for another target, such as an embedded ARM processor, may use builtins or macros that clang only
knows for that target. For example, a header that calls `__builtin_arm_dsb(15)` fails on a desktop host with
`use of undeclared identifier '__builtin_arm_dsb'`. Pass the target with `--clang-arg`:

```text
apimark cpp --includes include/ --output docs/api --clang-arg --target=arm-none-eabi
```

Each `--clang-arg` value is passed to clang verbatim, in the order given, after ApiMark's own arguments (the AST-dump
flags, `-std=`, `-I`, `-isystem`, and `-D`). Because clang uses the last occurrence of most flags, a value such as
`-std=c++20` overrides `--cpp-standard`. Give the option and its value as two separate arguments:

- A value may start with `-` (`--clang-arg -Wall`), unless it is exactly one of ApiMark's own options, such as
  `-v` or `--help`; ApiMark then reports that `--clang-arg` requires a clang argument. Use clang's long spelling
  instead (for example `--verbose` for `-v`).
- A value that starts with `@` is read as an ApiMark response file; write `@@args.rsp` to pass clang its own
  `@args.rsp`.
- Headers for another target that include standard headers may also need that target's `--sysroot` or `-isystem`
  paths.

In MSBuild, set `ApiMarkClangArgs` to a `;`-separated list; each entry becomes one `--clang-arg`. An entry cannot
contain `;`, and leading and trailing spaces are removed.

```xml
<PropertyGroup>
  <ApiMarkClangArgs>--target=arm-none-eabi;-Wall</ApiMarkClangArgs>
</PropertyGroup>
```

## File Discovery

Two options work together to control which headers are passed to Clang and which appear
in the generated documentation.

### `--includes <path>` (repeatable)

Passed to Clang as `-I` paths so `#include` statements in headers can be resolved.
Also serves as the default search root when `--api-headers` is not specified. Accepts
absolute or relative directory paths. At least one `--includes` is required. The folder name
is taken literally (a folder named `inc[1]` is not a pattern), and a folder that is itself a
link is searched. Below it, links to folders are not searched (see *Glob Patterns*). A header
reached through two include folders that are one folder (one is a link to the other) is
documented once.

### `--api-headers <pattern>` (repeatable, optional)

Glob patterns that determine which header files appear in the generated documentation. The
full pattern rules are in *Glob Patterns*.

- Patterns may be **absolute** (e.g. `/usr/local/include/**/*.h`, `C:\SDK\include\**\*`)
  or **relative** (resolved from the current working directory).
- Patterns ending with `*` or `**` (no extension) select only recognized C++ header
  extensions: `.h`, `.hpp`, `.hxx`, `.h++`.
- Patterns ending with a specific extension (e.g. `**/*.h`) select only that extension.
- Prefix a pattern with `!` to exclude matching files. Patterns apply in order and the last
  pattern that matches a file decides, so a later include brings an excluded header back.
- Links to folders found while searching are not entered; each is named in a `Warning:`.
- A pattern without wildcards (for example `include/detail/public_api.h`) must name an
  existing file; otherwise the run stops with `Error: File not found: ...` and exit code 1,
  before Clang runs. A folder named without wildcards stops the run the same way: write
  `include/detail/**`, not `include/detail`, to select the headers in it.
- When `--api-headers` is not specified, all recognized header files under every
  `--includes` directory are documented.

### Examples

```text
# Document all headers under include/
apimark cpp --includes include/ --output docs/api

# Document only public API headers, excluding detail/ subtree
apimark cpp \
  --includes include/ \
  --api-headers "include/**" \
  --api-headers "!include/detail/**" \
  --output docs/api

# Use an absolute SDK path alongside local headers
apimark cpp \
  --includes include/ \
  --includes /opt/sdk/include \
  --api-headers "include/**" \
  --api-headers "/opt/sdk/include/mylib/**" \
  --output docs/api
```

| Pattern | Effect |
| --- | --- |
| `include/**` | Include all headers (`.h`, `.hpp`, `.hxx`, `.h++`) under `include/` |
| `!include/detail/**` | Exclude all headers under `include/detail/` |

## Documented Constructs

ApiMark parses header files using Clang and produces documentation for the following
constructs.

- **Namespaces** — all public namespaces containing at least one documented declaration; declarations inside
  `extern "C"` and `extern "C++"` blocks (nested or not) belong to the enclosing namespace. A doc comment on a
  namespace block (`/// @brief Rendering.` before `namespace gfx {`) documents the namespace: its summary is the
  description in `api.md`, and the whole comment is shown on the namespace page and under the namespace heading of
  the single file. The first documented block of a namespace wins. The comment of a nested namespace definition
  (`namespace gfx::detail {`) documents the innermost namespace (`gfx::detail`) only. The text of a namespace can
  also come from a UTF-8 Markdown file with `--namespace-doc <qualified name>=<path>` (`--namespace-doc
  gfx::detail=docs/ns/detail.md`; MSBuild: an `ApiMarkNamespaceDocs` item); use whichever suits the namespace. The
  file's text is written on the namespace page and under the namespace heading of the single file, its headings moved
  down as for the landing text (level 2 on the page, the type level in the single file), and its first prose
  paragraph is the description in `api.md`. A namespace that has both a doc comment and a file stops the run with an
  error naming it; a file for a name with no namespace page (a misspelled name, or `gfx.detail` instead of
  `gfx::detail`) gives warning `APIMARK002` and is ignored; the global namespace cannot be mapped. Declarations at file
  scope, including `extern "C"` functions, are listed under *(global namespace)* (page `global-namespace.md`, folder
  `global-namespace/`, as in the .NET output) and are written unqualified everywhere (`int c_api(int x)`), as C++
  names them; a namespace actually named `global` is documented separately as `global`. In the gradual-disclosure
  pages an unqualified type name links to the type C++ finds from where it is written, from the enclosing class and
  namespace outward and the global namespace last: `void f(Widget* w);` inside `namespace global` links
  `global::Widget`, even when the global namespace declares a `Widget` too. Earlier versions listed the
  global namespace as `global` (`global.md`); the old pages are removed on the next run. An inline namespace
  (`inline namespace v1`) is marked under its heading in both formats: *Inline namespace: its declarations are also
  members of `conf`.*
- **Template parameters** — every class, function, alias, variable, and concept template shows its template
  header as declared (`typename` or `class`, constraints such as `std::integral T`, non-type parameters such as
  `std::size_t N`, template template parameters, packs, and defaults) and a *Template Parameters* table with
  each named parameter's `@tparam` description. A default given on an earlier declaration of the template (a forward
  declaration) is shown on the definition, and a parameter a macro writes keeps its default (the `= 0` of an
  `enable_if`-style macro) and its parameter list, as the compiler reports them. A requires-clause after the template
  parameters is shown on the
  header line as written (`template <typename T> requires std::copyable<T>`), for function, class, alias, and
  variable templates. An abbreviated function template (`void abbreviated(Numeric auto x)`) has no template header
  and no *Template Parameters* rows for its `auto` parameters, as declared
- **Classes, structs, and unions** — with base classes, template parameters, and `final` specifier. Every type page and
  single-file section shows the type's declaration line as declared, after the `#include` and the template header:
  the class key (`struct Point`, `union Value`), `final`, and the direct bases with the access and `virtual` written in
  the header and the `...` of a pack expansion (`class Derived final : public Widget`, `struct Crtp : Base<Crtp>`, a
  base written without an access specifier being shown without one); a class template shows
  `template <typename T, std::size_t N = 4>` and then `class Array`. A nested type is named with its enclosing classes
  in both formats (`// conf::Widget::Inner`, `// conf::Outer::In<int>`); an unnamed struct,
  union, or enum declared by a `typedef` (`typedef struct { ... } point_t;`, also in a class) is documented as the class
  or enum `point_t` with its fields or values, its declaration line is the typedef form
  (`typedef struct { ... } point_t;`), and the `typedef` is not listed as an alias as well; union members follow
  the same visibility rules as struct members (public by default). Public nested classes, enums, `using` aliases, and
  `typedef`s are documented with the class (nested enums get a page in the class folder); the members of an anonymous
  union or struct are documented as fields of the enclosing class, with the access in effect where the anonymous member
  is declared, and the doc comment of the anonymous member is shown with each of them as an *Anonymous union* (or
  *Anonymous struct*) note. A field is shown as declared, with its name inside a function-pointer, member-pointer, or
  array declarator (`void (*callback)(int);`, `int values[4];`), its `static`, `thread_local`, `inline`, `constexpr`,
  `constinit` (C++20), and `mutable` specifiers where they are written (a `static constexpr` member, which is
  implicitly `inline`, is not shown `inline`), and a bit-field's width as written (`unsigned int flags : 2 + 1;`). A
  member-pointer type is written relative to the
  enclosing namespace and class (`int Statics::*member;` inside `Statics`), the same with every clang version, and
  without a leading global `::` (`int ::ns::Statics::*` and `int ::Thing::*` are shown as `int Statics::*` and
  `int Thing::*`, as clang 18 writes them; inside a namespace that also declares a `Thing`, `Thing::*` therefore does
  not tell the global `Thing` from that namespace's own); in the
  gradual-disclosure tables its class links to the class page when the class is documented. A
  variable or static data member declared `auto` is shown with its initializer as written
  (`inline auto on_event = [](int x) { return x; };`, `static constexpr auto value = V;`; one longer than 64 characters
  is shown as `/* ... */`), and a field of an
  unnamed type as `struct (unnamed) field;`: clang names these types after the path of the header, which never
  appears in the output
- **Functions** — free functions and member functions, including member function templates and constructor templates
  (each with its template header and *Template Parameters* table), and conversion functions (`operator bool() const`,
  documented with the class's operators). A conversion function is named with its conversion type as declared, with
  the template parameter and alias names of the header (`template <typename T> operator T *() const`,
  `operator size_type() const`). Every signature is shown as declared: default arguments as written, the
  C-style variadic `...`, parameter packs (`Args &&... args`), the qualifiers after the parameter list (`const`,
  `&&`, `noexcept`), `static`, `virtual`, `explicit` and `explicit(condition)` (C++20) as written on constructors and
  conversion functions (an inherited constructor keeps the base constructor's), `inline`, `constexpr`, and `consteval`
  where they are declared, also by a macro such as `FMT_CONSTEXPR` (a defaulted constructor that is only implicitly
  `constexpr` is not shown `constexpr`, and neither is a keyword in an inactive `#if` branch), the
  `this` of a C++23 explicit object parameter (`auto && get(this Self &&self)`), a placeholder return type as declared
  (`auto`, `decltype(auto)`, `const auto &`, and `auto operator<=>(const Widget &) const = default`, not the type the
  compiler deduces), a trailing requires-clause (`void sink(T value) requires (sizeof(T) > 1)`), `override`, `final`,
  `= 0`, `= delete`, and `= default`. A `static` free function shows `static`. An `explicit` that a macro produces
  (`#define MY_EXPLICIT explicit`) is not shown. An explicit specialization of a function template is shown with
  `template <>` and its template arguments after the name
  (`constexpr const int & max_of<int>(const int &a, const int &b) noexcept`), on the page of the template's
  overloads. A function that
  returns a function pointer, member-function pointer, or array reference has its name and parameters inside the
  return type's declarator (`void (*get_handler(int id))(int)`, `int (&row())[3]`), and its *Returns* section shows
  the return type (`void (*)(int)`); a function declared with a trailing return type is shown in that form
  (`auto get_handler(int id) -> void (*)(int)`), because the trailing type may name the parameters. A calling
  convention such as `__cdecl`, `__stdcall`, or
  `__attribute__((stdcall))` (also through a macro such as `WINAPI`) is left out of every signature and type:
  it is an ABI detail the compiler takes from the header, and callers never write it. A function, variable, enum, or
  `typedef` declared more than once (for example a prototype and then its definition, or an opaque enum and then its
  definition) is documented once, with the first doc comment and the parameter names of whichever declaration has
  them; a variable declared `extern` and then defined in the header shows the qualifiers of its definition (for
  example `inline int counter;`). A parameter is shown as declared, like a field, with its name inside a
  function-pointer, member-function-pointer, or array-reference declarator (`void on_change(void (*cb)(int))`,
  `int (&values)[4]`); an array parameter such as `int values[4]` is shown as the pointer the compiler adjusts it to
  (`int *values`)
- **Type aliases** — `using` declarations, `typedef` declarations (shown in the equivalent `using` form, for
  example `using callback_t = void (*)(int)`), and alias templates (with their template header)
- **Concepts** — C++20 `concept` declarations at namespace scope, with their template parameters, constraint
  expression (as written in the header), and doc comment; parse with `--cpp-standard c++20`
- **Enumerations** — scoped (`enum class`) and unscoped (`enum`) enumerations, each with its declaration line as
  declared (`enum class Mode : unsigned char`, `enum Flags : unsigned`) in both formats, and each enumerator with its
  initializer as written in the values table (`On = 0x10`, `F1 = 1u << 0`; an initializer longer than 64 characters is
  shown as `/* ... */`)
- **Class template specializations** — explicit (`template <> struct traits<int>`) and partial
  (`template <typename T> struct traits<T*>`) specializations at namespace scope, and those of a member class template
  in a class (documented as nested classes), each on its own page next to the primary template and named with its
  template arguments as written, except that an argument of an explicit specialization qualified by a macro
  (`formatter<MY_NAMESPACE::stopwatch>`) or an alias is named as the compiler resolves it (`formatter<ns::stopwatch>`);
  implicit and explicit
  instantiations (`template struct traits<long>;`) are not documented, and neither is a specialization written with a
  qualified name outside its namespace (`template <> struct std::hash<W>`)
- **Using-declarations** — `using Base::member;` in a class documents the named base methods and fields as
  members of the class, with the access of the using-declaration and its doc comment (else the member's own; for a
  member of a class template base such as `using Base<Derived>::impl;`, the comment of the template's member).
  `using Base::value_type;` documents the base type alias, typedef, class, or enum as a type alias of the class
  (`using value_type = Base::value_type`). An inheriting-constructor declaration (`using Base::Base;`) lists the
  constructors the class inherits as its own constructors, with the parameters and access of the base constructors;
  the base copy and move constructors, and an inherited constructor the class hides with its own constructor of the same
  parameter types, are not listed. In a class template, a using-declaration of a dependent base
  (`using Base<T>::f;`) is listed as written in a *Using Declarations* table, because what it names is not known until
  the template is instantiated
- **Variables** — namespace-scope variables and variable templates, with their type, `extern`, `static`,
  `thread_local`, `inline`, `constexpr`, and `constinit` specifiers, template parameters, and doc comment; the
  out-of-line definition of a static data member is
  documented only as the field of its class. Explicit (`template <> constexpr int size_v<int> = 4;`) and partial
  variable template specializations get their own pages next to the primary template; instantiations are not documented

- **Attributes** — the standard attributes `[[nodiscard]]` (with its reason), `[[noreturn]]`, `[[deprecated]]`
  (with its message), `[[maybe_unused]]`, and `[[no_unique_address]]` of functions, fields, variables, classes, and
  enumerations are shown in the signature where C++ puts them (`[[nodiscard]] int value() const noexcept`,
  `struct [[deprecated("use Specifiers")]] Retired`). The same attribute written another way, such as
  `__attribute__((warn_unused_result))`, is shown as the standard attribute (`[[nodiscard]]`). A declaration with
  `[[deprecated]]` (documented with `--include-obsolete`) also gets a *Deprecated* note with the message, unless its
  comment has a `@deprecated` section. clang ignores `[[no_unique_address]]` on Windows targets, so it is not shown
  there

Constructs are filtered by the `--api-headers` patterns — only declarations from
matched headers appear in the output. `constexpr` and `constinit` fields and variables
with a simple literal initializer (e.g. `static constexpr int MaxCount = 42;` or
`inline constexpr int max_widgets = 16;`) render their value in the signature as written in the header
(`static constexpr double pi = 3.14159;`, `static constexpr unsigned int mask = 0x10;`), including
when the literal has a leading unary `+`/`-` directly over it (e.g.
`static constexpr int Offset = -5;` still renders as a literal). Computed initializers
(such as `2 * 21` or `T(3.14L)`) are not folded and render without a value. For a
`constexpr` variable, a literal longer than 64 characters is left out rather than cut,
because a shortened literal would not be valid C++; a field shows its literal at any length.

Default arguments are shown as written in the header, on one line, with the names and macros the header uses
(`std::map<int, int> table = std::map<int, int>{}`, `int level = DEFAULT_LEVEL`, `float factor = 1.5f`). A default
written over several lines is joined into one line, and block comments and `//` inside string literals are kept
(`const char *url = "http://x" "y"`). A default longer than 64 characters is shown as `/* ... */` instead: it is not
cut, because a shortened expression would not be valid C++, and not left out, because the parameter would then look
required. A default that cannot be read as written, such as one with a comment between the `=` and the value, one
with a line comment inside, or one that spans an `#ifdef` block, is shown as the value clang reports when it is a
simple literal, and as `/* ... */` otherwise (`int a = /* ... */`). For example, when the default's `=` itself comes
from a macro, the value clang reports is shown (`int value = 5`).

### Not Documented

These declarations are skipped without a warning, even when they have doc comments:

- Macro definitions, destructors, and friend declarations
- Deduction guides
- Variable templates declared in a class (static data member templates) and their specializations
- Using-declarations that name a member class template or alias template

## Declarations Produced by Macros

Declarations that a macro produces are documented under the header where the macro is used, as if they
were written there. This documents unit tests written with framework macros, such as the Microsoft C++
unit test framework's `TEST_CLASS` and `TEST_METHOD` or GoogleTest's `TEST` and `TEST_F`, and it keeps
documenting the declarations written after a macro use. GoogleTest class names appear as the framework
generates them, for example `Suite_Name_Test` for `TEST(Suite, Name)`. A macro defined in a selected
header but used only in another header documents nothing.

Clang must find the framework headers. Give clang the framework's include folder as a system include
path, so its own declarations are never documented:

```text
apimark cpp --includes tests/ --output docs/tests \
  --clang-arg -isystem --clang-arg "<VS>/VC/Auxiliary/VS/UnitTest/include"
```

Here `<VS>` is the Visual Studio installation folder.

A `///` or `/** */` comment on the lines immediately above a macro use documents what the macro
produces when clang does not attach the comment itself (clang does not attach it to a method such as a
`TEST_METHOD`). A blank line between the comment and the macro use stops this:

```cpp
/// Tests for a widget.
TEST_CLASS(widget_tests)
{
public:
    /// Verifies that the value can be set.
    TEST_METHOD(sets_value)
    {
        Assert::AreEqual(1, 1);
    }
};
```

Every undocumented class, member function, field, free function, enum, or type alias produced by one
macro use shares that comment. Enum values and concepts do not take it. A function that a macro both
declares and defines, as `TEST_MODULE_INITIALIZE` and `TEST_MODULE_CLEANUP` do, is listed once.

Some declarations are left out:

- **Reserved names** — names that begin with two underscores or with an underscore and an uppercase
  letter (`__name`, `_Name`) are reserved for compilers, standard libraries, and frameworks, such as the
  hidden helpers test macros generate. They are not documented, and a namespace with such a name is
  left out with its contents.
- **Framework helpers** — a declaration whose name is written inside the macro of a header that is not
  documented is left out when the same macro use also declares something named by one of its arguments.
  This drops the `YOU_CAN_ONLY_DESIGNATE_ONE_..._METHOD` guards that `TEST_METHOD_INITIALIZE`,
  `TEST_METHOD_CLEANUP`, `TEST_CLASS_INITIALIZE`, `TEST_CLASS_CLEANUP`, `TEST_MODULE_INITIALIZE`, and
  `TEST_MODULE_CLEANUP` declare next to your method, while your method is documented. Names taken from
  macro arguments or pasted together (`set_##name`), and the declarations of a macro that names nothing
  by an argument, are always kept. A macro of your own in a header outside `--api-headers` follows the
  same rule.
- **Generated special members** — deleted, defaulted, or implicit constructors, destructors, and copy
  and move assignment operators produced by a macro are not documented. The same members written in
  the header itself, such as `Widget(const Widget&) = delete;`, are still documented, even when the
  class name in them is spelled through a macro.

## Doc Comments

ApiMark reads Doxygen-style doc comments placed immediately before a declaration, or after a member on the same line.

Single-line form:

```cpp
/// @brief Opens a file for reading.
```

Block form:

```cpp
/**
 * @brief Opens a file for reading.
 * @param path Absolute or relative path to the file.
 * @return A file handle on success, or nullptr on failure.
 * @throws std::runtime_error if the path is inaccessible.
 */
```

Only Doxygen doc comments are documentation, as in Doxygen: `///`, `//!`, `/** */`, and `/*! */` before a
declaration, and `///<`, `//!<`, `/**<`, and `/*!<` after a member. Plain `//` and `/* */` comments, such as
copyright banners, to-do or `NOLINT` notes, and commented-out code, are never documentation, so a declaration with
only plain comments shows *No description provided.*. Separator lines of four or more slashes (`////`, a `//////`
banner) and block comments opened with three or more stars (`/***`, `/***text */`, a `/*****` banner) are plain
comments too, so a
`/// Doc` line framed by `//////` lines documents with `Doc` alone. Write a space after `/**` or `///` before text
that starts with a star (`/** *Note* ...`): `///*Note*` reads like `/***` and is ignored. A plain comment between a
doc comment and its declaration is skipped, so the summary of `Copy_Values` is *Copies the values.*:

```cpp
/// Copies the values.
// NOLINTNEXTLINE(readability-identifier-naming)
void Copy_Values();
```

Every supported command is rendered in both output formats, in this order: the summary, the detailed
description, the labeled blocks, the examples, the template parameters, the parameters, the return value, the
return values, the exceptions, and the see-also references.

| Command | Rendered as |
| --- | --- |
| `@brief`, `@short`, or the first paragraph | The summary: in index tables and at the top of the page or section |
| Later paragraphs, `@details`, `@remarks`, `@remark` | The detailed description, with lists kept |
| `@param <name>` | The description in the parameters table |
| `@param[in]`, `@param[out]`, `@param[in,out]` | The description, and the direction in a *Direction* column |
| `@tparam <name>` | The description in the *Template Parameters* table |
| `@return`, `@returns`, `@result` | *Returns* (gradual) or a `**Returns:**` line (single file) |
| `@retval <value>` | A *Return Values* table of value and meaning |
| `@throws <type>`, `@throw`, `@exception` | An *Exceptions* table of exception type and condition |
| `@see`, `@sa` | *See Also*: a list (gradual) or a `**See also:**` line (single file); C++ names as code |
| `@note`, `@warning`, `@attention` | A blockquote labeled *Note*, *Warning*, or *Attention* |
| `@pre`, `@post`, `@invariant` | A blockquote labeled *Precondition*, *Postcondition*, or *Invariant* |
| `@deprecated`, `@since`, `@todo`, `@bug` | A blockquote labeled *Deprecated*, *Since*, *To do*, or *Bug* |
| `@author`, `@version`, `@date`, `@copyright` | A blockquote labeled *Author*, *Version*, *Date*, or *Copyright* |
| `@par Title` | A blockquote labeled with the title; `@par` without a title adds a paragraph |
| `@code` ... `@endcode` | A fenced code block, one per block, in order (see *Example Code Blocks*) |
| A Markdown fenced or indented code block | A fenced code block, with the `@code` blocks (see *Example Code Blocks*) |
| `\link name text \endlink` | ``text (`name`)``, like `@ref name "text"` (see below) |

A declaration without a summary renders *No description provided.* in the output; a namespace without a doc
comment shows nothing. Labeled blocks appear in the order you wrote them, each on one line. A plain paragraph
written before `@brief` becomes the first paragraph of the detailed description. `@deprecated` only documents: a
declaration is treated as deprecated (and left out unless deprecated declarations are included) only when it has
the `[[deprecated]]` attribute. Other Doxygen commands, such as structural ones (`@file`, `@class`), are ignored.

A `@see` or `@sa` text that is a comma-separated list of C++ names is written as one code span per name: qualified
names, template names such as `std::vector<int>`, and operator names such as `operator<<`, `operator()`, and
`operator bool`, with or without a parameter list. Any other text is written as you wrote it.

Markdown in comments is passed through, as Doxygen supports it by default: emphasis (`**bold**`, `*em*`), links
(`[text](url)`), inline code (`` `std::vector<int> &v` ``), and lists render as Markdown. Only the characters HTML
would misread are escaped outside code: `<`, `>`, and an `&` that does not start an entity reference, so
`A angle <T> and a < b && c > d` keeps its `<T>` (raw HTML tags other than the Doxygen ones listed below are shown as
text). A line that starts with `#` and a raw HTML heading tag such as `<h2>` are shown as text too, so a comment cannot
add a heading to the page. Markdown fenced and indented code blocks in the description and in `@details`/`@remarks`
are code examples (see *Example Code Blocks*).

Three Doxygen conventions are shown as Doxygen shows them, outside code spans and code blocks:

- C++ text that looks like a Markdown link, because the brackets are empty or follow a name, `]`, `)`, or the `>` of a
  template argument list (`Equivalent to operator[](3).`, `handlers[i](x)`, `std::array<int, 3>[0](x)`), is shown as
  written, not as a link.
- A link to a page of a Doxygen site, a relative target ending in `.html` or `.htm` (`[the guide](group__Foo.html)`,
  `<a href="classFoo.html">Foo</a>`), is shown as its text, because the generated documentation has no such page.
  Links with a scheme (`https://...`) and to other files are kept.
- The `%` that keeps Doxygen from linking a word (`The %Matrix class`) is removed (`The Matrix class`). A `%` after a
  letter or digit (`50%`), before a printf or strftime conversion (`%d`, `%lu`, `%zu`, `%Y`, `%m`; other single
  letters such as `%Q` lose the `%`), inside a URL, in code
  (`` `{:%Y}` ``, `@c %Foo`), and written `\%` is kept.

clang reads `\link` as a block that runs to the end of the comment, so everything after the link (the rest of the
text, and commands such as `@param` written after it) is shown as plain text, in the text the link is in and in
paragraphs after it. Put `\link` last in a comment, or use `@ref name "text"`, which has no such limit.

A plain comment written between the start of a declaration and its name (`explicit /* note */ Widget(short s);`) does
not matter: the doc comment above the declaration documents it. A doc comment written there takes the place of the
comment above (`explicit /** note */ Widget(unsigned u);` is documented as `note`), and a trailing-form one
(`int /*!< units */ size();`, `explicit //!< note`) hides it, so the declaration has no description.

### Inline Markup

| Markup | Rendered as |
| --- | --- |
| `@b word`, `\b word` | **bold** |
| `@em word`, `@e word`, `@a word` | *italic* |
| `@c word`, `@p word` | `code` span |
| `<b>…</b>`, `<strong>…</strong>` | **bold** |
| `<i>…</i>`, `<em>…</em>` | *italic* |
| `<tt>…</tt>`, `<code>…</code>` | `code` span |
| `<a href="url">text</a>` | a link `[text](url)`; the text alone for a relative `.html` page |
| `@ref name`, `\ref name` | `` `name` `` |
| `@ref name "label"` | ``label (`name`)`` |
| `\f$x^2\f$`, `\f(…\f)`, `\f[…\f]`, `\f{env}…\f}` | the formula as a `code` span, with the text after it kept |

Inline commands take a single word; trailing punctuation stays outside the markers, while a parenthesized argument list
or a `::` stays inside (`@c f()` is `` `f()` ``). An HTML tag that is never closed leaves its text as written, and so
does a link whose target holds a space or uses a script scheme such as `javascript:`. References are shown as code, not
as links.

### Lists

Lists in the detailed description (the paragraphs after the summary, and `@details`, `@remarks`, and `@remark`
text) are kept as Markdown lists. A line that starts with `-`,
`*`, or `+`, or with a number followed by `.` or `)`, and then a space is a list item, also when
the item text starts with an inline command or HTML tag (`- @c json`, `- <b>xml</b>`). The list
gets a blank line before it, each item stays on its own line, and a nested item keeps its
indentation relative to the first item:

```cpp
/// @brief Parses input.
/// @details Supported formats:
/// - plain text
///   - UTF-8 only
/// - JSON
bool parse(const char* text);
```

Inside a list, a line indented past the first item continues that item. A line that is not
indented past the first item ends the list and starts a new paragraph, so a second list after
that prose is a list of its own. Other lines are joined into one line, as before. Summary,
parameter, return, exception, see-also, and labeled-block texts are always one line.

## Example Code Blocks

ApiMark captures Doxygen `@code`/`@endcode` blocks from doc-comments and renders them as
fenced code blocks in the generated Markdown output. Place a `@code`/`@endcode` block
inside any doc-comment to illustrate usage of the documented declaration.

Single-line form:

```cpp
/// @brief Adds two integers.
/// @code
/// int result = Add(2, 3); // result is 5
/// @endcode
int Add(int a, int b);
```

Block form:

```cpp
/**
 * @brief Parses a configuration file.
 * @param path Path to the configuration file.
 * @return Parsed configuration object.
 * @code
 * auto cfg = ParseConfig("app.cfg");
 * std::cout << cfg.value("timeout");
 * @endcode
 */
Config ParseConfig(const std::string& path);
```

The content between `@code` and `@endcode` is extracted verbatim by `ClangAstParser`
from the Doxygen `BlockCommandComment` AST node and emitted as a fenced `cpp` code block
in the output. The code block appears on the member detail page under the *Example* heading. A comment with
several `@code` blocks shows each of them, in the order written.

Use the Doxygen language hint `@code{.py}` to select another fence language; the hint may contain
letters, digits, and `+#-_`. Without a hint, or with an invalid one, the fence uses `cpp`.

Markdown code blocks are examples too, shown with the `@code` blocks in the order written:

````cpp
/// @brief Sums the values.
///
/// Call it like this:
/// ```cpp
/// int total = Sum({1, 2, 3});
/// ```
///
/// Or include the header first:
///
///     #include <mylib/sum.h>
int Sum(std::initializer_list<int> values);
````

A fenced block starts with a line of three or more backticks or tildes (indented at most three columns past the comment
text) and ends with a line of the same character, at least as long; its info string names the language (`cpp`, `{.cpp}`,
or `.cpp`, sanitized like the `@code` hint, `cpp` without one). An indented block is a paragraph, after a blank line,
whose lines are all indented four columns past the comment text, except when it continues a list item. Columns are
counted in the source, as Doxygen does, so the comment markers (`///`, `*`, `/**`) count as spaces: the text after
`/** ` and an unmarked line aligned with it start at the same column. A tab counts as one column, as clang counts it, so
a comment indented with tabs lines up when its lines use the same tabs; indent tab-indented code four spaces past the
text, or use a fence. The code keeps its lines as written, without the indentation of the fence or block. clang still
reads a Doxygen command at the start of a line inside a Markdown fence (a `@param` line ends the block there, and `@c x`
is shown as `\c x`, so that escapes such as `'\t'` stay as written), so use `@code` for code that holds such text.
Markdown code blocks are recognized only in the description (the summary paragraph and the paragraphs after it) and in
the text of `@details`, `@remarks`, and `@remark`; in the text of other commands, such as `@brief`, `@note`,
`@warning`, `@param`, or `@return`, a fence or indented code is shown as prose, so use `@code` there.

## Output Structure

ApiMark supports two output formats selectable via `--format`.

### Gradual Disclosure (default: `--format gradual`)

A hierarchy of Markdown files designed for incremental context loading.

| File | Description |
| --- | --- |
| `api.md` | Root index — lists all namespaces with type counts and one-line summaries |
| `{namespace}.md` | Namespace summary — its doc comment, then its declarations by kind, with summaries |
| `{namespace}/{type}.md` | Type page — members grouped by kind with signatures and doc comment details |
| `{namespace}/{alias}.md` | Type alias page — `using` declaration (or `typedef`), underlying type, and doc comment |
| `{namespace}/{concept}.md` | Concept page — template header, constraint expression, and doc comment |
| `{namespace}/{variable}.md` | Variable page — declaration with qualifiers and value, and doc comment |
| `{namespace}/{type}/{member}.md` | Member detail page — signature, doc comment, parameters, returns, exceptions |
| `{namespace}/{type}/{nested-type}.md` | Nested type page — same structure as a top-level type page |
| `{namespace}/{type}/{alias}.md` | Class-scoped type alias page — alias declared inside a class body |
| `{namespace}/{type}/operators.md` | Class operator overloads page — all operator overloads for a type on one page |
| `{namespace}/operators.md` | Namespace operator overloads page — free-function operator overloads for a namespace |

An AI agent can read the root index first, drill into the relevant namespace or type
page, and then read the member detail — consuming only as much context as the task
requires.

### File Naming

File and folder names are made legal on both Windows and Linux so the output can be checked
out anywhere. Template names such as `Foo<int>` are written as `Foo{int}.md`; reserved Windows
device names (`CON`, `PRN`, `AUX`, `NUL`, `COM1`-`COM9`, `LPT1`-`LPT9`) get a trailing `_`
(for example a type `Aux` becomes `Aux_.md`); any other illegal character (such as `:`) becomes `_`.
A class template specialization keeps its template arguments, without whitespace: `traits<int>` is
`traits{int}.md`, `traits<T *>` is `traits{T_}.md`, and `pair<int, T>` is `pair{int,T}.md`; it is
listed right after its primary template, and type links still go to the primary template. A specialization whose
arguments are written through a macro is named with the arguments clang reports, a dependent template-id without its
namespaces (`type_constant<basic_string_view<Char>, Char>`), so its name and page do not depend on the clang version.
Links inside the pages use the same names, while link text keeps the original C++ name.
All names are decided up front by one registry. When two declarations in one folder would share a name
(compared without regard to case, for example a class and a function with the same name, or `Foo` and
`foo`), the first in a fixed order keeps the plain name and the others get `-2`, `-3`, and so on. A name
equal to the reserved `operators` or `api` pages is displaced the same way. Overloads of one function
share one page, each under a heading with its parameter types and the `const`, `volatile`, `&`, and `&&` qualifiers
written after them (`get() const`, `subset() &&`), so overloads that differ only in those qualifiers have distinct
headings and anchors. A constructor is shown by its own name, without the template arguments of its class
(`box()` in `box<U, M, true>`). See `docs/design/api-mark-core/file-naming-rules.md`.

### Single File (`--format single-file`)

All content is written to a single `api.md` file using a flat heading hierarchy:

| Level | Content |
| --- | --- |
| H1 | Library name |
| H2 | Namespace |
| H3 | Type (with prototype code block and member bullet list) |
| H4 | Individual member (signature, parameters, return value, example) |

Single-file output is best suited for contexts where a complete, linear reference is
preferred over a navigable multi-file tree, such as attaching documentation to a chat
context window.

The levels above are for the default `--depth 1`. `--depth` moves every heading, `--title`
replaces the text of the top heading, `--no-title` leaves the top heading out and moves
every other heading up one level, and `--compact-members` writes the H4 members as anchored
bold entries; see *Single-File Headings* in the *CLI Reference*.

### Names in Markdown

C++ names, signatures, and types are written so that they render as declared in both formats.
Characters that Markdown would read as syntax get a backslash in headings, member lists, link
texts, and table cells: `int* operator*(int* b)` is written as `operator\*(int \*)`, and
`std::vector<int>` as `std::vector\<int\>`, so the asterisk does not start emphasis and the angle
brackets do not disappear as an HTML tag. An underscore inside a word (`set_value`) stays as written.
A pipe is escaped only inside tables, so the heading of `operator|` reads `operator|(Flags, Flags)`.
Using-declarations are shown as code spans. Doc-comment text is Markdown and is passed through, with
only the characters HTML would misread escaped (see *Doc Comments*).

The escapes do not change heading anchors: the anchor is the GitHub slug of the rendered heading,
which is the slug of the name as declared, so `operator\*(int \*)` and `operator*(int *)` give the
same anchor.

## Documentation Coverage Enforcement

ApiMark can enforce that your public API surface (or a broader visibility tier)
carries a Doxygen `@brief`/summary, in addition to generating documentation from
whatever comments exist today. This is opt-in and disabled by default.

Pass `--enforce-docs <tier>` to enable the check, where `<tier>` is one of:

- `Public` — flags public classes, functions, fields, enums, type aliases, concepts, namespace-scope variables, and
  dependent using-declarations missing a summary.
- `PublicAndProtected` — additionally flags protected class members.
- `All` — flags every declaration regardless of access specifier.

This enforcement tier is independent of `--visibility`, which only controls
what gets emitted into the generated Markdown; you can, for example, generate
`Public`-only documentation while enforcing coverage at the `All` tier to
catch undocumented internal helpers before they become public.

By default, undocumented items are reported to the console but do not fail
the build (`--enforce-docs-severity Warning`, the default). Pass
`--enforce-docs-severity Error` to fail the build (non-zero exit code) when
one or more undocumented items are found:

```text
apimark cpp --includes include/ --output docs/api \
  --enforce-docs Public --enforce-docs-severity Error
```

Declarations are excluded from the check exactly as they are excluded from
generated output: `[[deprecated]]` declarations are skipped unless
`--include-obsolete` is also specified, and names reserved for the
implementation and the special members a macro generates (see
[Declarations Produced by Macros](#declarations-produced-by-macros)) are never
counted. A declaration is considered
"documented" when it has a non-empty Doxygen `@brief`/summary; completeness
of `@param`/`@tparam`/`@return`/`@throws` tags is not checked: a template parameter without `@tparam` text is not
reported, the same as a function parameter without `@param` text, and shows *No description provided.* in the
*Template Parameters* table.

Unlike the `dotnet` subcommand, the `cpp` subcommand has no `--exclude`
equivalent — `CppGeneratorOptions` only supports file-selection glob patterns
(`--api-headers`), not a namespace/type exclude-pattern option. Declarations
in headers matched by `--api-headers` are always in scope for enforcement.

## MSBuild Integration

Add the `DemaConsulting.ApiMark.MSBuild` NuGet package to your `.vcxproj`:

```xml
<ItemGroup>
  <PackageReference Include="DemaConsulting.ApiMark.MSBuild" Version="x.y.z" />
</ItemGroup>
```

ApiMark discovers include paths from `AdditionalIncludeDirectories` automatically for
projects where that property is set in the conventional way. For projects with unusual
include structures, generated headers, or complex NuGet arrangements, use the
`apimark cpp` CLI command directly for full control.

### C++-Specific MSBuild Properties

| Property | Default | Description |
| --- | --- | --- |
| `ApiMarkIncludePaths` | *(auto-detected)* | Include directory paths passed to Clang as `-I` paths (see below) |
| `ApiMarkApiHeaders` | *(unset)* | Glob and exclusion patterns selecting the documented headers (see below) |
| `ApiMarkLibraryName` | `$(MSBuildProjectName)` | Library name used as the top-level heading in `api.md` |
| `ApiMarkLibraryDescription` | *(unset)* | Optional description for the `api.md` introduction paragraph |
| `ApiMarkLibraryDescriptionFile` | *(unset)* | Markdown file with that description, relative to the project folder |
| `ApiMarkNamespaceDocs` (items) | *(none)* | Markdown file (`Include`) with the text of the namespace in `Namespace` |
| `ApiMarkDefines` | *(unset)* | Semicolon-separated preprocessor definitions (e.g. `MYLIB_API=;NDEBUG`) |
| `ApiMarkCppStandard` | `c++17` | C++ language standard passed to Clang |
| `ApiMarkClangPath` | *(auto-discovered)* | Path to clang executable; overrides PATH / xcrun / vswhere discovery |
| `ApiMarkClangTimeoutMs` | `120000` | Timeout in milliseconds for the clang subprocess |
| `ApiMarkClangArgs` | *(unset)* | Semicolon-separated arguments passed to clang verbatim (see below) |
| `ApiMarkVisibility` | `Public` | Visibility filter: `Public`, `PublicAndProtected`, `All` |
| `ApiMarkIncludeObsolete` | `false` | Include deprecated members in generated output |
| `ApiMarkEnforceDocs` | (unset) | Enforcement visibility tier for documentation-coverage checking (see below) |
| `ApiMarkEnforceDocsSeverity` | `Warning` | Severity when undocumented items are found (see below) |

Property details:

- `ApiMarkIncludePaths`: semicolon-separated include directory paths passed to Clang as `-I` paths. Defaults to the
  resolved `AdditionalIncludeDirectories` from all `ClCompile` items (including NuGet-injected paths). Set explicitly
  to override auto-detection. When `ApiMarkApiHeaders` is not set, all headers with recognized C++ extensions under
  these paths are documented.
- `ApiMarkApiHeaders`: semicolon-separated, order-preserved list of glob and exclusion pattern strings. Entries with `!`
  are exclusion patterns; gitignore-style last-match-wins semantics apply. When unset, all headers with recognized C++
  extensions under `ApiMarkIncludePaths` are documented.
- `ApiMarkClangArgs`: each trimmed, non-empty entry is forwarded as one `--clang-arg`, in order (for example
  `--target=arm-none-eabi;-Wall`); see *Passing Arguments to Clang*.
- `ApiMarkEnforceDocs`: `Public`, `PublicAndProtected`, or `All`; omitted disables enforcement.
- `ApiMarkEnforceDocsSeverity`: `Warning` (report only) or `Error` (fail the build); only takes effect when
  `ApiMarkEnforceDocs` is also set.

See the *MSBuild Integration* section for common properties (`ApiMarkOutputDir`,
`ApiMarkFormat`, `DisableApiMark`) that apply to all project types.

### Configuration Example

```xml
<PropertyGroup>
  <!-- Change the output directory -->
  <ApiMarkOutputDir>$(MSBuildProjectDirectory)\docs\api</ApiMarkOutputDir>

  <!-- Set the library name used in api.md heading -->
  <ApiMarkLibraryName>MyLibrary</ApiMarkLibraryName>

  <!-- Add a one-line description to api.md -->
  <ApiMarkLibraryDescription>A fast, portable geometry library.</ApiMarkLibraryDescription>

  <!-- Use C++20 -->
  <ApiMarkCppStandard>c++20</ApiMarkCppStandard>

  <!-- Override clang path (optional; normally auto-discovered) -->
  <!-- <ApiMarkClangPath>C:\Program Files\LLVM\bin\clang.exe</ApiMarkClangPath> -->

  <!-- Document all headers except a detail/ subtree (gitignore-style last-match-wins) -->
  <!-- <ApiMarkApiHeaders>**/*;!**/detail/**</ApiMarkApiHeaders> -->

  <!-- Re-include one header from the excluded subtree -->
  <!-- <ApiMarkApiHeaders>**/*;!**/detail/**;**/detail/public_api.h</ApiMarkApiHeaders> -->

  <!-- Override include paths (optional; defaults to AdditionalIncludeDirectories) -->
  <!-- <ApiMarkIncludePaths>$(MSBuildProjectDirectory)\include</ApiMarkIncludePaths> -->
</PropertyGroup>
```
