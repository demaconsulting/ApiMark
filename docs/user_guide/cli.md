# CLI Reference

<!-- cspell:ignore settargetdouble -->

## Synopsis

```text
Usage: apimark [OPTIONS] [LANGUAGE [LANGUAGE-OPTIONS]]
       apimark help [topic]
```

## Global Options

| Option | Description |
| --- | --- |
| `-v`, `--version` | Display version information |
| `-?`, `-h`, `--help` | Display the help message |
| `--silent` | Suppress console output |
| `--validate` | Run self-validation tests |
| `--results <file>` | Write validation results to file (`.trx` or `.xml`); a missing folder is created |
| `--depth <#>` | Level of the first heading, `1`–`6` (default: `1`); all other headings move with it (see below) |
| `--title <text>` | Text of the top heading in both formats (default: `<library-name> API Reference`); not empty |
| `--no-title` | Leave out the top heading of single-file output and move the other headings up one level |
| `--compact-members` | Write the members of single-file output as anchored bold entries instead of headings |
| `--keep-stale-pages` | Keep the pages an earlier run wrote that this run does not write (default: delete them) |
| `--manifest-key <key>` | Key of this run's page list, so runs sharing an `--output` folder keep each other's pages |
| `--page-list-peer <dir>` | Output folder of another run with the same page list; the run fails if it is `--output` |
| `--log <file>` | Write all output to log file; a missing folder is created |

The `--depth` value sets the level of the **first** heading of single-file output and of the self-validation
report, and every other heading moves with it: `--depth 3` turns the top heading into `###`, the headings below it
into `####`, and so on. It is not a limit on how deep the output goes, and no content is left out. Gradual-disclosure
pages always start at level 1. The value may be `1` to `6`, except that it is restricted to `1`–`3` when
`--format single-file` is used (single-file output nests three more heading levels below the first, and Markdown has
no heading deeper than level 6). A larger value with `single-file` exits with code `1` and the message
`--depth must be 1-3 for single-file output`. `--no-title` and `--compact-members` each allow one more level (`1`–`4`
with one of them, `1`–`5` with both), because each removes one heading level; see *Single-File Headings* below.

An option that takes a value never takes another option of the tool as its value:
`--log --silent` is an error, not a log file named `--silent`. Any other value, even one
that starts with `-`, is taken as given.

Argument errors (an unknown option, a missing option value, or another option given in
place of a value) and a log file that cannot be opened are found before `--silent` and
`--log` take effect, so they are always printed and never logged. Every error found later,
such as a missing required option, a generation failure, or a results file that cannot be
written, follows `--silent` and `--log`: `--silent` hides it from the console, `--log`
writes it to the log file, and the exit code is still `1`.

### Stale Pages

Each run writes a list of the files it wrote, its page list, in the root of the `--output` folder: `.apimark-manifest`,
or `.apimark-manifest-<key>` with `--manifest-key <key>`. The next run with the same list deletes the pages that list
names but this run does not write again, and then the folders that this leaves empty (never the output folder itself,
and never a folder that still holds a file or is a symbolic link or junction). So the pages of removed or renamed items
disappear, and switching between `--format gradual` and `--format single-file` removes the pages of the other format.
The list records the content ApiMark wrote to each page (the start of its SHA-256), and a page is deleted only while its
content is still what ApiMark wrote: a page you edited, or a file you created at a listed path, is kept with a
`Warning:` line and no longer listed; so is a listed page that you replaced by a symbolic link or junction. The content
check and the deletion are one step on the same file, so a file put at the page's name while ApiMark checks it is never
deleted unchecked. Files that ApiMark did not write are never deleted. Every page and page list is replaced in one step,
so a reader never sees a half-written file, a page whose generation fails partway keeps its earlier content, and a link
at a page path is replaced, never written through; a page behind a symbolic link or junction inside the output folder is
not written and the run fails with an error; a symbolic link or junction at a page list path is left in place and never
read or written through, and the run deletes no pages, with a `Warning:` line; a run killed in the middle of a write can
leave a temporary `.fs-<12 hex>.tmp` file next to the file it was writing, which a later run that deletes stale pages
removes once it is 10 minutes old (only in the output folder and the folders of the pages it writes or deletes), and
which you may delete. The first run of a list in a folder deletes no pages and prints one `Warning:` line when the
folder holds Markdown files that it did not write and that no other page list names; delete stale pages from an earlier
version by hand once. A run that fails while writing pages deletes no pages. Pages behind a symbolic link or junction
inside the output folder (no page list or stale page is read or deleted through such a link, also when it appears during
the run; see [Security](security.md)), pages that cannot be checked or deleted, and all pages when the run's own list
cannot be read or accessed, are kept with a `Warning:` line, so a later run can still remove them. When the own list
cannot be read or accessed, it is left unchanged, so the pages that run writes are not added to it: if a later run no
longer writes one of them, delete it by hand. The new page list is written before any page is deleted; when it cannot be
written, nothing is deleted, with a `Warning:` line, and the exit code does not change: the list on disk is either the
earlier one or the new one, and both still name the stale pages for a later run.

