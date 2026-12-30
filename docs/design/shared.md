# Shared Package Integration Design

This document describes the overall Shared Package consumption strategy for the ApiMark repository.

## Overview

A Shared Package is a software package produced by a different repository of the same program and
consumed here as a dependency. ApiMark references a Shared Package by its advertised features, not by
its internal design or source; traceability to program-level requirements runs through the top-level
ApiMark systems, not directly between repositories. A Shared Package is a part of the systems that use
it in the SysML2 model (`docs/sysml2/model/shared.sysml`).

ApiMark has one Shared Package:

| Shared Package | Used By | Purpose |
| --- | --- | --- |
| FileScope | ApiMarkCore, ApiMarkTool, ApiMarkCpp, ApiMarkVhdl | Output and input file access (*FileScope*) |

FileScope gives ApiMark link-safe page creation, atomic page list writes, link-safe checks and deletions in
the output folder, containment of untrusted relative paths, real paths, and scratch folders, and on the
input side the loop-safe expansion of the C++ and VHDL input patterns, reads of the VHDL sources only inside
the folders of the selected files, and a private scratch folder for the files ApiMark creates for clang.

The MSBuild task (ApiMarkMsbuild) targets `netstandard2.0` and does not use FileScope, which targets
.NET 8 and later; it bundles the tool, which carries the package.

## Consumption Strategy

- **Reference by features.** The requirements of a Shared Package (`docs/reqstream/shared/{package-name}.yaml`)
  name only the advertised features that ApiMark relies on, one requirement per feature, each with a
  justification and each a child of the ApiMark unit requirement that uses the feature, so that
  traceability from the system requirements to the tests passes through them.
- **Verify through the consumer.** A Shared Package has no test project here. Its requirements are
  verified by tests of ApiMark that exercise the features as ApiMark uses them (see *Shared Package
  Verification Evidence*).
- **Package version.** The package is referenced by a plain (minimum) version in the project files that reference it
  (`ApiMark.Core`, `ApiMark.Cpp`, `ApiMark.Vhdl`, and `ApiMark.Tool`; the test projects receive it through
  them). Upgrading it requires
  updating every reference, re-running the tests on every operating system, and a review of the
  integration design of the package (the *FileScope* review set).
- **Licensing.** The package is MIT licensed and ships inside the tool and the MSBuild packages, so it
  is listed in `THIRD-PARTY-NOTICES.md` and in the SBOM of both packages.
