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
language-specific generator options.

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

### Key Methods

N/A - EmitConfig is a data object; it has no significant methods. `EmitConfig`
uses reference equality (standard `sealed class` behavior); `init` properties
do not affect equality semantics.

### Error Handling

`EmitConfig` enforces the `HeadingDepth` range at init time. Setting `HeadingDepth`
to a value less than 1 throws `ArgumentOutOfRangeException` (via
`ArgumentOutOfRangeException.ThrowIfLessThan`). Setting it greater than 6 throws
`ArgumentOutOfRangeException` (via `ArgumentOutOfRangeException.ThrowIfGreaterThan`).
`Format` accepts any `OutputFormat` enum value and performs no range check.
Setting `Title` to an empty or white-space string throws `ArgumentException`; `null` is
accepted and means the default text. `OmitTitle` and `CompactMembers` accept either value.

### Dependencies

N/A - EmitConfig and OutputFormat are self-contained value types defined in
ApiMarkCore; they have no dependencies on other units, OTS items, or shared
packages.

### Callers

- **Program** — constructs an `EmitConfig` from the parsed `Context` (using
  `Context.Format`, `Context.HeadingDepth`, `Context.Title`, `Context.NoTitle`, and
  `Context.CompactMembers`) and passes it to `IApiEmitter.Emit`.
- **ApiMarkTask** — passes `--format`, `--title`, `--no-title`, and `--compact-members`
  CLI arguments to the spawned tool process, which constructs `EmitConfig` inside `Program`.
- **Single-file and gradual-disclosure emitters** (C++, .NET, VHDL) — read `Title` for
  the top or index heading; the single-file emitters also read `HeadingDepth`,
  `OmitTitle`, and `CompactMembers`.
