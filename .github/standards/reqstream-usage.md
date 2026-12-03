---
name: ReqStream Usage
description: Follow these standards when managing requirements with ReqStream.
globs: ["requirements.yaml", "docs/reqstream/**/*.yaml"]
---

# Required Standards

Read these standards first before applying this standard:

- **`requirements-principles.md`** - Requirements principles and unidirectionality
- **`software-items.md`** - Software categorization (System/Subsystem/Unit/OTS/Shared Package)

# Requirements Organization

Organize requirements under `docs/reqstream/` mirroring the source code structure
because ReqStream discovers files via the includes chain in `requirements.yaml`
and organizes report output by this hierarchy:

```text
requirements.yaml                    # Root file (root-tags and includes only)
docs/reqstream/
├── quality.yaml                     # Repository quality requirements (quality roots)
├── {system-name}.yaml               # System-level requirements
├── {system-name}/                   # System folder (one per system)
│   ├── platform-requirements.yaml  # Platform support requirements
│   ├── {subsystem-name}.yaml        # Subsystem requirements
│   ├── {subsystem-name}/            # Subsystem folder (kebab-case); may nest recursively
│   │   ├── {subsystem-name}.yaml    # Child subsystem requirements
│   │   ├── {subsystem-name}/        # Child subsystem folder
│   │   └── {unit-name}.yaml         # Unit requirements
│   └── {unit-name}.yaml             # System-level unit requirements
├── ots/                             # OTS items appear as a distinct section in reports
│   ├── {ots-name}.yaml              # Requirements for runtime OTS components
│   └── tools/{tool-name}.yaml       # Requirements for OTS tools
└── shared/                          # Shared Packages appear as a distinct section in reports
    └── {package-name}.yaml          # Requirements for Shared Package dependencies
```

Local items have matching relative paths across `docs/reqstream/`, `docs/design/`, and `docs/verification/`:

- Requirements: `{system-name}[/{subsystem-name}...]/{item-name}.yaml`
- Design: `{system-name}[/{subsystem-name}...]/{item-name}.md`
- Verification: `{system-name}[/{subsystem-name}...]/{item-name}.md`

# Requirements File Format

Each file adds requirements at exactly one level of the hierarchy. The file spells out
its full ancestry as nested `{ItemName} Requirements` sections down to that level, then
places requirements there. ReqStream merges identical section title paths across included
files automatically. Always determine item classification from `docs/design/introduction.md` -
folder depth does not determine whether an item is a subsystem or unit.

Valid section nestings (names in `{braces}` are placeholders):

```text
{SystemName} Requirements              # system-level requirements
├── {SubsystemName} Requirements       # root subsystem requirements
│   ├── {SubsystemName} Requirements   # nested subsystem (may recurse)
│   │   └── {UnitName} Requirements    # unit under a nested subsystem
│   └── {UnitName} Requirements        # unit under a root subsystem
└── {UnitName} Requirements            # unit directly under the system
OTS Software Requirements          # OTS root section (fixed title)
└── {OtsName} Requirements         # requirements for one OTS item
Shared Package Requirements        # shared package root section (fixed title)
└── {PackageName} Requirements     # requirements for one shared package
Repository Quality Requirements    # quality.yaml section (fixed title)
```

Each file implements one path through this tree.

# Tool Help

For commands, options, file format, and error messages, run `dotnet reqstream help`
(ReqStream 2.0.0-beta.2+). Topics: `requirements-file` (`requirements-file/requirement`,
`requirements-file/ids`, `requirements-file/sections`), `includes`, `orphans`, `test-linking`
(`test-linking/source-filters`), `test-results`, `lint`, `reports` (`reports/filter`,
`reports/matrix`, `reports/justifications`), `enforcement`, `troubleshooting`.

CI writes the reports to `docs/requirements_doc/generated/requirements.md`,
`docs/requirements_doc/generated/justifications.md`, and
`docs/requirements_report/generated/trace_matrix.md` (matrix from `artifacts/**/*.trx`).

# Tags and Root Requirements (MANDATORY)

`requirements.yaml` declares `root-tags: [system, quality]`; these two tags are reserved. Other
tags (`security`, `safety`, `performance`, ...) are free-form and used with `--filter`.

- Tag every system-level requirement, including platform requirements, `system`.
- Tag every requirement in `docs/reqstream/quality.yaml` `quality`. Each states a repository
  or process outcome (e.g., "changes shall be peer reviewed") and lists the OTS requirements
  that satisfy it as `children`. Never name the tool in the title or justification, so the
  outcome survives a tool change. They need no tests of their own - their children's tests
  are the evidence.
- Never root-tag subsystem, unit, OTS, or Shared Package requirements. Link each as a child
  of the requirement it serves: build, analysis, review, and documentation tools from
  `quality.yaml`; runtime OTS items and Shared Packages from the requirement of the item
  that uses them.
- Fix an orphan by adding the missing `children` link. If no parent genuinely needs it, the
  requirement is back-driven (see `requirements-principles.md`) - remove it or raise it with
  the user rather than inventing a parent.

# Requirement Content (MANDATORY)

- **Semantic IDs**: `System-Component-Feature` (e.g., `TemplateTool-Parser-ParseYaml`), never
  opaque IDs such as `REQ-042` - reports print IDs as-is.
- **Justification**: every requirement has one (lint does not check this).
- **Source filters**: platform-specific requirements MUST prefix their tests with a source
  filter (`windows@TestName`, `ubuntu@TestName`, `net10.0@TestName`); without one, results
  from any platform count as evidence. Removing a filter invalidates the platform evidence.

# Quality Checks

Before submitting requirements, verify:

- [ ] All requirements have semantic IDs (`System-Component-Feature` pattern)
- [ ] Every requirement has a justification explaining business/regulatory need
- [ ] Every requirement links to at least one test (`quality` requirements: via their children)
- [ ] System-level requirements are tagged `system`; `quality.yaml` requirements are tagged `quality`
- [ ] `dotnet reqstream --requirements requirements.yaml --lint --enforce` reports no orphans
- [ ] Platform-specific requirements use source filters (`platform@TestName`)
- [ ] All files and folders use kebab-case names matching source code structure
- [ ] All files are organized under `docs/reqstream/` following the folder structure above
