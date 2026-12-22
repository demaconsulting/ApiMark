## EmitConfig and OutputFormat

### Verification Approach

`EmitConfig` is a passive value object with no methods. Verification confirms that its
properties are accessible, carry the correct default values, and can be overridden at
construction time using C# `init` setters. `SingleFilePage` is verified in
`test/ApiMark.Core.Tests/SingleFilePageTests.cs` with the in-memory writer factory of
`ApiMark.Core.TestHelpers`, which records each write, and with the real
`CompactHeadingMarkdownWriter` (a documented dependency). Default values are now verified directly by
dedicated unit tests (`EmitConfig_DefaultFormat_IsGradualDisclosure` and
`EmitConfig_DefaultHeadingDepth_IsOne`) in addition to indirect validation through the
stub emitter tests.

### Test Environment

N/A - standard test environment using the .NET test runner is sufficient for EmitConfig
verification. Property-default compliance is enforced by the test assertions.

### Acceptance Criteria

- All `EmitConfig`-related test cases pass with zero failures.
- `EmitConfig.Format` defaults to `OutputFormat.GradualDisclosure` when no explicit value
  is supplied.
- `EmitConfig.HeadingDepth` defaults to `1` when no explicit value is supplied.
- Both properties can be overridden at object-initialization time using `init` setters.
- Setting `HeadingDepth` to a value less than 1 throws `ArgumentOutOfRangeException`.
- Setting `HeadingDepth` to a value greater than 6 throws `ArgumentOutOfRangeException`.
- Setting `HeadingDepth` to a valid non-default value within 1–6 (e.g., `2` or `4`) is
  accepted and reflected by the property.
- `EmitConfig.Title` defaults to `null`, stores a non-blank value as given, and rejects an
  empty or white-space value with `ArgumentException`.
- `EmitConfig.OmitTitle` defaults to `false` and can be set to `true`.
- `EmitConfig.CompactMembers` defaults to `false` and can be set to `true`.
- `SingleFilePage.Open` creates `api.md` at the output root whose first block is
  `<!-- markdownlint-disable MD024 -->`, with or without compact members.
- With compact members, `SingleFilePage.Open` writes headings deeper than the given level as
  anchored bold entries, and rejects a level above 6 with `ArgumentOutOfRangeException` before
  any page exists; without compact members the level is not checked.
- `SingleFilePage.Open` rejects a null factory or configuration with `ArgumentNullException`.

### Test Scenarios

**GradualDisclosure is the default format**: Verifies that constructing `EmitConfig` with
`new EmitConfig()` produces `Format == OutputFormat.GradualDisclosure`. This is verified
directly by `EmitConfig_DefaultFormat_IsGradualDisclosure` and also indirectly by
`IApiEmitter_Emit_GradualDisclosure_ProducesMultipleFiles`.

**SingleFile format is selectable at construction time**: Verifies that constructing
`EmitConfig` with `new EmitConfig { Format = OutputFormat.SingleFile }` and using it in a
stub emitter causes exactly one `api.md` to be produced, confirming that the `Format`
property can be overridden and that `OutputFormat.SingleFile` is a valid value. This
scenario is tested by `IApiEmitter_Emit_SingleFile_ProducesSingleApiMd`.

**HeadingDepth defaults to 1**: Verifies that `new EmitConfig().HeadingDepth == 1`. This
is verified directly by `EmitConfig_DefaultHeadingDepth_IsOne` and also indirectly by
`IApiEmitter_Emit_SingleFile_ProducesSingleApiMd`.

**HeadingDepth below minimum throws ArgumentOutOfRangeException**: Verifies that
constructing `new EmitConfig { HeadingDepth = 0 }` throws `ArgumentOutOfRangeException`,
confirming that values below 1 are rejected at init time. This scenario is tested by
`EmitConfig_HeadingDepth_BelowMinimum_ThrowsArgumentOutOfRangeException`.

**HeadingDepth above maximum throws ArgumentOutOfRangeException**: Verifies that
constructing `new EmitConfig { HeadingDepth = 7 }` throws `ArgumentOutOfRangeException`,
confirming that values above 6 are rejected (because H7 is not a valid ATX heading level
in CommonMark). This scenario is tested by
`EmitConfig_HeadingDepth_AboveMaximum_ThrowsArgumentOutOfRangeException`.

**HeadingDepth value 4 is accepted**: Verifies that `new EmitConfig { HeadingDepth = 4 }`
succeeds and `HeadingDepth` reflects the supplied value, confirming that depth 4 is within
the widened 1–6 valid range. This scenario is tested by
`EmitConfig_HeadingDepth_ValueFour_SetsCorrectly`.

**HeadingDepth valid non-default value is accepted**: Verifies that
`new EmitConfig { HeadingDepth = 2 }` succeeds and `HeadingDepth` reflects the
supplied value, confirming the full selectable range. This scenario is tested by
`EmitConfig_HeadingDepth_ValidNonDefault_SetsCorrectly`.

**Title defaults to null**: Verifies that `new EmitConfig().Title` is `null`, so the
emitters keep the default top heading text. This scenario is tested by
`EmitConfig_DefaultTitle_IsNull`.

**Title stores a non-blank value**: Verifies that `new EmitConfig { Title = "Probe Reference" }`
reflects the supplied text. This scenario is tested by `EmitConfig_Title_ValidText_SetsCorrectly`.

**Blank Title throws ArgumentException**: Verifies that an empty and a white-space-only
title are both rejected at init time (boundary values of the non-blank invariant). This
scenario is tested by `EmitConfig_Title_Blank_ThrowsArgumentException`.

**OmitTitle defaults to false**: Verifies that `new EmitConfig().OmitTitle` is `false`, so
the top heading is written by default. This scenario is tested by
`EmitConfig_DefaultOmitTitle_IsFalse`.

**OmitTitle can be set**: Verifies that `new EmitConfig { OmitTitle = true }` reflects the
supplied value. This scenario is tested by `EmitConfig_OmitTitle_SetTrue_IsTrue`.

**CompactMembers defaults to false**: Verifies that `new EmitConfig().CompactMembers` is
`false`, so members are headings by default. This scenario is tested by
`EmitConfig_DefaultCompactMembers_IsFalse`.

**CompactMembers can be set**: Verifies that `new EmitConfig { CompactMembers = true }`
reflects the supplied value. This scenario is tested by `EmitConfig_CompactMembers_SetTrue_IsTrue`.

**Single page starts with the duplicate-heading directive**: Opens the page with an in-memory
factory and the default configuration, writes a heading, and completes it; verifies that `api.md`
at the root holds the directive and then the heading, and that it was completed. Tested by
`SingleFilePage_Open_Default_StartsApiPageWithDuplicateHeadingsDirective`.

**Compact members**: Opens the page with compact members at level 3 and writes an H3 and an H4
heading; verifies the directive, the H3 heading, and the H4 as `<a id="run"></a>**Run()**`.
Tested by `SingleFilePage_Open_CompactMembers_WritesDeeperHeadingsAsEntries`.

**Compact level too deep**: Verifies that level 7 with compact members throws
`ArgumentOutOfRangeException` and that no page was created (boundary above 6). Tested by
`SingleFilePage_Open_CompactMembersLevelTooDeep_ThrowsBeforeCreatingPage`.

**Level ignored without compact members**: Verifies that level 7 without compact members opens
the page with the directive. Tested by `SingleFilePage_Open_NoCompactMembers_IgnoresLevel`.

**Null arguments**: Verifies that a null factory and a null configuration each throw
`ArgumentNullException`. Tested by `SingleFilePage_Open_NullArguments_ThrowArgumentNullException`.
