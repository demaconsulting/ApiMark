# Third-Party Notices

ApiMark is licensed under the MIT License (see `LICENSE`). The ApiMark NuGet packages
(`DemaConsulting.ApiMark.Tool` and `DemaConsulting.ApiMark.MSBuild`) include or depend on the
third-party components listed below. This file reproduces the notices those components require. It lists
components by name only; the exact versions are in the SBOM embedded in each package (see *Versions*).

## ANTLR 4 C# runtime (`Antlr4.Runtime.Standard`)

- **License**: BSD-3-Clause
- **Copyright**: Copyright (c) 2012-2020 The ANTLR Project. All rights reserved.
- **Source**: <https://github.com/antlr/antlr4>

```text
Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice,
   this list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its contributors
   may be used to endorse or promote products derived from this software
   without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

## MIT-licensed components

The following components are licensed under the MIT License. Their copyright holders and license
identifiers are taken from the package metadata (nuspec) of the packages ApiMark references, or from the
upstream license file where the nuspec names no copyright holder (Polyfill).

```text
DemaConsulting.FileScope                   Copyright DEMA Consulting
DemaConsulting.HelpCards                   Copyright DEMA Consulting
DemaConsulting.TestResults                 Copyright DEMA Consulting
Mono.Cecil                                 Jb Evain
Polyfill                                   Copyright Simon Cropp (source compiled into ApiMark's assemblies)
```

The MIT License text is available at <https://licenses.nuget.org/MIT>.

## Versions

This file names the bundled components but not their versions, which change with every dependency update.
The exact name and version of every package that ships in a build are listed in the Software Bills of
Materials (SBOMs) embedded in each NuGet package: CycloneDX 1.6 at `_manifest/cyclonedx_1.6/manifest.cdx.json` and
SPDX 2.3 at `_manifest/spdx_2.3/manifest.spdx.json`.
