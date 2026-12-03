## SonarScanner

### Verification Approach

SonarScanner has no self-validation, so it is verified by the evidence of its CI run. After the
`dotnet dotnet-sonarscanner end` step, the CI build job runs
`dotnet fileassert --results artifacts/fileassert-sonarscanner-{os}.trx sonarscanner`, which asserts that the
scanner wrote its `report-task.txt` file with the identifier of the analysis task it submitted to SonarCloud.
SonarMark then reports the quality gate of that analysis in the Code Quality document.

### Test Environment

The CI build job on Windows, Ubuntu, and macOS, with network access to SonarCloud and a valid `SONAR_TOKEN`.

### Acceptance Criteria

- The SonarScanner `begin` and `end` steps exit with code 0.
- `SonarScanner_AnalysisSubmitted` passes.
- The requirement `ApiMark-OTS-SonarScanner-Analysis` is linked to its named test in the ReqStream trace
  matrix.

### Test Scenarios

**Analysis submitted**: SonarScanner shall upload the analysis of the build and record the submitted task in
`.sonarqube/**/report-task.txt` (`ceTaskId=`). This scenario is confirmed by `SonarScanner_AnalysisSubmitted`.