Runs that share one output folder use different `--manifest-key` values, and then never delete each other's pages: a
run deletes only pages of its own earlier list, and never a page that another page list in the folder names. Such a
page is kept, and one `Note:` line names the other list; the page is removed by the run that owns that list once it
stops writing the page. When another page list cannot be read, the run deletes no pages, with a `Warning:` line. The
key is 1 to 64 letters, digits, `-` or `_`, starting with a letter or digit; keys that differ only in case name the
same list (the file name uses lower case). A page that several runs write, such as `api.md`, which every run writes,
holds the version of the run that ran last, so give each run its own folder when each needs a complete index. When
you stop using a key, delete its page list once: until then, the pages it names are kept. To guard runs that must
not share a page list in one folder, give each run the output folders of the others with `--page-list-peer <dir>`
(repeatable): a run whose `--output` folder is one of them, after symbolic links, junctions, short 8.3 names, and case
are resolved, fails with an error before it writes anything, not even its `--log` file; the error is printed to
standard error, also with `--silent`, like every other argument error. The MSBuild package passes it for
`ApiMarkOutput` items
whose names give the same page list. Without `--manifest-key` a
run uses the plain `.apimark-manifest`, so two runs without a key into one folder would still delete each other's
pages.

`--keep-stale-pages` deletes no pages but still lists every page, so a later run without it removes the stale ones.

```bash
# The first run documents the entities alpha and beta; after beta is removed from
# the source, the second run deletes api/beta.md
apimark vhdl --source "src/*.vhd" --output api
apimark vhdl --source "src/*.vhd" --output api
```

```bash
# Two runs share one folder: each keeps its own page list, so neither deletes the
# other's pages, and each still deletes its own stale pages; api.md holds the index
# of the run that ran last
apimark vhdl --source "src/core/*.vhd" --output api --manifest-key core
apimark vhdl --source "src/io/*.vhd" --output api --manifest-key io
```

### Single-File Headings

Single-file output (`--format single-file`) uses these heading levels, where `d` is the `--depth` value:

| Level | Content |
| --- | --- |
| `d` | Top heading: `<library-name> API Reference`, or the `--title` text |
| `d+1` | Namespace (.NET and C++), or the `Entities` / `Packages` group (VHDL) |
| `d+2` | Type, free function, enum, or type alias (.NET and C++), or entity / package (VHDL) |
| `d+3` | Member of a type, or a section or subprogram of an entity or package (VHDL) |

The levels are the same for .NET, C++, and VHDL, and `d+3` is always the deepest heading: a member's signature,
parameters, and return value follow its heading as a code block, a table, and a `**Returns:**` paragraph, not as
further headings. Nested namespaces and nested types do not add levels; a nested type is a peer of its parent type
with a "Nested type of" note.

`--title <text>` replaces the text of the top heading. It applies to both formats: in gradual-disclosure output it
is the heading of the `api.md` index page. An empty or white-space value is an error that points to `--no-title`.

`--no-title` leaves the top heading out of single-file output and moves every other heading up one level, so the
first heading written (a namespace, or the VHDL `Entities` group) is at level `d`. Use it to place the reference under
a chapter heading of your own; the library description paragraph is still written first. Gradual-disclosure output
ignores `--no-title`: its index page always keeps its heading.

`--title` and `--no-title` cannot be used together: the run exits with code `1` and the message
`Error: --title and --no-title cannot be used together.`

```bash
# Embed the reference under an existing "## API" chapter: namespaces become ###
apimark --format single-file --no-title --depth 3 dotnet --assembly MyLib.dll --xml-doc MyLib.xml --output api
```

#### Table of Contents

A table of contents built from every heading lists every member, which for a library with a hundred types is a list
of a hundred or more entries. Keep it to namespaces, types, and free functions with one of these:

- **Limit the depth of the table of contents** (recommended for pandoc): pass `--toc-depth` with the level of the type
  headings, `d+2` (`d+1` with `--no-title`). For the default `--depth 1` that is `pandoc --toc --toc-depth=3 api.md`,
  which is also pandoc's default depth. A deeper `--depth`, or another document around the reference, needs a matching
  value.
