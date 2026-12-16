using ApiMark.Core;
using Xunit;

namespace ApiMark.Core.Tests;

/// <summary>
///     Verifies the <see cref="EmitConfig"/> value object, confirming that default
///     property values are correct and that validation rejects out-of-range inputs.
/// </summary>
public sealed class EmitConfigTests
{
    /// <summary>
    ///     Verifies that setting <see cref="EmitConfig.HeadingDepth"/> to zero throws
    ///     <see cref="ArgumentOutOfRangeException"/> because zero is below the minimum
    ///     valid depth of 1.
    /// </summary>
    [Fact]
    public void EmitConfig_HeadingDepth_BelowMinimum_ThrowsArgumentOutOfRangeException()
    {
        // Arrange / Act / Assert: depth 0 is below the valid range and must be rejected
        Assert.Throws<ArgumentOutOfRangeException>(() => new EmitConfig { HeadingDepth = 0 });
    }

    /// <summary>
    ///     Verifies that setting <see cref="EmitConfig.HeadingDepth"/> to 7 throws
    ///     <see cref="ArgumentOutOfRangeException"/> because 7 is above the maximum valid
    ///     depth of 6 (the highest ATX heading level supported by Markdown).
    /// </summary>
    [Fact]
    public void EmitConfig_HeadingDepth_AboveMaximum_ThrowsArgumentOutOfRangeException()
    {
        // Arrange / Act / Assert: depth 7 is above the valid range and must be rejected
        Assert.Throws<ArgumentOutOfRangeException>(() => new EmitConfig { HeadingDepth = 7 });
    }

    /// <summary>
    ///     Verifies that setting <see cref="EmitConfig.HeadingDepth"/> to 4 succeeds
    ///     because 4 is within the widened valid range of 1–6.
    /// </summary>
    [Fact]
    public void EmitConfig_HeadingDepth_ValueFour_SetsCorrectly()
    {
        // Arrange / Act: construct EmitConfig with a heading depth of 4 — valid in the 1–6 range
        var config = new EmitConfig { HeadingDepth = 4 };

        // Assert: the property must reflect the supplied value
        Assert.Equal(4, config.HeadingDepth);
    }

    /// <summary>
    ///     Verifies that setting <see cref="EmitConfig.HeadingDepth"/> to 2 succeeds
    ///     and the property reflects the supplied value.
    /// </summary>
    [Fact]
    public void EmitConfig_HeadingDepth_ValidNonDefault_SetsCorrectly()
    {
        // Arrange / Act: construct EmitConfig with a non-default HeadingDepth
        var config = new EmitConfig { HeadingDepth = 2 };

        // Assert: the property must reflect the supplied value
        Assert.Equal(2, config.HeadingDepth);
    }

    /// <summary>
    ///     Verifies that <see cref="EmitConfig.Format"/> defaults to
    ///     <see cref="OutputFormat.GradualDisclosure"/> when no explicit value is supplied.
    /// </summary>
    [Fact]
    public void EmitConfig_DefaultFormat_IsGradualDisclosure()
    {
        // Arrange / Act: construct EmitConfig with no explicit Format
        var config = new EmitConfig();

        // Assert: the default format must be GradualDisclosure
        Assert.Equal(OutputFormat.GradualDisclosure, config.Format);
    }

    /// <summary>
    ///     Verifies that <see cref="EmitConfig.HeadingDepth"/> defaults to <c>1</c>
    ///     when no explicit value is supplied.
    /// </summary>
    [Fact]
    public void EmitConfig_DefaultHeadingDepth_IsOne()
    {
        // Arrange / Act: construct EmitConfig with no explicit HeadingDepth
        var config = new EmitConfig();

        // Assert: the default heading depth must be 1
        Assert.Equal(1, config.HeadingDepth);
    }

    /// <summary>
    ///     Verifies that <see cref="EmitConfig.Title"/> defaults to <see langword="null"/>, which
    ///     keeps the default top heading text.
    /// </summary>
    [Fact]
    public void EmitConfig_DefaultTitle_IsNull()
    {
        // Arrange / Act: construct EmitConfig with no explicit Title
        var config = new EmitConfig();

        // Assert: no title override by default
        Assert.Null(config.Title);
    }

    /// <summary>Verifies that a non-blank <see cref="EmitConfig.Title"/> is stored as given.</summary>
    [Fact]
    public void EmitConfig_Title_ValidText_SetsCorrectly()
    {
        // Arrange / Act: construct EmitConfig with a custom title
        var config = new EmitConfig { Title = "Probe Reference" };

        // Assert: the property must reflect the supplied value
        Assert.Equal("Probe Reference", config.Title);
    }

    /// <summary>
    ///     Verifies that an empty or white-space <see cref="EmitConfig.Title"/> throws
    ///     <see cref="ArgumentException"/>, because a heading needs visible text.
    /// </summary>
    /// <param name="title">The blank title.</param>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmitConfig_Title_Blank_ThrowsArgumentException(string title)
    {
        // Arrange / Act / Assert: a blank title must be rejected
        Assert.Throws<ArgumentException>(() => new EmitConfig { Title = title });
    }

    /// <summary>Verifies that <see cref="EmitConfig.OmitTitle"/> defaults to <see langword="false"/>.</summary>
    [Fact]
    public void EmitConfig_DefaultOmitTitle_IsFalse()
    {
        // Arrange / Act: construct EmitConfig with no explicit OmitTitle
        var config = new EmitConfig();

        // Assert: the top heading is written by default
        Assert.False(config.OmitTitle);
    }

    /// <summary>Verifies that <see cref="EmitConfig.OmitTitle"/> can be set.</summary>
    [Fact]
    public void EmitConfig_OmitTitle_SetTrue_IsTrue()
    {
        // Arrange / Act: construct EmitConfig with OmitTitle set
        var config = new EmitConfig { OmitTitle = true };

        // Assert: the property must reflect the supplied value
        Assert.True(config.OmitTitle);
    }

    /// <summary>Verifies that <see cref="EmitConfig.CompactMembers"/> defaults to <see langword="false"/>.</summary>
    [Fact]
    public void EmitConfig_DefaultCompactMembers_IsFalse()
    {
        // Arrange / Act: construct EmitConfig with no explicit CompactMembers
        var config = new EmitConfig();

        // Assert: members are headings by default
        Assert.False(config.CompactMembers);
    }

    /// <summary>Verifies that <see cref="EmitConfig.CompactMembers"/> can be set.</summary>
    [Fact]
    public void EmitConfig_CompactMembers_SetTrue_IsTrue()
    {
        // Arrange / Act: construct EmitConfig with CompactMembers set
        var config = new EmitConfig { CompactMembers = true };

        // Assert: the property must reflect the supplied value
        Assert.True(config.CompactMembers);
    }
}
