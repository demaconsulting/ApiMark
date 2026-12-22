## VhdlAstParser

![VhdlAstParser Structure](ApiMarkVhdlView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

VhdlAstParser reads a VHDL source file, pre-processes its lines to extract `--!`
doc comments, parses the file with ApiMark's VHDL front end (VhdlLexer,
VhdlBodySkipper, and the declaration parser generated from `VhdlDeclParser.g4`),
and walks the resulting parse tree to produce a `VhdlFileModel`.

The unit consists of `VhdlAstParser.cs` (pipeline, tree walk, and doc-comment
handling), the hand-written parser grammar
`src/ApiMark.Vhdl/VhdlAst/Grammar/VhdlDeclParser.g4`, and the hand-written base
class of the generated parser, `src/ApiMark.Vhdl/VhdlAst/Grammar/VhdlDeclParserBase.cs`
(a rule-depth guard). The C# parser generated from
the grammar (`Grammar/Antlr/VhdlDeclParser.cs`) is never edited by hand.

### Data Model

N/A - VhdlAstParser is a stateless static class; all state is local to each `Parse`
call and returned as a `VhdlFileModel`.

### Declaration Grammar

`VhdlDeclParser.g4` is a declaration-level grammar, not a general VHDL grammar. It
uses the token types of VhdlLexer (`tokenVocab`) and sees the token stream after
VhdlBodySkipper has replaced every design-unit body with one `BODY_BLOB` token. The
generated parser derives from the hand-written `VhdlDeclParserBase`
(`superClass = VhdlDeclParserBase`), which limits how deeply rules can nest. Its
rules, in outline:

- `designFile : designUnit+ EOF` — a file needs at least one design unit, so an
  empty or comment-only file is a syntax error.
- `designUnit : contextItem* libraryUnit` — `library`, `use`, and `context`
  clauses, then one of `entityDecl`, `architectureDecl`, `packageDecl`,
  `packageInstDecl`, `packageBodyDecl`, `configurationDecl`, or `contextDecl`.
- `entityDecl : ENTITY identifier IS genericClause? portClause? BODY_BLOB` — the
  generic and port clauses are parsed; the rest of the entity is the body token. A
  `generic` or `port` that VhdlBodySkipper could not pass as a clause (not followed
  by `(`, repeated, or out of order) is reported by the skipper, so the parser does
  not run on such a file.
  Architecture, package body, configuration, and context declarations are a
  header followed by `BODY_BLOB`.
- `packageDecl : PACKAGE identifier IS packageHeader? packageItem* END PACKAGE? identifier? SEMI`
  — package declarations are passed through by the skipper and parsed item by
  item; `packageHeader` is a VHDL-2008 generic clause with an optional generic map
  (`genericMapAspect : GENERIC MAP parenGroup`).
- `packageInstDecl : PACKAGE identifier IS NEW typeMark genericMapAspect? SEMI` and
  `subprogramInstDecl : (FUNCTION | PROCEDURE) designator IS NEW subprogramName signature? genericMapAspect? SEMI`
  — a package instantiation design unit is documented as a package (see Extraction Semantics);
  nested package instantiations and subprogram instantiations are not documented, but their shape
  is checked, so a generic map
  whose `generic map` is not followed by `(` (or any other malformed instantiation) is
  a syntax error. `subprogramName` is a name or operator symbol, optionally selected
  by library or package names, and `signature` is `[t1, t2 return r]`.
- `interfaceList` holds `interfaceObject` (optional class, identifier list, optional
  mode, subtype text, optional `bus`, optional default), `interfaceType`,
  `interfaceSubprogram`, and `interfacePackage` (the VHDL-2008 generic forms). An
  `interfaceType` may carry a VHDL-2019 formal type definition after `is` (for example
  `type T is (<>)`, `type T is range <>`, or `type T is private`), matched as verbatim
  `formalTypeText` up to the `;` or `)` that ends the element and not documented. A
  semicolon after the last element is a syntax error.
