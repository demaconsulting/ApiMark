// Copyright (c) DEMA Consulting
// SPDX-License-Identifier: MIT
//
// Written independently by DEMA Consulting from the IEEE 1076-2008 language definition (and, for the formal
// type definitions of generic types, IEEE 1076-2019) for ApiMark's API extraction; not derived from any other
// VHDL grammar.
//
// Declaration-level VHDL parser for ApiMark. It is not a general VHDL grammar: it only describes what
// ApiMark documents (entity headers, architecture headers and package declarations) and the design-unit
// headers it must accept to read a whole file. Before this parser runs, VhdlBodySkipper.cs replaces the
// body of every entity, architecture, package body, configuration and context declaration with a single
// BODY_BLOB token, so statements and expressions never reach this grammar. The type, subtype, constant and
// signal declarations directly in an architecture's declarative part, which VhdlBodySkipper.cs locates inside
// the collapsed body, are parsed one at a time by VhdlAstParser.cs with the architectureItem entry rule.
//
// Text that ApiMark reports verbatim (subtype indications, default values, type definitions, signatures)
// is matched as a run of tokens with balanced parentheses rather than parsed; VhdlAstParser.cs then copies
// the source characters between the first and last token of the rule. Every such run excludes BODY_BLOB so
// that a collapsed body can never be swallowed by a declaration.
//
// The generated parser derives from VhdlDeclParserBase.cs, which cancels the parse with a reported error when
// rules nest deeper than a fixed limit, so that deeply nested input cannot overflow the call stack.
//
// Regenerate the C# code with the command in README.md; never edit the files in Antlr/ by hand.

parser grammar VhdlDeclParser;

options {
    tokenVocab = VhdlLexer;
    superClass = VhdlDeclParserBase;
}

// Emitted at the top of the generated parser so that the generated file carries the project license notice.
@header {
// Copyright (c) DEMA Consulting
// SPDX-License-Identifier: MIT
}

// ----------------------------------------------------------------------------------------------------------
// Design file and design units
// ----------------------------------------------------------------------------------------------------------

// A file holds one or more design units; an empty file (or one with only comments) is an error.
designFile
    : designUnit+ EOF
    ;

designUnit
    : contextItem* libraryUnit
    ;

// Library, use and context-reference clauses in front of a design unit; their content is not documented.
contextItem
    : LIBRARY identifierList SEMI
    | USE selectedName (COMMA selectedName)* SEMI
    | CONTEXT selectedName (COMMA selectedName)* SEMI
    ;

selectedName
    : identifier (DOT (identifier | ALL | STRING))*
    ;

libraryUnit
    : entityDecl
    | architectureDecl
    | packageDecl
    | packageInstDecl
    | packageBodyDecl
    | configurationDecl
    | contextDecl
    ;

// Entity: the generic and port clauses are kept; the declarative and statement parts arrive as BODY_BLOB.
entityDecl
    : ENTITY identifier IS genericClause? portClause? BODY_BLOB
    ;

architectureDecl
    : ARCHITECTURE identifier OF entityRef IS BODY_BLOB
    ;

packageBodyDecl
    : PACKAGE BODY identifier IS BODY_BLOB
    ;

configurationDecl
    : CONFIGURATION identifier OF entityRef IS BODY_BLOB
    ;

contextDecl
    : CONTEXT identifier IS BODY_BLOB
    ;

// Package instantiation. As a design unit it is documented as a package with the name of the uninstantiated
// package and the generic map; as a package item it is accepted and not documented. The generic map is checked
// so that a malformed one is reported rather than skipped.
packageInstDecl
    : PACKAGE identifier IS NEW typeMark genericMapAspect? SEMI
    ;

// Package declaration: passed through by the skipper token by token, because its items are documented.
packageDecl
    : PACKAGE identifier IS packageHeader? packageItem* END PACKAGE? identifier? SEMI
    ;

// Generic clause of a generic package (VHDL-2008) or protected type (VHDL-2019), optionally followed by a
// generic map.
packageHeader
    : genericClause (genericMapAspect SEMI)?
    ;

// Generic map aspect; the association list is not documented, so it is matched as balanced text.
genericMapAspect
    : GENERIC MAP parenGroup
    ;

entityRef
    : identifier (DOT identifier)*
    ;

// ----------------------------------------------------------------------------------------------------------
// Interface lists (generics, ports, subprogram parameters)
// ----------------------------------------------------------------------------------------------------------

genericClause
    : GENERIC LPAREN interfaceList RPAREN SEMI
    ;

portClause
    : PORT LPAREN interfaceList RPAREN SEMI
    ;

// Elements are separated by semicolons; a semicolon after the last element is an error.
interfaceList
    : interfaceElement (SEMI interfaceElement)*
    ;

interfaceElement
    : interfaceObject
    | interfaceType
    | interfaceSubprogram
    | interfacePackage
    ;

