---
title: C++ libraries
summary: Document C++ headers with clang, and see what it skips, such as member function templates.
aliases:
  - clang
  - headers
tags:
  - reference
order: 4
see-also:
  - output
  - doc-coverage
  - msbuild
examples:
  - name: header
    kind: source
    language: cpp
    save-as: include/point.h
    description: A header with Doxygen comments.
    content: |
      #pragma once

      namespace geo
      {
      /// @brief A point in the plane.
      struct Point
      {
          /// @brief The horizontal coordinate.
          double x;

          /// @brief The vertical coordinate.
          double y;
      };

      /// @brief Returns the distance between two points.
      /// @param a The first point.
      /// @param b The second point.
      /// @return The straight-line distance.
      double distance(const Point& a, const Point& b);
      }  // namespace geo
  - name: generate
    kind: snippet
    language: shell
    save-as: generate.sh
    description: Document every header below include. Needs clang.
    content: |
      {{tool}} cpp --includes include --output api
  - name: api-headers
    kind: snippet
    language: shell
    save-as: api-headers.sh
    description: Document only the public headers. Needs clang.
    content: |
      {{tool}} cpp --includes include --output api \
        --api-headers "include/**" --api-headers "!include/detail/**"
  - name: clang-path
    kind: snippet
    language: shell
    save-as: clang-path.sh
    description: Choose the clang to run and give it more time.
    content: |
      export APIMARK_CLANG_PATH=/usr/bin/clang-18
      {{tool}} cpp --includes include --output api --clang-timeout-ms 300000
  - name: clang-path-windows
    kind: snippet
    language: powershell
    save-as: clang-path-windows.ps1
    description: Use clang from a versioned LLVM folder on Windows.
    content: |
      $env:APIMARK_CLANG_PATH = 'C:\Program Files\LLVM\VERSION\bin\clang.exe'
      {{tool}} cpp --includes include --output api
  - name: ci-clang
    kind: snippet
    language: yaml
    save-as: ci-clang.yaml
    description: GitHub Actions steps that install clang on an Ubuntu runner and run the tool.
    content: |
      - name: Install clang
        run: sudo apt-get update && sudo apt-get install --yes clang
      - name: Run {{tool}}
        run: dotnet {{tool}} cpp --includes include --output docs/api
  - name: missing-includes
    kind: command
    language: shell
    description: An include folder is required. Exits 1.
    content: '{{tool}} cpp --output api'
    exit: 1
    expect: 'Error: --includes is required for the cpp subcommand.'
  - name: missing-root
    kind: command
    language: shell
    description: An include folder that does not exist. Exits 1.
    content: '{{tool}} cpp --includes inc --output api'
    exit: 1
    expect: 'Error: Public include root not found'
  - name: clang-arg
    kind: snippet
    language: shell
    save-as: clang-arg.sh
    description: Parse headers written for an ARM processor. Needs clang.
    content: |
      {{tool}} cpp --includes include --output api --clang-arg --target=arm-none-eabi
  - name: missing-clang-arg
    kind: command
    language: shell
    description: --clang-arg needs a value. Exits 1.
    content: '{{tool}} cpp --includes include --output api --clang-arg'
    exit: 1
    expect: '--clang-arg requires a clang argument'
  - name: test-framework
    kind: snippet
    language: shell
    save-as: test-framework.sh
    description: Document tests written with test-framework macros. Needs clang.
    content: |
      {{tool}} cpp --includes tests --output test-docs \
        --clang-arg -isystem --clang-arg "$FRAMEWORK_INCLUDE"
