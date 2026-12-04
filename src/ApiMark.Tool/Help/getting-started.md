---
title: Getting started
summary: Install the tool, check that it works, and write a first API reference.
aliases:
  - start
  - quickstart
  - examples
  - install
tags:
  - tutorial
order: 1
see-also:
  - command-line
  - dotnet
  - msbuild
examples:
  - name: install-local
    kind: snippet
    language: shell
    save-as: install-local.sh
    description: Add the tool to the tool manifest of a repository.
    content: |
      dotnet new tool-manifest
      dotnet tool install --local DemaConsulting.ApiMark.Tool
  - name: ci-steps
    kind: snippet
    language: yaml
    save-as: ci-steps.yaml
    description: GitHub Actions steps that set up .NET and run the tool.
    content: |
      - name: Check out the repository
        uses: actions/checkout@v4
      - name: Set up .NET 10
        uses: actions/setup-dotnet@v4
        with:
          dotnet-version: 10.x
      - name: Restore the local .NET tools
        run: dotnet tool restore
      - name: Build the library
        run: dotnet build src/MyLib --configuration Release --output build
      - name: Run {{tool}}
        run: dotnet {{tool}} dotnet --assembly build/MyLib.dll --xml-doc build/MyLib.xml --output docs/api
  - name: version
    kind: command
    language: shell
    description: Print the version and exit.
    content: '{{tool}} --version'
  - name: validate
    kind: command
    language: shell
    description: Run the built-in self-tests. Exits 0 when none fails.
    content: '{{tool}} --validate'
    expect: 'Failed: 0'
  - name: first-run
    kind: command
    language: shell
    description: Document the .NET library MyLib.dll in the folder api.
    content: '{{tool}} dotnet --assembly MyLib.dll --xml-doc MyLib.xml --output api'
    expect: 'Found 2 types across 1 namespace(s).'
  - name: topic
    kind: command
    language: shell
    description: Print a help topic, here the list of options.
    content: '{{tool}} help command-line'
    expect: '--output'
---
{{tool}} writes Markdown API reference pages from a compiled .NET assembly,
C++ headers, or VHDL source files, into the folder that --output names.
These steps install it as a local tool of a repository, so every command
below starts with `dotnet {{tool}}`. The other topics show the global form,
`{{tool}} ...`; with a local tool, put `dotnet` in front.

1. Install it in the root of the repository. It needs the .NET 10 SDK or
   later:

   ```shell
   dotnet new tool-manifest
   dotnet tool install --local DemaConsulting.ApiMark.Tool
   ```

   Skip `dotnet new tool-manifest` when .config/dotnet-tools.json already
   exists, and commit that file.

2. Check that it works. This prints the version; `dotnet {{tool}} --validate`
   also runs the built-in self-tests and exits 0 when none fails (more in
   [[self-validation]]):

   ```shell
   dotnet {{tool}} --version
   ```

3. Document a library. Name the language first, then its inputs and the
   output folder. This documents MyLib.dll with its XML documentation file
   MyLib.xml and writes the pages to the folder api (more in [[dotnet]],
   [[cpp]], and [[vhdl]] for each language, and in [[output]] for the
   pages):

   ```shell
   dotnet {{tool}} dotnet --assembly MyLib.dll --xml-doc MyLib.xml --output api
   ```

   For .NET and C++ projects, the MSBuild package can run the tool after
   every build instead (more in [[msbuild]]).

## In CI

Restore the local tools, then run the tool with the `dotnet` prefix. In
GitHub Actions, set up .NET 10 first with actions/setup-dotnet (full steps:
[[#ci-steps]]). For C++, also install LLVM clang on the runner (more in
[[cpp]]).

```shell
dotnet tool restore
dotnet {{tool}} dotnet --assembly MyLib.dll --xml-doc MyLib.xml --output api
```

## Global install

For one machine, install the tool globally and run it as `{{tool}}`, without
the `dotnet` prefix:

```shell
dotnet tool install -g DemaConsulting.ApiMark.Tool
```

## More help

`dotnet {{tool}} help TOPIC` prints a topic, such as
`dotnet {{tool}} help command-line`. Add --search WORDS to find a topic, and
--json to get any help answer as JSON. This help describes {{tool}}
{{version}}.
