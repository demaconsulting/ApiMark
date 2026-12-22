## VhdlAstParser

### Verification Approach

`VhdlAstParser` is verified with unit tests in `test/ApiMark.Vhdl.Tests/VhdlAstParserTests.cs` that parse fixture files
(`counter.vhd`, `mux.vhd`, `common_types.vhd`, `inverter_tb.vhd`, `sequencer.vhd`, `mode_select.vhd`) and short VHDL
sources written by the tests to temporary `.vhd` files, and assert on the resulting `VhdlFileModel` or on the message of
the thrown exception. The real VhdlLexer, VhdlBodySkipper, and generated VhdlDeclParser run on the ANTLR4 runtime as
real dependencies; no mocking or stubbing is applied, so the tests verify the whole parsing pipeline as used by
VhdlGenerator. The lexer and the body skipper also have their own unit tests (see *VhdlLexer* and *VhdlBodySkipper*).
The parser takes the text of a file rather than reading it, so the tests read each file with a small helper
(`ParseFile`) and pass the path and its text, as VhdlGenerator does after reading the file through its source scope.

### Test Environment

Standard .NET test runner (`dotnet test`). No external tools, services, or privileged
configuration are required. Tests that parse inline sources need write access to the temporary
directory; each test deletes its file.

### Acceptance Criteria

- `VhdlAstParser.Parse` returns a non-empty entities list from the counter fixture file.
- The counter entity has at least one generic declared and parsed correctly.
- The counter entity has at least one port declared and parsed correctly.
- The preceding `--!` block comment on the counter entity is extracted and the Summary field
  is populated.
- At least one port has an inline `--!` trailing comment parsed into a `VhdlDocComment`.
- A file with two architecture bodies returns two `VhdlArchitectureDecl` records.
- A package declaration returns a `VhdlPackageDecl` with populated Types, Constants,
  Components, and Subprograms collections.
- The generics of a generic package, the elements of a record type (one per name, with the inline
  `--!` comment of their line), the generics and ports of a component, and the signal, shared variable,
  alias, and attribute declarations of a package are reported; an attribute specification is not.
- A package instantiation design unit is reported as a package with its doc comment, the generic
  package name, and the generic map (or none); a package instantiation inside a package is not reported.
- The methods of a protected type in a package or an architecture (`pure` and `impure` functions and
  procedures, overloads included) are reported in source order with their kind, signature, parameters,
  parameter types, return type, and only the `--!` block directly above them; the generics of a VHDL-2019
  protected type are reported, and its subprogram instantiations are not; comments and strings holding
  `end protected` do not end the type; a protected type without methods, ended with or without its name, has
  no methods; and the protected type body is not reported.
- The parameter types of a subprogram are reported as written, one per name, including file parameters.
- Port and parameter default values are reported as written, or null when absent.
- Type texts, default and constant values, type definitions, and generic maps equal the source text,
  including case, spacing, and line breaks, without the comments inside them; signatures equal the
  source text exactly.
- Port directions, generic filtering, and parameter mode strings follow the extraction semantics in
  the VhdlAstParser design.
- VHDL-2008 declarations (generic types, subprograms, and packages; generic packages; package and
  subprogram instantiations; subprogram generic lists; extended identifiers; bit-string literals; block
  comments; tool directives; VHDL-2008 generate statements) and VHDL-2019 formal generic type
  definitions are accepted.
- Body contents (statements, local packages) are neither documented nor syntax-checked, apart from the
  architecture internals below.
- The types, subtypes, constants, and signals directly in an architecture's declarative part and its
  labeled processes are parsed with their preceding doc comments, documented or not; the unlabeled
  process and the items nested in a function body or a generate are not; an architecture item the
  grammar does not accept (a protected type body, a signal without a type) is left out without an error.
- The first `--!` block with an `@file` line becomes the file documentation without the `@file` line and
  is never attached to the declaration that follows, even when no blank line separates them; a file
  without such a block has no file documentation.
- `@test` lines of a doc comment are collected, in source order and with inline commands converted,
  into the test descriptions and never appear in the details text; a `@test` line without text is
  dropped, and a word such as `@testing` stays text.
