## xUnit

### Verification Approach

xUnit v3 is verified through the test exercise approach: the named tests below, one from each of the
Core, DotNet, Vhdl, and Tool test projects, can only pass if xUnit discovers and executes them
correctly, produces accurate pass/fail results, and writes valid TRX output files. These tests are the
primary evidence that xUnit is operational; if xUnit were non-functional, all tests would fail or not
run at all. The tests are named in the OTS requirements and tracked by ReqStream.

### Test Environment

The CI build job on Windows, Ubuntu, and macOS invoking `dotnet test --configuration Release --logger trx`.
The named tests need no clang installation, network service, or external configuration.

### Acceptance Criteria

- All four named tests pass with zero failures on every build platform.
- TRX result files are produced in `artifacts/` after `dotnet test`.
- The requirement `ApiMark-OTS-XUnit` is linked to all four named test identifiers in the ReqStream
  trace matrix.

### Test Scenarios

**Core library test**: xUnit shall discover and execute
`PathHelpers_NormalizeCase_TwoCaseVariantsOfSamePath_ProduceIdenticalResult` and report a passing result.
This scenario is confirmed by `PathHelpers_NormalizeCase_TwoCaseVariantsOfSamePath_ProduceIdenticalResult`.

**.NET generator test**: xUnit shall discover and execute
`ApiMarkDotNet_Generate_ValidAssemblyAndXml_ProducesMarkdown` and report a passing result. This scenario
is confirmed by `ApiMarkDotNet_Generate_ValidAssemblyAndXml_ProducesMarkdown`.

**VHDL generator test**: xUnit shall discover and execute
`VhdlGenerator_Generate_FixtureFile_CreatesApiEntrypoint` and report a passing result. This scenario is
confirmed by `VhdlGenerator_Generate_FixtureFile_CreatesApiEntrypoint`.

**Tool test**: xUnit shall discover and execute `Program_Main_DotNetCommand_GeneratesExpectedOutput` and
report a passing result. This scenario is confirmed by `Program_Main_DotNetCommand_GeneratesExpectedOutput`.
