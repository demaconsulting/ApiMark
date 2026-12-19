## PageAnchorAllocator

![PageAnchorAllocator Structure](ApiMarkCoreView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

PageAnchorAllocator allocates the ids of the headings and explicit anchors of one Markdown page,
so that no two of them share an id. A renderer such as GitHub (and pandoc with
`gfm_auto_identifiers`) gives every heading an id built from its rendered text and numbers a
repeated id `-1`, `-2`, and so on, but it numbers only the headings it sees: an explicit anchor
`<a id="baz"></a>` is not counted. A page that mixes headings and anchors therefore repeats an id
unless one place knows every heading of the page before it chooses the anchor ids. This class is
that place; there is one instance per page.

### Data Model

**PageAnchorAllocator** (public sealed class):

- `_occurrences`: `Dictionary<string, int>` (ordinal) — the page-wide id table. Each base id maps
  to the number of repeats seen so far; every generated id (such as `get-1`) is also registered,
  so a later heading or anchor whose own base id equals it is numbered past it. Invariant: no two
  ids returned by `AddHeading` or a non-empty `AddAnchor` are equal.
- `_anchorAdded`: `bool` — set by the first `AddAnchor`; from then on `AddHeading` throws.

### Key Methods

**Slug(text)** (public static): returns the GitHub base id of heading or anchor text.

- *Parameters*: `string text` — raw or Markdown-escaped heading or anchor text; not null.
- *Algorithm* (github-slugger, which GitHub and pandoc follow):
  1. Strip the leading and trailing spaces and tabs, which CommonMark strips from heading
     content; replacing them would add a leading or trailing hyphen the rendered id does not have.
  2. Lower-case each Unicode scalar value (`Rune.ToLowerInvariant`), except that `İ` (U+0130)
     becomes `i` followed by U+0307: JavaScript's `toLowerCase` applies this unconditional full
     mapping, which the invariant simple mapping leaves out. An exhaustive comparison of every code
     point showed no other difference apart from characters newer than the .NET Unicode data.
  3. Keep letters (L\*), marks (M\*), decimal digits (Nd), letter numbers (Nl), connector
     punctuation (Pc, including `_`), the symbols with the Unicode Alphabetic property (the
     circled, squared, negative circled, and negative squared Latin letters U+24B6–U+24E9,
     U+1F130–U+1F149, U+1F150–U+1F169, and U+1F170–U+1F189, the only Other\_Alphabetic code points
     outside the marks in the Unicode 13.0 data github-slugger is generated from), and `-`; turn
     U+0020 into `-`; remove everything else: punctuation, other symbols, other numbers, controls
     (including tab), format characters, other separators, and unassigned code points.
- *Known differences from github-slugger*, both rare in API names: a final capital sigma becomes
  `σ`, not `ς`, because JavaScript applies the context-dependent Final\_Sigma rule, which needs
  Unicode properties .NET does not expose; and characters assigned after Unicode 13.0 follow the
  .NET Unicode data, while github-slugger removes them as unassigned.
- *Postconditions*: the result contains no character that needs quoting in an HTML attribute.
  Because a Markdown backslash escape only protects ASCII punctuation, and every such character
  is either removed or kept, `Slug` of escaped text equals `Slug` of the text it renders: for
  example `Slug("\*value \<int\>")` and `Slug("*value <int>")` are both `value-int`. `Slug` is
  idempotent (`Slug(Slug(x)) == Slug(x)`): every character it keeps is already lower-case and
  kept again, so an id can be passed back as anchor text unchanged. Pure and thread-safe.

**TrimHeadingContent(heading)** (internal static): step 1 of `Slug` — removes the leading and
trailing spaces and tabs, the only characters CommonMark strips from ATX heading content; any
other whitespace is kept. `CompactHeadingMarkdownWriter` writes the result as the text of a bold
entry, so the entry text and its id are built from the same content.

**AddHeading(text)** (public): records a heading in page order and returns the id a renderer
gives it: `Slug(text)` the first time, then `{slug}-1`, `{slug}-2`, and so on, skipping any id
already taken (github-slugger numbering). An empty slug is numbered like any other (`""`, then
`-1`), as github-slugger does.

- *Preconditions*: `text` is not null; no anchor has been allocated yet.

**AddAnchor(text)** (public): returns the id for an explicit anchor: `Slug(text)` when it is free,
otherwise `{slug}-n` with the same counter, numbered past every heading id and every earlier
anchor id. When the slug is empty it returns `""` and records nothing, which tells the caller to
write no anchor.

- *Preconditions*: `text` is not null; every heading of the page has been added.

**Register(slug)** (private): the shared numbering loop of `AddHeading` and `AddAnchor`.

**IsIdRune(rune)** and **IsIdCategory(category)** (private static): the character test of step 3
of `Slug`.

Usage rule: add every heading of the page first, in page order, then allocate the anchors.
Because the headings are numbered exactly as the renderer numbers them, and the anchors are
numbered past all of them, every id on the page is unique.

GitHub's server-side numbering does not skip a literal heading id that equals a generated one
(a heading `baz-1` after two headings `baz`), while github-slugger and pandoc do. This class
follows github-slugger and pandoc; the difference only matters for headings whose own text ends
in `-{number}`.

### Error Handling

- `Slug`, `AddHeading`, and `AddAnchor` throw `ArgumentNullException` for null text.
- `AddHeading` throws `InvalidOperationException` once `AddAnchor` has been called, because a
  heading added later could receive, from the renderer, an id an anchor already holds.
- Nothing is caught or logged; both exceptions indicate a programming error in the caller.

### Dependencies

N/A - the unit uses only the .NET base class library (`System.Text.Rune` and
`System.Globalization.UnicodeCategory`).

### Callers

- **CompactHeadingMarkdownWriter** (ApiMarkCore) — adds each passed-through heading as it is
  written and allocates the anchors of its compact entries when the page is completed; strips the
  entry text with `TrimHeadingContent`.
- **DotNetEmitterGradualDisclosure** (ApiMarkDotNet) — one instance per overload page, combined
  member page, and operators page, in `BuildOverloadAnchors`, `BuildCombinedPageAnchors`, and
  `BuildOperatorAnchors`: the page's headings with `AddHeading` in page order, then, on the
  operators page, the explicit operator anchors with `AddAnchor`. The ids feed the type-page rows
  and the cref-link index before any page is written.
