## MarkdownText

### Verification Approach

MarkdownText is verified by unit tests in `MarkdownTextTests`. The unit is a pure function of its
input, so each test passes raw text and asserts the exact escaped result; nothing is mocked and
no file system is used. Its use by the .NET emitters is verified by the emitter tests named in
the ApiMarkDotNet verification documents.

### Test Environment

N/A - the standard .NET test runner is sufficient; the tests use only strings.

### Acceptance Criteria

- All `MarkdownTextTests` pass with zero failures.
- `\`, `` ` ``, `*`, `<`, `>`, and `~` are always escaped.
- A run of `_` with a letter or digit on both sides is unchanged; every other run is escaped in
  full, including a run at either end of the text.
- `&` is escaped only when it starts a named, decimal, or hexadecimal character reference. A
  bracket without a partner is escaped, and both brackets of a pair whose `]` is followed by `(`;
  balanced brackets not followed by `(`, `|`, and `&` in any other position are unchanged, and
  empty text stays empty.
- Null text throws `ArgumentNullException`.

### Test Scenarios

**Syntax characters are escaped**: Verifies that `operator *(Pair<int>*, V)` becomes
`operator \*(Pair\<int\>\*, V)`, and that a backtick, a leading `~`, and a backslash are escaped.
Tested by `MarkdownText_EscapeInline_EmphasisAndCodeDelimiters_AreEscaped`.

**In-word underscores are kept**: Verifies that `my_field`, `a__b`, `x1_2y`, and an underscore
between two non-ASCII letters are unchanged (the boundary for "letter or digit on both sides").
Tested by `MarkdownText_EscapeInline_InWordUnderscores_AreKept`.

**Word-edge underscores are escaped**: Verifies that `_value`, `__init__`, `T_`, `<_T>`, `a_ b`,
and a lone `_` have every underscore of the edge run escaped. Tested by
`MarkdownText_EscapeInline_BoundaryUnderscoreRuns_AreEscaped`.

**Harmless brackets, pipes, and ampersands are kept**: Verifies that `int[]`, `int[,][]`, `unmanaged[Cdecl]`,
`[[a]] (b)` (balanced, and the `(` is not directly after the `]`), `a|b`, `operator &(A, B)`, an `&` followed by a
space, the incomplete references `&#;`, `&#x;`, and `&name`, and empty text are unchanged. Tested by
`MarkdownText_EscapeInline_BracketsPipesAndAmpersands_AreUnchanged`.

**Link and character reference starts are escaped**: Verifies that `"[a](b)"` and `![a](b)` get both brackets of
the pair escaped (`\[a\](b)`), that in `[[a](b)]` only the inner pair and in `[[a]](b)` only the outer pair is
escaped, and that `&amp;`, `&#35;`, `&#x2A;`, and `&X9;` get `\&`. Tested by
`MarkdownText_EscapeInline_LinkAndCharacterReferenceStarts_AreEscaped`.

**Unpaired brackets are escaped**: Verifies that a lone `[` and a lone `]` in a string default, `a]b[c` (closing
before opening), the extra `[` of `[[a]` and the extra `]` of `[a]]`, and a trailing `[` after an escaped link pair
are escaped, so the text cannot end or split a link label. Tested by
`MarkdownText_EscapeInline_UnpairedBrackets_AreEscaped`.

**Null text is rejected**: Verifies that `EscapeInline(null)` throws `ArgumentNullException`.
Tested by `MarkdownText_EscapeInline_Null_ThrowsArgumentNullException`.