- `packageItem` is one of `typeDecl` (full or incomplete), `subtypeDecl`,
  `constantDecl` (with or without a value), `signalDecl`, `sharedVariableDecl`
  (`SHARED VARIABLE identifierList COLON subtypeText (VAR_ASSIGN valueText)? SEMI`), `aliasDecl`
  (`ALIAS aliasDesignator (COLON aliasSubtypeText)? IS valueText SEMI`, where the designator is an
  identifier, operator symbol, or character literal and `aliasSubtypeText` stops at `is`),
  `attributeDecl` (`ATTRIBUTE identifier COLON typeMark SEMI`), `componentDecl`, `subprogramDecl`,
  `subprogramInstDecl`, a nested `packageDecl` or `packageInstDecl`, or `otherDecl`
  (non-shared variable, file, disconnect, use, and group declarations and attribute specifications,
  which have `of` after the attribute name; accepted but not documented).
- `architectureItem : (typeDecl | subtypeDecl | constantDecl | signalDecl) EOF` — a second entry rule, used for one
  declaration located by VhdlBodySkipper directly in an architecture's declarative part.
  `signalDecl : SIGNAL identifierList COLON subtypeText signalKind? (VAR_ASSIGN valueText)? SEMI`, with
  `signalKind : REGISTER | BUS`, is shared with `packageItem`.
  `subtypeText` stops at `bus` and `register`, so the signal kind is not part of the type name.
- `subprogramSpec` covers `pure`/`impure` functions and procedures with an optional
  VHDL-2008 generic list (`subprogramHeader`) and an optional `parameter` keyword
  before the parameter list. The return part of a function is `returnText`: the
  return subtype indication (type mark, resolution indication, and constraint, for
  example `std_logic_vector(7 downto 0)`, `integer range 0 to 7`, or
  `resolved bit`). It runs to the `;` of a declaration, the `)` that closes an
  interface list, or the `is` of a generic subprogram default. Outside parentheses it
  also stops at the reserved words that begin a declaration or end a construct
  (for example `function`, `constant`, `signal`, `begin`, and `end`), which cannot
  occur in a subtype indication, so that a missing semicolon is reported as a syntax
  error instead of joining the next declaration to the return subtype.
- Text that is reported verbatim is matched as a run of tokens with balanced
  parentheses instead of being parsed: `subtypeText`, `returnText`, `valueText`,
  `typeDefinition` (physical definitions run to their typed `end`; a record definition is a
  sequence of `recordElement : identifierList COLON subtypeText SEMI` up to `end record`), and
  `skipToSemi`. A protected type definition is also reported verbatim, but it is
  matched item by item: an optional VHDL-2019 generic header (`packageHeader`), then
  `subprogramDecl`, `subprogramInstDecl`, or `protectedOtherItem` (attribute
  specifications, use clauses, and VHDL-2019 private variable and alias declarations,
  accepted up to their `;`; such an item cannot start with a reserved word that starts
  a subprogram or a generic clause), up to `end protected`. The subprogram declarations
  of a protected type, with their generic and parameter lists, are therefore checked
  like those of a package. No verbatim run can match `BODY_BLOB`, so a declaration can
  never swallow a collapsed body. As a consequence, these texts are not checked for
  expression syntax. Only the tokens are checked, as valid characters by
  VhdlBodySkipper, and the round parentheses, which must be balanced and nested at
  most 256 levels deep.

### Extraction Semantics

The tree walk reproduces the following rules for each model field:

- **Entity name and doc**: `identifier` text; preceding doc comment of the `entity` line.
- **Generic**: an `interfaceObject` with no class or `constant`, no mode or `in`, and no `bus`; one
  record per identifier; type and default are source text; inline doc from the line of the last token.
- **Port**: class absent or `signal` gives the direction from the mode (none and `in` give `IN`,
  `linkage` gives `LINKAGE`); class `constant` with mode none or `in` gives `IN`; `variable` and `file`
  ports are dropped. The default value is source text, or null when there is none.
- **Architecture**: `identifier` text; the entity name is the entity reference with its tokens joined
  (no whitespace).
- **Architecture internals**: for each item span whose `BodyStartIndex` equals the start index of the
  architecture's `BODY_BLOB`, a process gives a `VhdlProcessDecl` (label text and the preceding doc
  comment of the label line), and a declaration is parsed with `architectureItem` and gives a type or
  subtype (as for a package), constants (as for a package), or signals (type and default value as
  source text, one record per identifier, preceding doc comment). An item that fails to parse is left
  out without an error. Internals are collected whether or not they are documented.
