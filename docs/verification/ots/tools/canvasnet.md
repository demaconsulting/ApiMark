## CanvasNet

### Verification Approach

CanvasNet is verified by its self-validation. The CI build-docs job runs
`dotnet canvasnet --validate --results artifacts/canvasnet-self-validation.trx`, which exercises the built-in
test suite and records the results for ReqStream. In addition, `docs/images/render-hero.ps1 -Check` draws
`docs/images/hero.svg` with `canvasnet render`, compares the drawing with the committed `hero.png` with
`canvasnet compare`, and fails when the committed PNG is missing or differs, which shows that the renderer
and the comparison work on the real image.

### Test Environment

The CI build-docs job with the tool restored from the tool manifest.

### Acceptance Criteria

- The self-validation step exits with code 0 and every named test passes.
- The requirement `ApiMark-OTS-CanvasNet-Render` is linked to its named tests in the ReqStream trace matrix.

### Test Scenarios

**PNG rendering**: CanvasNet shall render an SVG drawing to PNG. This scenario is confirmed by
`CanvasNetTool_RenderPng`.

**Image comparison**: CanvasNet shall compare two images against thresholds and report differing images with
a non-zero exit code. This scenario is confirmed by `CanvasNetTool_Compare`.
