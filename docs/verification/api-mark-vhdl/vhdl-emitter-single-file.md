## VhdlEmitterSingleFile

### Verification Approach

`VhdlEmitterSingleFile` is verified with unit tests in
`test/ApiMark.Vhdl.Tests/VhdlEmitterSingleFileTests.cs` using in-memory test doubles.
A minimal `VhdlFileModel` is constructed directly without invoking the parser, and an
`InMemoryMarkdownWriterFactory` captures emitted output. Tests confirm that output is
consolidated into a single file and that the file is keyed correctly.

### Test Environment

Standard .NET test runner (`dotnet test`). No external tools, services, or privileged
configuration are required.

### Acceptance Criteria

- Extended identifiers are escaped in headings, bold entries, and cells, and a pipe is left for
  the table writer; heading and compact anchor ids are the slugs of the identifiers as declared.
- An entity section lists only the architectures of the same VHDL identifier.
- Each parameter row shows the `@param` description of the same VHDL identifier: extended identifiers
  differing in case keep their own descriptions, and a basic identifier matches regardless of case.
- `VhdlEmitterSingleFile.Emit` creates exactly one writer in the writer factory output,
  confirming that all content is consolidated into a single Markdown file.
- The single output file is keyed as `"api"`, confirming it is the expected api file.
- Both entities and packages appear in the single api file output.
- Architecture bodies are rendered inline within their entity section.
- Subprogram sections start with the signature code block and have no sub-headings: the
  parameters table and the bold Returns paragraph follow without headings, so the
  subprogram heading (depth+3) is the deepest heading and `--depth 3` stays within H6.
- With compact members, sections and subprograms are anchored bold entries whose ids are unique
  among every heading and anchor id of the page, and no heading is deeper than the entity or
  package level; by default no anchors are written.
- An entity's Generics and Ports sections are written only when the entity declares at least
  one generic or port, respectively; no empty-section placeholder is written.
- The `@test` descriptions of an entity or package are written as a bulleted list under a Tests
  heading one level below the item's heading, and those of a subprogram after a bold
  `**Tests:**` label with no heading, in both cases after the item's description; nothing is
  written for an item without test descriptions.
- The documented types, constants, signals, and labeled processes of an architecture are written
  as one bulleted list right after the architecture's paragraph, in that order, with code texts on
  one line; undocumented internals are not written.
- The file-level description is written as ``File `name`: summary`` plus its details after the
  description of every entity and package declared in the file, before the first sub-heading.
- The methods of a protected type are written in its Types entry after a `**Methods:**` label, each as a bold
  `**label** — *Kind*` paragraph followed by the subprogram layout (signature, summary, parameters table, and
  Returns paragraph), with no method heading.
- Overloaded subprograms get headings (and compact anchors) labeled with their type profiles, so their anchors
  differ; a subprogram that is not overloaded keeps its plain name.

### Test Scenarios

**Creates exactly one writer**: Verifies that emitting minimal VHDL model data results in
exactly one writer being created by the factory, confirming that the single-file emitter does
not produce per-entity files.
This scenario is tested by `VhdlEmitterSingleFile_Emit_MinimalData_CreatesExactlyOneWriter`.

**Creates api file only**: Verifies that the single writer created is keyed as `"api"`,
confirming that the output file name matches the expected api entrypoint.
This scenario is tested by `VhdlEmitterSingleFile_Emit_MinimalData_CreatesApiFileOnly`.

**Two entities both appear in output**: Verifies that when two entities are present, both
entity headings appear in the single api file.
This scenario is tested by `VhdlEmitterSingleFile_Emit_TwoEntities_BothAppearInOutput`.

**Package with types emits Types section**: Verifies that a package containing type
declarations produces a Types heading and paragraph-per-type format in the api file.
This scenario is tested by `VhdlEmitterSingleFile_Emit_PackageWithTypes_EmitsTypesSection`.

