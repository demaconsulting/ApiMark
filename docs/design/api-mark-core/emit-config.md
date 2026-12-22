## EmitConfig and OutputFormat

![EmitConfig Structure](ApiMarkCoreView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

EmitConfig and OutputFormat together define the shared output-configuration
contract for the second stage of the generation pipeline. OutputFormat is a
simple two-value enum that discriminates between the supported file-layout
strategies; EmitConfig is a read-only value object that carries OutputFormat
the heading settings (depth, title text, whether the title is omitted, and whether members
are written compactly). EmitConfig is constructed by the CLI or
build-tool caller and passed to `IApiEmitter.Emit` so that the output format
and heading depth can be chosen at emit time without coupling them to
language-specific generator options. SingleFilePage, a static helper of this unit, opens
the one page of single-file output for every language the same way, from the same
configuration: the first block, the compact-members wrapper, and the check of the compact
level.

### Data Model

**EmitConfig**: `sealed class` — immutable value object; all properties are
`init`-only.

**EmitConfig.Format**: `OutputFormat` — determines the file-layout strategy for
the emitted Markdown. Default: `OutputFormat.GradualDisclosure`. Values:

- `GradualDisclosure` — one file per concept (library index, namespace pages,
  type pages, member detail pages). This is the multi-file tree format.
- `SingleFile` — all content written into a single `api.md` file using offset
  heading levels.

**EmitConfig.HeadingDepth** defaults to `1` and is validated in the range 1–6 at
init time. Valid range: 1–6. The maximum value allowed by `EmitConfig` itself is 6,
matching the highest valid ATX heading level in Markdown. Callers that use emitters
which nest additional heading levels below the top-level heading are responsible for
further restricting the value before constructing `EmitConfig` (for example,
single-file emitters render member headings at `HeadingDepth + 3`; callers must
restrict the supplied value to 1–3 to keep member headings within H1–H6).
Values outside 1–6 throw `ArgumentOutOfRangeException`. Ignored by `GradualDisclosure`
emitters. The value is the level of the first heading; every other heading moves with it,
so it is not a limit on how deep the output goes.

**EmitConfig.Title**: `string?` — the text of the top heading, replacing the default
`{library name} API Reference` text in both formats (the top heading of single-file output
and the heading of the gradual-disclosure index page). Default: `null`, which keeps the
default text. Invariant: never empty or white space; the `init` accessor throws
`ArgumentException` for such text, because a heading needs visible text and leaving the
heading out is the separate `OmitTitle` choice.

**EmitConfig.OmitTitle**: `bool` — when `true`, single-file emitters leave out the top
heading and promote every heading below it by one level, so the first heading they write
is at `HeadingDepth`. Default: `false`. Ignored by `GradualDisclosure` emitters, whose
index page always keeps its heading. `Title` and `OmitTitle` may both be set on the object;
the rule that the two options cannot be combined belongs to the caller (Program), which
knows how the user supplied them.

**EmitConfig.CompactMembers**: `bool` — when `true`, single-file emitters wrap their writer
in `CompactHeadingMarkdownWriter` so namespaces and types stay headings and every heading
below the type level is written as an anchored bold entry whose id is unique among every
heading and anchor id of the page. Default: `false`, which writes no wrapper and leaves the output unchanged. Ignored
by `GradualDisclosure` emitters, whose pages list members in tables rather than headings.

**OutputFormat**: `enum` — discriminates between the two supported output
strategies.

- `GradualDisclosure` (value 0) — multi-file tree format.
- `SingleFile` (value 1) — single-file format.

**SingleFilePage**: `public static class` without state, with two constants:

- `PageName` (`"api"`) — the file name, without extension, of the single page.
- `DuplicateHeadingsDirective` (`<!-- markdownlint-disable MD024 -->`) — the first block of
  every single-file page. **Design decision**: a single page that holds a whole API repeats
  heading texts by design (the Parameters, Ports, or Generics section of every item, and
  members of the same name in different types), which markdownlint (MD024) and LintMark
  (`heading-duplicate`, which honors the markdownlint directive) report as duplicate headings.
  The directive is an HTML comment, so it does not render; it is written once, here, for all
  three languages, so single-file output follows one rule. Gradual-disclosure pages hold one item
  each and do not get it.

### Key Methods

`EmitConfig` is a data object; it has no significant methods. `EmitConfig`
uses reference equality (standard `sealed class` behavior); `init` properties
do not affect equality semantics.

**SingleFilePage.Open(IMarkdownWriterFactory factory, EmitConfig config, int maxHeadingLevel)**:
Opens the single page and returns its writer.

- *Parameters*: `factory` — creates the page; `config` — only `CompactMembers` is read;
  `maxHeadingLevel` — the deepest level kept as a heading with compact members (the type,
  entity, or package level, `depth + 2` in every single-file emitter).
- *Algorithm*: rejects a null `factory` or `config`; when `CompactMembers` is set, checks
  `maxHeadingLevel` with `CompactHeadingMarkdownWriter.ValidateMaxHeadingLevel` before
  anything is created; creates `api.md` at the output root with
  `factory.CreateMarkdown("", PageName)`; wraps it in
  `CompactHeadingMarkdownWriter(writer, maxHeadingLevel)` when `CompactMembers` is set; writes
  `DuplicateHeadingsDirective` with `WriteParagraph`; returns the writer.
- *Postconditions*: the returned writer has the directive as its first block. The caller writes
  the rest of the page, completes it, and disposes it.

### Error Handling

`EmitConfig` enforces the `HeadingDepth` range at init time. Setting `HeadingDepth`
to a value less than 1 throws `ArgumentOutOfRangeException` (via
`ArgumentOutOfRangeException.ThrowIfLessThan`). Setting it greater than 6 throws
`ArgumentOutOfRangeException` (via `ArgumentOutOfRangeException.ThrowIfGreaterThan`).
`Format` accepts any `OutputFormat` enum value and performs no range check.
Setting `Title` to an empty or white-space string throws `ArgumentException`; `null` is
accepted and means the default text. `OmitTitle` and `CompactMembers` accept either value.

`SingleFilePage.Open` throws `ArgumentNullException` for a null `factory` or `config`, and,
with compact members, `ArgumentOutOfRangeException` for a level outside 0–6 before the page is
created, so no writer is opened or left behind. Exceptions of `CreateMarkdown` propagate
unchanged. When writing the directive throws, the writer is disposed (so nothing is published)
and the exception propagates.

### Dependencies

EmitConfig and OutputFormat are self-contained value types; they have no dependencies on
other units, OTS items, or shared packages. SingleFilePage uses:

- **IMarkdownWriterFactory** — creates the page.
- **IMarkdownWriter** — the page writer it returns and writes the directive to.
- **CompactHeadingMarkdownWriter** — wraps the page with compact members and checks the level.

### Callers

- **Program** — constructs an `EmitConfig` from the parsed `Context` (using
  `Context.Format`, `Context.HeadingDepth`, `Context.Title`, `Context.NoTitle`, and
  `Context.CompactMembers`) and passes it to `IApiEmitter.Emit`.
- **ApiMarkTask** — passes `--format`, `--title`, `--no-title`, and `--compact-members`
  CLI arguments to the spawned tool process, which constructs `EmitConfig` inside `Program`.
- **Single-file and gradual-disclosure emitters** (C++, .NET, VHDL) — read `Title` for
  the top or index heading; the single-file emitters also read `HeadingDepth`,
  `OmitTitle`, and `CompactMembers`, and open their page with `SingleFilePage.Open`.