// Constant, signal, variable or file interface object; the class and the mode are optional.
interfaceObject
    : objectClass? identifierList COLON modeKeyword? subtypeText BUS? (VAR_ASSIGN valueText)?
    ;

objectClass
    : CONSTANT
    | SIGNAL
    | VARIABLE
    | FILE
    ;

modeKeyword
    : IN
    | OUT
    | INOUT
    | BUFFER
    | LINKAGE
    ;

// Generic type (VHDL-2008), optionally with a formal type definition (VHDL-2019, as in 'type T is (<>)',
// 'type T is range <>' or 'type T is array (natural range <>) of type is private'). The definition is
// accepted as verbatim text up to the end of the interface element and is not documented.
interfaceType
    : TYPE identifier (IS formalTypeText)?
    ;

// Formal type definition of a generic type, up to the semicolon or the closing parenthesis that ends the
// interface element.
formalTypeText
    : (parenGroup | ~(SEMI | LPAREN | RPAREN | BODY_BLOB))+
    ;

// Generic subprogram (VHDL-2008) with an optional default: 'is <>', 'is name' or 'is "op"'.
interfaceSubprogram
    : subprogramSpec (IS (BOX | typeMark | STRING))?
    ;

// Generic package (VHDL-2008).
interfacePackage
    : PACKAGE identifier IS NEW typeMark genericMapAspect
    ;

// ----------------------------------------------------------------------------------------------------------
// Package items
// ----------------------------------------------------------------------------------------------------------

packageItem
    : typeDecl
    | subtypeDecl
    | constantDecl
    | signalDecl
    | sharedVariableDecl
    | aliasDecl
    | attributeDecl
    | componentDecl
    | subprogramDecl
    | subprogramInstDecl
    | packageDecl
    | packageInstDecl
    | otherDecl
    ;

// Full type declaration, or an incomplete type declaration when 'is' is absent.
typeDecl
    : TYPE identifier (IS typeDefinition)? SEMI
    ;

// Everything between 'is' and the closing semicolon. Record and physical type definitions contain semicolons of
// their own, so they are matched up to their typed 'end'; the elements of a record are matched one by one so
// that they can be documented. A protected type declaration is matched item by item (its subprogram
// declarations are checked like those of a package, including their generic and parameter lists), but the
// whole definition is still reported verbatim.
typeDefinition
    : ( RECORD recordElement* END RECORD identifier?
      | UNITS notEnd* END UNITS identifier?
      | PROTECTED packageHeader? protectedItem* END PROTECTED identifier?
      | parenGroup
      | ~(SEMI | LPAREN | RPAREN | END | RECORD | UNITS | PROTECTED | BODY_BLOB)
      )+
    ;

// Element declaration of a record type: one or more names and their element subtype.
recordElement
    : identifierList COLON subtypeText SEMI
    ;

// Item of a protected type declaration.
protectedItem
    : subprogramDecl
    | subprogramInstDecl
    | protectedOtherItem
    ;

// Attribute specifications and use clauses, and the VHDL-2019 private variable and alias declarations: accepted
// up to their semicolon, not checked and not documented. An item cannot start with a reserved word that starts
// a subprogram or a generic clause, so those are always checked by the rules above.
protectedOtherItem
    : ~(FUNCTION | PROCEDURE | PURE | IMPURE | GENERIC | END | SEMI | LPAREN | RPAREN | BODY_BLOB) skipToSemi SEMI
    ;

subtypeDecl
    : SUBTYPE identifier IS subtypeText SEMI
    ;

// Constant declaration; a deferred constant has no value.
constantDecl
    : CONSTANT identifierList COLON subtypeText (VAR_ASSIGN valueText)? SEMI
    ;

// Component declaration: documented with its generics and ports, like an entity.
componentDecl
    : COMPONENT identifier IS? genericClause? portClause? END COMPONENT identifier? SEMI
    ;

subprogramDecl
    : subprogramSpec SEMI
    ;

subprogramSpec
    : (PURE | IMPURE)? FUNCTION designator subprogramHeader? parameterPart? RETURN returnText
    | PROCEDURE designator subprogramHeader? parameterPart?
    ;

// Generic list of a generic subprogram (VHDL-2008), optionally followed by a generic map.
subprogramHeader
    : GENERIC LPAREN interfaceList RPAREN genericMapAspect?
    ;

// Formal parameter list; VHDL-2008 allows the optional reserved word 'parameter' in front of it.
parameterPart
    : PARAMETER? LPAREN interfaceList RPAREN
    ;

// Subprogram instantiation (VHDL-2008): accepted, not documented. The signature and the generic map are
// checked so that a malformed one is reported rather than skipped.
subprogramInstDecl
    : (FUNCTION | PROCEDURE) designator IS NEW subprogramName signature? genericMapAspect? SEMI
    ;

