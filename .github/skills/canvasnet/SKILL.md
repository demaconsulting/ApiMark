---
name: canvasnet
description: Create, render, and visually verify diagrams and figures (SVG, Mermaid, Vega-Lite, OpenSCAD) with the CanvasNet tool, including framed figures with callouts. PrintMark takes these sources (and PDF pages, Visio, PowerPoint, composite SVGs) as direct figure references, so use CanvasNet to author and check them, and to render PNGs for consumers outside PrintMark and committed images such as README banners. Use this when asked to draw, chart, or illustrate something for documentation, or when a diagram source in the repository needs to be updated or re-rendered.
---

# CanvasNet Skill

CanvasNet draws SVG drawings, Mermaid diagrams (`.mmd`), Vega-Lite charts (`.vl.json`), OpenSCAD
models (`.scad`), and pages of PDF, PPTX, and VSDX documents, so an agent can create a picture,
look at the result, and refine it. For *when* a diagram belongs in a document, follow
`.github/standards/diagram-documentation.md`. This skill covers how to use the tool and where its
own help is.

## Prerequisites

`canvasnet` is a local .NET tool (`DemaConsulting.CanvasNet.Tool`) pinned in
`.config/dotnet-tools.json`; add it to the manifest if it is missing. Run it inside the repository:

```pwsh
dotnet tool restore
dotnet canvasnet --help
```

## Learn the tool from its own help

The help always matches the version you run and is a tree of short cards. Each card ends with
*See also* links to the next cards worth reading. Do not rely on memory or on this skill for
format details:

```pwsh
dotnet canvasnet help topics          # every card, one line each
dotnet canvasnet help mermaid         # a format's index card; then, e.g., help mermaid flowchart
dotnet canvasnet help style           # making pictures look good, linking to each format's style card
dotnet canvasnet help composition     # figures that combine diagrams, charts, models, and pages
dotnet canvasnet help <card> --examples
```

Before authoring, read the card for the format and the diagram type, particularly what is not
supported, and follow its *See also* links to the style and composition cards.

## Workflow

1. Write the source file next to where it will be used: beside the document that references it,
   or in `docs/images/`.
2. Render it with `--strict` to a scratch preview, so that unsupported constructs fail instead of
   being silently skipped:

   ```pwsh
   dotnet canvasnet render docs/images/name.svg -o preview.png --strict
   ```

3. **View the PNG** and critique it: clipped or overlapping text, uneven spacing, misaligned
   elements, unreadable labels, poor contrast. Fix the source and render again. The first render is
   rarely the final one.
4. When the picture will be published on a page of unknown theme, check it on a dark background
   too:

   ```pwsh
   dotnet canvasnet render docs/images/name.svg -o preview-dark.png --background "#0d1117" --strict
   ```

5. Decide what is committed, following the diagram standard:
   - **A picture in a PrintMark document** (SVG, including compositions, Mermaid, PlantUML,
     Vega-Lite, OpenSCAD, PDF pages, Visio, PowerPoint, MathML, or TeX): commit only the source; the
     document references it and PrintMark draws it. See *In PrintMark Documents*.
   - **A figure used outside PrintMark documents** (for example the README banner, a committed hero
     image): render the final PNG beside the source and commit both:

     ```pwsh
     dotnet canvasnet render docs/images/name.svg -o docs/images/name.png --strict
     ```

   Delete previews and other scratch output when done.

## Framed Figures and Callouts

For a figure with a frame, a title band, captions, and callouts that point at features of an
embedded diagram, chart, or model, read `dotnet canvasnet help svg framed-figure`. To place a
callout, use these in order of preference:

1. **Position bindings** (`help svg bindings`): an attribute such as
   `cn:x2y2="#flow node:send"` makes an arrow end exactly on that feature of the embedded picture.
2. **Reported positions** (`help positions`): `render --positions <selector> --json` reports where
   Mermaid and Vega-Lite features are drawn; OpenSCAD models report their anchors.
3. **Measuring** the rendered picture with `render --grid` and `inspect pixel`.

An SVG that embeds a diagram, chart, model, or document page can only be drawn by CanvasNet or by
PrintMark (which has CanvasNet built in). A PrintMark document references the composition directly.
For any other consumer, such as the README, publish its PNG, or write a copy that any SVG reader
shows with `dotnet canvasnet flatten`. `help svg fragments` covers choosing a page, a model view, a
variable, or a theme of an embedded picture.

