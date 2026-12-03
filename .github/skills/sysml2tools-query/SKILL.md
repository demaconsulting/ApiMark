---
name: sysml2tools-query
description: Query this repository's SysML2 architecture model (docs/sysml2/) to understand software structure, purpose, and relationships before deep-diving into source code. Use this when asked to understand the codebase, find which unit implements something, assess the impact of a change, or trace requirements to code.
---

# SysML2Tools Query Skill

This repository models its software structure in SysML2 under `docs/sysml2/`. Query the model
before grepping or reading source files when you need to understand *what* a piece of the
system is, *why* it exists, *where its files are*, or *what it depends on*.

## Prerequisites

`sysml2tools` (minimum 0.3.0-beta.7) is a local .NET tool
pinned in `.config/dotnet-tools.json`. Restore it once per session:

```pwsh
dotnet tool restore
```

## Model Layout

- `docs/sysml2/model/{system-name}.sysml` — the System `part def`, in package `{SystemName}`:
  a facade that `public import`s what it owns, so `{SystemName}::{AnyItem}` resolves. A
  repository may contain more than one system.
- `docs/sysml2/model/{system-name}/.../{subsystem-name|unit-name}.sysml` — one file and one
  uniquely named package per Subsystem/Unit (e.g. `{SystemName}_{UnitName}`), at the same depth
  as its `docs/design/`, `docs/reqstream/`, and `docs/verification/` companions.
- `ots.sysml` (`OtsDependencies`), `tools.sysml` (`OtsTools::Toolchain`), `shared.sysml` —
  runtime OTS, OTS tools, and Shared Packages, when present.
- `docs/sysml2/views/design-views.sysml` — the views rendered for the design document.

Always pass every model file as one quoted glob: `'docs/sysml2/**/*.sysml'`.

## Workflow

1. **Discover the system(s)** — never assume a fixed name:

   ```pwsh
   dotnet sysml2tools query list --kind "part def" 'docs/sysml2/**/*.sysml'
   ```

2. **Describe an item** — its purpose (`doc`), children, and every artifact location
   (`Metadata SoftwareInfo.sourceFiles`/`testFiles`/`designFiles`/`verificationFiles`/
   `requirementFiles` lines):

   ```pwsh
   dotnet sysml2tools query describe -e {QualifiedName} 'docs/sysml2/**/*.sysml'
   ```

   `-e` takes the declared name (`{SystemName}_{UnitName}::{UnitName}`) or a facade path
   reached through `public import` (`{SystemName}::{UnitName}`); the output then adds a
   `Looked up as:` line. A name that denotes several elements is reported as ambiguous with its
   candidates; pick the declared name. Prefer these paths over guessing file locations (items
   without their own file point at their parent's; see `sysml2-modeling.md`).

3. **Assess impact before editing** — `query dependencies` (what it uses and what uses it,
   including explicit `dependency` statements), `uses`, `used-by`, and `impact`; trace links
   with `query requirements`; search with `query find --name`.

For every verb, option, and output format (`--format json` for machine output), run
`dotnet sysml2tools help model-queries` or `dotnet sysml2tools help query {verb}`.

## Fallback

If the model is stale, doesn't cover an item, or a query returns nothing useful, fall back to
`grep`/`glob`/reading source. A repository without explicit `dependency` statements only
reports structural references; confirm real usage in source before impact-sensitive changes.
When you add or change a Unit/Subsystem, update its `.sysml` file (including its
artifact-location metadata) in the same change, per `sysml2-modeling.md`.

## Validating Model Changes

Before committing changes to any `.sysml` file:

```pwsh
dotnet sysml2tools lint --strict-unresolved 'docs/sysml2/**/*.sysml'
```