**Package with subprograms has no kind attribution paragraph**: Verifies that the subprogram
section does not contain a standalone italic kind paragraph, as the kind is visible from the
Signature.
This scenario is tested by
`VhdlEmitterSingleFile_Emit_PackageWithSubprograms_NoKindAttributionParagraph`.

**Subprogram section starts with the signature block**: Verifies that the operation right
after the H4 subprogram heading is the fenced `vhdl` signature and that no Signature heading
is written.
This scenario is tested by
`VhdlEmitterSingleFile_Emit_PackageWithSubprograms_SubprogramSectionStartsWithSignatureBlock`.

**Depth 3 keeps every heading within H6**: Regression test — with `HeadingDepth = 3` (the
largest value the CLI accepts by default) and a package function with a parameter, emitting
succeeds, the deepest heading is H6, and it is the subprogram heading. Before the subprogram
layout change this wrote H7 and failed.
This scenario is tested by `VhdlEmitterSingleFile_Emit_Depth3WithSubprogram_NoHeadingAboveH6`.

**Entity with architecture produces Architectures section**: Verifies that an entity with an
associated architecture body produces an Architectures sub-section in the api file.
This scenario is tested by
`VhdlEmitterSingleFile_Emit_EntityWithArchitecture_ArchitectureSectionAppearsInOutput`.

**Architecture paragraph contains filename**: Verifies that the architecture entry paragraph
contains both the bold architecture name and the source filename in backticks.
This scenario is tested by
`VhdlEmitterSingleFile_Emit_EntityWithArchitecture_ArchitectureParagraphContainsFilename`.

**Entity with no generics omits Generics section**: Verifies that an entity with ports but no
generic declarations has no Generics heading and no `*None.*` placeholder paragraph, while its
Ports section is still written.
This scenario is tested by
`VhdlEmitterSingleFile_Emit_EntityWithNoGenerics_OmitsGenericsSection`.

**Entity with no ports omits Ports section**: Verifies that an entity with generics but no port
declarations has no Ports heading, while its Generics section is still written.
This scenario is tested by
`VhdlEmitterSingleFile_Emit_EntityWithNoPorts_OmitsPortsSection`.

**Entity with generics emits Generics table**: Verifies that an entity with a generic produces a
Generics heading followed directly by a table row holding the generic's name, type, default value,
and summary.
This scenario is tested by
`VhdlEmitterSingleFile_Emit_EntityWithGenerics_EmitsGenericsTable`.

**Entity with tests emits Tests list**: Verifies that an entity whose doc comment has two test
descriptions gets an H{depth+3} Tests heading directly after its details paragraph, followed by the
paragraph `- Output is low.\n- Output is high.` and then the Ports heading.
This scenario is tested by
`VhdlEmitterSingleFile_Emit_EntityWithTests_EmitsTestsList`.

**Package and subprogram with tests emit Tests lists**: Verifies that a package with a test
description gets an H{depth+3} Tests list in its section and that its subprogram gets no Tests
heading but a `**Tests:**` paragraph after its summary, followed by the list and then the
parameters table.
This scenario is tested by
`VhdlEmitterSingleFile_Emit_SubprogramWithTests_EmitsTestsList`.

**Tests at depth 3 stay within H6**: Verifies that with `HeadingDepth = 3` the entity and package
Tests headings and the subprogram heading are H6 and no heading is deeper.
This scenario is tested by
`VhdlEmitterSingleFile_Emit_Depth3WithTests_NoHeadingAboveH6`.

**Compact members turn Tests headings into anchored entries**: Verifies that with compact members
no Tests heading is written, the entity and package Tests sections are anchored `**Tests**`
entries, the subprogram keeps its `**Tests:**` label, and all three lists are written.
This scenario is tested by
`VhdlEmitterSingleFile_Emit_CompactMembersWithTests_TestsAreAnchoredEntries`.

**Items without tests omit Tests heading**: Verifies that no Tests heading is written when the
entity, package, and subprogram doc comments have no test descriptions.
This scenario is tested by
`VhdlEmitterSingleFile_Emit_EntityWithoutTests_OmitsTestsHeading`.

