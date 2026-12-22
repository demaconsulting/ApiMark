## XmlDocReader

### Verification Approach

`XmlDocReader` is unit-tested with temporary XML documentation files written by
each test's arrange step. Each test writes a minimal XML doc file containing only
the member element required for the assertion, calls the relevant getter, and then
deletes the file in a `finally` block. No mocking is required; the class has no
injectable dependencies other than the optional external member lookup delegate,
which is exercised with hand-built `XElement` instances and simple lambda
delegates (no `ExternalXmlDocResolver` instance or file I/O is required for these
tests — the delegate is the seam under test, not its typical
`ExternalXmlDocResolver`-backed implementation, which is covered separately in
`ExternalXmlDocResolverTests.cs`). Tests exercise each getter independently, plus the
constructor's file-not-found guard, and all four `<inheritdoc />` resolution
styles (bare, `cref`, `path`, and `cref + path`), including their cross-assembly
external-fallback variants.

### Test Environment

Tests require write access to the temporary file system path returned by
`Path.GetTempFileName()`. No external service or network dependency is needed. The
cross-reference linking and cref label tests also read the compiled
`ApiMark.DotNet.Fixtures` assembly (through `FixturePaths`) to build a real
`CrefTargetResolver`; `CrefSignatureClass`, `InParameterDevice`, `IInParameterHandler`,
`OperatorsStruct`, and `CheckedOperatorsStruct` provide the by-reference, nullable, `params`, generic, operator, and
checked operator methods those tests reference.

### Acceptance Criteria

- All `XmlDocReader` tests pass with zero failures.
- `XmlDocReader` constructor throws `FileNotFoundException` for a missing file.
- `GetSummary` returns trimmed single-line text and preserves inline references.
- `GetSummary` returns `null` when the member is absent.
- `GetRemarks` returns trimmed multi-line text for a present member.
- `GetRemarks` returns `null` when the member or element is absent.
- `GetExceptions` returns all `cref` values from `<exception>` elements.
- `GetExceptionDetails` returns formatted type names and descriptions; empty-cref entries are filtered.
- `GetParams` returns parameter names and descriptions in declaration order.
- `GetReturns` returns trimmed returns text.
- `GetReturns` returns `null` when the member or element is absent.
- `GetExample` returns trimmed text; `null` for whitespace-only content.
- `GetExample` returns `null` when the member or element is absent.
- `GetExampleParts` separates prose text nodes from `<code>` elements.
- `GetExampleBlocks` exposes each code block's sanitized `lang` (fallback `csharp`),
  honors `lang` for `<code>` nested in `<para>` (including when it is the only code), and gives
  prose blocks an empty language.
