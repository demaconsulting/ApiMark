## VhdlBodySkipper

![VhdlBodySkipper Structure](ApiMarkVhdlView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

VhdlBodySkipper replaces the body of every entity, architecture, package body,
configuration, and context declaration in a VHDL token stream with a single
`BODY_BLOB` token, and reports the invalid tokens, malformed entity header clauses, and
structural errors it finds. The declaration
parser therefore only has to describe design-unit headers, entity generic and port
clauses, and package declarations, and never sees VHDL statements or local
declarations. While it scans an architecture body, it also locates the type, subtype,
constant, and signal declarations directly in the declarative part and the labeled
processes directly in the statement part, so that VhdlAstParser can parse those items
one at a time without the body ever reaching the declaration parser.

The unit is the hand-written internal static class `VhdlBodySkipper` with its result
record `VhdlBodySkipResult` and the item records `VhdlArchitectureItemSpan` and
`VhdlArchitectureItemKind`, all in `src/ApiMark.Vhdl/VhdlAst/VhdlBodySkipper.cs`.

### Data Model

**VhdlBodySkipResult** (internal sealed record):

- `Tokens` (`IList<IToken>`) — the input tokens of all channels, in order, with each
  collapsed body replaced by one `BODY_BLOB` token. Comments and whitespace inside a
  collapsed body are dropped with it; the end-of-file token, when present in the
  input, is copied.
- `Errors` (`IReadOnlyList<string>`) — the first `VhdlAstParser.MaxReportedErrors` (100)
  errors found, in the form `line L:C message` (1-based line, 0-based column, the same
  form as ANTLR syntax errors): first the invalid tokens of the file, then the structural
  errors; empty when the file has no invalid tokens and the bodies are well formed.
- `ErrorCount` (`int`) — the total number of errors found, including those not kept in
  `Errors`. Keeping only the first errors bounds the memory used by a file with an
  error at almost every character.
- `ArchitectureItems` (`IReadOnlyList<VhdlArchitectureItemSpan>`) — the items found
  directly in architecture bodies, in source order (see *Architecture items* below).

**VhdlArchitectureItemSpan** (internal sealed record):

- `BodyStartIndex` (`int`) — the character start index of the architecture body,
  which equals the `StartIndex` of the `BODY_BLOB` token that replaces it, so the
  parser can match the items to their architecture.
- `Kind` (`VhdlArchitectureItemKind`) — `Declaration` (a `type`, `subtype`,
  `constant`, or `signal` declaration) or `Process` (a labeled process statement).
- `FirstTokenIndex`, `LastTokenIndex` (`int`) — indexes in the input token list of the
  first and last token of the item: from the reserved word to the semicolon that ends a
  declaration, or the label token (both indexes) of a process.

**Body token invariants**: a `BODY_BLOB` token is a `CommonToken` on the default
channel whose token source and input stream are those of the first body token, whose
`StartIndex`, `Line`, and `Column` are those of the first default-channel token of the
body, and whose `StopIndex` is that of the semicolon that ends the design unit (or of
the last token of the unit's end clause when its semicolon is missing, which is
reported). Its
text is the placeholder `<design unit body>` so that parser messages stay short.

**Constants**:

- `MaxParenthesisDepth = 256` — deepest parenthesis nesting accepted in the tokens
  passed to the parser.
- `BodyTokenText = "<design unit body>"` — text of a body token.

**Scan state** (private nested `Scanner`, one per call): the input tokens, the list of
default-channel tokens and their input indexes, the output list, the error list (at
most 100 entries, filled by `AddError`) and the error count, and
the next input index to copy, and the architecture items found.
Each body scan keeps a stack of `OpenConstruct(Kind, Line)` entries, where `Kind` is
one of `If`, `Case`, `Loop`, `Process`, `Block`, `Generate`, `Record`, `Units`,
`Protected`, `Component`, `Subprogram`, `Package`, or `ForConfiguration`, and an `If`
or `Case` entry can be marked `IsGenerate`. The stack (`ConstructStack`) also counts
its entries per match class: `Generate` for any generate entry (a `Generate` entry or
an `If` or `Case` entry marked `IsGenerate`), otherwise the entry's `Kind`. A typed
`end` closes the nearest entry of one match class.

### Key Methods

**VhdlBodySkipper.Collapse** (internal static): Collapses the design-unit bodies of
one lexed file.

- *Parameters*: `IList<IToken> tokens` — all tokens produced by VhdlLexer for one file,
  in order, optionally followed by the end-of-file token.
- *Returns*: `VhdlBodySkipResult`.
- *Preconditions*: `tokens` is not null (`ArgumentNullException` otherwise).
- *Postconditions*: the input is not modified; tokens outside collapsed bodies appear
  in the result unchanged and in order.
- *Algorithm* (top level, default-channel tokens only, parenthesis depth tracked):
  0. Invalid tokens (`ReportInvalidTokens`): one pass over the default-channel tokens
     of the whole file, before scanning, reports every `ERROR_CHAR` and every
     `UNTERMINATED_COMMENT` token, inside and outside bodies. These errors come first
     because they are the root cause of any structural error that follows. This pass
     is the single place where invalid lexer tokens are reported.
  1. At parenthesis depth 0, test for a design-unit header:
     - `entity name is`: pass the header, then a `generic ( ... )` clause and its `;`,
       then a `port ( ... )` clause and its `;`; collapse the rest. An entity
       declarative item never starts with `generic` or `port`, so either reserved word
       in this position always starts a clause: only an absent clause is skipped
       silently. A clause keyword not followed by `(`, and a clause that is repeated or
       out of order (`generic` after the port clause, a second `generic` or `port`), is
       reported (error 7) instead of being taken as the start of the body; the body is
       then collapsed from that keyword as usual so the rest of the file is still
       scanned. A clause without the `;` after its `)` stays in front of the body token,
       where the parser reports the missing `;`, and a clause whose parentheses are not
       balanced runs to the end of the file (error 3).
     - `architecture name of entity is`: pass the header; collapse the rest. Only a
       name (identifiers separated by dots) may stand between `of` and `is`; any other
       token means the header is not recognized and its tokens are passed through for
       the parser to report.
     - `package body name is`: pass the header; collapse the rest.
     - `configuration name of entity is`: pass the header (same name rule as for an
       architecture); collapse the rest in configuration mode.
     - `context name is`: pass the header; collapse the rest.
  2. Anything else (context clauses, package declarations, package instantiations,
     `end` clauses of packages, unexpected tokens) is passed through unchanged, so the
     parser validates it. Parenthesis depth is tracked only to decide where headers can
     start (never below 0); nothing is reported in this step.
  3. After the last token, copy the remaining tokens (trailing comments and whitespace).
  4. Nesting check (`CheckNesting`): walk the default-channel tokens of the finished
     output, which are exactly the tokens the parser reads, and report an error at the
     first `(` that takes the depth above `MaxParenthesisDepth`. Running over the output
     covers every region the parser sees (headers, generic and port clauses, package
     declarations, unrecognized text) independently of how the regions were found.

**Body scan** (`SkipBody`): finds the semicolon that ends the design unit by
matching `end` clauses against a stack of open constructs. Constructs open only at
parenthesis depth 0 inside the body, so keywords in generic lists, group templates,
and similar parenthesized text do not open scopes.

- *Openers*: `if`, `case`, `loop`, `process`, `block`, `protected`; `record` (not
  after a tick, which would be the VHDL-2019 `'record` attribute); `units` and
  `component` (not after `:`, where they are an entity class or an instantiation);
  `function` and `procedure` (not after `:`) when a forward scan finds `is` (not
  followed by `new`) at depth 0, which identifies a body rather than a declaration or
  instantiation; the scan gives up (no body) at a `;`, `function`, or `procedure` at
  depth 0, at `begin` or `end` at any depth, and at a `)` that closes a parenthesis
  opened before the keyword, none of which can occur inside a subprogram
  specification; a nested `package name is` or
  `package body name is` (not `is new`, not after `:`); in configuration mode, every
  `for`.
- *Generate*: the kind of a generate comes from its introducer, which the forward body
  scan tracks: the last `for`, `if`, `elsif`, `else`, or `case` at parenthesis depth 0
  since the last `;`, `begin`, or `generate` (at any depth, because none can occur
  inside a generate condition). The introducer uses the same parenthesis depth as the
  rest of the scan (`NextDepth`, which never goes below 0), so a stray `)` is treated
  the same way everywhere and never hides the constructs after it. On `generate`, if
  the introducer is `if`, `elsif`, `else`, or `case` and an `If` or `Case` entry is on
  top, mark that entry `IsGenerate`; otherwise push a `Generate` entry (for-generate).
- *End-clause shape* (`MatchEndClause`): an end clause is `end`, an optional closing
  word, an optional name, and `;`. The closing word is one of `if`, `case` or `case ?`,
  `loop`, `generate`, `process` or `postponed process`, `block`, `record`, `units`,
  `protected` or `protected body`, `component`, `for`, `function`, `procedure`,
  `package` or `package body`, `entity`, `architecture`, `configuration`, `context`,
  or the VHDL-AMS `use`; or a basic identifier followed by a name, which stands for a
  closing word that VhdlLexer does not reserve (VHDL-2019 `end view name;`, VHDL-AMS
  `end procedural name;`). The name is a label or simple name (basic or extended
  identifier) or an operator symbol (string). When any other token, or the end of the
  file, stands where the clause expects its `;`, error 5 is reported and the clause
  stops in front of that token, so a malformed end clause never consumes the
  statements or design units that follow it. The clause is then applied as usual, so
  `end architecture` without its `;` still ends the unit and the next design unit is
  recognized normally.
- *End clauses* (consumed through their `;`; a `postponed` after `end` is skipped):
  - typed `end if` / `end case` pop to the nearest non-generate `If` / `Case`;
    `end generate` pops to the nearest generate entry; `end loop`, `process`,
    `block`, `record`, `units`, `protected`, `component`, `function`, `procedure`,
    and `for` pop to the nearest entry of that kind; popping to an entry also
    discards every entry opened after it (for example an `if` left open inside a
    process closed by `end process`); a typed end with no matching entry is ignored
    (this covers the VHDL-2008 `end for;` of a configuration specification in an
    architecture);
  - `end package` pops a nested package when one is open, otherwise it ends the unit;
  - `end architecture`, `end entity`, `end configuration`, `end context`, and an
    unmatched `end package` end the unit, with an error when constructs are still
    open;
  - a bare `end;` or `end name;` is ignored when a generate entry is on top (it ends a
    VHDL-2008 generate alternative or body), ends the unit when the stack is empty,
    and otherwise pops the top entry, whatever construct it is.

  These rules only locate the end of the body. Statement-level validation of bodies is
  out of scope, so an end clause that does not match the constructs it closes is not
  reported; the only structural errors of a body are errors 3, 4, and 5 under Error
  Handling.
- *Architecture items* (`TrackArchitectureItem`, architecture bodies only): each token
  is considered before it can open a construct, and only when it is at parenthesis
  depth 0 with the stack empty (directly in the body):
  - before the first such `begin` (the declarative part), a `type`, `subtype`,
    `constant`, or `signal` that is the first body token or follows a `;` starts a
    pending declaration, and the next such `;` ends it. A record, physical, or
    protected type opens a construct, so its own semicolons are inside it; its end
    clause, when it empties the stack and ends with `;`, ends the declaration. The
    `begin` drops a pending declaration that has no semicolon. A declaration whose
    parentheses nest deeper than `MaxParenthesisDepth` is not recorded, so the
    per-item parse is protected like the main parse;
  - after that `begin` (the statement part), a `process` preceded by `label :` or
    `label : postponed`, where the label follows a `;` or the `begin`, is recorded at
    its label token.

  Items inside subprogram bodies, protected bodies, blocks, generates, processes, and
  nested packages are not at the top level, so they are never recorded; nor is an
  entity class after a colon (`attribute a of s : signal is ...`), which does not
  follow a `;`. The body is still collapsed into one token.
- *Collapse* (`CollapseBody`): copy the tokens before the body and append one body
  token spanning the body.

**Complexity**: the body scan only moves forward, and every scan it starts has a stop rule that keeps scans started from
different tokens from overlapping (the header-name scan is bounded by the length of the name, subprogram scans stop at
the next subprogram keyword or `end`, and an end-clause match reads at most five tokens after `end` and the body scan
resumes where the match stopped, so no token is scanned twice). The generate introducer is tracked during the forward
scan, so no backward scan is needed. Each default-channel token is therefore visited by a bounded number of scans. The
stack of open constructs answers "is an entry of this match class open?" from its per-class counts in constant time, so
an end clause that matches no entry costs nothing, and popping to a matching entry visits only the entries it removes.
Each entry is pushed once and removed at most once, so `Collapse` is linear in the number of tokens however deeply a
body nests and however many end clauses match nothing. Recording architecture items reads at most four previous token
types for a declaration keyword or a `process`, and one for an end clause, so it keeps the scan linear.

### Error Handling

All errors are returned in `VhdlBodySkipResult` (never thrown, never written to
the console): the first 100 in `Errors`, all of them counted in `ErrorCount`, so the
memory used does not grow with the number of errors; VhdlAstParser adds them to its
error list and throws one
`InvalidOperationException` for the file. Scanning continues after an error where
possible, so that several errors in one file are reported together; a unit that is not
closed consumes the rest of the file. The invalid-token errors (items 1 and 2) come
first, in source order, followed by the structural errors.

1. An invalid character anywhere in the file: `line L:C unexpected character 'x'`. This
   includes the opening quote of an unterminated string or bit-string literal, which
   VhdlLexer lexes as an `ERROR_CHAR`.
2. A block comment that is not closed before the end of the file:
   `line L:C unterminated block comment`. Inside a body it is followed by the "not
   closed" error for that body, because the comment consumes the rest of the file.
3. A design unit not closed before the end of the file:
   `line L:C design unit '<kind> <name>' is not closed before end of file`, with the
   innermost open construct and its opening line appended when the stack is not empty.
4. A design-unit `end` while a construct is still open:
   `line L:C 'end <word>' closes design unit '<kind> <name>' while '<construct>' opened at line N is still open`.
5. An end clause that is not terminated by its semicolon (a token that does not fit
   the end-clause shape, or the end of the file, where the `;` is expected):
   `line L:C end clause is not terminated by ';' (found '<token>')` or
   `(found end of file)`, at the position of the `end`. The token text is shortened to
   its first line and at most 20 characters. The clause stops in front of that token.
6. Parentheses nested deeper than 256 levels in the tokens passed to the parser:
   `line L:C parentheses are nested deeper than 256 levels`, reported once per file at
   the first `(` beyond the limit by the final nesting check over the output.
   VhdlAstParser does not run the parser when any skipper error is reported, so the
   recursive `parenGroup` parser rule never sees deeper nesting and cannot overflow the
   stack. Nesting inside a collapsed body is not limited, because the parser never sees
   it; real code nests far less than the limit.
7. A malformed generic or port clause in an entity header:
   `line L:C '<generic|port>' clause in the header of design unit 'entity <name>' is not followed by '('`,
   `... is repeated or follows the port clause` (for `generic`), or `... is repeated`
   (for `port`), at the position of the reserved word.

The other headers have no optional clauses (an architecture, configuration, package
body, or context header ends at its `is`, and whatever follows is body content), and
package declarations, package instantiations, and context clauses are passed through,
so a malformed clause there is reported by the parser.

Known limits (not supported; such input usually produces an error): PSL verification units (`vunit`, `vmode`, `vprop`),
VHDL-AMS, VHDL-2019 additions (`view`, `'record`, conditional analysis; formal generic type definitions are
accepted by the declaration parser), and the VHDL-87 replacement characters.

### Dependencies

- **VhdlLexer** (unit) — token type constants (`VhdlLexer.ENTITY`, `VhdlLexer.END`,
  `VhdlLexer.BODY_BLOB`, `VhdlLexer.ERROR_CHAR`, `VhdlLexer.UNTERMINATED_COMMENT`, and
  so on) and the vocabulary used for error messages.
- **Antlr4.Runtime.Standard** (NuGet OTS) — `IToken`, `CommonToken`, and
  `TokenConstants`.

### Callers

- **VhdlAstParser** — calls `VhdlBodySkipper.Collapse` once per file, between lexing
  and parsing.
