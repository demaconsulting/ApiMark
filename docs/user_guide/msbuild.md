# MSBuild Integration

The `DemaConsulting.ApiMark.MSBuild` NuGet package adds an MSBuild task that runs
automatically after every build, generating API reference documentation in Markdown
alongside the compiled output.

## Overview

The `ApiMarkTask` runs the `apimark` CLI tool out-of-process immediately after a
successful build. The language is inferred from the project file extension:

- `.vcxproj` → `cpp`
- All other project types → `dotnet`

Set `ApiMarkLanguage` explicitly to override automatic detection.

## Common Properties

| Property | Default | Description |
| --- | --- | --- |
| `ApiMarkOutputDir` | `$(MSBuildProjectDirectory)\api` | Output directory for generated Markdown |
| `ApiMarkFormat` | _(unset, defaults to `gradual`)_ | Output format: `gradual` or `single-file` |
| `ApiMarkTitle` | _(unset)_ | Text of the top heading in both formats, passed as `--title` |
| `ApiMarkNoTitle` | `false` | Set to `true` to leave out the single-file top heading, passed as `--no-title` |
| `ApiMarkCompactMembers` | `false` | Set to `true` to write single-file members as bold entries (`--compact-members`) |
| `ApiMarkKeepStalePages` | `false` | Set to `true` to keep pages of removed items (`--keep-stale-pages`) |
| `ApiMarkLanguage` | _(inferred)_ | Override language detection: `dotnet` or `cpp` |
| `ApiMarkPackDocs` | `false` | Include the `api/` folder in the NuGet package (C# only) |
| `DisableApiMark` | _(unset)_ | Set to `true` to disable generation entirely |

## Multiple Output Trees

To generate both gradual-disclosure and single-file output in the same build, use the
`ApiMarkOutput` item group. Each item specifies an `OutputDir`, an optional `Visibility`,
and an optional `Format`. When `ApiMarkOutput` items are present they replace the scalar
`ApiMarkOutputDir`, `ApiMarkVisibility`, and `ApiMarkFormat` properties:

```xml
<ItemGroup>
  <!-- Gradual-disclosure output for browsing -->
  <ApiMarkOutput Include="gradual" OutputDir="$(MSBuildProjectDirectory)\api" Format="gradual" />

  <!-- Single-file output for AI context windows -->
  <ApiMarkOutput Include="single" OutputDir="$(MSBuildProjectDirectory)\api-single" Format="single-file" />
</ItemGroup>
```

Give every item its own `OutputDir`: each item deletes the pages it wrote before and does not write again (see
*Stale Pages*), so two items that share a folder would delete each other's pages.

## Default Visibility

For C# projects, `ApiMarkVisibility` defaults to `PublicAndProtected`. Set
`<ApiMarkVisibility>Public</ApiMarkVisibility>` to document public members only. C++ and VHDL
default to `Public`. `ApiMarkEnforceDocs` is independent of this setting.

## External Links

`ApiMarkExternalLinks` is a semicolon-separated list of `Assembly=path` pairs (path is a relative path or an
`http(s)` URL to that assembly's separately generated ApiMark documentation); it applies to C# projects. As
`;` is the list separator, a path or URL containing `;` cannot be expressed.

A path that contains the library's version, such as a URL under a versioned documentation site, should use
the `{version}` token. The task replaces it with the first non-empty of
`ApiMarkLinkVersion`, `PackageVersion`, and `Version`:

```xml
<PropertyGroup>
  <ApiMarkExternalLinks>Other.Lib=https://docs.example.com/other-lib/{version}/api</ApiMarkExternalLinks>
</PropertyGroup>
```

NuGet packs with `PackageVersion` when it is set and falls back to `Version`, so this order matches the
version the package gets. Use `$(PackageVersion)` or `$(Version)` directly in the mapping only when you want
that specific property: `dotnet pack -p:PackageVersion=1.2.3` sets `PackageVersion` but not `Version`, so a
mapping that uses `$(Version)` evaluates to the project's default (`1.0.0`) and the links are dead. To force
a different value, set `ApiMarkLinkVersion` in your project. If neither `ApiMarkLinkVersion`,
`PackageVersion`, nor `Version` is set, the `{version}` token is left unchanged.

When `PackageVersion` and `Version` are both set, differ, and `ApiMarkExternalLinks` is configured, the task
logs a warning naming both values and the one that `{version}` uses, because the two normally agree.

## Stale Pages

Every build rewrites all pages, so a page for a type or member that was removed or renamed would otherwise stay in
`ApiMarkOutputDir` and be packed with `ApiMarkPackDocs`. ApiMark therefore keeps a list of the files it wrote in
`.apimark-manifest` in the output folder. On the next build it deletes the listed pages that it does not write again,
and the folders this leaves empty. Files that ApiMark did not write, such as your own notes, are never deleted, even
when they are Markdown files. Besides the listed pages, ApiMark only removes old temporary copies of its list
(`.apimark-manifest.<32 hex digits>.tmp`) that an interrupted build left in the root of the folder.

- **First build after an upgrade**: there is no list yet, so no page is deleted. When the folder holds Markdown files
  that the build did not write, the build log shows one `Warning:` line (a normal message, so `TreatWarningsAsErrors`
  is not affected). Delete stale pages by hand once, or empty the folder and build again.
- **Multi-targeted projects**: the pages are generated, and stale pages removed, once per build, in the inner build of
  the first target framework. The other target frameworks do not run ApiMark, so none of them can delete pages
  another wrote.
- **One folder per project and output item**: do not point several projects or `ApiMarkOutput` items at the same
  folder, because each would delete the pages of the others. To share a folder on purpose, set
  `ApiMarkKeepStalePages` to `true`; then no page is deleted, but every page is still listed so a later build without
  the property removes the stale ones.
- **Linked folders and locked files**: pages behind a symbolic link or junction inside the output folder, and pages
  that cannot be deleted (for example read-only files on Windows), are kept with a `Warning:` line and retried on the
  next build. When the page list itself cannot be read, no page is deleted and the list is left unchanged, with a
  `Warning:` line, so a later build still removes the stale pages. The pages written by that build are not added to
  the list either: if a later build no longer writes one of them, delete it by hand.

## Including Docs in the NuGet Package

When `ApiMarkPackDocs` is set to `true`, the generated `api/` folder is included in the
NuGet package at `api/`. This allows consumers to access the documentation directly from
the `.nupkg`.

The feature works with both `dotnet pack` and `dotnet pack --no-build` — the docs are
included if they already exist on disk at pack time.

The page list `.apimark-manifest` is not packed. Because each build deletes the pages of removed or renamed items
(see *Stale Pages*), the package holds only the current pages and any files you placed in the folder yourself.

## See Also

See the *.NET Documentation* section for C#-specific MSBuild properties such as
`ApiMarkAssemblyPath`, `ApiMarkXmlDocPath`, `ApiMarkVisibility`,
`ApiMarkIncludeObsolete`, `ApiMarkExternalLinks`, and the opt-in `ApiMarkEnforceDocs`/
`ApiMarkEnforceDocsSeverity` documentation-coverage enforcement properties.

See the *C++ Documentation* section for C++-specific MSBuild properties such as
`ApiMarkIncludePaths`, `ApiMarkApiHeaders`, `ApiMarkDefines`, `ApiMarkCppStandard`,
`ApiMarkClangPath`, `ApiMarkClangArgs`, and the opt-in `ApiMarkEnforceDocs`/`ApiMarkEnforceDocsSeverity`
documentation-coverage enforcement properties (supported for `cpp` alongside
`dotnet` — VHDL documentation-coverage enforcement is CLI-only today, since
VHDL has no MSBuild task support at all).
