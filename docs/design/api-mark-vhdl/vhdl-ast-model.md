## VhdlAstModel

![VhdlAstModel Structure](ApiMarkVhdlView.svg)

<!-- All sections below are MANDATORY. If a section does not apply, write
     "N/A - {justification}" rather than removing it. -->

### Purpose

VhdlAstModel defines the immutable record types that represent the parsed result
of a VHDL source file. These records are constructed exclusively by `VhdlAstParser`
and consumed by the VHDL emitters.

### Data Model

**VhdlParamDoc**: `(string Name, string Description)` — one entry per `@param` tag.

**VhdlDocComment**: `(string? Summary, string? Details, IReadOnlyList<VhdlParamDoc> Params,
string? Returns)` — structured doc comment extracted from `--!` comment blocks. The init-only
property `IReadOnlyList<string> Tests` (default empty) holds one description per `@test` tag, in
source order; it is an init property so that existing positional constructions stay valid.

**VhdlPortDoc**: `(string Name, string Direction, string TypeName, VhdlDocComment? Doc)` —
a single port in an entity or component; `Direction` is `IN`, `OUT`, `INOUT`, `BUFFER`, or
`LINKAGE`. The init-only property `string? DefaultValue` (null by default) holds the default
value as written.

**VhdlGenericDoc**: `(string Name, string TypeName, string? DefaultValue,
VhdlDocComment? Doc)` — a single constant generic in an entity, component, or generic package.

**VhdlEntityDecl**: `(string Name, IReadOnlyList<VhdlGenericDoc> Generics,
IReadOnlyList<VhdlPortDoc> Ports, VhdlDocComment? Doc)` — an entity declaration.

**VhdlArchitectureDecl**: `(string Name, string EntityName, VhdlDocComment? Doc)` —
an architecture body declaration. The init-only properties `Types`
(`IReadOnlyList<VhdlTypeDecl>`), `Constants` (`IReadOnlyList<VhdlConstantDecl>`),
`Signals` (`IReadOnlyList<VhdlSignalDecl>`), and `Processes`
(`IReadOnlyList<VhdlProcessDecl>`), each empty by default, hold the internals directly
in the architecture's declarative part (types, subtypes, constants, signals) and
statement part (labeled processes), in source order, documented or not; items nested in
subprograms, blocks, generates, or processes are not included.

**VhdlSignalDecl**: `(string Name, string TypeName, string? DefaultValue,
VhdlDocComment? Doc)` — a signal declaration in an architecture's declarative part.

**VhdlProcessDecl**: `(string Label, VhdlDocComment? Doc)` — a labeled process
statement in an architecture's statement part.

**VhdlPackageDecl**: `(string Name, VhdlDocComment? Doc, IReadOnlyList<VhdlTypeDecl> Types,
IReadOnlyList<VhdlConstantDecl> Constants, IReadOnlyList<VhdlComponentDecl> Components,
IReadOnlyList<VhdlSubprogramDecl> Subprograms)` — a package declaration with all its
contained members. The init-only properties `Generics` (`IReadOnlyList<VhdlGenericDoc>`, the
constant generics of a generic package) and `OtherDeclarations` (`IReadOnlyList<VhdlOtherDecl>`),
each empty by default, and `Instantiation` (`VhdlPackageInstantiation?`, null by default)
complete it. A package instantiation design unit is a `VhdlPackageDecl` with `Instantiation`
set and no members, so it is named, indexed, and checked like any other package.

**VhdlPackageInstantiation**: `(string PackageName, string? GenericMap)` — the generic
package as written (`work.gen_pkg`) and the generic map aspect text, or null when there is none.

**VhdlOtherDeclKind**: enum with values `Signal`, `SharedVariable`, `Alias`, and `Attribute`.

**VhdlOtherDecl**: `(string Name, VhdlOtherDeclKind Kind, string? TypeName, string? Value,
VhdlDocComment? Doc)` — a signal, shared variable, alias, or attribute declaration within a
package. `TypeName` is the subtype indication (or the type mark of an attribute), null for an
alias without a subtype; `Value` is the default value of a signal or shared variable, or the
aliased name of an alias.