// Name of an uninstantiated subprogram: a name or an operator symbol, optionally selected by a library or
// package name.
subprogramName
    : (identifier DOT)* (identifier | STRING)
    ;

// Signature that selects one of several overloaded subprograms: '[t1, t2 return r]'.
signature
    : LBRACKET (typeMark (COMMA typeMark)*)? (RETURN typeMark)? RBRACKET
    ;

// Shared variable declaration in a package; the default value is optional.
sharedVariableDecl
    : SHARED VARIABLE identifierList COLON subtypeText (VAR_ASSIGN valueText)? SEMI
    ;

// Alias declaration: an object alias with an optional subtype, or a non-object alias whose name may carry a
// signature ('alias add is "+" [integer, integer return integer];').
aliasDecl
    : ALIAS aliasDesignator (COLON aliasSubtypeText)? IS valueText SEMI
    ;

aliasDesignator
    : identifier
    | STRING
    | CHARACTER
    ;

// Subtype indication of an object alias, up to the 'is' that introduces the aliased name.
aliasSubtypeText
    : (parenGroup | ~(SEMI | LPAREN | RPAREN | IS | BODY_BLOB))+
    ;

// Attribute declaration ('attribute keep : boolean;'). An attribute specification ('attribute keep of s :
// signal is true;') has 'of' after the name and is matched by otherDecl.
attributeDecl
    : ATTRIBUTE identifier COLON typeMark SEMI
    ;

// Declarations and specifications that may appear in a package but are not documented.
otherDecl
    : (VARIABLE | FILE | DISCONNECT | USE | GROUP) skipToSemi SEMI
    | ATTRIBUTE identifier OF skipToSemi SEMI
    ;

// ----------------------------------------------------------------------------------------------------------
// Architecture items
// ----------------------------------------------------------------------------------------------------------

// Entry rule for one declaration from an architecture's declarative part, parsed on its own from the tokens
// that VhdlBodySkipper.cs located inside the collapsed body. Only the declarations that ApiMark documents are
// accepted; VhdlAstParser.cs leaves out an item that does not match without reporting an error.
architectureItem
    : (typeDecl | subtypeDecl | constantDecl | signalDecl) EOF
    ;

// Signal declaration; the signal kind ('register' or 'bus') and the default value are optional.
signalDecl
    : SIGNAL identifierList COLON subtypeText signalKind? (VAR_ASSIGN valueText)? SEMI
    ;

signalKind
    : REGISTER
    | BUS
    ;

// ----------------------------------------------------------------------------------------------------------
// Names and verbatim text runs
// ----------------------------------------------------------------------------------------------------------

typeMark
    : identifier (DOT identifier)*
    ;

// Subprogram designator: a name, or an operator symbol such as "+".
designator
    : identifier
    | STRING
    ;

identifierList
    : identifier (COMMA identifier)*
    ;

identifier
    : IDENTIFIER
    | EXTENDED_IDENTIFIER
    ;

// Subtype indication (type mark, resolution and constraint), up to a default value, a signal kind ('bus' or
// 'register') or the end of the declaration.
subtypeText
    : (parenGroup | ~(SEMI | LPAREN | RPAREN | VAR_ASSIGN | BUS | REGISTER | BODY_BLOB))+
    ;

// Return subtype of a function (type mark, resolution and constraint, as in
// 'std_logic_vector(7 downto 0)'), up to the end of the declaration, the closing parenthesis of an interface
// list, or the 'is' of a generic subprogram default. Outside parentheses it stops at the reserved words that
// begin a declaration or end a construct, which cannot occur in a subtype indication, so that a missing
// semicolon is reported instead of joining two declarations into one signature.
returnText
    : ( parenGroup
      | ~( SEMI | LPAREN | RPAREN | IS | BODY_BLOB | VAR_ASSIGN | COLON | BEGIN | END | FUNCTION | PROCEDURE
         | PURE | IMPURE | TYPE | CONSTANT | SIGNAL | VARIABLE | SHARED | FILE | ALIAS | ATTRIBUTE | COMPONENT
         | PACKAGE | DISCONNECT | USE | GROUP | GENERIC | PORT
         )
      )+
    ;

// Expression after ':=', or the aliased name of an alias declaration, up to the end of the declaration.
valueText
    : (parenGroup | ~(SEMI | LPAREN | RPAREN | BODY_BLOB))+
    ;

// Any tokens up to the next semicolon outside parentheses.
skipToSemi
    : (parenGroup | ~(SEMI | LPAREN | RPAREN | BODY_BLOB))*
    ;

// A balanced parenthesized token run.
parenGroup
    : LPAREN (parenGroup | ~(LPAREN | RPAREN | BODY_BLOB))* RPAREN
    ;

notEnd
    : ~(END | BODY_BLOB)
    ;