- **File doc**: the first `--!` line whose text starts with the `@file` tag, expanded to its whole
  contiguous `--!` block and parsed with `ParseDocCommentLines` (which drops `@file` lines); null when
  the file has none.
- **Package**: name and doc, the constant generics of its `packageHeader` (as for an entity), then
  each top-level `packageItem`; nested packages and instantiations are not visited.
- **Package instantiation** (design unit): a `VhdlPackageDecl` with the name and preceding doc comment,
  no members, and `Instantiation` holding the `typeMark` text (tokens joined) and the source text of the
  `genericMapAspect` (null when absent).
- **Type**: `typeDecl` with `IS typeDefinition`; the definition is source text; incomplete types are
  ignored. Each `recordElement` gives one `VhdlRecordFieldDoc` per identifier, with the subtype as
  source text and the inline doc from the line of the element's `;`.
- **Protected type** (in a package or an architecture): `IsProtected` is set when the definition holds
  `protected`; the constant generics of its `packageHeader` are parsed as for an entity; each
  `protectedItem` holding a `subprogramDecl` gives one method, parsed as a package subprogram (name,
  kind, signature, parameters, parameter types, return type) with the `--!` block directly above the
  item's first line as its doc. A method that starts on the line where the type header or the previous
  item ends has no line of its own above it, so it gets no doc (the block above that line documents the
  type or the previous item). Subprogram instantiations and the other protected items are not collected.
  A protected type body is never parsed: VhdlBodySkipper collapses it.
- **Signal, shared variable**: one `VhdlOtherDecl` per identifier, with type and default value as
  source text and the preceding doc comment. **Alias**: the designator text, the subtype (or null), and
  the aliased name with its signature as source text. **Attribute**: the name and the type mark.
- **Subtype**: `subtypeText` source text.
- **Constant**: type and value are source text; the value is null for a deferred constant; one record
  per identifier.
- **Component**: name and doc, and its generics and ports exactly as for an entity.
- **Subprogram**: the name is the identifier, or the operator symbol with its quotes; the signature is
  the source text of `subprogramSpec` (including `pure`/`impure`); the return type is the source text of
  `returnText`. The parameter types are the source text of the `subtypeText` of every `interfaceObject`
  of the parameter list, once per identifier, file parameters included.
- **Parameter mode**: the class keyword (`SIGNAL`, `VARIABLE`, `CONSTANT`, as written) and the direction
  (`IN`, `OUT`, `INOUT`, `BUFFER`, as written; `linkage` gives none) joined with a space; `file`
  parameters are dropped. The default value is source text, or null when there is none.

"Source text" means the characters of the original file from the start of the rule's
first token to the end of its last token, so case, spacing, and line breaks are kept, with
every comment inside the range removed (`GetSourceRange`). A subprogram signature is the one
exception: it is shown as a code block exactly as written, comments included (`GetRawSourceRange`).

### Key Methods

**VhdlAstParser.Parse** (internal static): Parses the text of a single VHDL source
file and returns its declaration model. The parser never reads the file system: the
caller reads the file (VhdlGenerator reads it through the scope that decides which
files may be read) and passes its text.

- *Parameters*: `string filePath` — the path of the `.vhd` or `.vhdl` source file, used
  only to name the file in error messages and in the returned model; `string
  sourceText` — the text of the file.
- *Returns*: `VhdlFileModel` — all entities, architectures, and packages found in the
  file.
- *Preconditions*: `filePath` and `sourceText` are not null (`ArgumentNullException`
  otherwise).
- *Postconditions*: the returned `VhdlFileModel` contains all top-level entity,
  architecture, and package declarations found in the file, in source order, with
  associated doc comments; never returns null.
