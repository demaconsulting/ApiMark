## VhdlEmitterGradualDisclosure

### Verification Approach

`VhdlEmitterGradualDisclosure` is verified with unit tests in
`test/ApiMark.Vhdl.Tests/VhdlEmitterGradualDisclosureTests.cs` using in-memory test doubles.
A minimal `VhdlFileModel` is constructed directly without invoking the parser, and an
`InMemoryMarkdownWriterFactory` captures emitted output. Tests confirm that the correct files
are created and that the api index page contains expected content.

### Test Environment

Standard .NET test runner (`dotnet test`). No external tools, services, or privileged
configuration are required.

### Acceptance Criteria

- Extended identifiers are escaped in headings, link texts, bold entries, and cells; a pipe is left
  for the table writer, and package names, file names, and definitions are code spans.
- A generic type or default value written over several lines is one line in its cell.
- An entity page lists only the architectures of the same VHDL identifier.
- Each parameter row of a subprogram page shows the `@param` description of the same VHDL identifier:
  extended identifiers differing in case keep their own descriptions, and a basic identifier matches
  regardless of case.
- `VhdlEmitterGradualDisclosure.Emit` produces an api index page in the writer factory output.
- `VhdlEmitterGradualDisclosure.Emit` produces at least one entity detail page in addition to
  the api index page.
- The api index page content includes the library name as a heading.
- When an entity has architectures that implement it, the entity detail page includes an
  Architectures section rendered inline (not as separate files).
- An entity page's Generics and Ports sections are written only when the entity declares at
  least one generic or port, respectively; no empty-section placeholder is written.
- The `@test` descriptions of an entity, package, or subprogram are written as a bulleted list
  under an H2 Tests heading on the item's page, after its description; no Tests heading is
  written on the page of an item without test descriptions.
- The documented types, constants, signals, and labeled processes of an architecture are written
  as one bulleted list right after the architecture's paragraph on the entity page; undocumented
  internals are not written.
- The file-level description is written as ``File `name`: summary`` plus its details after the
  description on the page of every entity and package declared in the file, before the first H2
  heading, and not on the api index page.
- The methods of a protected type are listed in its Types entry on the package page after a `**Methods:**`
  label, each as a link with its label, kind, and summary, and each method gets a detail page in
  `{package}/{type}/` attributed to the type and package; every link resolves to a written page.
- Overloaded subprograms and methods are listed and headed with their type profiles, while their page names
  stay numbered in declaration order (`log.md`, `log-2.md`), also for case twins whose later twin sorts first.

### Test Scenarios

**Creates api index page**: Verifies that emitting minimal VHDL model data results in an api
index page being created by the writer factory.
This scenario is tested by
`VhdlEmitterGradualDisclosure_Emit_MinimalData_CreatesApiIndexPage`.

**Creates entity page**: Verifies that emitting minimal VHDL model data results in at least
one entity detail page being created by the writer factory, confirming per-entity emission.
This scenario is tested by
`VhdlEmitterGradualDisclosure_Emit_MinimalData_CreatesEntityPage`.

**Api index contains library name heading**: Verifies that the api index page produced by the
emitter contains the library name as a heading, confirming that library metadata is rendered
correctly.
This scenario is tested by
`VhdlEmitterGradualDisclosure_Emit_MinimalData_ApiIndexContainsLibraryNameHeading`.

**Architecture rendered inline on entity page**: Verifies that when an entity has associated
architectures, those architectures appear as an inline section on the entity detail page rather
than as separate files, confirming that the gradual-disclosure emitter does not create
standalone architecture pages.
This scenario is tested by
`VhdlEmitterGradualDisclosure_Emit_WithArchitecture_EntityPageHasInlineArchitecturesSection`.

**Subprogram detail file is created**: Verifies that for each subprogram declared in a package,
the gradual-disclosure emitter creates a dedicated detail file placed under a per-package
subfolder (`{packageName}/{subprogramName}.md`).
This scenario is tested by
`VhdlEmitterGradualDisclosure_Emit_PackageWithSubprograms_CreatesSubprogramDetailFile`.

