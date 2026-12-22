## VhdlAstModel

### Verification Approach

`VhdlAstModel` records are verified implicitly through `VhdlAstParser` and emitter tests
that construct and consume these records. No dedicated unit tests target the model records
directly because they are plain data types with no behavioral logic of their own.

### Test Environment

Standard .NET test runner (`dotnet test`). No external tools, services, or privileged
configuration are required.

### Acceptance Criteria

- All record fields populated by `VhdlAstParser` are readable and correctly typed, as
  demonstrated indirectly by the parser and emitter tests that assert on those fields.
- No `ArgumentNullException` or invalid-cast exception is raised when model records are
  constructed and accessed by the surrounding pipeline.
- `VhdlDocComment.Tests` is empty for a doc comment built without test descriptions and holds the
  parsed `@test` descriptions in source order otherwise, as demonstrated by
  `VhdlAstParser_Parse_TestTags_CollectedAndRemovedFromDetails` and the emitter tests that build
  doc comments without it.
- `VhdlArchitectureDecl.Types`, `Constants`, `Signals`, and `Processes` and `VhdlFileModel.FileDoc`
  hold the parsed architecture internals and file documentation and default to empty and null when
  not set, as demonstrated by `VhdlAstParser_Parse_ArchitectureInternals_ParsedWithDocComments`,
  `VhdlAstParser_Parse_FileBlock_CapturedAsFileDoc`, and the emitter tests that build the records
  without them.
- The init-only properties for default values, record fields, component and package generics and
  ports, other declarations, and package instantiations hold the parsed values and default to empty or
  null when not set, as demonstrated by `VhdlAstParser_Parse_RecordType_FieldsReportedWithInlineDocs`,
  `VhdlAstParser_Parse_PackageOtherDeclarations_Reported`,
  `VhdlAstParser_Parse_PackageInstantiation_ReportedAsPackage`,
  `VhdlAstParser_Parse_ComponentWithGenericsAndPorts_GenericsAndPortsReported`, and the emitter tests
  that build the records without them.
- The init-only properties of a protected type (`IsProtected`, `Generics`, `Methods`) and the parameter type
  profile of a subprogram (`ParameterTypes`) hold the parsed values and default to false or empty when not set,
  as demonstrated by `VhdlAstParser_Parse_ProtectedTypeMethods_ParsedWithDocs`,
  `VhdlAstParser_Parse_ProtectedTypeGenericsAndGenericMethods_Reported`,
  `VhdlAstParser_Parse_OverloadedSubprograms_ParameterTypesReported`, and the emitter tests that build the
  records without them.

### Test Scenarios

N/A - `VhdlAstModel` is validated indirectly by all tests that exercise `VhdlAstParser`
and the VHDL emitters, since those tests construct and assert on record fields. The five
`VhdlAstParser_Parse_FixtureFile_*` tests and all `VhdlEmitter*` tests serve as the
implicit verification evidence for this unit.
