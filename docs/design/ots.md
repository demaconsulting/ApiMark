# OTS Dependencies

## OTS Categories

OTS items fall into two categories:

- **Runtime OTS items** are used by the product at run time: the NuGet packages Mono.Cecil,
  Antlr4.Runtime.Standard, DemaConsulting.TestResults, and DemaConsulting.HelpCards, which ship with the
  tool and the MSBuild package, and the clang executable,
  which the user installs. They are parts of the systems that use them in
  `docs/sysml2/model/ots.sysml`, and their design documents are in `ots/`.
- **OTS tools** build, test, document, and check ApiMark but never ship. They are the parts of the
  `Toolchain` in `docs/sysml2/model/tools.sysml`, and their design documents are in `ots/tools/`:

![OTS Tools](ToolchainView.svg)

| OTS Tool | Role | Integration |
| --- | --- | --- |
| BuildMark | Build documentation | Dotnet tool — generates the build notes from GitHub metadata |
| CanvasNet | Image rendering | Dotnet tool — draws and checks the README hero image |
| FileAssert | Document validation | Dotnet tool — checks generated documents and SVG diagrams |
| LibFuzzer | Fuzz testing | Prebuilt driver binary — downloaded and hash-verified by `fuzz/run-fuzz.ps1` |
| LintMark | Markdown linting | Dotnet tool — lints (`lint.ps1`) and auto-fixes (`fix.ps1`) Markdown |
| PrintMark | PDF generation | Dotnet tool — compiles the Markdown of each document to PDF |
| ReqStream | Requirements traceability | Dotnet tool — links requirements to test evidence and enforces coverage |
| ReviewMark | File review tracking | Dotnet tool — generates review plans and reports from `.reviewmark.yaml` |
| SarifMark | Code quality reporting | Dotnet tool — converts CodeQL SARIF output to a Markdown report |
| SbomMark | Package SBOMs | NuGet package and dotnet tool — embeds, verifies, checks, extracts, and reports the package SBOMs |
| SharpFuzz | Fuzz testing | Dotnet tool and NuGet package — instruments the libraries under test for fuzzing |
| SonarMark | Quality gate reporting | Dotnet tool — retrieves SonarCloud results as a Markdown report |
| SonarScanner | Static analysis | Dotnet tool — submits the analysis and coverage of the build to SonarCloud |
| SysML2Tools | Architecture model | Dotnet tool — lints the SysML2 model and renders the design views |
| TextLint | Spell checking | Dotnet tool — spell-checks documentation, configuration, and source files |
| VersionMark | Version capture | Dotnet tool — captures and publishes tool versions |
| xUnit | Test framework | NuGet packages — discovers and runs tests; produces TRX result files |
| YamlLint | YAML linting | Dotnet tool — lints (`lint.ps1`) and auto-fixes (`fix.ps1`) YAML |

OTS tools are pinned in `.config/dotnet-tools.json` (xUnit in the test projects, and the SbomMark MSBuild extension in
the packed projects) and qualified by the
evidence they produce in CI: their self-validation results (`--validate --results`), FileAssert checks of
their output (PrintMark documents, SysML2Tools diagrams, and the SonarScanner analysis task), for xUnit,
the test run itself, or, for SharpFuzz and LibFuzzer, the corpus replay tests. The libFuzzer driver is not a dotnet
tool: its release tag and SHA-256 hashes are pinned in `fuzz/run-fuzz.ps1`.

## Licenses of Runtime OTS Items

Licenses are read from the package metadata (nuspec) of the referenced packages. Versions are not recorded
here: the SBOMs embedded in each NuGet package (`_manifest/cyclonedx_1.6/manifest.cdx.json` and
`_manifest/spdx_2.3/manifest.spdx.json`) list the exact version of every bundled package.

| OTS item | License |
| --- | --- |
| Mono.Cecil | MIT |
| Antlr4.Runtime.Standard | BSD-3-Clause |
| DemaConsulting.TestResults | MIT |
| DemaConsulting.HelpCards | MIT |
| clang (LLVM) | Apache-2.0 with LLVM exceptions; user-installed, not redistributed |