**Entity section contains attribution paragraph**: Verifies that the entity section includes
an attribution paragraph naming the source file.
This scenario is tested by
`VhdlEmitterSingleFile_Emit_Entity_SectionContainsEntityAttributionParagraph`.

**Package section contains attribution paragraph**: Verifies that the package section includes
an attribution paragraph naming the source file.
This scenario is tested by
`VhdlEmitterSingleFile_Emit_Package_SectionContainsPackageAttributionParagraph`.

**Subprogram with parameters emits a parameters table without a heading**: Verifies that a
subprogram with formal parameters produces the Name/Type/Description table and no Parameters
heading.
This scenario is tested by
`VhdlEmitterSingleFile_Emit_SubprogramWithParameters_EmitsParametersTableWithoutHeading`.

**Function subprogram emits a Returns paragraph**: Verifies that a function subprogram produces
the paragraph `**Returns:** The natural value.` and no Returns heading.
This scenario is tested by
`VhdlEmitterSingleFile_Emit_FunctionSubprogram_EmitsReturnsParagraph`.

**Parameters table has correct headers**: Verifies that the parameters table headers are
Name, Type, Description (no Mode column).
This scenario is tested by
`VhdlEmitterSingleFile_Emit_SubprogramWithParameters_ParametersTableHasCorrectHeaders`.

**Plain parameter type cell is bare type name**: Verifies that a parameter with empty mode
shows only the bare type name without a direction prefix.
This scenario is tested by
`VhdlEmitterSingleFile_Emit_SubprogramWithPlainParameter_TypeCellIsBareTypeName`.

**Directed parameter type cell is prefixed with direction**: Verifies that a parameter with
an explicit direction has the direction keyword prepended to the type name in the Type cell.
This scenario is tested by
`VhdlEmitterSingleFile_Emit_SubprogramWithDirectedParameter_TypeCellPrefixedWithDirection`.

**Custom title replaces the top heading**: Verifies that `EmitConfig.Title` is written as the
H1 top heading and that no heading contains the default `API Reference` text. This scenario is
tested by `VhdlEmitterSingleFile_Emit_CustomTitle_UsesTitleHeading`.

**Omitted title promotes every heading**: Verifies, at depth 1 (lowest boundary) and depth 3,
that with `EmitConfig.OmitTitle` no title is written, the `Entities` heading is first at the
configured depth, the entity is one level below it, and its `Generics` section two levels below
it. This scenario is tested by `VhdlEmitterSingleFile_Emit_OmitTitle_FirstHeadingIsGroupAtDepth`.

**Compact members turn sections into anchored entries**: Verifies that with
`EmitConfig.CompactMembers` the package stays an H3 heading, no heading is deeper than H3, and
the subprogram is written as `<a id="to_natural"></a>**to\_natural**`, with the underscore
escaped and kept in the id. This scenario is tested
by `VhdlEmitterSingleFile_Emit_CompactMembers_SectionsAreAnchoredEntries`.

**Section named like a later package gets a unique anchor**: Verifies that with compact members
the Ports section of an entity is anchored `ports-1`, because the later package heading `ports`
has the id `ports`, so no id of the page repeats. This scenario is tested by
`VhdlEmitterSingleFile_Emit_CompactSectionNamedLikeLaterPackage_AllIdsUnique`.

**Default output has no anchors**: Verifies that without compact members the subprogram is an
H4 heading and no paragraph contains an explicit anchor, so the default output is unchanged.
This scenario is tested by `VhdlEmitterSingleFile_Emit_DefaultConfig_NoAnchorsEmitted`.

**Compact level deeper than H6 is rejected before opening**: Verifies that with
`EmitConfig.CompactMembers` and `HeadingDepth` 5, or 6 with `OmitTitle` (an entity and package
level of H7), `Emit` throws `ArgumentOutOfRangeException` and the factory has created no
writer, so no `api.md` writer is opened and left undisposed. This scenario is tested by
`VhdlEmitterSingleFile_Emit_CompactMembersMemberLevelAboveH6_ThrowsWithoutOpeningWriter`.