- An `@param` name that starts with `\` is the whole extended identifier up to its closing backslash,
  including spaces and doubled backslashes; the rest of the line is the description.
- A details line holding only a bold or emphasis label (with or without a colon, including one
  produced by `@b`) is preceded by a blank line when it directly follows a non-blank line outside a
  list, and followed by a blank line when a non-blank line follows it; wrapped prose, a label already
  separated by blank lines, and fenced code lines are unchanged.
- Doc comment lines are dedented by the indentation common to the block, so nested list items keep their
  relative indentation and a block indented as a whole is not turned into indented code. A bullet
  (`-`, `*`, `+`) or ordered (`1.`, `2)`) list item directly after a text line outside a list gets a
  blank line before it; items stay one per line; a list already preceded by a blank line is unchanged.
- Syntax errors in the declaration structure of parsed declarations (including a malformed optional
  generic, port, parameter, or generic map clause in an entity or component header, a package header,
  an instantiation, a subprogram declaration, or a protected type, which is never skipped as part of a
  body or a verbatim text), invalid characters and
  unterminated block comments anywhere in the file, unclosed design units, end clauses without their
  semicolon, design-unit end clauses with a construct still open, and empty files throw
  `InvalidOperationException` with a message that starts with `VHDL syntax errors in '`. The verbatim
  type and value texts are not syntax-checked.
- The error message lists at most 100 errors, followed by `... and N more errors` when more were found,
  with the correct total for 20,000 errors.
