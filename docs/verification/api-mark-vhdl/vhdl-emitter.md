## VhdlEmitter

### Verification Approach

`VhdlEmitter` is verified with unit tests in `test/ApiMark.Vhdl.Tests/VhdlEmitterTests.cs`.
Tests confirm that the emitter validates its arguments, dispatches correctly to each
format-specific implementation, and returns early without output when no file models
are present.

### Test Environment

Standard .NET test runner (`dotnet test`). No external tools, services, or privileged
configuration are required.

### Acceptance Criteria

- Architecture internal names are escaped and their code texts are code spans on one line.
- `IdentifiersEqual` matches basic identifiers without regard to case and extended identifiers
  exactly, and never matches an extended identifier to a basic one.
- `VhdlEmitter.Emit` with a null factory argument throws `ArgumentNullException` immediately,
  before any writer or pipeline logic is invoked.
- `VhdlEmitter.Emit` with the default (`GradualDisclosure`) format and at least one file model
  produces more than one output writer.
- `VhdlEmitter.Emit` with `SingleFile` format produces exactly one writer keyed `"api"`.
- `VhdlEmitter.Emit` with an empty file models list produces no output writers.
- The ports and parameters tables have a Default column exactly when at least one entry has a default
  value, and a port's `LINKAGE` direction is shown as given.
- A record type is shown as `record` followed by a Name/Type/Description table of its fields; a
  component's generics and ports tables follow bold `**Generics:**` and `**Ports:**` labels; a package
  instantiation is shown as `Instantiates` with its package and generic map on one line; a generic
  package gets a Generics section; and only documented signals, shared variables, aliases, and
  attributes are listed, under Other Declarations, with escaped names.
- A protected type is shown as `protected`, followed by its generics table after a `**Generics:**` label and
  the methods written by the caller after a `**Methods:**` label; a protected type without methods gets no
  Methods label. Among architecture internals, a documented protected type is followed by a nested item for
  each documented method.
- A subprogram whose name is shared by another of its list is labeled with its name, parameter types (file
  parameters included), and, for a function, its return type; every other subprogram keeps its plain name.

### Test Scenarios

**Null factory throws ArgumentNullException**: Verifies that passing `null` as the factory
argument to `VhdlEmitter.Emit` throws `ArgumentNullException`, providing a clear error rather
than a null-reference failure during writer creation.
This scenario is tested by `VhdlEmitter_Emit_NullFactory_ThrowsArgumentNullException`.

**GradualDisclosure format dispatches and produces multiple files**: Verifies that the default
format produces more than one output writer — the api index page and at least one entity page —
confirming that dispatch to `VhdlEmitterGradualDisclosure` is working.
This scenario is tested by `VhdlEmitter_Emit_GradualDisclosureFormat_ProducesMultipleOutputFiles`.

**SingleFile format dispatches and produces exactly one file**: Verifies that `SingleFile`
format produces exactly one writer keyed `"api"`, confirming dispatch to
`VhdlEmitterSingleFile`.
This scenario is tested by `VhdlEmitter_Emit_SingleFileFormat_ProducesSingleOutputFile`.

**Empty file models produces no output**: Verifies that when no file models are present,
`Emit` returns early and no writers are created by the factory.
This scenario is tested by `VhdlEmitter_Emit_EmptyFileModels_ProducesNoOutput`.

