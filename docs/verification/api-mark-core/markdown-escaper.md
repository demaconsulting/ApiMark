## MarkdownEscaper

### Verification Approach

MarkdownEscaper is verified by unit tests in `MarkdownEscaperTests`. The unit is a stateless
static class with no dependencies to mock; each test passes a literal name, signature, or default
value and asserts the exact escaped text or code span, for `Escape`, `EscapeCompact`, and
`CodeSpan`, or passes Markdown prose and asserts the exact result of `EscapeHeadingSyntax`. Two
system tests in the same class check the
guarantees the escaper gives the rest of ApiMark: escaping never changes a heading id (checked
with `PageAnchorAllocator.Slug`), and escaped cells written through the real
`FileMarkdownWriterFactory` into a scratch folder keep one cell per column. Property tests check the documented
invariants over generated text: each uses a fixed seed of the seeded generator `RandomText` (in
`ApiMark.Core.TestHelpers`), a fixed number of inputs, and fragment pools that hit the escaping rules, so a failure
names its seed, iteration, and input and reproduces exactly.

### Test Environment

N/A - the standard .NET test runner is sufficient; the system test writes to a scratch folder
that it deletes.

### Acceptance Criteria

- All `MarkdownEscaperTests` pass with zero failures.
- `Escape` backslash-escapes `\`, `` ` ``, `*`, `[`, `]`, `<`, `>`, `~`, `$`, `&` before an ASCII
  letter or `#`, and non-in-word `_` runs; it leaves `|`, in-word `_`, and other `&` unchanged
  and joins line-break runs into one space.
- `Escape` escapes the first `#` of a trailing `#` run that starts the text or follows a space or
  tab, and leaves every other `#` unchanged.
- `CodeSpan` escapes nothing, uses a fence longer than the longest backtick run, pads when
  required, joins line-break runs, and returns `""` for empty code.
- `EscapeCompact` leaves balanced square brackets not directly followed by `(` unchanged, escapes
  every bracket without a partner and both brackets of every pair whose `]` is followed by `(`, and
  escapes every other character exactly as `Escape` does.
- `EscapeHeadingSyntax` escapes the first `#` of every ATX heading line (also after block-quote and
  list-item markers) and the first character of every `=`/`-` underline under text, outside fenced
  code blocks; it keeps lines that cannot be headings, thematic breaks after a blank line, every
  other character and line ending, and gives the same result when applied twice.
- The slug of every escaped test heading equals the slug of its raw text, for `Escape` and
  `EscapeCompact`.
- A table row of escaped cells containing pipes is written with each pipe escaped once.
- Null input throws `ArgumentNullException`.
- Over 1,000 generated inputs each: the output of `Escape` and `EscapeCompact` is one line, every backslash in it
  escapes ASCII punctuation, removing the escapes gives the input with its line-break runs joined, and its slug equals
  the slug of that joined text; the square brackets `EscapeCompact` leaves unescaped are balanced and never followed
  by `(`; `EscapeHeadingSyntax` is idempotent, inserts at most one backslash per line (before `#`, `=`, or `-`) and
  nothing else, and returns the same instance when it inserts none.

### Test Scenarios

**Pointer operator signature**: Verifies that `int* operator*(int* a, int* b);` becomes
`int\* operator\*(int\* a, int\* b);`. Tested by
`MarkdownEscaper_Escape_PointerOperatorSignature_EscapesAsterisks`.

**Pipe operator**: Verifies that `bool operator|(flags, flags);` is unchanged. Tested by
`MarkdownEscaper_Escape_PipeOperator_LeavesPipeForTableWriter`.

**Markdown punctuation**: Verifies that backticks, brackets, angle brackets, a tilde, and a
dollar sign are escaped while parentheses, commas, and semicolons are not. Tested by
`MarkdownEscaper_Escape_MarkdownPunctuation_IsBackslashEscaped`.

**Backslash**: Verifies that `\my*name\` becomes `\\my\*name\\`. Tested by
`MarkdownEscaper_Escape_Backslash_IsDoubled`.

**In-word underscores**: Verifies that `set_value`, `std_logic_vector`, and `a__1` are
unchanged. Tested by `MarkdownEscaper_Escape_InWordUnderscore_IsKept`.

**Edge underscores**: Verifies that `_M_impl`, `__init__`, and `f(_)` are escaped at the edges
of their words only. Tested by `MarkdownEscaper_Escape_EdgeUnderscores_AreEscaped`.

**Character-reference ampersand**: Verifies that `&amp;` and `&#42;` get an escaped ampersand.
Tested by `MarkdownEscaper_Escape_AmpersandBeforeLetterOrHash_IsEscaped`.