## In PrintMark Documents

Documents are compiled by PrintMark (see the `printmark` skill), which has CanvasNet built in. No
filter, shim, or cache is involved: a document draws a picture straight
from its source, from either of two forms:

- **A file referenced as an image**: `![Flow](flow.mmd)`, `![Sales](sales.vl.json)`,
  `![Logo](logo.svg)`, `![Page](spec.pdf#page=2)`, `![Slide](deck.pptx#slide=3)`,
  `![Part](part.scad)`. The kind comes from the extension. A paragraph holding only one image is a
  numbered figure; its alt text is the caption.
- **A fenced block** whose language is `mermaid`, `plantuml` (or `puml`), or `vega-lite`
  (`vegalite`, `vl`), optionally followed by `caption=`, `alt=`, `width=`, and `height=`.

Sizes follow the image: `![Flow](flow.mmd){width=60% alt="..."}`. Read `printmark help markdown
figures` for the size, alt text, fallback, page and slide selection, and diagnostic rules.

What PrintMark embeds directly (the consuming repository's pinned `printmark` is authoritative; confirm
the specifics with `dotnet printmark help markdown figures`):

| Source (reference it directly) | Output |
| --- | --- |
| SVG, including a composition (flattened; linked files read through the file scope) | Vector |
| Mermaid (`.mmd` or a `mermaid` fence) | Vector |
| PlantUML (`.puml` or a `plantuml` fence) | Vector |
| Vega-Lite (`.vl.json` or a `vega-lite` fence) | Vector |
| MathML and TeX math | Vector |
| PDF pages (`f.pdf#page=2`), Visio (`.vsdx`), PowerPoint (`.pptx`), OpenSCAD (`.scad`) | Raster |
| PNG, JPEG, GIF, BMP, TIFF | Raster |

Reference every one of these directly and commit no render. Do not pre-flatten a composite SVG or
render a `.scad`, `.pdf`, `.pptx`, or `.vsdx` file to a PNG for a document. Reserve a CanvasNet
render for what PrintMark truly cannot take (a consumer outside PrintMark, such as the README) and
for committed hero images such as the README banner, which keep the source and the PNG together:

```pwsh
dotnet canvasnet render docs/images/hero.svg -o docs/images/hero.png --strict
```

Regenerate a committed PNG in the same commit whenever its source changes. Always compile the
document with `--strict`, and read the PM diagnostics: `PM0024` (file not found), `PM0025`
(unsupported or damaged), `PM0026` (a diagram has an error), `PM0038` (drawn as pixels,
information only).

## Habits

- **Transparent output.** Rendering flattens vector sources over white by default. Pass
  `--background transparent` when the diagram supplies its own card or background.
- **Rounded card.** For a diagram that must look right in light and dark themes, draw a rounded
  white `<rect>` with a thin border behind the content and render transparent.
- **Prefer solid colors.** PrintMark keeps `fill-opacity`, `stroke-opacity`, and simple `opacity`
  as vector graphics, but effects it cannot reproduce exactly (gradients, patterns, masks, clip
  paths, filters, group opacity over several children) make it draw the whole picture as pixels
  (`PM0038`). Use solid colors for anything that must stay vector in a generated PDF. Vega-Lite
  marks may have their own default opacity (circles are translucent); set it explicitly if needed.
- **Resolution.** Render PNGs wide enough to stay sharp when scaled (for example `--width 1800`
  for a diagram displayed at about 900 px).
- **Keep the files together.** Keep data files, includes, and embedded pictures in the source's
  folder or below, so the figure moves with its folder and still draws when a build restricts file
  access (`help files`). Do not reference remote data.
- **Derive, don't invent.** Take facts shown in a diagram (names, relationships, values) from the
  source code or the SysML2 model, not from memory.

## Troubleshooting

- *Tool not found*: run from inside the repository after `dotnet tool restore`.
- *A feature fails under `--strict`*: it is not supported; check the card's help for the supported
  alternative rather than dropping `--strict`.
- *Render looks wrong but exits 0*: you rendered without `--strict`; render again with it.
- *A PrintMark build reports `PM0024`/`PM0025` for a picture*: the path is wrong, the file is
  outside the file scope, or the file is damaged or an unsupported variant; fix the source and
  reference it directly (see *In PrintMark Documents* and `printmark help markdown figures`).
  Render to PNG only as a last resort for something PrintMark truly cannot take.
