# MSBuild Integration

<!-- cspell:ignore warnaserror -->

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

`ApiMarkLibraryDescription` and `ApiMarkLibraryDescriptionFile` set the text at the top of `api.md`, and
`ApiMarkNamespaceDocs` items the text of namespace pages (see *Landing and Namespace Text*).

## Landing and Namespace Text

The text at the top of `api.md` can come from a Markdown file instead of a project property, so a package README that
is already packed with `PackageReadmeFile` can also be the landing text of the API reference, with no copy to keep in
step and no XML escaping:

```xml
<PropertyGroup>
  <PackageReadmeFile>README.md</PackageReadmeFile>
  <ApiMarkLibraryDescriptionFile>README.md</ApiMarkLibraryDescriptionFile>
</PropertyGroup>
```

- A relative path is relative to the project folder. The file is read as UTF-8, and its headings move below the page
  title, so a README that starts at `#` can be used as it is (see *Landing Text* in the *Command-Line Interface*
  guide). Use absolute URLs for links and images in the file, because they are written as they are.
- Setting both `ApiMarkLibraryDescription` and `ApiMarkLibraryDescriptionFile` fails the build. An empty
  `ApiMarkLibraryDescription` is not passed, so it never conflicts.
- Every build regenerates the pages, so an edit to only the Markdown file is picked up by the next `dotnet build`. The
  file is also added as an `UpToDateCheckInput` item, so the Visual Studio fast up-to-date check of SDK projects
  (`.csproj`) rebuilds the project when only the file changed. The Visual Studio up-to-date check of C++ projects
  (`.vcxproj`) does not read these items: after editing only the Markdown file there, rebuild the project.

The text of a namespace page can also come from a Markdown file, as an `ApiMarkNamespaceDocs` item whose `Include` is
the file and whose required `Namespace` metadata names the namespace (`MyLib.Io` in .NET, `mylib::io` in C++). This is
one of two equal ways to write a namespace's text, next to a `NamespaceDoc` class in .NET or a doc comment on the
namespace in C++; each namespace uses one of them:

```xml
<ItemGroup>
  <ApiMarkNamespaceDocs Include="docs/ns/MyLib.md" Namespace="MyLib" />
  <ApiMarkNamespaceDocs Include="docs/ns/MyLib.Io.md" Namespace="MyLib.Io" />
</ItemGroup>
```

- A relative `Include` is relative to the project folder; each item is passed to the tool as
  `--namespace-doc <Namespace>=<full path>` (see *Namespace Text* in the *Command-Line Interface* guide).
- An item without `Namespace` metadata fails the build, naming the item. A namespace that is also documented by a
  `NamespaceDoc` class or a doc comment fails the build, naming the namespace. A file for a namespace that has no page
  gives warning `APIMARK002`.
- The files are `UpToDateCheckInput` items too, with the same Visual Studio C++ limitation as above.

## Warnings

ApiMark reports advice as MSBuild warnings with an `APIMARK` code:

| Code | Meaning |
| --- | --- |
| `APIMARK001` | `ApiMarkLibraryDescription` is over 20 lines or 2,000 characters |
| `APIMARK002` | An `ApiMarkNamespaceDocs` item names a namespace that has no page; the file is ignored |

An `APIMARK` warning does not fail the build unless you promote it to an error, as you can any MSBuild warning, for
example by listing its code in `WarningsAsErrors` or by building with `-warnaserror`. The standard `NoWarn` property
silences it:

```xml
<PropertyGroup>
  <NoWarn>$(NoWarn);APIMARK001</NoWarn>
</PropertyGroup>
```

A warning is reported once per build, even when several `ApiMarkOutput` items run the tool. `NoWarn` works through
`MSBuildWarningsAsMessages`, which the common MSBuild targets fill from it; a project without the common targets can
set `MSBuildWarningsAsMessages` directly.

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

Items may share one `OutputDir`. Each item keeps its own page list in the folder, named after the item's `Include`:
`.apimark-manifest-<name>`, in lower case, with every character other than an ASCII letter, digit, `-` or `_` turned
into `-` (so `Include="Single File"` gives `.apimark-manifest-single-file`). An item deletes only the stale pages of
its own list and never a page that another item's list names, so items in one folder keep each other's pages across
rebuilds (see *Stale Pages*). Because the list follows the name only, changing an item's `Format`, `Visibility`, or
`OutputDir` keeps its list.

- Two items whose names give the same list in the same folder, such as `Docs` and `docs`, fail the build with an
  error, because they would delete each other's pages: each of the two items' runs reports the conflict before it
  writes a page, while the other items still run. A relative `OutputDir` is relative to the project folder, so `api`
  and `$(MSBuildProjectDirectory)\api` are the same folder. Folders are compared after following symbolic links and
  junctions and expanding short 8.3 names such as `RUNNER~1`, with every MSBuild, the `MSBuild.exe` of Visual Studio
  included, ignoring case on Windows and macOS: two paths that a link or other alias makes one folder fail, also when
  the folder does not exist yet, while two different folders reached through one link (for example below `/var`,
  which is a link to `/private/var` on macOS) both run. Rename one item so the list names differ, or give the items
  different `OutputDir` values.