The third-party notices that these licenses require ship in `THIRD-PARTY-NOTICES.md` at the root of both
NuGet packages.

The VHDL grammars (`VhdlLexer.g4` and `VhdlDeclParser.g4`) and the C# code generated from them are not
OTS: they were written by DEMA Consulting, are licensed under the MIT License with the rest of ApiMark,
and are designed, reviewed, and verified as part of the ApiMarkVhdl system (units VhdlLexer and
VhdlAstParser). Only the ANTLR4 runtime that executes the generated code, and the ANTLR4 tool used on
developer machines to generate it, are OTS; see `ots/antlr4.md`.

## Selection Criteria

OTS items used in ApiMark are selected according to the following criteria:

- **License compatibility**: only items published under OSI-approved permissive or
  weak-copyleft licenses (e.g. MIT, Apache 2.0) that are compatible with
  commercial distribution are considered.
- **Community support and maturity**: items must have active maintenance, a
  demonstrated release history, and a community or vendor capable of addressing
  security disclosures.
- **Security track record**: items with a history of promptly disclosed and patched
  CVEs are preferred; items with unaddressed critical vulnerabilities are excluded
  until remediated.
- **Vendor self-validation or qualification evidence**: where available, vendor
  test suites, conformance certificates, or other qualification artifacts are
  reviewed before adoption.

## Version Management Policy

OTS version upgrades in ApiMark are managed as follows:

- Upgrades are initiated via Dependabot pull requests or manual review during
  sprint planning.
- Major version changes trigger a design review to assess API compatibility and
  any impact on the integration pattern documented in this section.
- Reproducible builds are ensured by pinning versions in project files.

## General Integration Approach

OTS items are consumed in two ways, depending on their delivery mechanism:

- **NuGet packages** (Mono.Cecil, Antlr4.Runtime.Standard, DemaConsulting.TestResults,
  DemaConsulting.HelpCards): consumed via their public NuGet package API.
  No wrapper classes are
  introduced unless the OTS API surface is too broad or its error model is incompatible with ApiMark
  conventions.
- **External CLI tools** (clang): invoked as an out-of-process command (`clang -ast-dump=json`).
  The consuming unit (ClangAstParser) is responsible for launching the process, capturing its output,
  and mapping any non-zero exit code or stderr output to an appropriate ApiMark diagnostic.

Error conditions from OTS items propagate as exceptions (or diagnostic messages for CLI tools) to the
consuming unit, which is responsible for logging and surfacing them appropriately.

## Consuming Systems

Each OTS item is integrated by exactly one local system, which owns the consuming unit and the
error-handling responsibility described above:

- **Mono.Cecil**: consumed by ApiMarkDotNet (`DotNetGenerator`, `DocumentationCoverageChecker`) for
  assembly metadata reading; see the Mono.Cecil OTS design.
- **clang**: consumed by ApiMarkCpp (`ClangAstParser`) for C++ AST extraction; see the clang OTS
  design.
- **Antlr4.Runtime.Standard**: consumed by ApiMarkVhdl (`VhdlLexer`, `VhdlBodySkipper`, and
  `VhdlAstParser`) to execute the lexer and parser generated from ApiMark's own VHDL grammars; see the
  Antlr4 OTS design.
- **DemaConsulting.TestResults**: consumed by ApiMarkTool (`Program`, via the SelfTest subsystem's
  `Validation` unit) to serialize `--validate` self-validation results to TRX or JUnit XML; see the
  DemaConsulting.TestResults OTS design.
- **DemaConsulting.HelpCards**: consumed by ApiMarkTool (the Cli subsystem's `HelpCommand` unit) to
  serve the built-in `help` command from help cards embedded in the tool assembly; see the
  DemaConsulting.HelpCards OTS design.

## Qualification Strategy

OTS items are qualified by relying on vendor test suites and the integration tests
in the ApiMark test projects. Before accepting a version upgrade, the integration
test suite is run against the new version and any new CVE disclosures are reviewed.
