## CompactHeadingMarkdownWriter

### Verification Approach

CompactHeadingMarkdownWriter is verified by unit tests in `CompactHeadingMarkdownWriterTests`.
The wrapped writer is the real `InMemoryMarkdownWriter` test double from
`ApiMark.Core.TestHelpers`, which records every call, so the tests assert exactly what the
decorator forwards and how deep headings are rewritten. Because the decorator holds the page
until it is completed, the tests complete it before asserting the recorded calls. The ids are
computed by the real `PageAnchorAllocator`, a documented dependency. The system test
`ApiMarkCore_CompactPage_HeadingsAndAnchors_AllIdsUnique` uses an independent GitHub slugger
written in the test as its oracle. No file system is used.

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
- Ids are unique on the page: each entry id is the GitHub slug of its text, numbered `-1`, `-2`
  past every heading id of the page (including later headings) and every earlier entry id, and an
  id taken by an earlier repeat is skipped.
- Every other write is forwarded unchanged, in order, and as it was when the write was made, when
  the decorator is completed; completion and disposal are passed on once, and writes after
  completion or disposal throw `ObjectDisposedException`.
- Disposal without completion, or a failed completion, publishes nothing.
- Invalid constructor and heading arguments and null write arguments throw argument exceptions.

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

**Entry before a heading with the same slug**: Verifies that an entry `baz()` written before a
later type heading `Baz` gets `baz-1`, because the renderer gives the heading `baz`. Tested by
`CompactHeadingMarkdownWriter_Complete_EntryBeforeHeadingWithSameSlug_NumbersEntryPastHeading`.

**All ids on a compact page are unique**: Verifies, against an independent slugger and renderer
numbering written in the test, that on a page whose members repeat each other and later type and
namespace names no anchor id equals a heading id or another anchor id, and each anchor id is the
slug of its entry text, possibly numbered. Tested by
`ApiMarkCore_CompactPage_HeadingsAndAnchors_AllIdsUnique`.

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
link reach the wrapped writer unchanged and in order when the decorator is completed. Tested by
`CompactHeadingMarkdownWriter_OtherWrites_ForwardToInner`.

**Tables are copied when written**: Verifies that changing the header and row arrays after
`WriteTable` and before completion does not change the table written. Tested by
`CompactHeadingMarkdownWriter_WriteTable_ArraysChangedAfterCall_WritesTableAsPassed`.

**Null write arguments**: Verifies that every null argument of the other writes throws
`ArgumentNullException` when the write is made. Tested by
`CompactHeadingMarkdownWriter_OtherWrites_NullArguments_Throw`.

**Disposal without completion**: Verifies that disposing a decorator that holds a page writes
nothing to the wrapped writer, does not complete it, and disposes it. Tested by
`CompactHeadingMarkdownWriter_Dispose_WithoutComplete_PublishesNothing`.

**Failed completion**: Verifies that a held table the wrapped writer rejects makes `Complete`
throw `ArgumentException`, that nothing is published, that later writes and completion throw
`ObjectDisposedException`, and that disposing then disposes the wrapped writer. Tested by
`CompactHeadingMarkdownWriter_Complete_InnerRejectsQueuedWrite_ThrowsAndDisposeDisposesInner`.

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
