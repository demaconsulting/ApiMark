## CompactHeadingMarkdownWriter

![CompactHeadingMarkdownWriter Structure](ApiMarkCoreView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

CompactHeadingMarkdownWriter is an `IMarkdownWriter` decorator that keeps headings up to a
maximum level and writes every deeper heading as a compact entry: a paragraph of the form
`<a id="{id}"></a>**{text}**`. The single-file emitters wrap their writer in it when
`EmitConfig.CompactMembers` is set, with the maximum at the type level, so a table of
contents built from the headings lists namespaces and types only, while the members remain
in the document and stay addressable by link. Every heading id and every anchor id of the page
is unique.

A decorator was chosen over a flag inside each emitter because the three emitters already
express their structure through `WriteHeading` calls at computed levels. Rewriting deep
headings in one place keeps the emitters unchanged, applies the same rendering and id rules
to C++, .NET, and VHDL, and leaves the default output byte-identical, since no decorator is
created when the option is off.

### Data Model

**CompactHeadingMarkdownWriter** (public sealed class):

- `MaxHeadingLevelLimit`: `public const int` = 6 — the largest maximum heading level accepted,
  because Markdown has heading levels 1 to 6.
- `_inner`: `IMarkdownWriter` — the wrapped writer; every call ends up there. Owned: it is
  completed and disposed with the decorator.
- `_maxHeadingLevel`: `int` (0–`MaxHeadingLevelLimit`) — the deepest level still written as a
  heading. 0 compacts every heading.
- `_anchors`: `PageAnchorAllocator` — the page's id table. Every passed-through heading is
  added when it is written; every entry anchor is allocated when the page is completed.
  Invariant: every heading id a renderer assigns and every anchor id written is unique on the
  page (see *PageAnchorAllocator Design*).
- `_pending`: `List<Action>` — the held page: one write to `_inner` per call, in page order,
  replayed at `Complete`. The page is held in memory until then; this is a design property of
  compact output, whose page strings the emitters have already built.
- `_closed`: `bool` — set when `Complete` starts (whether or not it succeeds) and by `Dispose`;
  every later write and `Complete` throws `ObjectDisposedException`.
- `_innerReleased`: `bool` — set when `_inner` has been completed or disposed, so `Dispose`
  disposes it at most once.

### Key Methods

**CompactHeadingMarkdownWriter(inner, maxHeadingLevel)** (public constructor): validates
and stores the arguments; the level is checked with `ValidateMaxHeadingLevel`.

- *Preconditions*: `inner` is not null; `maxHeadingLevel` is 0–`MaxHeadingLevelLimit`.

**ValidateMaxHeadingLevel(maxHeadingLevel)** (public static): throws
`ArgumentOutOfRangeException` when `maxHeadingLevel` is below 0 or above
`MaxHeadingLevelLimit`. It is the single definition of the accepted range: the constructor
calls it, and the single-file emitters call it before `factory.CreateMarkdown("", "api")`, so
an invalid level throws before the `api.md` writer exists and no open writer is left
undisposed (the decorator could not take ownership of a writer it failed to wrap). Pure and
thread-safe.

**WriteHeading(level, text)** (public): records a heading or holds a compact entry.

- *Parameters*: `int level` (at least 1; a compacted level may exceed 6 because it is never
  written as a heading), `string text` (not null or empty).
- *Algorithm*:
  1. Validate the arguments as every `IMarkdownWriter` does, because compacted levels never
     reach the inner writer.
  2. When `level <= _maxHeadingLevel`, add the text with `_anchors.AddHeading` (its id is the
     one the renderer gives it, in page order) and hold the call to
     `_inner.WriteHeading(level, text)`.
  3. Otherwise strip the leading and trailing spaces and tabs with
     `PageAnchorAllocator.TrimHeadingContent`, as a renderer strips them from heading content and
     because `**` next to a space does not open or close bold text; hold nothing when no text
     remains, because `****` alone would be a thematic break. Hold the entry; its id is decided
     at `Complete`.

**WriteSignature, WriteParagraph, WriteTable, WriteCodeBlock, WriteLink** (public): check that
the decorator is open and that no argument is null, then hold the call. `WriteTable` copies the
header array, enumerates the rows, and copies each row array at once, so a lazy sequence is read
while its source is as the caller left it and a later change to the arrays does not reach the
page. The other argument checks of `_inner` (empty headers, row lengths, empty link text) surface
at `Complete`.

**Complete** (public):

1. Check that the decorator is open, then close it, so no write or completion is accepted
   afterwards whether or not completion succeeds.
2. Replay the held calls in page order. Each entry allocates its id with
   `_anchors.AddAnchor(text)` as it is reached — after every heading of the page has been added —
   escapes the text with `EscapeEmphasisDelimiters`, and writes
   `<a id="{id}"></a>**{escaped text}**` with `_inner.WriteParagraph`, or `**{escaped text}**`
   when the id is empty.
3. Complete `_inner`, which publishes the page, and mark it released.

- *Postconditions*: each entry's id is the GitHub slug of its text, numbered `-1`, `-2`, and so on
  past every heading id of the page (including headings written after the entry) and every earlier
  entry id. A member `baz()` followed later by a type `Baz` gives the type heading `baz` and the
  entry `baz-1`. The entry text renders literally: `set(const char *)` is written as
  `**set(const char \*)**`, not as broken emphasis.

**Dispose** (public): closes the decorator, discards the held page, and disposes `_inner` unless it
was already completed or disposed; later calls do nothing. Without an earlier successful
`Complete`, the inner writer publishes nothing.

**EscapeEmphasisDelimiters(text)** (internal static): backslash-escapes every `*` and `_`
that is not already escaped, because inside `**` delimiters they would end or nest the
emphasis (a heading has no delimiters, so the same text renders literally there). It walks the
text once: a backslash and the character after it are copied unchanged, so text the emitters
already escaped (`Get\<T\>`, `\*`) is not escaped twice; a trailing lone backslash is doubled
so it cannot escape the closing delimiter. The escapes do not change the id, because the slug of
escaped text equals the slug of the text it renders.
It is deliberately not `MarkdownEscaper.Escape` or `EscapeCompact`: they escape raw text once,
while this one works on heading text that is already Markdown and adds only the escapes the bold
delimiters need.

**WriteEntry(content)** (private): the replayed form of a held entry; see step 2 of `Complete`.

### Error Handling

- The constructor throws `ArgumentNullException` for a null `inner` and
  `ArgumentOutOfRangeException` for a `maxHeadingLevel` outside 0–`MaxHeadingLevelLimit`;
  `ValidateMaxHeadingLevel` throws the same `ArgumentOutOfRangeException`.
- `WriteHeading` throws `ArgumentOutOfRangeException` for a level below 1,
  `ArgumentNullException` for null text, and `ArgumentException` for empty text, before any
  output is written. A passed-through heading is never above 6, because the maximum level is at
  most 6.
- The other writes throw `ArgumentNullException` for a null argument when they are called.
- Every write, and `Complete`, after completion (successful or not) or disposal throws
  `ObjectDisposedException`.
- Errors of the inner writer propagate unchanged. Because the page is held, an argument the inner
  writer rejects (other than a null or a heading argument) surfaces at `Complete`; the decorator is
  then closed, nothing is published, and the following `Dispose` disposes the inner writer.

### Dependencies

- **IMarkdownWriter** (ApiMarkCore) — the contract it implements and the writer it wraps.
- **PageAnchorAllocator** (ApiMarkCore) — the page's heading and anchor id table, and the
  heading-content strip (`TrimHeadingContent`).

### Callers

- **CppEmitterSingleFile**, **DotNetEmitterSingleFile**, and **VhdlEmitterSingleFile** —
  wrap the `api.md` writer with `maxHeadingLevel` set to the type (or entity and package)
  level when `EmitConfig.CompactMembers` is set, after checking that level with
  `ValidateMaxHeadingLevel` before the writer is created.
- **MarkdownFragment** (ApiMarkCore) — writes the headings of the `api.md` landing text through the
  same writer, so each is registered as a heading and no compact entry repeats its id.
