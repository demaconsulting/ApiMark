## MarkdownFragment

### Verification Approach

MarkdownFragment is verified by unit tests in `MarkdownFragmentTests`. Each test parses a document and writes it into
an `InMemoryMarkdownWriter` (in `ApiMark.Core.TestHelpers`), which records every heading and paragraph call, and
asserts the recorded calls. The scanner it uses, `MarkdownEscaper.FindHeadingSyntax`, is a documented dependency in the
same assembly and is exercised through MarkdownFragment, not mocked. The anchor-collision test wraps the in-memory
writer in the real `CompactHeadingMarkdownWriter`, a documented dependency of the scenario, to observe the ids of a
page. One system-level test, `ApiMarkCore_EmbeddedMarkdown_ReadmeThroughFileWriter_NestsBelowPageHeading`, writes a
README through the real `FileMarkdownWriterFactory` into a scratch folder and compares the page text.

### Test Environment

N/A - the standard .NET test runner is sufficient; the system-level test uses a scratch folder that it deletes.

### Acceptance Criteria

- All `MarkdownFragmentTests` pass with zero failures.
- The shallowest outline heading is written at the requested level and every other heading at its offset, clamped at
  level 6; `Write` returns the number of headings written.
- ATX and setext headings are recognized as CommonMark does at the top level; code blocks, raw HTML blocks, and links
  are kept unchanged; heading syntax in block quotes and list items is escaped to text.
- The byte order mark is removed, line endings become LF, blank lines around text blocks are removed, and a document
  without headings is written as one paragraph equal to its input.
- Null arguments and a level below 1 throw.

### Test Scenarios

**Relative demotion**: Verifies that `#`, `##`, `###` written at level 2 become levels 2, 3, 4 with the text between
them kept, and that a document starting at `##` with a skipped level keeps the skip. Tested by
`MarkdownFragment_Write_AtxHeadings_DemotedRelativeToTopLevel` and `MarkdownFragment_Write_ShallowestIsH2_MapsToTarget`.

**Clamping at level 6 (boundary)**: Verifies that levels 1 to 6 written at level 2 become 2, 3, 4, 5, 6, 6, and that a
target past 6 writes every heading at 6. Tested by `MarkdownFragment_Write_DeepHeadings_ClampedAtSix` and
`MarkdownFragment_Write_TopLevelPastSix_ClampedAtSix`.

**Setext headings**: Verifies that `===` is level 1 and `---` level 2, that a two-line setext heading is joined with a
space, that a trailing `#` run keeps a backslash, and that `---` after a blank line or right after an ATX heading stays
a thematic break. Tested by `MarkdownFragment_Write_SetextEqualsAndDash_BecomeLevels1And2`,
`MarkdownFragment_Write_MultiLineSetext_JoinedWithSpaces`, `MarkdownFragment_Write_SetextTextEndingWithHash_KeepsHash`,
`MarkdownFragment_Write_DashesAfterBlankLine_ThematicBreakKept`, and
`MarkdownFragment_Write_DashesAfterAtxHeading_ThematicBreakKept`.

**ATX text**: Verifies that the closing sequence is removed while `C#` and `\#` keep their `#`, and that an empty ATX
heading is dropped. Tested by `MarkdownFragment_Write_ClosingSequence_Removed` and
`MarkdownFragment_Write_EmptyAtxHeading_Dropped`.

**Code and HTML kept**: Verifies that `#` lines in backtick and tilde fences, in an unclosed fence, in a fence inside a
list item, in indented code, and inside raw HTML blocks (a `<p>` block and a comment) are copied unchanged and are not
headings. Tested by `MarkdownFragment_Write_HashLinesInBacktickAndTildeFences_Unchanged`,
`MarkdownFragment_Write_UnclosedFence_RestIsCode`, `MarkdownFragment_Write_FenceInListItem_Unchanged`,
`MarkdownFragment_Write_IndentedCode_Unchanged`, and `MarkdownFragment_Write_RawHtmlBlock_Unchanged`.

