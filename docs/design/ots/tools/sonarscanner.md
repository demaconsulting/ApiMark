## SonarScanner

### Purpose

SonarScanner for .NET (`dotnet-sonarscanner`) submits the static analysis and code coverage of the build to
SonarCloud, whose quality gate, issues, and hotspots SonarMark reports in the Code Quality document.

### Features Used

- **Begin step**: configures the build to collect analyzer results and the OpenCover coverage files.
- **End step**: collects the analysis data and uploads it to SonarCloud, writing a `report-task.txt` file
  that identifies the submitted analysis task.

### Integration Pattern

SonarScanner is installed as a `dotnet` tool via the `dotnet-tools.json` manifest. The CI build job runs
`dotnet dotnet-sonarscanner begin` before the build and `end` after the tests, authenticated by the
`SONAR_TOKEN` secret. The tool has no self-validation, so the build job then runs
`dotnet fileassert sonarscanner`, which asserts that `report-task.txt` exists under `.sonarqube/` and names
the analysis task, and stores the results as OTS evidence.
