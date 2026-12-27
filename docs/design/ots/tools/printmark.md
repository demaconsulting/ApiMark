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
- **Strict mode** (`--strict`): fails the build on errors and on the warnings that strict mode turns into errors,
  such as a broken link, a missing or unreadable picture, or a project or theme warning; some layout and content
  warnings (for example PM0004, PM0007, and PM0011) remain non-fatal warnings under `--strict` and still exit 0.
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
compiled. The requirements and trace matrix collections are compiled in two passes, because the evidence for
them exists only after they are compiled: pass 1 compiles them from the evidence generated so far and FileAssert
asserts the PDFs, then ReqStream `--enforce` consumes that evidence and the two collections are compiled and
asserted again. Each invocation is a single process call with no persistent state.
