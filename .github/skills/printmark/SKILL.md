---
name: printmark
description: Write, restyle, and fix PDF documents built with PrintMark (the printmark tool) - make a PDF, Markdown to PDF, printmark.yaml and Pandoc definition.yaml projects, adding a file or part to a document, PrintMark themes and styles, page templates, header/footer, cover pages, table of contents, signature page (signatories), revision history, attachments, PDF/A, and PM diagnostics. Use this when asked to produce or change a PDF with PrintMark, or when a project file, theme, or PM warning needs fixing, in any repository that uses PrintMark.
---

# PrintMark Skill

PrintMark compiles Markdown files into a print-ready, tagged PDF. A document is either plain
Markdown files, a native project (`printmark.yaml`, key `printmark: 1`) that lists the metadata,
themes, and parts of the document, or a Pandoc defaults file (`definition.yaml`) that PrintMark
reads as a project. A YAML theme styles the pages: page templates, headers and footers, layers,
and the styles of text, tables, headings, and the table of contents.

This skill covers how to find and run the tool and how to work on a document. It does not repeat
the format reference: the tool's own help is the reference, always matches the installed version,
and lists every key with a working example (most compile; the others are checked by binding). Look the details up
there instead of relying on
memory or on this skill.

## Prerequisites

The tool is the NuGet package `DemaConsulting.PrintMark.Tool` and its command is `printmark`. It
needs the .NET 10 SDK or later. It is either a local tool (run as `dotnet printmark`) or a global
tool (run as `printmark`). Detect which one is available before running anything:

1. **Local tool.** The tool manifest `.config/dotnet-tools.json` lists
   `demaconsulting.printmark.tool`. Restore it, then check it:

   ```pwsh
   dotnet tool restore
   dotnet printmark --version
   ```

2. **Global tool.** There is no local entry, but `printmark --version` works. Use `printmark`
   wherever this skill shows `dotnet printmark`.
3. **Neither.** Add it as a local tool, so that the repository records the version (omit the
   first command when `.config/dotnet-tools.json` already exists), and commit the manifest:

   ```pwsh
   dotnet new tool-manifest
   dotnet tool install --local DemaConsulting.PrintMark.Tool
   ```

   A global install (`dotnet tool install -g DemaConsulting.PrintMark.Tool`) is only for one
   machine. If `dotnet printmark` is not recognized after a restore, `dotnet tool run printmark`
   is the same command spelled differently.

The examples below use `dotnet printmark`.

## Learn the tool from its own help

The help is a tree of short cards. Each card ends with *See also* links to the next cards worth
reading. There is no `help topics` command; use these instead:

```pwsh
dotnet printmark help                            # the root cards, one line each
dotnet printmark help --all                      # every card, children included
dotnet printmark help --tag theme                # the cards with a tag (authoring, design, diagnostics, ...)
dotnet printmark help --search "page template"   # find a card by words
dotnet printmark help <card>                     # for example: help theme/header-footer
dotnet printmark help <card> --examples          # every example of a card, with its file name
dotnet printmark help <card> --example <name>    # one example alone
```

A card id may be written with a slash or with a space (`theme/tables` or `theme tables`). Add
`--json` for machine-readable output. The cards describe the installed version, so a card named
in this skill may not exist in an older or newer tool: when a card is unknown, run
`help --all` or `help --search` and use what the tool lists.

## Where to look

Start with `help getting-started`, then pick the card for the task. Read the card and its
examples before writing a key.

