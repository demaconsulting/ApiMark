## VhdlBodySkipper

### Verification Approach

VhdlBodySkipper is verified with unit tests in `test/ApiMark.Vhdl.Tests/VhdlBodySkipperTests.cs`.
Each test lexes a short VHDL string with the real `VhdlLexer` and passes all tokens to
`VhdlBodySkipper.Collapse`. The lexer is used rather than hand-built token lists because the skipper's
input contract is exactly the lexer's output (types, channels, and source indexes); the lexer has its
own unit tests. The tests assert on the number of body tokens, on a compact rendering of the
default-channel output (each body shown as its source text in brackets), on the source range of the
body tokens, and on the error messages. One test wraps the lexed tokens in a counting `IToken` to bound
how often the skipper reads token types.

### Test Environment

Standard .NET test runner (`dotnet test`). No files, external tools, services, or privileged
configuration are required.

### Acceptance Criteria

- The body of each entity, architecture, package body, configuration, and context declaration becomes
  exactly one body token that ends at the semicolon closing the design unit, for every nesting and
  `end` form in the scenarios below, with no errors.
- Entity generic and port clauses, package declarations, package instantiations, and context references
  are passed through token by token.
- A `generic` or `port` in an entity header that is not followed by `(`, or whose clause is repeated or
  follows the port clause, is reported at its position instead of being collapsed with the body, and the
  design units after it are still collapsed; a header clause without its `;` stays in front of the body
  token for the parser, and a clause with unbalanced parentheses is reported as an unclosed entity.
- A body token's start and stop indexes, line, and column match the collapsed source text.
- Invalid characters anywhere in the file, unterminated block comments, unclosed units, unit ends with
  open constructs, end clauses without their semicolon, and excessive parenthesis nesting in the tokens
  passed to the parser are reported with their line and column; invalid-token errors are listed before
  structural errors, and nesting inside a collapsed body is not limited.
- An end clause without its semicolon stops in front of the first token that does not fit the
  end-clause shape, so it never consumes the statements or design units that follow it; every valid
  end-clause form ends exactly at its semicolon.
- A stray closing parenthesis in a body does not change the parenthesis depth of the tokens after it,
  in the forward scan and in the decision of the kind of a generate.
- Malformed headers that the skipper does not recognize (an architecture or configuration header with
  anything but a name between `of` and `is`) and subprogram keywords without a specification are passed
  through or ignored without errors and without changing how valid VHDL is collapsed.
- End clauses that do not match the open constructs are tolerated without errors: a typed `end` closes
  the nearest matching construct and discards the constructs opened after it, a typed `end` with no
  matching construct is ignored, and a bare `end` closes the innermost construct.
- Pathological bodies (100,000 `end` words before one semicolon or before the end of the file,
  100,000 open constructs followed by 100,000 unmatched typed ends, and 100,000 end clauses without
  their semicolon) are collapsed with the expected results, reading each token's type a bounded number
  of times.
- Only the first 100 errors are kept, in the order found, while `ErrorCount` counts every error, even
  for 20,000 invalid characters.
- In an architecture body, every type, subtype, constant, and signal declaration directly in the
  declarative part is reported from its reserved word to the semicolon (or end clause) that ends it, and
  every labeled process (plain or postponed) directly in the statement part is reported at its label, in
  source order and with the start index of the body token; items nested in subprogram bodies, blocks,
  generates, or processes, an entity class after a colon, items of entity and package bodies, and
  declarations that nest parentheses deeper than 256 levels are not reported; the body is still one
  token.

### Test Scenarios

**Architecture with nested statements**: Verifies that processes, if, case, matching case, loop, and
block statements, and an `end postponed process`, are skipped and the architecture becomes one body
token. Tested by `VhdlBodySkipper_Collapse_ArchitectureWithStatements_CollapsesToOneBodyToken`.

**Nested subprogram bodies**: Verifies subprogram bodies closed by `end;`, `end name;`, and
`end function name;`, including a procedure inside a process. Tested by
`VhdlBodySkipper_Collapse_NestedSubprogramBodies_Collapsed`.

**Subprograms with a constrained return subtype**: Verifies that function bodies whose return subtype has an
index or range constraint (with and without parameters, an operator designator, and a constraint over several
lines) open a construct in a package body and an architecture, while a declaration with a constrained return
does not. Tested by `VhdlBodySkipper_Collapse_ConstrainedReturnSubprograms_Collapsed`.

