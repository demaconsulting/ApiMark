## XmlDocReader

![XmlDocReader Structure](ApiMarkDotNetView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

XmlDocReader reads and indexes a .NET XML documentation file for fast
member-level lookups. It builds a `Dictionary<string, XElement>` keyed by XML
doc member identifier on construction, enabling O(1) lookups for summary,
remarks, params, returns, exceptions, and example content during emit.
It also resolves `<inheritdoc />` references — bare, `cref`-attributed, and
`path`-filtered — by following the reference chain recursively with cycle
detection.

### Data Model

**_members** (private `Dictionary<string, XElement>`): Index of documentation
members keyed by their XML doc identifier string (e.g.
`T:MyNamespace.MyClass`, `M:MyNamespace.MyClass.Method(System.Int32)`). Built
once on construction; read-only thereafter.

**_inheritanceChain** (private `IReadOnlyDictionary<string, IReadOnlyList<string>>?`):
Optional map from derived member ID to an ordered list of candidate base member
IDs. Supplied by `DotNetGenerator` from Mono.Cecil metadata. Used to resolve
bare `<inheritdoc />` elements that carry no `cref` attribute. When `null`,
bare inheritdoc resolution returns `null` or empty rather than throwing.

**_externalMemberLookup** (private `Func<string, XElement?>?`): Optional
fallback delegate consulted when a member ID is not present in `_members`.
Typically backed by `ExternalXmlDocResolver.TryGetMember`, supplied by
`DotNetGenerator` when `DotNetGeneratorOptions.ReferencePaths` is non-empty.
Enables `<inheritdoc />` resolution to reach base types/members defined in
externally referenced assemblies (e.g. NuGet package dependencies). When
`null` (the default), behavior is identical to before this fallback existed.

**_displayContext** (private `CrefLinkContext?`): Display-only cross-reference
context built by the internal constructor when a `CrefTargetResolver` is
supplied; `null` otherwise. Its `TypeLinkResolver` has links disabled, its
`IsTypeEmitted`/`IsMemberEmitted` delegates always return `false`, its member
page index is empty, and its folder is the root, so it can never produce a
link. Every rendering method uses it when its caller passes no
`CrefLinkContext` of its own, so the label of a method cref is built from the
documented assembly's metadata in every output format — see "Cross-reference
linking (CrefLinkContext)" below.

**Duplicate-key policy**: When duplicate member names appear in the XML doc
file, the first occurrence is used and subsequent duplicates are silently
discarded. This is a defensive policy for malformed but real-world XML doc
files where the compiler emits the same member ID more than once (e.g., due to
partial-class splits or tooling bugs).

**CrefLinkContext** (external `internal sealed record`, defined in
`CrefLinkContext.cs`, not a field of `XmlDocReader` itself): Optional
cross-reference linking context, threaded as a trailing nullable parameter
through new internal overloads of the rendering methods, reached internally
from every public rendering method — see "Cross-reference linking
(CrefLinkContext)" below for its full field list and semantics.

### Key Methods

**XmlDocReader constructor**: Parses the XML documentation file and builds the
member index.

- *Parameters*: `string xmlDocPath` — path to the XML documentation file;
  `IReadOnlyDictionary<string, IReadOnlyList<string>>? inheritanceChain` —
  optional bare inheritdoc resolution map (defaults to `null`);
  `Func<string, XElement?>? externalMemberLookup` — optional external member
  lookup fallback for cross-assembly `<inheritdoc />` resolution (defaults to
  `null`).
- *Preconditions*: `xmlDocPath` must exist on disk.
- *Postconditions*: `_members` is populated; all lookups are O(1).
- *Exceptions*: Throws `FileNotFoundException` when `xmlDocPath` does not exist.
- *Internal overload*: A fourth, `internal` overload adds
  `CrefTargetResolver? crefTargets`; the public overloads delegate to it with
  `null`, so `CrefTargetResolver` stays out of the public API. When it is
  supplied, the constructor builds `_displayContext` from it. Only
  `DotNetGenerator.Parse` uses this overload.

**GetSummary**: Returns trimmed single-line summary text for `memberId`, or
`null` if absent. Summary text is normalized to a single line because summaries
are by convention brief one-liner descriptions, and this method feeds compact
contexts such as table cells and bullet quick-index lines. Resolves
`<inheritdoc />` first. When the summary contains a `<list>` element (bullet,
number, or table), the list is rendered inline using single-line numbered
markers (`(1) item one (2) item two`) via `AppendInlineMarkerList` rather than
losing item separation — see "Single-line vs. multi-line list rendering" below.
See "Repeated documentation elements" below for an entry with several
`<summary>` elements.

**GetSummaryMarkdown**: Returns the full multi-line Markdown rendering of the
`<summary>` element for `memberId`, or `null` if absent. Unlike `GetSummary`,
this preserves real block structure: a `<list>` element renders as an actual
multi-line Markdown list/table (blank line before the list, each item on its
own line, numbered markers for `type="number"`), with any trailing prose after
`</list>` rendered as its own paragraph — exactly the same multi-line rendering
already used by `GetRemarks`. Intended for member-detail-page and type-page
bodies, which have room for full Markdown, as opposed to `GetSummary`'s
single-line contract for table cells. Resolves `<inheritdoc />` first.

**GetRemarks**: Returns trimmed remarks text for `memberId`, or `null` if
absent. May contain multiple lines. Resolves `<inheritdoc />` first.

**Repeated documentation elements** (`JoinRepeatedTexts`): a member entry
can hold the same element more than once — the compiler merges the doc comments
of C# 14 extension blocks with identical declarations (one marker type, one
entry) and of the parts of a partial type, an `<inheritdoc path>` filter can
match several elements, and an author can write an element such as `<example>`
twice. `GetSummary`, `GetSummaryMarkdown`, `GetRemarks`, `GetReturns`, and
`GetValue` render every `<summary>` (or `<remarks>`, `<returns>`, `<value>`)
element of the resolved entry (`member.Elements(name)`, document order) with
their usual renderer, drop those that render empty, and join the rest: with a
blank line (`ParagraphSeparator`, `"\n\n"`) in the multi-line accessors, so each
element is its own paragraph, and with one space (`SingleLineSeparator`) in
`GetSummary`, whose text goes into table cells and list entries (`<returns>` and
`<value>` have no single-line accessor). They return `null` when no element has
text, so an empty first element no longer hides a later one, and
`DocumentationCoverageChecker` (through `GetSummary`) accepts it. `GetExample`
joins the trimmed raw text of every `<example>` the same way, with a blank line,
and `GetExampleBlocks` (and `GetExampleParts`) concatenate the parts of every
`<example>` in document order, so each prose part stays its own paragraph and an
empty `<example>` contributes nothing.

**GetParams**: Returns parameter names and descriptions for `memberId` as
`IReadOnlyList<(string Name, string? Description)>`. Returns an empty list
when the member is absent. `<param>` elements without a `name` attribute are
silently filtered out. Resolves `<inheritdoc />` first. Description text is
rendered via `GetSingleLineDocumentationText`, not `GetDocumentationText`: every
caller writes the description into a raw pipe-delimited Markdown table cell
(`FileMarkdownWriter.WriteTable` only escapes `|`, never embedded `\n`), so a
`<br/>`/multi-line `<code>` in the description must flatten to a single line
with no embedded literal newline rather than render as a fenced code block,
which would otherwise corrupt the table.

**GetReturns**: Returns trimmed returns text for `memberId`, or `null` if
absent. Resolves `<inheritdoc />` first. Several `<returns>` elements are joined
as separate paragraphs (see "Repeated documentation elements" above).

**GetValue**: Returns the `<value>` text of `memberId` (what a property or indexer
represents), rendered like `GetReturns` through `GetDocumentationText` (several
`<value>` elements joined as separate paragraphs), or `null` if
absent. Resolves `<inheritdoc />` first. The emitters write it as a `**Value:**` line on
property and indexer pages and sections.