**Reference ampersand**: Verifies that `const T &` and `operator&&(T &&)` are unchanged. Tested
by `MarkdownEscaper_Escape_ReferenceAmpersand_IsKept`.

**Line breaks in text**: Verifies that a multi-line VHDL default value is joined into one line,
with a run of spaces without a line break kept. Tested by
`MarkdownEscaper_Escape_LineBreaks_BecomeOneSpace`.

**Trailing number signs**: Verifies that `a #`, `a ##  `, a tab before `#`, `#`, and `###` get a
backslash before the first `#` of the trailing run, so a heading does not strip it as its closing
sequence. Tested by `MarkdownEscaper_Escape_TrailingHashRun_IsEscaped`.

**Number signs that cannot close a heading**: Verifies that `C#`, `a ## b`, `#define X`, and
`x#y #z` are unchanged. Tested by `MarkdownEscaper_Escape_HashThatCannotCloseHeading_IsKept`.

**Plain code span**: Verifies that `std::vector<int>` is fenced with single backticks. Tested by
`MarkdownEscaper_CodeSpan_PlainCode_UsesSingleBackticks`.

**Backticks in code**: Verifies the fence and padding for code containing a backtick, starting
with two backticks, starting and ending with a space, and of only spaces. Tested by
`MarkdownEscaper_CodeSpan_BacktickRun_UsesLongerFenceAndPadding`.

