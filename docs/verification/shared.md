# Shared Package Verification Evidence

This document describes the overall Shared Package verification strategy for the ApiMark repository.

## Overview

A Shared Package is produced and verified by another repository of the same program, so this
repository does not repeat that verification. It proves instead that the advertised features that
ApiMark relies on work as ApiMark needs, through tests of ApiMark that exercise them as ApiMark uses
them, with the real package and never a test double. A Shared Package has no test project of its own.
Each requirement of a Shared Package (`docs/reqstream/shared/{package-name}.yaml`) is mapped to tests in
this repository, and the ReqStream trace matrix records the mapping.

| Shared Package | Verification Approach |
| --- | --- |
| FileScope | Tests of ApiMarkCore, ApiMarkCpp, ApiMarkVhdl, and ApiMarkTool that use its features in scratch folders |

The FileScope tests write pages and page lists, check and delete stale pages, and create scratch folders,
with real hard links, junctions, and symbolic links.

Each Shared Package has an individual verification document (`docs/verification/shared/{package-name}.md`)
that records the approach and the named test scenarios.