| Task | Card |
| --- | --- |
| Project file, its keys, and the kinds of parts | `project`, `project/schema`, `project/parts` |
| A `definition.yaml` (Pandoc defaults) project | `project/pandoc` |
| Add a document, section, or other part to a project | `project/parts` |
| Title, author, date, and fields such as `{title}` | `metadata`, `metadata/fields` |
| What Markdown renders (tables, code, figures, links) | `markdown` and its child cards |
| Definition lists, task lists, superscript and subscript | `markdown/lists` |
| Footnotes and inline notes | `markdown/footnotes` |
| Numbered references such as "Figure 3" (`@fig:id`) | `markdown/references`, `theme/references` |
| TeX math (`$x^2$`, `$$...$$ {#eq:id}`, `@eq:id`, `canvasnet-math`) | `markdown/math` |
| Long names, IDs like SYS_REQ-001 (`break-tokens`, PM0027) | `markdown/tables`, `theme/tables`, `theme/inline` |
| Breaking long words (`<wbr>`, `&shy;`, the 5-rung ladder) | `markdown/spans`, `markdown/tables`, `theme/inline` |
| Images, diagrams, PDF pages, slides, and models as figures | `markdown/figures` and its child cards |
| Pandoc Markdown (`(a)` lists, `{-}` headings, `\newpage`, line blocks) | `markdown/pandoc` |
| Theme: look of the pages | `theme` and its child cards |
| Header and footer | `theme/header-footer` |
| Page size, margins, cover and other page templates | `theme/page-templates`, `theme/layers` |
| Layer box limits and layers placed against layers | `theme/layers` |
| Styles of text, headings, and tables | `theme/typography`, `theme/headings`, `theme/tables` |
| Styles of code, figures, quotes, and lists | `theme/code`, `theme/figures`, `theme/blocks`, `theme/inline` |
| Style of footnotes (numbers, notes, rule) | `theme/footnotes` |
| Table of contents, lists, bookmarks, heading numbers, appendices | `navigation`, `theme/toc`, `theme/headings` |
| Signature page and signatories (row fields `{group}`, `{index}`, `{n}`) | `signatures`, `theme/signatories` |
| Revision history (and leaving the part out when it is empty, `show-empty: false`) | `revisions`, `project/parts` |
| Embedded files (sources, data) | `attachments` |
| PDF/A claim | `pdfa` |
| Diagnostics (`PM` codes) and strict mode | `errors`, `errors/codes`, `errors/strict` |
| Hard limits, and file access | `limits`, `files` |
| Every command-line option | `command-line` |

Every key of a theme is documented in the cards under `theme`, each with a working example
(`help <card> --examples`). Most examples compile as they are. A few are snippets that need files that a card cannot
carry (font files, pictures) or that exclude each other (the line connector of the contents page); they are checked
by binding them as a theme and are meant to be adapted, not compiled alone.

## Workflow

1. **Find how the repository builds its PDFs**: a `printmark.yaml`, a Pandoc `definition.yaml`,
   or a build script or CI step that runs `printmark`. Edit that project instead of adding a new
   way to build. Follow the repository's own documentation and writing standards where they
   differ from an example.
2. **Read the card and its examples.** Copy the smallest working example and adapt it, rather
   than writing keys from memory.
3. **Edit** the Markdown, the project, or the theme.
4. **Compile with `--strict` to a scratch PDF**, so that unresolved links, unknown keys, and
   PDF/A findings fail instead of being skipped:

   ```pwsh
   dotnet printmark printmark.yaml -o scratch.pdf --strict
   dotnet printmark definition.yaml -o scratch.pdf --strict
   dotnet printmark chapter1.md chapter2.md -o scratch.pdf --strict
   ```

   A project (native or Pandoc defaults) is the single positional file; otherwise name the
   Markdown files in document order. To try a theme on a project without editing it, add
   `--theme my.theme.yaml`. Other useful options are `--pdfa a3u`, `--meta key=value`, and
   `--log <file>`; `help command-line` lists them all.
5. **Read every diagnostic.** The tool prints `Warning: file:line: PM0028: message` on standard
   error. Look the code up in `help errors/codes`, which gives its severity, what raises it, and
   how to fix it. In strict mode the findings that `help errors/strict` lists become `Error:`,
   the exit code is 1, and no PDF is written. Fix the cause, compile again, and repeat until the
   run is clean. Do not silence a diagnostic by dropping `--strict`.
6. **Look at the result.** PrintMark has no viewer of its own. If the repository offers a way to
   read or render PDF pages (a document-reading skill or tool, or a PDF-to-image step), use it
   to check the layout: clipped or overlapping text, a missing header or footer, wrong page
   breaks, a table that is too wide, a contents page that is empty. A clean compile does not
   prove that the page looks right.
7. **Clean up.** Delete the scratch PDF and logs. Keep generated PDFs out of version control
   unless the repository's convention commits them; follow its `.gitignore` and build scripts.