- A page that several items write holds the version of the item that ran last (items run in the order they are
  listed). Every item writes `api.md`, so in a shared folder `api.md` is the index of the last item. Use separate
  folders when each tree must be complete, as in the example above.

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
`ApiMarkOutputDir` and be packed with `ApiMarkPackDocs`. ApiMark therefore keeps a list of the files it wrote, its
page list, in the output folder: `.apimark-manifest` for a project without `ApiMarkOutput` items, and
`.apimark-manifest-<name>` for each `ApiMarkOutput` item. On the next build it deletes the pages that list names but
it does not write again, but never a page that another page list in the folder names, and then the folders this leaves
empty (never the output folder itself, and never a folder that still holds a file). Files that ApiMark did not write,
such as your own notes, are never deleted, even when they are Markdown files.
The list records the content ApiMark wrote to each page, and a page is deleted only while its content is still what
ApiMark wrote: a page you edited, or a file you created at a listed path, is kept with a `Warning:` line and no longer
listed; so is a listed page that you replaced by a symbolic link or junction. Every page and page list is replaced in
one step, so a reader never sees a half-written file. A build killed in the middle of a write can leave a temporary
`.fs-<12 hex>.tmp` file next to the file it was writing; it is never packed, a later build that deletes stale pages
removes it once it is 10 minutes old (in the output folder and the folders of the pages it writes or deletes), and you
may delete it.

- **First build after an upgrade**: there is no list yet, so no page is deleted. When the folder holds Markdown files
  that the build did not write, the build log shows one `Warning:` line (a normal message, so `TreatWarningsAsErrors`
  is not affected). Delete stale pages by hand once, or empty the folder and build again.
- **Multi-targeted projects**: the pages are generated, and stale pages removed, once per build, in the inner build of
  the first target framework. The other target frameworks do not run ApiMark, so none of them can delete pages
  another wrote.
- **Output items may share a folder; projects may not**: the `ApiMarkOutput` items of a project each keep their own
  page list (see *Multiple Output Trees*). A stale page that another item's list also names is kept, with one `Note:`
  line that names that list; the other item deletes it once it stops writing it. Several projects without
  `ApiMarkOutput` items all use the plain `.apimark-manifest`, so give each project its own folder. To share a folder
  between projects on purpose, set `ApiMarkKeepStalePages` to `true`; then no page is deleted, but every page is still
  listed so a later build without the property removes the stale ones.
- **Renamed or removed output items**: the page list of the old name stays in the folder and keeps the pages it names,
  so they are never deleted by the other items. When you rename or remove an `ApiMarkOutput` item that shares a
  folder, or switch between `ApiMarkOutputDir` alone and `ApiMarkOutput` items, delete its old page list
  (`.apimark-manifest-<old name>` or `.apimark-manifest`) once. Pages that the old list kept after it was left behind
  must then be deleted by hand, or empty the folder and build again.
- **Other page lists that cannot be read**: when another page list in the folder cannot be read, the build deletes no
  page, with a `Warning:` line, and a later build removes the stale pages.
- **Linked folders and locked files**: pages behind a symbolic link or junction inside the output folder, and pages
  that cannot be checked or deleted (for example read-only files on Windows, or files in a folder the build may not
  access), are kept with a `Warning:` line and retried on the next build. When the page list itself cannot be read or
  accessed, no page is deleted and the list is left unchanged, with a
  `Warning:` line, so a later build still removes the stale pages. The pages written by that build are not added to
  the list either: if a later build no longer writes one of them, delete it by hand. The new page list is written
  before any page is deleted; when it cannot be written, nothing is deleted, with a `Warning:` line: the list on disk
  is either the earlier one or the new one, and both still name the stale pages for a later build.

## Including Docs in the NuGet Package

When `ApiMarkPackDocs` is set to `true`, the generated `api/` folder is included in the
NuGet package at `api/`. This allows consumers to access the documentation directly from
the `.nupkg`.

The feature works with both `dotnet pack` and `dotnet pack --no-build` — the docs are
included if they already exist on disk at pack time.

The page lists (`.apimark-manifest`, `.apimark-manifest-<name>`) in the root of the folder, and the temporary
`.fs-<12 hex>.tmp` files that a killed build can leave in any folder, are not packed; any other
file is, under its own name, whatever characters it holds, even one whose name starts with `.apimark-manifest`. Because
each build deletes the pages of removed or renamed items (see *Stale Pages*), the package holds only the current pages
and any files you placed in the folder yourself.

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
