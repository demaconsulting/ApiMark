## MarkdownEscaper

![MarkdownEscaper Structure](ApiMarkCoreView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

MarkdownEscaper makes code-derived text — names, signatures, types, and identifiers — render
literally in Markdown. The emitters write such text into headings, bold entries, link text,
paragraphs, and table cells. Written raw, the `*` of `int* operator*(int* a, int* b)` starts
emphasis, the `<int>` of `std::vector<int>` is swallowed as an HTML tag, and the backslashes of
the VHDL extended identifier `\my*name\` escape the next character. One shared escaper gives
every emitter the same, tested rules. It is not for doc-comment text, which is Markdown and is
written as it is.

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

**AppendUnderscoreRun(line, start, builder)** (private static): step 4 of `Escape`.

**FindClosingSequenceStart(line)** (private static): step 6 of `Escape`; returns the index of the
first `#` of the closing-sequence run, or -1 when the text has none.

**LongestBacktickRun(text)** (private static): step 2 of `CodeSpan`.

### Error Handling

- `Escape` and `CodeSpan` throw `ArgumentNullException` for null input. Nothing else is
  detected; every string has an escaped form.

### Dependencies

N/A - the unit uses only the .NET base class library.

### Callers

- **CppEmitter**, **CppEmitterGradualDisclosure**, **CppEmitterSingleFile**, and
  **CppTypeLinkResolver** (ApiMarkCpp) — escape C++ names, signatures, and types in headings,
  link text, paragraphs, and table cells, and fence using-declarations as code spans.
- **VhdlEmitter**, **VhdlEmitterGradualDisclosure**, and **VhdlEmitterSingleFile** (ApiMarkVhdl)
  — escape VHDL names, including extended identifiers, and fence types, values, definitions, and
  file names as code spans.