## Habits

- **Never invent keys.** `PM0013` is an unknown key and `PM0012` a wrong value: check the card.
  A theme key written in the wrong place is reported, not applied.
- **Keep themes small.** Use theme layering (a project may list several themes, a theme may
  `extends` another, and a project's `overrides` apply last) instead of copying a whole theme.
  Define repeated text once as a theme constant and read it as `{theme.name}`.
- **Free-form keys.** Keys that start with `x-` are never reported; use them for your own notes.
- **Pandoc projects.** Keys of a `definition.yaml` that PrintMark cannot use are reported
  (`PM0014`, `PM0017`), never silently dropped. The keys that only steer Pandoc or its templates
  (`template`, `filters`, `css`, `pdf-engine`, ...) are notes and never fail `--strict`; an unknown key
  is a warning, an error in strict mode (`help project/pandoc`). Pandoc diagram fences in the brace form
  (`{.mermaid caption="..."}`) are drawn like the plain form, and `[x](#id)` may name a heading of another input file
  (`document-wide-links: false` turns that off; `PM0043` means that several files have the anchor). The relative paths
  of an imported definition start at the working
  folder; a definition with bare names beside itself needs `--pandoc-base defaults-file` or
  `x-printmark: {base: defaults-file}` (the missing-file error says so), and `x-printmark` can carry a theme, a cover,
  signatories, and revisions, with `${input-files}` marking where the input goes.
- **Do not edit generated PDFs.** Change the source, the project, or the theme, and compile again.
- **Reproducible output.** Set `SOURCE_DATE_EPOCH` (whole seconds since 1970-01-01 UTC) when the
  same input must give the same bytes (`help command-line --example reproducible`).
- **Keep `--strict` on in CI**, so that a broken link or an ignored key fails the build. It also fails on a picture
  option that does nothing (`PM0044`: `{theme=dark}` on a PDF page, `{foo=1}`), so a picture never differs silently from
  what was asked for. A TeX equation that cannot be drawn is shown as its source and fails it too (`PM0045`); write a
  literal dollar amount as `\$5`, or set `canvasnet-math: false` in the metadata of a document that is full of them.
- **Files stay together.** Keep themes, images, and attachments next to the project or below it,
  so that the document moves with its folder and still builds when file access is restricted
  (`help files`).

## Troubleshooting

- *`dotnet printmark` is not recognized*: run `dotnet tool restore` from the folder that holds
  `.config/dotnet-tools.json`, or add the tool (see Prerequisites). A global tool is run as
  `printmark`, without `dotnet`.
- *The runtime is too old*: the tool needs the .NET 10 SDK or later; check `dotnet --version`.
- *Unknown help card*: the tool and this skill differ in version. Run `help --all` or
  `help --search "<words>"`.
- *A key is reported as unknown (`PM0013`) or has a wrong value (`PM0012`)*: read the card for
  the section that holds the key; the examples show where it belongs.
- *The build fails only in strict mode*: the finding is a warning without `--strict`. Fix it;
  `help errors/strict` lists what strict mode changes and what it leaves alone.
- *A `?` appears in the PDF*: no bundled font has that character (`PM0035`). Symbols such as check marks, arrows, and
  emoji do render through the font fallback chain, so replace the character (for example a private-use code point),
  give the theme a font that has it (`help theme/typography`), or, for CJK, Hangul, Thai, and the like, add
  `--system-fonts` so that an installed font draws it (`help theme/fonts`; the output then depends on the machine).
- *A path or link is refused*: file access is restricted by `--file-access` or `--allow-root`, also for the data file of
  a chart or a file that an SVG names (`PM0024`, `PM0026`, with the reason); see `help files`. The `--theme`,
  `--project`, `-o`, `--log`, and `--results` files are not confined, but a font or image that a `--theme` file names
  must stay in the folder of that theme file (`PM0018`, `PM0019`).
- *No PDF appears*: an `Error:` line was printed (a PDF is not written when the compile fails),
  or the project sets no `output` and `-o` was not given.
- *The tool seems broken*: `dotnet printmark --validate` runs the built-in self-tests
  (`help self-validation`).