---
`{{tool}} cpp` runs clang to read C++ headers with Doxygen comments, such as
`///` or `/** */` with @brief, @param, @tparam, @return, and @throws (full file:
[[#header]]). Install LLVM clang first; the commands that generate pages
need it.

```shell
{{tool}} cpp --includes include --output api
```

Without --api-headers, every .h, .hpp, .hxx, and .h++ file below each
include folder is documented, and each folder must exist (example:
[[#missing-root]]).

## Options

- --includes DIR: An include folder for clang -I. Required.
- --api-headers GLOB: The headers to document; `!` excludes.
- --output DIR: The folder for the pages. Required.
- --library-name NAME: The top heading; default: the output folder name.
- --library-description TEXT: The text at the top of api.md.
- --defines A,B: Preprocessor definitions, such as `MYLIB_API=,NDEBUG`.
- --cpp-standard STD: The language standard; default c++17.
- --visibility VALUE: Public (default), PublicAndProtected, or All.
- --include-obsolete: Also document deprecated items.
- --clang-path PATH: The clang to run.
- --clang-timeout-ms MS: Time limit for clang, at least 1000.
- --clang-arg ARG: An argument for clang, such as `--target=arm-none-eabi`;
  may be repeated.
- --enforce-docs TIER: Report undocumented items (more in [[doc-coverage]]).

--includes and --api-headers may be repeated. --api-headers globs are
relative to the current folder; a `!` pattern removes files from those that
the other patterns select (example: [[#api-headers]]). A glob ending in a
bare `*` selects only header files. Quote globs so that the shell does not
expand them.

## Arguments for clang

Each --clang-arg value goes to clang as given, in order, after the tool's
own arguments, so `-std=c++20` replaces --cpp-standard (example:
[[#clang-arg]]). Headers written for another target may also need
`--sysroot` or `-isystem`. A value may start with `-` but may not be one of
the tool's options, such as `-v`; use clang's long form, `--verbose`. Write
`@@FILE` to give clang its own `@FILE`. A missing value is an error
(example: [[#missing-clang-arg]]).

## What is documented

Namespaces, including members of `extern "C"` blocks; defined classes,
structs, and unions; class templates and their explicit and partial
specializations (pages such as `traits{int}`); enums; `using` aliases,
`typedef`s (shown as `using`), and alias templates; concepts (C++20; use
--cpp-standard c++20); free functions and function templates, including
operators; and variables and variable templates. In a class:
constructors, methods, operators, fields (members of anonymous unions
included), static data members, and public nested classes, enums, and
aliases; `using Base::f;` adds base members. Union members follow the
--visibility rules of struct members. A `constexpr` value is shown only
for a literal of up to 64 characters; template parameters are shown as
declared.

Declarations a macro produces, such as `TEST_CLASS` and `TEST_METHOD` test
classes and methods, are documented under the header that uses the macro.
Undocumented classes, functions, fields, enums, and aliases among them take
the `///` or `/** */` comment above the macro use (not enum values or
concepts). Give clang the framework's include folder with `-isystem`
([[#test-framework]]).

## What is not documented

Member function templates; specializations in a class or of variable
templates; the fields of `typedef struct { ... } name_t;`; `using` of
types, inheriting constructors, and dependent `using Base<T>::f;`; macro
definitions; destructors; and friend declarations. The tool skips them
without a warning, even with Doxygen comments, and also reserved names
(`__name`, `_Name`) and deleted, defaulted, or implicit special members
from macros.

## Finding clang

The tool runs --clang-path, else the APIMARK_CLANG_PATH environment
variable, else `clang` on the PATH, else `xcrun clang` on macOS, else on
Windows the LLVM clang of Visual Studio, then
`C:\Program Files\LLVM\bin\clang.exe`. --clang-path and APIMARK_CLANG_PATH
name the clang program itself, not its folder, and a path that does not
exist is an error; the search does not go on. On the PATH, only the name
`clang` is found, so name `clang-18` and the like with the variable
(example: [[#clang-path]]). For clang in another folder, such as a
versioned `C:\Program Files\LLVM\VERSION\bin`, point the variable or
--clang-path at clang.exe in that folder (example: [[#clang-path-windows]]),
or put the folder on the PATH. clang must finish within --clang-timeout-ms,
else APIMARK_CLANG_TIMEOUT_MS, else 120000 ms.

## CI

Install clang on the runner too. On Ubuntu, install it with apt-get after
the steps that set up the tool (steps: [[#ci-clang]], after
[[getting-started#ci-steps]]). On Windows, install LLVM with its installer,
which puts clang in `C:\Program Files\LLVM\bin`.