- *Algorithm*:
  1. Split `sourceText` into `string[] lines` after normalizing line endings to LF.
  2. Create one `CollectingErrorListener` that collects the errors of every stage.
  3. Lex: create a `VhdlLexer` over `new AntlrInputStream(sourceText)` (UTF-16
     indexes, matching the string slicing of `GetSourceRange`), replace its error
     listeners with the collecting listener, call `GetAllTokens()`, and append the
     lexer's end-of-file token so that errors at the end of the file show `<EOF>`.
  4. Collapse: call `VhdlBodySkipper.Collapse(tokens)` and add its structural errors
     to the collecting listener. When the skipper reported any error, call
     `ThrowIfErrors(filePath)` now: the parser is never run on a token list the
     skipper rejected, because it may nest deeply enough to overflow the recursive
     parser.
  5. Parse: create a `VhdlDeclParser` over
     `new CommonTokenStream(new ListTokenSource(collapsed.Tokens))`, replace its
     error listeners with the collecting listener, and call `designFile()`. When
     `VhdlDeclParserBase` cancels the parse with a `ParseCanceledException` (rules
     nested too deeply), it has already reported the error to the listener, so
     `ThrowIfErrors(filePath)` turns it into the usual `InvalidOperationException`.
  6. Call `ThrowIfErrors(filePath)` so that any lexer or parser error throws
     before the tree is walked.
  7. Create a `VhdlVisitor` with the source text, lines, input tokens, and
     `collapsed.ArchitectureItems` and call `Walk(tree)`; return a `VhdlFileModel`
     built from its collected lists, with `FileDoc` from `ExtractFileDocComment`.

**VhdlDeclParserBase** (public abstract class in
`src/ApiMark.Vhdl/VhdlAst/Grammar/VhdlDeclParserBase.cs`, base class of the generated
`VhdlDeclParser`): Guards the recursive-descent parser against stack exhaustion. Every
recursive rule is covered, for example nested package declarations (`packageDecl`
inside `packageItem`), parenthesized text (`parenGroup`), and the interface lists of
generic subprograms.

- `MaxRuleDepth = 1000` (internal constant) — deepest rule nesting accepted. Legitimate
  code needs about 270 levels at the skipper's limit of 256 parentheses; the parser was
  measured to overflow a 1 MB stack at about 4,400 levels.
- `EnterRule` override: when 1000 rules are already entered, reports
  `declarations are nested too deeply (parser limit of 1000 levels)` to the error
  listeners at the current token and throws `ParseCanceledException` (which the
  generated `catch (RecognitionException)` blocks do not catch); otherwise counts the
  rule and calls the base method.
- `ExitRule` override: calls the base method and decrements the count. `Reset` override:
  clears the count.
- Public only because the ANTLR C# target generates a public parser; not thread-safe
  (one parser per input).

**VhdlAstParser.VhdlVisitor** (private sealed nested class): Walks the declaration
parse tree explicitly (it does not derive from a generated visitor; no visitor or
listener classes are generated). `Walk` iterates `designUnit().libraryUnit()` and
dispatches entity, architecture, and package declarations to `VisitEntity`,
`VisitArchitecture`, `VisitPackage`, and `VisitPackageInstantiation`. Package bodies,
configurations, and contexts are ignored.

**VhdlVisitor.VisitEntity / VisitArchitecture / VisitPackage** (private): Collect one
declaration each, following the Extraction Semantics table. `VisitPackage` calls
`ParsePackageItem` for each top-level item, which dispatches type (`AddTypeDeclaration`, shared
with architecture items), subtype, constant (`ParseConstantDeclaration`), component (generics and
ports through `ParseGenerics` and `ParsePorts`), subprogram (`ParseSubprogramDecl`), and signal,
shared variable, alias, and attribute (`ParseOtherDeclaration`) declarations; all other items are
ignored. `VisitPackageInstantiation` records a package instantiation design unit as a package.
`VisitArchitecture` collects the architecture's internals from the item spans of its body.

**VhdlVisitor.ParseArchitectureItem** (private): Parses one declaration span. It copies
the span's default-channel tokens (`new CommonToken(token)`, so the file's tokens are not
modified), creates a fresh `VhdlDeclParser` over
`new CommonTokenStream(new ListTokenSource(copies))` (which supplies the end-of-file
token) with a `BailErrorStrategy` and a fresh `CollectingErrorListener`, and calls
`architectureItem()`. On a `ParseCanceledException` (a syntax error, or rules nested too
deeply) or a recorded error (`CollectingErrorListener.HasErrors`) the item is skipped
silently, because architecture bodies are not validated; otherwise it maps the item as
described under Extraction Semantics. Each item is parsed once over its own tokens, so
the work stays linear in the size of the file.

