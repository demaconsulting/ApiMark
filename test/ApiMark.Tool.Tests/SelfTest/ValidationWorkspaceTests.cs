using DemaConsulting.FileScope;
using Xunit;

namespace ApiMark.Tool.Tests.SelfTest;

/// <summary>
///     Tests of the scratch workspace that <see cref="ApiMark.Tool.SelfTest.Validation"/> runs each
///     self-test in: a FileScope <see cref="ScratchDirectory"/>, wrapped by the private
///     <c>TemporaryDirectory</c> helper of the validation.
/// </summary>
/// <remarks>
///     The helper is private, so the workspace is created here the same way it creates it, with the
///     same prefix, and its cleanup is checked against a link that a self-test could leave behind.
/// </remarks>
public sealed class ValidationWorkspaceTests
{
    /// <summary>
    ///     Validates that disposing a validation workspace removes the folder with everything in it,
    ///     and that a folder link left inside it is removed as the link: the folder it points to, and
    ///     the file in that folder, are left alone. A junction is used on Windows and a symbolic link
    ///     elsewhere; the test is skipped where the machine cannot create one, unless the run requires
    ///     links, and when <c>DEMA_KEEP_TEMP</c> asks to keep scratch folders.
    /// </summary>
    [Fact]
    public void ValidationWorkspace_Dispose_LinkInside_RemovesFolderAndKeepsLinkTarget()
    {
        // Arrange: the scratch folder of this test holds the folder that the link points to
        if (Environment.GetEnvironmentVariable("DEMA_KEEP_TEMP") == "1")
        {
            Assert.Skip("DEMA_KEEP_TEMP=1 keeps scratch folders on disposal.");
        }

        using var outside = ScratchDirectory.Create("ApiMarkWorkspaceTarget_");
        var kind = OperatingSystem.IsWindows() ? LinkKind.Junction : LinkKind.SymbolicLinkFolder;
        try
        {
            outside.RequireLink(kind);
        }
        catch (LinkUnavailableException ex)
        {
            Assert.Skip(ex.Message);
        }

        var keptFile = outside.WriteText("target/keep.txt", "keep");
        Assert.True(outside.TryCreateLink(kind, "staging/link", "target", out var stagedLink, out var reason), reason);

        // Arrange: a validation workspace with that link inside it; the link is moved in as a name,
        // because a scratch folder creates links only to its own content. The using declaration only
        // guards an early failure; disposing twice is harmless
        using var workspace = ScratchDirectory.Create("apimark_validation_");
        var workspacePath = workspace.Path;
        var linkInWorkspace = workspace.PathOf("out/link");
        workspace.CreateFolder("out");
        workspace.WriteText("out/api.md", "# page\n");
        Directory.Move(stagedLink, linkInWorkspace);

        // Act: dispose the workspace, as the validation does after each self-test
        workspace.Dispose();

        // Assert: the workspace is gone, and the link target and its file are untouched
        Assert.False(Directory.Exists(workspacePath), "The workspace must be removed on disposal.");
        Assert.True(File.Exists(keptFile), "The file behind the link must be left alone.");
        Assert.Equal("keep", File.ReadAllText(keptFile));
    }
}
