// cspell:ignore listint
using ApiMark.Core;
using Xunit;

namespace ApiMark.Core.Tests;

/// <summary>Verifies <see cref="HeadingAnchorTable"/> allocates page ids the way GitHub numbers repeated heading ids.</summary>
public class HeadingAnchorTableTests
{
    /// <summary>Validates that a repeated base id keeps its first occurrence and numbers each repeat.</summary>
    [Fact]
    public void HeadingAnchorTable_Register_RepeatedBase_AppendsCounter()
    {
        // Arrange
        var table = new HeadingAnchorTable();

        // Act
        var ids = new[] { table.Register("get"), table.Register("get"), table.Register("get") };

        // Assert
        Assert.Equal(["get", "get-1", "get-2"], ids);
    }

    /// <summary>
    ///     Validates that an id generated for a repeat and later taken by a base id of its own is
    ///     skipped: <c>a</c>, <c>a-1</c>, <c>a</c> gives <c>a</c>, <c>a-1</c>, <c>a-2</c>, and a
    ///     base id equal to an earlier generated id is numbered past it.
    /// </summary>
    [Fact]
    public void HeadingAnchorTable_Register_GeneratedIdTakenLater_SkipsIt()
    {
        // Arrange
        var table = new HeadingAnchorTable();

        // Act
        var ids = new[] { table.Register("a"), table.Register("a-1"), table.Register("a"), table.Register("b"), table.Register("b"), table.Register("b-1") };

        // Assert
        Assert.Equal(["a", "a-1", "a-2", "b", "b-1", "b-1-1"], ids);
    }

    /// <summary>Validates that an empty base id is returned unchanged and takes no part in the numbering.</summary>
    [Fact]
    public void HeadingAnchorTable_Register_EmptyBase_NotRecorded()
    {
        // Arrange
        var table = new HeadingAnchorTable();

        // Act
        var first = table.Register(string.Empty);
        var second = table.Register(string.Empty);

        // Assert
        Assert.Equal(string.Empty, first);
        Assert.Equal(string.Empty, second);
    }

    /// <summary>
    ///     Validates that a heading is registered by the id of its Markdown text: backslash escapes are
    ///     dropped and underscores kept, so an escaped heading takes the id of its raw text, and a
    ///     repeat of it is numbered.
    /// </summary>
    [Fact]
    public void HeadingAnchorTable_RegisterHeading_EscapedText_DropsBackslashesKeepsUnderscores()
    {
        // Arrange
        var table = new HeadingAnchorTable();

        // Act
        var first = table.RegisterHeading(@"\_\_Reset\_\_(List\<int\>)");
        var second = table.RegisterHeading("__Reset__(List<int>)");

        // Assert
        Assert.Equal("__reset__listint", first);
        Assert.Equal("__reset__listint-1", second);
    }

    /// <summary>Validates that null arguments are rejected.</summary>
    [Fact]
    public void HeadingAnchorTable_Register_Null_ThrowsArgumentNullException()
    {
        // Arrange
        var table = new HeadingAnchorTable();

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => table.Register(null!));
        Assert.Throws<ArgumentNullException>(() => table.RegisterHeading(null!));
    }
}
