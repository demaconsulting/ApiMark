using Microsoft.Build.Framework;
using NSubstitute;
using Xunit;

namespace ApiMark.MSBuild.Tests;

/// <summary>Integration and unit tests for <see cref="ApiMarkTask"/>.</summary>
public class ApiMarkTaskTests
{
    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.ResolveLanguage"/> returns <c>"cpp"</c> when
    ///     <see cref="ApiMarkTask.ProjectExtension"/> is <c>.vcxproj</c> and
    ///     <see cref="ApiMarkTask.ApiMarkLanguage"/> is not set.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Language_InferredAsCpp_ForVcxproj()
    {
        // Arrange: project extension is .vcxproj with no explicit language override
        var task = new ApiMarkTask
        {
            ProjectExtension = ".vcxproj",
            ToolDllPath = "dummy.dll",
        };

        // Act
        var language = task.ResolveLanguage();

        // Assert: .vcxproj projects must infer the cpp generator
        Assert.Equal("cpp", language);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.ResolveLanguage"/> returns <c>"dotnet"</c> when
    ///     <see cref="ApiMarkTask.ProjectExtension"/> is <c>.csproj</c> and
    ///     <see cref="ApiMarkTask.ApiMarkLanguage"/> is not set.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Language_InferredAsDotNet_ForCsproj()
    {
        // Arrange: project extension is .csproj with no explicit language override
        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
        };

        // Act
        var language = task.ResolveLanguage();

        // Assert: .csproj projects must infer the dotnet generator
        Assert.Equal("dotnet", language);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> produces an argument string
    ///     containing <c>--assembly</c> and <c>--xml-doc</c> flags with the configured paths when
    ///     the language is <c>dotnet</c>.
    /// </summary>
    [Fact]
    public void ApiMarkTask_DotNet_SpawnsToolWithCorrectAssemblyAndXmlDocArguments()
    {
        // Arrange: configure assembly and XML doc paths for a dotnet invocation
        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/path/api.dll",
            ApiMarkXmlDocPath = "/some/path/api.xml",
        };

        // Act
        var args = task.BuildArguments("dotnet");

        // Assert: both required dotnet flags must appear with their configured values
        Assert.Contains("--assembly", args);
        Assert.Contains("/some/path/api.dll", args);
        Assert.Contains("--xml-doc", args);
        Assert.Contains("/some/path/api.xml", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> escapes a value that itself
    ///     legitimately begins with a literal <c>@</c> (e.g. an unusual path or library name) as
    ///     <c>@@rest</c>, so that <c>Context.ExpandResponseFileArguments</c> on the receiving end
    ///     — which otherwise treats any top-level argument starting with <c>@</c> as a
    ///     response-file token — round-trips it back to the original literal value instead of
    ///     misinterpreting it as a response-file reference.
    /// </summary>
    [Fact]
    public void ApiMarkTask_DotNet_EscapesValuesWithLiteralLeadingAt()
    {
        // Arrange: assembly path, xml-doc path, and an --exclude entry all start with a literal '@'
        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "@weird/api.dll",
            ApiMarkXmlDocPath = "@weird/api.xml",
            ApiMarkExclude = "@Internal*",
        };

        // Act
        var args = task.BuildArguments("dotnet");

        // Assert: each literal-leading-'@' value is escaped with an extra '@' so it is not
        // misinterpreted downstream as a response-file token
        Assert.Contains("@@weird/api.dll", args);
        Assert.Contains("@@weird/api.xml", args);
        Assert.Contains("@@Internal*", args);
        Assert.DoesNotContain("@weird/api.dll", args);
        Assert.DoesNotContain("@weird/api.xml", args);
        Assert.DoesNotContain("@Internal*", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> emits a separate
    ///     <c>--includes</c> flag for each path in <see cref="ApiMarkTask.ApiMarkIncludePaths"/>
    ///     when the property is semicolon-separated, rather than joining them into a single
    ///     comma-separated value.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Cpp_SpawnsToolWithCorrectIncludePathArguments()
    {
        // Arrange: configure semicolon-separated include paths for a cpp invocation
        var task = new ApiMarkTask
        {
            ProjectExtension = ".vcxproj",
            ToolDllPath = "dummy.dll",
            ApiMarkIncludePaths = "/include1;/include2",
        };

        // Act
        var args = task.BuildArguments("cpp");

        // Assert: each path must appear as a separate --includes <path> pair
        var argList = args.ToList();
        var firstIdx = argList.IndexOf("--includes");
        var lastIdx = argList.LastIndexOf("--includes");
        Assert.True(firstIdx >= 0, "--includes must be present");
        Assert.NotEqual(firstIdx, lastIdx);
        Assert.Equal("/include1", argList[firstIdx + 1]);
        Assert.Equal("/include2", argList[lastIdx + 1]);
        Assert.DoesNotContain("/include1,/include2", args);
        Assert.DoesNotContain("/include1;/include2", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> emits a separate
    ///     <c>--exclude</c> flag for each pattern in <see cref="ApiMarkTask.ApiMarkExclude"/>
    ///     when the property is semicolon-separated, rather than joining them into a single
    ///     comma-separated value.
    /// </summary>
    [Fact]
    public void ApiMarkTask_DotNet_SpawnsToolWithCorrectExcludeArguments()
    {
        // Arrange: configure semicolon-separated exclude patterns for a dotnet invocation
        var task = new ApiMarkTask
        {
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/path/api.dll",
            ApiMarkXmlDocPath = "/some/path/api.xml",
            ApiMarkExclude = "Antlr4.*;MyNamespace.Generated.*",
        };

        // Act
        var args = task.BuildArguments("dotnet");

        // Assert: each pattern must appear as a separate --exclude <pattern> pair
        var argList = args.ToList();
        var firstIdx = argList.IndexOf("--exclude");
        var lastIdx = argList.LastIndexOf("--exclude");
        Assert.True(firstIdx >= 0, "--exclude must be present");
        Assert.NotEqual(firstIdx, lastIdx);
        Assert.Equal("Antlr4.*", argList[firstIdx + 1]);
        Assert.Equal("MyNamespace.Generated.*", argList[lastIdx + 1]);
        Assert.DoesNotContain("Antlr4.*,MyNamespace.Generated.*", args);
        Assert.DoesNotContain("Antlr4.*;MyNamespace.Generated.*", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> emits a separate
    ///     <c>--reference-paths</c> flag for each path in
    ///     <see cref="ApiMarkTask.ApiMarkReferencePaths"/> when the property is
    ///     semicolon-separated, rather than joining them into a single comma-separated value.
    /// </summary>
    [Fact]
    public void ApiMarkTask_DotNet_SpawnsToolWithCorrectReferencePathArguments()
    {
        // Arrange: configure semicolon-separated reference paths for a dotnet invocation
        var task = new ApiMarkTask
        {
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/path/api.dll",
            ApiMarkXmlDocPath = "/some/path/api.xml",
            ApiMarkReferencePaths = "/refs/One.dll;/refs/Two.dll",
        };

        // Act
        var args = task.BuildArguments("dotnet");

        // Assert: each path must appear as a separate --reference-paths <path> pair
        var argList = args.ToList();
        var firstIdx = argList.IndexOf("--reference-paths");
        var lastIdx = argList.LastIndexOf("--reference-paths");
        Assert.True(firstIdx >= 0, "--reference-paths must be present");
        Assert.NotEqual(firstIdx, lastIdx);
        Assert.Equal("/refs/One.dll", argList[firstIdx + 1]);
        Assert.Equal("/refs/Two.dll", argList[lastIdx + 1]);
        Assert.DoesNotContain("/refs/One.dll,/refs/Two.dll", args);
        Assert.DoesNotContain("/refs/One.dll;/refs/Two.dll", args);
    }

    /// <summary>
    ///     Validates that each semicolon-separated <see cref="ApiMarkTask.ApiMarkExternalLinks"/>
    ///     entry becomes its own <c>--external-link</c> argument, and that none are emitted when unset.
    /// </summary>
    [Fact]
    public void ApiMarkTask_DotNet_ExternalLinks_EmitsOneFlagPerEntry()
    {
        // Arrange
        var task = new ApiMarkTask
        {
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/path/api.dll",
            ApiMarkXmlDocPath = "/some/path/api.xml",
            ApiMarkExternalLinks = "Lib.One=../One/api;Lib.Two=https://example.com/two/api",
        };

        // Act
        var args = task.BuildArguments("dotnet").ToList();
        var unsetArgs = new ApiMarkTask
        {
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/path/api.dll",
            ApiMarkXmlDocPath = "/some/path/api.xml",
        }.BuildArguments("dotnet");

        // Assert
        var first = args.IndexOf("--external-link");
        var last = args.LastIndexOf("--external-link");
        Assert.NotEqual(first, last);
        Assert.Equal("Lib.One=../One/api", args[first + 1]);
        Assert.Equal("Lib.Two=https://example.com/two/api", args[last + 1]);
        Assert.DoesNotContain("--external-link", unsetArgs);
    }

    /// <summary>
    ///     Validates that an already-evaluated <c>$(PackageVersion)</c> value (a version with a
    ///     pre-release suffix) inside an external-link value passes through unchanged, so the task
    ///     never rewrites or truncates the version segment of the mapped path.
    /// </summary>
    [Fact]
    public void ApiMarkTask_DotNet_ExternalLinks_EvaluatedPackageVersionPassesThroughUnchanged()
    {
        // Arrange: MSBuild expands $(PackageVersion) before the task runs, so the task receives the final text
        const string packageVersion = "1.2.3-beta.4+build.5";
        var task = new ApiMarkTask
        {
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/path/api.dll",
            ApiMarkXmlDocPath = "/some/path/api.xml",
            ApiMarkExternalLinks = $"Lib.One=https://example.com/lib/{packageVersion}/api",
        };

        // Act
        var args = task.BuildArguments("dotnet").ToList();

        // Assert
        var index = args.IndexOf("--external-link");
        Assert.Equal($"Lib.One=https://example.com/lib/{packageVersion}/api", args[index + 1]);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> omits the
    ///     <c>--reference-paths</c> flag entirely when
    ///     <see cref="ApiMarkTask.ApiMarkReferencePaths"/> is null or empty, consistent with how
    ///     other optional repeatable arguments are omitted when unset.
    /// </summary>
    [Fact]
    public void ApiMarkTask_DotNet_OmitsReferencePathsFlag_WhenNotSet()
    {
        // Arrange: ApiMarkReferencePaths intentionally left unset (null)
        var task = new ApiMarkTask
        {
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/path/api.dll",
            ApiMarkXmlDocPath = "/some/path/api.xml",
        };

        // Act
        var args = task.BuildArguments("dotnet");

        // Assert: no --reference-paths flag is emitted
        Assert.DoesNotContain("--reference-paths", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> forwards
    ///     <see cref="ApiMarkTask.ApiMarkEnforceDocs"/> and
    ///     <see cref="ApiMarkTask.ApiMarkEnforceDocsSeverity"/> as <c>--enforce-docs</c> and
    ///     <c>--enforce-docs-severity</c> flags when the language is <c>dotnet</c>.
    /// </summary>
    [Fact]
    public void ApiMarkTask_DotNet_SpawnsToolWithEnforceDocsArguments()
    {
        // Arrange: configure both enforcement properties for a dotnet invocation
        var task = new ApiMarkTask
        {
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/path/api.dll",
            ApiMarkXmlDocPath = "/some/path/api.xml",
            ApiMarkEnforceDocs = "PublicAndProtected",
            ApiMarkEnforceDocsSeverity = "Error",
        };

        // Act
        var args = task.BuildArguments("dotnet");

        // Assert: both enforcement flags must appear with their configured values
        var argList = args.ToList();
        Assert.Contains("--enforce-docs", argList);
        Assert.Equal("PublicAndProtected", argList[argList.IndexOf("--enforce-docs") + 1]);
        Assert.Contains("--enforce-docs-severity", argList);
        Assert.Equal("Error", argList[argList.IndexOf("--enforce-docs-severity") + 1]);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> omits <c>--enforce-docs</c>
    ///     and <c>--enforce-docs-severity</c> entirely when the corresponding properties are
    ///     not set, preserving the existing opt-in default (enforcement disabled).
    /// </summary>
    [Fact]
    public void ApiMarkTask_DotNet_WithoutEnforceDocsProperties_OmitsEnforceDocsArguments()
    {
        // Arrange: neither enforcement property is set
        var task = new ApiMarkTask
        {
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/path/api.dll",
            ApiMarkXmlDocPath = "/some/path/api.xml",
        };

        // Act
        var args = task.BuildArguments("dotnet");

        // Assert: neither flag should be forwarded when the properties are unset
        Assert.DoesNotContain("--enforce-docs", args);
        Assert.DoesNotContain("--enforce-docs-severity", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> forwards only
    ///     <c>--enforce-docs</c> (without <c>--enforce-docs-severity</c>) when only
    ///     <see cref="ApiMarkTask.ApiMarkEnforceDocs"/> is configured, so the tool's own
    ///     <c>Warning</c> default applies.
    /// </summary>
    [Fact]
    public void ApiMarkTask_DotNet_WithEnforceDocsOnly_OmitsSeverityArgument()
    {
        // Arrange: only ApiMarkEnforceDocs is set — severity left to the tool's own default
        var task = new ApiMarkTask
        {
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/path/api.dll",
            ApiMarkXmlDocPath = "/some/path/api.xml",
            ApiMarkEnforceDocs = "Public",
        };

        // Act
        var args = task.BuildArguments("dotnet");

        // Assert
        Assert.Contains("--enforce-docs", args);
        Assert.DoesNotContain("--enforce-docs-severity", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> forwards
    ///     <c>--enforce-docs</c> and <c>--enforce-docs-severity</c> when the language is
    ///     <c>cpp</c>, since documentation-coverage enforcement is now supported for cpp as
    ///     well as dotnet (see <c>AppendCppArguments</c>).
    /// </summary>
    [Fact]
    public void ApiMarkTask_Cpp_WithEnforceDocsProperties_ForwardsEnforceDocsArguments()
    {
        // Arrange: enforcement properties set for a cpp invocation
        var task = new ApiMarkTask
        {
            ToolDllPath = "dummy.dll",
            ApiMarkIncludePaths = "/include1",
            ApiMarkEnforceDocs = "Public",
            ApiMarkEnforceDocsSeverity = "Error",
        };

        // Act
        var args = task.BuildArguments("cpp");

        // Assert: both enforcement flags must appear with their configured values
        var argList = args.ToList();
        Assert.Contains("--enforce-docs", argList);
        Assert.Equal("Public", argList[argList.IndexOf("--enforce-docs") + 1]);
        Assert.Contains("--enforce-docs-severity", argList);
        Assert.Equal("Error", argList[argList.IndexOf("--enforce-docs-severity") + 1]);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> omits <c>--enforce-docs</c>
    ///     and <c>--enforce-docs-severity</c> entirely for cpp when the corresponding
    ///     properties are not set, preserving the opt-in default (enforcement disabled).
    /// </summary>
    [Fact]
    public void ApiMarkTask_Cpp_WithoutEnforceDocsProperties_OmitsEnforceDocsArguments()
    {
        // Arrange: neither enforcement property is set
        var task = new ApiMarkTask
        {
            ToolDllPath = "dummy.dll",
            ApiMarkIncludePaths = "/include1",
        };

        // Act
        var args = task.BuildArguments("cpp");

        // Assert: neither flag should be forwarded when the properties are unset
        Assert.DoesNotContain("--enforce-docs", args);
        Assert.DoesNotContain("--enforce-docs-severity", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> forwards only
    ///     <c>--enforce-docs</c> (without <c>--enforce-docs-severity</c>) for cpp when only
    ///     <see cref="ApiMarkTask.ApiMarkEnforceDocs"/> is configured, so the tool's own
    ///     <c>Warning</c> default applies.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Cpp_WithEnforceDocsOnly_OmitsSeverityArgument()
    {
        // Arrange: only ApiMarkEnforceDocs is set — severity left to the tool's own default
        var task = new ApiMarkTask
        {
            ToolDllPath = "dummy.dll",
            ApiMarkIncludePaths = "/include1",
            ApiMarkEnforceDocs = "Public",
        };

        // Act
        var args = task.BuildArguments("cpp");

        // Assert
        Assert.Contains("--enforce-docs", args);
        Assert.DoesNotContain("--enforce-docs-severity", args);
    }

    [Fact]
    public void ApiMarkTask_OutputDir_ForwardedToToolAsOutputArgument()
    {
        // Arrange: set an explicit output directory alongside the required dotnet paths
        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/api.dll",
            ApiMarkXmlDocPath = "/some/api.xml",
            ApiMarkOutputDir = "/some/output",
        };

        // Act
        var args = task.BuildArguments("dotnet");

        // Assert: the --output flag and the configured directory must appear
        Assert.Contains("--output", args);
        Assert.Contains("/some/output", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> appends the <c>--visibility</c>
    ///     flag with the value of <see cref="ApiMarkTask.ApiMarkVisibility"/> when that property
    ///     is set.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Visibility_ForwardedToToolAsVisibilityArgument()
    {
        // Arrange: set an explicit visibility filter alongside the required dotnet paths
        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/api.dll",
            ApiMarkXmlDocPath = "/some/api.xml",
            ApiMarkVisibility = "Public",
        };

        // Act
        var args = task.BuildArguments("dotnet");

        // Assert: the --visibility flag and the configured value must appear
        Assert.Contains("--visibility", args);
        Assert.Contains("Public", args);
    }

    /// <summary>
    ///     Validates that the <c>--visibility</c> flag is omitted when <see cref="ApiMarkTask.ApiMarkVisibility"/>
    ///     is not set, so the tool applies its per-language default (<c>PublicAndProtected</c> for dotnet).
    /// </summary>
    [Fact]
    public void ApiMarkTask_VisibilityUnset_OmitsVisibilityArgument()
    {
        // Arrange
        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/api.dll",
            ApiMarkXmlDocPath = "/some/api.xml",
        };

        // Act
        var args = task.BuildArguments("dotnet");

        // Assert
        Assert.DoesNotContain("--visibility", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.Execute"/> returns <c>true</c> immediately and
    ///     logs no errors when <see cref="ApiMarkTask.DisableApiMark"/> is <c>true</c>, confirming
    ///     that the tool is never invoked.
    /// </summary>
    [Fact]
    public void ApiMarkTask_DisableApiMark_True_SkipsToolInvocation()
    {
        // Arrange: set DisableApiMark and use a non-existent ToolDllPath to confirm it is never checked
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new ApiMarkTask
        {
            BuildEngine = buildEngine,
            DisableApiMark = true,
            ProjectExtension = ".csproj",
            ToolDllPath = "path/does/not/exist.dll",
        };

        // Act
        var result = task.Execute();

        // Assert: must return true with no errors — the tool path is never validated or invoked
        Assert.True(result);
        buildEngine.DidNotReceive().LogErrorEvent(Arg.Any<BuildErrorEventArgs>());
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> appends the <c>--include-obsolete</c>
    ///     flag when <see cref="ApiMarkTask.ApiMarkIncludeObsolete"/> is <c>true</c>.
    /// </summary>
    [Fact]
    public void ApiMarkTask_IncludeObsolete_True_ForwardsIncludeObsoleteFlag()
    {
        // Arrange: set IncludeObsolete alongside the required dotnet paths
        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/api.dll",
            ApiMarkXmlDocPath = "/some/api.xml",
            ApiMarkIncludeObsolete = true,
        };

        // Act
        var args = task.BuildArguments("dotnet");

        // Assert: the --include-obsolete flag must appear in the argument string
        Assert.Contains("--include-obsolete", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> forwards
    ///     <see cref="ApiMarkTask.ApiMarkTitle"/> as <c>--title</c> for both languages, escapes a
    ///     literal leading <c>@</c>, and omits the option when the property is empty.
    /// </summary>
    /// <param name="language">The language whose argument list is built.</param>
    [Theory]
    [InlineData("dotnet")]
    [InlineData("cpp")]
    public void ApiMarkTask_Title_Set_ForwardsTitleOption(string language)
    {
        // Arrange: one task with a plain title, one with an '@'-leading title, one without
        ApiMarkTask NewTask(string? title) => new()
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/api.dll",
            ApiMarkXmlDocPath = "/some/api.xml",
            ApiMarkIncludePaths = "/some/include",
            ApiMarkTitle = title,
        };

        // Act
        var plain = NewTask("Probe Reference").BuildArguments(language).ToList();
        var leadingAt = NewTask("@Probe").BuildArguments(language).ToList();
        var empty = NewTask(string.Empty).BuildArguments(language).ToList();

        // Assert: the value follows --title, '@' is escaped, and an empty title passes nothing
        Assert.Equal("Probe Reference", plain[plain.IndexOf("--title") + 1]);
        Assert.Equal("@@Probe", leadingAt[leadingAt.IndexOf("--title") + 1]);
        Assert.DoesNotContain("--title", empty);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> appends the <c>--no-title</c> flag
    ///     only when <see cref="ApiMarkTask.ApiMarkNoTitle"/> is <c>true</c>.
    /// </summary>
    [Fact]
    public void ApiMarkTask_NoTitle_True_ForwardsNoTitleFlag()
    {
        // Arrange: one task with the flag and one without
        var withFlag = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/api.dll",
            ApiMarkXmlDocPath = "/some/api.xml",
            ApiMarkNoTitle = true,
        };
        var withoutFlag = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/api.dll",
            ApiMarkXmlDocPath = "/some/api.xml",
        };

        // Act
        var argsWith = withFlag.BuildArguments("dotnet");
        var argsWithout = withoutFlag.BuildArguments("dotnet");

        // Assert: the valueless flag appears exactly once when set and never otherwise
        Assert.Single(argsWith, a => a == "--no-title");
        Assert.DoesNotContain("--no-title", argsWithout);
    }

    /// <summary>
    ///     Validates that <c>PrepareArgumentsForProcess</c> treats the valueless flags as
    ///     taking no value: with each flag placed directly before a <c>--reference-paths</c> pair,
    ///     the flags stay on the command line and the response file holds both pairs. A flag
    ///     missing from the zero-arity set would take <c>--reference-paths</c> as its value and
    ///     keep a pair out of the response file, so this test fails.
    /// </summary>
    [Fact]
    public void ApiMarkTask_PrepareArgumentsForProcess_ValuelessFlagsBeforeReferencePaths_StayOnCommandLine()
    {
        // Arrange: a hand-ordered list with each valueless flag directly before a pair
        string[] toolArgs = ["dotnet", "--no-title", "--reference-paths", "/r1", "--compact-members", "--reference-paths", "/r2", "--keep-stale-pages", "--reference-paths", "/r3"];

        // Act
        var processArgs = ApiMarkTask.PrepareArgumentsForProcess(toolArgs, out var responseFilePath);

        try
        {
            // Assert: every pair moved to the response file, and the flags stayed on the command line
            Assert.NotNull(responseFilePath);
            string[] expectedLines = ["--reference-paths", "/r1", "--reference-paths", "/r2", "--reference-paths", "/r3"];
            Assert.Equal(expectedLines, File.ReadAllLines(responseFilePath));
            string[] expectedArgs = ["dotnet", "--no-title", "--compact-members", "--keep-stale-pages", $"@{responseFilePath}"];
            Assert.Equal(expectedArgs, processArgs);
        }
        finally
        {
            // Clean up the temporary response file the method created
            if (responseFilePath is not null)
            {
                File.Delete(responseFilePath);
            }
        }
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> appends the <c>--compact-members</c>
    ///     flag only when <see cref="ApiMarkTask.ApiMarkCompactMembers"/> is <c>true</c>.
    /// </summary>
    [Fact]
    public void ApiMarkTask_CompactMembers_True_ForwardsCompactMembersFlag()
    {
        // Arrange: one task with the flag and one without
        var withFlag = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/api.dll",
            ApiMarkXmlDocPath = "/some/api.xml",
            ApiMarkCompactMembers = true,
        };
        var withoutFlag = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/api.dll",
            ApiMarkXmlDocPath = "/some/api.xml",
        };

        // Act
        var argsWith = withFlag.BuildArguments("dotnet");
        var argsWithout = withoutFlag.BuildArguments("dotnet");

        // Assert: the valueless flag appears exactly once when set and never otherwise
        Assert.Single(argsWith, a => a == "--compact-members");
        Assert.DoesNotContain("--compact-members", argsWithout);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> appends the <c>--keep-stale-pages</c>
    ///     flag only when <see cref="ApiMarkTask.ApiMarkKeepStalePages"/> is <c>true</c>, which is not
    ///     the default.
    /// </summary>
    [Fact]
    public void ApiMarkTask_KeepStalePages_True_ForwardsKeepStalePagesFlag()
    {
        // Arrange: one task with the flag and one left at the default
        var withFlag = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/api.dll",
            ApiMarkXmlDocPath = "/some/api.xml",
            ApiMarkKeepStalePages = true,
        };
        var withoutFlag = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/api.dll",
            ApiMarkXmlDocPath = "/some/api.xml",
        };

        // Act
        var argsWith = withFlag.BuildArguments("dotnet");
        var argsWithout = withoutFlag.BuildArguments("dotnet");

        // Assert: the valueless flag appears exactly once when set and never by default
        Assert.False(withoutFlag.ApiMarkKeepStalePages);
        Assert.Single(argsWith, a => a == "--keep-stale-pages");
        Assert.DoesNotContain("--keep-stale-pages", argsWithout);
    }

    /// <summary>
    ///     Validates that building a .NET project via <see cref="ApiMarkTask.Execute"/> with a real
    ///     fixture assembly spawns <c>ApiMark.Tool</c> and produces the expected <c>api.md</c>
    ///     output file.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Execute_WithDotNetProject_GeneratesDocumentation()
    {
        // Arrange: locate runtime artifacts in the test output directory
        var testDir = Path.GetDirectoryName(typeof(ApiMarkTaskTests).Assembly.Location)!;
        var toolDllPath = Path.Join(testDir, "ApiMark.Tool.dll");
        var fixtureAssembly = Path.Join(testDir, "ApiMark.DotNet.Fixtures.dll");
        var xmlDocPath = Path.ChangeExtension(fixtureAssembly, ".xml");
        var outputDir = Path.Join(Path.GetTempPath(), Guid.NewGuid().ToString());

        try
        {
            var buildEngine = Substitute.For<IBuildEngine>();
            var task = new ApiMarkTask
            {
                BuildEngine = buildEngine,
                ToolDllPath = toolDllPath,
                ProjectExtension = ".csproj",
                ApiMarkAssemblyPath = fixtureAssembly,
                ApiMarkXmlDocPath = xmlDocPath,
                ApiMarkOutputDir = outputDir,
            };

            // Act: execute the task — this spawns the real ApiMark.Tool child process
            var result = task.Execute();

            // Assert: task returns true, stdout was forwarded as informational messages, and
            // api.md is written to the output directory
            Assert.True(result);
            buildEngine.Received().LogMessageEvent(Arg.Any<BuildMessageEventArgs>());
            Assert.True(
                File.Exists(Path.Join(outputDir, "api.md")),
                "Expected api.md to be created in the output directory.");
        }
        finally
        {
            // Clean up the temporary output directory regardless of outcome
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> appends the <c>--library-name</c>
    ///     flag with the configured value when <see cref="ApiMarkTask.ApiMarkLibraryName"/> is set.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Cpp_LibraryName_ForwardedToTool()
    {
        // Arrange: configure a library name alongside the required cpp include paths
        var task = new ApiMarkTask
        {
            ProjectExtension = ".vcxproj",
            ToolDllPath = "dummy.dll",
            ApiMarkIncludePaths = "/include",
            ApiMarkLibraryName = "MyAwesomeLib",
        };

        // Act
        var args = task.BuildArguments("cpp");

        // Assert: the --library-name flag and the configured value must appear
        Assert.Contains("--library-name", args);
        Assert.Contains("MyAwesomeLib", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> converts semicolons to commas
    ///     in <see cref="ApiMarkTask.ApiMarkDefines"/> when forwarding the <c>--defines</c> flag.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Cpp_Defines_SemicolonsConvertedToCommas()
    {
        // Arrange: configure semicolon-separated defines for a cpp invocation
        var task = new ApiMarkTask
        {
            ProjectExtension = ".vcxproj",
            ToolDllPath = "dummy.dll",
            ApiMarkIncludePaths = "/include",
            ApiMarkDefines = "MYLIB_API=;NDEBUG",
        };

        // Act
        var args = task.BuildArguments("cpp");

        // Assert: the --defines flag must appear and semicolons must be converted to commas
        Assert.Contains("--defines", args);
        Assert.Contains("MYLIB_API=,NDEBUG", args);
        Assert.DoesNotContain("MYLIB_API=;NDEBUG", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> appends the <c>--cpp-standard</c>
    ///     flag with the configured value when <see cref="ApiMarkTask.ApiMarkCppStandard"/> is set.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Cpp_CppStandard_ForwardedToTool()
    {
        // Arrange: configure an explicit C++ standard for a cpp invocation
        var task = new ApiMarkTask
        {
            ProjectExtension = ".vcxproj",
            ToolDllPath = "dummy.dll",
            ApiMarkIncludePaths = "/include",
            ApiMarkCppStandard = "c++20",
        };

        // Act
        var args = task.BuildArguments("cpp");

        // Assert: the --cpp-standard flag and the configured standard value must appear
        Assert.Contains("--cpp-standard", args);
        Assert.Contains("c++20", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.Execute"/> returns <c>true</c> with no errors when
    ///     <see cref="ApiMarkTask.ApiMarkIncludePaths"/> is empty for a <c>.vcxproj</c> project,
    ///     confirming that C++ generation is skipped gracefully rather than failing the build.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Cpp_EmptyIncludePaths_SkipsExecution()
    {
        // Arrange: vcxproj project with no include paths and a non-existent tool DLL to confirm
        // the tool is never invoked
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new ApiMarkTask
        {
            BuildEngine = buildEngine,
            ProjectExtension = ".vcxproj",
            ToolDllPath = "path/does/not/exist.dll",
            ApiMarkIncludePaths = string.Empty,
        };

        // Act: execute the task — should skip gracefully without touching the tool DLL path
        var result = task.Execute();

        // Assert: must return true with no errors logged
        Assert.True(result);
        buildEngine.DidNotReceive().LogErrorEvent(Arg.Any<BuildErrorEventArgs>());
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> passes a
    ///     <see cref="ApiMarkTask.ApiMarkLibraryDescription"/> containing double-quote characters
    ///     as a verbatim list element, without applying any backslash escaping.
    /// </summary>
    [Fact]
    public void ApiMarkTask_BuildArguments_LibraryDescriptionWithDoubleQuote_PassedVerbatim()
    {
        // Arrange: a library description containing embedded double-quote characters
        var task = new ApiMarkTask
        {
            ProjectExtension = ".vcxproj",
            ToolDllPath = "dummy.dll",
            ApiMarkIncludePaths = "/include",
            ApiMarkLibraryName = "MyLib",
            ApiMarkLibraryDescription = "My library (v\"2\")",
        };

        // Act
        var args = task.BuildArguments("cpp");

        // Assert: the description is present verbatim — ArgumentList handles OS-level quoting,
        // so the caller must not apply any backslash escaping
        Assert.Contains("My library (v\"2\")", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> emits a separate
    ///     <c>--api-headers</c> flag for each pattern in <see cref="ApiMarkTask.ApiMarkApiHeaders"/>,
    ///     preserving order and forwarding <c>!</c>-prefixed exclusion patterns verbatim.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Cpp_ApiHeaders_ForwardedAsIndividualFlags()
    {
        // Arrange: two patterns — a catch-all followed by an exclusion pattern
        var task = new ApiMarkTask
        {
            ProjectExtension = ".vcxproj",
            ToolDllPath = "dummy.dll",
            ApiMarkIncludePaths = "/include",
            ApiMarkApiHeaders = "**/*.h;!**/detail/**",
        };

        // Act
        var args = task.BuildArguments("cpp");

        // Assert: each pattern must appear as its own --api-headers <pattern> pair in order
        var argList = args.ToList();
        var firstIdx = argList.IndexOf("--api-headers");
        var lastIdx = argList.LastIndexOf("--api-headers");
        Assert.True(firstIdx >= 0, "--api-headers must be present");
        Assert.NotEqual(firstIdx, lastIdx);
        Assert.Equal("**/*.h", argList[firstIdx + 1]);

        // The exclusion pattern must be forwarded verbatim with the ! prefix intact
        Assert.Equal("!**/detail/**", argList[lastIdx + 1]);
        Assert.DoesNotContain("**/*.h;!**/detail/**", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> appends the
    ///     <c>--library-description</c> flag with the configured value when
    ///     <see cref="ApiMarkTask.ApiMarkLibraryDescription"/> is set.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Cpp_LibraryDescription_ForwardedToTool()
    {
        // Arrange: configure a library description alongside the required cpp include paths
        var task = new ApiMarkTask
        {
            ProjectExtension = ".vcxproj",
            ToolDllPath = "dummy.dll",
            ApiMarkIncludePaths = "/include",
            ApiMarkLibraryDescription = "A fast geometry library.",
        };

        // Act
        var args = task.BuildArguments("cpp");

        // Assert: the --library-description flag and the configured value must appear
        Assert.Contains("--library-description", args);
        Assert.Contains("A fast geometry library.", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> appends the
    ///     <c>--library-description</c> flag with the configured value when
    ///     <see cref="ApiMarkTask.ApiMarkLibraryDescription"/> is set for a <c>dotnet</c>
    ///     invocation, not just <c>cpp</c>.
    /// </summary>
    [Fact]
    public void ApiMarkTask_DotNet_LibraryDescription_ForwardedToTool()
    {
        // Arrange: configure a library description alongside the required dotnet assembly/xml-doc paths
        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/path/api.dll",
            ApiMarkXmlDocPath = "/some/path/api.xml",
            ApiMarkLibraryDescription = "A fast serialization library.",
        };

        // Act
        var args = task.BuildArguments("dotnet");

        // Assert: the --library-description flag and the configured value must appear
        Assert.Contains("--library-description", args);
        Assert.Contains("A fast serialization library.", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> appends the <c>--clang-path</c>
    ///     flag with the configured value when <see cref="ApiMarkTask.ApiMarkClangPath"/> is set.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Cpp_ClangPath_ForwardedToTool()
    {
        // Arrange: configure an explicit clang path alongside the required cpp include paths
        var task = new ApiMarkTask
        {
            ProjectExtension = ".vcxproj",
            ToolDllPath = "dummy.dll",
            ApiMarkIncludePaths = "/include",
            ApiMarkClangPath = "/usr/local/bin/clang",
        };

        // Act
        var args = task.BuildArguments("cpp");

        // Assert: the --clang-path flag and the configured path must appear
        Assert.Contains("--clang-path", args);
        Assert.Contains("/usr/local/bin/clang", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> appends the
    ///     <c>--clang-timeout-ms</c> flag with the configured value when
    ///     <see cref="ApiMarkTask.ApiMarkClangTimeoutMs"/> is set.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Cpp_ClangTimeoutMs_ForwardedToTool()
    {
        // Arrange: configure an explicit clang timeout alongside the required cpp include paths
        var task = new ApiMarkTask
        {
            ProjectExtension = ".vcxproj",
            ToolDllPath = "dummy.dll",
            ApiMarkIncludePaths = "/include",
            ApiMarkClangTimeoutMs = "300000",
        };

        // Act
        var args = task.BuildArguments("cpp");

        // Assert: the --clang-timeout-ms flag and the configured value must appear
        Assert.Contains("--clang-timeout-ms", args);
        Assert.Contains("300000", args);
    }

    /// <summary>
    ///     Validates that each entry of <see cref="ApiMarkTask.ApiMarkClangArgs"/> is forwarded as
    ///     its own <c>--clang-arg</c> flag, in order, keeping leading dashes and skipping empty entries.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Cpp_ClangArgs_ForwardedAsRepeatableFlagsInOrder()
    {
        // Arrange: two clang arguments with surrounding spaces and empty segments
        var task = new ApiMarkTask
        {
            ProjectExtension = ".vcxproj",
            ToolDllPath = "dummy.dll",
            ApiMarkIncludePaths = "/include",
            ApiMarkClangArgs = "--target=arm-none-eabi; -Wall;;",
        };

        // Act
        var args = task.BuildArguments("cpp");

        // Assert: exactly two --clang-arg pairs, in the property's order
        var index = args.ToList().IndexOf("--clang-arg");
        Assert.True(index >= 0, "Expected a --clang-arg flag");
        Assert.Equal(
            new[] { "--clang-arg", "--target=arm-none-eabi", "--clang-arg", "-Wall" },
            args.Skip(index).Take(4));
        Assert.Equal(2, args.Count(a => a == "--clang-arg"));
    }

    /// <summary>
    ///     Validates that no <c>--clang-arg</c> flag is emitted when
    ///     <see cref="ApiMarkTask.ApiMarkClangArgs"/> is not set.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Cpp_ClangArgsNotSet_OmitsClangArgFlag()
    {
        // Arrange
        var task = new ApiMarkTask
        {
            ProjectExtension = ".vcxproj",
            ToolDllPath = "dummy.dll",
            ApiMarkIncludePaths = "/include",
        };

        // Act
        var args = task.BuildArguments("cpp");

        // Assert
        Assert.DoesNotContain("--clang-arg", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.Execute"/> returns <c>true</c> with no errors
    ///     when <see cref="ApiMarkTask.ApiMarkXmlDocPath"/> is empty for a <c>.csproj</c> project,
    ///     confirming that .NET generation is skipped gracefully rather than failing the build.
    /// </summary>
    [Fact]
    public void ApiMarkTask_DotNet_EmptyXmlDocPath_SkipsExecution()
    {
        // Arrange: csproj project with no XML doc path and a non-existent tool DLL to confirm
        // the tool is never invoked
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new ApiMarkTask
        {
            BuildEngine = buildEngine,
            ProjectExtension = ".csproj",
            ToolDllPath = "path/does/not/exist.dll",
            ApiMarkXmlDocPath = string.Empty,
        };

        // Act: execute the task — should skip gracefully without touching the tool DLL path
        var result = task.Execute();

        // Assert: must return true with no errors logged
        Assert.True(result);
        buildEngine.DidNotReceive().LogErrorEvent(Arg.Any<BuildErrorEventArgs>());
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> appends the <c>--format</c>
    ///     flag with the configured value when <see cref="ApiMarkTask.ApiMarkFormat"/> is set.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Format_ForwardedToToolAsFormatArgument()
    {
        // Arrange: set format alongside the required dotnet paths
        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/api.dll",
            ApiMarkXmlDocPath = "/some/api.xml",
            ApiMarkFormat = "single-file",
        };

        // Act
        var args = task.BuildArguments("dotnet");

        // Assert: the --format flag and the configured value must appear
        Assert.Contains("--format", args);
        Assert.Contains("single-file", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> does not append any
    ///     <c>--format</c> flag when <see cref="ApiMarkTask.ApiMarkFormat"/> is null or empty.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Format_NotForwarded_WhenNotSet()
    {
        // Arrange: no format configured
        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/api.dll",
            ApiMarkXmlDocPath = "/some/api.xml",
        };

        // Act
        var args = task.BuildArguments("dotnet");

        // Assert: the --format flag must NOT appear
        Assert.DoesNotContain("--format", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArgumentsForOutput"/> overrides scalar
    ///     output directory, visibility, and format properties from item group metadata.
    /// </summary>
    [Fact]
    public void ApiMarkTask_BuildArgumentsForOutput_OverridesScalarPropertiesFromMetadata()
    {
        // Arrange: base scalar properties plus an output item that overrides them all
        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/api.dll",
            ApiMarkXmlDocPath = "/some/api.xml",
            ApiMarkOutputDir = "/base/output",
            ApiMarkVisibility = "Public",
            ApiMarkFormat = "gradual",
        };

        var outputItem = Substitute.For<Microsoft.Build.Framework.ITaskItem>();
        outputItem.GetMetadata("OutputDir").Returns("/item/output");
        outputItem.GetMetadata("Visibility").Returns("All");
        outputItem.GetMetadata("Format").Returns("single-file");

        // Act
        var args = task.BuildArgumentsForOutput("dotnet", outputItem).ToList();

        // Assert: item metadata values must override scalar properties
        var outputIdx = args.IndexOf("--output");
        Assert.True(outputIdx >= 0, "--output flag must appear");
        Assert.Equal("/item/output", args[outputIdx + 1]);

        var visIdx = args.IndexOf("--visibility");
        Assert.True(visIdx >= 0, "--visibility flag must appear");
        Assert.Equal("All", args[visIdx + 1]);

        var formatIdx = args.IndexOf("--format");
        Assert.True(formatIdx >= 0, "--format flag must appear");
        Assert.Equal("single-file", args[formatIdx + 1]);
    }

    /// <summary>
    ///     Validates that scalar properties are restored after
    ///     <see cref="ApiMarkTask.BuildArgumentsForOutput"/> returns, so subsequent calls
    ///     still use the original values.
    /// </summary>
    [Fact]
    public void ApiMarkTask_BuildArgumentsForOutput_RestoresScalarPropertiesAfterCall()
    {
        // Arrange
        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/api.dll",
            ApiMarkXmlDocPath = "/api.xml",
            ApiMarkOutputDir = "/original-output",
            ApiMarkVisibility = "Public",
            ApiMarkFormat = "gradual",
        };

        var outputItem = Substitute.For<Microsoft.Build.Framework.ITaskItem>();
        outputItem.GetMetadata("OutputDir").Returns("/override-output");
        outputItem.GetMetadata("Visibility").Returns("All");
        outputItem.GetMetadata("Format").Returns("single-file");

        // Act: call BuildArgumentsForOutput, then BuildArguments again
        task.BuildArgumentsForOutput("dotnet", outputItem);
        var afterArgs = task.BuildArguments("dotnet").ToList();

        // Assert: scalar properties must have been restored to their original values
        var outputIdx = afterArgs.IndexOf("--output");
        Assert.True(outputIdx >= 0);
        Assert.Equal("/original-output", afterArgs[outputIdx + 1]);

        var visIdx = afterArgs.IndexOf("--visibility");
        Assert.True(visIdx >= 0);
        Assert.Equal("Public", afterArgs[visIdx + 1]);

        var formatIdx = afterArgs.IndexOf("--format");
        Assert.True(formatIdx >= 0);
        Assert.Equal("gradual", afterArgs[formatIdx + 1]);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.Execute"/> returns <c>false</c> and logs a
    ///     MSBuild error when the spawned tool process exits with a non-zero exit code.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Execute_ToolExitsNonZero_ReturnsFalseAndLogsError()
    {
        // Arrange: use the test assembly as ToolDllPath so File.Exists passes, then override
        // RunToolProcess to simulate a non-zero exit without spawning a real child process
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new FailingApiMarkTask
        {
            BuildEngine = buildEngine,
            ProjectExtension = ".csproj",
            ToolDllPath = typeof(ApiMarkTaskTests).Assembly.Location,
            ApiMarkAssemblyPath = "test.dll",
            ApiMarkXmlDocPath = "test.xml",
        };

        // Act
        var result = task.Execute();

        // Assert: Execute must return false and at least one error must have been logged
        Assert.False(result);
        buildEngine.Received().LogErrorEvent(Arg.Any<BuildErrorEventArgs>());
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.Execute"/> returns <c>false</c> and logs a
    ///     MSBuild error when <c>ResolveDotNetExe</c> cannot locate the <c>dotnet</c> executable.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Execute_DotNetExeNotResolved_ReturnsFalseAndLogsError()
    {
        // Arrange: task subclass that cannot find dotnet; use the test assembly as ToolDllPath
        // so the File.Exists check passes and execution reaches the dotnet resolution check
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new NoDotNetApiMarkTask
        {
            BuildEngine = buildEngine,
            ProjectExtension = ".csproj",
            ToolDllPath = typeof(ApiMarkTaskTests).Assembly.Location,
            ApiMarkAssemblyPath = "test.dll",
            ApiMarkXmlDocPath = "test.xml",
        };

        // Act
        var result = task.Execute();

        // Assert: Execute must return false and log an error about the missing dotnet executable
        Assert.False(result);
        buildEngine.Received().LogErrorEvent(Arg.Any<BuildErrorEventArgs>());
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask"/> forwards standard error output from the
    ///     spawned tool to the MSBuild build log as error messages when the tool fails.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Execute_ToolWritesToStderr_ForwardsToMsBuildErrors()
    {
        // Arrange: run the real ApiMark.Tool with a non-existent assembly so it fails and
        // writes diagnostic output to stderr, exercising the ErrorDataReceived forwarding path
        var testDir = Path.GetDirectoryName(typeof(ApiMarkTaskTests).Assembly.Location)!;
        var toolDllPath = Path.Join(testDir, "ApiMark.Tool.dll");

        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new ApiMarkTask
        {
            BuildEngine = buildEngine,
            ToolDllPath = toolDllPath,
            ProjectExtension = ".csproj",
            ApiMarkAssemblyPath = Path.Join(Path.GetTempPath(), "nonexistent-for-apimark-test.dll"),
            ApiMarkXmlDocPath = Path.Join(Path.GetTempPath(), "nonexistent-for-apimark-test.xml"),
            ApiMarkOutputDir = Path.Join(Path.GetTempPath(), Guid.NewGuid().ToString()),
        };

        // Act: execute with invalid inputs to cause the tool to fail with stderr/error output
        var result = task.Execute();

        // Assert: Execute must return false and errors must be forwarded to the MSBuild log
        Assert.False(result);
        buildEngine.Received().LogErrorEvent(Arg.Any<BuildErrorEventArgs>());
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.Execute"/> spawns one child process per item
    ///     when <see cref="ApiMarkTask.ApiMarkOutputs"/> is non-empty, confirming that the
    ///     multi-output path in <c>ExecuteAllOutputs</c> is exercised correctly.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Execute_WithMultipleOutputs_RunsToolForEachOutput()
    {
        // Arrange: two output items with distinct output directories
        var buildEngine = Substitute.For<IBuildEngine>();

        var output1 = Substitute.For<ITaskItem>();
        output1.GetMetadata("OutputDir").Returns("/output/one");
        output1.GetMetadata("Visibility").Returns(string.Empty);
        output1.GetMetadata("Format").Returns(string.Empty);

        var output2 = Substitute.For<ITaskItem>();
        output2.GetMetadata("OutputDir").Returns("/output/two");
        output2.GetMetadata("Visibility").Returns(string.Empty);
        output2.GetMetadata("Format").Returns(string.Empty);

        var task = new RecordingApiMarkTask
        {
            BuildEngine = buildEngine,
            ProjectExtension = ".csproj",
            ToolDllPath = typeof(ApiMarkTaskTests).Assembly.Location,
            ApiMarkAssemblyPath = "test.dll",
            ApiMarkXmlDocPath = "test.xml",
            ApiMarkOutputs = [output1, output2],
        };

        // Act
        var result = task.Execute();

        // Assert: exactly one RunToolProcess call per output item, with no errors
        Assert.True(result);
        Assert.Equal(2, task.RunToolProcessCallCount);
        buildEngine.DidNotReceive().LogErrorEvent(Arg.Any<BuildErrorEventArgs>());
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.GetManifestKey"/> turns an item name into a key the
    ///     tool accepts: ASCII letters in lower case, every other character (including non-ASCII letters
    ///     such as U+0130 and U+212A, which Unicode case rules would map to <c>i</c> and <c>k</c>) as
    ///     <c>-</c>, starting with a letter or digit, at most 64 characters, and no key for a name that
    ///     leaves nothing.
    /// </summary>
    /// <param name="itemSpec">The item name.</param>
    /// <param name="expected">The expected key, or null for no key.</param>
    [Theory]
    [InlineData("gradual", "gradual")]
    [InlineData("Single File", "single-file")]
    [InlineData("docs/api.v2", "docs-api-v2")]
    [InlineData("  Public_API  ", "public_api")]
    [InlineData("--x", "x")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("文档", null)]
    [InlineData("a\u0130b", "a-b")]
    [InlineData("x\u212A", "x-")]
    [InlineData("\u212A1", "1")]
    [InlineData("\u00C4PI", "pi")]
    public void ApiMarkTask_GetManifestKey_SanitizesItemSpec(string itemSpec, string? expected)
    {
        // Act
        var key = ApiMarkTask.GetManifestKey(itemSpec);

        // Assert: the expected key, which always follows the tool's key rule
        Assert.Equal(expected, key);
        if (key != null)
        {
            Assert.Matches("^[a-z0-9][a-z0-9_-]{0,63}$", key);
        }
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArgumentsForOutput"/> passes the key derived from
    ///     the item name as <c>--manifest-key</c>, and that the key stays the same when the item's format
    ///     and visibility change.
    /// </summary>
    [Fact]
    public void ApiMarkTask_BuildArgumentsForOutput_ForwardsManifestKeyFromItemSpec()
    {
        // Arrange: the same item name with two different sets of metadata
        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/api.dll",
            ApiMarkXmlDocPath = "/some/api.xml",
            ApiMarkOutputDir = "/base/output",
        };

        var first = Substitute.For<ITaskItem>();
        first.ItemSpec.Returns("Gradual Docs");
        first.GetMetadata("Format").Returns("gradual");
        first.GetMetadata("Visibility").Returns("Public");

        var second = Substitute.For<ITaskItem>();
        second.ItemSpec.Returns("Gradual Docs");
        second.GetMetadata("Format").Returns("single-file");
        second.GetMetadata("Visibility").Returns("All");

        // Act
        var firstArgs = task.BuildArgumentsForOutput("dotnet", first).ToList();
        var secondArgs = task.BuildArgumentsForOutput("dotnet", second).ToList();

        // Assert: both pass the same sanitized key
        var firstIndex = firstArgs.IndexOf("--manifest-key");
        var secondIndex = secondArgs.IndexOf("--manifest-key");
        Assert.True(firstIndex >= 0, "--manifest-key flag must appear");
        Assert.True(secondIndex >= 0, "--manifest-key flag must appear");
        Assert.Equal("gradual-docs", firstArgs[firstIndex + 1]);
        Assert.Equal("gradual-docs", secondArgs[secondIndex + 1]);
    }

    /// <summary>
    ///     Validates that the single-invocation path (no <c>ApiMarkOutput</c> items) passes no
    ///     <c>--manifest-key</c>, so it uses the plain page list like a CLI run without a key.
    /// </summary>
    [Fact]
    public void ApiMarkTask_BuildArguments_WithoutOutputItems_PassesNoManifestKey()
    {
        // Arrange
        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/api.dll",
            ApiMarkXmlDocPath = "/some/api.xml",
            ApiMarkOutputDir = "/base/output",
        };

        // Act
        var args = task.BuildArguments("dotnet");

        // Assert
        Assert.DoesNotContain("--manifest-key", args);
    }

    /// <summary>
    ///     Validates that each of two <c>ApiMarkOutput</c> items whose names give the same page list passes
    ///     the other item's folder, as configured, with <c>--page-list-peer</c> after its
    ///     <c>--manifest-key</c>, so the tool can refuse to run when the folders are one.
    /// </summary>
    [Fact]
    public void ApiMarkTask_BuildArgumentsForOutput_ItemsWithSamePageList_PassesEachOthersFolderAsPeer()
    {
        // Arrange: items "Docs" (own folder) and "docs" (the scalar folder), and an unrelated item
        var first = Substitute.For<ITaskItem>();
        first.ItemSpec.Returns("Docs");
        first.GetMetadata("OutputDir").Returns(" api ");

        var second = Substitute.For<ITaskItem>();
        second.ItemSpec.Returns("docs");
        second.GetMetadata("OutputDir").Returns(string.Empty);

        var other = Substitute.For<ITaskItem>();
        other.ItemSpec.Returns("Public");
        other.GetMetadata("OutputDir").Returns("public");

        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/api.dll",
            ApiMarkXmlDocPath = "/some/api.xml",
            ApiMarkOutputDir = "/base/output",
            ApiMarkOutputs = [first, second, other],
        };

        // Act
        var firstArgs = task.BuildArgumentsForOutput("dotnet", first).ToList();
        var secondArgs = task.BuildArgumentsForOutput("dotnet", second).ToList();

        // Assert: each names the other's folder once, trimmed, right after its page list key
        var firstPeer = firstArgs.IndexOf("--page-list-peer");
        var secondPeer = secondArgs.IndexOf("--page-list-peer");
        Assert.Equal(firstArgs.IndexOf("--manifest-key") + 2, firstPeer);
        Assert.Equal(secondArgs.IndexOf("--manifest-key") + 2, secondPeer);
        Assert.Equal("/base/output", firstArgs[firstPeer + 1]);
        Assert.Equal("api", secondArgs[secondPeer + 1]);
        Assert.Single(firstArgs, arg => arg == "--page-list-peer");
        Assert.Single(secondArgs, arg => arg == "--page-list-peer");
        Assert.Equal("/base/output", task.ApiMarkOutputDir);
    }

    /// <summary>
    ///     Validates that an <c>ApiMarkOutput</c> item whose name gives a page list that no other item uses
    ///     passes no <c>--page-list-peer</c>, and neither does the single-invocation path.
    /// </summary>
    [Fact]
    public void ApiMarkTask_BuildArgumentsForOutput_ItemsWithDifferentPageLists_PassesNoPeer()
    {
        // Arrange: two items with different names in one folder
        var first = Substitute.For<ITaskItem>();
        first.ItemSpec.Returns("Gradual");
        first.GetMetadata("OutputDir").Returns("api");

        var second = Substitute.For<ITaskItem>();
        second.ItemSpec.Returns("Single");
        second.GetMetadata("OutputDir").Returns("api");

        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/api.dll",
            ApiMarkXmlDocPath = "/some/api.xml",
            ApiMarkOutputDir = "api",
            ApiMarkOutputs = [first, second],
        };

        // Act
        var firstArgs = task.BuildArgumentsForOutput("dotnet", first);
        var secondArgs = task.BuildArgumentsForOutput("dotnet", second);
        var scalarArgs = task.BuildArguments("dotnet");

        // Assert: no run is given a peer
        Assert.DoesNotContain("--page-list-peer", firstArgs);
        Assert.DoesNotContain("--page-list-peer", secondArgs);
        Assert.DoesNotContain("--page-list-peer", scalarArgs);
    }

    /// <summary>
    ///     Validates that an item with the same page list but no folder (no <c>OutputDir</c> and no
    ///     <c>ApiMarkOutputDir</c>) is never passed as a peer, because it writes no pages; the tool
    ///     reports its missing folder in its own run.
    /// </summary>
    [Fact]
    public void ApiMarkTask_BuildArgumentsForOutput_PeerWithoutFolder_IsNotPassed()
    {
        // Arrange: items "docs" with a folder and "Docs" with a blank folder and no scalar fallback
        var first = Substitute.For<ITaskItem>();
        first.ItemSpec.Returns("docs");
        first.GetMetadata("OutputDir").Returns("api");

        var second = Substitute.For<ITaskItem>();
        second.ItemSpec.Returns("Docs");
        second.GetMetadata("OutputDir").Returns("   ");

        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/api.dll",
            ApiMarkXmlDocPath = "/some/api.xml",
            ApiMarkOutputs = [first, second],
        };

        // Act
        var firstArgs = task.BuildArgumentsForOutput("dotnet", first);
        var peersOfSecond = task.GetPageListPeers(second);

        // Assert: the item without a folder is not a peer; the other one still is
        Assert.DoesNotContain("--page-list-peer", firstArgs);
        Assert.Equal(["api"], peersOfSecond);
    }

    /// <summary>
    ///     Validates that two <c>ApiMarkOutput</c> items whose names give the same page list are both run,
    ///     each with the other's folder as <c>--page-list-peer</c>: the task itself rejects nothing and
    ///     leaves the decision whether the folders are one to the tool.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Execute_ItemsWithSamePageList_RunsEachItemWithItsPeers()
    {
        // Arrange: items "Docs" and "docs" that name one folder in two ways
        var buildEngine = Substitute.For<IBuildEngine>();
        var first = Substitute.For<ITaskItem>();
        first.ItemSpec.Returns("Docs");
        first.GetMetadata("OutputDir").Returns("api");

        var second = Substitute.For<ITaskItem>();
        second.ItemSpec.Returns("docs");
        second.GetMetadata("OutputDir").Returns("./api/");

        var task = new RecordingApiMarkTask
        {
            BuildEngine = buildEngine,
            ProjectExtension = ".csproj",
            ToolDllPath = typeof(ApiMarkTaskTests).Assembly.Location,
            ApiMarkAssemblyPath = "test.dll",
            ApiMarkXmlDocPath = "test.xml",
            ApiMarkOutputs = [first, second],
        };

        // Act
        var result = task.Execute();

        // Assert: both run, the last one with the first one's folder as its peer, and no error is logged
        Assert.True(result);
        Assert.Equal(2, task.RunToolProcessCallCount);
        var lastArgs = task.LastToolArgs!.ToList();
        Assert.Equal("api", lastArgs[lastArgs.IndexOf("--page-list-peer") + 1]);
        buildEngine.DidNotReceive().LogErrorEvent(Arg.Any<BuildErrorEventArgs>());
    }

    /// <summary>
    ///     Validates that <c>PrepareArgumentsForProcess</c> keeps a <c>--page-list-peer</c> option and its
    ///     value together on the command line when a <c>--reference-paths</c> pair follows it, even when the
    ///     peer value looks like an option: the value is never taken for a flag.
    /// </summary>
    [Fact]
    public void ApiMarkTask_PrepareArgumentsForProcess_PageListPeerBeforeReferencePaths_StaysPaired()
    {
        // Arrange: a peer whose folder name equals the reference-paths flag, then a real pair
        string[] toolArgs = ["dotnet", "--page-list-peer", "--reference-paths", "--reference-paths", "/r1"];

        // Act
        var processArgs = ApiMarkTask.PrepareArgumentsForProcess(toolArgs, out var responseFilePath);

        try
        {
            // Assert: the peer pair stayed on the command line and only the real pair moved
            Assert.NotNull(responseFilePath);
            Assert.Equal(["--reference-paths", "/r1"], File.ReadAllLines(responseFilePath));
            string[] expectedArgs = ["dotnet", "--page-list-peer", "--reference-paths", $"@{responseFilePath}"];
            Assert.Equal(expectedArgs, processArgs);
        }
        finally
        {
            // Clean up the temporary response file the method created
            if (responseFilePath is not null)
            {
                File.Delete(responseFilePath);
            }
        }
    }

    /// <summary>
    ///     Validates that two <c>ApiMarkOutput</c> items with the same name but different folders each run,
    ///     because their page lists are in different folders.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Execute_ItemsWithSameNameInDifferentFolders_RunsEach()
    {
        // Arrange: the same item name in two folders
        var buildEngine = Substitute.For<IBuildEngine>();

        var first = Substitute.For<ITaskItem>();
        first.ItemSpec.Returns("docs");
        first.GetMetadata("OutputDir").Returns("/output/one");

        var second = Substitute.For<ITaskItem>();
        second.ItemSpec.Returns("docs");
        second.GetMetadata("OutputDir").Returns("/output/two");

        var task = new RecordingApiMarkTask
        {
            BuildEngine = buildEngine,
            ProjectExtension = ".csproj",
            ToolDllPath = typeof(ApiMarkTaskTests).Assembly.Location,
            ApiMarkAssemblyPath = "test.dll",
            ApiMarkXmlDocPath = "test.xml",
            ApiMarkOutputs = [first, second],
        };

        // Act
        var result = task.Execute();

        // Assert: both run without errors
        Assert.True(result);
        Assert.Equal(2, task.RunToolProcessCallCount);
        buildEngine.DidNotReceive().LogErrorEvent(Arg.Any<BuildErrorEventArgs>());
    }

    /// <summary>
    ///     Regression test proving that a normal/small <see cref="ApiMarkTask.ApiMarkReferencePaths"/>
    ///     list still succeeds and results in a single <c>@</c>-prefixed response-file invocation
    ///     (the design always uses a response file whenever <c>ApiMarkReferencePaths</c> is
    ///     non-empty, regardless of list size).
    /// </summary>
    [Fact]
    public void ApiMarkTask_Execute_SmallReferencePathsList_StillSucceedsViaResponseFile()
    {
        // Arrange: a small, two-entry reference paths list
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new RecordingApiMarkTask
        {
            BuildEngine = buildEngine,
            ProjectExtension = ".csproj",
            ToolDllPath = typeof(ApiMarkTaskTests).Assembly.Location,
            ApiMarkAssemblyPath = "test.dll",
            ApiMarkXmlDocPath = "test.xml",
            ApiMarkReferencePaths = "/refs/One.dll;/refs/Two.dll",
        };

        // Act
        var result = task.Execute();

        // Assert: the run succeeds and the observed arguments contain exactly one @-prefixed
        // token in place of the individual --reference-paths pairs
        Assert.True(result);
        buildEngine.DidNotReceive().LogErrorEvent(Arg.Any<BuildErrorEventArgs>());
        Assert.NotNull(task.LastToolArgs);
        Assert.DoesNotContain("--reference-paths", task.LastToolArgs);
        var responseFileArg = Assert.Single(task.LastToolArgs!, a => a.StartsWith('@'));
        Assert.False(File.Exists(responseFileArg[1..]), "Response file must be deleted after the process completes.");
    }

    /// <summary>
    ///     Validates that when <see cref="ApiMarkTask.ApiMarkReferencePaths"/> is set, the
    ///     argument list observed by (the overridden) <c>RunToolProcess</c> contains exactly one
    ///     <c>@</c>-prefixed token and no individual <c>--reference-paths</c> entries, and that
    ///     the referenced response file (captured before deletion) contains the expected
    ///     <c>--reference-paths</c>/path line pairs.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Execute_WithReferencePaths_WritesResponseFileWithExpectedContent()
    {
        // Arrange
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new ResponseFileCapturingApiMarkTask
        {
            BuildEngine = buildEngine,
            ProjectExtension = ".csproj",
            ToolDllPath = typeof(ApiMarkTaskTests).Assembly.Location,
            ApiMarkAssemblyPath = "test.dll",
            ApiMarkXmlDocPath = "test.xml",
            ApiMarkReferencePaths = "/refs/One.dll;/refs/Two.dll",
        };

        // Act
        var result = task.Execute();

        // Assert: exactly one @-prefixed token, no --reference-paths entries, and the captured
        // response-file content (read before RunToolProcessWithResponseFile deletes it in
        // finally) contains the expected line pairs
        Assert.True(result);
        Assert.NotNull(task.CapturedToolArgs);
        Assert.DoesNotContain("--reference-paths", task.CapturedToolArgs);
        _ = Assert.Single(task.CapturedToolArgs!, a => a.StartsWith('@'));
        string[] expectedLines = ["--reference-paths", "/refs/One.dll", "--reference-paths", "/refs/Two.dll"];
        Assert.Equal(expectedLines, task.CapturedResponseFileLines);
    }

    /// <summary>
    ///     Validates that when <see cref="ApiMarkTask.ApiMarkReferencePaths"/> is empty/unset, no
    ///     <c>@</c>-prefixed token appears in the observed arguments and no response file is
    ///     created at all — regression-proving the empty-case fast path is unaffected by the
    ///     response-file feature.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Execute_WithoutReferencePaths_NoResponseFileCreated()
    {
        // Arrange: ApiMarkReferencePaths intentionally left unset
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new RecordingApiMarkTask
        {
            BuildEngine = buildEngine,
            ProjectExtension = ".csproj",
            ToolDllPath = typeof(ApiMarkTaskTests).Assembly.Location,
            ApiMarkAssemblyPath = "test.dll",
            ApiMarkXmlDocPath = "test.xml",
        };

        // Act
        var result = task.Execute();

        // Assert: no @-prefixed token appears since there were no --reference-paths pairs to
        // substitute, so no response file was ever created
        Assert.True(result);
        Assert.NotNull(task.LastToolArgs);
        Assert.DoesNotContain(task.LastToolArgs!, a => a.StartsWith('@'));
    }

    /// <summary>
    ///     Regression test proving that <c>PrepareArgumentsForProcess</c> does not misinterpret a
    ///     caller-supplied option *value* that happens to equal the literal string
    ///     <c>--reference-paths</c> as the flag itself. For the <c>cpp</c> language,
    ///     <see cref="ApiMarkTask.ApiMarkLibraryDescription"/> is forwarded verbatim as the value
    ///     of <c>--library-description</c>; if a project sets that property to the literal text
    ///     <c>--reference-paths</c>, a naive token scan would treat it as the flag and incorrectly
    ///     consume the next genuine flag (<c>--defines</c>) as if it were a reference path,
    ///     corrupting both the response file and the remaining argument list.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Execute_LibraryDescriptionEqualsReferencePathsLiteral_NotMisinterpretedAsFlag()
    {
        // Arrange: no ApiMarkReferencePaths at all (cpp language does not support it), but the
        // library description happens to collide with the --reference-paths flag literal, and is
        // immediately followed by a genuine flag (--defines) that must survive intact.
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new RecordingApiMarkTask
        {
            BuildEngine = buildEngine,
            ProjectExtension = ".vcxproj",
            ToolDllPath = typeof(ApiMarkTaskTests).Assembly.Location,
            ApiMarkIncludePaths = "include",
            ApiMarkLibraryDescription = "--reference-paths",
            ApiMarkDefines = "FOO",
        };

        // Act
        var result = task.Execute();

        // Assert: no response file is created (there were no real --reference-paths pairs), the
        // colliding literal value and the genuine --defines flag/value both survive unchanged
        // and in their original relative order.
        Assert.True(result);
        Assert.NotNull(task.LastToolArgs);
        Assert.DoesNotContain(task.LastToolArgs!, a => a.StartsWith('@'));
        var args = task.LastToolArgs!.ToList();
        var libraryDescriptionIndex = args.IndexOf("--library-description");
        Assert.True(libraryDescriptionIndex >= 0);
        Assert.Equal("--reference-paths", task.LastToolArgs![libraryDescriptionIndex + 1]);
        Assert.Contains("--defines", task.LastToolArgs!);
        var definesIndex = args.IndexOf("--defines");
        Assert.Equal("FOO", task.LastToolArgs![definesIndex + 1]);
    }

    /// <summary>
    ///     Validates that when the overridden <c>RunToolProcess</c> itself throws an
    ///     <see cref="IOException"/> (simulating a failure starting the child process or handling
    ///     its redirected streams, as opposed to a response-file creation failure),
    ///     <see cref="ApiMarkTask.RunToolProcessWithResponseFile"/> does not catch and misreport it
    ///     as "unable to create the reference-paths response file" — the exception propagates
    ///     unhandled, matching the pre-existing behavior for <c>RunToolProcess</c> failures that
    ///     predates the response-file feature — while the response file is still deleted via the
    ///     surrounding <c>finally</c> block.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Execute_RunToolProcessThrowsIOException_PropagatesAndStillDeletesResponseFile()
    {
        // Arrange: force a --reference-paths response file to be created, then make the
        // overridden RunToolProcess throw an IOException unrelated to response-file creation
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new ThrowingRunToolProcessApiMarkTask
        {
            BuildEngine = buildEngine,
            ProjectExtension = ".csproj",
            ToolDllPath = typeof(ApiMarkTaskTests).Assembly.Location,
            ApiMarkAssemblyPath = "test.dll",
            ApiMarkXmlDocPath = "test.xml",
            ApiMarkReferencePaths = "/refs/One.dll",
        };

        // Act / Assert: the IOException from RunToolProcess propagates unhandled (it is not
        // caught and reported as a response-file creation failure)
        var ex = Assert.Throws<IOException>(() => task.Execute());
        Assert.Equal("simulated stream failure", ex.Message);

        // Assert: the response file that RunToolProcess observed no longer exists — the
        // surrounding finally block still deleted it even though RunToolProcess threw
        Assert.NotNull(task.ObservedResponseFilePath);
        Assert.False(File.Exists(task.ObservedResponseFilePath), "Response file must be deleted even when RunToolProcess throws.");
    }

    /// <summary>
    ///     Validates that when a failure occurs while writing response-file content (as opposed
    ///     to a name collision at creation time), <see cref="ApiMarkTask.CreateResponseFile"/>
    ///     does not retry with a fresh name (which would silently leak the partially-written
    ///     file) and instead deletes the partial file before letting the original exception
    ///     propagate.
    /// </summary>
    [Fact]
    public void ApiMarkTask_CreateResponseFile_WriteFailure_DoesNotRetryAndDeletesPartialFile()
    {
        // Arrange: an IEnumerable<string> whose enumerator throws partway through, simulating a
        // failure (e.g. a full disk) after the file has already been successfully created.
        // Snapshot pre-existing matching temp files first so the assertion below is immune to
        // other tests/processes concurrently creating and cleaning up their own response files.
        static IEnumerable<string> ThrowingLines()
        {
            yield return "--reference-paths";
            yield return "/refs/One.dll";
            throw new IOException("simulated write failure");
        }

        var filePattern = "apimark_reference_paths_*.rsp";
        var beforeFiles = new HashSet<string>(Directory.GetFiles(Path.GetTempPath(), filePattern));

        // Act / Assert: the original IOException propagates unchanged (it is not swallowed by a
        // retry loop)
        var ex = Assert.Throws<IOException>(() => ApiMarkTask.CreateResponseFile(ThrowingLines()));
        Assert.Equal("simulated write failure", ex.Message);

        // Assert: no new response file was left behind in the temp directory — the
        // partially-written file created before the failure was cleaned up rather than
        // retried-and-abandoned
        var afterFiles = Directory.GetFiles(Path.GetTempPath(), filePattern);
        Assert.All(afterFiles, f => Assert.Contains(f, beforeFiles));
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.LogToolOutputLine"/> elevates a per-item
    ///     <c>[Undocumented]</c> line to a real MSBuild warning (not merely an informational
    ///     message) when <see cref="ApiMarkTask.ApiMarkEnforceDocs"/> is set and
    ///     <see cref="ApiMarkTask.ApiMarkEnforceDocsSeverity"/> is left at its default/unset value.
    /// </summary>
    [Fact]
    public void ApiMarkTask_LogToolOutputLine_UndocumentedLineWithDefaultSeverity_LogsWarning()
    {
        // Arrange
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new ApiMarkTask
        {
            BuildEngine = buildEngine,
            ProjectExtension = ".csproj",
            ApiMarkEnforceDocs = "All",
        };

        // Act
        task.LogToolOutputLine("  [Undocumented] Property: Some.Type.Member");

        // Assert: a real warning event is raised, and no message/error events are raised for it
        buildEngine.Received().LogWarningEvent(Arg.Is<BuildWarningEventArgs>(
            a => a.Message == "  [Undocumented] Property: Some.Type.Member"));
        buildEngine.DidNotReceive().LogErrorEvent(Arg.Any<BuildErrorEventArgs>());
        buildEngine.DidNotReceive().LogMessageEvent(Arg.Any<BuildMessageEventArgs>());
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.LogToolOutputLine"/> elevates a per-item
    ///     <c>[Undocumented]</c> line to a real MSBuild error when
    ///     <see cref="ApiMarkTask.ApiMarkEnforceDocsSeverity"/> is <c>"Error"</c>
    ///     (case-insensitively).
    /// </summary>
    [Fact]
    public void ApiMarkTask_LogToolOutputLine_UndocumentedLineWithErrorSeverity_LogsError()
    {
        // Arrange
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new ApiMarkTask
        {
            BuildEngine = buildEngine,
            ProjectExtension = ".csproj",
            ApiMarkEnforceDocs = "All",
            ApiMarkEnforceDocsSeverity = "error",
        };

        // Act
        task.LogToolOutputLine("  [Undocumented] Method: Some.Type.Member()");

        // Assert
        buildEngine.Received().LogErrorEvent(Arg.Is<BuildErrorEventArgs>(
            a => a.Message == "  [Undocumented] Method: Some.Type.Member()"));
        buildEngine.DidNotReceive().LogWarningEvent(Arg.Any<BuildWarningEventArgs>());
        buildEngine.DidNotReceive().LogMessageEvent(Arg.Any<BuildMessageEventArgs>());
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.LogToolOutputLine"/> leaves a non-finding line
    ///     (e.g. the summary line) as a normal informational message, even when enforcement is
    ///     enabled.
    /// </summary>
    [Fact]
    public void ApiMarkTask_LogToolOutputLine_NonFindingLine_LogsAsMessage()
    {
        // Arrange
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new ApiMarkTask
        {
            BuildEngine = buildEngine,
            ProjectExtension = ".csproj",
            ApiMarkEnforceDocs = "All",
            ApiMarkEnforceDocsSeverity = "Error",
        };

        // Act
        task.LogToolOutputLine("Documentation coverage: 1 undocumented of 10 checked.");

        // Assert
        buildEngine.Received().LogMessageEvent(Arg.Any<BuildMessageEventArgs>());
        buildEngine.DidNotReceive().LogWarningEvent(Arg.Any<BuildWarningEventArgs>());
        buildEngine.DidNotReceive().LogErrorEvent(Arg.Any<BuildErrorEventArgs>());
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.LogToolOutputLine"/> logs a coded tool warning
    ///     (<c>Warning APIMARK001: ...</c>) as an MSBuild warning with that code and the message text,
    ///     so <c>NoWarn</c> can suppress it.
    /// </summary>
    [Fact]
    public void ApiMarkTask_LogToolOutputLine_CodedWarning_LoggedAsWarningWithCode()
    {
        // Arrange
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new ApiMarkTask { BuildEngine = buildEngine, ProjectExtension = ".csproj" };

        // Act
        task.LogToolOutputLine("Warning APIMARK001: The library description is 21 lines (300 characters) long.");

        // Assert: one warning with the code and the text after the prefix, and no message
        buildEngine.Received(1).LogWarningEvent(Arg.Is<BuildWarningEventArgs>(
            a => a.Code == "APIMARK001" && a.Message == "The library description is 21 lines (300 characters) long."));
        buildEngine.DidNotReceive().LogMessageEvent(Arg.Any<BuildMessageEventArgs>());
        buildEngine.DidNotReceive().LogErrorEvent(Arg.Any<BuildErrorEventArgs>());
    }

    /// <summary>
    ///     Validates that a <c>Warning:</c> line without a code, such as the page-list warning, stays an
    ///     informational message as before.
    /// </summary>
    [Fact]
    public void ApiMarkTask_LogToolOutputLine_WarningLineWithoutCode_LoggedAsMessage()
    {
        // Arrange
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new ApiMarkTask { BuildEngine = buildEngine, ProjectExtension = ".csproj" };

        // Act
        task.LogToolOutputLine("Warning: could not update the ApiMark page list: denied");

        // Assert
        buildEngine.Received().LogMessageEvent(Arg.Any<BuildMessageEventArgs>());
        buildEngine.DidNotReceive().LogWarningEvent(Arg.Any<BuildWarningEventArgs>());
    }

    /// <summary>
    ///     Validates that the same coded warning, repeated by the tool runs of several output items in
    ///     one build, is logged once.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Execute_SameCodedWarningFromEachOutput_LoggedOnce()
    {
        // Arrange: two output items whose tool runs both report the same coded warning
        var buildEngine = Substitute.For<IBuildEngine>();
        var outputs = new[] { "/output/one", "/output/two" }.Select(dir =>
        {
            var item = Substitute.For<ITaskItem>();
            item.GetMetadata("OutputDir").Returns(dir);
            item.GetMetadata("Visibility").Returns(string.Empty);
            item.GetMetadata("Format").Returns(string.Empty);
            return item;
        }).ToArray();
        var task = new WarningApiMarkTask
        {
            BuildEngine = buildEngine,
            ProjectExtension = ".csproj",
            ToolDllPath = typeof(ApiMarkTaskTests).Assembly.Location,
            ApiMarkAssemblyPath = "test.dll",
            ApiMarkXmlDocPath = "test.xml",
            ApiMarkOutputs = outputs,
        };

        // Act: run the task twice, as two builds of the same task instance would
        var first = task.Execute();
        var second = task.Execute();

        // Assert: both runs succeed; the warning is logged once per Execute, not once per output
        Assert.True(first);
        Assert.True(second);
        Assert.Equal(4, task.RunCount);
        buildEngine.Received(2).LogWarningEvent(Arg.Is<BuildWarningEventArgs>(a => a.Code == "APIMARK001"));
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> forwards
    ///     <see cref="ApiMarkTask.ApiMarkLibraryDescriptionFile"/> as <c>--library-description-file</c>
    ///     for a <c>dotnet</c> invocation, with the path as given (spaces kept).
    /// </summary>
    [Fact]
    public void ApiMarkTask_DotNet_LibraryDescriptionFile_ForwardedToTool()
    {
        // Arrange
        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/path/api.dll",
            ApiMarkXmlDocPath = "/some/path/api.xml",
            ApiMarkLibraryDescriptionFile = "docs/api landing.md",
        };

        // Act
        var args = task.BuildArguments("dotnet").ToList();

        // Assert: the flag is followed by the path, and no inline description is forwarded
        var index = args.IndexOf("--library-description-file");
        Assert.True(index >= 0);
        Assert.Equal("docs/api landing.md", args[index + 1]);
        Assert.DoesNotContain("--library-description", args);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> forwards
    ///     <see cref="ApiMarkTask.ApiMarkLibraryDescriptionFile"/> for a <c>cpp</c> invocation.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Cpp_LibraryDescriptionFile_ForwardedToTool()
    {
        // Arrange
        var task = new ApiMarkTask
        {
            ProjectExtension = ".vcxproj",
            ToolDllPath = "dummy.dll",
            ApiMarkIncludePaths = "/include",
            ApiMarkLibraryDescriptionFile = "README.md",
        };

        // Act
        var args = task.BuildArguments("cpp").ToList();

        // Assert
        var index = args.IndexOf("--library-description-file");
        Assert.True(index >= 0);
        Assert.Equal("README.md", args[index + 1]);
    }

    /// <summary>
    ///     Validates that the task forwards both the inline description and the file when both are set,
    ///     leaving the both-set error to the tool, and forwards nothing for an empty file property.
    /// </summary>
    [Fact]
    public void ApiMarkTask_BuildArguments_InlineAndFileDescription_BothForwardedEmptyFileOmitted()
    {
        // Arrange
        var both = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "api.dll",
            ApiMarkXmlDocPath = "api.xml",
            ApiMarkLibraryDescription = "Inline.",
            ApiMarkLibraryDescriptionFile = "README.md",
        };
        var emptyFile = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "api.dll",
            ApiMarkXmlDocPath = "api.xml",
            ApiMarkLibraryDescriptionFile = string.Empty,
        };

        // Act
        var bothArgs = both.BuildArguments("dotnet");
        var emptyArgs = emptyFile.BuildArguments("dotnet");

        // Assert
        Assert.Contains("--library-description", bothArgs);
        Assert.Contains("--library-description-file", bothArgs);
        Assert.DoesNotContain("--library-description-file", emptyArgs);
    }

    /// <summary>
    ///     Validates that a description file path starting with <c>@</c> is escaped, so the tool does
    ///     not read it as a response file.
    /// </summary>
    [Fact]
    public void ApiMarkTask_BuildArguments_LibraryDescriptionFileStartingWithAt_Escaped()
    {
        // Arrange
        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "api.dll",
            ApiMarkXmlDocPath = "api.xml",
            ApiMarkLibraryDescriptionFile = "@docs/README.md",
        };

        // Act
        var args = task.BuildArguments("dotnet").ToList();

        // Assert
        Assert.Equal("@@docs/README.md", args[args.IndexOf("--library-description-file") + 1]);
    }

    /// <summary>Creates a substitute namespace doc item with the given full path and Namespace metadata.</summary>
    /// <param name="itemSpec">The item's Include.</param>
    /// <param name="fullPath">The item's FullPath metadata.</param>
    /// <param name="namespaceName">The item's Namespace metadata; empty for none.</param>
    /// <returns>The item.</returns>
    private static ITaskItem NamespaceDocItem(string itemSpec, string fullPath, string namespaceName)
    {
        var item = Substitute.For<ITaskItem>();
        item.ItemSpec.Returns(itemSpec);
        item.GetMetadata("FullPath").Returns(fullPath);
        item.GetMetadata("Namespace").Returns(namespaceName);
        return item;
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> forwards each
    ///     <see cref="ApiMarkTask.ApiMarkNamespaceDocs"/> item as <c>--namespace-doc Namespace=FullPath</c>
    ///     for a <c>dotnet</c> invocation, in item order, with the namespace trimmed and the full path
    ///     kept as given (spaces and <c>=</c> included).
    /// </summary>
    [Fact]
    public void ApiMarkTask_DotNet_NamespaceDocItems_ForwardedAsNamespaceEqualsFullPath()
    {
        // Arrange
        var task = new ApiMarkTask
        {
            ProjectExtension = ".csproj",
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "api.dll",
            ApiMarkXmlDocPath = "api.xml",
            ApiMarkNamespaceDocs =
            [
                NamespaceDocItem("docs/ns/Foo.md", "/proj/docs/ns/Foo.md", "Foo"),
                NamespaceDocItem("docs/my ns/a=b.md", "/proj/docs/my ns/a=b.md", " Foo.Bar "),
            ],
        };

        // Act
        var args = task.BuildArguments("dotnet").ToList();

        // Assert: one flag per item, each followed by Namespace=FullPath
        var values = args.Select((a, i) => (a, i)).Where(p => p.a == "--namespace-doc").Select(p => args[p.i + 1]).ToList();
        Assert.Equal(["Foo=/proj/docs/ns/Foo.md", "Foo.Bar=/proj/docs/my ns/a=b.md"], values);
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.BuildArguments"/> forwards namespace doc items for a
    ///     <c>cpp</c> invocation, with a C++ qualified namespace, and none when there are no items.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Cpp_NamespaceDocItems_ForwardedToTool()
    {
        // Arrange
        var task = new ApiMarkTask
        {
            ProjectExtension = ".vcxproj",
            ToolDllPath = "dummy.dll",
            ApiMarkIncludePaths = "/include",
            ApiMarkNamespaceDocs = [NamespaceDocItem("ns.md", "/proj/ns.md", "mylib::io")],
        };
        var none = new ApiMarkTask { ProjectExtension = ".vcxproj", ToolDllPath = "dummy.dll", ApiMarkIncludePaths = "/include" };

        // Act
        var args = task.BuildArguments("cpp").ToList();
        var noneArgs = none.BuildArguments("cpp");

        // Assert
        Assert.Equal("mylib::io=/proj/ns.md", args[args.IndexOf("--namespace-doc") + 1]);
        Assert.DoesNotContain("--namespace-doc", noneArgs);
    }

    /// <summary>
    ///     Validates that a namespace doc item without <c>Namespace</c> metadata fails the build with an
    ///     error naming the item, before the tool runs.
    /// </summary>
    [Fact]
    public void ApiMarkTask_Execute_NamespaceDocItemWithoutNamespace_FailsWithError()
    {
        // Arrange: a tool path that does not exist, so a run of the tool would be a different error
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new ApiMarkTask
        {
            BuildEngine = buildEngine,
            ProjectExtension = ".csproj",
            ToolDllPath = "does-not-exist.dll",
            ApiMarkAssemblyPath = "api.dll",
            ApiMarkXmlDocPath = "api.xml",
            ApiMarkNamespaceDocs =
            [
                NamespaceDocItem("docs/ok.md", "/proj/docs/ok.md", "Ok"),
                NamespaceDocItem("docs/missing.md", "/proj/docs/missing.md", "  "),
            ],
        };

        // Act
        var result = task.Execute();

        // Assert: one error naming the item and the metadata; the tool was never looked for
        Assert.False(result);
        buildEngine.Received(1).LogErrorEvent(Arg.Is<BuildErrorEventArgs>(a =>
            a.Message != null && a.Message.Contains("ApiMarkNamespaceDocs item 'docs/missing.md' has no Namespace metadata", StringComparison.Ordinal)));
        buildEngine.DidNotReceive().LogErrorEvent(Arg.Is<BuildErrorEventArgs>(a =>
            a.Message != null && a.Message.Contains("ApiMark.Tool not found", StringComparison.Ordinal)));
    }

    /// <summary>
    ///     Validates that <see cref="ApiMarkTask.LogToolOutputLine"/> never elevates an
    ///     <c>[Undocumented]</c> line when <see cref="ApiMarkTask.ApiMarkEnforceDocs"/> is not
    ///     set, matching the fact that ApiMark.Tool only emits such lines when enforcement is
    ///     enabled in the first place.
    /// </summary>
    [Fact]
    public void ApiMarkTask_LogToolOutputLine_EnforceDocsNotSet_LogsAsMessage()
    {
        // Arrange
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new ApiMarkTask
        {
            BuildEngine = buildEngine,
            ProjectExtension = ".csproj",
        };

        // Act
        task.LogToolOutputLine("  [Undocumented] Property: Some.Type.Member");

        // Assert
        buildEngine.Received().LogMessageEvent(Arg.Any<BuildMessageEventArgs>());
        buildEngine.DidNotReceive().LogWarningEvent(Arg.Any<BuildWarningEventArgs>());
        buildEngine.DidNotReceive().LogErrorEvent(Arg.Any<BuildErrorEventArgs>());
    }

    /// <summary>
    ///     Subclass of <see cref="ApiMarkTask"/> that overrides <c>RunToolProcess</c> to capture
    ///     both the observed argument list and the response file's content (read before the base
    ///     <c>RunToolProcessWithResponseFile</c> deletes it in its <c>finally</c> block).
    /// </summary>
    private sealed class ResponseFileCapturingApiMarkTask : ApiMarkTask
    {
        /// <summary>Gets the argument list observed by the overridden <c>RunToolProcess</c> call.</summary>
        public IReadOnlyList<string>? CapturedToolArgs { get; private set; }

        /// <summary>Gets the lines read from the response file referenced by the captured arguments, if any.</summary>
        public string[]? CapturedResponseFileLines { get; private set; }

        /// <inheritdoc/>
        protected override string? ResolveDotNetExe() => "dummy-dotnet";

        /// <inheritdoc/>
        protected override bool RunToolProcess(string dotnetExe, IReadOnlyList<string> toolArgs)
        {
            CapturedToolArgs = toolArgs;
            var responseFileArg = toolArgs.FirstOrDefault(a => a.StartsWith('@'));
            if (responseFileArg is not null)
            {
                CapturedResponseFileLines = File.ReadAllLines(responseFileArg[1..]);
            }

            return true;
        }
    }

    /// <summary>
    ///     Subclass of <see cref="ApiMarkTask"/> that overrides <c>RunToolProcess</c> to throw an
    ///     <see cref="IOException"/> unrelated to response-file creation, simulating a failure
    ///     starting the child process or handling its redirected streams.
    /// </summary>
    private sealed class ThrowingRunToolProcessApiMarkTask : ApiMarkTask
    {
        /// <summary>Gets the response-file path observed by the overridden <c>RunToolProcess</c> call, if any.</summary>
        public string? ObservedResponseFilePath { get; private set; }

        /// <inheritdoc/>
        protected override string? ResolveDotNetExe() => "dummy-dotnet";

        /// <inheritdoc/>
        protected override bool RunToolProcess(string dotnetExe, IReadOnlyList<string> toolArgs)
        {
            ObservedResponseFilePath = toolArgs.FirstOrDefault(a => a.StartsWith('@'))?[1..];
            throw new IOException("simulated stream failure");
        }
    }

    /// <summary>
    ///     Subclass of <see cref="ApiMarkTask"/> that overrides <c>RunToolProcess</c> to simulate
    ///     a non-zero tool exit without spawning a real child process.
    /// </summary>
    /// <remarks>
    ///     This test helper exercises the exit-code error-surfacing path of
    ///     <see cref="ApiMarkTask.Execute"/> without requiring a real <c>ApiMark.Tool</c>
    ///     binary or a real dotnet executable to be present on the test host.
    /// </remarks>
    private sealed class FailingApiMarkTask : ApiMarkTask
    {
        /// <inheritdoc/>
        protected override string? ResolveDotNetExe() => "dummy-dotnet";

        /// <inheritdoc/>
        protected override bool RunToolProcess(string dotnetExe, IReadOnlyList<string> toolArgs)
        {
            // Simulate the exact error the real implementation logs on a non-zero exit
            Log.LogError("ApiMark.Tool exited with code 1.");
            return false;
        }
    }

    /// <summary>
    ///     Subclass of <see cref="ApiMarkTask"/> that overrides <c>ResolveDotNetExe</c> to
    ///     simulate an environment where the <c>dotnet</c> executable cannot be found.
    /// </summary>
    private sealed class NoDotNetApiMarkTask : ApiMarkTask
    {
        /// <inheritdoc/>
        protected override string? ResolveDotNetExe() => null;
    }

    /// <summary>
    ///     Validates the <c>{version}</c> token in external links resolves with the precedence
    ///     explicit <c>ApiMarkLinkVersion</c>, then <c>PackageVersion</c>, then <c>Version</c>.
    /// </summary>
    /// <param name="linkVersion">The explicit link version.</param>
    /// <param name="packageVersion">The evaluated PackageVersion.</param>
    /// <param name="version">The evaluated Version.</param>
    /// <param name="expected">The version expected in the generated argument.</param>
    [Theory]
    [InlineData(null, "1.2.3", null, "1.2.3")]
    [InlineData(null, null, "4.5.6", "4.5.6")]
    [InlineData(null, "1.2.3", "1.2.3", "1.2.3")]
    [InlineData(null, "1.2.3", "1.0.0", "1.2.3")]
    [InlineData("9.9.9", "1.2.3", "1.0.0", "9.9.9")]
    [InlineData(null, "", "4.5.6", "4.5.6")]
    public void ApiMarkTask_DotNet_ExternalLinks_VersionToken_UsesPackageVersionThenVersion(
        string? linkVersion,
        string? packageVersion,
        string? version,
        string expected)
    {
        // Arrange
        var task = new ApiMarkTask
        {
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/path/api.dll",
            ApiMarkXmlDocPath = "/some/path/api.xml",
            ApiMarkExternalLinks = "Lib.One=https://example.com/lib/{version}/api",
            ApiMarkLinkVersion = linkVersion,
            ApiMarkPackageVersion = packageVersion,
            ApiMarkProjectVersion = version,
        };

        // Act
        var args = task.BuildArguments("dotnet").ToList();

        // Assert
        Assert.Equal($"Lib.One=https://example.com/lib/{expected}/api", args[args.IndexOf("--external-link") + 1]);
    }

    /// <summary>Validates the <c>{version}</c> token is left unchanged when neither version property is set.</summary>
    [Fact]
    public void ApiMarkTask_DotNet_ExternalLinks_VersionToken_NeitherSet_LeavesTokenUnchanged()
    {
        // Arrange
        var task = new ApiMarkTask
        {
            ToolDllPath = "dummy.dll",
            ApiMarkAssemblyPath = "/some/path/api.dll",
            ApiMarkXmlDocPath = "/some/path/api.xml",
            ApiMarkExternalLinks = "Lib.One=https://example.com/lib/{version}/api",
        };

        // Act
        var args = task.BuildArguments("dotnet").ToList();

        // Assert
        Assert.Equal("Lib.One=https://example.com/lib/{version}/api", args[args.IndexOf("--external-link") + 1]);
    }

    /// <summary>Validates a warning is logged when PackageVersion and Version both exist and differ.</summary>
    [Fact]
    public void ApiMarkTask_LogVersionMismatchWarning_BothSetAndDifferent_LogsWarning()
    {
        // Arrange
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new ApiMarkTask
        {
            BuildEngine = buildEngine,
            ApiMarkExternalLinks = "Lib.One=https://example.com/lib/{version}/api",
            ApiMarkPackageVersion = "1.2.3",
            ApiMarkProjectVersion = "1.0.0",
        };

        // Act
        task.LogVersionMismatchWarning();

        // Assert
        buildEngine.Received(1).LogWarningEvent(Arg.Is<BuildWarningEventArgs>(
            a => a.Message!.Contains("PackageVersion", StringComparison.Ordinal)
                 && a.Message.Contains("1.2.3", StringComparison.Ordinal)
                 && a.Message.Contains("1.0.0", StringComparison.Ordinal)));
    }

    /// <summary>Validates no mismatch warning is logged when an explicit ApiMarkLinkVersion override is set.</summary>
    [Fact]
    public void ApiMarkTask_LogVersionMismatchWarning_LinkVersionOverride_LogsNothing()
    {
        // Arrange
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new ApiMarkTask
        {
            BuildEngine = buildEngine,
            ApiMarkExternalLinks = "Lib.One=https://example.com/lib/{version}/api",
            ApiMarkPackageVersion = "1.2.3",
            ApiMarkProjectVersion = "1.0.0",
            ApiMarkLinkVersion = "9.9.9",
        };

        // Act
        task.LogVersionMismatchWarning();

        // Assert
        buildEngine.DidNotReceive().LogWarningEvent(Arg.Any<BuildWarningEventArgs>());
    }

    /// <summary>Validates no warning is logged when the versions agree, only one is set, or no external links are configured.</summary>
    /// <param name="packageVersion">The evaluated PackageVersion.</param>
    /// <param name="version">The evaluated Version.</param>
    /// <param name="links">The external links.</param>
    [Theory]
    [InlineData("1.2.3", "1.2.3", "Lib=https://x/{version}")]
    [InlineData("1.2.3", null, "Lib=https://x/{version}")]
    [InlineData(null, "1.2.3", "Lib=https://x/{version}")]
    [InlineData(null, null, "Lib=https://x/{version}")]
    [InlineData("1.2.3", "1.0.0", null)]
    public void ApiMarkTask_LogVersionMismatchWarning_NoMismatch_LogsNothing(string? packageVersion, string? version, string? links)
    {
        // Arrange
        var buildEngine = Substitute.For<IBuildEngine>();
        var task = new ApiMarkTask
        {
            BuildEngine = buildEngine,
            ApiMarkExternalLinks = links,
            ApiMarkPackageVersion = packageVersion,
            ApiMarkProjectVersion = version,
        };

        // Act
        task.LogVersionMismatchWarning();

        // Assert
        buildEngine.DidNotReceive().LogWarningEvent(Arg.Any<BuildWarningEventArgs>());
    }

    /// <summary>
    ///     Subclass of <see cref="ApiMarkTask"/> whose simulated tool runs each write the same coded
    ///     warning line, as the tool does for every output item of a long inline description.
    /// </summary>
    private sealed class WarningApiMarkTask : ApiMarkTask
    {
        /// <summary>Gets the number of simulated tool runs.</summary>
        public int RunCount { get; private set; }

        /// <inheritdoc/>
        protected override string? ResolveDotNetExe() => "dummy-dotnet";

        /// <inheritdoc/>
        protected override bool RunToolProcess(string dotnetExe, IReadOnlyList<string> toolArgs)
        {
            RunCount++;
            LogToolOutputLine("Warning APIMARK001: The library description is 21 lines (300 characters) long.");
            return true;
        }
    }

    /// <summary>
    ///     Subclass of <see cref="ApiMarkTask"/> that overrides <c>ResolveDotNetExe</c> and
    ///     <c>RunToolProcess</c> to record how many times the tool process is spawned without
    ///     launching a real child process.
    /// </summary>
    private sealed class RecordingApiMarkTask : ApiMarkTask
    {
        /// <summary>Gets the number of times <c>RunToolProcess</c> has been called.</summary>
        public int RunToolProcessCallCount { get; private set; }

        /// <summary>Gets the argument list observed by the most recent <c>RunToolProcess</c> call.</summary>
        public IReadOnlyList<string>? LastToolArgs { get; private set; }

        /// <inheritdoc/>
        protected override string? ResolveDotNetExe() => "dummy-dotnet";

        /// <inheritdoc/>
        protected override bool RunToolProcess(string dotnetExe, IReadOnlyList<string> toolArgs)
        {
            RunToolProcessCallCount++;
            LastToolArgs = toolArgs;
            return true;
        }
    }
}