**VhdlVisitor.ParseGenerics** (private): Converts the `GenericClauseContext` of an entity,
component, generic package, or protected type (or null) into `List<VhdlGenericDoc>`; skips elements that
`IsConstantGeneric` rejects and expands identifier lists.

**VhdlVisitor.ParsePorts / ParsePortInterfaceDeclaration** (private): Convert the
`PortClauseContext` of an entity or component (or null) into `List<VhdlPortDoc>`; each
`InterfaceElementContext` yields zero or more records with the direction from
`ExtractPortDirection` (`IN`, `OUT`, `INOUT`, `BUFFER`, or `LINKAGE`) and the default value.

**VhdlVisitor.AddTypeDeclaration** (private): Appends a full type declaration of a package or an
architecture item to the type list: its definition, record fields, and, for a protected type,
`IsProtected`, the generics of its `packageHeader`, and the methods from `ParseProtectedTypeMethods`.
An incomplete type declaration (no `is`) is left out.

**VhdlVisitor.ParseProtectedTypeMethods** (private): Converts the `subprogramDecl` items of a protected
type definition into `VhdlSubprogramDecl` methods with `ParseSubprogramDecl`, in source order, tracking
the last line of the type header and of each item; a method whose first line is not below that line gets
no doc comment, because the `--!` block above its line documents something else. Any other definition
yields no methods.

**VhdlVisitor.ParseSubprogramDecl** (private): Converts a `SubprogramSpecContext`
into a `VhdlSubprogramDecl` (name, kind, signature, parameters from
`ExtractFormalParameters`, parameter types from `ExtractParameterTypes`, return type for functions, and
the preceding doc comment of the owning package item, architecture item, or protected type item).

**VhdlVisitor.ExtractFormalParameters** (private): Converts a `ParameterPartContext`
(or null) into `List<VhdlParamDecl>`; `ExtractClassText` and `ExtractModeText` give
the two parts of the mode string.

**VhdlVisitor.ExtractParameterTypes** (private): Converts a `ParameterPartContext` (or null) into the
list of the source text of every parameter's subtype indication, one per identifier, file parameters
included, so overloads can be told apart by their type profile.

**VhdlVisitor.GetSourceRange** (private): Returns the text of the original file from
`ctx.Start.StartIndex` to `ctx.Stop.StopIndex` for a `ParserRuleContext`, without the
comments in that range. It finds the first lexer token of the range by binary search on
`StartIndex` (the tokens are in source order), then copies the text between the tokens on the
`COMMENTS` channel, so the work is proportional to the number of tokens in the range. Each comment
is removed and the whitespace around it is kept. A record element's `--!` description is shown
in its own column, so it must not appear in the record's definition too.

**VhdlVisitor.GetRawSourceRange** (private): Returns
`sourceText[ctx.Start.StartIndex..(ctx.Stop.StopIndex + 1)]`, comments included; used only
for subprogram signatures.

**VhdlAstParser.CollectingErrorListener** (private sealed class): Error listener
that accumulates errors instead of writing them to `Console.Error`.

- Implements both `IAntlrErrorListener<int>` (lexer) and `IAntlrErrorListener<IToken>`
  (parser); each error is recorded as `line L:C message`. Only the first
  `MaxReportedErrors` (100) errors are kept; every error is counted, so the memory used
  stays bounded however many errors a file has.
- **AddErrors**: adds the errors the skipper kept, which use the same format, and the
  number of further errors the skipper counted but did not keep.
- **ThrowIfErrors**: throws `InvalidOperationException` with the message
  `VHDL syntax errors in '<file>': <error>; <error>; ...` when at least one error was
  recorded, listing the kept errors (at most `MaxReportedErrors`) in the order recorded,
  and then `; ... and N more errors` (`error` when N is 1) when more were counted;
  no-op otherwise.

**Preceding doc comment extraction** (`ExtractPrecedingDocComment`): walk backward
from `declarationLine - 1`, collecting consecutive lines that begin with `--!` after
trimming (`GetDocCommentText`, which returns the text after the prefix with its
whitespace kept); return null when the block holds an `@file` line (it
documents the file, never the declaration below it); otherwise reverse the lines,
dedent them (`Dedent`) and parse them with `ParseDocCommentLines`.