- **Leave members out of the headings**: `--compact-members` keeps namespaces and types as headings and writes each
  member (each `d+3` heading) as a bold entry instead, for renderers that build a table of contents from every heading
  and have no depth limit. Each entry starts with an explicit anchor, `<a id="get-1"></a>**get()**`, whose id is the
  slug GitHub (and pandoc with `gfm_auto_identifiers`) would build from the entry text. Every id on the page is unique:
  a renderer numbers only the headings it sees, so an entry whose slug is taken by any heading of the page, earlier or
  later, or by an earlier entry, is numbered past it (`-1`, `-2`). A member `baz()` followed by a type `Baz` gives the
  type heading `baz` and the member entry `baz-1`. A `*` or `_` in a member is escaped (`set(const char \*)`) so the
  entry shows the name as written. It allows one more `--depth` level. Gradual-disclosure output ignores
  `--compact-members`, because its pages already list members in tables.

  The anchors are inline HTML (`<a id>`), so a Markdown linter that checks the generated file with rule MD033 needs to
  allow the `a` element.

```bash
# Short table of contents without a depth limit: members become anchored bold entries
apimark --format single-file --compact-members cpp --includes include/ --output api
```

### Page Format

Every page is written the same way on every operating system and for every language, so output generated on Windows
and on Linux is byte for byte the same and passes Markdown linting:

- UTF-8 without a byte-order mark, and every line ends with LF (`\n`), also where the documentation comments or the
  source files have CRLF line endings.
- One blank line between blocks, and exactly one line ending at the end of the page (no trailing blank line).
- Tables use the compact style (`| text |`); an empty cell, such as an exception without a description, an unnamed
  parameter, or a parameter without a default value, is written as `| |`.
- The single file starts with `<!-- markdownlint-disable MD024 -->`, which turns off the duplicate-heading rule of
  markdownlint (and LintMark) for the page: a whole API on one page repeats headings such as member names of
  overloads or the `Generics` and `Ports` sections of every entity. The comment does not render. Gradual-disclosure
  pages do not have it.

If git converts line endings in a repository that commits the output (`core.autocrlf`), mark the output folder with
`eol=lf` in `.gitattributes`: a page whose bytes changed since ApiMark wrote it is not deleted as a stale page.

### Landing Text

The text at the top of `api.md`, below its title, comes from `--library-description <text>` or, for longer text,
from a Markdown file with `--library-description-file <path>`, for example the package README. Both options work for
`dotnet`, `cpp`, and `vhdl`; giving both is an error (exit code 1). Without either, .NET uses the assembly's
`AssemblyDescriptionAttribute` and the other languages write no landing text.

- The file is read as UTF-8; a byte-order mark is removed and CRLF line endings become LF. A file that does not exist
  or is not valid UTF-8 stops the run before any page is written. An empty file counts as no landing text. A relative
  path is relative to the current folder (with MSBuild, to the project folder).
- The text is Markdown, from either option. Its headings move below the page title: the shallowest heading becomes
  level 2 on gradual pages, and in single-file output it becomes the namespace level (the level of Entities and
  Packages for VHDL). The other headings keep their distance from it, and none goes deeper than level 6. A README
  that starts at `#` can therefore be used as it is.
- Fenced and indented code blocks and raw HTML blocks are copied unchanged, so a `# comment` in a shell sample stays
  code. Heading syntax inside a block quote or a list item is shown as text.
- Links and images are written as they are and resolve relative to the generated page, so use absolute URLs (for
  example `https://github.com/...`) in a README that is also the landing text.
- When the text has headings, a `## Namespaces` heading is written before the namespace table of gradual `api.md`
  (.NET and C++), so the table is not read as part of the text's last section.

```bash
# Use the package README as the landing text of api.md
apimark dotnet --assembly bin/MyLib.dll --xml-doc bin/MyLib.xml --output api --library-description-file README.md
```

### Namespace Text

For `dotnet` and `cpp`, the text of a namespace page can come from a UTF-8 Markdown file with
`--namespace-doc <namespace>=<path>`, repeated once per namespace. It is one of two equal ways to write a namespace's
text: the other is a `NamespaceDoc` class in .NET or a doc comment on the namespace in C++ (see the *.NET* and *C++*
guides). Each namespace uses one of them.

