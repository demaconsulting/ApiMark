## MarkdownEscaper

### Verification Approach

MarkdownEscaper is verified by unit tests in `MarkdownEscaperTests`. The unit is a stateless
static class with no dependencies to mock; each test passes a literal name or signature and
asserts the exact escaped text or code span. Two system tests in the same class check the
guarantees the escaper gives the rest of ApiMark: escaping never changes a heading id (checked
with `PageAnchorAllocator.Slug`), and escaped cells written through the real
`FileMarkdownWriterFactory` into a scratch folder keep one cell per column.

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
- The slug of every escaped test heading equals the slug of its raw text.
- A table row of escaped cells containing pipes is written with each pipe escaped once.
- Null input throws `ArgumentNullException`.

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

**Null input**: Verifies that both methods throw `ArgumentNullException`. Tested by
`MarkdownEscaper_Methods_Null_ThrowArgumentNullException`.

**Escaping keeps heading ids**: Verifies for C++ signatures, templates, edge underscores, VHDL
extended identifiers, and Markdown punctuation that the slug of the escaped text equals the slug
of the raw text. Tested by `ApiMarkCore_MarkdownEscaping_EscapedHeading_KeepsSlugOfRawText`.

**Pipes in table cells**: Verifies that a row holding the escaped `\a|b\` and the code span of
`a|b`, written by the file writer, is ``| \\a\|b\\ | `a\|b` |``: one cell per column. Tested by
`ApiMarkCore_MarkdownEscaping_TableThroughFileWriter_WritesOneCellPerColumn`.
