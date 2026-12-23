## MarkdownEscaper

![MarkdownEscaper Structure](ApiMarkCoreView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

MarkdownEscaper makes code-derived text — names, signatures, types, identifiers, and rendered
default values — render literally in Markdown. The emitters write such text into headings, bold
entries, link text, paragraphs, and table cells. Written raw, the `*` of
`int* operator*(int* a, int* b)` starts emphasis, the `<int>` of `std::vector<int>` or `List<int>`
is swallowed as an HTML tag, the `_` of `__Reset__()` starts emphasis, and the backslashes of the
VHDL extended identifier `\my*name\` escape the next character. One shared escaper gives every
emitter the same, tested rules. `Escape`, `EscapeCompact`, and `CodeSpan` are not for doc-comment
text, which is Markdown and is written as Markdown.

Doc-comment text gets `EscapeHeadingSyntax` instead: the text stays Markdown, but every line that
would render as a heading gets a backslash and renders as paragraph text. The emitters number the
heading ids of a page from the headings they write (see *PageAnchorAllocator*), and some of those
ids feed links on other pages before the page is written; a heading inside doc prose would take an
id no allocator registered and could renumber the headings after it. Escaping was chosen over
teaching the allocator to find prose headings because it keeps ids unique by construction: the
allocator would need the exact rendered prose of every member before any page is written and a
CommonMark block parser (lists, block quotes, fences, HTML blocks), and the id of a raw HTML heading
depends on the renderer, so it could never be exact. A heading inside a member's documentation
would also add sections to the page outline ApiMark owns; the words are kept as text.

The escaper has two bracket policies. `Escape` (C++ and VHDL) escapes every square bracket.
`EscapeCompact` (.NET) applies every other rule unchanged but leaves the balanced brackets that
can neither form nor break a link unescaped: .NET array and calling-convention brackets (`int[]`,
`int[,]`, `unmanaged[Cdecl]`) appear in almost every signature, and escaping each one would only
make the raw Markdown larger for AI readers. Both share one copy loop, so they cannot drift apart
on any other character.

### Data Model

N/A - MarkdownEscaper is a stateless static class; it holds no fields.

### Key Methods

**Escape(text)** (public static): returns the text escaped for a heading, paragraph, bold entry,
link text, or table cell written through `IMarkdownWriter.WriteTable`.

- *Parameters*: `string text` — code-derived text; not null, may be empty.
- *Algorithm*:
  1. Join the text into one line (see `JoinLines`), because headings and table cells are single
     lines; this also prevents a multi-line VHDL type or default value from breaking a table row.
  2. Backslash-escape every `\`, `` ` ``, `*`, `[`, `]`, `<`, `>`, `~`, and `$`. Each can start or
     end a construct anywhere in a line: escapes, code spans, emphasis, links, raw HTML,
     strikethrough, and GitHub math.
  3. Escape `&` only before an ASCII letter or `#`, where it could start a character reference;
     `const T &` and `operator&&` stay readable.
  4. Escape a run of `_` unless both neighbors of the run are letters or digits. By the CommonMark
     flanking rules an in-word run can neither open nor close emphasis, so `set_value`,
     `std_logic_vector`, and `apimark_sample_counter` stay unchanged, while `_M_impl` and
     `__init__` are escaped at their edges.
  5. Never escape `|`. `FileMarkdownWriter.WriteTable` escapes the pipes of every cell, and outside
     a table a pipe is literal; a pipe escaped here would become `\\|` in a cell and split it.
  6. Escape the first `#` of a trailing run of `#` (followed only by spaces or tabs) that starts
     the text or follows a space or tab (see `FindClosingSequenceStart`). A heading takes such a
     run as its optional closing sequence and strips it, so `a #` would render as `a` and get the
     id `a` instead of `a-`; written `a \#`, the run is heading text. Other `#` characters, as in
     `C#` or `#define`, cannot close a heading and stay as written.
- *Postconditions*: the result renders as the input text on one line. Only ASCII punctuation is
  backslash-escaped, so `PageAnchorAllocator.Slug(Escape(x)) == PageAnchorAllocator.Slug(x)`:
  escaping never changes a heading id.

**EscapeCompact(text)** (public static): returns the text escaped as `Escape` escapes it, except
for the square brackets, for the .NET emitters.

- *Parameters*: `string text` — code-derived text; not null, may be empty.
- *Algorithm*:
  1. Join the text into one line (see `JoinLines`).
  2. Choose the square brackets to escape (see `FindBracketsToEscape`): pair the brackets as nested
     brackets with a stack (each `]` closes the latest open `[`); escape every bracket without a
     partner (`"["`, `"]"`, `a]b[c`), and both brackets of every pair whose `]` is directly followed
     by `(` (`"[a](b)"` becomes `"\[a\](b)"`), which is the only way an inline link or image can
     form, because ApiMark writes no link reference definitions.
  3. Apply steps 2 to 6 of `Escape` to every other character, unchanged (`$`, `&` before an ASCII
     letter or `#`, underscore runs, pipes, the closing `#` run).
- *Postconditions*: the result renders as the input text on one line. The brackets left unescaped
  are balanced and never followed by `(`, which is what CommonMark needs for text inside a link
  label: the .NET gradual-disclosure emitter writes a member's display name, with its string default
  values, as the label of the member's link (`[Close(string bracket = "\]")](Close.md)`), and an
  unbalanced bracket would end that label early or start another link. Only backslashes are added,
  so `PageAnchorAllocator.Slug(EscapeCompact(x)) == PageAnchorAllocator.Slug(x)`.
- *Differences from the escaping the .NET emitters used before*: `$` is escaped (GitHub math); `&`
  is escaped before any ASCII letter or `#`, not only when a complete character reference
  (`&amp;`) follows; the first `#` of a trailing closing run is escaped; and line breaks are joined.
  Each adds only a backslash or a space where a line break was, so no heading id changes.

**CodeSpan(code)** (public static): returns the code as an inline code span.

- *Parameters*: `string code` — code to show; not null, may be empty.
- *Algorithm*:
  1. Join the code into one line (see `JoinLines`). Return `""` for empty code, because an empty
     span would render as literal backticks.
  2. Build a fence one backtick longer than the longest backtick run in the code, so the code
     cannot close it.
  3. Put one space of padding on each side when the code starts or ends with a backtick (which
     would otherwise join the fence), or when it starts and ends with a space and is not all
     spaces (a renderer strips one space from each side of such content).
- *Postconditions*: nothing is backslash-escaped, because a backslash is literal in a code span.
  A `|` is left for the table writer: GitHub reads `\|` inside a code span in a table cell as a
  pipe of the content, not a cell delimiter.

**JoinLines(text)** (private static): replaces every whitespace run that contains a carriage
return or line feed with one space; other whitespace runs are kept. Text without a line break is
returned without copying.

**EscapeLine(line, bracketsToEscape)** (private static): the copy loop shared by `Escape` (every
square bracket escaped, `bracketsToEscape` null) and `EscapeCompact` (only the given bracket
positions escaped); applies steps 2 to 6 of `Escape`.

**FindBracketsToEscape(line)** (private static): step 2 of `EscapeCompact`. One pass pushes the
position of each `[` on a stack and pops it at the next `]`; a `]` with an empty stack is recorded,
as are both positions of a pair whose `]` is directly followed by `(`, and every `[` still on the
stack at the end. Returns the recorded positions as a set, empty when there is no such bracket.

**AppendUnderscoreRun(line, start, builder)** (private static): step 4 of `Escape`.

**FindClosingSequenceStart(line)** (private static): step 6 of `Escape`; returns the index of the
first `#` of the closing-sequence run, or -1 when the text has none.

**LongestBacktickRun(text)** (private static): step 2 of `CodeSpan`.

**EscapeHeadingSyntax(markdown)** (public static): returns Markdown prose with a backslash added to
every line that would render as a heading.

- *Parameters*: `string markdown` — Markdown prose on one or more lines; not null, may be empty.
- *Algorithm*: text without `#`, `=`, or `-` is returned as it is. Otherwise each line is split off
  with its line ending (`\n`, `\r\n`, or `\r`, all kept) and classified in order by
  `ScanHeadingLine`, which reads and updates a `HeadingScanState` (one per call) holding the open
  fence, whether the previous line was paragraph text, and a stack of the content columns of the
  open list items:
  1. Inside a fenced code block, the line is copied; a closing fence (at most three columns of
     indentation past the content column of the list item the fence opened in, 0 outside list items;
     a run of the opening fence character at least as long as the opening run, followed only by
     spaces or tabs) ends the block (`IsClosingFence`). A non-blank line indented less than that
     content column ends the list item and the fence with it, and is classified by the steps below.
     An unclosed fence runs to the end of the text, as in CommonMark.
  2. A blank line ends the paragraph.
  3. A non-blank line closes every open list item whose content column is past its indentation
     (`CloseListItems`; tab stops every four columns, `IndentColumns`). A line indented four or more
     columns past the content column of the innermost item still open (0 when none is) is indented
     code or a paragraph continuation; it can be neither a fence nor a heading, so it is copied and
     the paragraph state is unchanged.
  4. The list items the line opens are recorded (`TryOpenFenceInListItem`): each list-item marker
     (`FindListMarkerEnd`) pushes the content column of its item, the column of the text after the
     marker and its spaces (`ColumnAfterBlanks`), or one past the marker for an empty item or one
     whose text is indented five or more columns past it. A thematic break and a setext underline
     under paragraph text open no item. If the rest of the line opens a fence (`TryOpenFence`: at
     least three `` ` `` or `~`; a backtick fence's info string holds no backtick), a fenced code
     block starts, belonging to the innermost item; so a fence right after the markers (```` - ``` ````),
     and a fence at a nested item's content column four or more columns from the margin, open one.
  5. A line indented four or more columns from the margin (inside a list item) is never a heading;
     it is copied and the paragraph state is unchanged.
  6. Under paragraph text, a setext underline (`FindSetextUnderline`: after spaces and any `>`
     block-quote markers, a run of only `=` or only `-`, followed only by spaces or tabs) gets a
     backslash before its first character.
  7. Otherwise an ATX heading (`FindAtxHeading`: after at most three spaces and any block-quote
     markers (`>` and an optional space) and list-item markers (`-`, `+`, `*`, or one to nine
     digits with `.` or `)`, followed by a space or tab, see `FindListMarkerEnd`), one to six `#`
     followed by a space, a tab, or the end of the line) gets a backslash before its first `#`.
     Content indented four or more columns after a `>`, or five or more after a list marker, is
     indented code in the container and is kept.
  8. An escaped line is paragraph text; an unescaped line is paragraph text unless it is a thematic
     break (`IsThematicBreak`: three or more of one of `*`, `-`, `_`, with only spaces or tabs).
- *Postconditions*: no line outside a fence is an ATX heading or a setext underline under text; all
  other characters, lines, and line endings are unchanged, so the result renders with the same
  characters. The method is idempotent: an escaped line starts with `\` and matches neither rule.
  The instance passed in is returned when no line needs a backslash.
- *Deliberate simplifications*: every non-blank line that is not a fence, a thematic break, or
  indented code counts as paragraph text, including a list-item or block-quote line, so a `---`
  directly under a list item (a thematic break in CommonMark) also shows as text; a `---` after a
  blank line stays a thematic break. Fences inside block quotes are not recognized (a ```` > ``` ```` line
  and the quoted lines after it are scanned as quoted prose, so their heading syntax is escaped);
  ApiMark's prose escapes `>`, so a block quote cannot form there. Raw HTML heading tags are not
  handled here: the caller escapes `<` in text that should not hold HTML (see *XmlDocReader*). These
  choices err on the side of showing text instead of a heading. List items are tracked only as far as
  fences need: a line indented less than an open item's content column closes the item even where
  CommonMark would continue its paragraph lazily (a fence after such a line belongs to the enclosing
  item, or to none), and a heading line four or more columns from the margin inside a list item is
  kept, as a line indented that far always was.

