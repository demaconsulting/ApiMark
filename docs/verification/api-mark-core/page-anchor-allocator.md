## PageAnchorAllocator

### Verification Approach

PageAnchorAllocator is verified by unit tests in `PageAnchorAllocatorTests`. The unit has no
dependencies to mock: each test creates an allocator (or calls the static `Slug`), adds headings
and anchors, and asserts the returned ids against the ids GitHub (github-slugger) gives the same
text, worked out by hand. No file system is used. Property tests check the documented invariants over generated text
and pages: each uses a fixed seed of the seeded generator `RandomText` (in `ApiMark.Core.TestHelpers`) and a fixed
number of inputs, so a failure names its seed, iteration, and input and reproduces exactly.

### Test Environment

N/A - the standard .NET test runner is sufficient; the tests use only in-memory values.

### Acceptance Criteria

- All `PageAnchorAllocatorTests` pass with zero failures.
- `Slug` folds case (with `İ` becoming `i` and a combining dot above), keeps letters, marks, decimal
  digits, letter numbers, connector punctuation, Alphabetic symbols, and hyphens, turns spaces into
  hyphens, strips surrounding spaces and tabs, and removes every other character; the slug of
  backslash-escaped text equals the slug of the raw text.
- Headings are numbered as a renderer numbers them: repeats get `-1`, `-2`, ids taken by an earlier
  repeat are skipped, and an empty slug is numbered like any other.
- Anchors are numbered past every heading id and every earlier anchor id; an anchor with an empty
  slug returns `""` and is not recorded.
- A heading added after an anchor throws `InvalidOperationException`; null text throws
  `ArgumentNullException`.
- Over generated text and pages: a slug holds only hyphens and the characters listed above, never an ASCII upper-case
  letter, is idempotent, and ignores surrounding spaces and tabs; every heading id and every non-empty anchor id of a
  page is unique and is the slug or the slug followed by `-` and a positive number; an anchor id is empty exactly when
  its slug is; a page gives the same ids every time; and a heading after any anchor throws.

### Test Scenarios

**Case and punctuation**: Verifies that `Try-Parse Is_Valid?` gives `try-parse-is_valid`. Tested by
`PageAnchorAllocator_Slug_MixedCaseAndPunctuation_ReturnsGitHubSlug`.

**Escaped text keeps its slug**: Verifies that the raw C++ heading
`int* operator*(int* a, Box<T> _b) \x` and its escaped form give the same slug. Tested by
`PageAnchorAllocator_Slug_BackslashEscapedText_EqualsSlugOfRawText`.

**Surrounding spaces and tabs**: Verifies that surrounding spaces and tabs are stripped (no
leading or trailing hyphen) and an inner tab is removed. Tested by
`PageAnchorAllocator_Slug_SurroundingSpacesAndTabs_AreStripped`.

**Unicode character classes**: Verifies that Greek letters are lower-cased and kept, a combining
mark, a Roman numeral (letter number), and the connector punctuation U+203F are kept, and a
superscript digit, a copyright sign, and a non-breaking space are removed. Tested by
`PageAnchorAllocator_Slug_UnicodeMarksAndSymbols_KeepsLettersMarksAndDigits`.

**Alphabetic symbols**: Verifies that a circled capital A (lower-cased to a circled small a), a
circled small z, a squared A, a negative circled Z, and a negative squared A are kept and a circled
digit one is removed, as github-slugger does. Tested by
`PageAnchorAllocator_Slug_AlphabeticSymbols_AreKept`.

**Capital I with dot above**: Verifies that `İD` gives `i` followed by U+0307 and `d`,
as JavaScript lower-cases it. Tested by
`PageAnchorAllocator_Slug_CapitalIWithDotAbove_LowerCasesLikeJavaScript`.

**No id characters**: Verifies that `+=` gives an empty slug. Tested by
`PageAnchorAllocator_Slug_NoIdCharacters_ReturnsEmpty`.

**Slug of a slug**: Verifies that the slug of a slug holding a hyphen, an underscore, a combining dot,
and a lower-cased letter number is the slug itself. Tested by
`PageAnchorAllocator_Slug_OfSlug_IsUnchanged`.

**Escaped and raw headings**: Verifies that the escaped .NET heading `\_\_Reset\_\_(List\<int\>)`
takes the id of its raw text, the raw text added after it is numbered `-1`, and an escaped
`__init__ - x` keeps its underscores and hyphens. Tested by
`PageAnchorAllocator_AddHeading_EscapedAndRawText_ShareIdAndNumber`.

**Repeated headings**: Verifies that `get()`, `Get`, and `get()` get `get`, `get-1`, and `get-2`.
Tested by `PageAnchorAllocator_AddHeading_RepeatedText_NumbersLikeGitHub`.

**Taken generated id**: Verifies that after `get` and `get`, a heading `get-1` gets `get-1-1`.
Tested by `PageAnchorAllocator_AddHeading_GeneratedIdTaken_SkipsToNextNumber`.

**Empty heading slug**: Verifies that headings with empty slugs are numbered `""`, then `-1`, past
the distinct slug `-`. Tested by `PageAnchorAllocator_AddHeading_EmptySlug_NumbersFromEmpty`.

**Anchor after a heading with its slug**: Verifies that the anchor `baz()` gets `baz-1` when the
page has a heading `Baz`. Tested by `PageAnchorAllocator_AddAnchor_SlugOfHeading_NumberedPastHeading`.

**Repeated anchors**: Verifies that three anchors for `get()` after two headings `Get` get `get-2`,
`get-3`, and `get-4`. Tested by
`PageAnchorAllocator_AddAnchor_RepeatedText_NumberedPastHeadingsAndEarlierAnchors`.

**Empty anchor slug**: Verifies that anchors for `+=` and `*` both return `""`. Tested by
`PageAnchorAllocator_AddAnchor_EmptySlug_ReturnsEmptyAndRecordsNothing`.

**Heading after an anchor**: Verifies that `AddHeading` after `AddAnchor` throws
`InvalidOperationException`. Tested by
`PageAnchorAllocator_AddHeading_AfterAddAnchor_ThrowsInvalidOperationException`.

**Null text**: Verifies that `Slug`, `AddHeading`, and `AddAnchor` throw `ArgumentNullException`
for null text. Tested by `PageAnchorAllocator_Methods_NullText_ThrowArgumentNullException`.

**Property: slug characters and idempotence**: Verifies, over 1,000 generated texts, the slug properties above. Tested
by `PageAnchorAllocator_Slug_RandomText_KeepsOnlyIdCharactersAndIsIdempotent`.

**Property: unique, numbered, deterministic ids**: Verifies, over 300 generated pages whose heading and anchor texts
mostly collide, the id properties above. Tested by
`PageAnchorAllocator_AddHeadingThenAnchor_RandomSequence_IdsAreUniqueNumberedAndDeterministic`.

**Property: no heading after an anchor**: Verifies, over 300 generated pages, that a heading added after an anchor,
including an anchor whose id is empty, throws `InvalidOperationException`. Tested by
`PageAnchorAllocator_AddHeading_AfterRandomAnchor_ThrowsInvalidOperationException`.
