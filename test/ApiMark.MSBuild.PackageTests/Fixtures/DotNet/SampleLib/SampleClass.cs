namespace SampleLib;

/// <summary>A sample class used as a fixture for ApiMark.MSBuild package integration tests.</summary>
public class SampleClass
{
    /// <summary>Gets the name of this sample instance.</summary>
    public string Name { get; } = "sample";

    /// <summary>
    ///     Gets a value visible only to derived classes. Package integration tests look for this member
    ///     in the generated output to observe which visibility level reached ApiMark.Tool.
    /// </summary>
    protected string ProtectedSentinelValue { get; } = "protected";
}