- Excessive nesting (more than 256 parenthesis levels outside a body in a package constant, an entity
  generic default, an entity port type, or an architecture header, or 10,000 nested package
  declarations) throws `InvalidOperationException` and never overflows the call stack; nesting at the
  parenthesis limit and 300 nested packages (below the parser's limit of 1000 rule levels) parse.

### Test Scenarios

**Parser returns entity from fixture file**: Verifies that `VhdlAstParser.Parse` applied to
the `counter.vhd` fixture returns a `VhdlFileModel` with a non-empty entities list.
This scenario is tested by `VhdlAstParser_Parse_FixtureFile_ReturnsEntity`.

**Entity has generics**: Verifies that the counter entity in the parsed model has at least
one generic, confirming that generic declarations are extracted from the parse tree.
This scenario is tested by `VhdlAstParser_Parse_FixtureFile_EntityHasGenerics`.

**Entity has ports**: Verifies that the counter entity in the parsed model has at least one
port, confirming that port declarations are extracted from the parse tree.
This scenario is tested by `VhdlAstParser_Parse_FixtureFile_EntityHasPorts`.

**Entity doc comment is parsed**: Verifies that the preceding `--!` block comment on the
counter entity is extracted and associated with the entity's Summary field in the model.
This scenario is tested by `VhdlAstParser_Parse_FixtureFile_EntityDocCommentParsed`.

**Ports have inline doc comments**: Verifies that at least one port has an inline `--!`
trailing comment that is parsed into a `VhdlDocComment` and associated with the port.
This scenario is tested by `VhdlAstParser_Parse_FixtureFile_PortsHaveInlineDocComments`.

**Multiple architectures parsed**: Verifies that parsing `mux.vhd`, which contains two
architecture bodies, returns a `VhdlFileModel` with exactly two `VhdlArchitectureDecl`
records.
This scenario is tested by `VhdlAstParser_Parse_MuxFixture_ParsesTwoArchitectures`.

**Architecture links to entity**: Verifies that parsing `mux.vhd` also returns a mux entity
declaration, confirming that entity and architecture bodies in the same file are both
captured.
This scenario is tested by `VhdlAstParser_Parse_MuxFixture_HasMuxEntity`.

**Package is returned**: Verifies that `VhdlAstParser.Parse` applied to `common_types.vhd`
returns a `VhdlFileModel` with at least one package declaration.
This scenario is tested by `VhdlAstParser_Parse_CommonTypesFixture_ReturnsPackage`.

**Package has type declarations**: Verifies that the parsed package contains exactly two
type declarations, confirming that full type declarations are extracted.
This scenario is tested by `VhdlAstParser_Parse_CommonTypesFixture_PackageHasTwoTypes`.

**Package has constant declarations**: Verifies that the parsed package contains exactly two
constant declarations.
This scenario is tested by `VhdlAstParser_Parse_CommonTypesFixture_PackageHasTwoConstants`.

**Constants have doc comments**: Verifies that at least one constant has a preceding `--!`
doc comment extracted into its `Doc` field.
This scenario is tested by `VhdlAstParser_Parse_CommonTypesFixture_ConstantsHaveDocComments`.

**Package has component declaration**: Verifies that the parsed package contains exactly one
component declaration.
This scenario is tested by `VhdlAstParser_Parse_CommonTypesFixture_PackageHasOneComponent`.

**Package has two subprograms**: Verifies that the parsed package contains exactly two
subprogram declarations.
This scenario is tested by `VhdlAstParser_Parse_CommonTypesFixture_PackageHasTwoSubprograms`.

**Function identified by kind**: Verifies that the `to_natural` subprogram has
`VhdlSubprogramKind.Function` as its kind.
This scenario is tested by `VhdlAstParser_Parse_CommonTypesFixture_ToNaturalIsFunction`.

**Procedure identified by kind**: Verifies that the `clear_vector` subprogram has
`VhdlSubprogramKind.Procedure` as its kind.
This scenario is tested by `VhdlAstParser_Parse_CommonTypesFixture_ClearVectorIsProcedure`.

**Function has one parameter**: Verifies that `to_natural` has exactly one formal parameter.
This scenario is tested by `VhdlAstParser_Parse_CommonTypesFixture_ToNaturalHasOneParameter`.

**Function return type extracted**: Verifies that `to_natural` has `ReturnType` equal to
`"NATURAL"`.
This scenario is tested by `VhdlAstParser_Parse_CommonTypesFixture_ToNaturalHasReturnTypeNatural`.

**Procedure has one parameter**: Verifies that `clear_vector` has exactly one formal
parameter.
This scenario is tested by `VhdlAstParser_Parse_CommonTypesFixture_ClearVectorHasOneParameter`.

**Procedure return type is null**: Verifies that `clear_vector` has a null `ReturnType`,
confirming that procedures do not carry a return type.
This scenario is tested by `VhdlAstParser_Parse_CommonTypesFixture_ClearVectorHasNullReturnType`.

**Doc @param entry extracted**: Verifies that the doc comment on `to_natural` contains a
`VhdlParamDoc` entry matching the `@param` tag in the source.
This scenario is tested by `VhdlAstParser_Parse_CommonTypesFixture_ToNaturalDocHasParamEntry`.

**Extended @param name with a space**: Verifies that `@param \my name\ The value.`,
`@param \a\\b\ The escaped one.`, and the name-only `@param \only name\` record the names `\my name\`,
`\a\\b\`, and `\only name\` with the descriptions `The value.`, `The escaped one.`, and an empty
description, matching the parameters.
This scenario is tested by `VhdlAstParser_Parse_ExtendedParamTagWithSpace_NameEndsAtClosingBackslash`.

**Doc @return entry extracted**: Verifies that the doc comment on `to_natural` has a
non-null `Returns` field matching the `@return` tag in the source.
This scenario is tested by `VhdlAstParser_Parse_CommonTypesFixture_ToNaturalDocHasReturnEntry`.

**Invalid VHDL throws InvalidOperationException**: Verifies that calling `VhdlAstParser.Parse`
on a file containing deliberately invalid VHDL syntax throws `InvalidOperationException`,
confirming that syntax errors are detected and surfaced rather than silently producing corrupt
output.
This scenario is tested by `VhdlAstParser_Parse_InvalidVhdl_ThrowsInvalidOperationException`.

**Inline emphasis**: Verifies `@b`, `\em`, `@c`, `@a`, and `@e` convert to Markdown in brief, details, and
port comments while backtick spans, fenced blocks, and e-mail-like text are untouched. Tested by
`VhdlAstParser_Parse_InlineEmphasisCommands_ConvertedToMarkdown`.

**Code block language**: Verifies `@code`, `@code{.py}`, and a bare fence in details become fences tagged
`vhdl`, `py`, and `vhdl`. Tested by `VhdlAstParser_Parse_CodeBlocks_FencedWithLanguage`.

**Test tags collected**: Verifies that parsing the `inverter_tb.vhd` fixture gives the entity the two
`@test` descriptions in source order and the details `**Test Abstract**\n\nDrives the input high and low
and checks the output.` (the label as its own paragraph), with no `@test` text. Tested by
`VhdlAstParser_Parse_TestTags_CollectedAndRemovedFromDetails`.

**Label line followed by text**: Verifies that `**Test Abstract**`, `__Inputs:__`, `*Note*:`, and
`@b Outputs`, each followed by a text line, are each followed by a blank line, while a label already
followed by a blank line, a label ending the block, and a `**fenced**` line inside a fenced block are
unchanged. Tested by `VhdlAstParser_Parse_LabelLineFollowedByText_SeparateParagraph`.

**Wrapped prose unchanged**: Verifies that wrapped prose lines, including lines that start or end with
emphasis or hold two emphasized words, are joined with single line breaks and no blank line is inserted.
Tested by `VhdlAstParser_Parse_WrappedProse_SoftBreaksUnchanged`.

**Lists in details from fixture**: Verifies that parsing the `mode_select.vhd` fixture gives the details
`The inverter supports these modes:\n\n- normal\n- inverted\n  - inverted with hold\n\nThe modes are
selected in this order:\n\n1. reset\n2. configure`. Tested by
`VhdlAstParser_Parse_DetailsWithLists_BlankLineBeforeListAndNestingKept`.

**Bullet list after text**: Verifies that the issue example with `-`, `*`, and `+` items directly after a
text line gets one blank line before the first item. Tested by
`VhdlAstParser_Parse_BulletListAfterText_BlankLineInserted`.

**Ordered list after text**: Verifies that `1.` and `2)` items directly after a text line get one blank
line before the first item. Tested by `VhdlAstParser_Parse_OrderedListAfterText_BlankLineInserted`.

**Nested list items**: Verifies that items indented by two and four spaces keep that indentation relative
to the outer items. Tested by `VhdlAstParser_Parse_NestedListItems_IndentationKept`.

**List after blank line unchanged**: Verifies that a list already separated from the text by a blank
`--!` line gets no second blank line. Tested by `VhdlAstParser_Parse_ListAfterBlankLine_Unchanged`.

**Uniformly indented comment**: Verifies that a block written as `--!     text` is dedented as a whole (no
indented code), its `@brief` is still recognized, and an indented continuation line of an item stays in
the list. Tested by `VhdlAstParser_Parse_UniformlyIndentedComment_DedentedNotCode`.

**Test tag inline commands and bare tags**: Verifies that `@c q` in a `@test` text becomes `` `q` ``,
that a bare `@test` line is dropped, and that a line starting with `@testing` stays in the details.
Tested by `VhdlAstParser_Parse_TestTagWithInlineCommand_Converted`.

**No test tags**: Verifies that the `counter.vhd` entity, documented without `@test` tags, has an empty
test list. Tested by `VhdlAstParser_Parse_DocCommentWithoutTestTags_TestsEmpty`.

**Type and value text preserved verbatim**: Verifies that a generic type with internal spaces, a
default value, a constant type, and a multi-line constant value are reported exactly as written. Tested
by `VhdlAstParser_Parse_TypeAndValueText_PreservedVerbatim`.

**Identifier-list ports**: Verifies that `a, b, c : out ...` gives three ports sharing the direction,
type, and inline doc comment. Tested by `VhdlAstParser_Parse_IdentifierListPorts_OneRecordPerIdentifier`.

**Port direction mapping**: Verifies the direction of ports with no mode, `in`, `linkage` (reported as
`LINKAGE`), `out`, `inout`, `buffer`, the `signal` class, `bus`, a default value, and the `constant` class,
that a `variable` port is skipped, and that the default value `'1'` is kept while a port without one has
none. Tested by `VhdlAstParser_Parse_PortModes_DirectionMapped`.

**Non-constant generics not reported**: Verifies that VHDL-2008 generic types, subprograms, and
packages and a `signal` generic are skipped while constant generics (with and without a default) are
reported. Tested by `VhdlAstParser_Parse_NonConstantGenerics_NotReported`.

**Formal generic type definitions**: Verifies that VHDL-2019 formal type definitions of generic types
(`type T is (<>)`, `type U is range <>`, `type R is range <> . <>`,
`type V is array (natural range <>) of type is private`, `type W is access type is private`,
`type P is private`, and `type M is mod <>` in a subprogram generic list) are accepted in an entity, a
generic package, and a generic subprogram and not reported, while the constant generics around them keep
their names, types, and default values (including a default with a parenthesized argument list), and the
entity port and the subprogram parameter are still extracted. Tested by
`VhdlAstParser_Parse_FormalGenericTypeDefinitions_AcceptedNotReported`.

**Formal generic type without the closing parenthesis**: Verifies that a generic clause ending in
`type T is (<>);` with no closing `)` still throws `InvalidOperationException`, so the formal type text
does not swallow the end of the generic clause. Tested by
`VhdlAstParser_Parse_FormalGenericTypeWithoutClosingParenthesis_ThrowsInvalidOperationException`.

**Parameter mode strings**: Verifies the mode string for each combination of class and direction
(for example `SIGNAL IN`, `VARIABLE OUT`, `CONSTANT`, `IN`, and an empty mode), `SIGNAL` for a
`linkage` parameter, and that a `file` parameter is not reported. Tested by
`VhdlAstParser_Parse_ParameterModes_CombineClassAndDirection`.

**Parameter type profile**: Verifies that a package subprogram reports the subtype of every parameter as written,
once per name of the identifier list `a, b`, including the `file` parameter and without modes, classes, or
default values, and that a function without parameters reports none. Tested by
`VhdlAstParser_Parse_OverloadedSubprograms_ParameterTypesReported`.

**Operator designator**: Verifies that an operator function `"+"` keeps the quotes in its name.
Tested by `VhdlAstParser_Parse_OperatorDesignator_NameKeepsQuotes`.

**Pure and impure signatures**: Verifies that the signature includes `pure` or `impure` and keeps line
breaks and spacing. Tested by `VhdlAstParser_Parse_PureImpureFunction_SignatureIncludesPurity`.

**Selected return type**: Verifies that a selected return type written with spaces is reported as written,
in the return type and in the signature. Tested by `VhdlAstParser_Parse_SelectedReturnType_CopiedVerbatim`.

**Constrained and resolved return subtypes**: Verifies that function return subtypes with an index
constraint, a range constraint, a resolution function, an element resolution, an operator designator, and a
constraint split over several lines are accepted, and that the return type and the signature are the source
text, with null for a procedure. Tested by `VhdlAstParser_Parse_ConstrainedReturnSubtype_ReturnTypeIsSourceText`.

**Generic subprogram with a constrained return**: Verifies that generic functions with a constrained return
subtype, with and without an `is <>` default, are accepted in an entity generic clause and that the constant
generic after them is reported. Tested by `VhdlAstParser_Parse_GenericSubprogramConstrainedReturn_Accepted`.

**Deferred constant**: Verifies that a deferred constant list gives one record per identifier with a
null value and the shared doc comment. Tested by `VhdlAstParser_Parse_DeferredConstant_ValueIsNull`.

**Incomplete type ignored**: Verifies that an incomplete type declaration is not reported while the
access type that follows it is. Tested by `VhdlAstParser_Parse_IncompleteType_NotReported`.

**Composite type definitions**: Verifies that protected, record, physical, and enumeration type
definitions are reported as the source text between `is` and the closing semicolon. Tested by
`VhdlAstParser_Parse_ProtectedRecordPhysicalTypes_DefinitionIsRawText`.

**Generic packages and instantiations**: Verifies that a generic package with a generic map, package
and subprogram instantiations, a nested package, undocumented declarations (alias, attribute, signal,
shared variable), and a package instantiation design unit are accepted; that the generic package is
reported with its constant generic `n` (the generic type is not), and the alias, attribute, signal, and
shared variable with their kinds, types, and values; that the design-unit instantiation is reported as a
second package with its generic package and generic map; and that the nested package and
instantiations are not reported. Tested by `VhdlAstParser_Parse_PackageGenericsAndInstantiations_Accepted`.

**Record fields**: Verifies that a record type reports one field per name (`b, c` give two fields) with
its subtype and the `--!` comment at the end of its line, that an ordinary `--` comment is no
documentation, and that comments are removed from the record and enumeration definitions while the
whitespace around them is kept. Tested by `VhdlAstParser_Parse_RecordType_FieldsReportedWithInlineDocs`.

**Package signals, shared variables, aliases, and attributes**: Verifies that a signal declaration with
two names and a default value, a shared variable, an alias with a subtype, an operator alias with a
signature, and an attribute declaration are reported with their kinds, types, values, and doc comments,
and that an attribute specification is not reported. Tested by
`VhdlAstParser_Parse_PackageOtherDeclarations_Reported`.

**Package instantiation**: Verifies that `package inst_pkg is new work.gen_pkg generic map (N => 8);` is
reported as a package with its `@brief`, the package name `work.gen_pkg`, the generic map text, and no
members, and that an instantiation without a generic map has none. Tested by
`VhdlAstParser_Parse_PackageInstantiation_ReportedAsPackage`.

**Instantiations and protected type items**: Verifies that package instantiations with and without a
generic map, subprogram instantiations with a signature, an operator designator, and a generic map, and a
protected type with a VHDL-2019 generic header and generic map, subprogram declarations (with the
`parameter` keyword), a subprogram instantiation, an attribute specification, a use clause, and VHDL-2019
private variable and alias declarations are accepted, that the protected type definition is reported
verbatim, that no instantiation is reported as a subprogram, and that only the design-unit
instantiation is reported as a package. Tested by
`VhdlAstParser_Parse_InstantiationsAndProtectedTypeItems_Accepted`.

**Protected type methods**: Verifies that a documented protected type in a package keeps its doc and verbatim
definition and reports its procedure, `impure` function, `pure` function, and two overloaded `set` procedures
in source order with their kind, signature, and the `--!` block directly above each (the second `set` has
none), that a `-- end protected counter_t;` comment and a `"end protected;"` default value do not end the type,
that the parameters, parameter types, return type, and `@param` and `@return` tags are parsed as for a package
subprogram, and that the package procedure after the type is still a package subprogram. Tested by
`VhdlAstParser_Parse_ProtectedTypeMethods_ParsedWithDocs`.

**Protected type without methods**: Verifies, for `end protected;` and `end protected empty_t;`, that a
protected type without items is reported as protected with no methods and no generics. Tested by
`VhdlAstParser_Parse_ProtectedTypeWithoutMethods_HasNoMethods`.

**Protected type method documentation**: Verifies that a method on the line of the type header (`type one_t is
protected procedure a; end protected;`) does not take the type's doc, that a method after another on the same
line gets no doc, and that a trailing `--!` comment documents neither its own method nor the next one. Tested by
`VhdlAstParser_Parse_ProtectedTypeMethodDocs_OnlyOwnPrecedingBlock`.

**Protected type generics and generic methods**: Verifies that the generic of a VHDL-2019 protected type is
reported with its type, default, and inline doc, that a generic method and a method with a `file` parameter are
reported (the file parameter only in the parameter types), and that a subprogram instantiation is not. Tested by
`VhdlAstParser_Parse_ProtectedTypeGenericsAndGenericMethods_Reported`.

**Protected type in an architecture**: Verifies that a documented protected type in an architecture is reported
with its documented method, and that its protected type body is not reported. Tested by
`VhdlAstParser_Parse_ArchitectureProtectedType_MethodsReported`.

**Subprogram generic list and parameter keyword**: Verifies that a VHDL-2008 generic function written
with the `parameter` keyword reports its parameters, return type, and signature. Tested by
`VhdlAstParser_Parse_SubprogramGenericAndParameterKeyword_ParametersExtracted`.

**Extended identifiers**: Verifies that extended identifiers keep their backslashes in entity, port,
and architecture entity names. Tested by `VhdlAstParser_Parse_ExtendedIdentifierEntity_NameKeepsBackslashes`.

**Bit strings, block comments, and tool directives**: Verifies that a file using a sized, unsigned
bit-string literal, a block comment, and a tool directive is parsed and the literal is reported as
written. Tested by `VhdlAstParser_Parse_BitStringBlockCommentToolDirective_Accepted`.

**Multi-line generic inline doc**: Verifies that the inline doc comment of a generic that spans
several lines is taken from the line of its last token. Tested by
`VhdlAstParser_Parse_MultiLineGenericInlineDoc_TakenFromLastLine`.

**VHDL-2008 generate statements**: Verifies that an architecture with a VHDL-2008 if-generate
statement whose labeled alternatives end with `end label;` and `end;` is parsed and its name, entity,
and doc comment are reported. Tested by
`VhdlAstParser_Parse_ArchitectureWith2008Generates_Parsed`.

**Nested package in package body**: Verifies that a package declared inside a package body is not
reported as a package. Tested by `VhdlAstParser_Parse_NestedPackageInPackageBody_NotReported`.

**Statement error in body accepted**: Verifies that a statement-level syntax error inside an
architecture body does not prevent the architecture from being reported. Tested by
`VhdlAstParser_Parse_StatementErrorInBody_Accepted`.

**End clause forms accepted**: Verifies that a file using `end package p;`, `end protected body t;`,
`end "+";`, `end entity \e x\;`, `end postponed process p1;`, VHDL-2008 generate alternative ends
(`end a1;`, `end;`), and `end architecture a;` documents its package, both entities, and the
architecture. Tested by `VhdlAstParser_Parse_EndClauseForms_Accepted`.

**Unclosed architecture**: Verifies that an architecture without its end clause throws
`InvalidOperationException` naming the unit and its line. Tested by
`VhdlAstParser_Parse_UnclosedArchitecture_ThrowsInvalidOperationException`.

**End clause without its semicolon**: Verifies that `end architecture` with no `;`, followed by an
entity declaration, throws `InvalidOperationException` with
`line 4:0 end clause is not terminated by ';' (found 'entity')` instead of the architecture body
swallowing the entity. Tested by `VhdlAstParser_Parse_EndClauseWithoutSemicolon_ThrowsInvalidOperationException`.

**Stray closing parenthesis before an open process**: Verifies that a stray `)` in an architecture body
does not hide the process after it: the process left open when `end architecture` arrives is reported
with its opening line. Tested by
`VhdlAstParser_Parse_StrayClosingParenthesisThenOpenProcess_ThrowsInvalidOperationException`.

**Invalid character in body**: Verifies that a `$` inside an architecture body throws
`InvalidOperationException` with its line and column. Tested by
`VhdlAstParser_Parse_InvalidCharacterInBody_ThrowsInvalidOperationException`.

**Invalid character outside a body**: Verifies, for a `$` in a package constant value, an entity generic
default, and an entity port type, and for the opening quote of an unterminated string in a package
constant, that `InvalidOperationException` is thrown with the standard message prefix and the exact line
and column of the character, so the character is never documented as part of a declaration text. Tested
by `VhdlAstParser_Parse_InvalidCharacterOutsideBody_ThrowsInvalidOperationException`.

**Error list limit**: Verifies, for 100, 101 and 1,000 invalid characters in a package constant, that
the message lists `min(N, 100)` errors, starting with the first one found, and ends with
`; ... and N-100 more error(s)` only when N > 100. Tested by
`VhdlAstParser_Parse_ManyErrors_ListsAtMostMaxReportedErrors`.

**Error list limit for many errors**: Verifies that 20,000 invalid characters in a package
constant give a message that lists exactly the first 100 errors, starting at the first `$`, and ends
with `; ... and 19900 more errors`, so the total is still counted while only the first errors are kept.
Tested by `VhdlAstParser_Parse_ExcessiveInvalidCharacters_ListsFirstErrorsAndCountsRest`.

**Unterminated block comment**: Verifies that a `/*` in a package declaration with no closing `*/`
throws `InvalidOperationException` with the standard message prefix and the line and column of the
comment. Tested by `VhdlAstParser_Parse_UnterminatedBlockComment_ThrowsInvalidOperationException`.

**Syntax error in port clause**: Verifies that a syntax error in a port clause throws
`InvalidOperationException` whose message starts with `VHDL syntax errors in '` and gives the error
position. Tested by `VhdlAstParser_Parse_SyntaxErrorInPortClause_ThrowsInvalidOperationException`.