**No escaping in code spans**: Verifies that `\my*name\` and `a|b` are fenced unchanged. Tested
by `MarkdownEscaper_CodeSpan_BackslashesAndAsterisks_AreNotEscaped`.

**Line breaks in code**: Verifies that `(idle,\n    running)` becomes `` `(idle, running)` ``.
Tested by `MarkdownEscaper_CodeSpan_LineBreaks_BecomeOneSpace`.

**Empty code**: Verifies that empty code gives `""`. Tested by
`MarkdownEscaper_CodeSpan_Empty_ReturnsEmpty`.

**Null input**: Verifies that `Escape`, `EscapeCompact`, `CodeSpan`, and `EscapeHeadingSyntax` throw
`ArgumentNullException`. Tested by `MarkdownEscaper_Methods_Null_ThrowArgumentNullException`.

**Compact form keeps balanced brackets**: Verifies that `int[]`, `int[,][]`, `unmanaged[Cdecl]`,
`[[a]] (b)` (balanced, and the `(` is not directly after the `]`), and empty text are unchanged by
`EscapeCompact`. Tested by `MarkdownEscaper_EscapeCompact_BalancedBrackets_AreKept`.

**Compact form escapes unpaired brackets**: Verifies that a lone `[` and a lone `]` in a string
default (`Foo(string s = "]")`), `a]b[c` (closing before opening), the extra `[` of `[[a]`, and the
extra `]` of `[a]]` are escaped, so the text cannot end or split a link label. Tested by
`MarkdownEscaper_EscapeCompact_UnpairedBrackets_AreEscaped`.

**Compact form escapes link-shaped pairs**: Verifies that `"[a](b)"` and `![a](b)` get both brackets
of the pair escaped, that in `[[a](b)]` only the inner pair and in `[[a]](b)` only the outer pair is
escaped, and that a trailing `[` after an escaped pair is escaped. Tested by
`MarkdownEscaper_EscapeCompact_LinkShapedPair_IsEscaped`.

**Compact form applies every other rule**: Verifies for text without brackets (a pointer operator
with a generic type, a backtick, tilde, and backslash, edge and in-word underscores, a dollar sign,
character-reference and plain ampersands, a pipe and a trailing `#`, `C#`, and a line break) the
exact escaped text, and that it equals the result of `Escape`. Tested by
`MarkdownEscaper_EscapeCompact_OtherCharacters_EscapedAsEscape`.

**Compact form keeps heading ids**: Verifies for .NET signatures with array brackets, string defaults
with a lone bracket and a link-shaped pair, edge underscores with a generic type, and a default with
`$`, `&amp;`, and a trailing `#` that the slug of the compact-escaped text equals the slug of the
raw text. Tested by `MarkdownEscaper_EscapeCompact_EscapedHeading_KeepsSlugOfRawText`.

**Prose heading lines**: Verifies that `# Usage`, a `## Process` line between text lines, a heading
indented by three spaces with six `#`, a tab after `#`, a lone `#`, a heading with a closing sequence,
and headings after `\r\n` and `\r` line endings get a backslash before their first `#`, with the line
endings kept. Tested by `MarkdownEscaper_EscapeHeadingSyntax_AtxHeadingLine_IsEscaped`.

**Prose setext underlines**: Verifies that `---`, a single `=`, and an indented `===` with trailing
spaces under text, an underline under a just-escaped heading, a second underline under an escaped
one, a quoted underline under quoted text, and a `---` under a list item get a backslash before their
first character. Tested by `MarkdownEscaper_EscapeHeadingSyntax_SetextUnderline_IsEscaped`.

**Headings in fenced code**: Verifies that a heading and an underline inside a backtick fence and a
heading inside an unclosed tilde fence (whose shorter closing run does not close it) are kept, and
that the heading between the two fences is escaped. Tested by
`MarkdownEscaper_EscapeHeadingSyntax_HeadingInsideFence_IsKept`.

**Headings in fenced code inside list items**: Verifies that a heading (and an underline) inside a fence that
opens right after a `-` or `1.` marker, right after a nested item's marker, on the line after a `- item` at its
content column, and on the line after a `10. item` at its content column four columns from the margin is kept,
and that the heading after the closing fence is escaped; and that an unclosed fence in a list item ends at the
first line indented less than the item's content, whose heading is escaped. Tested by
`MarkdownEscaper_EscapeHeadingSyntax_HeadingInsideListItemFence_IsKept`.

**Text that cannot be a heading**: Verifies that `#1 issue`, `#region Setup`, seven `#`, a heading
indented by four spaces or a tab, a `---` continuation line indented by four spaces, `C# and F#`,
`a = b - c`, plain prose, and empty text are returned unchanged. Tested by
`MarkdownEscaper_EscapeHeadingSyntax_HashWithoutSpaceAndIndentedCode_AreKept`.

**Headings in block quotes and list items**: Verifies that headings after `>`, `>>`, `-`, `* >`,
`1.`, and `2)` are escaped after the markers, while a heading indented five columns after a list
marker (code in the item) and `-#` (not a list item) are kept. Tested by
`MarkdownEscaper_EscapeHeadingSyntax_BlockQuoteAndListItemHeadings_AreEscaped`.

**Thematic breaks**: Verifies that `---` or `===` after a blank line, at the start of the text, after a
`***` thematic break, after a fenced code block, and after indented code is kept. Tested by
`MarkdownEscaper_EscapeHeadingSyntax_ThematicBreakAfterBlankLine_IsKept`.

**Idempotence**: Verifies that escaping prose with headings, underlines, a quoted underline, a list-item
heading, and a fenced heading a second time leaves it as the first pass did. Tested by
`MarkdownEscaper_EscapeHeadingSyntax_AppliedTwice_SameAsOnce`.

**Escaping keeps heading ids**: Verifies for C++ signatures, templates, edge underscores, VHDL
extended identifiers, and Markdown punctuation that the slug of the escaped text equals the slug
of the raw text. Tested by `ApiMarkCore_MarkdownEscaping_EscapedHeading_KeepsSlugOfRawText`.

**Pipes in table cells**: Verifies that a row holding the escaped `\a|b\` and the code span of
`a|b`, written by the file writer, is ``| \\a\|b\\ | `a\|b` |``: one cell per column. Tested by
`ApiMarkCore_MarkdownEscaping_TableThroughFileWriter_WritesOneCellPerColumn`.

**Property: inline escaping is one line and undoes to the joined text**: Verifies, over generated code-derived text, the
first properties above for `Escape`. Tested by `MarkdownEscaper_Escape_RandomText_IsSingleLineAndUnescapesToJoinedText`.

**Property: compact escaping leaves only safe brackets**: Verifies the same for `EscapeCompact`, that its unescaped
brackets are balanced and never directly followed by `(`, and that it equals `Escape` for text without square
brackets. Tested by `MarkdownEscaper_EscapeCompact_RandomText_LeavesOnlyBalancedNonLinkBrackets`.

**Property: escaping keeps the slug**: Verifies that the slugs of the outputs of `Escape` and `EscapeCompact` equal the
slug of the joined text. Tested by `MarkdownEscaper_Escape_RandomText_KeepsSlugOfJoinedText`.

**Property: heading escaping is idempotent**: Verifies over generated prose (heading-like lines, underlines, thematic
breaks, fences, list items, block quotes, indented code, and mixed line endings) that a second pass changes nothing.
Tested by `MarkdownEscaper_EscapeHeadingSyntax_RandomProse_IsIdempotent`.

**Property: heading escaping only inserts backslashes before heading markers**: Verifies over the same prose that the
output is the input with at most one backslash inserted per line, each directly before `#`, `=`, or `-`, and that an
unchanged result is the same instance. Tested by
`MarkdownEscaper_EscapeHeadingSyntax_RandomProse_OnlyInsertsBackslashBeforeHeadingMarkers`.
