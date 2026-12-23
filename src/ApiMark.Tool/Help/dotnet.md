---
title: .NET libraries
summary: Document a .NET assembly from the DLL and the XML documentation file.
aliases:
  - csharp
  - net
  - assembly
  - xml-doc
tags:
  - reference
order: 3
see-also:
  - output
  - doc-coverage
  - msbuild
examples:
  - name: doc-file
    kind: snippet
    language: xml
    save-as: doc-file.xml
    description: Make the compiler write the XML documentation file.
    content: |
      <PropertyGroup>
        <GenerateDocumentationFile>true</GenerateDocumentationFile>
      </PropertyGroup>
  - name: generate
    kind: command
    language: shell
    description: Write the gradual pages of MyLib.dll to the folder api.
    content: '{{tool}} dotnet --assembly MyLib.dll --xml-doc MyLib.xml --output api'
    expect: 'Parsing assembly: MyLib.dll'
  - name: single-file
    kind: command
    language: shell
    description: Write the whole reference to api/api.md.
    content: '{{tool}} dotnet --assembly MyLib.dll --xml-doc MyLib.xml --output api --format single-file'
  - name: public-only
    kind: command
    language: shell
    description: Leave out the protected members.
    content: '{{tool}} dotnet --assembly MyLib.dll --xml-doc MyLib.xml --output api --visibility Public'
  - name: missing-xml-doc
    kind: command
    language: shell
    description: The XML documentation file is required. Exits 1.
    content: '{{tool}} dotnet --assembly MyLib.dll --output api'
    exit: 1
    expect: 'Error: --xml-doc is required for the dotnet subcommand.'
---
`{{tool}} dotnet` documents a compiled .NET assembly from the DLL and the
XML documentation file that the compiler writes beside it. Both must exist;
turn the XML file on in the project (snippet: [[#doc-file]]). The examples
read MyLib.dll and MyLib.xml; use your own assembly and its XML file.

```shell
{{tool}} dotnet --assembly MyLib.dll --xml-doc MyLib.xml --output api
```

The tool prints `Parsing assembly: FILE` and the number of types and
namespaces it found.

## Options

- --assembly PATH: The assembly to document. Required.
- --xml-doc PATH: Its XML documentation file. Required.
- --output DIR: The folder for the pages. Required.
- --visibility VALUE: Public, PublicAndProtected (default), or All.
- --include-obsolete: Also document `[Obsolete]` types and members.
- --exclude PATTERN: Leave out a namespace or full type name (Outer.Inner
  for a nested type, with the types in it); `*` is a wildcard.
- --reference-paths DLL: A referenced assembly, for `<inheritdoc/>`.
- --external-link ASSEMBLY=PATH: Link the types of ASSEMBLY to its pages.
- --library-description TEXT: The text at the top of api.md.
- --library-description-file PATH: Read that text from a UTF-8 Markdown file,
  such as the README; its headings move below the top heading.
- --namespace-doc NS=PATH: The text of namespace NS from a UTF-8 Markdown
  file; a NamespaceDoc class is the other way, and NS may use only one.
- --enforce-docs TIER: Report undocumented items (more in [[doc-coverage]]).

--exclude, --reference-paths, --external-link, and --namespace-doc may be
repeated. The
value of --external-link always has the form ASSEMBLY=PATH; a PATH alone is
an argument error. PATH is relative to the output folder or an http(s)
address of the reference that {{tool}} wrote for ASSEMBLY, and the DLL of
ASSEMBLY must also be given with --reference-paths. Without either description
option, api.md uses the description of the assembly; giving both is an error.

For `<inheritdoc/>` of framework members such as `Object.ToString`, pass the
targeting pack's System.Runtime.dll, found in the .NET folder under
`packs/Microsoft.NETCore.App.Ref/<version>/ref/net10.0`; the XML file
beside it, and beside every assembly loaded from its folder, is read.

## Format and coverage

--format single-file writes one api.md instead of a tree of pages (more in
[[output]]). --enforce-docs lists the items without a `<summary>` (more in
[[doc-coverage]]).
