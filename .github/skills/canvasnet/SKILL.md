---
name: canvasnet
description: Create, render, and visually verify diagrams and figures (SVG, Mermaid, Vega-Lite, OpenSCAD) with the CanvasNet tool, including framed figures with callouts and pictures in PrintMark documents. Use this when asked to draw, chart, or illustrate something for documentation, or when a diagram source in the repository needs to be updated or re-rendered.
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
   - **A picture in a PrintMark document** (SVG, Mermaid, PlantUML, or Vega-Lite): commit only the
     source; the document references it and PrintMark draws it. For formats PrintMark cannot embed
     yet, see *In PrintMark Documents*.
   - **A figure used outside PrintMark documents** (for example the README): render the final PNG
     beside the source and commit both:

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

An SVG that embeds a diagram, chart, model, or document page can only be drawn by CanvasNet.
Publish its PNG, or write a copy that any SVG reader shows with `dotnet canvasnet flatten`.
`help svg fragments` covers choosing a page, a model view, a variable, or a theme of an embedded
picture.

## In PrintMark Documents

Documents are compiled by PrintMark (see the `printmark` skill), which has CanvasNet built in. No
filter, shim, or cache is involved: a document draws a picture straight from its source, as a
vector drawing in the PDF, from either of two forms:

- **A file referenced as an image**: `![Flow](flow.mmd)`, `![Sales](sales.vl.json)`,
  `![Logo](logo.svg)`. The kind comes from the extension. A paragraph holding only one image is a
  numbered figure; its alt text is the caption.
- **A fenced block** whose language is `mermaid`, `plantuml` (or `puml`), or `vega-lite`
  (`vegalite`, `vl`), optionally followed by `caption=`, `alt=`, `width=`, and `height=`.

Sizes follow the image: `![Flow](flow.mmd){width=60% alt="..."}`. Read `printmark help markdown
figures` for the size, alt text, fallback, and diagnostic rules.

What PrintMark embeds today:

| Source | In a PrintMark document |
| --- | --- |
| SVG (`.svg`), PNG, JPEG, GIF, BMP, TIFF | Yes, as an image reference |
| Mermaid (`.mmd` or a `mermaid` fence) | Yes |
| PlantUML (`.puml` or a `plantuml` fence) | Yes |
| Vega-Lite (`.vl.json` or a `vega-lite` fence) | Yes |
| PDF pages, Visio, PowerPoint, OpenSCAD (`.scad`) | **Not yet** (demaconsulting/PrintMark#26) |
| SVG that embeds other pictures (composite) | No: PrintMark never loads what a picture names |

For every source marked **Not yet**, and for composite SVGs, render the source to SVG or PNG with
the `canvasnet` CLI first, commit that output beside the source with matching base names, and
reference the output from the document:

```pwsh
dotnet canvasnet render docs/images/part.scad -o docs/images/part.png --strict
dotnet canvasnet flatten docs/images/figure.svg -o docs/images/figure-flat.svg --strict
```

Regenerate the output in the same commit whenever the source changes. Always compile the document
with `--strict`, and read the PM diagnostics: `PM0024` (file not found), `PM0025` (unsupported or
damaged), `PM0026` (a diagram has an error), `PM0038` (drawn as pixels, information only).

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
- *A PrintMark build reports `PM0024`/`PM0025` for a picture*: the format is not embeddable yet or
  the path is wrong; render it to SVG or PNG with the CLI and reference that (see *In PrintMark
  Documents*).