**Malformed entity header clauses**: Verifies that an entity header whose `port` or `generic` is not
followed by `(`, whose generic clause follows the port clause, whose port clause is repeated, whose port
clause lacks the `;` after its `)`, or whose port clause has unbalanced parentheses throws
`InvalidOperationException` with the error position and message, instead of the clause being collapsed
with the entity body and the file accepted. Tested by
`VhdlAstParser_Parse_MalformedEntityHeaderClause_ThrowsInvalidOperationException`.

**Malformed declaration clauses**: Verifies that a `port` or `generic` not followed by `(` in a component declaration, a
`generic` not followed by `(` in a package header, a `generic map` not followed by `(` in a package header, a package
instantiation, and a subprogram instantiation, a package instantiation with `generic` but no `map` or with text after
its generic map, a subprogram instantiation with a malformed signature, a subprogram `generic` or `parameter` not
followed by `(` (also inside a protected type), a protected type `generic` not followed by `(`, an interface package
whose `generic map` is not followed by `(`, and a package signal declaration without its colon each throw
`InvalidOperationException` at the exact position. Tested by
`VhdlAstParser_Parse_MalformedDeclarationClause_ThrowsInvalidOperationException`.

**Missing semicolon after a return subtype**: Verifies that a function declaration with a constrained
return subtype and no semicolon, followed by a function declaration, a constant declaration, or the `end`
of the package, throws `InvalidOperationException` reporting `missing ';'` at that reserved word, instead
of joining the next declaration to the return subtype. Tested by
`VhdlAstParser_Parse_ReturnSubtypeMissingSemicolon_ThrowsInvalidOperationException`.

