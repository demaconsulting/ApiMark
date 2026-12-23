## SbomMark

### Verification Approach

SbomMark is verified by the evidence it produces in CI. The CI build job runs
`dotnet sbommark --validate --results artifacts/sbommark-self-validation-{os}.trx`, which exercises the built-in
self-validation suite of the pinned SbomMark version and writes TRX results that ReqStream links to the SbomMark
requirements. After the final `dotnet pack` into `packages/`, the folder that the job uploads and the release
workflow publishes, the same job runs `dotnet sbommark verify` and `dotnet sbommark check --profile ntia-2021` on
every package there, on every operating system of the build matrix and before the upload, so a package that is
missing, whose SBOMs do not describe its files, or that lacks an NTIA minimum element fails the build and is never
published. The SBOM tests of the packages (`SbomCompletenessTests`) are evidence
of the ApiMarkTool and ApiMarkMsbuild package requirements and show, in addition, that the SBOMs SbomMark writes list
every shipped third-party library and no build-only package.

### Test Environment

The CI build job on Windows, Ubuntu, and macOS, after `dotnet tool restore`. The self-validation needs no network
access or project of the repository.

### Acceptance Criteria

- The self-validation reports every named test as passed, and its TRX file is written to `artifacts/`.
- `sbommark verify` and `sbommark check --profile ntia-2021` exit with code 0 for both packages in `packages/`.
- The requirements `ApiMark-OTS-SbomMark-Generate` and `ApiMark-OTS-SbomMark-Verify` are linked to the named tests
  in the ReqStream trace matrix.

### Test Scenarios

**Generation of both formats**: SbomMark generates the SBOMs of a package and writes a CycloneDX and an SPDX
document. This scenario is confirmed by `SbomMarkTool_GenerateBothFormats`.

**Deterministic generation**: generating the SBOMs of the same input twice gives the same documents. This scenario
is confirmed by `SbomMarkTool_GenerateDeterminism`.

**Verification of a matching package**: SbomMark reports that a package matches its embedded SBOMs. This scenario
is confirmed by `SbomMarkTool_VerifyPackage`.

**Verification detects a changed package**: SbomMark fails the verification of a package in which a listed file was
modified or removed. This scenario is confirmed by `SbomMarkTool_VerifyDetectsModifiedFile` and
`SbomMarkTool_VerifyDetectsRemovedFile`.

**Conformance check**: SbomMark fails the check of a document with a finding of the profile and passes a clean
document. This scenario is confirmed by `SbomMarkTool_CheckFailsOnFinding` and `SbomMarkTool_CheckPassesCleanDocument`.
