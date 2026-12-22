using System.Runtime.ExceptionServices;

namespace ApiMark.Fuzz.Targets;

/// <summary>
///     Replays one saved input through a fuzz target with a deadline, so that an input that hangs is reported
///     instead of blocking the replay.
/// </summary>
/// <remarks>
///     <para>
///         This is the single replay mechanism: the <c>replay</c> command of the harness and the corpus replay tests
///         both call <see cref="RunAll"/> with <see cref="DefaultDeadline"/>, so the behavior that the tests verify is
///         the behavior that a saved <c>timeout-*</c> artifact meets when it is replayed.
///     </para>
///     <para>
///         The target runs on a thread-pool thread, which is a background thread: a target that never returns keeps
///         its thread, but cannot keep the process alive. Only a time deadline is enforced here; memory exhaustion is
///         found by the scheduled libFuzzer runs, which cap the memory of the process.
///     </para>
/// </remarks>
internal static class SeedReplay
{
    /// <summary>
    ///     How long one input may take in a target before the replay reports a hang. An input is a few kilobytes and
    ///     a target handles it in milliseconds, so the deadline is generous (the fuzzer itself calls a hang after 30
    ///     seconds) and only a real hang, never a slow machine, reaches it.
    /// </summary>
    internal static readonly TimeSpan DefaultDeadline = TimeSpan.FromSeconds(30);

    /// <summary>
    ///     Runs one input through a target and gives up on it after a deadline.
    /// </summary>
    /// <remarks>
    ///     Any exception that escapes the target is the defect that is reported, except an exception that signals
    ///     resource exhaustion (see <see cref="IsResourceFatal"/>): that one is thrown again, because continuing
    ///     under memory or stack pressure would hide it.
    /// </remarks>
    /// <param name="action">The target.</param>
    /// <param name="path">The path of the input file.</param>
    /// <param name="deadline">How long the target may take.</param>
    /// <param name="includeStackTrace">
    ///     True to describe an exception with its type, message, and stack trace (for the command line); false for
    ///     its type and message only.
    /// </param>
    /// <returns>A description of the defect the input exposed, or null when the target handled it.</returns>
    internal static string? Run(FuzzTargetAction action, string path, TimeSpan deadline, bool includeStackTrace = false)
    {
        return RunCore(action, path, deadline, includeStackTrace).Failure;
    }

    /// <summary>
    ///     Replays a sequence of inputs through a target, and stops at the first input that hangs.
    /// </summary>
    /// <remarks>
    ///     Every input that exposes a defect is reported, so that all defects of a corpus are seen at once. A hang is
    ///     the exception: the work of the input that timed out cannot be cancelled in this process and keeps running,
    ///     so replaying more inputs would pile up blocked threads (and could hide the next hang behind the load). The
    ///     replay therefore ends at the first hang, and the report says so. Full isolation of a hanging input needs a
    ///     process of its own: replay it alone (<c>replay {target} {file}</c>, a new process per input), or let
    ///     libFuzzer's <c>-timeout</c> end it in the fuzzing loop.
    /// </remarks>
    /// <param name="action">The target.</param>
    /// <param name="paths">The paths of the input files, in the order to replay them.</param>
    /// <param name="deadline">How long the target may take for one input.</param>
    /// <param name="includeStackTrace">True to describe an exception with its stack trace.</param>
    /// <returns>The number of inputs replayed, the defects found, and whether a hang ended the replay.</returns>
    internal static SeedReplayReport RunAll(
        FuzzTargetAction action,
        IEnumerable<string> paths,
        TimeSpan deadline,
        bool includeStackTrace = false)
    {
        var replayed = 0;
        var failures = new List<(string Path, string Failure)>();
        foreach (var path in paths)
        {
            replayed++;
            var outcome = RunCore(action, path, deadline, includeStackTrace);
            if (outcome.Failure == null)
            {
                continue;
            }

            failures.Add((path, outcome.Failure));
            if (outcome.Hung)
            {
                return new SeedReplayReport(replayed, failures, StoppedOnHang: true);
            }
        }

        return new SeedReplayReport(replayed, failures, StoppedOnHang: false);
    }

    /// <summary>
    ///     Tells whether an exception signals that the process ran out of a resource, after which no result can be
    ///     trusted.
    /// </summary>
    /// <param name="exception">The exception that escaped a target.</param>
    /// <returns>True for an out-of-memory condition and for an exhausted execution stack.</returns>
    private static bool IsResourceFatal(Exception exception) =>
        exception is OutOfMemoryException or InsufficientExecutionStackException;

    /// <summary>
    ///     Runs one input and says whether the failure, if any, was a hang.
    /// </summary>
    /// <param name="action">The target.</param>
    /// <param name="path">The path of the input file.</param>
    /// <param name="deadline">How long the target may take.</param>
    /// <param name="includeStackTrace">True to describe an exception with its stack trace.</param>
    /// <returns>The failure description (null when the target handled the input) and the hang flag.</returns>
    private static (string? Failure, bool Hung) RunCore(
        FuzzTargetAction action,
        string path,
        TimeSpan deadline,
        bool includeStackTrace)
    {
        var name = Path.GetFileName(path);
        var data = File.ReadAllBytes(path);
        var task = Task.Run(() => action(data));
        try
        {
            return task.Wait(deadline)
                ? (null, false)
                : ($"{name}: did not finish within {deadline.TotalSeconds:0.###} seconds (a hang)", true);
        }
        // Every exception that escapes a target is a finding, and the task wraps it in an AggregateException, whose
        // base exception is the one the target threw
        catch (AggregateException ex)
        {
            var inner = ex.GetBaseException();

            // Resource exhaustion ends the replay with the original exception
            if (IsResourceFatal(inner))
            {
                ExceptionDispatchInfo.Capture(inner).Throw();
            }

            return (includeStackTrace
                ? $"{name}: {inner}"
                : $"{name}: {inner.GetType().Name}: {inner.Message}", false);
        }
    }
}

/// <summary>
///     The outcome of replaying a sequence of inputs.
/// </summary>
/// <param name="Replayed">How many inputs were replayed, including a final input that hung.</param>
/// <param name="Failures">The path and description of every input that exposed a defect.</param>
/// <param name="StoppedOnHang">True when an input hung and the remaining inputs were not replayed.</param>
internal sealed record SeedReplayReport(
    int Replayed,
    IReadOnlyList<(string Path, string Failure)> Failures,
    bool StoppedOnHang);