**Architecture internals with extended identifiers**: Verifies that the internals `\st*\` (type
written over two lines), `\k|v\`, `\s_\`, and `\p*\` are listed as `**\\st\*\\**` with the code
span `(idle, run)`, `**\\k|v\\**`, `**\\s\_\\**`, and `**\\p\*\\**`. Tested by
`VhdlEmitter_FormatArchitectureInternals_ExtendedIdentifiers_EscapesNamesAndFencesCode`.

**VHDL identifier comparison**: Verifies that `Counter` equals `COUNTER`, `\Bus\` equals only
`\Bus\`, not `\bus\`, and `\bus\` and `bus` differ in both orders. Tested by
`VhdlEmitter_IdentifiersEqual_ExtendedAndBasic_FollowVhdlCaseRules`.

**Ports table with LINKAGE and a default value**: Verifies that a `LINKAGE` port and a port with the
default `(others => '0')` give a table with a Default column, an empty Default cell for the first port,
and the escaped default `(others =\> '0')` for the second. Tested by
`VhdlEmitter_WritePortsTable_PortWithDefault_AddsDefaultColumn`.

**Ports table without default values**: Verifies that ports without default values give a table without
a Default column. Tested by `VhdlEmitter_WritePortsTable_NoDefaults_OmitsDefaultColumn`.

**Parameters table with a default value**: Verifies that a procedure whose parameter `c` has the default
`'0'` gets a Name/Type/Default/Description table with the `@param` description of `c`, and that a
procedure without defaults gets no Default column. Tested by
`VhdlEmitter_WriteParametersTable_ParameterWithDefault_AddsDefaultColumn`.

**Record type fields table**: Verifies that a record type is written as its bold name with the code
span `record`, its summary, and a fields table whose escaped extended-identifier field `\f*\` reads `\\f\*\\` and whose
undocumented field shows the placeholder. Tested by `VhdlEmitter_WritePackageMembers_RecordType_WritesFieldsTable`.

**Component generics and ports**: Verifies that a component is written as its name and summary followed
by the `**Generics:**` label and generics table and the `**Ports:**` label and ports table. Tested by
`VhdlEmitter_WritePackageMembers_ComponentWithGenericsAndPorts_WritesLabeledTables`.

**Package instantiation and generic package**: Verifies that a package instantiation is written as one
`Instantiates` paragraph with the generic map collapsed to one line, and that a generic package gets a
Generics heading and table. Tested by `VhdlEmitter_WritePackageMembers_InstantiationAndGenerics_Written`.

**Other declarations**: Verifies that the documented signal (with an escaped extended identifier and a
default value), shared variable, alias with and without a subtype, and attribute are listed with their
kinds and that the undocumented signal is left out. Tested by
`VhdlEmitter_FormatOtherDeclarations_DocumentedOnly_ListedWithKinds`.

**No Other Declarations section without documented declarations**: Verifies that a package whose only
signal is undocumented gets no Other Declarations section and no other output. Tested by
`VhdlEmitter_WritePackageMembers_UndocumentedOtherDeclarations_NoSection`.

**Protected type generics and methods**: Verifies that a protected type is written as its bold name with the code
span `protected`, its summary, a `**Generics:**` label with its generics table, and a `**Methods:**` label after
which the caller's method writer runs for that type only, and that a protected type without methods gets neither
label. Tested by `VhdlEmitter_WritePackageMembers_ProtectedType_WritesGenericsAndMethods`.

**Protected type among architecture internals**: Verifies that a documented protected type is listed as
`protected` followed by nested items for its documented methods only, with the overloads `inc()` and
`inc(natural)` labeled and the function `get` keeping its plain name. Tested by
`VhdlEmitter_FormatArchitectureInternals_ProtectedType_ListsDocumentedMethods`.

**Overload label lists the type profile**: Verifies that the label lists the parameter types including a file
parameter, collapses whitespace in a multi-line return type, writes `get() return natural` for a parameterless
function, and falls back to the parameter types of a model without a type profile. Tested by
`VhdlEmitter_BuildOverloadLabel_ProcedureAndFunction_ListsTypeProfile`.

**Only overloaded names are labeled**: Verifies that `log` and `Log` (the same basic identifier) are labeled with
their type profiles while `run` and the extended identifier `\Run\` (different names) keep their plain names.
Tested by `VhdlEmitter_BuildSubprogramLabels_OverloadedNames_LabeledWithTypeProfile`.
