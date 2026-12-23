## SbomMark

### Purpose

SbomMark (`DemaConsulting.SbomMark.MSBuild` and `DemaConsulting.SbomMark.Tool`) gives the tool package and the
MSBuild package their software bills of materials (SBOMs): a CycloneDX 1.6 and an SPDX 2.3 document that describe the
package, the components it ships, and its files. Users of the packages inventory the dependencies from them and match
them against vulnerability data. SbomMark replaces Microsoft.Sbom.Targets, which read only the restore graph it was
pointed at (the repository staged the restore graphs of the bundled projects with a target of its own) and listed the
packages that only build the packages as components.

### Features Used

- **SBOM generation during packing**: the MSBuild extension embeds both SBOMs in the package after `Pack`, at
  `_manifest/cyclonedx_1.6/manifest.cdx.json` and `_manifest/spdx_2.3/manifest.spdx.json`, with the package id
  and version of the nuspec as the subject.
- **Restore-graph detection**: the SBOM of the tool package comes from the restore graph of the tool project,
  which includes the projects it references and their packages; the MSBuild package names the restore graph of
  the tool it bundles under `tools/net10.0/` as a bundled assets file.
- **Scope of delivery**: build-only packages (analyzers, SourceLink, the MSBuild reference assemblies, SbomMark
  itself) are left out of the SBOM (`SbomMarkIncludeBuildDependencies` set to `false`); a source-only package
  whose code is compiled into a shipped assembly (Polyfill) stays.
- **Attribution of shipped binaries**: a binary of the package that no component accounts for fails the pack
  (`SBM3016`).
- **Package verification and conformance checking**: `sbommark verify` compares the files of a package with
  the files its SBOMs list, and `sbommark check --profile ntia-2021` evaluates the SBOMs against the NTIA 2021
  minimum elements.
- **Self-validation**: `sbommark --validate --results` runs the built-in test suite of the tool.

### Integration Pattern

The MSBuild extension is a build-only package reference of `ApiMark.Tool` and `ApiMark.MSBuild`
(`PrivateAssets="All"`), so it never becomes a dependency of a package. Both projects set
`SbomMarkIncludeBuildDependencies` to `false`. `ApiMark.MSBuild` adds an `SbomMarkAssetsFile` item that names
`src/ApiMark.Tool/obj/project.assets.json` for `net10.0` with `Bundled="true"`, because the package publishes the
tool without a reference to its assembly, and lists `DemaConsulting.ApiMark.Tool` in `SbomMarkPublishedProjects`,
so the bundled tool keeps its package identity with the version of the package. The libraries `ApiMark.Core`,
`ApiMark.Cpp`, `ApiMark.DotNet`, and `ApiMark.Vhdl` are not published and become first-party components. The
projects set no SBOM identity or supplier: the identity comes from the nuspec (the `PackageVersion` that the
release build passes) and the supplier defaults to the package authors. The default conformance profile
(`bsi-tr-03183-2`) reports its findings as build warnings that do not fail the pack.

The `sbommark` command is a dotnet tool pinned in `.config/dotnet-tools.json`, the same version as the MSBuild
extension. The CI build job runs `dotnet sbommark --validate --results artifacts/sbommark-self-validation-{os}.trx`
and, after the final `dotnet pack` into `packages/` (the folder the job uploads and the release workflow publishes),
runs `dotnet sbommark verify` and `dotnet sbommark check --profile ntia-2021` on every package there, both of which
must exist; a missing package or a finding fails the job before the upload, so only verified packages are
published.
