namespace ApiMark.Fuzz.Targets;

/// <summary>
///     The signature of a fuzz target: one function that feeds one input to one real ApiMark code path.
/// </summary>
/// <remarks>
///     A target returns normally when the input was handled, including when ApiMark rejected the input with an
///     exception that the code path documents for such input. It throws when the input exposed a defect: any
///     exception that ApiMark does not document for the input, and any <see cref="FuzzCrashException"/> that an
///     oracle raises for a result that breaks the documented contract. A target is stateless between calls (it may
///     cache immutable fixed configuration) so that an input reproduces the same result in the replay mode, in the
///     libFuzzer mode, and in the replay tests.
/// </remarks>
/// <param name="data">The raw bytes of the input. Valid only for the duration of the call.</param>
internal delegate void FuzzTargetAction(ReadOnlySpan<byte> data);
