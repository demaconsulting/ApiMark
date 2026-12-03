## SysML2Tools

### Verification Approach

SysML2Tools is verified by its self-validation and by FileAssert. The CI build-docs job runs
`dotnet sysml2tools --validate --results artifacts/sysml2tools-self-validation.trx`, which exercises the
built-in test suite and records the results for ReqStream. After the job renders the views of the real model,
FileAssert (`fileassert design`) asserts that each declared view's SVG exists and is well-formed XML.

### Test Environment

The CI build-docs job (Windows) with the tool restored from the tool manifest. The CI quality-checks job also
lints the model through `lint.ps1 -All`.

### Acceptance Criteria

- The self-validation step exits with code 0 and every named test passes.
- `SysML2Tools_DesignDiagramsSvg` passes.
- The requirements `ApiMark-OTS-SysML2Tools-Lint` and `ApiMark-OTS-SysML2Tools-Render` are linked to
  their named tests in the ReqStream trace matrix.

### Test Scenarios

**Model lint**: SysML2Tools shall report the syntax and reference errors of a model. This scenario is confirmed
by `SysML2Tools_LintSelfTest`.

**SVG rendering**: SysML2Tools shall render a view to SVG. This scenario is confirmed by
`SysML2Tools_RenderSvgSelfTest`.

**Design diagrams**: every view declared in `docs/sysml2/views/design-views.sysml` shall be rendered to
`docs/design/generated/`. This scenario is confirmed by `SysML2Tools_DesignDiagramsSvg`.
