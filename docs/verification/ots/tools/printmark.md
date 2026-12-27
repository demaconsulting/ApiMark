## PrintMark

### Verification Approach

PrintMark is verified by two layers of evidence from the CI build-docs job. First, before the first
document is compiled, the job runs
`dotnet printmark --validate --results artifacts/printmark-self-validation.trx`, which exercises the
built-in self-validation suite and records the results for ReqStream.

Second, each documentation collection is compiled with `--strict`, which fails the build on errors and on the warnings
that strict mode turns into errors, such as a broken link, a missing or unreadable picture, or a project or theme
warning, and writes no PDF; some layout and content warnings (for example PM0004, PM0007, and PM0011) remain non-fatal
warnings under `--strict` and still exit 0. A FileAssert assertion then runs on each generated PDF: it checks that the
file exists, carries the expected title, author, and subject metadata, has the minimum page count, and includes the
expected text. For the design and user guide PDFs it also checks that the text contains no `[Image:` placeholder, which
PrintMark writes for a diagram or picture it cannot find or read. Seven of the nine assertions (Build Notes, Code
Quality, Review Plan, Review Report, Design, Verification, and User Guide) run before ReqStream. The Requirements and
Trace Matrix PDFs are compiled in two passes: pass 1 compiles them from the evidence generated so far and FileAssert
asserts them, ReqStream `--enforce` then consumes that result together with the other evidence, and pass 2 compiles and
asserts the final documents again.

### Test Environment

The CI build-docs job with PrintMark restored from the tool manifest and the Markdown sources, the shared
theme, and the generated reports and diagrams present. No network access or external services are
required.

### Acceptance Criteria

- The self-validation step exits with code 0 and `PrintMark_CompileSample` passes.
- Every PrintMark compilation step exits with code 0 in strict mode.
- All FileAssert PDF assertions pass without error.
- The requirement `ApiMark-OTS-PrintMark` is linked to the self-validation test and the nine PDF
  assertions, and `ApiMark-OTS-PrintMark-Diagrams` to the design and user guide
  PDF assertions, in the ReqStream trace matrix.

### Test Scenarios

**Sample compilation**: Self-validation shall compile a built-in Markdown sample into a PDF file that starts
with the PDF signature, has at least one page, and raises no warning. This scenario is confirmed by
`PrintMark_CompileSample`.

**Build notes PDF**: PrintMark shall compile the build notes collection into a PDF with the expected
metadata, at least one page, and the expected content. This scenario is confirmed by
`PrintMark_BuildNotesPdf`.

**Code quality PDF**: PrintMark shall compile the code quality collection into a PDF with the expected
metadata, at least one page, and the expected content. This scenario is confirmed by
`PrintMark_CodeQualityPdf`.

**Review plan PDF**: PrintMark shall compile the review plan collection into a PDF with the expected
metadata, at least one page, and the expected content. This scenario is confirmed by
`PrintMark_ReviewPlanPdf`.

**Review report PDF**: PrintMark shall compile the review report collection into a PDF with the expected
metadata, at least one page, and the expected content. This scenario is confirmed by
`PrintMark_ReviewReportPdf`.

**Design PDF**: PrintMark shall compile the design collection into a PDF with the expected metadata, at
least three pages, and the expected content, with every SysML2 view and Mermaid diagram drawn and no image
placeholder. This scenario is confirmed by `PrintMark_DesignPdf`.

**Verification PDF**: PrintMark shall compile the verification collection into a PDF with the expected
metadata, at least three pages, and the expected content. This scenario is confirmed by
`PrintMark_VerificationPdf`.

**User guide PDF**: PrintMark shall compile the user guide collection into a PDF with the expected
metadata, at least three pages, and the expected content, with every picture drawn and no image
placeholder. This scenario is confirmed by `PrintMark_UserGuidePdf`.

**Requirements PDF**: PrintMark shall compile the generated requirements document into a PDF with the
expected metadata, at least one page, and the expected content. This scenario is confirmed by
`PrintMark_RequirementsPdf`.

**Trace matrix PDF**: PrintMark shall compile the generated trace matrix into a PDF with the expected
metadata, at least one page, and the expected content. This scenario is confirmed by `PrintMark_TraceMatrixPdf`.