**Container headings escaped**: Verifies that a heading in a block quote, a heading in a list item, and `---` under a
list item get a backslash and stay text. Tested by
`MarkdownFragment_Write_HeadingInBlockQuoteOrListItem_EscapedToText`.

**Anchors stay unique**: Verifies that a document heading `Usage`, written through a compacting writer, keeps the id
`usage` and a later member entry `Usage` gets `usage-1`. Tested by
`MarkdownFragment_Write_WithCompactHeadingWriter_HeadingCollidingWithEntry_AnchorsUnique`.

**Text normalization**: Verifies the removal of a leading byte order mark, CRLF and lone CR becoming LF, the trimming
of blank lines around text blocks with inner blank lines kept, exact non-ASCII text, relative links and images left as
written, and that a document without headings is one paragraph equal to its input. Tested by
`MarkdownFragment_Write_LeadingBom_Removed`, `MarkdownFragment_Write_CrLfAndCr_NormalizedToLf`,
`MarkdownFragment_Write_BlankLinesAroundText_Trimmed`, `MarkdownFragment_Write_NonAscii_PreservedExactly`,
`MarkdownFragment_Write_RelativeLinksAndImages_LeftAsWritten`, and
`MarkdownFragment_Write_NoHeadings_SingleParagraphIdenticalToInput`.

**Heading count**: Verifies that `Write` returns the number of ATX and setext headings written. Tested by
`MarkdownFragment_Write_ReturnsHeadingCount`.

**Large document**: Verifies that a 10,000-line document with 2,500 headings is written completely and in order.
Tested by `MarkdownFragment_Write_LargeText_10000Lines_AllHeadingsAndTextWritten`.

**Empty documents (boundary)**: Verifies that an empty document, white space, blank lines, a lone byte order mark, and
headings without text are empty and write nothing. Tested by `MarkdownFragment_Parse_EmptyOrWhitespace_IsEmpty`.

**Invalid arguments (error path)**: Verifies that a null document, a null writer, and level 0 throw. Tested by
`MarkdownFragment_Parse_Null_Throws`, `MarkdownFragment_Write_NullWriter_Throws`, and
`MarkdownFragment_Write_TopLevelBelowOne_Throws`.

**README through the file writer (system)**: Verifies that a README with a byte order mark, CRLF, and a fenced `#`
comment, written below a page title through the file writer, gives the exact page text with one `#` heading. Tested by
`ApiMarkCore_EmbeddedMarkdown_ReadmeThroughFileWriter_NestsBelowPageHeading`.

**Summary is the first prose paragraph**: Verifies that `Summary` is the first paragraph after the headings with its
lines trimmed and joined by single spaces and its inline Markdown kept; that fenced code (with a heading-like line
inside), tilde fences, indented code, a table, and an HTML block before it are skipped; that a paragraph ends at an
opening fence right after it; that a thematic break (`***`, `___`, `- - -`, `---` after a heading, or an indented
`* * * *`) before it is skipped and one right after a paragraph ends it; that YAML front matter of a `key: value` line
before it is not the summary; that a document with no prose (empty, only a heading, only code and a table, an
unclosed fence, or only thematic breaks) has no summary (boundary); and that non-ASCII text survives a byte order mark
and CRLF line endings. These scenarios are tested by `MarkdownFragment_Summary_FirstProseParagraph_OnOneLine`,
`MarkdownFragment_Summary_SkipsFencesIndentedCodeTablesAndHtml`,
`MarkdownFragment_Summary_ParagraphFollowedByFence_EndsAtFence`,
`MarkdownFragment_Summary_ThematicBreakBeforeProse_Skipped`,
`MarkdownFragment_Summary_ParagraphFollowedByThematicBreak_EndsAtBreak`,
`MarkdownFragment_Summary_FrontMatterBeforeProse_Skipped`, `MarkdownFragment_Summary_NoProse_ReturnsNull`, and
`MarkdownFragment_Summary_NonAsciiWithBomAndCrLf_Preserved`.