**VhdlTypeDecl**: `(string Name, string Definition, VhdlDocComment? Doc)` — a type
declaration within a package or architecture; `Definition` is the source text without
comments. The init-only property `Fields` (`IReadOnlyList<VhdlRecordFieldDoc>`, empty by
default) holds the elements of a record type, one per name, in source order. The init-only
properties `IsProtected` (`bool`, false by default), `Generics` (`IReadOnlyList<VhdlGenericDoc>`,
empty by default), and `Methods` (`IReadOnlyList<VhdlSubprogramDecl>`, empty by default) describe a
protected type declaration: whether the type is one, the constant generics of its VHDL-2019 generic
clause, and its subprogram declarations (methods) in source order. They are empty for every other type
and for a protected type without generics or methods.

**VhdlRecordFieldDoc**: `(string Name, string TypeName, VhdlDocComment? Doc)` — an element
of a record type, documented by the `--!` comment at the end of its line.

**VhdlConstantDecl**: `(string Name, string TypeName, string? Value, VhdlDocComment? Doc)` —
a constant declaration within a package.

**VhdlComponentDecl**: `(string Name, VhdlDocComment? Doc)` — a component declaration
within a package. The init-only properties `Generics` (`IReadOnlyList<VhdlGenericDoc>`) and
`Ports` (`IReadOnlyList<VhdlPortDoc>`), each empty by default, hold its interface.

**VhdlSubprogramKind**: enum with values `Procedure` and `Function` — distinguishes
procedures from functions in a package.

**VhdlParamDecl**: `(string Name, string Mode, string TypeName)` — a parameter in a subprogram, with the init-only
property `string? DefaultValue` (null by default); `Mode` contains the raw token(s) from the parameter declaration: one
of the direction keywords (`IN`, `OUT`, `INOUT`, `BUFFER`), one of the object-class keywords (`SIGNAL`, `VARIABLE`,
`CONSTANT`, `FILE`), a combination of both (e.g. `SIGNAL IN`), or an empty string when no explicit mode is specified.

**VhdlSubprogramDecl**: `(string Name, VhdlSubprogramKind Kind, string Signature,
IReadOnlyList<VhdlParamDecl> Parameters, string? ReturnType, VhdlDocComment? Doc)` —
a subprogram (procedure or function) declaration within a package, or a method of a protected
type. The init-only property `ParameterTypes` (`IReadOnlyList<string>`, empty by default) holds
the subtype indication of every formal parameter as written, one per name and in order, including
the file parameters that `Parameters` leaves out; with `ReturnType` it is the parameter and result
type profile that tells overloads apart.

**VhdlFileModel**: `(string FilePath, IReadOnlyList<VhdlEntityDecl> Entities,
IReadOnlyList<VhdlArchitectureDecl> Architectures,
IReadOnlyList<VhdlPackageDecl> Packages)` — all declarations extracted from one
VHDL source file. The init-only property `VhdlDocComment? FileDoc` (null by default)
holds the file-level documentation from the first `--!` block that contains an `@file`
tag.

Design invariants:

- All records use C# positional record syntax for conciseness; properties added later
  (`Tests`, the architecture internals, `FileDoc`, default values, record fields, component and
  package generics and ports, other declarations, `Instantiation`, the protected type properties, and
  `ParameterTypes`) are init-only properties with a default, so existing positional constructions stay
  valid.
- `IReadOnlyList<T>` is used for all collections to prevent mutation after construction.
- All text fields are pre-normalized by `VhdlAstParser` before being stored in the records.
- `null` means "no documentation found" for all optional doc fields.

### Key Methods

N/A - VhdlAstModel contains only immutable record definitions; it exposes no methods
beyond the C# positional-record auto-generated members (constructor, deconstruct,
equality).

### Error Handling

N/A - VhdlAstModel is a pure data model with no runtime logic; error handling is
the responsibility of `VhdlAstParser` during record construction.

### Dependencies

N/A - VhdlAstModel has no dependencies on other units, OTS packages, or shared
packages; it uses only BCL types (`IReadOnlyList<T>`, `string`).

### Callers

- **VhdlAstParser** — constructs all record instances from the ANTLR4 parse tree.
- **VhdlEmitter**, **VhdlEmitterGradualDisclosure**, **VhdlEmitterSingleFile** —
  consume the records to generate Markdown output.
