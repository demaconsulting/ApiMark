namespace ApiMark.Fuzz.Targets;

/// <summary>
///     Reports that a fuzz input exposed a defect in ApiMark even though no exception escaped the code under test.
/// </summary>
/// <remarks>
///     A target's oracle throws it when the result of the code under test is inconsistent with its documented
///     contract, for example when pruning lost a property that it must keep. The fuzzer and the replay treat it like
///     any other exception that escapes a target: as a defect, saved as a crash artifact.
/// </remarks>
public sealed class FuzzCrashException : Exception
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="FuzzCrashException"/> class.
    /// </summary>
    /// <param name="message">The description of the defect: which property of the contract the result broke.</param>
    public FuzzCrashException(string message)
        : base(message)
    {
    }
}
