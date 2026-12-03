## CanvasNet

### Verification Approach

CanvasNet is verified by its self-validation. The CI build-docs job runs
`dotnet canvasnet --validate --results artifacts/canvasnet-self-validation.trx` before the first document is
compiled, which exercises the built-in test suite and records the results for ReqStream. Every Pandoc step of
the job then runs the CanvasNet filter, and FileAssert checks each generated document.

### Test Environment

The CI build-docs job (Windows) with the tool restored from the tool manifest.

### Acceptance Criteria

- The self-validation step exits with code 0 and every named test passes.
- The requirements `ApiMark-OTS-CanvasNet-PandocFilter` and `ApiMark-OTS-CanvasNet-Render` are linked to
  their named tests in the ReqStream trace matrix.

### Test Scenarios

**Pandoc filter**: CanvasNet shall render diagram blocks as a Pandoc filter. This scenario is confirmed by
`CanvasNetTool_PandocFilter`.

**Mermaid rendering**: CanvasNet shall render a Mermaid diagram. This scenario is confirmed by
`CanvasNetTool_RenderMermaid`.

**SVG rendering**: CanvasNet shall render to SVG. This scenario is confirmed by `CanvasNetTool_RenderSvg`.

**PNG rendering**: CanvasNet shall render to PNG. This scenario is confirmed by `CanvasNetTool_RenderPng`.

**Image comparison**: CanvasNet shall compare two images against thresholds. This scenario is confirmed by
`CanvasNetTool_Compare`.
