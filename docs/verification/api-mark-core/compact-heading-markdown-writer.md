## CompactHeadingMarkdownWriter

### Verification Approach

CompactHeadingMarkdownWriter is verified by unit tests in `CompactHeadingMarkdownWriterTests`.
The wrapped writer is the real `InMemoryMarkdownWriter` test double from
`ApiMark.Core.TestHelpers`, which records every call, so the tests assert exactly what the
decorator forwards and how deep headings are rewritten. No file system is used. The ids come from the
shared `HeadingAnchorTable` (see *MarkdownText*), which is not mocked, so the numbering scenarios below also show
that the decorator's ids did not change when it moved to the shared table.

### Test Environment

N/A - the standard .NET test runner is sufficient; the tests use only in-memory writers.

### Acceptance Criteria

- All `CompactHeadingMarkdownWriterTests` pass with zero failures.
- Headings at or above the maximum level reach the wrapped writer unchanged.
- Deeper headings become `<a id="{id}"></a>**{text}**` paragraphs, at any level including
  levels above 6, and `**{text}**` when the id is empty. Every `*` and `_` of the text that is
  not already backslash-escaped is escaped, so the text renders literally; existing escapes are
  kept, and the id is built from the unescaped text. Leading and trailing spaces and tabs are
  stripped from both the entry text and the id, and text of only spaces writes nothing.
- Ids are the GitHub ids of the headings in the default output: repeats are numbered `-1`,
  `-2`, passed-through headings count toward the numbering, and an id taken by an earlier
  repeat is skipped.
- Every other write is forwarded unchanged and in order; completion and disposal are passed on
  once, and writes after completion or disposal throw `ObjectDisposedException`.
- Invalid constructor and heading arguments throw argument exceptions.

### Test Scenarios

**Shallow headings pass through**: Verifies that an H1 and an H3 heading at the maximum level
(the boundary) are recorded as headings, unchanged. Tested by
`CompactHeadingMarkdownWriter_WriteHeading_AtOrAboveMaxLevel_PassesThrough`.

**Deep heading becomes an anchored entry**: Verifies that `set(int)` at H4 with a maximum of
H3 is written as `<a id="setint"></a>**set(int)**` and no heading. Tested by
`CompactHeadingMarkdownWriter_WriteHeading_BelowMaxLevel_WritesAnchoredBoldEntry`.

**Repeated texts are numbered like GitHub**: Verifies that three `get()` entries get the ids
`get`, `get-1`, and `get-2`. Tested by
`CompactHeadingMarkdownWriter_WriteHeading_RepeatedText_NumbersAnchorsLikeGitHub`.

**Passed-through headings count**: Verifies that a `Widget()` entry after a `Widget` type
heading gets `widget-1`. Tested by
`CompactHeadingMarkdownWriter_WriteHeading_PassThroughHeading_CountsTowardNumbering`.

**Taken generated ids are skipped**: Verifies that after `get` and `get` (`get`, `get-1`), a
heading whose own id is `get-1` gets `get-1-1`. Tested by
`CompactHeadingMarkdownWriter_WriteHeading_GeneratedIdTaken_SkipsToNextNumber`.

**Escaped generic text**: Verifies that the .NET heading
`Convert\<TOut\>(Func\<T, TOut\> map)` gets the GitHub id, with the backslashes, angle
brackets, parentheses, and comma removed and the two spaces turned into hyphens. Tested by
`CompactHeadingMarkdownWriter_WriteHeading_EscapedGenericText_BuildsGitHubId`.

**Surrounding spaces**: Verifies that `\tget()` (leading space and tab, trailing space) is
written as `<a id="get"></a>**get()**`, with no leading or trailing hyphen in the id and the
delimiters touching the text, and that a following `get()` is numbered `get-1` as its repeat.
Tested by `CompactHeadingMarkdownWriter_WriteHeading_SurroundingSpaces_StrippedFromIdAndEntry`.