**Empty file**: Verifies that a file without any design unit throws `InvalidOperationException`
reporting `<EOF>`. Tested by `VhdlAstParser_Parse_EmptyFile_ThrowsInvalidOperationException`.

**Configurations, contexts, and package bodies**: Verifies that a file containing only a
configuration, a context declaration, and a package body is accepted and reports no entities,
architectures, or packages. Tested by `VhdlAstParser_Parse_ConfigurationAndContext_AcceptedNotReported`.

**Component with generics and ports**: Verifies that a component declaration reports its name and doc
comment, its generic with type, default value, and inline doc comment, and its ports with direction
(including `LINKAGE`), default value, and inline doc comment. Tested by
`VhdlAstParser_Parse_ComponentWithGenericsAndPorts_GenericsAndPortsReported`.

**Excessive parenthesis nesting**: Verifies, for 10,000 nested parentheses in a package constant value,
an entity generic default, an entity port type, and an architecture header, that parsing throws
`InvalidOperationException` whose message starts with `VHDL syntax errors in '` and reports that
parentheses are nested deeper than 256 levels, instead of overflowing the call stack. Tested by
`VhdlAstParser_Parse_ExcessiveParenthesisNesting_ThrowsInvalidOperationException`.

**Parenthesis nesting at the limit**: Verifies that a package constant whose value nests 256
parentheses is parsed and its value is reported verbatim. Tested by
`VhdlAstParser_Parse_ParenthesisNestingAtLimit_Parsed`.