**Subprogram declarations do not open constructs**: Verifies that subprogram declarations,
instantiations (`is new`), and attribute specifications naming the `function` entity class do not
open constructs. Tested by `VhdlBodySkipper_Collapse_SubprogramDeclarationsAndInstantiations_DoNotOpenScopes`.

**Protected types**: Verifies a protected type declaration and body inside a package body. Tested by
`VhdlBodySkipper_Collapse_ProtectedTypeBody_Collapsed`.

**If-generate alternatives**: Verifies a VHDL-2008 if-generate with labeled `elsif` and `else`
alternatives ending in `end;` and `end label;`. Tested by
`VhdlBodySkipper_Collapse_IfGenerateWithAlternativeEnds_Collapsed`.

**Case-generate alternatives**: Verifies a VHDL-2008 case-generate with alternatives ending in `end;`.
Tested by `VhdlBodySkipper_Collapse_CaseGenerateWithAlternativeEnds_Collapsed`.

**For-generate body end**: Verifies a for-generate with a VHDL-2008 generate body end. Tested by
`VhdlBodySkipper_Collapse_ForGenerateWithBodyEnd_Collapsed`.

**Component declaration and instantiation**: Verifies that a component declaration opens a construct
while a component instantiation does not. Tested by
`VhdlBodySkipper_Collapse_ComponentDeclarationAndInstantiation_Collapsed`.

**Record, physical type, and nested package**: Verifies record and physical type definitions and a
nested package declaration in a body. Tested by
`VhdlBodySkipper_Collapse_RecordPhysicalTypeAndNestedPackage_Collapsed`.

**Package body**: Verifies that a package body becomes one body token. Tested by
`VhdlBodySkipper_Collapse_PackageBody_Collapsed`.

**Configuration**: Verifies a configuration with nested block and component configurations. Tested by
`VhdlBodySkipper_Collapse_ConfigurationWithBlockConfigurations_Collapsed`.

**Configuration specification end**: Verifies that a VHDL-2008 configuration specification ending in
`end for;` inside an architecture is ignored as an unmatched typed end. Tested by
`VhdlBodySkipper_Collapse_ConfigurationSpecificationEndFor_Collapsed`.

**Context declaration**: Verifies that a context declaration body is collapsed while a context
reference is passed through. Tested by `VhdlBodySkipper_Collapse_ContextDeclaration_Collapsed`.

**Entity header passed through**: Verifies that the generic and port clauses of an entity stay visible
and only the rest of the entity is collapsed. Tested by
`VhdlBodySkipper_Collapse_EntityHeader_PassedThroughRestCollapsed`.

**Entity header optional clauses**: Verifies, for an entity with no clause (with and without `begin`),
with only a generic clause, with only a port clause followed by a declaration, and with both clauses
written in upper case, that the clauses present are passed through and the rest is collapsed into one
body token without errors. Tested by `VhdlBodySkipper_Collapse_EntityHeaderOptionalClauses_PassedThrough`.

**Malformed entity header clauses**: Verifies, for a `port` not followed by `(` (first in the header and
after a generic clause), a `generic` not followed by `(`, a generic clause after the port clause, a second
generic clause, and a second port clause, that exactly one error with the exact line and column is
reported at the reserved word, and that the entity after it is still collapsed separately. Tested by
`VhdlBodySkipper_Collapse_MalformedEntityHeaderClause_ReportsError`.

**Entity header clause without its semicolon or closing parenthesis**: Verifies that generic and port
clauses without the `;` after their `)` stay in front of the body token, where the parser reports the
missing `;`, and that a port clause with an unbalanced `(` is reported as the single error "design unit
'entity e' is not closed before end of file" without a body token. Tested by
`VhdlBodySkipper_Collapse_EntityHeaderClauseWithoutSemicolonOrParenthesis_NotAccepted`.

**Package declarations passed through**: Verifies that package declarations and instantiations are
passed through token by token. Tested by
`VhdlBodySkipper_Collapse_PackageDeclarationAndInstantiation_PassedThrough`.

**Body token source range**: Verifies that a body token carries the start and stop indexes, line, and
column of the collapsed text. Tested by `VhdlBodySkipper_Collapse_BodyToken_CoversExactSourceRange`.

**Multiple units**: Verifies that several design units in one file are each collapsed. Tested by
`VhdlBodySkipper_Collapse_MultipleUnits_EachCollapsed`.

