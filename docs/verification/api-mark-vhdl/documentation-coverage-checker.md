## DocumentationCoverageChecker

### Verification Approach

`DocumentationCoverageChecker` is unit-tested against real parsed VHDL file
models. `mux.vhd`/`counter.vhd`/`common_types.vhd` (all fully documented, an
existing shared fixture) verify the zero-violation and tier-parity scenarios;
a dedicated new fixture, `undocumented.vhd`, intentionally leaves its entity,
generic, port, package, type, constant, component, and subprogram
undocumented, plus declares an architecture with an intentionally
undocumented internal signal, so a single test file can cover every
violation-kind scenario and the architecture-internals scope-boundary
scenario without disturbing any existing fully-documented fixture. The
`sequencer.vhd` fixture, whose entity, ports, and architecture are
documented while some architecture internals are not, verifies that
internals are not checked at the `All` tier. No
mocking is required. Tests exercise both the checker indirectly through
`VhdlGenerator.CheckDocumentationCoverage` and the enforcement-tier
validation/fallback contract of `VhdlGenerator` itself.

### Test Environment

N/A - standard test environment using the .NET test runner is sufficient;
VHDL parsing does not depend on any external tool (unlike the C++ checker's
dependency on clang).

### Acceptance Criteria

- All `DocumentationCoverageChecker` tests pass with zero failures.
- A fully documented file (`counter.vhd`) reports zero violations, with a
  non-zero `CheckedCount`.
- An undocumented entity, its generic, and its ports are each reported with
  the correct `Kind` (`Entity`, `Generic`, `Port`) and qualified display name.
- An undocumented package, and its type, constant, component, and subprogram,
  are each reported with the correct `Kind` (`Package`, `Type`, `Constant`,
  `Component`, `Subprogram`) and qualified display name.
- An undocumented generic of a generic package, field of a record type, and
  generic and port of a component are each reported (`Generic`, `Field`,
  `Port`) with their dotted display names, while an undocumented package
  signal is neither flagged nor counted.
- An undocumented generic and method of a protected type in a package are reported (`Generic`, `Method`)
  with their dotted display names, while the protected types of an architecture are neither flagged nor
  counted.
- Undocumented overloads of a protected type method or a package subprogram are reported under their overload
  labels (`pkg.counter_t.set(string)`, `pkg.log(string)`), and a name that is not overloaded under its plain name.
- An undocumented architecture-internal signal is **never** flagged — no
  violation's `Kind` or `DisplayName` references it — proving the
  public-interface-only scope boundary is honored, not merely coincidentally
  absent, even though the signal is parsed into the model.
- Undocumented architecture internals (a signal and a labeled process) are
  neither flagged nor counted at the `All` tier.
- `Public`, `PublicAndProtected`, and `All` all produce an identical
  `CheckedCount` and `UndocumentedCount`, since VHDL has no visibility
  concept.
- `VhdlGenerator.CheckDocumentationCoverage` throws
  `InvalidOperationException` when called before `Parse`, throws
  `ArgumentException` for an unrecognized tier value, falls back to
  `VhdlGeneratorOptions.EnforceDocsVisibility` when the method parameter is
  null or empty, and throws `InvalidOperationException` when no tier is
  configured by either source.

### Test Scenarios

**Fully documented files report zero violations**: Verifies that scanning
the fully documented `counter.vhd` fixture at the `Public` tier reports zero
violations with a positive `CheckedCount`. This scenario is tested by
`Check_FullyDocumentedFiles_ReportsZeroViolations`.

**Undocumented entity reports entity, generic, and port violations**:
Verifies that `undocumented.vhd`'s entity, generic, and both ports are each
reported with the correct `Kind` and qualified display name
(`undocumented_entity`, `undocumented_entity.WIDTH`,
`undocumented_entity.clk`, `undocumented_entity.y`). This scenario is tested
by `Check_UndocumentedEntity_ReportsEntityGenericAndPortViolations`.