**Excessive declaration nesting**: Verifies that 10,000 nested package declarations throw
`InvalidOperationException` reporting that declarations are nested too deeply (the parser's rule-depth
guard), instead of overflowing the call stack. Tested by
`VhdlAstParser_Parse_ExcessiveDeclarationNesting_ThrowsInvalidOperationException`.

**Nested packages below the limit**: Verifies that 300 nested package declarations are parsed and the
outermost package is reported. Tested by `VhdlAstParser_Parse_NestedPackagesBelowLimit_Parsed`.

**Architecture internals**: Verifies, on the `sequencer.vhd` fixture, that the architecture has the
enumeration type `state_t` (definition `(idle, running)`) and the record type `status_t`, the constant
`RESET_VALUE` (`NATURAL`, `0`), the signals `state` (`state_t`, default `idle`) and `scratch` (no doc),
and the processes `advance` and `undocumented_proc` (no doc), each documented item with its summary,
and that the unlabeled process, the constant in the function body, and the process in the generate are
not collected. Tested by `VhdlAstParser_Parse_ArchitectureInternals_ParsedWithDocComments`.

**Architecture item not matching the grammar**: Verifies that a protected type body and a signal without
a type in an architecture are left out without an error, while the documented signal after them is
parsed with its summary. Tested by
`VhdlAstParser_Parse_ArchitectureInternalNotMatchingGrammar_SkippedWithoutError`.

**Architecture signal with a signal kind**: Verifies that the documented architecture signals
`state : bit register := '0'` and `data_bus : resolved_bit bus` are parsed with their summaries, the type
names `bit` and `resolved_bit` (without the signal kind), and the default value `'0'` for `state` only.
Tested by `VhdlAstParser_Parse_ArchitectureSignalWithSignalKind_Parsed`.

**File doc comment**: Verifies, on the `sequencer.vhd` fixture, that the `@file` block gives the file
documentation (summary from `@brief`, details from the following lines, no `@file` text) and that the
entity keeps its own doc comment. Tested by `VhdlAstParser_Parse_FileBlock_CapturedAsFileDoc`.

**File block directly above an entity**: Verifies that an `@file` block with no blank line before the
entity documents the file and leaves the entity without a doc comment, and that a file without an
`@file` block has no file documentation while its entity keeps its doc comment. Tested by
`VhdlAstParser_Parse_FileBlockAdjacentToEntity_NotEntityDoc`.
