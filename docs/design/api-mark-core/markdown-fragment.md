## MarkdownFragment

![MarkdownFragment Structure](ApiMarkCoreView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

MarkdownFragment prepares a user-written Markdown document, such as a package README, to be embedded in a generated
page below the page's own headings. The landing text of `api.md` can be a whole document whose headings start at `#`.
Written as it is, its `#` heading would be a second page title and its sections would swallow the generated tables that
follow. MarkdownFragment finds the document's outline headings and writes them at the depth the page asks for, keeping
their relative levels, so the document nests below the page heading whatever level its headings start at. The same
processing applies to the inline `--library-description` text and to the .NET `AssemblyDescriptionAttribute`
fallback: the landing text is one concept, whatever its source. A namespace page's text read from a Markdown file
(`--namespace-doc`) is embedded the same way, and MarkdownFragment also gives that document's first prose paragraph as
the one-line description the index tables show for the namespace.

### Data Model

**MarkdownFragment** (public sealed class, immutable):

- `_blocks`: `IReadOnlyList<Block>` — the document in order, as headings and text blocks.
- `_shallowestLevel`: `int` — the smallest level among the heading blocks; 0 when there is none.
- `IsEmpty`: `bool` — true when there are no blocks: the document was empty or held only white space and headings
  without text.
- `HasHeadings`: `bool` — true when at least one heading block exists.
- `Summary`: `string?` — the first prose paragraph on one line, computed once when the fragment is built; null when
  there is none.

**Block** (private sealed record): `Level` (`int`, 1 to 6 for a heading, 0 for a text block) and `Text` (`string`,
the heading text on one line, or the text block with `\n` line endings). Invariants: a text block neither starts nor
ends with a blank line; a heading text is not empty.

### Key Methods

**Parse(markdown)** (public static): splits a document into blocks.

1. A leading byte order mark (U+FEFF) is removed; every `\r\n` and lone `\r` becomes `\n`; the text is split into
   lines.
2. The lines are scanned once by `MarkdownEscaper.FindHeadingSyntax`, the internal entry point to the CommonMark line
   scanner of `MarkdownEscaper.EscapeHeadingSyntax` (see *MarkdownEscaper*), so the two agree on what heading syntax
   is: fenced code blocks (also fences in list items, and an unclosed fence running to the end) and indented code are
   never headings. The scanner also skips raw HTML blocks by the CommonMark start and end conditions, which the doc
   comment escaper does not need. It reports each line with heading syntax as one of three kinds:
   - *Atx*: an ATX heading with nothing before its `#` run but at most three spaces, outside any list item.
   - *SetextUnderline*: an `===` (level 1) or `---` (level 2) underline under a paragraph that was outside block
     quotes and list items on every line, with the index of the paragraph's first line.
   - *Nested*: any other heading syntax (in a block quote or a list item, or an underline under a quoted or listed
     paragraph), with the index `EscapeHeadingSyntax` puts its backslash at.

   An *Atx* or *SetextUnderline* heading ends the paragraph, so a `---` right after it is a thematic break.
3. Lines are collected as text until the next outline heading. An *Atx* line becomes a heading block whose text is the
   content after the `#` run without the closing sequence (a trailing `#` run that is the whole content or follows a
   space or tab) and without the surrounding spaces and tabs; a heading with no text is dropped. A *SetextUnderline*
   takes its paragraph lines back from the collected text and becomes a heading block whose text is those lines, each
   trimmed, joined by single spaces (a trailing backslash hard break is dropped, because a one-line heading cannot hold
   it); a trailing `#` run that ATX syntax would strip gets a backslash. A *Nested* line gets its backslash and stays
   text.
4. Each run of collected lines becomes one text block without the blank lines at its start and end.

A document without outline headings is therefore one text block equal to the document with `\n` line endings and
without surrounding blank lines, so plain landing text is written exactly as before. Runs in time linear in the length
of the document; pure.

**Write(writer, topHeadingLevel)** (public): writes the blocks in order and returns the number of headings written.
A heading of level `L` is written with `IMarkdownWriter.WriteHeading` at `min(6, topHeadingLevel + L -
_shallowestLevel)`; a text block is written with `IMarkdownWriter.WriteParagraph`. A `topHeadingLevel` past 6 writes
every heading at 6.

- *Preconditions*: `writer` is not null; `topHeadingLevel` is at least 1.
- *Postconditions*: the shallowest heading is at `topHeadingLevel` (or 6); every other heading keeps its offset from
  it, clamped at 6.
- The callers pass level 2 on gradual pages (below the `#` title) and `depth + 1` in single-file output (the level of
  the namespaces, or of the VHDL Entities and Packages sections). They use the returned count to write a closing
  `## Namespaces` heading before a generated table that has no heading of its own. A namespace text is written at
  level 2 on its gradual namespace page and at `depth + 2` (the type level) below its namespace heading in a single
  file; the .NET namespace page then writes `## Namespaces` and `## Types` before its tables.

**Summary** (public property): the first prose paragraph of the text blocks, for an index table cell. The text blocks
are read in order, line by line: a blank line ends a run of lines; a fenced code block (a run of at least three
backticks or tildes after at most three spaces, up to a closing run of the same character at least as long, or to the
end) is skipped and ends a paragraph before it; a thematic break (a line of three or more of one of `*`, `-`, or `_`,
with only spaces or tabs, indented by fewer than four columns; `MarkdownEscaper.IsTopLevelThematicBreak`) is skipped
and ends a paragraph before it; a run whose first line is indented by four spaces or a tab (indented code) or starts
with `|` (a table) or `<` (raw HTML) is skipped. The first remaining run is the paragraph; its lines are trimmed and
joined by single spaces, and its inline Markdown is kept, because the table cell renders it. Headings are never part
of it, since they are separate blocks. The table writer escapes `|` in the cell. YAML front matter is not recognized:
its opening `---` is a thematic break and its closing `---` a setext underline, so front matter of `key: value` lines
without blank lines becomes a heading, not the summary.

Because the headings go through `WriteHeading`, a writer that numbers the page's heading ids sees them like every other
heading: `CompactHeadingMarkdownWriter` registers each with its `PageAnchorAllocator`, so a compact member entry whose
slug equals a landing heading is numbered past it (see *CompactHeadingMarkdownWriter*). Gradual `api.md` pages write no
links to their own headings, so a landing heading that repeats a generated heading's text is harmless there.

Links and images are written as they are. Rewriting relative links would need a full inline, reference, image, and HTML
link parser and the page-relative path of every emitter; the documentation asks for absolute URLs instead, as the
README standard already does. Raw HTML heading tags such as `<h1>` are kept as raw HTML.

Known limitation, shared with `EscapeHeadingSyntax`: fences inside block quotes are not recognized, so heading syntax
on their lines is escaped like quoted text.

### Error Handling

- `Parse` throws `ArgumentNullException` for a null document.
- `Write` throws `ArgumentNullException` for a null writer and `ArgumentOutOfRangeException` for a `topHeadingLevel`
  below 1; exceptions of the writer (such as `ObjectDisposedException`) propagate.
- Nothing is caught or logged; there is no I/O. Reading the file, and reporting a missing or invalid file, is the
  Tool's job (see *Program*).

### Dependencies

- **MarkdownEscaper** (ApiMarkCore) — the internal `FindHeadingSyntax` scanner and `IsTopLevelThematicBreak`
  classifier.
- **IMarkdownWriter** (ApiMarkCore) — the page writer the blocks are written to.

### Callers

- **DotNetEmitterGradualDisclosure** and **DotNetEmitterSingleFile** (ApiMarkDotNet) — the `api.md` landing text.
- **CppEmitterGradualDisclosure** and **CppEmitterSingleFile** (ApiMarkCpp) — the `api.md` landing text.
- **VhdlEmitterGradualDisclosure** and **VhdlEmitterSingleFile** (ApiMarkVhdl) — the `api.md` landing text.
- **DotNetGenerator** and **CppGenerator** — parse the namespace texts of their `NamespaceDocs` option; the .NET and
  C++ emitters above write them, and they and **CppEmitter** read their `Summary` for the index tables.
