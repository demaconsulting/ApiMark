## MarkdownText

![MarkdownText Structure](ApiMarkCoreView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

MarkdownText turns raw API text (type, member, parameter, and namespace names, and rendered
default values) into inline Markdown that renders exactly as written. API names contain
characters that Markdown reads as syntax: the `*` of a pointer type or of `operator *`, the `_`
of `__init__`, the `<` and `>` of a generic type. Unescaped, a renderer turns them into
emphasis, drops them as HTML tags, or strikes text through, so the reader sees a different name
than the API declares, and an anchor computed from the raw text no longer matches the id GitHub
gives the rendered heading.

One shared helper, rather than one escaper per emitter, keeps the rule identical in every
heading, link label, table cell, and paragraph, and is the one place to review it.

The unit also owns the GitHub heading id: `MarkdownText.BuildHeadingAnchor` computes the slug of a
heading, and **HeadingAnchorTable** (`src/ApiMark.Core/HeadingAnchorTable.cs`) numbers repeated ids
on one page as GitHub does. Every writer that links to its own headings or writes explicit anchors
next to them (`CompactHeadingMarkdownWriter`, the .NET gradual-disclosure overload and operator
pages) uses these two, so ids are computed once, in one way, and an explicit anchor can be kept from
repeating any heading id of its page.

### Data Model

**MarkdownText** (public static class): no fields and no state.

**HeadingAnchorTable** (public sealed class): one instance per page.

- `_occurrences`: `Dictionary<string, int>` (ordinal) — every id taken on the page. A base id maps
  to the number of repeats numbered from it so far; a generated id (such as `get-1`) maps to 0, so a
  later base id equal to it is numbered past it. Invariant: every id `Register` returns is distinct
  from every earlier one, except the empty id, which is never recorded.

### Key Methods

**EscapeInline(text)** (public static): returns the inline Markdown that renders as `text`.

- *Parameters*: `string text` (not null; may be empty).
- *Algorithm*: `FindBracketsToEscape` first pairs the brackets (rule 4), because whether a bracket
  needs a backslash depends on its partner; then one pass over the text copies each character,
  preceded by a backslash when it is one of those brackets or `NeedsEscape` says it would be
  syntax. The escapes are the ones needed, not every ASCII punctuation character, so the raw
  Markdown stays compact for AI readers:
  1. `\`, `` ` ``, `*`, `<`, `>`, and `~` are always escaped: they start an escape, a code span,
     emphasis, an HTML tag or autolink, or GFM strikethrough.
  2. A run of `_` is escaped (every `_` of it) unless the characters on both sides of the whole
     run are letters or digits (`IsInWordUnderscoreRun`). CommonMark never lets such a run
     open or close emphasis, so `my_field` and `a__b` stay unchanged, while `_value`,
     `__init__`, `T_`, and `<_T>` are escaped.
  3. `&` is escaped only when it starts a character reference (`StartsCharacterReference`):
     `&` followed by a name of ASCII letters and digits starting with a letter, by `#` and
     decimal digits, or by `#x` and hexadecimal digits, then by `;`. A renderer would replace
     such a sequence by the character it names, as in a string default `"&amp;"`; `operator &`
     stays unchanged.
  4. `[` and `]` are paired as nested brackets (`FindBracketsToEscape`, a stack: each `]` closes
     the latest open `[`). A bracket without a partner is escaped (`"["`, `"]"`), and both brackets
     of a pair are escaped when `(` follows its `]` (`"[a](b)"` becomes `"\[a\](b)"`), which is the
     only way an inline link or image can form, because ApiMark writes no link reference
     definitions. The brackets left unescaped are balanced and never followed by `(`, which is
     what CommonMark needs for text inside a link label: the gradual-disclosure emitter writes a
     member's display name, with its string default values, as the label of the member's link
     (`[Close(string bracket = "\]")](Close.md)`), and an unbalanced bracket would end that label
     early or start another link. API names never need this; a rendered string default value can.
- *Not escaped*: balanced brackets not followed by `(`, as in names such as `int[]`, `int[,]`,
  and `unmanaged[Cdecl]`; `|`, which `FileMarkdownWriter.WriteTable` escapes in every
  table cell (escaping it here too would leave a literal backslash in the cell) and which is
  ordinary text in headings and paragraphs; and `#`, `!`, and every other character, which form
  no inline syntax in these positions.
- *Postconditions*: the result renders as `text`, also as (part of) a link label, and differs from
  it only by added backslashes. A GitHub heading id drops every backslash and keeps letters, digits,
  `-`, and `_`, so the id of an escaped heading is the id of its raw text: escaping changes no anchor.
- *Usage rule*: apply it exactly once, to raw text. Text that is already Markdown (a link, a
  code span) would have its own syntax escaped, and text inside a code span must stay raw,
  because a backslash is literal there.

**NeedsEscape(text, index)** (private static): applies rules 1 to 3 above to one character.

**FindBracketsToEscape(text)** (private static): applies rule 4. One pass pushes the position of
each `[` on a stack and pops it at the next `]`; a `]` with an empty stack is recorded, as are
both positions of a pair whose `]` is directly followed by `(`, and every `[` still on the stack at
the end. Returns the recorded positions as a set, empty when there is no such bracket.

**IsInWordUnderscoreRun(text, index)** (private static): finds the ends of the `_` run
containing `index` and returns `true` only when a letter or digit is directly before and after
the whole run; a run at either end of the text is never in a word. The whole run is checked
because CommonMark treats a run as one delimiter.

**StartsCharacterReference(text, index)** (private static): returns `true` when the `&` at
`index` is followed by a non-empty reference body (see rule 3) and a `;`. Any reference-shaped
sequence is escaped, whether or not its name is a known entity, which is simpler and never
wrong: the backslash only makes the `&` literal.

**BuildHeadingAnchor(heading)** (public static): the GitHub base id of a heading as written to the
page — leading and trailing spaces and tabs stripped first (`TrimHeadingContent`; GitHub and pandoc
build the id from the parsed heading content, which has none, so replacing them would add a leading
or trailing hyphen); then lower-case; letters, digits, hyphens, and underscores kept; spaces turned
into hyphens; every other character, including the backslash of every Markdown escape, removed.
Pandoc produces the same ids with its `gfm_auto_identifiers` extension. Because `EscapeInline` adds
only backslashes, the id of an escaped heading equals the id of its raw text. The id is computed from
the Markdown text, so a heading containing a link or other inline markup is outside its contract; the
emitters write none in headings whose ids they compute.

**TrimHeadingContent(heading)** (internal static): removes the leading and trailing spaces and tabs,
the only characters CommonMark strips from ATX heading content. Shared with
`CompactHeadingMarkdownWriter`, which writes the stripped content as its entry text.

**HeadingAnchorTable.Register(baseAnchor)** (public): github-slugger numbering — returns `baseAnchor`
the first time, then `{base}-1`, `{base}-2`, and so on, skipping every id already taken, and records
the result. An empty base id is returned unchanged and not recorded, because no anchor is written for
it.

**HeadingAnchorTable.RegisterHeading(headingText)** (public): `Register(BuildHeadingAnchor(headingText))`
— the id GitHub gives that heading at this point of the page.

*Usage rule (headings first)*: a renderer numbers only headings, never a raw `<a id>`. A page that
writes explicit anchors registers every heading of the page first, in page order, which reproduces the
renderer's ids exactly, and then its explicit anchors, in page order. Each explicit anchor is then
numbered past every heading id, so it can never repeat one, and no heading id changes. A page without
explicit anchors simply registers its headings in page order.

### Error Handling

`EscapeInline`, `BuildHeadingAnchor`, `Register`, and `RegisterHeading` throw
`ArgumentNullException` for a null argument. No other error is possible: every input string has an
escaped form and an id.

### Dependencies

N/A - MarkdownText and HeadingAnchorTable use only the .NET base class library.

### Callers

- **DotNetEmitter** (`EscapeMarkdownHeading`) and, through it, **DotNetEmitterGradualDisclosure**,
  **DotNetEmitterSingleFile**, and **TypeLinkResolver** — every name and default value written
  into a heading, breadcrumb, link label, table cell, or paragraph.
- **XmlDocReader** — the labels of crefs written as prose rather than as code spans (a
  constructor, an unresolved `!:` cref, the type cell of an exception table).
- **CompactHeadingMarkdownWriter** — `HeadingAnchorTable` for its document-wide ids, and
  `TrimHeadingContent` for its entry text.
- **DotNetEmitterGradualDisclosure** — `HeadingAnchorTable` and `BuildHeadingAnchor` for the anchors
  of overload sections and operators.