- `<namespace>` is the language's qualified name (`MyLib.Io` in .NET, `mylib::io` in C++); the value is split at its
  first `=`, so the path may contain `=`. A value without a namespace or a path, or the same namespace twice, is an
  error (exit code 1). The `vhdl` subcommand rejects the option, because VHDL has no namespaces.
- The file is read like the landing-text file: UTF-8, a byte-order mark removed, relative to the current folder (with
  MSBuild, the project folder). A missing or invalid file stops the run before any page is written; an empty file
  counts as no text.
- Its headings move below the page heading in the same way: the shallowest becomes level 2 on the namespace page, and
  the type level in single-file output. On a .NET namespace page with headed text, the child-namespace and type tables
  get `## Namespaces` and `## Types` headings.
- Its first prose paragraph (not a heading, code, table, or HTML) is the namespace's description in the namespace
  tables, as the summary of a `NamespaceDoc` class or a doc comment is.
- A namespace that also has a `NamespaceDoc` class or a doc comment stops the run with an error naming it. A file for a
  namespace that has no page gives warning `APIMARK002` and is ignored.

```bash
# Take the text of the MyLib.Io namespace page from a Markdown file
apimark dotnet --assembly bin/MyLib.dll --xml-doc bin/MyLib.xml --output api --namespace-doc MyLib.Io=docs/ns/MyLib.Io.md
```

### Warnings

Some advice is written as a coded warning line, `Warning APIMARK<number>: <message>`, on standard output. A warning
never changes the exit code. The MSBuild package reports these lines as MSBuild warnings with that code, so `NoWarn`
can silence them (see the *MSBuild* guide).

| Code | Meaning |
| --- | --- |
| `APIMARK001` | The inline `--library-description` is over 20 lines or 2,000 characters |
| `APIMARK002` | A `--namespace-doc` file names a namespace that has no page; the file is ignored |

The lines and characters are counted after CRLF line endings become LF and trailing line endings are removed; exactly
20 lines or 2,000 characters do not warn, and a description file is never counted.

## Built-in Help

The `help` command prints help topics that explain each task with worked examples, for people
and for AI agents that have only the installed tool. The `--help` usage text ends with a
pointer to it. List the topics, then print one with its examples:

```bash
apimark help
apimark help getting-started
```

The topics cover getting started, the command line, each language (`dotnet`, `cpp`, `vhdl`),
the generated output, documentation coverage, response files, the MSBuild package,
self-validation, and troubleshooting. Add `--search <words>` to find a topic,
`--example <name>` to print one example of a topic, and `--json` to get any help answer as
JSON. `help` is a command, not an option or a language: it must be the first argument, and
`--silent`, `--log`, and `@file` response files do not apply to it. An unknown topic or a
wrong help argument prints a hint and exits with code 2 (see *Exit Codes*).

## Languages

| Subcommand | Description |
| --- | --- |
| `dotnet` | Generate API documentation from a .NET assembly |
| `cpp` | Generate API documentation from C++ headers using Clang |
| `vhdl` | Generate API documentation from VHDL source files |

See the *.NET Documentation*, *C++ Documentation*, and *VHDL Documentation* sections for
the full option reference and usage details for each language subcommand.

## Glob Patterns

The C++ options `--includes` and `--api-headers` and the VHDL option `--source` select files
with gitignore-style patterns. The same rules apply to all of them:

- `/` separates folders (`\` also works on Windows). `*` matches any characters within one
  name, `**` as a whole segment matches any number of folders, `?` matches one character, and
  `[abc]`, `[a-z]`, and `[!abc]` match one character of, or not of, a set. Write `[[]` for a
  literal `[`. Braces (`{a,b}`) are literal characters.
- Patterns apply in the order given. A leading `!` excludes. The last pattern that matches a
  file decides, so `"**/*.vhd" "!tb/**" "tb/top_tb.vhd"` keeps `tb/top_tb.vhd`.
- An include pattern whose last segment is `*` or `**` (`src/*`, `include/**`) selects only the
  files of the language: `.h`, `.hpp`, `.hxx`, and `.h++` for C++, `.vhd` and `.vhdl` for VHDL.
  Any other pattern is taken as written. An exclusion removes every file it matches.
- Names from the first wildcard on are matched ignoring case on every operating system, so
  `*.VHD` finds `a.vhd`. The folder part before the first wildcard is a path, and its case
  follows the operating system (exact on Linux).
- `*` and `**` also match names that start with a dot.
- Relative patterns are resolved from the current directory; absolute patterns are searched
  from their own folder.
- A symbolic link or junction to a folder that ApiMark finds while searching is not entered,
  and a `Warning:` line names it. So a link loop cannot hang a run or list a file twice, and a
  link to a folder elsewhere does not add its files. A link that you name yourself (an
  `--includes` folder, or a folder in a pattern before its first wildcard, such as `ip` in
  `ip/**/*.vhd`) is searched.
- A pattern with a wildcard whose folder does not exist selects nothing, without a message, so
  optional folders can stay in a shared configuration. A pattern without wildcards names one
  file: when that file does not exist, or the pattern names a folder (write `rtl/**`, not
  `rtl`, to select the files in a folder), the run stops with an `Error:` that names it, before
  anything is written, and exits with code 1. An exclusion of a missing file or of a folder is
  fine. A pattern that cannot be read (for example `a**.h`, an unclosed `[`, or, on Windows, the
  drive-relative `C:a.h`) stops the run with an `Error:` that names it.
- A file reached in two ways, through a symbolic link or junction and through its own folder,
  or through two hard links, is used once, under the name that comes first in the order below;
  a name that is itself a symbolic link is used only when the file has no other name.
- The selected files are processed in a fixed order: the ordinal order of their paths written
  with `/`, the same on every operating system.

## Self-Validation

The `--validate` flag runs ApiMark's built-in self-validation suite without generating
any API documentation for your project. Use this in CI to verify that the installed tool
is functioning correctly: the results file is evidence that the pinned tool does its job
on that machine, not only that it starts. Each test runs the tool end to end, in-process,
on small sample sources it writes into its own temporary folder (removed afterwards, unless
the environment variable `DEMA_KEEP_TEMP` is set to `1`, which keeps the folders for
inspecting a failed test), and passes only when the exit code, the reported findings, and
the generated Markdown are exactly as expected.

- `ApiMark_VersionDisplay` - `--version` prints exactly the tool version.
- `ApiMark_HelpDisplay` - `--help` prints the usage, the global options, and where to find the help of each
  language.
- `ApiMark_DotNetGeneration` - `dotnet --format single-file` documents a sample assembly's types, members,
  signatures, and descriptions in one `api.md`.
- `ApiMark_GradualDisclosureOutput` - `dotnet` writes the expected index, namespace, type, and member pages, no page
  repeats an anchor id, and every link between them resolves, including heading anchors, which are computed as GitHub
  computes them (a repeated heading slug is numbered, as in `SetTarget.md#settargetdouble-1`).
- `ApiMark_CppGeneration` - `cpp` documents a sample header's struct and field.
- `ApiMark_VhdlGeneration` - `vhdl` documents a sample entity's description, generics, and ports.
- `ApiMark_DotNetEnforceDocs` - `--enforce-docs` reports exactly a missing .NET doc comment and fails the run only
  at `Error` severity.
- `ApiMark_CppEnforceDocs` - `--enforce-docs` reports exactly an undocumented C++ field and fails the run.
- `ApiMark_VhdlEnforceDocs` - `--enforce-docs` reports exactly an undocumented VHDL port and fails the run.

The .NET sample assembly is built in memory by the tool itself, so no SDK or compiler is
needed. The two C++ tests need clang, which is not part of the tool package; they are
automatically skipped (not failed) when no clang installation can be found — install
LLVM clang or set `APIMARK_CLANG_PATH` to include them in validation.

```bash
apimark --validate
```

Combine with `--results` to write a structured results file for CI test reporters:

```bash
apimark --validate --results results/apimark.trx
```

The `--results` option accepts either a `.trx` file path (Visual Studio Test Results
format) or an `.xml` file path (JUnit-compatible XML). The summary output includes
`Total Tests`, `Passed`, `Skipped`, and `Failed` counts. The exit code is non-zero if
any validation test fails; skipped tests (such as the C++ check when clang is
unavailable) never affect the exit code.

## Platform Support

| Platform | `dotnet` | `cpp` | `vhdl` |
| --- | --- | --- | --- |
| Windows x64 | ✅ | ✅ | ✅ |
| Linux x64 | ✅ | ✅ | ✅ |
| macOS | ✅ | ✅ | ✅ |

## Exit Codes

| Code | Meaning |
| --- | --- |
| `0` | Success |
| `1` | Error |
| `2` | The `help` command was given an unknown topic or a wrong help argument |

Exit code `0` includes `--version`, `--help`, the `help` command, and a passing `--validate`
run. Exit code `1` covers argument errors, a missing required option, a generation error, a
failed self-validation test, and undocumented items found with `--enforce-docs-severity Error`.
Exit code `2` comes only from the `help` command.
