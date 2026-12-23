# ![ApiMark: Markdown API reference from .NET, C++ and VHDL][hero]

<!-- IMPORTANT: All links in this file must be absolute URLs.
     This file is distributed in packages and relative links will not resolve. -->

[![GitHub forks](https://img.shields.io/github/forks/demaconsulting/ApiMark?style=plastic)](https://github.com/demaconsulting/ApiMark/network/members)
[![GitHub stars](https://img.shields.io/github/stars/demaconsulting/ApiMark?style=plastic)](https://github.com/demaconsulting/ApiMark/stargazers)
[![GitHub contributors](https://img.shields.io/github/contributors/demaconsulting/ApiMark?style=plastic)](https://github.com/demaconsulting/ApiMark/graphs/contributors)
[![License](https://img.shields.io/github/license/demaconsulting/ApiMark?style=plastic)](https://github.com/demaconsulting/ApiMark/blob/main/LICENSE)
[![Build](https://img.shields.io/github/actions/workflow/status/demaconsulting/ApiMark/build_on_push.yaml)](https://github.com/demaconsulting/ApiMark/actions/workflows/build_on_push.yaml)
[![Quality Gate](https://sonarcloud.io/api/project_badges/measure?project=demaconsulting_ApiMark&metric=alert_status)](https://sonarcloud.io/dashboard?id=demaconsulting_ApiMark)
[![Security](https://sonarcloud.io/api/project_badges/measure?project=demaconsulting_ApiMark&metric=security_rating)](https://sonarcloud.io/dashboard?id=demaconsulting_ApiMark)
[![NuGet](https://img.shields.io/nuget/v/DemaConsulting.ApiMark.MSBuild?style=plastic)](https://www.nuget.org/packages/DemaConsulting.ApiMark.MSBuild)

## Overview

ApiMark generates compact, AI-friendly API reference documentation in Markdown
from source code and associated metadata (XML doc comments, header files,
docstrings, etc.). The output is designed for gradual disclosure: an AI can
read a lightweight index, drill into a namespace summary, and then read a full
type page — consuming only as much context as the task requires.

The workflow below shows how to use it: document your code, run ApiMark from MSBuild or the CLI,
and give the resulting Markdown to an AI agent or ship it with your package.

![ApiMark workflow: document your code, run ApiMark, get Markdown, then use it with an AI agent, your repository or your NuGet package](https://raw.githubusercontent.com/demaconsulting/ApiMark/main/docs/images/workflow.png)

## Features

- 📄 **Compact Markdown Output** - AI-friendly API reference from source code
- 🔍 **Gradual Disclosure** - Index → namespace → type → member detail
- 🗂️ **Multiple Output Formats** - Gradual-disclosure (file-per-type) or single `api.md` via `--format`, with
  `--depth`, `--title`, and `--no-title` to embed the single file in a larger document and `--compact-members` to
  keep members out of its table of contents
- 🧹 **Stale Page Removal** - pages of removed or renamed items (or of the other format) are deleted on the next run;
  files ApiMark did not write, or pages edited since, are never touched, every page and page list is replaced in one
  step (a page whose generation fails keeps its earlier content), a link at a page path is replaced rather than
  written through, a link at a page list path is left in place and never read or written through, pages are never
  written, and stale pages and page lists never read or deleted, through a link inside the
  folder, runs that share a folder with different `--manifest-key` values keep each other's pages, and
  `--keep-stale-pages` turns the removal off
- 💡 **Example Code Blocks** - `<example><code>` (C#), and `@code`/`@endcode` (Doxygen) and Markdown fenced or indented
  blocks (C++), rendered in output
- 🔷 **C#/.NET Support** - Mono.Cecil + XML documentation comments, inherited-member listings, C# 14 extension
  members grouped by receiver, caller-relevant attributes in signatures (`[NotNullWhen(true)]`, `[DllImport]`),
  cross-assembly `<inheritdoc/>` and `<see cref>` links
- 📝 **Documentation Coverage Enforcement** - opt-in `--enforce-docs` warns or fails the build on undocumented API
  surface (.NET, C++, VHDL)
- ➕ **C++ Support** - `clang -ast-dump=json` + Doxygen-style comments, including test classes and methods
  declared with unit-test framework macros such as `TEST_CLASS`/`TEST_METHOD`; `@throws`, `@retval`, `@see`,
  `@warning`, `@pre`, and the other Doxygen commands are rendered as sections
- 🔶 **VHDL Support** - Entities, packages, and subprograms from a built-in VHDL-2008 parser + `--!` doc comments,
  including `@test` lists for test benches, `@file` descriptions, and documented architecture internals
- 🔧 **MSBuild Integration** - Auto-documents `.csproj` and `.vcxproj` builds
- 📘 **README as Landing Text** - `--library-description-file` / `ApiMarkLibraryDescriptionFile` put a Markdown file,
  such as the package README, at the top of `api.md`, its headings nested below the page title
- 🗂️ **Namespace Text** - Write a namespace's overview in a `NamespaceDoc` class or a doc comment, or in a Markdown
  file with `--namespace-doc` / `ApiMarkNamespaceDocs`
- 🖥️ **CLI Tool** - `apimark` dotnet tool covering all languages
- 🤖 **AI-Optimized** - Minimal noise, explicit navigation links
- 🌐 **Multi-Platform** - Windows, Linux, and macOS on .NET 10 and 11
- ✅ **Self-Validation** - Built-in qualification tests that generate and check sample API docs end to end, for
  regulated environments
- 💡 **Built-in Help** - `apimark help` serves help topics with runnable examples, search, and JSON output for AI
  agents

## Platform Support

| Platform | .NET | C++ | VHDL |
| --- | --- | --- | --- |
| Windows | ✅ | ✅ | ✅ |
| Linux | ✅ | ✅ | ✅ |
| macOS | ✅ | ✅ | ✅ |

## Prerequisites

### C++ Support

C++ documentation generation requires `clang` to be installed and available:

- **Windows**: Install [LLVM](https://releases.llvm.org/) or the "C++ Clang tools for Windows"
  component via the Visual Studio Installer. The `ApiMarkClangPath` MSBuild property or `--clang-path`
  CLI option can point to a specific installation.
- **macOS**: Xcode Command Line Tools (`xcode-select --install`) — `clang` is included.
- **Linux**: Install via the system package manager (e.g. `apt install clang` or `dnf install clang`).

Large C++ projects with a slow clang invocation can raise the 120-second default timeout via
`--clang-timeout-ms`, `ApiMarkClangTimeoutMs`, or the `APIMARK_CLANG_TIMEOUT_MS` environment
variable. Headers written for another target, such as an embedded ARM processor, can pass clang
its own arguments with `--clang-arg` (for example `--clang-arg --target=arm-none-eabi`) or the
`ApiMarkClangArgs` MSBuild property.

### VHDL Support

VHDL documentation generation has no additional prerequisites. Parsing is done
in-process by ApiMark's own VHDL-2008 declaration parser (on the ANTLR4 runtime) — no external tools required.

.NET support has no additional prerequisites beyond the .NET SDK.

## Installation

### CLI Tool

```bash
dotnet tool install --global DemaConsulting.ApiMark.Tool
```

### MSBuild Integration

**C# projects** — add the NuGet package to your `.csproj`:

```xml
<ItemGroup>
  <PackageReference Include="DemaConsulting.ApiMark.MSBuild" Version="x.y.z" />
</ItemGroup>
```

Enable XML documentation generation so ApiMark can read doc comments:

```xml
<PropertyGroup>
  <GenerateDocumentationFile>true</GenerateDocumentationFile>
</PropertyGroup>
```

**C++ projects** — add the NuGet package to your `.vcxproj`:

```xml
<ItemGroup>
  <PackageReference Include="DemaConsulting.ApiMark.MSBuild" Version="x.y.z" />
</ItemGroup>
```

ApiMark discovers include paths from `AdditionalIncludeDirectories` automatically
for projects with a conventional layout. For projects with unusual include
structures, generated headers, or complex NuGet arrangements, use the CLI directly
for full control over what gets passed to clang.

## Usage

### CLI Usage

```bash
# Generate API documentation from a .NET assembly
apimark dotnet --assembly MyProject.dll --xml-doc MyProject.xml --output docs/api

# Generate a single-file API reference
apimark dotnet --assembly MyProject.dll --xml-doc MyProject.xml --output docs/api --format single-file

# Embed a single-file reference under an existing level-2 chapter heading: leave out the
# top heading so that the namespaces start at level 3
apimark dotnet --assembly MyProject.dll --xml-doc MyProject.xml --output docs/api --format single-file \
  --no-title --depth 3

# Keep a single-file table of contents short: members become anchored bold entries, not headings
apimark cpp --includes include/ --output docs/api --format single-file --compact-members

# Two runs share one output folder: each keeps its own page list (--manifest-key), so neither
# deletes the other's pages; api.md holds the index of the run that ran last
apimark vhdl --source "src/core/*.vhd" --output docs/api --manifest-key core
apimark vhdl --source "src/io/*.vhd" --output docs/api --manifest-key io

# Generate API documentation from C++ public headers (document all headers under include/)
apimark cpp --includes include/ --output docs/api

# Generate a single-file C++ API reference
apimark cpp --includes include/ --output docs/api --format single-file

# Document only specific headers using --api-headers patterns (gitignore-style, ordered)
apimark cpp \
  --includes include/ \
  --api-headers "include/**" \
  --api-headers "!include/detail/**" \
  --api-headers "include/detail/public_api.h" \
  --output docs/api

# Generate API documentation from all .vhd files in the src directory
apimark vhdl --source "src/**/*.vhd" --output docs/api

# Generate with exclusions (gitignore-style)
apimark vhdl --source "src/**/*.vhd" --source "!src/tb/**/*.vhd" --output docs/api

# List the built-in help topics, then read one
apimark help
apimark help getting-started
```

Run `apimark --help` for all options. Run `apimark help` for help topics with worked examples, including one topic
per language: `apimark help dotnet`, `apimark help cpp`, and `apimark help vhdl`.

### MSBuild Usage

Documentation is generated automatically after every build. Output goes to
`$(MSBuildProjectDirectory)\api` by default. Configure with MSBuild properties:

```xml
<PropertyGroup>
  <!-- Change the output directory -->
  <ApiMarkOutputDir>$(MSBuildProjectDirectory)\docs\api</ApiMarkOutputDir>

  <!-- C# projects document public and protected members by default;
       set Public to document public members only -->
  <ApiMarkVisibility>Public</ApiMarkVisibility>

  <!-- Link types from referenced assemblies that are also documented with ApiMark (C# only) -->
  <ApiMarkExternalLinks>Other.Lib=../Other.Lib/api</ApiMarkExternalLinks>

  <!-- Use the package README as the landing text of api.md; its headings move below the page title -->
  <ApiMarkLibraryDescriptionFile>README.md</ApiMarkLibraryDescriptionFile>

  <!-- Include the generated api/ folder in the NuGet package (C# only);
       pages of removed or renamed types are deleted at build time, so they are not packed -->
  <ApiMarkPackDocs>true</ApiMarkPackDocs>

  <!-- Keep pages of removed or renamed items instead of deleting them
       (only when several projects share one output folder on purpose) -->
  <!-- <ApiMarkKeepStalePages>true</ApiMarkKeepStalePages> -->

  <!-- Disable generation entirely (e.g., for test projects) -->
  <DisableApiMark>true</DisableApiMark>
</PropertyGroup>
```

See the [User Guide](https://github.com/DemaConsulting/ApiMark/releases) for the full list of properties including
C++-specific options. (The user guide is published as a release artifact so it is accessible from the NuGet package
page, which has no access to repository files.)

## Building

```pwsh
pwsh ./build.ps1 -All
```

## User Guide

The ApiMark User Guide is available on the [ApiMark releases page](https://github.com/DemaConsulting/ApiMark/releases)
(published as a release artifact — the guide is not bundled in the NuGet package).

## Contributing

See [CONTRIBUTING.md](https://github.com/DemaConsulting/ApiMark/blob/main/CONTRIBUTING.md) for guidelines. The clang
JSON reader, the conversion of clang's AST into the C++ model, and the VHDL parser are also fuzz tested; see the
[fuzz testing guide](https://github.com/DemaConsulting/ApiMark/blob/main/fuzz/README.md) for how to run the fuzzer and
keep a finding as a regression test.

## License

This project is licensed under the MIT License — see
[LICENSE](https://github.com/DemaConsulting/ApiMark/blob/main/LICENSE).

## Support

- [Report a bug or request a feature](https://github.com/DemaConsulting/ApiMark/issues)
- [Ask a question or start a discussion](https://github.com/DemaConsulting/ApiMark/discussions)

[hero]: https://raw.githubusercontent.com/demaconsulting/ApiMark/main/docs/images/hero.png