**Subprogram detail file has Signature heading**: Verifies that the subprogram detail file
contains a Signature heading, confirming that the subprogram signature text is rendered in the
detail page.
This scenario is tested by
`VhdlEmitterGradualDisclosure_Emit_PackageWithSubprograms_SubprogramDetailFileHasSignatureHeading`.

**Package page link uses subfolder path**: Verifies that the package page paragraph linking to a
subprogram uses the subfolder path format (`{packageName}/{subprogramName}.md`), confirming
correct relative navigation between the package index and subprogram detail pages.
This scenario is tested by
`VhdlEmitterGradualDisclosure_Emit_PackageWithSubprograms_PackagePageLinkUsesSubfolderPath`.

**Package page emits Subprograms section**: Verifies that the package page includes a Subprograms
section listing each subprogram, confirming that the package detail page provides a navigable
index of its declared subprograms.
This scenario is tested by
`VhdlEmitterGradualDisclosure_Emit_PackageWithSubprograms_EmitsSubprogramsSection`.

**Entity or package named api**: Verifies that an entity named `Api` and a package named `API` are
written to `Api-` and `API-` at the root, that the `api` index page keeps its own content, and that
the index links to the moved pages. Tested by
`VhdlEmitterGradualDisclosure_Emit_EntityAndPackageNamedApi_DoNotOverwriteApiIndexPage`.

**Custom title replaces the index heading**: Verifies that `EmitConfig.Title` is written as the
H1 heading of the `api.md` index page. Tested by
`VhdlEmitterGradualDisclosure_Emit_CustomTitle_IndexUsesTitle`.

**Entity with no generics omits Generics section**: Verifies that the page of an entity with ports
but no generic declarations has no Generics heading and no `*None.*` placeholder paragraph, while
its Ports section is still written.
This scenario is tested by
`VhdlEmitterGradualDisclosure_Emit_EntityWithNoGenerics_OmitsGenericsSection`.

**Entity with no ports omits Ports section**: Verifies that the page of an entity with generics but
no port declarations has no Ports heading, while its Generics section is still written.
This scenario is tested by
`VhdlEmitterGradualDisclosure_Emit_EntityWithNoPorts_OmitsPortsSection`.

**Entity with generics emits Generics table**: Verifies that the page of an entity with a generic
has a Generics heading followed directly by a table row holding the generic's name, type, default
value, and summary.
This scenario is tested by
`VhdlEmitterGradualDisclosure_Emit_EntityWithGenerics_EmitsGenericsTable`.

**Entity page with tests emits Tests list**: Verifies that the page of an entity whose doc comment
has two test descriptions has an H2 Tests heading directly after its details paragraph, followed by
the paragraph `- Output is low.\n- Output is high.` and then the Ports heading.
This scenario is tested by
`VhdlEmitterGradualDisclosure_Emit_EntityWithTests_EmitsTestsList`.

**Package and subprogram pages with tests emit Tests lists**: Verifies that the package page has an
H2 Tests list before its Subprograms section and that the subprogram detail page has an H2 Tests list
before its Parameters heading.
This scenario is tested by
`VhdlEmitterGradualDisclosure_Emit_SubprogramWithTests_DetailPageEmitsTestsList`.

**Pages without tests omit Tests heading**: Verifies that no page has a Tests heading when the
entity, package, and subprogram doc comments have no test descriptions.
This scenario is tested by
`VhdlEmitterGradualDisclosure_Emit_EntityWithoutTests_OmitsTestsHeading`.

**Architecture internals list documented items only**: Verifies that on the entity page the
architecture paragraph is followed by exactly one list paragraph holding the documented internals in
the order types, constants, signals, processes, and that the undocumented signal and process do not
appear. This scenario is tested by
`VhdlEmitterGradualDisclosure_Emit_ArchitectureWithInternals_ListsDocumentedOnly`.

**Protected type methods linked from the package page**: Verifies that the protected type entry on the package
page is followed by its summary, a `**Methods:**` label, and for each method a linked label with its kind and
summary (`set(string)` and `set(natural)` linking to `counter_pkg/counter_t/set.md` and `set-2.md`), that every
method has its detail page, and that every link of the package page resolves. Tested by
`VhdlEmitterGradualDisclosure_Emit_ProtectedType_ListsLinkedMethods`.

