---
title: Documentation coverage
summary: Report, or fail on, API items that have no documentation comment.
aliases:
  - enforce-docs
  - coverage
  - undocumented
tags:
  - reference
order: 7
see-also:
  - dotnet
  - cpp
  - vhdl
  - msbuild
examples:
  - name: serial
    kind: source
    language: vhdl
    save-as: serial.vhd
    description: An entity with one port that has no comment.
    content: |
      --! @brief Serial transmitter.
      ENTITY serial_tx IS
          PORT (
              clk : IN STD_LOGIC; --! Rising-edge clock
              tx  : OUT STD_LOGIC
          );
      END ENTITY serial_tx;
  - name: report
    kind: command
    language: shell
    description: List the undocumented items. Exits 0.
    content: '{{tool}} vhdl --source serial.vhd --output api --enforce-docs Public'
    expect: '[Undocumented]'
  - name: fail
    kind: command
    language: shell
    description: Fail when an item is undocumented. Exits 1.
    content: '{{tool}} vhdl --source serial.vhd --output api --enforce-docs Public --enforce-docs-severity Error'
    exit: 1
    expect: 'undocumented API item(s) found'
---
--enforce-docs TIER lists the API items that have no documentation
comment, for `dotnet`, `cpp`, and `vhdl`. The check is off by default, and
the pages are still written. With --enforce-docs-severity Error, an
undocumented item also fails the run:

```shell
{{tool}} vhdl --source serial.vhd --output api --enforce-docs Public
```

## Options

- --enforce-docs TIER: Public, PublicAndProtected, or All.
- --enforce-docs-severity VALUE: Warning (default) or Error.

## What is checked

For .NET, each type and member at the tier needs an XML `<summary>`. An
explicit interface implementation is checked when the interface member it
implements is visible at the tier; `<inheritdoc/>` counts as documentation.
A C# 14 extension member is checked and reported under the compiler's name,
`Type.extension(Receiver).Member`; an extension block needs no
documentation.
A static constructor written in source is checked at All only (it is
private), reported as `Type.static Type()`; the one the compiler adds for
static field initializers is not checked.
A parameterless constructor that the compiler adds to a class or record is
not checked when the DLL has debug symbols (a PDB beside it or embedded in
it), also when field or property initializers use switch expressions,
lambdas, or object initializers, or are under `#line hidden`. A hand-written
one is checked, also in a struct, unless it may be mistaken for the
compiler's, which can happen only when it is entirely under `#line hidden`
in a class or record with no visible instance field or property
initializers, calls a base class constructor, and its body directly writes,
or takes the address of, no instance field declared by its own type (taking
an address includes calling a method on a struct-typed field or passing the
field by `ref`; writes to static or inherited fields, or made through a
property setter, a called method or a lambda, do not count). For C++, each
declaration at the tier needs a Doxygen summary such as `@brief` (`@param`
and `@tparam` are not checked). VHDL has no visibility, so the three tiers
check the same items: entities with their ports and generics,
architectures, packages, and the declarations of a package; the items
inside an architecture are never checked. The tier is independent of
--visibility, which only chooses what the pages show.

## Report

The tool prints `Documentation coverage check:`, one line
`[Undocumented] KIND: NAME` per item, and
`Documentation coverage: N undocumented of M checked.` With
--enforce-docs-severity Error, any undocumented item also prints
`Error: N undocumented API item(s) found` and the exit code is 1 (example:
[[#fail]]). With Warning the exit code stays 0.

The MSBuild package sets the same check with the properties
ApiMarkEnforceDocs and ApiMarkEnforceDocsSeverity (more in [[msbuild]]).
