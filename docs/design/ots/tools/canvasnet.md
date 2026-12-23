## CanvasNet

### Purpose

CanvasNet (`DemaConsulting.CanvasNet.Tool`) is chosen to draw the README hero image at authoring time: it
renders the SVG source of the image (`docs/images/hero.svg`) to the PNG image that the README shows
(`docs/images/hero.png`), and compares a fresh drawing with the committed PNG. The documents of the
repository are compiled by PrintMark, which draws their diagrams itself, so CanvasNet is not a part of the
document pipeline.

### Features Used

- **Rendering**: `docs/images/render-hero.ps1` renders `docs/images/hero.svg` to PNG (`canvasnet render`).
- **Image comparison**: `docs/images/render-hero.ps1 -Check` compares the committed PNG with a fresh drawing
  against difference thresholds (`canvasnet compare`).
- **Self-validation**: runs its built-in test suite and writes the results (`--validate --results`).

### Integration Pattern

CanvasNet is installed as a `dotnet` tool via the `dotnet-tools.json` manifest. `docs/images/render-hero.ps1`
runs `dotnet canvasnet render` to draw the hero image, and with `-Check` runs `dotnet canvasnet compare` to
check that the committed image is current. The build-docs job runs the self-validation and stores
`artifacts/canvasnet-self-validation.trx` as OTS evidence. Each invocation is a single process call with no
persistent state.
