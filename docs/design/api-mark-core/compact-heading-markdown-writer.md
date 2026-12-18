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
in the document and stay addressable by link.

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
- `_occurrences`: `Dictionary<string, int>` (ordinal) — the document-wide id table. Each base
  id maps to the number of repeats seen so far; every generated id (such as `get-1`) is also
  registered so that a later heading whose own id equals it is numbered past it. Invariant:
  no two ids returned for headings are equal, so no two anchors the decorator writes share an
  id. This does not make the ids of the rendered document unique (see Error Handling).
- `_disposed`: `bool` — set by a successful `Complete` or the first `Dispose`.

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

**WriteHeading(level, text)** (public): writes a heading or a compact entry.

- *Parameters*: `int level` (at least 1; a compacted level may exceed 6 because it is never
  written as a heading), `string text` (not null or empty).
- *Algorithm*:
  1. Validate the arguments as every `IMarkdownWriter` does, because compacted levels never
     reach the inner writer.
  2. Build the base id with `BuildHeadingAnchor` from the unescaped text and register it with
     `RegisterAnchor`. Every heading is registered, passed through or not, in writing order,
     which is the order a renderer numbers the headings of the default output.
  3. When `level <= _maxHeadingLevel`, forward to `_inner.WriteHeading(level, text)`.
  4. Otherwise strip the leading and trailing spaces and tabs with `TrimHeadingContent`, as a
     renderer strips them from heading content and because `**` next to a space does not open
     or close bold text; write nothing when no text remains, because `****` alone would be a
     thematic break. Escape the stripped text with `EscapeEmphasisDelimiters` and write
     `<a id="{id}"></a>**{escaped text}**` with `_inner.WriteParagraph`, or
     `**{escaped text}**` when the id is empty.
- *Postconditions*: the id of a compacted entry is the id GitHub would give the same heading
  in the default output, so a link such as `#get-1` written against the default output
  reaches the entry, and the entry text renders literally: `set(const char *)` is written as
  `**set(const char \*)**`, not as broken emphasis.

**BuildHeadingAnchor(heading)** (internal static): the GitHub base id — leading and trailing
spaces and tabs stripped first (GitHub and pandoc build the id from the parsed heading content,
which has none, so replacing them would add a leading or trailing hyphen); then lower-case;
letters, digits, hyphens, and underscores kept; spaces turned into hyphens; every other
character, including the backslash of Markdown escapes such as `\<`, removed. Pandoc produces
the same ids with its `gfm_auto_identifiers` extension. Apart from the strip, which changes
nothing for emitter headings because they never start or end with a space, the algorithm
matches the copy in `DotNetEmitterGradualDisclosure.BuildHeadingAnchor`; the gradual emitter
keeps its own copy so that this change does not touch it.

**TrimHeadingContent(heading)** (private static): removes the leading and trailing spaces and
tabs, the only characters CommonMark strips from ATX heading content.

**EscapeEmphasisDelimiters(text)** (internal static): backslash-escapes every `*` and `_`
that is not already escaped, because inside `**` delimiters they would end or nest the
emphasis (a heading has no delimiters, so the same text renders literally there). It walks the
text once: a backslash and the character after it are copied unchanged, so text the emitters
already escaped (`Get\<T\>`, `\*`) is not escaped twice; a trailing lone backslash is doubled
so it cannot escape the closing delimiter. The id is built from the unescaped text, so the
escapes do not change it.

**RegisterAnchor(baseAnchor)** (private): GitHub numbering — returns `baseAnchor` the first
time, then `{base}-1`, `{base}-2`, and so on, skipping any id already in the table, and records
the result. An empty base id is returned as is and not recorded, because no anchor is written
for it.

**WriteSignature, WriteParagraph, WriteTable, WriteCodeBlock, WriteLink** (public): forward
to `_inner` unchanged after the disposal check.

**Complete** (public): after the disposal check, completes `_inner` (which publishes the page)
and then sets `_disposed`. When `_inner` fails to complete, `_disposed` stays false, so the
following `Dispose` still disposes `_inner`.

**Dispose** (public): disposes `_inner` once; later calls, and calls after `Complete`, do nothing.
Without an earlier `Complete`, the inner writer discards its page.

### Error Handling

- The constructor throws `ArgumentNullException` for a null `inner` and
  `ArgumentOutOfRangeException` for a `maxHeadingLevel` outside 0–`MaxHeadingLevelLimit`;
  `ValidateMaxHeadingLevel` throws the same `ArgumentOutOfRangeException`.
- `WriteHeading` throws `ArgumentOutOfRangeException` for a level below 1,
  `ArgumentNullException` for null text, and `ArgumentException` for empty text, before any
  output is written. A passed-through heading above 6 is rejected by the inner writer.
- Every write, and `Complete`, after completion or disposal throws `ObjectDisposedException`.
- Errors of the inner writer propagate unchanged.

A known limitation is recorded rather than handled: a renderer numbers only the headings
it sees, not the compacted entries. When a heading that stays a heading (a type or namespace)
repeats the text of a member written earlier in the document — a member `baz()` followed later
by a type `Baz` — the renderer gives that heading the base id `baz`. The member's anchor already
carries `baz`, so the rendered document contains that id twice, and the id the heading has in
the default output (`baz-1`) does not exist; a link to it stops resolving. Links to members are
unaffected: the member's anchor carries its default-output id and comes first in the document.
The limitation is accepted because single-file output writes no links to its own headings, so
only links written by hand against the default output can be affected; it is documented in the
user guide.

### Dependencies

- **IMarkdownWriter** (ApiMarkCore) — the contract it implements and the writer it wraps.

### Callers

- **CppEmitterSingleFile**, **DotNetEmitterSingleFile**, and **VhdlEmitterSingleFile** —
  wrap the `api.md` writer with `maxHeadingLevel` set to the type (or entity and package)
  level when `EmitConfig.CompactMembers` is set, after checking that level with
  `ValidateMaxHeadingLevel` before the writer is created.