**Keywords inside parentheses**: Verifies that reserved words inside parentheses (a group template and
an interface subprogram in a component generic list) do not open constructs. Tested by
`VhdlBodySkipper_Collapse_KeywordsInsideParentheses_DoNotOpenScopes`.

**Unclosed architecture**: Verifies that an architecture not closed before the end of the file is
reported with the line and column of its header. Tested by
`VhdlBodySkipper_Collapse_UnclosedArchitecture_ReportsErrorWithLine`.

**Unit end with open construct**: Verifies that `end architecture` arriving while a construct is still
open is reported, naming the construct and its opening line. Tested by
`VhdlBodySkipper_Collapse_UnitEndWithOpenConstruct_ReportsError`.

**Invalid character in body**: Verifies that an invalid character inside a collapsed body is reported
with its position. Tested by `VhdlBodySkipper_Collapse_InvalidCharacterInBody_ReportsError`.

**Invalid character outside a body**: Verifies, for a `$` in a package constant value, an entity generic
default, and an entity port type, and for the opening quote of an unterminated string in a package
constant, that exactly one error with the exact line and column is reported. Tested by
`VhdlBodySkipper_Collapse_InvalidCharacterOutsideBody_ReportsError`.

**Unterminated block comment**: Verifies that a `/*` with no closing `*/` in a package declaration is
reported as the single error `unterminated block comment` with its position. Tested by
`VhdlBodySkipper_Collapse_UnterminatedBlockComment_ReportsError`.

**Unterminated block comment in a body**: Verifies that a `/*` with no closing `*/` inside an
architecture body is reported first, followed by the error for the body that it leaves unclosed. Tested
by `VhdlBodySkipper_Collapse_UnterminatedBlockCommentInBody_ReportsError`.

**Error order**: Verifies that an invalid character in an unclosed body is reported before the
structural error for that body. Tested by `VhdlBodySkipper_Collapse_ErrorsListInvalidCharactersFirst`.

**Excessive parenthesis nesting**: Verifies, for a package constant value, an entity generic default,
and an architecture header, that parentheses nested deeper than 256 levels in the tokens passed to the
parser are reported exactly once. Tested by
`VhdlBodySkipper_Collapse_ExcessiveParenthesisNesting_ReportsError`.

**Deep nesting inside a body**: Verifies that 1,000 nested parentheses inside an architecture body give
one body token and no error, because the parser never sees the body. Tested by
`VhdlBodySkipper_Collapse_DeepNestingInsideBody_NotReported`.

**Architecture header without an entity name**: Verifies that `architecture a of (e) is ...` is not
recognized as a header (only a name may stand between `of` and `is`): no body token is produced, no
skipper error is reported, and the tokens are passed through for the parser to report. Tested by
`VhdlBodySkipper_Collapse_ArchitectureHeaderWithoutEntityName_PassedThrough`.

**Subprogram keyword without a specification**: Verifies that a `function` directly followed by another
`function` does not open a subprogram construct, so the architecture still collapses into one body
token without errors. Tested by
`VhdlBodySkipper_Collapse_SubprogramKeywordWithoutSpecification_DoesNotOpenScope`.

**Mismatched end clauses tolerated**: Verifies, for an `end process` while an `if` inside the process is
still open, for `end process;` and `end loop;` with no open process or loop, and for bare `end;` clauses
closing an `if` and a process, that the architecture still collapses into one body token ending at its
own end clause and the following entity is collapsed separately, without errors. Tested by
`VhdlBodySkipper_Collapse_MismatchedNestedEnd_Tolerated`.

**Many end words before a semicolon**: Verifies that in a body with 100,000 `end` words before one
semicolon (and in the same body with no semicolon) the first `end`, which is followed by another `end`
instead of its `;`, is reported as the single error at its exact column and ends the architecture body
(`begin end`), while the type of the tokens is read at most 16 times per input token in total (the
tokens are wrapped to count the reads, and a budget overrun fails the test at once). Tested by
`VhdlBodySkipper_Collapse_ManyEndsBeforeSemicolon_ReadsEachTokenBoundedTimes`.

**Many end clauses without their semicolon**: Verifies that 100,000 `if c then end if x` sequences,
whose end clauses each lack their `;`, are all counted (`ErrorCount` is 100,000) while only the first 100
errors are kept, each reported at the next `if`, and that one body token ends at `end architecture;`,
within the same budget of 16 type reads per token. Tested by
`VhdlBodySkipper_Collapse_ManyUnterminatedEndClauses_ReadsEachTokenBoundedTimes`.

