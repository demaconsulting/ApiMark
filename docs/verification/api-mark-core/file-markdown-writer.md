## FileMarkdownWriter

### Verification Approach

`FileMarkdownWriter` is `internal sealed` and is exercised through
`FileMarkdownWriterFactory` in `test/ApiMark.Core.Tests/FileMarkdownWriterTests.cs`
and `test/ApiMark.Core.Tests/IMarkdownWriterTests.cs`. Tests create a FileScope scratch
folder, write content through the factory, then read the resulting file and assert
on its contents. Publishing is verified by confirming that the page appears only when
`Complete()` is called, with all of its content, and that the file handle is released; that a
writer disposed without `Complete()` publishes nothing; and that a refused commit surfaces its
own error and leaves the earlier page.

### Test Environment

N/A - standard .NET test runner is sufficient. Tests use isolated scratch folders
and clean up in `IDisposable.Dispose` to prevent test pollution.

### Acceptance Criteria

- All `FileMarkdownWriterTests` and relevant `IMarkdownWriterTests` test cases pass with
  zero failures.
- `WriteHeading` at level 1 produces `# {text}` and at level 3 produces `### {text}`.
- Every line of a page ends with `\n` on every operating system; a `\r\n` or lone `\r` in a
  heading, paragraph, code block, table cell, or link becomes `\n`.
- Blocks are separated by exactly one blank line; a page with content ends with exactly one
  `\n` (after a paragraph or a closing code fence alike); a page without content is empty.
- An empty or white-space table cell, in the header or a data row, is written as `| |`.
- `WriteHeading` throws `ArgumentOutOfRangeException` for level 0 and level 7.
- All write methods throw `ObjectDisposedException` when called after `Dispose` or `Complete`.
- `WriteSignature` produces a fenced code block with the supplied language tag and code;
  throws `ArgumentNullException` for null language or code.
- `WriteParagraph` writes the supplied text to the file; throws `ArgumentNullException`
  for null text.
- `WriteTable` produces a pipe-delimited GFM table with a header row, separator row, and
  data rows; pipe characters in cell values are escaped as `\|`; throws
  `ArgumentNullException` for null headers or null rows; throws `ArgumentException` for
  an empty headers array, any null element in the headers array, any null row element in the
  rows sequence, any null cell element within a row, or any row whose column count differs
  from the header count.
- `WriteCodeBlock` produces a fenced code block equivalent to `WriteSignature`; throws
  `ArgumentNullException` for null language or code.
- `WriteLink` writes an inline Markdown link `[text](path)`; throws `ArgumentNullException`
  for null text or null relativePath; throws `ArgumentException` for empty text.
- `WriteHeading` throws `ArgumentException` for empty text in addition to
  `ArgumentOutOfRangeException` for out-of-range levels.
- After `Complete` is called the file handle is released and the file content is
  accessible to other readers.
- A writer disposed without `Complete`, also while an exception unwinds, leaves an earlier page
  byte for byte, creates no new page, and leaves no temporary file.
- On Windows, a `Complete` refused for a read-only page throws `UnauthorizedAccessException`
  (not `ObjectDisposedException`), the following `Dispose` does not throw, the page keeps its
  earlier content, and no temporary file is left.

### Test Scenarios

**WriteHeading at level 1 produces single-# ATX heading**: Verifies that
`WriteHeading(1, "My Heading")` writes `# My Heading` to the file. Tested by
`FileMarkdownWriter_WriteHeading_Level1_WritesCorrectMarkdown`.

**WriteHeading at level 3 produces triple-# ATX heading**: Verifies that
`WriteHeading(3, "My Heading")` writes `### My Heading` to the file. Tested by
`FileMarkdownWriter_WriteHeading_Level3_WritesCorrectMarkdown`.

**WriteSignature produces fenced code block with language tag**: Verifies that
`WriteSignature("csharp", "public void DoWork();")` emits a fenced block opening
with ` ```csharp ` and the code on the next line. Tested by
`FileMarkdownWriter_WriteSignature_ValidArgs_WritesCodeFence`.

**WriteParagraph writes paragraph text**: Verifies that the paragraph body text appears
verbatim in the output file. Tested by
`FileMarkdownWriter_WriteParagraph_ValidText_WritesParagraphText`.

**WriteTable produces pipe-delimited GFM table**: Verifies that the header row,
separator row, and data rows are all written with correct pipe delimiters. Tested by
`FileMarkdownWriter_WriteTable_ValidArgs_WritesPipeTable`.

**WriteTable escapes pipe characters in cell values**: Verifies that a cell value
containing a literal `|` character is written as `\|` in the output, preventing
table structure breakage. Tested by `FileMarkdownWriter_WriteTable_CellWithPipe_EscapesPipe`.

**WriteCodeBlock produces fenced code block**: Verifies that `WriteCodeBlock` produces
the same fenced-block output as `WriteSignature`. Tested by
`FileMarkdownWriter_WriteCodeBlock_ValidArgs_WritesCodeFence`.

**Mixed line endings become LF**: Writes a heading, a paragraph with `\r\n` and a lone `\r`, a
signature with `\r\n` (as in a `[Flags]` line), a table cell with `\r\n`, a code block with an
empty `\r\n` line and a trailing `\r`, and a link, and compares the exact page text, which has
`\n` line endings only, the lines inside the fences kept, and one final `\n`. The expectation is
written with `\n` literals, so it does not depend on the operating system of the test run. Tested
by `FileMarkdownWriter_Complete_TextWithCrLfAndCr_WritesLfLineEndingsOnly`.

**Page ends with one line ending**: Verifies that a page ending with a paragraph is
`# Title\n\nText.\n` and a page ending with a code fence is ` ```cpp\nvoid f();\n```\n `, with no
trailing blank line. Tested by `FileMarkdownWriter_Complete_LastBlockParagraph_EndsWithOneLineEnding`
and `FileMarkdownWriter_Complete_LastBlockCodeFence_EndsWithOneLineEnding`.