**GetSeeAlso**: Returns the top-level `<seealso>` elements of `memberId` (the direct
children of its `<member>` entry, written beside `<summary>`), in document order, each
rendered by `GetInlineReferenceText` exactly as an inline `<see>` would be and normalized to
one line: a `cref` as its code-span label (linked when a `CrefLinkContext` resolves it to an
emitted page), an `href` as a Markdown link (see *Web references* below). References that
render empty are left out; an empty list when there are none or the member is absent.
Resolves `<inheritdoc />` first. A `<seealso>` inside the text of another element is rendered
where it is written and is not part of this list. Like the other accessors it has a public
overload and an internal `CrefLinkContext` overload. The emitters write the list as a
`**See also:** a, b` paragraph (`DotNetEmitter.FormatSeeAlso`).

**GetExceptions**: Returns all `cref` attribute values from `<exception>`
elements for `memberId` as `IReadOnlyList<string>`. Returns an empty list when
the member is absent. Resolves `<inheritdoc />` first.

**GetExceptionDetails**: Returns exception types and descriptions from
`<exception>` elements for `memberId` as
`IReadOnlyList<(string Type, string? Description)>`. The `Type` field is
the formatted cref value (applying `FormatCref` to strip the type prefix and
format names); entries with an empty cref are filtered out. Resolves
`<inheritdoc />` first. Like `GetParams`, the `Description` field is rendered
via `GetSingleLineDocumentationText` for the same table-cell safety reason —
every caller writes it into a Markdown table cell.

**GetExample**: Returns trimmed example text for `memberId`, or `null` when
every `<example>` element is absent or contains only whitespace. Several
`<example>` elements are joined with a blank line. Resolves
`<inheritdoc />` first.

> **Note**: `GetExample` returns raw text content using `element?.Value.Trim()`
> rather than the inline element rendering pipeline. Inline elements such as
> `<see cref>`, `<c>`, and `<paramref>` within `<example>` are silently dropped by
> `GetExample`. Use `GetExampleBlocks` (or `GetExampleParts`) for full inline-element rendering.

**GetExampleBlocks**: Returns the structured example content for `memberId` as
`IReadOnlyList<(bool IsCode, string Content, string Language)>` blocks. This is
the primary example API; emitters consume it so each code block is fenced with
its own language. When the `<example>` element contains no `<code>` child,
either directly or nested in a `<para>`, the entire text is returned as a single
code block after applying `DedentCode`, with the default language. When a `<code>`
child is present directly or under a `<para>`, text nodes become prose blocks and
`<code>` elements become code blocks with `DedentCode` applied to each, honoring
`lang` for nested code. The parts of several `<example>` elements follow each
other in document order. Resolves `<inheritdoc />` first.

- **Language**: a code block's language is the trimmed `lang` attribute of its
  `<code>` element. The value is accepted only if it is non-empty and consists
  solely of the characters `A-Z`, `a-z`, `0-9`, `_`, `+`, `#` and `-` (an
  allow-list, because the value is written directly after a Markdown code
  fence); otherwise, and when the attribute is absent, it falls back to the
  `DefaultCodeLanguage` constant (`csharp`). Prose blocks carry an empty
  language so emitters fence only code blocks.
- **`<para>` handling**: a `<para>` among the mixed-content children is rendered
  recursively, to any nesting depth. Text becomes prose, and a `<code>` nested in the `<para>` becomes
  its own code block carrying its `lang`. The detection that selects mixed-content
  handling follows the same traversal (a helper walks nested `<para>` elements), so a
  `<code>` several `<para>` levels deep is detected. The accumulator is flushed before and
  after each `<para>`, so each `<para>` yields separate blocks rather than merging with
  adjacent text.
- **Known limitations**: `lang` is not honored for `<code>` in `<summary>` and
  `<remarks>`, where code renders as an inline span or a fence without a
  language; an `<example>` without any `<code>` child is treated as a single
  `csharp` code block, even if it is really prose.

**GetExampleParts**: Compatibility projection of `GetExampleBlocks` that drops
the language, returning `IReadOnlyList<(bool IsCode, string Content)>` parts.
**ResolveMemberElement** (private): Resolves the effective `<member>` element
for a given ID by following `<inheritdoc />` recursively with cycle detection.

- Returns the member element directly when no `<inheritdoc />` child is present.
- When the member ID is absent from `_members`, falls back to
  `_externalMemberLookup` (if configured) ONLY when the caller passed
  `allowExternalLookup: true` — before treating the ID as unresolved; this
  fallback is scoped to `<inheritdoc />` target resolution only. Every
  top-level entry point (`GetSummary`, `GetRemarks`, etc.) calls this method
  with the default `allowExternalLookup: false`, so a member that is simply
  undocumented locally is never satisfied by an incidentally-colliding member
  ID in an externally referenced assembly's XML doc file. Only
  `ResolveInheritdocSource`'s two recursive call sites (the `cref` branch and
  the bare-inheritdoc chain-candidate loop) pass `allowExternalLookup: true`.
  Where the fallback IS consulted, it does not change any other resolution
  semantics (cycle detection, `path` filtering, and cref-then-chain priority
  ordering apply identically to externally-resolved members).
- When `cref` is present, resolves the named target recursively.
- When no `cref` is present, tries each candidate from `_inheritanceChain` in
  order, stopping at the first that yields a result. Each candidate is tried with
  a branch-local copy of the visited set. This ensures that a failed traversal
  through one candidate — which may visit shared ancestor nodes — does not prevent
  subsequent candidates from resolving through those same ancestors.
- When `path` is present (XPath expression), evaluates it against the resolved
  source element and wraps matching nodes in a synthetic `<member>` element.
- Maintains a `HashSet<string>` of visited IDs per resolution path to break
  cycles without throwing — this cycle detection covers chains that cross the
  local/external boundary, because every recursive call (whether the member was
  found locally or externally) funnels through the same `visited` set.
- *Known limitation*: `_inheritanceChain` is built only from the primary
  assembly's Cecil metadata, so it has no entry for any member that was itself
  resolved via `_externalMemberLookup` — regardless of which assembly that
  member actually lives in. A single bare `<inheritdoc />` hop from a
  primary-assembly member into an external member resolves correctly, but if
  that external member's own entry is itself a bare `<inheritdoc />` pointing
  at a further member, the chain lookup for its ID misses and resolution stops
  there — a *second bare-inheritdoc hop* after landing in an
  externally-resolved member is not supported. An explicit `cref` at each hop
  is unaffected, since `cref` targets recurse directly through
  `ResolveMemberElement` rather than through `_inheritanceChain`.