- `GetExampleParts` strips common leading indentation from multi-line `<code>` blocks.
- `GetExampleParts` preserves relative indentation when lines have varying indent depths.
- `GetExampleParts` preserves blank lines inside `<code>` blocks without counting them in the indent calculation.
- `GetExampleParts` applies dedent to the whole-value fallback path when no `<code>` children are present.
- `GetExampleParts` returns an empty list when the member is absent.
- `GetRemarks` renders a `<list type="bullet">` as `- item` dash lines.
- `GetRemarks` renders a `<list type="number">` as `1. item` ordered lines.
- `GetRemarks` renders a `<list type="table">` as a Markdown pipe table with a header and separator row.
- A `<list>` item with both `<term>` and `<description>` renders as `**term** — description`.
- Inline elements such as `<c>` inside a `<list>` item render via the shared inline dispatch.
- A `<list>` surrounded by prose keeps a blank-line separation so the Markdown list renders correctly.
- `<inheritdoc cref="..." />` resolves documentation from the explicitly named member.
- `<inheritdoc cref="..." />` returns `null` when the cref target is absent.
- `<inheritdoc cref="..." />` returns `null` on a cyclic chain without throwing.
- `<inheritdoc path="..." />` applies an XPath filter to the resolved source member.
- `<inheritdoc path="..." />` returns `null` when the path expression matches nothing.
- `<inheritdoc cref="..." path="..." />` selects filtered sections from an explicit target.
- Bare `<inheritdoc />` with an injected chain resolves to the base member.
- Bare `<inheritdoc />` without a chain returns `null`.
- Bare `<inheritdoc />` with a chain entry pointing to an absent member returns `null`.
- Multi-hop `cref` chains resolve transitively (A → B → C yields C's docs).
- A failed first-candidate traversal does not poison the visited set for subsequent candidates in a bare
  `<inheritdoc />` chain.
- A bare `<inheritdoc />` chain candidate absent locally resolves via an injected external member lookup delegate.
- An explicit `cref` target absent locally resolves via an injected external member lookup delegate.
- The `path` XPath filter applies identically to content resolved from the external member lookup delegate.
- A bare `<inheritdoc />` chain candidate absent both locally and externally returns `null`.
- Cycle detection catches a resolution chain that crosses the local/external boundary.
- Constructing an `XmlDocReader` without an external member lookup (the 2-arg overload) preserves the prior local-miss
  behavior exactly.
- A local member that is simply undocumented (no local entry, no `<inheritdoc />` anywhere) is never satisfied by an
  incidentally-colliding member ID in the external member lookup delegate, even when one is configured.
- `GetSummaryMarkdown` returns trimmed summary text unchanged for a member with no `<list>` content, matching
  `GetSummary`'s plain-text behavior.
- `GetSummaryMarkdown` returns `null` for a member not present in the XML doc file.
- `GetSummaryMarkdown` follows a `cref` inheritdoc reference and returns the summary from the referenced target member,
  matching `GetSummary`'s inheritdoc-resolution behavior.
- `GetSummaryMarkdown` renders a `<list type="number">` inside a `<summary>` as real multi-line ordered Markdown items,
  with trailing prose as a separate paragraph.
- `GetSummaryMarkdown` renders a `<list type="bullet">` inside a `<summary>` as real multi-line dash items.
- `GetSummaryMarkdown` renders a `<list type="table">` inside a `<summary>` as a real multi-line Markdown table.
- `GetSummary` renders a `<list type="number">` inside a `<summary>` as single-line inline numbered markers
  `(1) ... (2) ...`.
- `GetSummary` renders a `<list type="bullet">` inside a `<summary>` as single-line inline numbered markers.
- `GetSummary` renders a `<list type="table">` inside a `<summary>` as single-line inline numbered markers.
- `GetSummary` renders a `<see cref="P:...">` reference as `` `Type.Member` `` wrapped in an inline code span.
- `GetSummary` renders a `<see cref="F:...">` reference as `` `Type.Member` `` wrapped in an inline code span.
- `GetSummary` renders a `<see cref="E:...">` reference as `` `Type.Member` `` wrapped in an inline code span.
- `GetSummary` continues to render a `<see cref="M:...">` reference as `` `Type.Member` `` wrapped in an inline code
  span (regression guard; method crefs were unaffected by the P/F/E type-name fix, but are included in the new
  code-span-wrapping behavior).
- An instance (`#ctor`) or static (`#cctor`) constructor cref renders its display text unwrapped (no inline code
  span). A type-only (`T:`) cref is
  wrapped in an inline code span the same as the `P`/`F`/`E`/`M` member crefs above (see "GetSummary wraps a plain
  type-only cref in a code span" in the Test Scenarios below).
- `GetRemarks` renders a `<br/>` element as a paragraph break (a blank line) between the surrounding text.
- `GetSummary` collapses a `<br/>` element to a single space, since a blank line has no meaning in a single-line
  context.
- `GetRemarks` renders a single-line `<code>` element as an inline backtick code span.
- `GetRemarks` renders a multi-line `<code>` element as a fenced Markdown code block surrounded by blank-line
  separators.
- A fenced `<code>` block's internal whitespace (multiple consecutive spaces, tabs) survives whitespace normalization
  byte-for-byte.
- An empty or whitespace-only `<code>` element emits nothing, mirroring the existing `<c>` empty-skip guard.
- `GetSummary` flattens a multi-line `<code>` element to a single-line inline code span rather than a fenced block.
- A fenced `<code>` block whose content contains an embedded backtick run uses a longer fence so the delimiter is
  unambiguous.
- `GetRemarks` leaves at most one blank line between a `<list>` and an immediately following fenced `<code>` block.
- `GetRemarks` collapses three or more consecutive `<br/>` tags to at most one blank line.
- A multi-line `<code>` element nested inside a `<list>` item's `<description>` renders as an inline span, not a fenced
  block.
- A multi-line `<code>` element reached through `<example>` mixed-prose accumulation (nested inside a `<para>`, not a
  direct `<example>` child) renders as an inline span, not a fenced block.
- Every public `XmlDocReader` method called without a `linkContext` argument (or with `linkContext: null`) renders a
  resolvable cref code-span-only, never linked.
- A cref to a method of the documented assembly is labeled with the declaring type, a dot, and the method's own heading
  (operator and explicit interface names, real type-parameter names, and `scoped`/`out`/`ref`/`in`/`ref readonly`,
  `params`, `T?` and nullable reference parameter types; a parameterless method has no empty `()`), both with a link
  context and, for a reader built with the assembly's cref targets, without one (and then without a link). Two
  conversion operators from the same source type get different labels, and so do a checked operator and its unchecked
  counterpart (`operator checked +`, `explicit operator checked byte`).
- A cref that cannot be resolved shows a by-reference parameter as `ref T`, `System.Nullable{T}` as `T?` at any
  nesting depth, and an operator by its C# name (including the `checked` keyword, `>>>`, and the C# 14
  compound-assignment operators), a conversion operator's target type coming from its return suffix
  rather than being shown as a parameter.
- A cref that cannot be resolved and carries malformed generic arities or type-parameter positions renders without an
  exception: arities are clamped to 64, an undeclared position gets the numbered name of its place, and a position
  that is not a plain number keeps its raw text.
- A property (including indexer) cref is labeled `Type.Name` without a parameter list, resolved or not.
- A `<see cref>` to an intra-assembly type that will be emitted, rendered with a non-null `linkContext` resolving that
  type and reporting it as emitted, produces a code span nested inside a Markdown link.
- A `<see cref>` to an intra-assembly member that will be emitted, rendered with a non-null `linkContext` resolving that
  member and reporting it as emitted, produces a code span (via the member-page index) nested inside a Markdown link.
- A `<see cref>` to an external (non-indexed) type falls back to code-span-only rendering even with a non-null
  `linkContext`.
- A malformed/unresolvable `cref` string falls back to code-span-only rendering even with a non-null `linkContext`.
- A `<see cref>` to a constructor falls back to its existing unwrapped-text rendering even with a non-null `linkContext`
  — constructors are never linked.
- A `<seealso cref>` to a resolved, emitted intra-assembly type (nested inside `<remarks>`) produces a code span nested
  inside a Markdown link, confirming `<seealso>` shares the same `TryLinkifyCref` rendering path as `<see>`.
- A `<see cref>` carrying an explicit display label (e.g. `<see cref="...">custom label</see>`) that resolves to an
  emitted intra-assembly type is rendered with that label wrapped in a Markdown link, instead of being left unlinked
  merely because it has a custom label.
- A `<see cref>` into the documented assembly that is not linked locally (filtered out) stays a plain code span even
  when an external mapping's namespaces overlap the documented assembly's; tested by
  `DotNetEmitterGradualDisclosure_Emit_OwnAssemblyCref_NotEmitted_NeverLinksExternally`.
- A `<see cref>` with an explicit display label and no `linkContext`, or whose `cref` does not resolve, falls back to
  the plain label text with no link, preserving the existing fallback exactly.
- A `<see cref>` carrying an explicit display label that targets a constructor is never linked, even when the
  constructor's declaring type is a resolvable, emitted intra-assembly type — constructors are never linked regardless
  of whether the reference has an explicit label.
- A heading line or a `---`/`===` underline under text in remarks, a summary, a parameter description, or example
  prose gets a backslash and keeps its words; heading lines and angle brackets inside code are unchanged.
- XML-escaped angle brackets in text and explicit `<see>` labels, and an ampersand that would start a character
  reference, render literally (backslash-escaped); an ampersand that cannot start a reference is unchanged.
- Several `<summary>` or `<remarks>` elements of one entry are all rendered in document order, empty ones left out:
  as separate paragraphs in multi-line text and joined by a space in the single-line summary.
- Several `<returns>`, `<value>`, or `<example>` elements of one entry are all rendered in document order, empty ones
  left out: returns and value text as separate paragraphs, the raw example text joined by a blank line, and the
  structured example parts of each element one after another; none when every element is empty.
- A `<see>`/`<seealso>` with an `href` and no `cref`, and an `<a href>`, render as a Markdown link labeled with their
  text (brackets escaped) or, without text, the escaped URL; spaces, parentheses, angle brackets, backslashes, and
  pipes of the URL are percent-encoded.
- A backslash in a link label (an `href` label or a linked explicit `<see cref>` label) cannot escape the link's
  closing bracket or unescape a bracket: a trailing odd run of backslashes gets one more, a bracket after an even run
  gets one, and the author's escapes and the angle-bracket escapes are not doubled; an unlinked label is unchanged.
- `GetSeeAlso` returns the top-level `<seealso>` references in document order, rendered like inline references,
  without empty ones, and resolved through `<inheritdoc/>`; `GetValue` returns the `<value>` text the same way.
- The whitespace between two inline elements (code, references, emphasis) is kept as one space, or as a line break in
  multi-line text when it holds one, also in documentation inherited from a referenced assembly; the indentation
  between paragraphs, lists, and code blocks adds no blank line.

### Test Scenarios

**Constructor throws FileNotFoundException for a missing file**: Verifies that
constructing an `XmlDocReader` with a non-existent path throws
`FileNotFoundException`. This scenario is tested by
`XmlDocReader_Constructor_FileDoesNotExist_ThrowsFileNotFoundException`.

**GetSummary returns trimmed text for a present member**: Verifies that leading
and trailing whitespace is removed from the summary element's text. This scenario
is tested by `XmlDocReader_GetSummary_MemberPresent_ReturnsTrimmedText`.

**GetSummary preserves inline symbol references and language keywords**: Verifies
that `<see langword="..."/>`, `<paramref name="..."/>`, and `<see cref="..."/>`
elements are rendered as readable text in the summary. This scenario is tested by
`XmlDocReader_GetSummary_WithInlineReferences_PreservesReferencedNames`.

**GetSummary returns null for an absent member**: Verifies that a member not
present in the XML doc file returns `null` rather than throwing. This scenario is
tested by `XmlDocReader_GetSummary_MemberAbsent_ReturnsNull`.

**GetRemarks returns trimmed text for a present member**: Verifies that remarks
text is returned with whitespace normalized. This scenario is tested by
`XmlDocReader_GetRemarks_MemberPresent_ReturnsTrimmedText`.

**GetRemarks returns null when the member or element is absent**: Verifies that
`GetRemarks` returns `null` when the member does not exist in the XML doc file.
This scenario is tested by `XmlDocReader_GetRemarks_MemberAbsent_ReturnsNull`.

**GetExceptions returns all cref values for a present member**: Verifies that all
`<exception cref="...">` values are returned as a list. This scenario is tested by
`XmlDocReader_GetExceptions_MemberWithExceptions_ReturnsCrefValues`.

**GetExceptionDetails returns formatted types and descriptions**: Verifies that
exception type names are formatted (type-kind prefix stripped, primitive aliases
applied) and descriptions are included. This scenario is tested by
`XmlDocReader_GetExceptionDetails_MemberWithExceptions_ReturnsFormattedTypesAndDescriptions`.

**GetExceptionDetails flattens a multi-line `<code>`/`<br/>` description to a
single line**: Verifies that an exception description containing a multi-line
`<code>` element (and a `<br/>`) is rendered without any embedded literal
newline, since every caller writes the description into a raw pipe-delimited
Markdown table cell, where an embedded newline would corrupt the table. This
scenario is tested by
`XmlDocReader_GetExceptionDetails_DescriptionWithMultiLineCode_FlattensToSingleLineNoEmbeddedNewline`.

**GetParams returns names and descriptions in order**: Verifies that parameter
name and description pairs are returned in declaration order. This scenario is
tested by `XmlDocReader_GetParams_MemberWithParams_ReturnsNamesAndDescriptions`.

**GetParams flattens a multi-line `<code>`/`<br/>` description to a single
line**: Verifies that a parameter description containing a multi-line `<code>`
element (and a `<br/>`) is rendered without any embedded literal newline, for
the same table-cell-safety reason as `GetExceptionDetails`. This scenario is
tested by
`XmlDocReader_GetParams_DescriptionWithMultiLineCodeAndBr_FlattensToSingleLineNoEmbeddedNewline`.

**GetParams preserves significant whitespace inside an inline `<code>` span in
a description**: Verifies that multiple consecutive spaces and a tab inside a
single-line `<code>` element survive unchanged, proving the placeholder-token
protection mechanism (previously only exercised via `GetRemarks`'s fenced-block
path) also protects the inline-code-span path used by table-cell-bound
rendering. This scenario is tested by
`XmlDocReader_GetParams_DescriptionWithInlineCodeContainingInternalWhitespace_PreservesExactWhitespace`.

**GetReturns returns trimmed text for a present member**: Verifies that returns
text is returned with whitespace trimmed. This scenario is tested by
`XmlDocReader_GetReturns_MemberWithReturns_ReturnsTrimmedText`.

**GetReturns returns null when the member or element is absent**: Verifies that
`GetReturns` returns `null` when the member does not exist in the XML doc file.
This scenario is tested by `XmlDocReader_GetReturns_MemberAbsent_ReturnsNull`.

**GetExample returns trimmed text for a present member**: Verifies that example
text is returned with leading and trailing whitespace removed. This scenario is
tested by `XmlDocReader_GetExample_MemberWithExample_ReturnsTrimmedText`.

**GetExample returns null for whitespace-only content**: Verifies that an
`<example>` element containing only whitespace collapses to `null`. This scenario
is tested by `XmlDocReader_GetExample_WhitespaceOnly_ReturnsNull`.

**GetExample returns null when the member or element is absent**: Verifies that
`GetExample` returns `null` when the member does not exist in the XML doc file.
This scenario is tested by `XmlDocReader_GetExample_MemberAbsent_ReturnsNull`.

**GetExampleParts returns whole text as a code part when no code element exists**:
Verifies that when the `<example>` element has no `<code>` children, the entire
text is returned as a single code part. This scenario is tested by
`XmlDocReader_GetExampleParts_NoCodeElement_ReturnsWholeTextAsProsePart`.

**GetExampleParts separates prose from code elements**: Verifies that when both
text nodes and `<code>` children are present, prose and code are returned as
separate parts in order. This scenario is tested by
`XmlDocReader_GetExampleParts_WithCodeElement_SeparatesProseFromCode`.

**GetExampleParts returns empty list for an absent member**: Verifies that an
absent member identifier returns an empty list rather than throwing. This scenario
is tested by `XmlDocReader_GetExampleParts_MemberAbsent_ReturnsEmpty`.

**GetRemarks renders a bullet list as dash items**: Verifies that a
`<list type="bullet">` in `<remarks>` renders each `<item>` as a `- {item}` line.
This scenario is tested by
`XmlDocReader_GetRemarks_BulletList_RendersDashItems`.

**GetRemarks renders a numbered list as ordered items**: Verifies that a
`<list type="number">` renders each `<item>` as a `1. {item}` line. This scenario
is tested by `XmlDocReader_GetRemarks_NumberList_RendersOrderedItems`.

**GetRemarks renders a table list as a Markdown table**: Verifies that a
`<list type="table">` renders a header row from the `<listheader>`, a `| --- | --- |`
separator row, and one row per `<item>`. This scenario is tested by
`XmlDocReader_GetRemarks_TableList_RendersMarkdownTable`.

**GetRemarks renders a term/description item as a bold term with an em dash**:
Verifies that a `<list>` `<item>` carrying both `<term>` and `<description>` renders
as `**term** — description`. This scenario is tested by
`XmlDocReader_GetRemarks_ListItemWithTermAndDescription_RendersBoldTermDashDescription`.

**GetRemarks preserves inline rendering inside list items**: Verifies that a nested
`<c>` element inside a `<list>` item renders as an inline code span via the shared
dispatch. This scenario is tested by
`XmlDocReader_GetRemarks_ListItemWithInlineCode_PreservesInlineRendering`.

**GetRemarks keeps blank-line separation around a list**: Verifies that a `<list>`
surrounded by prose is separated by a blank line on each side so the Markdown list
renders correctly. This scenario is tested by
`XmlDocReader_GetRemarks_ListSurroundedByProse_KeepsBlankLineSeparation`.

**GetRemarks escapes pipe characters in table list cells**: Verifies that a
`<list type="table">` whose `<term>`/`<description>` content contains a literal pipe
character (for example a `<c>Flags.A | Flags.B</c>` code span) renders the cell with the
pipe escaped as `\|`, keeping the Markdown table row well-formed with exactly two
columns. This scenario is tested by
`XmlDocReader_GetRemarks_TableListCellWithPipe_EscapesPipe`.

**GetRemarks renders a nested list inline without broken Markdown**: Verifies that a
`<list>` nested inside an `<item>`/`<description>` degrades to readable single-line inline
text (a documented limitation, since a Markdown list item or table cell cannot contain a
block-level nested list) rather than emitting a stray newline that would break the
surrounding list item. This scenario is tested by
`XmlDocReader_GetRemarks_NestedListInsideItem_RendersInlineWithoutBrokenMarkdown`.

**GetExampleParts strips common indent from uniformly indented multi-line code**:
Verifies that when all content lines in a `<code>` block carry the same number of
leading spaces (from XML formatting), all of those spaces are stripped uniformly
so the output is flush-left. This scenario is tested by
`XmlDocReader_GetExampleParts_MultiLineCodeUniformIndent_StripsCommonIndent`.

**GetExampleParts strips common indent and preserves relative indentation in mixed-indent code**:
Verifies that when a `<code>` block contains lines with varying indentation (e.g. a
base of 8 spaces plus 4 more for inner blocks), the common 8-space prefix is stripped
and the 4-space relative indentation is preserved. This scenario is tested by
`XmlDocReader_GetExampleParts_MultiLineCodeMixedIndent_StripsCommonIndentPreservesRelative`.

**GetExampleParts single-line code has no regression**: Verifies that a single-line
`<code>` element with no leading whitespace is returned unchanged. This scenario is
tested by `XmlDocReader_GetExampleParts_SingleLineCode_NoRegression`.

**GetExampleParts preserves blank lines within code blocks**: Verifies that blank
lines inside a `<code>` block are preserved in the output and that they do not
contribute to the minimum-indentation calculation. This scenario is tested by
`XmlDocReader_GetExampleParts_CodeWithBlankLinesInMiddle_PreservesBlankLines`.

**GetExampleParts strips common indent from no-code-children fallback path**:
Verifies that when the `<example>` element has no `<code>` children, the entire
indented value is returned as a single prose part with its whitespace normalized, so
no fence and no stray indentation remain. This scenario is tested by
`XmlDocReader_GetExampleParts_NoCodeElement_IndentedContent_StripsCommonIndentAsProse`.

**GetSummary follows a cref inheritdoc reference**: Verifies that
`<inheritdoc cref="M:Target" />` causes the lookup to read the summary from the
named target member. This scenario is tested by
`XmlDocReader_GetSummary_InheritDocWithCref_ReturnsSummaryFromTarget`.

**GetRemarks follows a cref inheritdoc reference**: Verifies that remarks
propagate from the cref target. This scenario is tested by
`XmlDocReader_GetRemarks_InheritDocWithCref_ReturnsRemarksFromTarget`.

**GetParams follows a cref inheritdoc reference**: Verifies that parameter
descriptions propagate from the cref target. This scenario is tested by
`XmlDocReader_GetParams_InheritDocWithCref_ReturnsParamsFromTarget`.

**GetReturns follows a cref inheritdoc reference**: Verifies that the returns
text propagates from the cref target. This scenario is tested by
`XmlDocReader_GetReturns_InheritDocWithCref_ReturnsReturnsFromTarget`.

**GetSummary returns null for a missing cref target**: Verifies that a cref
pointing to an absent member degrades to `null`. This scenario is tested by
`XmlDocReader_GetSummary_InheritDocWithCref_MissingTarget_ReturnsNull`.

**GetSummary returns null on a cyclic cref chain**: Verifies that a cycle in
the `<inheritdoc cref="..." />` graph is detected and resolved to `null`
without throwing a stack overflow or infinite loop. This scenario is tested by
`XmlDocReader_GetSummary_InheritDocWithCref_CyclicReference_ReturnsNull`.

**GetSummary applies a path XPath filter**: Verifies that `path="//summary"`
selects only the `<summary>` element from the resolved source and that
`<remarks>` or other sections are not included in the result. This scenario is
tested by
`XmlDocReader_GetSummary_InheritDocWithPath_ReturnsFilteredSummary`.

**GetSummary returns null for a non-matching path**: Verifies that an XPath
expression that matches nothing produces `null`. This scenario is tested by
`XmlDocReader_GetSummary_InheritDocWithPath_NonMatchingPath_ReturnsNull`.

**GetSummary applies cref + path**: Verifies that a combination of an explicit
cref target and an XPath path filter returns only the filtered content from the
named target. This scenario is tested by
`XmlDocReader_GetSummary_InheritDocWithCrefAndPath_ReturnsFilteredSummaryFromTarget`.

**GetSummary resolves bare inheritdoc using the injected chain**: Verifies that
a bare `<inheritdoc />` (no cref) follows the injected inheritance chain map to
return the base member's summary. This scenario is tested by
`XmlDocReader_GetSummary_InheritDocBare_WithChain_ReturnsSummaryFromBase`.

**GetSummary returns null for bare inheritdoc without a chain**: Verifies that
bare `<inheritdoc />` degrades to `null` when no chain is supplied. This
scenario is tested by
`XmlDocReader_GetSummary_InheritDocBare_NoChain_ReturnsNull`.

**GetSummary returns null when the chain entry target is absent**: Verifies that
a chain entry pointing to a member not present in the XML doc file degrades to
`null`. This scenario is tested by
`XmlDocReader_GetSummary_InheritDocBare_ChainMemberAbsent_ReturnsNull`.

**GetSummary resolves a multi-hop cref chain transitively**: Verifies that
A → B → C chains resolve C's summary for a query on A. This scenario is tested
by `XmlDocReader_GetSummary_InheritDocChained_ResolvesTransitively`.

**GetExceptions follows a cref inheritdoc reference**: Verifies that exception
cref values are inherited from the explicitly named cref target member. This
scenario is tested by
`XmlDocReader_GetExceptions_InheritDocWithCref_ReturnsExceptionsFromTarget`.

**GetExceptionDetails follows a cref inheritdoc reference**: Verifies that
exception type names and descriptions are inherited from the explicitly named
cref target member. This scenario is tested by
`XmlDocReader_GetExceptionDetails_InheritDocWithCref_ReturnsExceptionDetailsFromTarget`.

**GetExample follows a cref inheritdoc reference**: Verifies that example text
is inherited from the explicitly named cref target member. This scenario is
tested by `XmlDocReader_GetExample_InheritDocWithCref_ReturnsExampleFromTarget`.

**GetExampleParts follows a cref inheritdoc reference**: Verifies that structured
example parts (prose and code blocks) are inherited from the explicitly named
cref target member. This scenario is tested by
`XmlDocReader_GetExampleParts_InheritDocWithCref_ReturnsExamplePartsFromTarget`.

**Branch-local visited set prevents first candidate from blocking second candidate**:
Regression test for the branch-local visited-set fix. Verifies that when a bare
`<inheritdoc />` has multiple chain candidates and the first candidate traverses a
shared ancestor but fails (via a non-matching `path` filter), the second candidate
can independently resolve that same ancestor and return its documentation. Without
the branch-local fix, the shared ancestor would be marked as visited during the
first candidate's traversal, causing the second candidate to be blocked by the cycle
guard and returning `null` instead of the correct summary. This scenario is tested by
`XmlDocReader_GetSummary_InheritDocBare_MultipleChainCandidates_SecondCandidateNotBlockedByFirstsVisited`.

**GetSummary resolves a bare inheritdoc chain candidate via the external member
lookup delegate**: Verifies that when a bare `<inheritdoc />` chain candidate is
absent from the local index, the injected `externalMemberLookup` delegate is
consulted and its result used, proving the fallback path added for cross-assembly
resolution. This scenario is tested by
`XmlDocReader_GetSummary_InheritDocBare_ChainCandidateExternal_ResolvesFromExternalResolver`.

**GetSummary resolves an explicit cref target via the external member lookup
delegate**: Verifies that an explicit `<inheritdoc cref="..." />` target absent
locally resolves via the external member lookup delegate. This scenario is
tested by `XmlDocReader_GetSummary_InheritDocWithCref_ExternalTarget_ResolvesFromExternalResolver`.

**GetSummary applies the path filter to externally-resolved content**: Verifies
that `cref` + `path` selects only the filtered section from a target resolved
via the external member lookup delegate, exactly as it does for locally-resolved
content. This scenario is tested by
`XmlDocReader_GetSummary_InheritDocWithCrefAndPath_ExternalTarget_AppliesPathFilter`.

**GetSummary returns null when both local and external candidates are absent**:
Verifies that a bare `<inheritdoc />` chain candidate missing from both the local
index and the external member lookup delegate degrades gracefully to `null`
without throwing. This scenario is tested by
`XmlDocReader_GetSummary_InheritDocBare_ExternalCandidateAlsoMissing_ReturnsNull`.

**GetSummary detects a cycle that crosses the local/external boundary**: Verifies
that a local member's bare `<inheritdoc />` resolved externally to a member whose
own `cref` points back to the original local member is caught by the shared
`visited` set and returns `null` rather than looping indefinitely. This scenario
is tested by `XmlDocReader_GetSummary_InheritDocChain_CrossesLocalAndExternalBoundary_CycleDetected`.

**GetSummary preserves prior behavior when no external resolver is configured**:
Regression test confirming that the 2-arg constructor overload (no
`externalMemberLookup`) behaves identically to before this feature was added —
a local miss still returns `null` with no external fallback attempted. This
scenario is tested by
`XmlDocReader_GetSummary_NoExternalResolverConfigured_LocalMiss_ReturnsNullUnchanged`.

**GetSummary does not consult the external lookup for a top-level, undocumented
local member**: The external member lookup delegate is only ever consulted
while resolving an `<inheritdoc />` target (i.e. from within
`ResolveInheritdocSource`'s recursive calls). A member with no local `<member>`
entry at all — and therefore no `<inheritdoc />` element to resolve — must
return `null` from a top-level call such as `GetSummary`, even when the
external member lookup delegate has a colliding entry with a summary for that
exact member ID. This scenario is tested by
`XmlDocReader_GetSummary_LocalMemberUndocumented_ExternalLookupNotConsulted_ReturnsNull`.

**GetSummaryMarkdown returns trimmed plain text unchanged**: Verifies that for
a `<summary>` with no `<list>` content, `GetSummaryMarkdown` behaves exactly
like `GetSummary`, trimming surrounding whitespace and returning the text
unchanged. This scenario is tested by
`XmlDocReader_GetSummaryMarkdown_MemberPresent_ReturnsTrimmedText`.

**GetSummaryMarkdown returns null for an absent member**: Verifies that
`GetSummaryMarkdown` returns `null`, matching `GetSummary`, when the requested
member ID has no corresponding entry in the XML doc file. This scenario is
tested by `XmlDocReader_GetSummaryMarkdown_MemberAbsent_ReturnsNull`.

**GetSummaryMarkdown resolves `<inheritdoc cref="..."/>`**: Verifies that
`GetSummaryMarkdown` follows an explicit `cref` inheritdoc reference and
returns the summary from the referenced target member, matching `GetSummary`'s
inheritdoc-resolution behavior. This scenario is tested by
`XmlDocReader_GetSummaryMarkdown_InheritDocWithCref_ReturnsSummaryFromTarget`.

**GetSummaryMarkdown renders a numbered-list summary as multi-line ordered
Markdown**: Verifies that a `<list type="number">` inside a `<summary>` element
renders as real multi-line Markdown — a blank line before the list, each `1.`
item on its own line, and any trailing prose following `</list>` as a separate
paragraph — rather than the single-line collapse previously applied to all
summaries. This scenario is tested by
`XmlDocReader_GetSummaryMarkdown_NumberList_RendersMultiLineOrderedItems`.

**GetSummary renders a numbered-list summary as single-line inline markers**:
Verifies that the same `<list type="number">` summary, when rendered via the
single-line `GetSummary` path (used for table cells and other single-line
contexts), collapses the list to inline numbered markers
`(1) item one (2) item two (3) item three` joined with a space, instead of
silently concatenating item text with no separation. This scenario is tested by
`XmlDocReader_GetSummary_NumberList_RendersInlineNumberedMarkers`.

**GetSummaryMarkdown renders a bullet-list summary as multi-line dash items**:
Verifies the multi-line rendering path for `<list type="bullet">` inside a
`<summary>`, mirroring the number-list behavior. This scenario is tested by
`XmlDocReader_GetSummaryMarkdown_BulletList_RendersMultiLineDashItems`.

**GetSummary renders a bullet-list summary as single-line inline markers**:
Verifies the single-line inline-marker rendering for `<list type="bullet">`
inside a `<summary>`. This scenario is tested by
`XmlDocReader_GetSummary_BulletList_RendersInlineNumberedMarkers`.

**GetSummaryMarkdown renders a table-list summary as a multi-line Markdown
table**: Verifies the multi-line rendering path for `<list type="table">`
inside a `<summary>`, producing a real Markdown pipe table with header and
separator rows. This scenario is tested by
`XmlDocReader_GetSummaryMarkdown_TableList_RendersMultiLineTable`.

**GetSummary renders a table-list summary as single-line inline markers**:
Verifies the single-line inline-marker rendering for `<list type="table">`
inside a `<summary>`, confirming all three list variants (number, bullet,
table) are handled consistently for both rendering modes, and that the
`<listheader>` column labels are preserved rather than silently dropped. The
header is asserted against the exact expected output
(`**Name** — **Detail** (1) **Alpha** — First. (2) **Beta** — Second.`) to
guard against the header being double-bolded (for example `****Name** —
Detail**`) by a caller wrapping an already-bolded header a second time. This
scenario is tested by `XmlDocReader_GetSummary_TableList_RendersInlineNumberedMarkers`.

**GetSummary renders a property cref as Type.Member**: Verifies that
`<see cref="P:Namespace.Type.PropertyName" />` now always includes the
declaring type name, rendering as `` `Type.PropertyName` `` wrapped in an
inline code span rather than the bare `PropertyName`. This scenario is tested
by `XmlDocReader_GetSummary_SeeCrefToProperty_RendersTypeDotMember`.

**GetSummary renders a field cref as Type.Member**: Verifies the same fix for
`<see cref="F:..." />` field references. This scenario is tested by
`XmlDocReader_GetSummary_SeeCrefToField_RendersTypeDotMember`.

**GetSummary renders an event cref as Type.Member**: Verifies the same fix for
`<see cref="E:..." />` event references. This scenario is tested by
`XmlDocReader_GetSummary_SeeCrefToEvent_RendersTypeDotMember`.

**GetSummary continues to render a method cref as Type.Member (regression
guard)**: Verifies that `<see cref="M:..." />` method references — which
already included the type name before this fix — remain unaffected by it, and
are additionally now wrapped in an inline code span along with the other
member kinds. This scenario is tested by
`XmlDocReader_GetSummary_SeeCrefToMethod_StillRendersTypeDotMember`.

**GetSummary wraps a type-only (`T:`) cref in a code span**: Verifies that a
`<see cref="T:..." />` reference to a type with an arity marker — rather than a type member —
renders with raw, unescaped angle brackets inside a backtick code span, matching the
generic-type-parameter placeholder handling used for the member-cref case. This scenario is
tested by `XmlDocReader_GetSummary_WithSeeGenericTypeCref_FormatsWithTypeParameters`.

**GetSummary wraps a plain type-only cref in a code span (mandatory regression guard)**:
Verifies that `<see cref="T:Foo.ArgumentValidator"/>`, with no explicit display text, is wrapped
in an inline code span the same as a member cref — fixing a reported inconsistency where a
type reference rendered as plain prose right next to a member reference rendered as code. This
scenario is tested by `XmlDocReader_GetSummary_SeeCrefToTypeOnly_RendersAsInlineCodeSpan`.

**GetSummary renders a constructor (`#ctor`) cref unwrapped as the bare type name**: Verifies
that `<see cref="M:Type.#ctor" />` — a method-kind cref whose member name is the special
`#ctor` marker — renders as the declaring type name alone, with no inline code span, matching
the constructor-collapsing behavior documented on `FormatMemberReference`. This scenario is
tested by `XmlDocReader_GetSummary_SeeCrefToConstructor_RendersUnwrappedTypeName`.

**GetSummary renders a static constructor (`#cctor`) cref unwrapped as the bare type name**:
Verifies that `<see cref="M:Type.#cctor" />` renders like an instance constructor cref, as the
declaring type name alone with no inline code span, rather than as the raw `Type.#cctor` member
reference. This scenario is tested by
`XmlDocReader_GetSummary_SeeCrefToStaticConstructor_RendersUnwrappedTypeName`.

**GetSummary tolerates an empty-member-target cref without throwing (mandatory
regression guard)**: Verifies that `<see cref="M:"/>` — a member-kind cref
prefix with no target name, yielding empty formatted display text that is
still classified as a member reference — is rendered as an empty string
instead of throwing `IndexOutOfRangeException` when the (would-be) inline
code-span wrapping is attempted on empty content. This scenario is tested by
`XmlDocReader_GetSummary_SeeCrefWithEmptyMemberTarget_DoesNotThrowAndRendersEmpty`.

**GetSummary renders a member cref on a generic type with unescaped angle
brackets inside its code span**: Verifies that
`` `<see cref="M:...List`1.Add(`0)" />` `` — a member cref whose declaring
type is generic — renders as `` `List<T>.Add()` `` with raw, unescaped angle
brackets, not the backslash-escaped prose form (`List\<T\>.Add()`), since the
result is wrapped in a code span and a code span's content is literal. This
scenario is tested by
`XmlDocReader_GetSummary_SeeCrefToMemberOnGenericType_RendersUnescapedAngleBracketsInCodeSpan`.

**GetSummary renders a type-only cref to a generic type with unescaped angle brackets inside its
code span**: Verifies that `` `<see cref="T:...List`1" />` `` — a type-only cref — is wrapped the
same as a member cref, rendering `` `List<T>` `` with raw, unescaped angle brackets rather than
the backslash-escaped prose form `List\<T\>`. This scenario is tested by
`XmlDocReader_GetSummary_SeeCrefToGenericTypeOnly_RendersUnescapedAngleBracketsInCodeSpan`.

**GetRemarks renders a `<br/>` element as a paragraph break**: Verifies that
`<br/>` inserts a blank-line paragraph break between the surrounding text
rather than being silently dropped. This scenario is tested by
`XmlDocReader_GetRemarks_BrElement_InsertsParagraphBreak`.

**GetSummary collapses a `<br/>` element to a single space**: Verifies that in
the single-line summary context, `<br/>` degrades to a plain space separator
with no residual markup or newline. This scenario is tested by
`XmlDocReader_GetSummary_BrElement_CollapsesToSingleSpace`.

**GetRemarks renders a single-line `<code>` element as an inline backtick
span**: Verifies that `<code>` content with no embedded newline renders as an
inline code span, not a fenced block. This scenario is tested by
`XmlDocReader_GetRemarks_SingleLineCodeElement_RendersAsInlineBacktickSpan`.

**GetRemarks renders a multi-line `<code>` element as a fenced block**:
Verifies that multi-line `<code>` content renders as a fenced Markdown code
block with its own blank-line separators from surrounding prose. This scenario
is tested by `XmlDocReader_GetRemarks_MultiLineCodeElement_RendersAsFencedBlock`.

**Fenced `<code>` block preserves internal whitespace exactly (mandatory
regression guard)**: Verifies that multiple consecutive spaces and a tab
inside a fenced code block survive `GetRemarks`'s whitespace-collapsing
normalization byte-for-byte, proving the placeholder-token protection
mechanism works correctly. This scenario is tested by
`XmlDocReader_GetRemarks_MultiLineCodeElementWithInternalMultipleSpacesAndTabs_PreservesExactWhitespace`.

**GetRemarks emits nothing for an empty or whitespace-only `<code>` element**:
Verifies the empty-skip guard mirrors the existing `<c>` behavior. This
scenario is tested by
`XmlDocReader_GetRemarks_EmptyOrWhitespaceOnlyCodeElement_EmitsNothing`.

**GetSummary flattens a multi-line `<code>` element to an inline span**:
Verifies that a fenced block is never produced in the single-line summary
context; embedded newlines are flattened to spaces inside the code span
instead. This scenario is tested by
`XmlDocReader_GetSummary_MultiLineCodeElement_FlattensToInlineBacktickSpanNotFencedBlock`.

**Single-line code flattening preserves each line's internal whitespace
(mandatory regression guard)**: Verifies that when a multi-line `<code>`
element is flattened into a single-line inline code span (as happens in a
`<summary>`), a line's significant internal whitespace — multiple consecutive
spaces, an embedded tab — survives the flattening; only the line boundary
itself collapses to a single joining space, rather than the whole result
being run through the prose-oriented whitespace-collapsing normalization used
elsewhere. This scenario is tested by
`XmlDocReader_GetSummary_MultiLineCodeElementWithInternalMultipleSpacesAndTabs_PreservesInternalWhitespace`.

**Fenced `<code>` block with an embedded backtick run uses a longer fence**:
Verifies that content containing a 3-backtick run causes the fence to widen to
4 backticks so the delimiter remains unambiguous. This scenario is tested by
`XmlDocReader_GetRemarks_CodeElementContainingBacktickRun_UsesLongerFence`.

**End-to-end `<br/>`/`<code>` reproduction renders as distinct blocks**:
Verifies the exact field-reported symptom (a generated-regex-example remarks
block mixing `<br/>` and `<code>`) no longer run "Pattern:"/"Explanation:"
together, correctly dispatches the single-line code to an inline span and the
multi-line code (containing a nested, content-less `<br/>`) to a fenced block,
and produces no blank-line run longer than one line. This scenario is tested
by `XmlDocReader_GetRemarks_BrAndCodeFromGeneratedRegexExample_RendersAsDistinctBlocks`.

**At most one blank line between a `<list>` and an immediately following
`<code>` block**: Verifies that two independently blank-line-wrapped block
separators do not compound into a 2+ blank-line run (markdownlint MD012).
This scenario is tested by
`XmlDocReader_GetRemarks_ListImmediatelyFollowedByCode_AtMostOneBlankLineBetween`.

**Multiple consecutive `<br/>` tags collapse to at most one blank line**:
Verifies that three or more consecutive `<br/>` tags never produce more than
one blank-line paragraph break. This scenario is tested by
`XmlDocReader_GetRemarks_MultipleConsecutiveBrTags_AtMostOneBlankLineBetween`.

**Nested `<code>` inside a `<list>` item's `<description>` renders inline, not
fenced**: Verifies that the fenced-vs-inline dispatch is correctly gated on
the `codeBlocks` placeholder map being supplied, not on the `singleLine` flag,
by proving a multi-line `<code>` nested in a list item renders inline and
coexists with the pre-existing nested-list inline-degradation behavior. This
scenario is tested by
`XmlDocReader_GetRemarks_NestedCodeInsideListItemDescription_RendersAsInlineSpanNotFencedBlock`.

**`<code>` nested in `<para>` inside `<example>` becomes its own code part**:
Verifies that a multi-line `<code>` nested inside a `<para>` within `<example>`
mixed content yields a separate code part (rather than an inline span inside
prose), so it can carry its own `lang`. Arrange an example with a direct
`<code>` child followed by a `<para>` containing text and a multi-line
`<code>`. Act with `GetExampleParts`. Expected: three parts — code, prose
`See:`, code containing both lines. This scenario is tested by
`XmlDocReader_GetExampleParts_WithMixedInlineElementsContainingMultiLineCodeInsidePara_SplitsIntoCodePart`.
**No linkContext renders a resolvable cref exactly as before linking existed**:
Verifies that calling `GetSummary` without a `linkContext` argument (the
pre-existing 1-arg call shape used throughout the rest of this file, and by
every single-file-emitter call site) continues to render a `<see cref>` to a
type that would in fact be resolvable and emitted, as plain code-span text
with no link — proving the optional parameter is purely additive and changes
no existing behavior by default. This scenario is tested by
`XmlDocReader_GetSummary_NullLinkContext_RendersCodeSpanOnlyNoLink`.

**A resolved, emitted intra-assembly type renders as a linked code span**:
Verifies that `GetSummary`, given a `linkContext` whose `Targets` resolves the
cref to a `TypeDefinition` and whose `IsTypeEmitted` delegate reports `true`
for it, renders ``[`Type`](path.md)`` — a code span nested inside a
Markdown link — rather than plain code-span text. This scenario is tested by
`XmlDocReader_GetSummary_ResolvedEmittedType_RendersLinkedCodeSpan`.

**A resolved, emitted intra-assembly member renders as a linked code span**:
Verifies the member counterpart of the above: `GetSummary`, given a
`linkContext` whose `Targets` resolves the cref to an `IMemberDefinition` and
whose `IsMemberEmitted` delegate reports `true` for it, and whose
`MemberPageIndex` contains an entry for that member, renders a code span
nested inside a Markdown link. This scenario is tested by
`XmlDocReader_GetSummary_ResolvedEmittedMember_RendersLinkedCodeSpan`.

**An external type cref falls back to code-span-only even with a non-null
linkContext**: Verifies that a cref pointing at a type not indexed by
`Targets` (e.g. a framework type outside the documented assembly) renders
plain code-span text with no link, exactly as it did before this feature
existed, even though `linkContext` is non-null — proving the fallback is keyed
on resolution success, not merely on `linkContext`'s presence. This scenario
is tested by `XmlDocReader_GetSummary_ExternalTypeCref_FallsBackToCodeSpanOnly`.

**A malformed cref falls back unchanged**: Verifies that a cref string that
does not match any indexed type or member identifier renders plain code-span
text with no link, matching today's fallback for unresolvable crefs. This
scenario is tested by `XmlDocReader_GetSummary_MalformedCref_FallsBackUnchanged`.

**A constructor cref falls back unchanged (never linked)**: Verifies that a
constructor cref renders exactly as it did before this feature existed — the
bare declaring type name, with no inline code span and no link — even with a
non-null `linkContext` that would otherwise resolve the declaring type,
confirming constructors are deliberately excluded from linking because
`FormatCref` already reports `ShouldWrapInCodeSpan: false` for them, so
`TryLinkifyCref` is never reached. This scenario is tested by
`XmlDocReader_GetSummary_ConstructorCref_FallsBackUnchanged`.

**A `<seealso cref>` to a resolved, emitted type renders as a linked code
span**: Verifies that `<seealso>` (nested inside `<remarks>` text, the only
place it is ever rendered — see "Top-level `<seealso>` is never rendered" in
the technical notes) shares the exact same `TryLinkifyCref` rendering path as
`<see>`, producing a code span nested inside a Markdown link when its
target resolves and is reported as emitted. This scenario is tested by
`XmlDocReader_GetRemarks_SeeAlsoResolvedEmittedType_RendersLinkedCodeSpan`.

**A `<see cref>` with an explicit label renders that label as a linked, resolved
reference**: Verifies that `<see cref="...">custom label</see>` — previously
returning the explicit label unconditionally before the `cref` was ever
consulted — now still resolves the `cref` and, when it resolves to an
emitted intra-assembly type, wraps the explicit label itself in a Markdown
link (e.g. `[the sample class](SampleClass.md)`), rather than leaving a
resolvable reference unlinked merely because it carries a custom label. This
scenario is tested by
`XmlDocReader_GetSummary_ExplicitLabelResolvedEmittedType_RendersLinkedLabel`.

**A `<see cref>` with an explicit label and no linkContext renders the label
unlinked**: Verifies that, without a `linkContext`, an explicit label renders
exactly as it did before this feature existed — the plain label text, with no
link. This scenario is tested by
`XmlDocReader_GetSummary_ExplicitLabelNullLinkContext_RendersLabelOnlyNoLink`.

**A `<see cref>` with an explicit label and an unresolved cref renders the
label unlinked**: Verifies that an explicit label whose `cref` does not
resolve (external/malformed) falls back to the plain label text, with no
link, preserving the existing fallback exactly. This scenario is tested by
`XmlDocReader_GetSummary_ExplicitLabelUnresolvedCref_RendersLabelOnlyNoLink`.

**A `<see cref>` with an explicit label targeting a constructor renders the
label unlinked**: Verifies that an explicit label is never linked when its
`cref` targets a constructor, even though the constructor's declaring type is
a resolvable, emitted intra-assembly type — matching the no-label branch's
existing precedent that a constructor cref's `ShouldWrapInCodeSpan` result
(always `false`) is never linked. This scenario is tested by
`XmlDocReader_GetSummary_ExplicitLabelConstructorCref_RendersLabelOnlyNoLink`.

**Code language exposure, fallback and sanitization**: Arrange an `<example>`
with several `<code>` children using `lang="xml"`, `lang="c++"`,
`lang="bad lang!"`, `lang=""` and no `lang`. Act with `GetExampleBlocks`.
Expected: languages `xml`, `c++`, `csharp`, `csharp`, `csharp` — values outside
the `A-Za-z0-9_+#-` allow-list or empty fall back to `csharp`. Tested by
`XmlDocReader_GetExampleBlocks_LangAttribute_SelectsLanguageWithFallback`.

**Padded language is trimmed**: Arrange `lang=" xml "`. Act with
`GetExampleBlocks`. Expected: language `xml` and the content unchanged. Tested by
`XmlDocReader_GetExampleBlocks_PaddedLang_TrimmedAndContentPreserved`.

**Example without a code child**: Arrange an `<example>` containing only text (no direct or
`<para>`-nested `<code>`).
Act with `GetExampleBlocks`. Expected: one `csharp` code block holding the
(dedented) text. Tested by
`XmlDocReader_GetExampleBlocks_NoCodeChild_SingleProseBlock` and
`XmlDocReader_GetExampleParts_NoCodeElement_ReturnsWholeTextAsProsePart`.

**Code inside `<para>` honors `lang`; prose has empty language**: Arrange a
direct `<code>`, then a `<para>` with text and `<code lang="xml">`, then a
second `<para>`. Act with `GetExampleBlocks`. Expected: prose blocks carry an
empty language, the nested code is its own block with language `xml`. Tested by
`XmlDocReader_GetExampleBlocks_CodeInsidePara_HonorsLangAndProseHasEmptyLanguage`.

**Example whose only code is inside `<para>`**: Arrange an `<example>` holding a single
`<para>` with text and `<code lang="xml">` and no direct `<code>` child. Act with
`GetExampleBlocks`. Expected: a prose block with empty language followed by a code block
with language `xml` (not one whole-value `csharp` block). Tested by
`XmlDocReader_GetExampleBlocks_OnlyCodeInsidePara_HonorsLangAndKeepsProseOrdinary`.

**Code nested two `<para>` levels deep**: Arrange an `<example>` holding a `<para>` that
contains a nested `<para>` with text and `<code lang="xml">`, and no direct `<code>` child.
Act with `GetExampleBlocks`. Expected: a prose block with empty language followed by a code
block with language `xml`. Tested by
`XmlDocReader_GetExampleBlocks_CodeInsideNestedPara_HonorsLang`.

**`GetExampleParts` projection**: Arrange an example with `<code lang="xml">`.
Act with `GetExampleParts`. Expected: two-element tuples without the language.
Tested by `XmlDocReader_GetExampleParts_WithLang_ProjectsWithoutLanguage`.

**End-to-end language fence**: `lang` reaches the generated Markdown fence,
tested by `DotNetGenerator_Generate_ExampleWithLangAttribute_EmitsMatchingCodeFenceLanguage`.

**Inline references render as code**: Arrange one member whose `summary`, `typeparam`, `param`, `returns`,
`exception`, `remarks`, and `example` contain `paramref`, `typeparamref`, and `<see langword>`. Act with the
matching readers. Expected: each reference is a code span (for example ``Runs `name` as `T` or `null`.``), and a
summary spanning two source lines stays one line. Tested by
`XmlDocReader_ProseReaders_ParamrefTypeparamrefAndLangword_RenderAsInlineCode`,
`XmlDocReader_GetSummary_LangwordWithPipeSummary_StaysSingleLineCodeSpan`, and
`XmlDocReader_GetSummary_WithInlineReferences_PreservesReferencedNames`.

**Overload cref link text**: Arrange crefs to `Go(System.String,System.Action)`,
``Go``1(System.String,System.Func{``0})``, `Go(System.Int32[])`, and a parameterless `Go`. Act with `GetSummary`.
Expected: ``Bar.Go(string, Action)``, ``Bar.Go<T>(string, Func<T>)``, ``Bar.Go(int[])``, and ``Bar.Stop`` as code spans.
Tested by `XmlDocReader_GetSummary_SeeCrefToOverload_KeepsSignatureInCodeSpan`.

**Resolved method cref labels**: Build a `CrefLinkContext` over the fixture assembly and reference, by their
compiler-format IDs, `CrefSignatureClass.TryExport` (both overloads), `Run`, `Swap`, `Measure`, `Peek`, `Fill`, `Sum`,
`Map<TSource>`, `Buffer<TItem>.TryTake`, `InParameterDevice.Observe`, `IInParameterHandler.Handle`,
`ScopedParameterShapes.TakeScopedRef` and `TakeParamsSpan`, the parameterless `Create<TResult>` and
`Buffer<TItem>.Clear`, the explicit implementation `GenericOverrideClass.IGenericOverrideSource.Wrap<T>`, and the
`OperatorsStruct` addition operator and implicit conversions to `double` and to `Wrapped`. Act with `GetSummary`.
Expected code spans such as ``CrefSignatureClass.TryExport(out ExportedFile?, out string?, CancellationToken)`` (equal
to the declaring type plus the method's heading),
``CrefSignatureClass.Run(ExportedFile, InParameterEvent?, int?, CancellationToken)``,
``CrefSignatureClass.Swap(ref int)``, ``CrefSignatureClass.Measure(in InParameterEvent)``,
``CrefSignatureClass.Peek(ref readonly InParameterEvent)``,
``InParameterDevice.Observe(ref readonly InParameterEvent)``, ``IInParameterHandler.Handle(in InParameterEvent)``,
``CrefSignatureClass.Sum(params int[])``, ``CrefSignatureClass.Fill(ref int[])``,
``ScopedParameterShapes.TakeScopedRef(scoped ref int)``,
``ScopedParameterShapes.TakeParamsSpan(params ReadOnlySpan<int>)`` (no `scoped` on the implicitly scoped `params` span),
``CrefSignatureClass.Map<TSource>(TSource[], out TSource?)``, ``Buffer<TItem>.TryTake(out TItem?)``,
``CrefSignatureClass.Create<TResult>`` and ``Buffer<TItem>.Clear`` (no empty `()`), the explicit implementation's
heading after ``GenericOverrideClass.`` (no `#`), ``OperatorsStruct.operator +(OperatorsStruct, OperatorsStruct)``, and
``OperatorsStruct.implicit operator double(OperatorsStruct)``, which differs from the `Wrapped` conversion's label;
every operator label equals the declaring type plus the operator's heading. Tested by
`XmlDocReader_GetSummary_ResolvedMethodCref_RendersReferenceKindKeywords`,
`XmlDocReader_GetSummary_ResolvedMethodCref_RendersNullableValueAndReferenceTypes`,
`XmlDocReader_GetSummary_ResolvedGenericMethodCref_UsesDeclaredTypeParameterNames`,
`XmlDocReader_GetSummary_ResolvedParamsMethodCref_RendersParamsKeyword`,
`XmlDocReader_GetSummary_ResolvedOperatorCref_RendersHeadingName`,
`XmlDocReader_GetSummary_ResolvedExplicitInterfaceCref_RendersHeadingName`, and
`XmlDocReader_GetSummary_ResolvedParameterlessMethodCref_UsesDeclaredTypeParameterNames`.

**Resolved nested generic cref labels**: Build a `CrefLinkContext` over the fixture assembly and reference, by the
literal IDs the compiler writes to the fixture's XML documentation (not IDs rebuilt by `DotNetEmitter`), the
`CrefNestedHost<TOuter>.Slot<TInner>` implicit conversion
(``op_Implicit(ApiMark.DotNet.Fixtures.CrefNestedHost{`0}.Slot{`1})~`1``), the three-level
`Slot<TInner>.Cell<TLeaf>` implicit conversion, `Put(TOuter, TInner)`, and the generic `Map<TResult>`. Act with
`GetSummary`. Expected: the `Slot` conversion's label equals ``Slot<TInner>.`` plus its heading and contains
``implicit operator TInner(``, the `Cell` conversion's contains ``Cell<TLeaf>.implicit operator TLeaf(``, and
``Slot<TInner>.Put(TOuter, TInner)`` and ``Slot<TInner>.Map<TResult>(TResult, TInner, TOuter)``. Tested by
`XmlDocReader_GetSummary_ResolvedNestedGenericCref_UsesDeclaredTypeParameterNames`.

**Indexer cref labels**: Reference the fixture indexer `CrefLinkingClass.Item(System.Int32)` through a fixture
`CrefLinkContext` and an external indexer `Ext.Lib.Item(System.String,System.Int32[])` without one. Expected:
``CrefLinkingClass.Item[int]`` (from metadata) and ``Lib.Item[string, int[]]`` (from the identifier), with the
parameter types in brackets like the indexer's heading; an unresolved explicit indexer
`Ext.Impl.Ext#IFoo#Item(System.Int32)` is ``Impl.IFoo.Item[int]`` and a resolved one
``ExplicitIndexerClass.IIndexerSource.Item[int]``. Tested by
`XmlDocReader_GetSummary_IndexerCref_ListsParameterTypes`,
`XmlDocReader_GetSummary_UnresolvedExplicitInterfaceCref_RendersCSharpInterfaceName`, and
`XmlDocReader_GetSummary_ResolvedExplicitPropertyCref_RendersDisplayName`.

**Resolved label without a link context**: Construct a reader with the fixture assembly's `CrefTargetResolver` and
call the public `GetSummary(string)` on a summary referencing `TryExport` and the `ExportedFile` type. Expected: the
resolved `TryExport` label and `` `ExportedFile` `` as plain code spans, with no Markdown link. Tested by
`XmlDocReader_GetSummary_ReaderWithCrefTargets_NoContext_RendersResolvedLabelWithoutLink`.

**Unresolved cref parameter fallback**: Reference external method IDs with `System.Int32@`, `System.Int32[]@`,
`System.Byte*@`, `System.Nullable{System.Int32}`, `List{Nullable{Double}}`, `Nullable{Int64}[]`, a by-reference
`Nullable` of a method type parameter, conversion operator IDs ending in `~System.Double` and
`~System.Nullable{System.Int32}`, an `op_Addition`, and an ordinary `op_Custom` method, through a reader without cref
targets. Expected: ``Lib.TryParse(string, ref int)``, ``Lib.Fill(ref int[], ref byte*)``,
``Lib.Run(int?, List<double?>, long?[], ref T?)``, ``Lib.implicit operator double(Lib)``,
``Lib.explicit operator int?(Lib)``, ``Lib.operator +(Lib, Lib)``, and ``Lib.op_Custom(int)``. Tested by
`XmlDocReader_GetSummary_UnresolvedByRefCref_RendersRefKeyword`,
`XmlDocReader_GetSummary_UnresolvedNullableCref_RendersQuestionMark`, and
`XmlDocReader_GetSummary_UnresolvedOperatorCref_RendersCSharpOperatorName`.

**Unresolved nested generic cref type parameters**: Through a reader without cref targets, reference external IDs of
members of ``Ext.Outer`1.Inner`1`` (implicit conversion to `` `1 ``, explicit conversion to `` `0 ``, ``Put(`0,`1)``,
```Map``1(``0,`1,`0)```, `CopyFrom` of the closed ``Ext.Outer{System.Int32}.Inner{System.String}``, `AddAll` of an
array of `List` of the open nested type and a by-reference open nested type, and the constructor), of the non-generic
``Ext.Outer`1.Plain`` (``Take(Ext.Outer{`0}.Plain,`0)``), of the three-level ``Ext.Outer`1.Inner`1.Leaf`1``
(```Fill``1(`0,`1,`2,``0)``` and its conversion to `` `2 ``), of ``Ext.Pair`2.Item`1``, the type
``T:Ext.Outer`1.Inner`1``, the generic method ```Ext.Box`1.Map``1(`0,``0)```, and the single-parameter guard
``List`1.Add(`0)``. Expected: ``Inner<T2>.implicit operator T2(Outer<T1>.Inner<T2>)``,
``Inner<T2>.explicit operator T1(Outer<T1>.Inner<T2>)``, ``Inner<T2>.Put(T1, T2)``,
``Inner<T2>.Map<T3>(T3, T2, T1)``, ``Inner<T2>.CopyFrom(Outer<int>.Inner<string>)``,
``Inner<T2>.AddAll(List<Outer<T1>.Inner<T2>>[], ref Outer<T1>.Inner<T2>)``, ``Plain.Take(Outer<T>.Plain, T)``,
``Inner<T2>``, ``Leaf<T3>.Fill<T4>(T1, T2, T3, T4)``,
``Leaf<T3>.implicit operator T3(Outer<T1>.Inner<T2>.Leaf<T3>)``, ``Item<T3>.Go(T1, T2, T3)``, the unwrapped prose
`Inner\<T2\>` for the constructor, ``Box<T1>.Map<T2>(T1, T2)`` (type and method parameters no longer share `T`), and
``List<T>.Add(T)``. Tested by `XmlDocReader_GetSummary_UnresolvedNestedGenericConversionCref_NamesInnerTypeParameter`,
`XmlDocReader_GetSummary_UnresolvedNestedGenericMethodCref_NamesEachTypeParameter`,
`XmlDocReader_GetSummary_UnresolvedThreeLevelNestedGenericCref_NamesEachTypeParameter`, and
`XmlDocReader_GetSummary_UnresolvedGenericTypeAndMethodCref_KeepsTypeParametersDistinct`.

**Malformed cref type parameters**: Through a reader without cref targets, reference the type
``T:Ext.A`2147483647.B`2147483647.C`1`` and the method ```M:Ext.A`2147483647.B`1.Go``2(``0)``` (arities whose
sum overflows an `int`), ``M:Ext.Huge`99999999999.Go`` (an arity too large for an `int`),
```Ext.Outer`1.Inner`1.Go(`5,``3)``` and ```Ext.Box`1.Go(`2147483647,``2147483647)``` (positions the arities do
not declare), and ```Ext.Outer`1.Inner`1.Go(``-1,`+0,`99999999999,`1)``` (positions that are not plain numbers).
Act with `GetSummary`. Expected: no exception; the arities are clamped to 64, giving ``C<T65>`` and
``B<T65>.Go<T65, T66>(T65)``, and the arity that does not fit an `int` is no arity, giving ``Huge.Go``;
undeclared positions get the numbered name of their place, ``Inner<T2>.Go(T6, T6)`` and
``Box<T>.Go(T2147483648, T2147483649)``; and only `` `1 `` is read as a position in
```Inner<T2>.Go(``-1, `+0, `99999999999, T2)```, the code span's fence outgrowing the raw backticks. Tested by
`XmlDocReader_GetSummary_UnresolvedOverflowingArityCref_ClampsArityWithoutException`,
`XmlDocReader_GetSummary_UnresolvedOutOfRangePositionCref_UsesNumberedName`, and
`XmlDocReader_GetSummary_UnresolvedSignedPositionCref_KeepsRawText`.

**Checked operator cref labels**: Build a `CrefLinkContext` over the fixture assembly and reference the
`CheckedOperatorsStruct` checked addition, addition, checked explicit conversion, and unsigned right shift operators by
their compiler-format IDs; separately reference external `op_CheckedAddition`, `op_CheckedExplicit` with
`~System.Byte`, `op_UnsignedRightShift`, `op_AdditionAssignment`, and parameterless `op_CheckedIncrementAssignment` IDs
through a reader without cref targets. Act with `GetSummary`. Expected:
``CheckedOperatorsStruct.operator checked +(CheckedOperatorsStruct, CheckedOperatorsStruct)`` (different from the
addition's label), ``CheckedOperatorsStruct.explicit operator checked byte(CheckedOperatorsStruct)``, and
``CheckedOperatorsStruct.operator >>>(CheckedOperatorsStruct, int)``, each equal to the declaring type plus the
operator's heading; and ``Lib.operator checked +(Lib, Lib)``, ``Lib.explicit operator checked byte(Lib)``,
``Lib.operator >>>(Lib, int)``, ``Lib.operator +=(int)``, and ``Lib.operator checked ++``. Tested by
`XmlDocReader_GetSummary_ResolvedCheckedOperatorCref_RendersHeadingName` and
`XmlDocReader_GetSummary_UnresolvedCheckedOperatorCref_RendersCSharpOperatorName`.

**Unresolved array-of-arrays parameters use C# rank order**: Arrange crefs, through a reader without cref
targets, to `Lib.Take(System.Int32[0:,0:][],System.String[0:,0:][][0:,0:,0:])` and
`Lib.Plain(System.Int32[0:,0:],System.Int32[][])`. Act with `GetSummary`. Expected:
``Lib.Take(int[][,], string[,,][][,])`` and ``Lib.Plain(int[,], int[][])``. Tested by
`XmlDocReader_FormatCref_UnresolvedJaggedArrayParameter_UsesCSharpRankOrder`.

**Unresolved explicit interface cref labels**: Arrange crefs, through a reader without cref targets, to explicit
implementations in another assembly: a method of `Ext#IG{System#Int32,System#String}`, a generic method, a method of a
nested generic interface, a property, an indexer, a generic-math checked addition, and an implicit conversion. Act with
`GetSummary`. Expected: ``Impl.IG<int, string>.Run(int)``, ``Impl.IShape<int>.Map<T>(T)``,
``Impl.Outer<string>.Inner<int>.INested<long>.Combine(string, int)``, ``Impl.IFoo.Value``, ``Impl.IFoo.Item[int]``,
``Vector.IAdditionOperators<Vector, Vector, Vector>.operator checked +(Vector, Vector)``, and
``Shape.implicit IConv<Shape>.operator Shape(int)`` — no `#` or braces. Tested by
`XmlDocReader_GetSummary_UnresolvedExplicitInterfaceCref_RendersCSharpInterfaceName`.

**Emphasis elements**: Arrange a summary using `b`, `strong`, `i`, `em`, nested same-family emphasis, and
an empty `b`. Expected: Markdown `**`/`*` markers, no doubled markers, none for empty content. Tested by
`XmlDocReader_GetSummary_EmphasisElements_RendersMarkdownEmphasis`.

**Code block language**: Arrange remarks with `code` elements using `lang`, `language`, an invalid
hint, and no hint. Expected: info strings `xml`, `python`, `csharp`, `csharp`. Tested by
`XmlDocReader_GetRemarks_CodeBlockLanguage_HonorsHintAndDefaults`.

**Cref to an explicitly implemented property or event**: Verifies that a cref, written as the compiler writes it, to
an explicit interface indexer and event of the documented assembly is labeled
`` `ExplicitIndexerClass.IIndexerSource.Item[int]` `` and
`` `ExplicitNestedImpl.NestedInterfaceHost<string>.Inner<int>.INested<long>.Changed` `` instead of the escaped
identifier. Tested by `XmlDocReader_GetSummary_ResolvedExplicitPropertyCref_RendersDisplayName`.

**Prose cref labels render literally**: Verifies that crefs written as prose rather than as inline code escape
their Markdown syntax characters: the unresolved cref `!:M(delegate*<int, void>, _flag)` reads
`M(delegate\*\<int, void\>, \_flag)`, the constructor cref ``M:Foo._Builder`1.#ctor`` reads `\_Builder\<T\>`, and the
exception table type cells of ``T:Foo._Fault`1`` and `!:Native*Error` read `\_Fault\<T\>` and `Native\*Error`.
Tested by `XmlDocReader_GetSummary_UnresolvedBangCref_EscapesMarkdown`,
`XmlDocReader_GetSummary_ConstructorCrefWithUnderscoreName_EscapesName`, and
`XmlDocReader_GetExceptionDetails_UnderscoreAndUnresolvedCrefs_EscapesTypes`.

**Function pointer cref labels**: Reference `FunctionPointerShapes.Store([],@,*,System.Int32)` through a fixture
link context, and the external IDs `M:Other.Native.Invoke(,System.Int32)` and
`M:Other.Native.op_Explicit(Other.Native)~` through a reader without cref targets. Expected:
``FunctionPointerShapes.Store(delegate*<int, void>[], ref delegate*<int, void>, delegate*<int, void>*, int)``,
``Native.Invoke(delegate*, int)``, and ``Native.explicit operator delegate*(Native)``. Tested by
`XmlDocReader_GetSummary_FunctionPointerMethodCrefs_RenderCSharpSyntax`.

**Extension member crefs are labeled after the static class**: Arrange a reader over the fixture's real documentation
with the fixture's cref targets. Expected: `ExtensionCrefConsumer`'s summary reads
`ExtensionBlockShapes.extension(ExtensionReceiver).Add(int)` and
`ExtensionBlockShapes.extension(ExtensionReceiver).Doubled` for the crefs in extension syntax, the implementation
methods' own labels for the static-call crefs, and `ExtensionBlockShapes.extension(string?).Size` and
`ExtensionBlockShapes.extension(ref int).Size` for the same-named properties of two blocks. For an unresolved cref
to another assembly's extension member
(`M:Other.Lib.Ext.<G>$….Count(System.Int32)` and a property of a generic grouping type), the labels read
`Ext.Count(int)` and `Ext.Items`. For unresolved crefs to a generic method `GetOr` with one type parameter of a
block with two type parameters, a non-generic method of a generic block, and an operator of a generic
block, the labels read `Exts.GetOr<T1, T2, T3>(T1, T3)`, `Exts.Count<T>(T)`, and `Exts.operator +(T, T)`: the block's
placeholders come before the method's own, as on the compiler's implementation method, and an operator gets no
type-argument list. Tested by
`XmlDocReader_GetSummary_ExtensionMemberCrefs_LabelsByStaticClassAndReceiver`,
`XmlDocReader_GetSummary_UnresolvedExtensionMemberCref_DropsGroupingSegment`, and
`XmlDocReader_GetSummary_UnresolvedGenericExtensionMemberCref_DeclaresBlockTypeParameters`.

**Heading lines in remarks render as text**: Arrange remarks with `# Usage` and `## Process` lines between text
lines. Expected: `Intro.\n\# Usage\nCall it.\n\## Process\nThen wait.`. Tested by
`XmlDocReader_GetRemarks_HeadingLines_RenderAsText`.

**Setext underlines in remarks render as text**: Arrange remarks with `Title` over `---` and `Other title` over
`===`. Expected: both underlines get a backslash (`\---`, `\===`). Tested by
`XmlDocReader_GetRemarks_SetextUnderline_RendersAsText`.

**Single-line text that opens a heading**: Arrange a summary `# Starts like a heading.`, a parameter description
`## Also like a heading.`, and an example whose prose `# Steps` precedes a code block. Expected: `\#` and `\##`
openings, and the code part unchanged. Tested by `XmlDocReader_GetSummary_HeadingOpening_RendersAsText`.

**XML-escaped angle brackets render literally**: Arrange the summary `Returns a List&lt;T&gt; when a &gt; b.`.
Expected: `Returns a List\<T\> when a \> b.`. Tested by
`XmlDocReader_GetSummary_XmlEscapedAngleBrackets_RenderLiterally`.

**XML-escaped HTML heading renders as text**: Arrange remarks with `&lt;h2&gt;Raw&lt;/h2&gt;` and an XML
`<h3>Element</h3>` element. Expected: `\<h2\>Raw\</h2\> and Element.`. Tested by
`XmlDocReader_GetRemarks_EscapedHtmlHeading_RendersAsText`.

**Character references render literally**: Arrange a summary with the texts `&amp;`, `&#35;`, `&#x23;`, `A & B`,
`&&`, and `&nope`. Expected: the first three get a backslash before the ampersand; the others are unchanged.
Tested by `XmlDocReader_GetSummary_EscapedCharacterReference_RendersLiterally`.

**Explicit see labels render literally**: Arrange `<see cref="T:Foo.Baz">the List&lt;T&gt; wrapper</see>`.
Expected: `the List\<T\> wrapper`. Tested by `XmlDocReader_GetSummary_SeeLabelWithAngleBrackets_RendersLiterally`.

**Code is never escaped**: Arrange remarks with `<c>List&lt;T&gt; &amp;amp;</c>` and a multi-line `<code>` block
holding `# comment`, `List&lt;int&gt;`, and `---`. Expected: `` `List<T> &amp;` `` and the fenced block with its
lines unchanged. Tested by `XmlDocReader_GetRemarks_CodeWithHeadingAndAngleBrackets_IsUnchanged`.

**Repeated summaries join on one line**: Arrange an entry with two `<summary>` elements (the second holding a
`<c>` span) around a `<remarks>`. Expected: `GetSummary` returns ``First part. Second `part`.``. Tested by
`XmlDocReader_GetSummary_RepeatedSummaries_JoinedInDocumentOrder`.

**Repeated summaries are separate paragraphs**: Arrange an entry with two `<summary>` elements. Expected:
`GetSummaryMarkdown` returns `First part.\n\nSecond part.`. Tested by
`XmlDocReader_GetSummaryMarkdown_RepeatedSummaries_SeparateParagraphs`.

**Repeated remarks are separate paragraphs**: Arrange an entry with a two-line `<remarks>`, a whitespace-only one,
and a third. Expected: `First block.\nMore of the first block.\n\nThird block.`. Tested by
`XmlDocReader_GetRemarks_RepeatedRemarks_SeparateParagraphs`.

**An empty first summary does not hide a later one**: Arrange an entry with `<summary/>` then
`<summary>Later.</summary>`, and an entry whose two summaries are empty. Expected: both summary accessors return
`Later.` for the first entry and `null` for the second. Tested by
`XmlDocReader_GetSummary_EmptyFirstSummary_UsesLaterSummary`.

**Repeated returns are separate paragraphs**: Arrange an entry with `<returns>First.</returns>`, a whitespace-only
`<returns>`, and `<returns>Second <c>x</c>.</returns>`. Expected: ``First.\n\nSecond `x`.``. Tested by
`XmlDocReader_GetReturns_RepeatedReturns_SeparateParagraphs`.

**Repeated values are separate paragraphs**: Arrange a property with an empty `<value/>`, then `The count.` and
`Never negative.`. Expected: `The count.\n\nNever negative.`. Tested by
`XmlDocReader_GetValue_RepeatedValues_SeparateParagraphs`.

**Repeated examples keep every part**: Arrange an entry with `<example>Call it once.</example>`, an empty
`<example/>`, and `<example>Or twice: <code>Run(); Run();</code></example>`. Expected: the parts `Call it once.`
(prose), `Or twice:` (prose), and `Run(); Run();` (code), and the raw example text
`Call it once.\n\nOr twice: Run(); Run();`. Tested by
`XmlDocReader_GetExampleParts_RepeatedExamples_AllPartsInDocumentOrder`.

**All repeated elements empty**: Arrange an entry whose two `<returns>`, two `<value>`, and two `<example>` elements
are empty or whitespace-only. Expected: `null` returns, value, and example text, and no example parts. Tested by
`XmlDocReader_GetReturns_AllRepeatedElementsEmpty_ReturnsNull`.

**A see href becomes a Markdown link**: Arrange a summary with `<see href="https://example.com/guide">the guide</see>`
and a `<see>` holding both a `cref` and an `href` with the text `Baz`. Expected:
`Read [the guide](https://example.com/guide) or Baz.` (the `cref` wins). Tested by
`XmlDocReader_GetSummary_SeeHref_RendersMarkdownLink`.

**A see href without text is labeled with its URL**: Arrange `<see href="https://example.com/a(b) c"/>` and
`<see href="https://example.com/x|y\z?q=&lt;1&gt;"/>`. Expected: the URL as the label, escaped as a name
(`\\`, `\<`, `\>`), and a destination with the space, parentheses, pipe, backslash, and angle brackets
percent-encoded (`a%28b%29%20c`, `x%7Cy%5Cz?q=%3C1%3E`). Tested by
`XmlDocReader_GetSummary_SeeHrefWithoutText_UsesUrlAsLabel`.

**Brackets in a link label are escaped**: Arrange `<see href="https://example.com">[docs]</see>`. Expected:
`[\[docs\]](https://example.com)`. Tested by `XmlDocReader_GetSummary_SeeHrefTextWithBrackets_EscapesBrackets`.

**An HTML anchor becomes a Markdown link**: Arrange `<a href="https://example.com/run">the run guide</a>` and
`<a name="x">plain</a>`. Expected: `[the run guide](https://example.com/run)` and `plain`. Tested by
`XmlDocReader_GetSummary_HtmlAnchor_RendersMarkdownLink`.

**See-also references in document order**: Arrange an entry whose summary holds an inline `<seealso>` and which has
the top-level elements `<seealso cref="T:Foo.Baz"/>`, `<seealso href="https://example.com/docs">Online docs</seealso>`,
an empty `<seealso/>`, and `<seealso href="https://example.com/raw"/>`. Expected: `` `Baz` ``,
`[Online docs](https://example.com/docs)`, and `[https://example.com/raw](https://example.com/raw)`, without the
inline or the empty one. Tested by `XmlDocReader_GetSeeAlso_CrefAndHref_ReturnsReferencesInOrder`.

**No see-also references**: Arrange an entry without `<seealso>`. Expected: an empty list for it and for an unknown
member. Tested by `XmlDocReader_GetSeeAlso_NoSeeAlso_ReturnsEmpty`.

**See-also references through inheritdoc**: Arrange a member with a bare `<inheritdoc/>` whose chain names a base
member with `<seealso href="https://example.com/run">Run guide</seealso>`. Expected:
`[Run guide](https://example.com/run)`. Tested by `XmlDocReader_GetSeeAlso_InheritDoc_ReturnsInherited`.

**Value text**: Arrange a property with `<value>The number of <c>items</c>.</value>` and one without `<value>`.
Expected: ``The number of `items`.`` and `null`. Tested by `XmlDocReader_GetValue_MemberWithValue_ReturnsText`.

**Value text through inheritdoc**: Arrange a property with a bare `<inheritdoc/>` whose chain names a base property
with `<value>The base count.</value>`. Expected: `The base count.`. Tested by
`XmlDocReader_GetValue_InheritDoc_ReturnsInherited`.

**Space between inline elements**: Arrange a summary with `<c>a</c> <c>b</c>`, two adjacent `<see>` references
(`langword` and `cref`) separated by a space, and a `<paramref>` and `<b>` separated by three spaces. Expected:
`` `a` `b` and `null` `Baz` or `x` **y**. `` with one space between each pair. Tested by
`XmlDocReader_GetSummary_SpaceBetweenInlineElements_KeepsSpace`.

**Line break between inline elements**: Arrange remarks and a parameter description holding `<c>a</c>` and `<c>b</c>`
on separate lines. Expected: remarks `` `a`\n`b` `` and the description `` `a` `b` ``. Tested by
`XmlDocReader_GetRemarks_LineBreakBetweenInlineElements_KeepsLineBreak`.

**Indentation between blocks adds no blank line**: Arrange indented remarks with two `<para>` elements, a bullet
list, a multi-line `<code>` block, and a final `<para>`. Expected:
``First.\n\nSecond.\n\n- One.\n- Two.\n\n```csharp\nif (x)\n    y();\n```\n\nLast.``. Tested by
`XmlDocReader_GetRemarks_IndentationBetweenBlocks_AddsNoBlankLine`.

**Each para is its own paragraph**: Arrange a summary of two `<para>` elements. Expected: `GetSummaryMarkdown` returns
`First paragraph.\n\nSecond paragraph.` and `GetSummary` returns `First paragraph. Second paragraph.`. Tested by
`XmlDocReader_GetSummaryMarkdown_ConsecutiveParas_SeparatedByBlankLine`.

**A para right after text, and empty paras**: Arrange remarks `Intro<para>One.</para><para/>Tail<para/><para/>End.`.
Expected: `Intro\n\nOne.\n\nTail\n\nEnd.`, one blank line between the parts however many empty paras separate them.
Tested by `XmlDocReader_GetRemarks_ParaAdjacentToTextAndEmptyPara_EachParagraphSeparated`.

**A para holding a code block**: Arrange remarks whose first `<para>` holds prose and a multi-line `<code>` block,
followed by a second `<para>`. Expected: the prose, the fenced block, and the second paragraph, each separated by one
blank line. Tested by `XmlDocReader_GetRemarks_ParaWithCodeBlock_FencesBlockBetweenParagraphs`.

**Paras in returns and value**: Expected: `R1.\n\nR2.` and `V1.\n\nV2.`. Tested by
`XmlDocReader_GetReturnsAndValue_Paras_SeparatedByBlankLine`.

**Paras in table cells stay on one line**: Arrange a `<typeparam>` with text before two paras, a `<param>` whose second
para holds a multi-line `<code>` block, and an `<exception>` with an empty para between two paras. Expected:
`Intro T1. T2.`, ``P1. P2: `x = 1; y = 2;` ``, and `E1. E2.`, none with a line break. Tested by
`XmlDocReader_TableCellReaders_Paras_JoinedBySpaceOnOneLine`.

**Paras in list items stay on one line**: Arrange a bullet list item and a table list item whose term and description
are paras. Expected: `- A1. A2.` and the row `| K | D1. D2. |`. Tested by
`XmlDocReader_GetRemarks_ParasInListItems_KeepItemsOnOneLine`.

**Inherited paras**: Arrange a member whose `<inheritdoc cref>` target has two remarks paras. Expected:
`First.\n\nSecond.`. Tested by `XmlDocReader_GetRemarks_InheritedParas_SeparatedByBlankLine`.

**An example para between text**: Arrange `<example>Intro<para>Middle.</para>Tail</example>`. Expected: three prose
parts, `Intro`, `Middle.`, and `Tail`. Tested by `XmlDocReader_GetExampleBlocks_ParaBetweenText_IsSeparateProsePart`.

**Space kept in inherited external documentation**: Arrange a member with a bare `<inheritdoc/>` whose base member is
documented in a referenced assembly's XML file as `Runs <c>a</c> <c>b</c>.`, read through an
`ExternalXmlDocResolver`. Expected: ``Runs `a` `b`.``. Tested by
`XmlDocReader_GetSummary_InheritedExternalInlineElements_KeepsSpace`.

**Link label ending in a backslash**: Arrange `<see href="https://example.com/u">a\</see>`,
`<a href="https://example.com/d">C:\dir\</a>`, and a top-level `<seealso href="https://example.com/p">path\</seealso>`.
Expected: `[a\\](https://example.com/u)`, `[C:\dir\\](https://example.com/d)`, and the see-also reference
`[path\\](https://example.com/p)`. Tested by `XmlDocReader_GetSummary_HrefLabelEndingInBackslash_KeepsLinkValid`.

**Backslash before a bracket in a link label**: Arrange the labels `x\\]y` and `\[a\] &lt;b&gt; c\\`. Expected:
`[x\\\]y](https://example.com/a)` (the even run gets one more backslash before the bracket) and
`[\[a\] \<b\> c\\](https://example.com/b)` (escaped brackets, angle-bracket escapes, and the even trailing run kept as
they are). Tested by `XmlDocReader_GetSummary_HrefLabelBackslashBeforeBracket_EscapesBracketOnce`.

**Linked cref label ending in a backslash**: Arrange `<see cref="T:ApiMark.DotNet.Fixtures.SampleClass">the [sample]
class\</see>` read with a link context that emits the type, and without one. Expected:
`[the \[sample\] class\\](SampleClass.md)` when linked and `the [sample] class\` when not. Tested by
`XmlDocReader_GetSummary_LinkedCrefLabelEndingInBackslash_KeepsLinkValid`.