**Surrounding line endings of a block**: Verifies that paragraphs ending with `\r`, `\r\n`, and
`\n\n`, and one starting with `\n`, are separated by exactly one blank line and the page ends with
one `\n`. Tested by
`FileMarkdownWriter_WriteParagraph_TextWithSurroundingLineEndings_SeparatesBlocksByOneBlankLine`.

**Page without content is empty**: Verifies that a page with no writes, and a page with only empty
paragraphs and line endings, have no bytes, and that an empty paragraph between two paragraphs adds
no blank line. Tested by `FileMarkdownWriter_Complete_NoText_WritesEmptyPage`.

**Empty table cells are compact**: Verifies that an empty header cell, an empty data cell, and a
cell of a space and a tab are each written as `| |`, while a cell with text keeps one space on each
side. Tested by `FileMarkdownWriter_WriteTable_EmptyCells_WritesSingleSpace`.

**WriteLink writes inline Markdown link**: Verifies that `WriteLink("Back to Index", "../api.md")`
produces `[Back to Index](../api.md)` in the file. Tested by
`FileMarkdownWriter_WriteLink_ValidArgs_WritesMarkdownLink`.

**Complete publishes content and releases file handle**: Verifies that the page does not exist
before `Complete()` is called (the content goes to a temporary file), and that after `Complete()`
the file is non-empty and can be opened with exclusive read access by another caller,
confirming that the content was published in one step and the handle was released. Tested by
`FileMarkdownWriter_Complete_AfterWrite_PublishesAndClosesFile`.

**Complete releases the writer**: Verifies that after `Complete()` a write and a second
`Complete()` throw `ObjectDisposedException`, and that the following `Dispose()` keeps the
published page. Tested by `FileMarkdownWriter_Complete_Called_ReleasesWriter`.

**Dispose without Complete discards the page**: Verifies that writers disposed without
`Complete()` leave an earlier page byte for byte, create no new page, and leave no temporary
file in the folder. Tested by `FileMarkdownWriter_Dispose_WithoutComplete_DiscardsPage`, and,
for a writer disposed while an exception unwinds out of its `using` block, by
`FileMarkdownWriterFactory_CreateMarkdown_ExceptionBeforeComplete_KeepsEarlierPage`.

**Refused commit keeps the earlier page**: On Windows, verifies that completing a page whose
existing file is read-only throws `UnauthorizedAccessException` rather than an
`ObjectDisposedException` from releasing the writer, that the following `Dispose()` does not
throw, that the page keeps its earlier content, that no temporary file is left, and that the
page is not reported as published. Tested by
`FileMarkdownWriter_Complete_ReadOnlyPage_ThrowsAndKeepsEarlierPage`.

**Folder at the page path is kept**: On every platform, verifies that completing a page whose path has become a real
folder after the writer was created throws `IOException` or `UnauthorizedAccessException`, that the folder and its file
are kept (it is not a link, so it is never replaced), that no temporary file is left, and that the page is not reported
as published. Tested by `FileMarkdownWriter_Complete_FolderAtPagePath_ThrowsAndLeavesNoTemporaryFile`.

**WriteHeading rejects level below 1**: Verifies that `WriteHeading(0, ...)` throws
`ArgumentOutOfRangeException`, enforcing the CommonMark lower bound. Tested by
`FileMarkdownWriter_WriteHeading_ZeroLevel_ThrowsArgumentOutOfRangeException`.

**WriteHeading rejects level above 6**: Verifies that `WriteHeading(7, ...)` throws
`ArgumentOutOfRangeException`, enforcing the CommonMark upper bound. Tested by
`FileMarkdownWriter_WriteHeading_SevenLevel_ThrowsArgumentOutOfRangeException`.