**File doc comment extraction** (`ExtractFileDocComment`): find the first `--!` line
whose text is the `@file` tag (`IsFileTag`: `@file` alone or followed by whitespace),
expand it to its contiguous `--!` block, dedent it (`Dedent`), and parse the block with
`ParseDocCommentLines`.

**Dedent** (private static): removes the smallest leading whitespace of the non-blank
lines from every line of a block and turns whitespace-only lines into empty lines. The
usual `--! text` style gives unindented text, as the former per-line trimming did, while
deeper indentation (a nested list item, indented code) is kept relative to the block, and
a block indented as a whole (`--!     text`) does not become an indented code block.

**Inline trailing comment extraction** (`ExtractInlineTrailingComment`): scan the
raw line at the given line number for the last `--!` occurrence and use the text
after the marker as the summary.

**VhdlAstParser.ParseDocCommentLines** (private static): Parses a list of `--!` comment
lines into a `VhdlDocComment`, recognizing `@brief`, `@param`, `@return`, and `@test` tags.

- `@brief <text>` → `Summary`
- `@param <name> <description>` → `VhdlParamDoc` entry in `Params`. The name ends at the first space
  (`FindParamNameEnd`), except that a name starting with `\` is an extended identifier, which may contain
  spaces: it ends just after its closing backslash, and a doubled `\\` inside it is part of the name. So
  `@param \my name\ The value.` documents the parameter `\my name\`. An extended name without a closing
  backslash falls back to the first-space rule.
- `@return <text>` → `Returns`
- `@test <text>` → one entry in `Tests`, in source order (`IsTestTag` accepts `@test` alone or followed
  by whitespace, so `@testing` stays text); a `@test` line without text is dropped. `@test` lines never
  reach `Details`.
- `@file` lines are dropped (`IsFileTag`); they only mark the file-level block.
- Non-tagged lines → `Details` (or `Summary` when no `@brief` is present)

Tags are recognized on the line with its leading whitespace removed, so an indented tag line is still a
tag.

Details lines keep their line structure (joined with `\n`); single line breaks are not turned into
Markdown hard breaks, because `--!` prose is usually wrapped over several lines. Removing the `@test`
lines leaves a preceding abstract as its own paragraph.

Label paragraphs (`ConvertInlineDoxygenLines`): outside fenced code blocks, after inline conversion, a
line whose trimmed text matches `EmphasisLabelRegex` — solely `**Label**`, `__Label__`, `*Label*`, or
`_Label_`, with an optional `:` inside or after the closing marker and no marker character inside the
label — is preceded by an inserted empty line when the previous output line is not blank and no list is
open (`inList` clear), and followed by an inserted empty line when its next source line is not blank. The
label then renders as its own paragraph instead of joining the text before or after it under soft-break
rules; a label directly after a list item stays a continuation of that item, as in Markdown. Lines with
other text around the emphasis, and lines inside fences, are left unchanged.

List blocks (`ConvertInlineDoxygenLines`): outside fenced code blocks, a line matching `ListItemRegex`
(optional indentation, then `-`, `*`, `+`, `N.` or `N)` with one to nine digits, whitespace and text) is a
list item. An `inList` flag is set on an item and cleared on a blank line or a fence. Before an item that
is not already in a list, an empty line is inserted when the previous output line is not blank, so the
list starts its own block instead of joining the preceding paragraph. Items keep one line each and their
dedented indentation, so nested items stay nested. A non-blank, non-item line inside a list is a
continuation of the item (the flag stays set), as in Markdown. A list already preceded by a blank line,
or by a label line (which already gets an empty line), is unchanged.

Inline Doxygen commands (`@b`/`\b` → `**`, `@em`/`@e`/`@a` → `*`, `@c`/`@p` → backticks) are converted
by `ConvertInlineDoxygen` in summaries, parameter, return, and test descriptions, details, and trailing port
comments. Single-word arguments only; trailing punctuation stays outside the markers; text inside code
spans and fenced blocks and commands preceded by a word character (e-mail addresses) are left untouched.

In details, `@code` / `@code{.lang}` … `@endcode` become fenced blocks and a bare opening fence gets a
language. The language is sanitized to letters, digits, and `+#-_` and defaults to `vhdl`.

