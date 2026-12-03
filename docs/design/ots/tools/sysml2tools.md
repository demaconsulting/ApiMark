## SysML2Tools

### Purpose

SysML2Tools (`DemaConsulting.SysML2Tools.Tool`) validates the SysML2 architecture model under `docs/sysml2/`
and renders its declared views to the SVG diagrams embedded in the design document.

### Features Used

- **Linting**: `sysml2tools lint --strict-unresolved` checks the model for syntax and reference errors.
- **Rendering**: `sysml2tools render --format svg` writes one SVG per declared view to
  `docs/design/generated/`.
- **Self-validation**: runs its built-in test suite and writes the results (`--validate --results`).

### Integration Pattern

SysML2Tools is installed as a `dotnet` tool via the `dotnet-tools.json` manifest. `lint.ps1` runs the lint
command on all `.sysml` files. The build-docs job runs the self-validation, renders the views before the
design document is compiled, and FileAssert (`SysML2Tools_DesignDiagramsSvg`) asserts that every declared
view was rendered.