**Only spaces**: Verifies that a compacted heading of only spaces writes nothing, because the
empty entry `****` would be a thematic break. Tested by
`CompactHeadingMarkdownWriter_WriteHeading_OnlySpaces_WritesNothing`.

**Case and punctuation**: Verifies that `Try-Parse Is_Valid?` gets the GitHub id
`try-parse-is_valid`: upper case folded, the question mark removed, the hyphen and underscore
kept, and the inner space turned into a hyphen. Tested by
`CompactHeadingMarkdownWriter_WriteHeading_MixedCaseAndPunctuation_BuildsGitHubId`.

**Text without id characters**: Verifies that `+=` is written as `**+=**` with no anchor.
Tested by `CompactHeadingMarkdownWriter_WriteHeading_NoIdCharacters_WritesBoldWithoutAnchor`.

**Pointer parameter**: Verifies that the C++ heading `set(const char *)` is written as
`<a id="setconst-char-"></a>**set(const char \*)**`: the asterisk is escaped so it does not end
the bold text, and the id is that of the unescaped heading. Tested by
`CompactHeadingMarkdownWriter_WriteHeading_PointerParameter_EscapesAsterisk`.

**Operator and underscore**: Verifies that `operator*(int)`, `operator*=(int)`, and
`set_value(int)` are written with `\*` and `\_` in the entry text, while their ids are built
from the unescaped text: the asterisk is dropped and the underscore kept, and the two operators
are numbered as repeats of the same id. Tested by
`CompactHeadingMarkdownWriter_WriteHeading_OperatorAndUnderscore_EscapesDelimiters`.

**Already escaped text**: Verifies that `Get\<T\>(Byte\*)`, whose brackets and asterisk are
already escaped, is written unchanged inside the delimiters, with the GitHub id of the heading.
Tested by `CompactHeadingMarkdownWriter_WriteHeading_AlreadyEscapedText_IsNotEscapedAgain`.

**Trailing backslash**: Verifies that a lone backslash at the end of the text is doubled, so it
cannot escape the closing delimiter. Tested by
`CompactHeadingMarkdownWriter_WriteHeading_TrailingBackslash_IsEscaped`.

**Level above six is compacted**: Verifies that an H7 heading with a maximum of H6 is written
as an entry without an exception. Tested by
`CompactHeadingMarkdownWriter_WriteHeading_LevelAboveSix_IsCompacted`.

**Invalid heading arguments**: Verifies that level 0, null text, and empty text throw and that
nothing is written. Tested by `CompactHeadingMarkdownWriter_WriteHeading_InvalidArguments_Throw`.

**Other writes are forwarded**: Verifies that a signature, paragraph, table, code block, and
link reach the wrapped writer unchanged and in order. Tested by
`CompactHeadingMarkdownWriter_OtherWrites_ForwardToInner`.

**Disposal**: Verifies that disposing twice disposes the wrapped writer and that later writes
throw `ObjectDisposedException`. Tested by
`CompactHeadingMarkdownWriter_Dispose_DisposesInnerAndRejectsFurtherWrites`.

**Completion**: Verifies that completing the decorator completes the wrapped writer, that later
writes and a second completion throw `ObjectDisposedException`, and that disposing afterwards does
nothing more. Tested by `CompactHeadingMarkdownWriter_Complete_CompletesInnerAndRejectsFurtherWrites`.

**Invalid constructor arguments**: Verifies that a null writer and the maximum levels -1 and 7
(just outside the 0–6 range) throw. Tested by
`CompactHeadingMarkdownWriter_Constructor_InvalidArguments_Throw`.

**Maximum-level check**: Verifies that `ValidateMaxHeadingLevel` throws
`ArgumentOutOfRangeException` for -1 and for `MaxHeadingLevelLimit + 1` (just outside each
bound), accepts 0 and `MaxHeadingLevelLimit`, and that the limit is 6. Tested by
`CompactHeadingMarkdownWriter_ValidateMaxHeadingLevel_OutOfRange_Throws`.