**Whitespace normalization**: `GetDocumentationText` normalizes text by
collapsing internal whitespace within each line. `GetSingleLineDocumentationText`
additionally joins all non-empty trimmed lines into a single space-separated
string. Both normalize line endings to `\n` before processing. Both pass an
explicit `singleLine` flag down through `AppendNodeText`/`AppendElementText`/
`AppendListText` so that list rendering (see "Single-line vs. multi-line list
rendering" below) can tell which of the two contexts it is being called from.
Both also create and supply their own `codeBlocks` placeholder map (see "Fenced
code block placeholder protection" below) — `GetSingleLineDocumentationText`
needs this to protect inline backtick-code-span content (and its internal
whitespace) from its own line-join/space-collapse pass, exactly as
`GetDocumentationText` already protects fenced-block content from its
per-line collapsing — so both entry points are callable interchangeably for
table-cell-bound text such as `GetParams`/`GetExceptionDetails` descriptions.
After per-line collapsing and trimming, `NormalizeDocumentationText` also
collapses any run of two or more consecutive blank lines down to a single
blank line, before its final `Trim()` call — this guards against markdownlint
MD012 violations that would otherwise appear where adjacent block-level
separators (a `<list>`, a `<br/>`, or a fenced `<code>` block) each
independently surround themselves with a blank line, e.g. a list immediately
followed by a fenced code block. `NormalizeSingleLine` is not changed by this,
since it already discards every blank line as part of joining non-empty lines
with spaces.

**Whitespace between inline elements**: the constructor loads the file with
`LoadOptions.PreserveWhitespace`, so a whitespace-only text node between two
inline elements — the space in `<c>a</c> <c>b</c>`, or between two adjacent
`<see>` references — reaches `AppendNodeText` instead of being dropped by the
parser. `AppendTextNode` appends it like any text node, so the normalizers turn
it into one space (a line break in multi-line text when it holds one, which
`NormalizeSingleLine` again joins with a space): `` `a` `b` `` rather than one
glued span. A whitespace-only node adds nothing when the output already ends
with a line break — after a `<para>`, a list, a `<br/>`, or a fenced code block
— so the indentation between the blocks of a doc comment never becomes an extra
blank line and their rendering is unchanged. The content of `<c>` and `<code>`
is read from the element value and is not affected.

#### Single-line vs. multi-line list rendering

`AppendNodeText`, `AppendElementText`, and `AppendListText` each accept a
`bool singleLine` parameter that determines how a `<list>` element renders:

- `singleLine: false` (used by `GetDocumentationText`, i.e. `GetRemarks`,
  `GetExample`/`GetExampleParts`, and the new `GetSummaryMarkdown`) — renders
  real multi-line Markdown exactly as described in the `<list>` bullet under
  "Inline Element Rendering" below: a blank line before the list, each item on
  its own line (dash, numbered, or table-row), and any trailing prose as a
  separate paragraph.
- `singleLine: true` (used by `GetSingleLineDocumentationText`, i.e.
  `GetSummary`) — delegates to `AppendInlineMarkerList`, which renders every
  list `type` variant (bullet, number, table) uniformly as single-line numbered
  markers: `(1) item one (2) item two (3) item three`, joined with a single
  space. None of the three list types can express genuine block structure on
  one line, so numbering is used consistently across all of them purely to
  preserve a readable item boundary.

This flag threads through unchanged from the top-level entry point down to
every recursive call, with one exception: nested inline content inside a
`<term>`/`<description>` (used by `type="table"` list items, via
`RenderTermDescription`/`RenderInlineElement`) is always rendered through the
`singleLine: false` branch and then collapsed with `NormalizeSingleLine`,
regardless of which context invoked the outer list. This produces the same
visible single-line result as genuine flag propagation would, but the
`singleLine` value itself is not passed into that nested call.

#### Fenced code block placeholder protection (`codeBlocks`)

`AppendNodeText`/`AppendElementText` accept a fourth, optional
`Dictionary<string, string>? codeBlocks` parameter (default `null`) used to
protect a fenced Markdown code block's literal content — its backtick fences
and internal whitespace/newlines — from `NormalizeDocumentationText`'s
per-line `CollapseWhitespace` pass and its blank-line-run collapsing, both of
which would otherwise corrupt a fenced block if applied directly to it. The
same mechanism also protects an inline backtick code span produced for a
`<code>` element's internal whitespace (multiple spaces, tabs) from
`CollapseWhitespace`/`NormalizeSingleLine` when a `codeBlocks` map is
supplied, since a single-line `<code>` element can appear in either
rendering context. A `<c>` element's rendering is NOT protected by this
mechanism — it is always appended directly via `AppendMarkdownCodeSpan`
(see the `<c>` bullet under "Inline Element Rendering" below) regardless of
whether a `codeBlocks` map is supplied, so its internal whitespace remains
subject to the caller's outer whitespace-collapsing normalization.

- **Why it exists**: A multi-line `<code>` element renders as a fenced
  Markdown code block (see the `<code>` bullet under "Inline Element
  Rendering" below). Its content must reach the final output byte-for-byte —
  including runs of multiple spaces, tabs, and blank lines that are
  semantically meaningful inside the code — but it is accumulated into the
  same `StringBuilder` as surrounding prose, which later passes through
  `NormalizeDocumentationText`/`NormalizeSingleLine`. A single-line `<code>`
  element has the identical problem for its internal whitespace when rendered
  as an inline backtick span, so the same placeholder mechanism is reused
  rather than building a second one. Instead of special-casing the
  normalizer itself to skip these regions, the real content is registered
  under a unique, single-line placeholder token (`RegisterCodeBlockPlaceholder`)
  built from a non-whitespace control character (`\u0001`) plus a literal
  prefix and a running counter; only the token is appended to the builder.
  The token is immune to `CollapseWhitespace` (which only touches whitespace
  runs), immune to `Trim()` (it neither starts nor ends with whitespace), and
  occupies exactly one line (no embedded `\n`), so it passes through every
  stage of `NormalizeDocumentationText`/`NormalizeSingleLine` completely
  unchanged. `RestoreCodeBlockPlaceholders` substitutes the real content back
  in immediately after normalization completes, inside both
  `GetDocumentationText` and `GetSingleLineDocumentationText`.
- **Lifecycle**: A new, empty `codeBlocks` map is created once per
  `GetDocumentationText`/`GetSingleLineDocumentationText` call (the only two
  call sites that create one) and passed down through the full
  `AppendNodeText`/`AppendElementText` recursion for that single call; it is
  discarded once the call returns.
- **Why `RenderInlineElement` and `BuildMixedExampleParts` never supply one**:
  Both of these call sites render content that is subsequently squashed
  through `NormalizeSingleLine` rather than `NormalizeDocumentationText` — a
  fenced code block (literal triple-backtick fences and internal newlines)
  would never be valid in that single-line context, and a placeholder token
  surviving `NormalizeSingleLine`'s line-split/trim/space-join pass would
  itself be meaningless once restored into single-line text. Both call sites
  therefore rely on the default `codeBlocks: null`, which forces
  `AppendCodeElementText`'s fenced-vs-inline decision to always take the
  inline-span branch instead (see the `<code>` bullet below) — this is
  evaluated purely from `codeBlocks != null`, deliberately not from the
  `singleLine` flag, because both of these call sites pass `singleLine: false`
  into `AppendNodeText` even though their output is later squashed by
  `NormalizeSingleLine`, not `NormalizeDocumentationText`.
- **Known limitation — `RenderInlineElement` (`<list type="table">` cells) is
  not protected**: `RenderInlineElement` renders `<term>`/`<description>`
  content for `type="table"` list items — written into a literal
  pipe-delimited Markdown table cell by `AppendListText`, the same corruption
  hazard class that motivated routing `GetParams`/`GetExceptionDetails`
  through `GetSingleLineDocumentationText`'s protected path. Because
  `RenderInlineElement` calls its own unprotected `NormalizeSingleLine`
  directly rather than going through `GetSingleLineDocumentationText`, an
  inline `<code>` span's internal whitespace inside a table-list item's
  `<description>` still collapses. This is a pre-existing limitation, not a
  regression introduced by this fix, and is intentionally left out of scope
  here — unlike `GetParams`/`GetExceptionDetails`, it was not part of the
  reported defect and protecting it would require threading a `codeBlocks` map
  through `AppendListText`'s nested-list-item rendering as well.

#### Inline Element Rendering

`GetDocumentationText` processes inline XML elements within doc comment nodes
according to the following element-to-text mappings:

- `<c>text</c>` → CommonMark backtick code span; the fence length adapts to avoid
  embedded backticks in the content per CommonMark §6.1. When the code content starts
  or ends with a backtick, a single space is inserted on each side inside the fence so
  that Markdown parsers can unambiguously identify the fence delimiter (CommonMark §6.1).
- `<br/>` → an explicit paragraph break, rendered as `"\n\n"`. Runs of two or more
  consecutive `<br/>` tags are collapsed to a single blank line by
  `NormalizeDocumentationText`'s blank-line-run collapsing (see "Whitespace
  normalization" above), so authoring several `<br/>` tags in a row never produces
  more than one blank Markdown paragraph break. In a single-line context
  (`GetSummary`), the emitted blank line is discarded along with every other blank
  line by `NormalizeSingleLine`, collapsing the `<br/>` to a single space instead.
- `<para>text</para>` → a paragraph of its own: in multi-line text the rendered content
  is surrounded by `ParagraphSeparator` (`"\n\n"`) on both sides, so it is separated by
  one blank line from the prose, paragraphs, lists, and code blocks around it, even when
  written right after text with no whitespace between; the blank-line-run collapsing
  keeps adjacent separators (and an empty `<para/>`) to one blank line. In single-line
  mode the separator is `SingleLineSeparator` (one space), so a parameter, type-parameter,
  or exception table cell or a single-line summary keeps its paragraphs on one line; a
  list item (rendered through `RenderInlineElement` and `NormalizeSingleLine`) gets the
  same single space.
- `<code>text</code>` → dedented via the existing `DedentCode` helper, then rendered
  as either an inline backtick code span or a fenced Markdown code block, decided by
  `AppendCodeElementText`:
  - Whitespace-only content (after dedenting) contributes nothing, mirroring the
    `<c>` empty-skip guard above.
  - A fenced block (`` ``` `` fences on their own lines, surrounded by `"\n\n"`) is
    produced only when a `codeBlocks` placeholder map was supplied (i.e. only from
    `GetDocumentationText`'s top-level call — see "Fenced code block placeholder
    protection" above) and the dedented content spans multiple lines. The fence
    length is `Math.Max(3, ComputeFenceLength(dedented))` backticks, so an embedded
    backtick run of 3 or more inside the code still cannot be confused with the
    fence delimiter.
  - Every other case (single-line content, no `codeBlocks` map supplied, as in
    nested list items/`<example>` mixed prose) renders an inline backtick code
    span via `AppendMarkdownCodeSpan` instead, flattening any embedded newlines
    through `NormalizeSingleLine` first. When a `codeBlocks` placeholder map
    IS supplied (from `GetDocumentationText` or `GetSingleLineDocumentationText`
    — including `GetSummary`), the inline span is registered as a placeholder
    token the same way a fenced block is, so its internal whitespace survives
    `CollapseWhitespace`/`NormalizeSingleLine` unchanged (see "Fenced code
    block placeholder protection" above) — this is what keeps `GetParams`/
    `GetExceptionDetails` descriptions (always written into a Markdown table
    cell, so they must use `GetSingleLineDocumentationText`, never a fenced
    block) safe for significant internal spacing.
- `<see cref="..."/>` → formatted cref value via the `FormatCref` helper (strips the
  type-kind prefix, strips the namespace path to leave just the type name, and replaces
  generic arity markers with angle-bracket type-parameter placeholders via
  `FormatTypeArity`, e.g. ``List`1`` → `List<T>`, ``Dictionary`2`` → `Dictionary<T1, T2>`,
  and ``Outer`1.Inner`1`` → `Inner<T2>`, numbered after the enclosing types' parameters).
  Unless the cref is an instance (`#ctor`) or static (`#cctor`) constructor, the formatted text is additionally
  wrapped in an inline Markdown code span — this applies to type-only crefs as well
  as crefs to a type member (property, field, event, or non-constructor method); see
  "Member and type-only cref inline code span wrapping" below. In that case the
  generic arity placeholder is rendered with raw, unescaped angle brackets
  (`List<T>`) rather than the backslash-escaped prose form (`List\<T\>`), since a
  code span's content is literal and the escaping backslash would otherwise show up
  as a stray visible character — see "Generic cref escaping inside a code span" below.
- `<see langword="..."/>` → the `langword` attribute value as an inline code span
  (e.g., `` `null` ``, `` `true` ``, `` `false` ``).
- `<paramref name="..."/>` and `<typeparamref name="..."/>` → the `name` attribute
  value as an inline code span (e.g., `` `value` ``, `` `T` ``).
- Consecutive non-`<code>` child nodes in `<example>` → accumulated into a single
  prose text part; `<code>` child nodes → separate code parts (dedented via
  `DedentCode`).
- `<list>` → a Markdown list or table rendered by `AppendListText`, dispatched on the
  `type` attribute (`bullet`, `number`, or `table`; absent/unknown defaults to
  `bullet`). The block is wrapped in blank lines (`"\n\n"` prepended and appended) so
  that, after `NormalizeDocumentationText` trims the string boundaries and
  `FileMarkdownWriter.WriteParagraph` writes it verbatim, the list is separated from
  surrounding prose and renders as valid CommonMark:
  - `type="bullet"` → one `- {item}` line per `<item>` (dash bullet style).
  - `type="number"` → one `1. {item}` line per `<item>` (repeated `1.`, which the
    default markdownlint ordered-list style accepts).
  - `type="table"` → a Markdown pipe table: a header row from the `<listheader>`
    `<term>`/`<description>` when present (else `Term | Description`), a `| --- | --- |`
    separator row, and one `| {term} | {description} |` row per `<item>`.
  - `<item>` content: `<term>` and `<description>` are rendered to single-line text via
    the shared inline dispatch; when both are present the item renders as
    `**{term}** — {description}` (em dash), otherwise whichever is present, and a bare
    `<item>` with no `<term>`/`<description>` contributes its inline content directly.
  - `<listheader>` on a bullet/number list is emitted as a leading bold line before the
    items; on a table it supplies the column header text.
  - Nested inline elements inside `<term>`/`<description>`/`<item>` (such as `<c>`,
    `<see>`, `<paramref>`) render through the same `AppendNodeText` dispatch. Only
    top-level bullet, number, and table lists produce block-level Markdown; a `<list>`
    nested inside an `<item>`/`<description>` is collapsed to single-line inline text
    (its item text is preserved and joined with spaces) rather than rendered as a
    block-level nested list, because a Markdown table cell or single-line list item
    cannot contain a block-level list. This inline degradation keeps the surrounding
    table or list well-formed (a documented limitation).

**FormatCref** (private static): Converts a raw `cref` attribute value to a concise
display string, returning a `(string Text, bool ShouldWrapInCodeSpan)` tuple.

- *Algorithm*: Strips the type-kind prefix (`T:`, `M:`, `P:`, `F:`, `E:`); strips
  the namespace path from the remaining qualified name to leave just the type and
  member name; replaces generic arity markers (`` `1 ``, `` `2 ``) with angle-bracket
  type-parameter placeholder notation via `FormatTypeArity` (e.g., ``List`1`` →
  `List<T>`, ``Dictionary`2`` → `Dictionary<T1, T2>`, ``Outer`1.Inner`1`` →
  `Inner<T2>`; see *Unresolved type-parameter numbering* below); replaces `#ctor` or `#cctor` with the
  declaring type name for instance and static constructor crefs; appends `()` to method crefs that
  include a parameter list.
- *Return contract*: `ShouldWrapInCodeSpan` is `false` only for a constructor
  cref (the kind-prefix dispatch delegates to `FormatMemberReference`, which
  returns `false` for its `#ctor`/`#cctor` branch) or any other/unrecognized prefix.
  It is `true` for `T:` crefs (the result is forwarded as-is from
  `FormatTypeName`) and for `M:`/`P:`/`F:`/`E:` crefs that are not
  constructors. This single
  boolean is the sole source of truth `GetInlineReferenceText` uses to decide
  whether to wrap the returned text in an inline code span (see "Member and
  type-only cref inline code span wrapping" below) — no cref-kind parsing is
  duplicated at the call site.

**FormatMemberReference** (private): Formats a `<see cref>` reference whose
kind indicates a type member (`M:`, `P:`, `F:`, or `E:`) as `Type.Member` text,
used by `FormatCref` once the kind-prefix dispatch determines the cref targets
a member rather than a type. Returns a `(string Text, bool ShouldWrapInCodeSpan)`
tuple.

- *Parameters*: `char kind` — the single-character cref kind prefix (`M`, `P`,
  `F`, or `E`); `string target` — the qualified type-and-member portion of the
  cref value; `string parameters` — the method parameter list text (methods
  only; empty for properties/fields/events), without a conversion-operator
  return suffix; `string returnType` — the conversion-operator return type
  after the identifier's `~`, or empty; `MethodDefinition? resolvedMethod` —
  the non-constructor method of the documented assembly the cref names, or
  `null`.
- *Algorithm*: Splits `target` into a declaring type name and a member name,
  formats each individually, and always renders `{formattedTypeName}.{formattedMemberName}`
  for every one of M/P/F/E — the declaring type name is never omitted. Method
  crefs additionally append the formatted parameter list.
- *Return contract*: `ShouldWrapInCodeSpan` is `false` only for the `kind == 'M'`
  constructor (`#ctor` or `#cctor`) branch, which returns the bare type name instead of a
  `Type.Member` form; every other M/P/F/E branch (including the no-dot
  fallback, which returns the raw target unchanged) returns `true`.
- *History*: Prior to this behavior, the declaring type name was included only
  for `M:` (method) crefs, or when the declaring type happened to be a C#
  primitive; a `P:`/`F:`/`E:` cref to a non-primitive type rendered as a bare
  member name with no indication of which type it belonged to — ambiguous
  whenever multiple types in scope share a member name. The now-removed special
  case was not an intentional, documented design decision (confirmed via `git
  blame` and the absence of any test asserting the omitted-type-name behavior
  by name), so it was corrected to match the already-correct `M:` behavior for
  all four member kinds.
- *Overload signature in the label*: A method cref that carries a parameter list
  keeps the C# parameter types in the label, so overloads are distinguishable
  (`Bar.Go(string, Action)`, `Bar.Go<T>(string, Func<T>)`, `Bar.Go(int[])`).
- *Resolved method label*: `FormatCref` takes an optional `CrefTargetResolver` (the `Targets` of the caller's or the
  display-only context). When it resolves a method cref (with or without a parameter list) to a `MethodDefinition` that
  is not a constructor, that method is passed to `FormatMemberReference`, which builds the label as `{Type}.{Heading}`:
  `DotNetEmitter.BuildTypeDisplayName` of the declaring type (real type-parameter names), a dot, and
  `DotNetEmitter.BuildMethodDisplayName` — the method's own overload heading. The heading gives the operator name
  (`implicit operator double`, `operator +`, `operator checked +`, `explicit operator checked byte`), the explicit
  interface implementation's name as its heading shows it, the method's own type-parameter names, and the parameter list
  from `DotNetEmitter.BuildParameterTypeList`, so the label shows `scoped`, `out`, `ref`, `in`, and `ref readonly`
  (including the `modreq(InAttribute)` form of virtual and interface members), `params`, `int?`, and nullable reference
  annotations such as `string?`, and an extension method's receiver has no `this`. For a parameterless method the
  heading's empty `()` is left out (`CrefSignatureClass.Create<TResult>`), matching the identifier-based label, since
  Roslyn writes no parentheses for such a method. Two conversion operators from the same source type therefore get
  different labels (`OperatorsStruct.implicit operator double(OperatorsStruct)` and
  `OperatorsStruct.implicit operator Wrapped(OperatorsStruct)`). The label is raw, for the code span it is shown in.
  Constructor crefs (instance and static) do not use the resolved path. A `P:` or `E:` cref that resolves to a property
  or event explicitly implementing an interface member, or to an indexer, is labeled from metadata the same way,
  `{Type}.{DotNetEmitter.GetMemberDisplayName}` (`ExplicitIndexerClass.IIndexerSource.Item[int]`), because an explicit
  member's identifier spells the interface in the escaped form (`ApiMark#DotNet#Fixtures#IIndexerSource#Item`) and an
  indexer's heading spells its parameter types with nullability; other property, field, and
  event crefs keep the identifier-based label.
- *Unresolved fallback*: For any other method cref (external or framework members, or a reader without a resolver),
  helpers `GetMethodArity`, `GetTypeArity`, `FormatGenericArguments`, `FormatCrefParameters`, `SplitTopLevel`, and
  `FormatCrefParameterType` convert the documentation-ID parameter list (aliases, arrays, pointers, generic arguments,
  and method type-parameter indices such as ``` ``0 ```). A by-reference parameter (trailing `@`) renders as `ref T`
  (`ref int[]`, `ref byte*`): the identifier cannot tell `out`, `in`, `ref readonly`, and `ref` apart, and `ref` is the
  general by-reference spelling. `System.Nullable{X}` renders as `X?` at any nesting depth (`List<double?>`, `long?[]`).
  The identifier lists the rank specifiers of an array of arrays element-first (`System.Int32[0:,0:][]`), so
  `ReverseRankGroups` writes them in C# order, outermost array first (`int[][,]`); a suffix that is not a plain
  sequence of rank specifiers is kept as it is.
  An empty parameter type is how the compiler writes a function pointer (`M:T.Invoke(,System.Int32)`); its signature is
  not in the identifier, so it is labeled `delegate*` (`FunctionPointerCrefLabel`),
  giving `T.Invoke(delegate*, int)`. A resolved cref to such a method is labeled from metadata like any other method, so
  it shows the full C# function pointer types. The `~Return` suffix that a conversion operator identifier carries
  (`op_Implicit(T)~System.Double`) is split off by `FormatCref` before parsing (`null` when there is no `~`, empty for a
  function pointer target, which then reads `explicit operator delegate*`), so it is never shown as a parameter;
  `FormatCrefOperatorName` instead uses it to name the operator as its heading does
  (`Lib.implicit operator double(Lib)`, `Lib.explicit operator checked byte(Lib)`), which keeps two conversions from the
  same source type apart; the conversion keywords come from the shared `DotNetEmitter.GetConversionOperatorKeywords`.
  Other operator names that `DotNetEmitter.GetOperatorSymbol` maps read as their headings do (`operator +`,
  `operator checked +`, `operator >>>`, `operator +=`); a method whose name only starts with `op_` keeps its name. A
  cref to an explicit interface implementation keeps the compiler's escaped interface in its member name
  (`Ext.Impl.Ext#IG{System#Int32,System#String}#Run`); `SplitCrefExplicitInterface` splits it at the last `#`, turns the
  remaining `#` back into `.`, and formats the interface like a parameter type (`IG<int, string>`,
  `Outer<string>.Inner<int>.INested<long>`), and `PrefixExplicitInterface` puts it before the member name as C# declares
  it (`Impl.IG<int, string>.Run(int)`,
  `Vector.IAdditionOperators<Vector, Vector, Vector>.operator checked +(Vector, Vector)`), or after the direction
  keyword of a conversion (`Shape.implicit IConv<Shape>.operator Shape(int)`). The same applies to explicitly
  implemented properties, indexers, and events of other assemblies. The real type-parameter names are not in the cref,
  so they are replaced by placeholders numbered in one sequence per label — see *Unresolved type-parameter numbering*
  below. This is a documented limitation of unresolved crefs only. A cref without a parameter list renders without
  parentheses.
- *Unresolved type-parameter numbering*: An identifier names a type parameter only
  by position. `` `N `` positions count the type parameters of every type in the
  declaring-type chain, outermost first (``Outer`1.Inner`1``: `` `0 `` is `Outer`'s,
  `` `1 `` is `Inner`'s), and ``` ``N ``` positions count the method's own after
  them. `GetTypeArity` therefore sums the `` `N `` arity of every dot-separated
  segment of the declaring type name, and `GetTypeParameterPlaceholder(index, count)`
  names combined position `index` of `count` = type arity + method arity: `T` when
  the label has a single type parameter, otherwise `T{index+1}`. Arities and
  positions are read only from plain ASCII digits (`ParseCrefArity`,
  `TryParseCrefPosition`: `NumberStyles.None`, invariant culture). Each arity, and
  the sum `GetTypeArity` returns, is clamped to `MaxCrefArity` (64), so a malformed
  identifier such as ``T:Ext.A`2147483647.B`2147483647.C`1`` never overflows and
  reads `C<T65>`. Nothing in this numbering throws. A position the identifier's
  arities do not declare (```M:Ext.Outer`1.Inner`1.Go(`5,``3)```) still gets the
  numbered name of its place in the sequence (`T6, T6`), so two out-of-range
  positions may share a name; likewise, once the cap applies, a capped placeholder
  such as `T65` can repeat (`B<T65>.Go<T65, T66>(T65)`). An arity too large for an
  `int` (`` `2147483648 ``) counts as no arity. A position that is not a plain number
  that fits in an `int` (``` ``-1 ```, `` `+0 ``, `` `99999999999 ``) is not a
  position at all: it keeps its raw identifier text rather than borrowing a
  real position's name.
  `FormatCrefParameterType` maps `` `i `` to position `i` and ``` ``j ``` to
  position type arity + `j`; `FormatMemberReference` names the method's own type
  arguments from position type arity onward; `FormatCrefOperatorName` names a
  conversion target with the same mapping; and `FormatTypeArity` shows the declaring
  type's own parameters only, by their positions after its enclosing types'
  (`Inner<T2>`). The whole label thus agrees on every name:
  ``M:Ext.Outer`1.Inner`1.op_Implicit(Ext.Outer{`0}.Inner{`1})~`1`` reads
  `Inner<T2>.implicit operator T2(Outer<T1>.Inner<T2>)`,
  ```M:Ext.Outer`1.Inner`1.Map``1(``0,`1,`0)``` reads
  `Inner<T2>.Map<T3>(T3, T2, T1)`, and ```M:Ext.Box`1.Map``1(`0,``0)``` reads
  `Box<T1>.Map<T2>(T1, T2)` (it read `Box<T>.Map<T>(T, T)` before the sequence was
  shared). A label with one type parameter is unchanged (`List<T>.Add(T)`,
  `Bar.Go<T>(string, Func<T>)`). A constructed nested type in a parameter or
  conversion target, which the identifier writes with each type's own arguments
  (``Ext.Outer{`0}.Inner{`1}``, ``Ext.Outer{`0}.Plain``), is split at top-level dots
  (`SplitTopLevel` with a `.` separator) and shown from its first generic segment
  onward with every segment's arguments formatted by `FormatCrefTypeSegment`
  (`Outer<T1>.Inner<T2>`, `Outer<int>.Inner<string>`, `Outer<T>.Plain`); a type whose
  only argument list is on its last segment keeps the single-type path, including the
  `System.Nullable{X}` → `X?` rule.
- *Properties, fields, and events*: always labeled `Type.Name` with no
  parameter list, resolved or not, matching their headings. An indexer is labeled with its
  parameter types in brackets, like its heading (`DotNetEmitter.GetMemberDisplayName`): an indexer
  of the documented assembly from metadata (`CrefLinkingClass.Item[int]`, nullable annotations
  included), any other from its identifier through `FormatCrefParameters`
  (`P:Ext.Lib.Item(System.String,System.Int32[])` is `Lib.Item[string, int[]]`).
- *Scope note*: This fix intentionally stops at rendering the declaring type
  name as plain text. It does NOT attempt to turn the reference into a link to
  the member's own page — `XmlDocReader` has no access to `TypeLinkResolver` or
  any other page-routing context, so making the reference an actual
  cross-reference link would require an architectural change beyond this
  method's scope.

#### Web references (`href`)

A `<see>` or `<seealso>` with a non-blank `href` and no `cref` (a `cref` wins when both
are present, as for the compiler), and an HTML `<a>` with a non-blank `href` (handled in
`AppendElementText`), render through `FormatHrefLink` as the Markdown inline link
`[label](destination)`:

- *Label*: the element's text, escaped like a text node (`EscapeXmlText`), on one line,
  then escaped as a link label by `EscapeLinkLabel`, so the label cannot end the link early,
  hold a nested link, or escape the link's closing bracket. Without text the label is the
  trimmed URL escaped as a name (`MarkdownEscaper.EscapeCompact`).
- *Destination*: the trimmed URL with `EncodeLinkDestination` percent-encoding (as the
  `%XX` of the character) every ASCII control character and space, `(`, `)`, `<`, `>`, `\`,
  and `|`, which would end the destination, start an escape, or split a table cell. Other
  characters, including non-ASCII letters and existing `%XX` sequences, are kept.

So `<see href="https://example.com/a(b) c"/>` reads
`[https://example.com/a(b) c](https://example.com/a%28b%29%20c)` and
`<a href="https://example.com/run">the run guide</a>` reads
`[the run guide](https://example.com/run)`. An `<a>` without `href` keeps only its text.

**EscapeLinkLabel** (private static): escapes text that is already escaped for prose so it
can be the label of an inline link. A backslash escapes the next character only when it
ends an odd run of backslashes (CommonMark), so the method tracks the length of the run
before each character: a `[` or `]` after an even run (none included) gets a backslash, and
an odd run at the end of the label gets one more, so `a\` reads `[a\\](url)` instead of
`[a\](url)`, whose closing bracket would be escaped. Every other backslash is kept: a
bracket the author escaped (`\[`) stays escaped once, and the backslash `EscapeXmlText`
put before `<`, `>`, or a character reference is never doubled. It returns the same
instance when the text holds no bracket or backslash. Used by `FormatHrefLink` and by
`GetInlineReferenceText` for an explicit `<see cref>` label that becomes a link: the
escaped label goes to `TryLinkifyCref`, and when no link is made (a result equal to the
label) the unescaped prose text is returned, so unlinked output is unchanged. A cref label
built by `FormatCref` is a code span, whose content cannot end the link, and needs no
label escaping.

#### Member and type-only cref inline code span wrapping

`GetInlineReferenceText` wraps a `<see>`/`<seealso>` reference's display text
in an inline Markdown code span (via `FormatAsInlineCodeSpan`/
`AppendMarkdownCodeSpan`) when that text was derived from a `cref` attribute
and `FormatCref` reports `ShouldWrapInCodeSpan: true` for it — i.e. the cref
targets a type, or a property, field, event, or non-constructor method. This
makes a type or member reference read visually distinct from surrounding
prose, matching how `<c>` content is already rendered, and was driven by
real-world consumer reports where `Type.Member` text, and then a bare type
name, rendered indistinguishably from plain prose.
The following are deliberately left unwrapped:

- Explicit inner element text (the element supplies its own display text,
  which this method always prefers verbatim over any `cref`-formatted text).
  The explicit label is still passed to `TryLinkifyCref` alongside the
  element's own `cref` attribute — see "Cross-reference linking" below — so a
  resolvable, emitted cref with a custom label (e.g. `<see
  cref="...">the validator</see>`) still becomes a real link, just without a
  code-span wrapper around the label. A constructor cref is the one
  exception: it is never linked even with an explicit label, matching the
  next bullet.
- A constructor cref (`M:...#ctor`, or `M:...#cctor` for a static constructor) —
  `FormatMemberReference` collapses it to
  the bare type name and reports `ShouldWrapInCodeSpan: false`. The
  explicit-label branch consults this same `ShouldWrapInCodeSpan` result
  before calling `TryLinkifyCref`, so a labeled reference to a constructor
  (e.g. `<see cref="M:...#ctor">the constructor</see>`) renders its label
  unlinked too.

A cref to a C# 14 extension member names the compiler's grouping type
(`P:Ns.E.<G>$4AA5....Doubled`). When the cref resolves in the documented assembly,
`FormatCref` labels an extension property from metadata like a method, and
`FormatMemberReference` uses `DotNetEmitter.GetDocumentingType` for the type part, so the label
reads `ExtensionBlockShapes.extension(ExtensionReceiver).Doubled` and
`ExtensionBlockShapes.extension(ExtensionReceiver).Add(int)`, exactly like the member's page
heading after the class name. A cref in static-call syntax names the implementation method and
keeps that method's label (`ExtensionBlockShapes.Add(ExtensionReceiver, int)`). When the cref does
not resolve (an extension member of another assembly), `DropExtensionArtifactSegments` removes the
trailing grouping and marker segments (`DotNetExtensionBlocks.IsExtensionArtifactSegment`) from the
type part before it is formatted, after the type arity has been counted, so the label reads
`Ext.Count(int)`. The dropped segments' type parameters still occupy the first placeholder positions, so
a method (not an operator, which C# never gives type arguments) lists them before its own type
arguments, as the compiler's implementation method declares them, and every placeholder in the label
is declared in it: a cref to a method `GetOr` with one type parameter, in a block with two, reads
`Exts.GetOr<T1, T2, T3>(T1, T3)`.

#### Generic cref escaping inside a code span

`FormatTypeArity` renders a generic arity marker as angle-bracket
type-parameter placeholder notation (e.g. the one-type-parameter marker
becomes `List<T>`). The whole label chain `FormatCref` →
`FormatMemberReference` → `FormatTypeName` → `FormatTypeArity` (and the
parameter, operator, and explicit-interface helpers it calls) returns this raw,
unescaped form, because a label that `ShouldWrapInCodeSpan` marks for wrapping
is shown in a code span, whose content is rendered literally — an escaping
backslash would otherwise appear as a stray visible character (rendering as
`List\<T\>.Add()` instead of the intended `List<T>.Add()`). A caller that
writes such a label as prose escapes it once with `MarkdownEscaper.EscapeCompact`
(see *FormatCrefForCell* below).

- `GetInlineReferenceText` wraps a type or member cref's raw label in a code
  span (see "Member and type-only cref inline code span wrapping" above) when
  `ShouldWrapInCodeSpan` is `true`.
- The two results that are never wrapped are escaped where they are made:
  - `FormatMemberReference`'s constructor (`#ctor` or `#cctor`) branch escapes the raw
    type name with the shared `MarkdownEscaper.EscapeCompact` rule (see
    *MarkdownEscaper*), because a constructor cref collapses to the bare type
    name, which is written as prose: a name such as `_Builder<T>` becomes
    `\_Builder\<T\>`, not only its angle brackets escaped.
  - `FormatCref`'s fallback branch, for an unresolved (`!:`) or unknown-kind
    cref, returns the raw text escaped with `MarkdownEscaper.EscapeCompact`:
    `!:M(delegate*<int, void>)` reads `M(delegate\*\<int, void\>)` instead of
    turning the `*` into emphasis.
- This resolves the chicken-and-egg problem that `FormatCref` cannot know
  in advance whether a given `M:` cref will turn out to be a constructor
  (and thus unwrapped) until it is already inside `FormatMemberReference`.
- The explicit-label branch of `GetInlineReferenceText` calls `FormatCref`
  only for its `ShouldWrapInCodeSpan` classification and discards the label.

**FormatCrefForCell** (private static): Formats the `cref` of an exception table row as the
type cell. The cell is prose, so it escapes the raw label `FormatCref` returns once with
`MarkdownEscaper.EscapeCompact`; a constructor or unresolved cref, which `FormatCref`
already returns escaped, is used as it is. A type such as `_Fault<T>` reads `\_Fault\<T\>`.

**DedentCode** (private static): Removes common leading whitespace
indentation from raw `<code>` element content so the result renders flush-left in
a fenced Markdown code block. The minimum indentation is computed from the leading
whitespace of every non-blank line (blank lines are excluded from the calculation
to avoid artificially reducing the common prefix). That prefix is then stripped
from every line. Leading and trailing blank lines are removed from the final
result. Returns `string.Empty` for whitespace-only input so existing
`string.IsNullOrEmpty` guards remain effective.

**FormatAsInlineCodeSpan** (private static): Wraps already-formatted display
text in an inline Markdown code span via `AppendMarkdownCodeSpan`. Used by
`GetInlineReferenceText` to visually distinguish a type- or member-cref's
rendered text from surrounding prose — see "Member and type-only cref inline
code span wrapping" below.

#### Cross-reference linking (`CrefLinkContext`)

Every public rendering method (`GetSummary`, `GetSummaryMarkdown`,
`GetRemarks`, `GetParams`, `GetReturns`, `GetExampleParts` — explicitly NOT
`GetExceptions`/`GetExceptionDetails`, which are out of scope for linking)
gains a new `internal` overload accepting an additional optional, trailing,
nullable `CrefLinkContext? linkContext = null` parameter. The original public
single-argument overloads are unchanged and simply forward to the new
internal overload with `linkContext: null`, so the public API surface of
`XmlDocReader` is completely unaffected by this feature (`GetExample` has no
such overload — see its own entry above). This parameter is threaded,
unchanged, down through the entire private rendering chain:
`GetDocumentationText`/`GetSingleLineDocumentationText` →
`AppendNodeText` (both overloads) → `AppendElementText`/`AppendListText` →
`GetInlineReferenceText`, where it is finally consulted — only in the
`<see>`/`<seealso>` dispatch branch, via the new private helper
`TryLinkifyCref`.

**`CrefLinkContext`** (`internal sealed record`, in `CrefLinkContext.cs`):
Bundles everything `XmlDocReader` needs to resolve a `<see cref>`/`<seealso
cref>` reference to a real relative Markdown link instead of its default
code-span-only fallback. Fields: `CrefTargetResolver Targets` (resolves a raw
`cref` identifier to the intra-assembly symbol it names); `TypeLinkResolver
Resolver` (builds the actual Markdown link once a target has been resolved
and confirmed to be emitted); `IReadOnlyDictionary<string, string>
MemberPageIndex` (member XML-doc-ID → gradual-disclosure page key, consulted
by `TypeLinkResolver.LinkifyResolvedMember`); `Func<TypeDefinition, bool>
IsTypeEmitted` and `Func<IMemberDefinition, bool> IsMemberEmitted` (typically
bound to the active `DotNetEmitter`'s own visibility rules, so visibility
logic is never duplicated here); `string CurrentFolder` (folder path of the
Markdown file currently being rendered, used to compute the relative link
path). It deliberately carries only primitives, delegates, and
`ApiMark.DotNet`-internal peer types (`TypeLinkResolver`,
`CrefTargetResolver`) — never a `DotNetEmitter`/`DotNetAstModel` reference —
so `XmlDocReader` does not take on a hard dependency on the emitter/model
layer merely to support cref linking.

**Display-only context**: When a caller passes no `CrefLinkContext`, every
rendering method substitutes `_displayContext` (when the reader was built with
a `CrefTargetResolver`). Tracing `TryLinkifyCref` with it: the emitted checks
always fail, a cref of the documented assembly returns the code span through
`DeclaresCrefType`, and `TypeLinkResolver.TryLinkifyExternalCref` returns
`null` because links are disabled. The only effect is therefore the resolved
method label described under `FormatMemberReference`; this is how single-file
output gets the same label text as gradual-disclosure output without ever
containing a link. `GetExceptionDetails` uses it for its descriptions and
exception type text too, which stay link-free as before.

**TryLinkifyCref** (private static): Attempts to resolve a `cref` string
against `linkContext` and, on success, returns the already code-span-wrapped
display text wrapped in a real Markdown link, with the code span as the
link's label; otherwise returns the code-span text unchanged.

- *Parameters*: `string cref` — the raw `cref` attribute value, including its
  kind prefix; `string codeSpanText` — the already backtick-wrapped display
  text (produced by `FormatAsInlineCodeSpan` from `FormatCref`'s result) to
  use as the link label when linking; `CrefLinkContext? linkContext`.
- *Algorithm*: Returns `codeSpanText` unchanged immediately when `linkContext`
  is `null` (a reader built without a `CrefTargetResolver` whose caller passes
  no context). Otherwise tries
  `linkContext.Targets.TryResolveType` first; if it succeeds AND
  `linkContext.IsTypeEmitted(type)` is `true`, returns
  `linkContext.Resolver.LinkifyResolvedType(type, codeSpanText,
  linkContext.CurrentFolder)`. Otherwise tries
  `linkContext.Targets.TryResolveMember`; if it succeeds AND
  `linkContext.IsMemberEmitted(member)` is `true`, returns
  `linkContext.Resolver.LinkifyResolvedMember(member, codeSpanText,
  linkContext.CurrentFolder, linkContext.MemberPageIndex)`. Falls back to
  `codeSpanText` unchanged in every other case — external type, filtered-out
  member, or malformed/unresolvable cref — identical to today's rendering.
- *Call site*: `GetInlineReferenceText` has two call sites for
  `TryLinkifyCref`, both only reached when a `cref` attribute is present:
  - The explicit-label branch (element has its own display text) calls
    `FormatCref` first purely to read its `ShouldWrapInCodeSpan`
    classification (discarding the formatted text, since the explicit label
    is always used), and only calls `TryLinkifyCref` — with that explicit
    text, unwrapped, as the label — when it is `true`. A successful link
    renders as `[the validator](path.md)`, preserving the author's chosen
    wording rather than substituting the formatted `cref` text. A labeled
    constructor cref (`ShouldWrapInCodeSpan: false`) is never linked,
    matching the no-explicit-text branch's precedent below.
  - The no-explicit-text branch calls `TryLinkifyCref` only when `FormatCref`
    already reported `ShouldWrapInCodeSpan: true` (i.e. the exact same subset
    of crefs that were already eligible for code-span wrapping before this
    feature existed — constructor crefs are excluded by construction, since
    they report `ShouldWrapInCodeSpan: false` and short-circuit before
    `TryLinkifyCref` is ever called). The code span is built first via
    `FormatAsInlineCodeSpan`, and that code-span string is then passed into
    `TryLinkifyCref` as the link's label, so a successful link renders as
    ``[`Type.Member`](path.md)`` — the code span nested inside the link's
    label.
  - In both cases, an unresolved cref falls back to the label unchanged
    (plain explicit text, or `` `Type.Member` ``), exactly as it did before
    this feature existed. The nesting is deliberately
    link-outside/code-span-inside rather than the reverse: Markdown code-span content is rendered
    literally, so a link placed inside a code span would show as inert
    `[...](...)` text rather than a clickable link.

`HasInheritDoc(memberId)` reports whether the member's own entry has an `<inheritdoc>` child.
`GetEffectiveSummary` and `GetEffectiveSummaryMarkdown` return "Inherits documentation from base member."
when the summary is empty and `HasInheritDoc` is true; `GetSummary` itself is unchanged. An external-assembly
`cref` that is not resolved locally falls back to `TypeLinkResolver.TryLinkifyExternalCref` before the
plain code span. A `cref` that `CrefTargetResolver.DeclaresCrefType` reports as belonging to the documented
assembly (a type of it, or a member of one of its types, whether or not that member is indexed or emitted) is
never passed to `TryLinkifyExternalCref`: it stays a plain code span, because a mapped assembly's namespaces
may be a prefix of the documented assembly's own.

#### Doc prose escaping (no headings, literal XML-escaped characters)

Doc text is Markdown, with two exceptions that make it show what the author wrote and keep it from
adding a heading to the page it is written on:

- *Heading syntax*: `GetDocumentationText` (summary, remarks, returns), `GetSingleLineDocumentationText`
  (single-line summary, parameter, type-parameter, and exception text), and the prose parts of
  `BuildMixedExampleParts` pass their normalized text through `MarkdownEscaper.EscapeHeadingSyntax`
  (see *MarkdownEscaper*), so an ATX heading line (`# Usage`, `- ## Step`) or a `---`/`===` line under
  text gets a backslash and renders as paragraph text. The call is made before
  `RestoreCodeBlockPlaceholders`, while every fenced block and protected code span is still a
  single-line placeholder token, so code can never be touched; a Markdown fence typed in the prose
  itself is honored by `EscapeHeadingSyntax`'s own fence tracking. A single line can only open an ATX
  heading, so for single-line text only that rule can fire.
- *XML-escaped characters* (`EscapeXmlText`): an XML documentation file can hold `<` and `&` in text
  only as `&lt;` and `&amp;`, so each one the parser returns is a literal character the author wrote.
  Every XML text node (`AppendNodeText`) and every explicit `<see>`/`<seealso>` label
  (`GetInlineReferenceText`) gets a backslash before each `<` and `>` and before each `&` that starts a
  character reference (`StartsCharacterReference`: `&` then an ASCII letter and up to 31 more letters
  or digits, `#` and 1 to 7 digits, or `#x` and 1 to 6 hex digits, then `;`). So `List&lt;T&gt;` renders
  as `List<T>` instead of being dropped as an HTML tag, `&lt;h2&gt;Raw&lt;/h2&gt;` cannot become a raw
  HTML heading, and `&amp;amp;` renders as `&amp;`, while `A & B` and `&&` stay as written. Code is never
  escaped: `<c>`, `<code>`, `<paramref>`, and `langword` text is read from the element value, and cref
  labels are built from identifiers (escaped once with `EscapeCompact` where written as prose), so none
  passes through `EscapeXmlText`.

An XML element such as `<h2>` is not a known doc tag and keeps only its text (the default case of
`AppendElementText`), so it creates no heading either. Escaping was chosen over registering prose
headings with the page's anchor allocator; see *MarkdownEscaper* for the rationale. The invariant this
gives the emitters: no doc text the reader returns renders a heading, so every heading of a page is
one the emitter wrote and counted.

#### Emphasis and code-block language

`b`/`strong` render as `**…**` and `i`/`em` as `*…*` (`AppendEmphasisElementText`). Leading and trailing
whitespace moves outside the markers; markers are omitted for empty content, nesting inside the same
emphasis family, content spanning a paragraph break or containing a code-block placeholder, and content
starting or ending with `*`. Content wrapped in exactly the other family (`<b><i>x</i></b>`) is still
wrapped, preserving both styles as `***x***`.

Fenced blocks from `<code>` (`AppendCodeElementText`) carry an info string produced by `GetCodeLanguage`,
the same sanitizer used for `<example>`: the `lang` attribute, or `language` as an alias, restricted to
letters, digits, and `+#-_`; otherwise `csharp`.

### Error Handling

`XmlDocReader` throws `FileNotFoundException` when the XML documentation file
does not exist. Missing member entries return `null` or an empty collection
rather than throwing. Duplicate member IDs in the XML file are silently handled
by the first-wins policy. Cyclic `<inheritdoc />` chains are detected and
resolved to `null` or empty without throwing. Missing `cref` targets or absent
chain entries degrade gracefully to `null` or empty. A member ID absent from
both the local index and the external member lookup delegate (when configured)
degrades to `null`/empty identically to a purely local miss.

### Dependencies

- **System.Xml.Linq** — used to parse and navigate the XML documentation file.
- **System.Xml.XPath** — used to evaluate the `path` XPath attribute in
  `<inheritdoc path="..." />` elements.
- **CrefTargetResolver** / **TypeLinkResolver** — consulted (via
  `CrefLinkContext`, an optional parameter) by `TryLinkifyCref` to resolve and
  render `<see cref>`/`<seealso cref>` references as real Markdown links when
  possible — see "Cross-reference linking (CrefLinkContext)" above. Both
  dependencies are optional at the type level: `XmlDocReader` compiles and
  behaves identically when every caller omits `linkContext` (passing
  `null`) and no resolver is given to the constructor, so these are not hard
  dependencies. The resolver also feeds the resolved method label through the
  display-only context.
- **DotNetEmitter** (static display helpers only) — `BuildTypeDisplayName` and `BuildMethodDisplayName` build the
  resolved method label, so a cref label and the heading it points at share one
  formatter; `GetOperatorSymbol` and `GetConversionOperatorKeywords` name an unresolved operator cref. These are pure
  static functions, the same pattern `CrefTargetResolver` already follows with `BuildMemberId`; no emitter or model
  instance is referenced.
- **Mono.Cecil** — the `MethodDefinition` a resolved cref names is read for its
  declaring type, type parameters, and parameters.
- **MarkdownEscaper** (ApiMarkCore) — `EscapeCompact` escapes cref labels written as prose, and
  `EscapeHeadingSyntax` escapes the heading syntax of rendered doc text (see "Doc prose escaping").

### Callers

- **DotNetGenerator.Parse** — constructs an `XmlDocReader` through the internal
  overload from the configured `XmlDocPath`, the inheritance chain built from
  Mono.Cecil metadata, (when `DotNetGeneratorOptions.ReferencePaths` is
  non-empty) an `ExternalXmlDocResolver` instance's `TryGetMember` method as the
  external member lookup delegate, and the `CrefTargetResolver` it shares with
  `DotNetAstModel`.
- **DotNetEmitterGradualDisclosure** — calls all getter methods when writing
  member detail pages, passing a `CrefLinkContext` built from the ambient
  `DotNetAstModel`'s `CrefTargets`/`MemberPageIndex`/`Resolver` and the
  emitter's own visibility delegates, so resolvable intra-assembly crefs
  render as real links.
- **DotNetEmitterSingleFile** — calls getter methods when writing member
  sections in the single-file output, never passing a `CrefLinkContext` (all
  calls omit the parameter, defaulting it to `null`), so single-file output
  never contains a cref link; the reader's display-only context still gives a
  method cref the same label as in gradual-disclosure output.

### External Interfaces

N/A — this is an internal class with no external interfaces exposed beyond its assembly.