### Provenance

`VhdlDeclParser.g4` was written by DEMA Consulting as a clean-room implementation and is licensed under the MIT License.
It was written from knowledge of the VHDL-2008 language (and of the VHDL-2019 formal type definitions of generic types)
and from ApiMark's own hand-written code, tests, and documentation, without access to the third-party grammar previously
used by ApiMark (which was removed before the work began) or to any other published VHDL grammar. Its rules are
structured for declaration extraction and named independently. The statement of sources is kept in
`src/ApiMark.Vhdl/VhdlAst/Grammar/PROVENANCE.md`.

### Error Handling

- Errors from all three stages are collected by `CollectingErrorListener` and thrown
  together as one `InvalidOperationException` by `ThrowIfErrors` before the tree is
  walked, so a partially recovered parse tree never produces output. The message
  lists at most the first 100 errors, followed by `; ... and N more errors` when more
  were recorded. Only those first errors are kept (by the listener and by the
  skipper) and the rest are counted, so the message size and the memory used stay
  bounded:
  - parser syntax errors in the declaration structure of design-unit headers, entity
    generic and port clauses, package declarations, and context clauses (including a
    trailing semicolon in an interface list and an empty file; verbatim type and value
    texts are not parsed);
  - VhdlBodySkipper errors: an invalid character or an unterminated block comment
    anywhere in the file (listed first), a design unit not closed before the end of
    the file, a design-unit `end` while a construct is still open, an end clause in a
    body that is not terminated by its semicolon, and parentheses
    nested deeper than 256 levels in the tokens passed to the parser. These are
    thrown right after the collapse step, before the parser runs,
    so parser errors for such a file are not listed (the file is already invalid,
    and parser errors after a broken body would be noise);
  - the `VhdlDeclParserBase` nesting error when parser rules nest deeper than 1000
    levels (for example thousands of nested package declarations).
- An architecture item that fails its own parse (`architectureItem`) is left out
  without an error and does not affect the rest of the file.
- Deeply nested input therefore always ends in an `InvalidOperationException` and can
  never overflow the call stack, which in .NET would end the whole process.
- Statements inside design-unit bodies are not parsed, so statement-level syntax
  errors there are not reported.
- `ArgumentNullException` when `filePath` or `sourceText` is null. The parser does no
  file I/O; read failures are handled by `VhdlGenerator`, which logs them via
  `context.WriteError` and skips the file.
- Malformed or missing doc-comment blocks produce `null` optional fields in the
  resulting records rather than throwing.

### Dependencies

- **VhdlAstModel** (internal) — produces record instances (`VhdlFileModel`,
  `VhdlEntityDecl`, `VhdlArchitectureDecl`, `VhdlPackageDecl`, `VhdlTypeDecl`,
  `VhdlConstantDecl`, `VhdlSignalDecl`, `VhdlProcessDecl`, `VhdlComponentDecl`, `VhdlSubprogramDecl`, `VhdlParamDecl`,
  `VhdlPortDoc`, `VhdlGenericDoc`, `VhdlRecordFieldDoc`, `VhdlOtherDecl`, `VhdlPackageInstantiation`,
  `VhdlDocComment`, `VhdlParamDoc`) defined there.
- **VhdlLexer** (unit) — the generated `VhdlLexer` class that tokenizes the file.
- **VhdlBodySkipper** (unit) — `VhdlBodySkipper.Collapse`, which replaces design-unit
  bodies with body tokens, locates the items directly in architecture bodies, and
  reports structural errors.
- **VhdlDeclParser** (generated from this unit's grammar) — the `VhdlDeclParser`
  class and its context types, derived from this unit's `VhdlDeclParserBase`.
- **Antlr4.Runtime.Standard** (NuGet OTS) — provides `AntlrInputStream`,
  `ListTokenSource`, `CommonTokenStream`, `CommonToken`, `Parser`, `ParserRuleContext`,
  `BailErrorStrategy`, `ParseCanceledException`, and the error listener interfaces.

### Callers

- **VhdlGenerator** — calls `VhdlAstParser.Parse(filePath, sourceText)` once per matched
  source file it read.
