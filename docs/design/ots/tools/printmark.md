## PrintMark

### Purpose

PrintMark (`DemaConsulting.PrintMark.Tool`) is chosen to compile the Markdown of each documentation
collection directly into a tagged PDF/UA and PDF/A-3u PDF document as part of the documentation build
pipeline. It needs no intermediate HTML stage, no HTML template, and no filter, and it draws Mermaid and
SVG diagrams itself, so each documentation collection is delivered as a final PDF artifact by one tool.

### Features Used

- **Project-file driven compilation**: a `printmark.yaml` in each documentation collection folder lists the
  ordered Markdown files, the cover, contents, and content parts, the metadata, and the output settings.
- **Shared house theme**: every collection uses the DEMA Consulting theme `docs/theme/dema.theme.yaml`.
- **Numbered headings and table of contents**: headings are numbered and a contents page is generated.
- **Metadata overrides**: the version and date of the build are given on the command line (`--meta version`
  and `--meta date`).
- **Strict mode** (`--strict`): unresolved links and anchors, project, metadata, and theme warnings, and
  PDF/A findings become errors that fail the compilation.
- **PDF/A-3u output** with a tagged PDF/UA structure.
- **Native drawing of diagrams**: Mermaid blocks in the design Markdown and SVG pictures, including the
  SVG views that SysML2Tools renders, are drawn into the PDF.
- **Self-validation**: runs its built-in test suite and writes the results (`--validate --results`).

### Integration Pattern

PrintMark is installed as a `dotnet` tool via the `dotnet-tools.json` manifest. Each documentation
collection (build notes, code quality, review plan, review report, design, verification, user guide,
requirements, and trace matrix) has a `printmark.yaml` project file, and the build-docs job compiles each
one in its own step with:

```bash
dotnet printmark --project docs/{collection}/printmark.yaml --strict \
  --meta version=<version> --meta date=<yyyy-MM-dd> \
  --output "docs/generated/ApiMark {Document}.pdf"
```

The output file name is given on the command line because the project files do not set `output`. Paths in a
project file are relative to the folder of the project file. The build-docs job runs the self-validation
before the first document is compiled and stores `artifacts/printmark-self-validation.trx` as OTS evidence;
the FileAssert assertions on each generated PDF add the evidence that the documents of this repository were
compiled. Each invocation is a single process call with no persistent state.