**Protected type method detail page**: Verifies that a method detail page is headed by the method's label
(`set(natural)`, or the plain `get`), attributes the method to its protected type and package, and follows the
subprogram detail layout. Tested by
`VhdlEmitterGradualDisclosure_Emit_ProtectedTypeMethod_DetailPageAttributedToType`.

**Overloaded subprograms labeled with their type profile**: Verifies that the overloads `log(string)` and
`log(string, natural)` are listed and headed with their type profiles while their pages keep the names `log` and
`log-2`. Tested by `VhdlEmitterGradualDisclosure_Emit_OverloadedSubprograms_LabeledWithTypeProfile`.

**Protected type method page names**: Verifies that the methods of a protected type get pages in a folder named
after the type, overloads differing in case numbered (`get-2`), that a package subprogram named like the type
keeps its page while the type folder gets `-2`, and that a protected type without methods gets no folder. Tested
by `VhdlNames_ProtectedTypeMethods_GetPagesInTypeFolder`.

**Case-twin overloads numbered in declaration order**: Verifies that the package procedures `add` then `Add` and the
protected type methods `get` then `Get` get the pages `add`, `Add-2`, `get`, and `Get-2`: the first declared keeps the
plain name although the upper-case twin sorts first. Tested by
`VhdlNames_CaseTwinOverloadsLowerCaseFirst_NumberedInDeclarationOrder`.

**File description on entity and package pages**: Verifies that the file description paragraph and its
details follow the entity details and come right before the H2 Tests heading on the entity page, that
they also follow the description on the package page, and that the api index page does not show them.
This scenario is tested by `VhdlEmitterGradualDisclosure_Emit_FileDoc_ShownOnEntityPage`.

**Every page is completed**: Emits models with an entity and architecture, with package members, and
with a parameterized subprogram, and verifies that every page writer (index, entity, package, and
subprogram pages) was completed. Tested by
`VhdlEmitterGradualDisclosure_Emit_EntitiesAndPackages_CompletesEveryPage`.

**Extended identifiers render literally**: Emits a model whose entity, generic, port,
architecture, package, type, function, and parameter are extended identifiers, and verifies the
headings `\\my\*name\\`, `\\my|pkg\\`, and `\\my\*func\\`, the link texts and cells
`\\my\*name\\`, `\\my|pkg\\`, `\\w|d\\`, `\\a|b\\`, and `\\x\*\\`, the bold entries of the
architecture and type, the subprogram link, and the attribution `*Function in` followed by the
package name as a code span. Tested by
`VhdlEmitterGradualDisclosure_Emit_ExtendedIdentifiers_EscapesHeadingsLinkTextAndCells`.

**Multi-line generic on one line**: Verifies that the generic type `std_logic_vector(` followed by
a line break and `7 downto 0)`, and a default value broken after `=>`, are written as
`std_logic_vector( 7 downto 0)` and `(others =\> '0')`. Tested by
`VhdlEmitterGradualDisclosure_Emit_MultiLineGenericType_WritesOneLineCell`.

**Entities differing in case keep their architectures**: Verifies that the pages of `\Bus\` and
`\bus\` each list only their own architecture. Tested by
`VhdlEmitterGradualDisclosure_Emit_ExtendedEntitiesDifferingInCase_ListOwnArchitecturesOnly`.

**Parameters differing in case keep their descriptions**: Verifies that on the subprogram page the
parameters `\Bus\` and `\bus\`, each documented with its own `@param`, show `Upper bus.` and
`Lower bus.` in their rows. Tested by
`VhdlEmitterGradualDisclosure_Emit_ExtendedParametersDifferingInCase_DescribeOwnParameters`.

**Basic parameter matches regardless of case**: Verifies that the parameter `Count` shows the
description of `@param COUNT`. Tested by
`VhdlEmitterGradualDisclosure_Emit_BasicParameterDifferingInCase_ShowsDescription`.

**Landing text headings nest below the title**: Verifies that a description's `#` and `##` headings are written at
levels 2 and 3 before the `## Entities` section, and that a heading inside a block quote stays text with a
backslash. This scenario is tested by `VhdlEmitterGradualDisclosure_Emit_LandingTextWithHeadings_DemotedBelowTitle`.