**Undocumented package reports package and member violations**: Verifies
that `undocumented.vhd`'s package and its type, constant, component, and
subprogram are each reported with the correct `Kind` and qualified display
name. This scenario is tested by
`Check_UndocumentedPackage_ReportsPackageAndMemberViolations`.

**Package generics, record fields, and component interface**: Verifies,
on an in-memory model, that the undocumented generic `pkg.N`, field
`pkg.rec_t.a`, component generic `pkg.comp.G`, and component port
`pkg.comp.i` are reported in that order, that the undocumented package
signal is not, and that seven declarations are checked. This scenario is
tested by `Check_PackageGenericsFieldsAndComponentInterface_ReportsViolations`.

**Protected type generics and methods**: Verifies, on an in-memory model, that the undocumented generic
`pkg.counter_t.depth` and method `pkg.counter_t.reset` of a protected type in a package are reported, that the
undocumented protected type of an architecture is not, and that six declarations are checked. This scenario is
tested by `Check_ProtectedTypeGenericsAndMethods_ReportsViolations`.

**Undocumented overloads are reported under their labels**: Verifies, on an in-memory model, that the
undocumented overloads `set(string)` and `set(natural)` of a protected type method and `log(string)` of a package
procedure are reported under those labels, that the function `get` and the procedure `run`, which are not
overloaded, keep their plain names, that the documented overload `log(string, natural)` is not reported, and that
eight declarations are checked. This scenario is tested by
`Check_UndocumentedOverloads_ReportedWithTypeProfiles`.

**Architecture-internal signal is never flagged (scope boundary, not a
bug)**: Verifies that `undocumented.vhd`'s intentionally undocumented
architecture-internal signal (`internal_undocumented_signal`) never appears
in any violation's `DisplayName`, and that no violation uses a `"Signal"`
kind at all — proving architecture internals are genuinely out of scope for
this checker rather than merely happening to pass. This scenario is tested
by `Check_ArchitectureInternalSignal_IsNeverFlagged`.

**Architecture internals are not checked at the All tier**: Verifies that
`sequencer.vhd`, whose architecture has the undocumented signal `scratch`
and the undocumented process `undocumented_proc`, reports no violations at
the `All` tier and checks only its entity, its three ports, and its
architecture (`CheckedCount` of 5). This scenario is tested by
`Check_ArchitectureInternalsAtTierAll_NeverFlagged`.

**All three enforcement tiers produce identical results**: Verifies that
`Public`, `PublicAndProtected`, and `All` all report the same `CheckedCount`
and `UndocumentedCount` for the same file, confirming VHDL's lack of a
visibility concept is honored uniformly across the CLI vocabulary. This
scenario is tested by `Check_AllThreeEnforceTiers_ProduceIdenticalResults`.

**CheckDocumentationCoverage before Parse throws**: Verifies that calling
`VhdlGenerator.CheckDocumentationCoverage` before `Parse` has completed
throws `InvalidOperationException` naming `Parse` in its message. This
scenario is tested by
`VhdlGenerator_CheckDocumentationCoverage_BeforeParse_ThrowsInvalidOperationException`.

**Invalid enforcement tier throws ArgumentException**: Verifies that an
unrecognized tier string (`"NotAVisibilityTier"`) throws `ArgumentException`.
This scenario is tested by
`VhdlGenerator_CheckDocumentationCoverage_InvalidEnforceTier_ThrowsArgumentException`.

**Null enforcement tier falls back to the configured options value**:
Verifies that passing `null` as the tier parameter falls back to
`VhdlGeneratorOptions.EnforceDocsVisibility` when it is set. This scenario is
tested by
`VhdlGenerator_CheckDocumentationCoverage_NullEnforceTier_FallsBackToOptionsValue`.

**No tier configured by either source throws InvalidOperationException**:
Verifies that calling with a null tier parameter, when
`EnforceDocsVisibility` is also left unset, throws
`InvalidOperationException` naming `EnforceDocsVisibility` in its message.
This scenario is tested by
`VhdlGenerator_CheckDocumentationCoverage_NoTierConfigured_ThrowsInvalidOperationException`.