**IndentColumns**, **ColumnAfterBlanks**, **CountBlanks**, **CountRun**, **TryOpenFence**,
**IsClosingFence**, **FindAtxHeading**, **FindListMarkerEnd**, **FindSetextUnderline**,
**IsThematicBreak** (private static): the line classifiers of `EscapeHeadingSyntax` named above;
each takes the line as a `ReadOnlySpan<char>` and is pure.

**ScanHeadingLine**, **CloseListItems**, **TryOpenFenceInListItem** (private static): the line
scan of `EscapeHeadingSyntax` (`ScanHeadingLine` returns the backslash index of a line or -1) and
its steps 3 and 4 above; each takes the call's `HeadingScanState` and updates it.

**HeadingScanState** (private nested class): the block context of one `EscapeHeadingSyntax` call —
the open fence (character, length, and the content column of its list item), the paragraph flag,
and the list-item content-column stack (allocated at the first list item). Each call creates its
own, so the method stays thread-safe.

**FindHeadingSyntax(lines)** (internal static): runs the same line scan over a whole Markdown
document for `MarkdownFragment` and returns each line with heading syntax as a
`HeadingSyntaxLine` (line index, kind, index of the first `#`, `=`, or `-`, heading level, and
the first line of a setext heading's paragraph). The kind tells the document's outline apart from
container text: an ATX heading with nothing before its `#` run but up to three spaces and outside
list items is `Atx`; an underline with nothing before it under a paragraph that was outside block
quotes and list items on every line is `SetextUnderline`; all other heading syntax is `Nested`,
at the index `EscapeHeadingSyntax` escapes. `Atx` and `SetextUnderline` end the paragraph, so a
`---` right after them stays a thematic break. In addition, raw HTML blocks outside list items
(the seven CommonMark start conditions, with their end conditions:
`TryStartTopLevelHtmlBlock` and `IsHtmlBlockEnd`, with the `RawHtmlElements` and
`BlockHtmlElements` name sets) are skipped, so their lines yield no heading. `EscapeHeadingSyntax`
itself is unchanged: its callers pass doc comments, which hold no HTML blocks.

**HeadingSyntaxKind** (internal enum) and **HeadingSyntaxLine** (internal record struct): the
result type of `FindHeadingSyntax`.

**IsTopLevelThematicBreak(line)** (internal static): whether a line outside any container block
is a thematic break: `IndentColumns` below four and `IsThematicBreak`. `MarkdownFragment` uses it
so its summary skips thematic breaks the way the scanner does; pure.

### Error Handling

- `Escape`, `EscapeCompact`, `CodeSpan`, `EscapeHeadingSyntax`, and `FindHeadingSyntax` throw
  `ArgumentNullException` for null input. Nothing else is detected; every string has an escaped
  form.

### Dependencies

N/A - the unit uses only the .NET base class library.

### Callers

- **CppEmitter**, **CppEmitterGradualDisclosure**, **CppEmitterSingleFile**, and
  **CppTypeLinkResolver** (ApiMarkCpp) — escape C++ names, signatures, and types in headings,
  link text, paragraphs, and table cells, and fence using-declarations as code spans.
- **VhdlEmitter**, **VhdlEmitterGradualDisclosure**, and **VhdlEmitterSingleFile** (ApiMarkVhdl)
  — escape VHDL names, including extended identifiers, and fence types, values, definitions, and
  file names as code spans.
- **DotNetEmitter** (ApiMarkDotNet, `EscapeMarkdownHeading`, which calls `EscapeCompact`) and,
  through it, **DotNetEmitterGradualDisclosure**, **DotNetEmitterSingleFile**, and
  **TypeLinkResolver** — escape every .NET name and default value written into a heading,
  breadcrumb, link label, table cell, or paragraph.
- **XmlDocReader** (ApiMarkDotNet) — `EscapeCompact` for the labels of crefs written as prose
  rather than as code spans (a constructor, an unresolved `!:` cref, the type cell of an exception
  table), and `EscapeHeadingSyntax` for every rendered doc-comment text (multi-line, single-line,
  and example prose), applied while code blocks and code spans are still placeholders.
- **MarkdownFragment** (ApiMarkCore) — `FindHeadingSyntax` to find the outline headings of an
  embedded Markdown document and the container heading syntax to escape.