**Architecture internals list documented items only**: Verifies that an architecture with documented
and undocumented types, constants, signals, and processes is followed by exactly one list paragraph
holding the documented items in the order types, constants, signals, processes (a multi-line type
definition on one line, a signal value only when declared), and that the undocumented type, signal,
and process (one with an empty summary) do not appear. This scenario is tested by
`VhdlEmitterSingleFile_Emit_ArchitectureWithInternals_ListsDocumentedOnly`.

**Protected type methods in the type entry**: Verifies that the protected type entry is followed by its summary,
a `**Methods:**` label, and for each method a bold label with its kind followed by its signature, summary,
parameters table, and Returns paragraph, that the overloads are labeled `set(string)` and `set(natural)`, and
that no method gets a heading. Tested by `VhdlEmitterSingleFile_Emit_ProtectedType_WritesMethodsInTypeEntry`.

**Overloaded subprograms get distinct anchors**: Verifies, with compact members, that the overloads
`log(string)` and `log(string, natural)` are anchored entries whose anchors are the distinct slugs of their
labels. Tested by `VhdlEmitterSingleFile_Emit_OverloadedSubprograms_HeadingsAndAnchorsDistinct`.

**File description with entity and package**: Verifies that the file description paragraph and its
details follow the entity details and come right before the entity's Tests heading, and that they
also follow the description of the package declared in the same file. This scenario is tested by
`VhdlEmitterSingleFile_Emit_FileDoc_ShownWithEntityAndPackage`.

**The api.md page is completed**: Emits a package with subprograms with and without compact members and
verifies that the single `api.md` writer was completed. Tested by
`VhdlEmitterSingleFile_Emit_PackageWithSubprograms_CompletesPage`.

**The page starts with the duplicate-heading directive**: Emits a package with subprograms with the
default options and with compact members and the title left out, and verifies that the first block of
`api.md` is `<!-- markdownlint-disable MD024 -->` and that it is written once, as for every language.
Tested by `VhdlEmitterSingleFile_Emit_PackageWithSubprograms_StartsWithDuplicateHeadingsDirective`.

**Extended identifiers render literally**: Emits the extended-identifier model and verifies the
headings `\\my\*name\\`, `\\my|pkg\\`, and `\\my\*func\\`, the bold entries of the architecture,
type, constant, and component, and the cells `\\w|d\\`, `\\a|b\\`, and `\\x\*\\`. Tested by
`VhdlEmitterSingleFile_Emit_ExtendedIdentifiers_EscapesHeadingsEntriesAndCells`.

**Anchors of extended identifiers**: Verifies that with compact members the function `\my*func\`
is written `**\\my\*func\\**`, escaped once, with the anchor that is the slug of the raw
identifier. Tested by `VhdlEmitterSingleFile_Emit_ExtendedIdentifiers_AnchorsAreSlugOfIdentifier`.

**Entities differing in case keep their architectures**: Verifies that the sections of `\Bus\`
and `\bus\` each list only their own architecture. Tested by
`VhdlEmitterSingleFile_Emit_ExtendedEntitiesDifferingInCase_ListOwnArchitecturesOnly`.

**Parameters differing in case keep their descriptions**: Verifies that the parameters `\Bus\` and
`\bus\`, each documented with its own `@param`, show `Upper bus.` and `Lower bus.` in their rows.
Tested by `VhdlEmitterSingleFile_Emit_ExtendedParametersDifferingInCase_DescribeOwnParameters`.

**Basic parameter matches regardless of case**: Verifies that the parameter `Count` shows the
description of `@param COUNT`. Tested by
`VhdlEmitterSingleFile_Emit_BasicParameterDifferingInCase_ShowsDescription`.

**Landing text headings at the section level**: Verifies that a description's setext level-1 heading is written at
level 2 and its `##` at level 3, before the level-2 Entities section. This scenario is tested by
`VhdlEmitterSingleFile_Emit_LandingTextWithHeadings_AtSectionLevel`.
