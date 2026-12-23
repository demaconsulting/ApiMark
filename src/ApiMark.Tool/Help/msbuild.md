---
title: MSBuild integration
summary: Generate the API reference after every build with the MSBuild package.
aliases:
  - msbuild-package
  - csproj
  - vcxproj
  - build-integration
tags:
  - reference
order: 9
see-also:
  - dotnet
  - cpp
  - doc-coverage
examples:
  - name: package-reference
    kind: snippet
    language: xml
    save-as: package-reference.xml
    description: Add the package to a .csproj or .vcxproj project.
    content: |
      <ItemGroup>
        <PackageReference Include="DemaConsulting.ApiMark.MSBuild" Version="x.y.z" />
      </ItemGroup>
  - name: properties
    kind: snippet
    language: xml
    save-as: properties.xml
    description: Choose the folder and the format, and fail on gaps.
    content: |
      <PropertyGroup>
        <GenerateDocumentationFile>true</GenerateDocumentationFile>
        <ApiMarkOutputDir>$(MSBuildProjectDirectory)\docs\api</ApiMarkOutputDir>
        <ApiMarkFormat>single-file</ApiMarkFormat>
        <ApiMarkEnforceDocs>Public</ApiMarkEnforceDocs>
        <ApiMarkEnforceDocsSeverity>Error</ApiMarkEnforceDocsSeverity>
      </PropertyGroup>
  - name: namespace-docs
    kind: snippet
    language: xml
    save-as: namespace-docs.xml
    description: Take the text of two namespace pages from Markdown files.
    content: |
      <ItemGroup>
        <ApiMarkNamespaceDocs Include="docs/ns/MyLib.md" Namespace="MyLib" />
        <ApiMarkNamespaceDocs Include="docs/ns/MyLib.Io.md" Namespace="MyLib.Io" />
      </ItemGroup>
---
The package DemaConsulting.ApiMark.MSBuild runs a copy of {{tool}} that it
carries after each successful build of the project, so no tool install is
needed (snippet: [[#package-reference]]). It needs the .NET 10 runtime or
later. A .vcxproj project is documented as `cpp`, any other project as
`dotnet`; set ApiMarkLanguage to choose. VHDL has no MSBuild support. A
project with several target frameworks is documented once, for the first
one, so pages of removed items are also deleted once per build.

## Common properties

Set them in a `PropertyGroup` of the project (snippet: [[#properties]]):

- ApiMarkOutputDir: The folder; default api beside the project.
- ApiMarkFormat: gradual (default) or single-file.
- ApiMarkTitle: Text of the top heading, as --title.
- ApiMarkNoTitle: true leaves out the top heading of a single file, as
  --no-title.
- ApiMarkCompactMembers: true writes the members of a single file as bold
  entries, as --compact-members.
- ApiMarkKeepStalePages: true keeps the pages of removed items, as
  --keep-stale-pages (more in [[output]]).
- ApiMarkVisibility, ApiMarkIncludeObsolete, ApiMarkLibraryName, and
  ApiMarkLibraryDescription: As the matching options.
- ApiMarkLibraryDescriptionFile: A UTF-8 Markdown file, such as the package
  README, for the text at the top of api.md, relative to the project
  folder; not together with ApiMarkLibraryDescription. Visual Studio
  rebuilds a .csproj when only this file changed; a .vcxproj needs a
  rebuild.
- ApiMarkNamespaceDocs items: A Markdown file (Include) for the namespace
  in the required Namespace metadata, as --namespace-doc (snippet:
  [[#namespace-docs]]).
- ApiMarkEnforceDocs and ApiMarkEnforceDocsSeverity: As the matching
  options (more in [[doc-coverage]]).
- DisableApiMark: true turns generation off.
- ApiMarkPackDocs: true adds the pages to the NuGet package as api/,
  without the page lists (.apimark-manifest, .apimark-manifest-NAME)
  and the temporary .fs-HEX.tmp files of a killed build.

An ApiMarkLibraryDescription longer than 20 lines or 2,000 characters
gives warning APIMARK001, which suggests the file instead, and a namespace
file for a namespace without a page gives APIMARK002; add the code to
NoWarn to silence it.

## .NET projects

The assembly and its XML file are found from the build; turn on
GenerateDocumentationFile. ApiMarkExclude lists patterns for --exclude.
The referenced assemblies become --reference-paths unless you set
ApiMarkReferencePaths or ApiMarkDisableReferencePathsHarvest.
ApiMarkExternalLinks lists `ASSEMBLY=PATH` pairs, separated by `;`; a
`{version}` in a path becomes ApiMarkLinkVersion, else PackageVersion,
else Version.

## C++ projects

ApiMarkIncludePaths defaults to the include folders of the project.
ApiMarkApiHeaders, ApiMarkDefines, ApiMarkCppStandard, ApiMarkClangPath,
and ApiMarkClangTimeoutMs match the options of `cpp` (more in [[cpp]]).
ApiMarkClangArgs lists arguments for --clang-arg, separated by `;`.

## Several trees

ApiMarkOutput items, each with OutputDir and an optional Format and
Visibility, write more than one tree in one build and replace the three
matching properties. Each item keeps its own page list, named after its
Include (.apimark-manifest-NAME, in lower case), so items may share a
folder and keep each other's pages; a page both write, such as api.md,
holds the last item's version. Two items whose names give the same list
name may not share a folder; the build fails instead. After renaming an
item, delete its old list file once. A relative OutputDir is relative to
the project folder. Give each project its own folder, or set
ApiMarkKeepStalePages.