**Any write method after Dispose throws ObjectDisposedException**: Verifies that every
write method throws `ObjectDisposedException` when called after `Dispose`, confirming that
the disposed guard is applied uniformly across the entire writer API. Tested by:
`FileMarkdownWriter_WriteHeading_AfterDispose_ThrowsObjectDisposedException`,
`FileMarkdownWriter_WriteSignature_AfterDispose_ThrowsObjectDisposedException`,
`FileMarkdownWriter_WriteParagraph_AfterDispose_ThrowsObjectDisposedException`,
`FileMarkdownWriter_WriteTable_AfterDispose_ThrowsObjectDisposedException`,
`FileMarkdownWriter_WriteCodeBlock_AfterDispose_ThrowsObjectDisposedException`,
`FileMarkdownWriter_WriteLink_AfterDispose_ThrowsObjectDisposedException`.

**WriteSignature rejects null language**: Verifies that `WriteSignature(null!, ...)` throws
`ArgumentNullException`. Tested by
`FileMarkdownWriter_WriteSignature_NullLanguage_ThrowsArgumentNullException`.

**WriteSignature rejects null code**: Verifies that `WriteSignature("csharp", null!)` throws
`ArgumentNullException`. Tested by
`FileMarkdownWriter_WriteSignature_NullCode_ThrowsArgumentNullException`.

**WriteParagraph rejects null text**: Verifies that `WriteParagraph(null!)` throws
`ArgumentNullException`. Tested by
`FileMarkdownWriter_WriteParagraph_NullText_ThrowsArgumentNullException`.

**WriteTable rejects null headers**: Verifies that `WriteTable(null!, ...)` throws
`ArgumentNullException`. Tested by
`FileMarkdownWriter_WriteTable_NullHeaders_ThrowsArgumentNullException`.

**WriteTable rejects null rows**: Verifies that `WriteTable([], null!)` throws
`ArgumentNullException`, enforcing the null contract on the rows parameter. Tested by
`FileMarkdownWriter_WriteTable_NullRows_ThrowsArgumentNullException`.

**WriteCodeBlock rejects null language**: Verifies that `WriteCodeBlock(null!, ...)` throws
`ArgumentNullException`. Tested by
`FileMarkdownWriter_WriteCodeBlock_NullLanguage_ThrowsArgumentNullException`.

**WriteCodeBlock rejects null code**: Verifies that `WriteCodeBlock("csharp", null!)` throws
`ArgumentNullException`. Tested by
`FileMarkdownWriter_WriteCodeBlock_NullCode_ThrowsArgumentNullException`.

**WriteLink rejects null text**: Verifies that `WriteLink(null!, ...)` throws
`ArgumentNullException`. Tested by
`FileMarkdownWriter_WriteLink_NullText_ThrowsArgumentNullException`.

**WriteLink rejects null relativePath**: Verifies that `WriteLink("Back", null!)` throws
`ArgumentNullException`. Tested by
`FileMarkdownWriter_WriteLink_NullRelativePath_ThrowsArgumentNullException`.

**WriteTable rejects empty headers**: Verifies that `WriteTable([], [])` throws
`ArgumentException`, enforcing that a headerless table is not valid GFM syntax. Tested by
`FileMarkdownWriter_WriteTable_EmptyHeaders_ThrowsArgumentException`.

**WriteTable rejects mismatched row column count**: Verifies that calling `WriteTable`
with a row whose cell count differs from the header count throws `ArgumentException`,
preventing silent generation of a structurally malformed pipe table. Tested by
`FileMarkdownWriter_WriteTable_MismatchedRowLength_ThrowsArgumentException`.

**WriteHeading rejects empty text**: Verifies that `WriteHeading(1, "")` throws
`ArgumentException`, enforcing that a heading with no label is not valid Markdown. Tested by
`FileMarkdownWriter_WriteHeading_EmptyText_ThrowsArgumentException`.

**WriteLink rejects empty text**: Verifies that `WriteLink("", "api.md")` throws
`ArgumentException`, enforcing that a link with no visible label is not valid navigation
markup. Tested by `FileMarkdownWriter_WriteLink_EmptyText_ThrowsArgumentException`.

**WriteTable rejects null row element**: Verifies that passing a rows sequence containing
a null element (e.g. `[["a","b"], null, ["c","d"]]`) throws `ArgumentException` before
any output is written, preventing a `NullReferenceException` in rendering logic. Empty
cell content (e.g. `""`) remains valid. Tested by
`FileMarkdownWriter_WriteTable_NullRowElement_ThrowsArgumentException`.

**WriteTable rejects null header element**: Verifies that passing a headers array containing
a null element (e.g. `["Name", null, "Description"]`) throws `ArgumentException` before any
output is written, preventing a `NullReferenceException` in rendering logic. Tested by
`FileMarkdownWriter_WriteTable_NullHeaderElement_ThrowsArgumentException`.

**WriteTable rejects null cell element**: Verifies that passing a row containing a null cell
(e.g. `[["value", null]]`) throws `ArgumentException` before any output is written,
preventing a `NullReferenceException` in rendering logic. Tested by
`FileMarkdownWriter_WriteTable_NullCellElement_ThrowsArgumentException`.