**Unterminated end clause before the unit end**: Verifies that of two `end if x` clauses without their
`;`, the first is reported at the next `if` and the last, which runs into `end architecture;`, at that
`end`, and that one body token is produced. Tested by
`VhdlBodySkipper_Collapse_UnterminatedEndClauseBeforeUnitEnd_ReportsFoundEnd`.

**Bounded error list**: Verifies that 20,000 invalid characters in an architecture body give an
`ErrorCount` of 20,000 while `Errors` keeps only the first 100, in the order found (the first at the
first `$` and the last at the 100th). Tested by
`VhdlBodySkipper_Collapse_ExcessiveInvalidCharacters_KeepsBoundedErrorList`.

**Valid end-clause forms**: Verifies, for `end postponed process p;`, `end protected body t;`,
`end package body p;`, `end "+";`, `end function "and";`, an extended identifier (`end \a b\;`),
`end record r;`, `end units d;`, `end component c;`, `end block b;`, `end case? l;`, VHDL-2008 generate
alternative ends (`end a1;`, `end;`) and `end generate g;`, configuration `end for;` and
`end configuration c;`, `end context c;`, and `end entity e;`, that the unit collapses into one body
token ending at its own final end clause, followed by a separately collapsed entity, without errors.
Tested by `VhdlBodySkipper_Collapse_ValidEndClauseForms_Collapsed`.

**End clause without its semicolon**: Verifies that an end clause followed by a token that does not fit
the end-clause shape is reported at its `end` with the token found (`entity` after
`end architecture`, `library` after a bare `end`, a second name `b` after `end architecture a`, `<=`
after `end if s`, an unterminated block comment shortened to its first line, and the end of the file),
and that the clause stops in front of that token, so the following entity or statements are not
swallowed by the body. Tested by `VhdlBodySkipper_Collapse_EndClauseWithoutSemicolon_ReportsError`.

**Stray closing parenthesis**: Verifies the review example
`begin y <= ); process begin wait; end process; end architecture;`: the stray `)` does not raise the
parenthesis depth, so the process after it is opened and closed by `end process`, and the architecture
ends at its own end clause; without the `end process`, `end architecture` reports the process as still
open, with the exact column. Tested by
`VhdlBodySkipper_Collapse_StrayClosingParenthesis_ConstructsAfterItMatched`.

**Stray closing parenthesis in a generate condition**: Verifies that in
`g : if c) generate ... end generate g;` the introducer `if` is found with the same clamped parenthesis
depth as the rest of the scan, so the if-generate is recognized and closed by `end generate`, without
errors. Tested by
`VhdlBodySkipper_Collapse_StrayClosingParenthesisInGenerateCondition_IfGenerateMatched`.

**Many unmatched typed ends**: Verifies that 100,000 open processes followed by 100,000 `end loop;`
clauses, which match none of them, collapse into one body token and that the final `end architecture`
reports the process that is still open, with its exact column. Tested by
`VhdlBodySkipper_Collapse_ManyUnmatchedTypedEnds_ReportsOpenConstruct`.

**Architecture declarations and processes**: Verifies that an enumeration type, a record type (ended by
its `end record` clause), a subtype, a constant, and a signal with an identifier list are reported with
their exact source text, that the labeled processes `p1` and `p2` (postponed) are reported at their
labels while an unlabeled process, a shared variable, and a concurrent assignment are not, and that every
item carries the start index of the body token. Tested by
`VhdlBodySkipper_Collapse_ArchitectureDeclarationsAndProcesses_ItemsReported`.

**Nested declarations and processes**: Verifies that a constant in a function body, a signal and a
process in a block, a process in a for-generate, a constant in a process, the `signal` entity class of an
attribute specification, and declarations in an entity body and a package body are not reported, while a
protected type body (up to its `end protected body` clause), a top-level signal, and a top-level labeled
process are. Tested by `VhdlBodySkipper_Collapse_NestedDeclarationsAndProcesses_NotReported`.

**Architecture items with one body token**: Verifies that recording a signal and a process leaves the
architecture collapsed into exactly the same single body token. Tested by
`VhdlBodySkipper_Collapse_ArchitectureItems_BodyStillOneToken`.

**Deeply nested architecture declaration**: Verifies that a constant whose value nests 257 parentheses is
collapsed without an error but not reported as an item, while a constant at the 256-level limit is.
Tested by `VhdlBodySkipper_Collapse_DeeplyNestedArchitectureDeclaration_NotReported`.
