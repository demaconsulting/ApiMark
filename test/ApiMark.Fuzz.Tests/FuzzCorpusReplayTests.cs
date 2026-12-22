using ApiMark.Fuzz.Targets;
using Xunit;

namespace ApiMark.Fuzz.Tests;

/// <summary>
///     Replays the committed seed corpora of the fuzz harness through its targets on every test run.
/// </summary>
/// <remarks>
///     <para>
///         The fuzz harness (<c>fuzz/ApiMark.Fuzz</c>) drives each target, a real ApiMark code path, with inputs that
///         SharpFuzz instruments and libFuzzer mutates. This class compiles the same target source files into the
///         test assembly and runs every committed input once, so a defect that the fuzzer once found (kept as a
///         <c>regression-*.seed</c> file) cannot return unnoticed, and the targets themselves cannot silently rot.
///         Nothing here depends on SharpFuzz, libFuzzer, the network, or the clock.
///     </para>
///     <para>
///         These tests are also the evidence of the SharpFuzz and libFuzzer requirements: a seed is exactly the kind
///         of file that libFuzzer saves for a crashing, hanging, or memory-hungry input, and replaying it exercises
///         the code that the instrumentation makes visible to the fuzzer. An empty or missing corpus fails, so a
///         target without inputs is never a silent pass.
///     </para>
/// </remarks>
public class FuzzCorpusReplayTests
{
    /// <summary>
    ///     Gets the name of every registered target, one test case each, so that a new target's corpus is replayed
    ///     without a new test.
    /// </summary>
    public static TheoryData<string> TargetNames => [.. FuzzTargets.Names];

    /// <summary>
    ///     Verifies that every input of a target's corpus is handled by that target, for every registered target; a
    ///     target whose corpus folder is missing or empty fails.
    /// </summary>
    /// <param name="target">The name of the target.</param>
    [Theory]
    [MemberData(nameof(TargetNames))]
    public void FuzzCorpus_Replay_EveryTarget_EveryInputIsHandled(string target) => ReplayCorpus(target);

    /// <summary>
    ///     Verifies that every target has at least one seed, so that no target is replayed over nothing.
    /// </summary>
    [Fact]
    public void FuzzCorpus_Seeds_EveryTarget_HasAtLeastOneSeed()
    {
        // Arrange - the targets without a seed
        var withoutSeed = FuzzTargets.Names.Where(name => Seeds(name).Count == 0).ToList();

        // Assert
        Assert.True(withoutSeed.Count == 0, $"Targets without a seed: {string.Join(", ", withoutSeed)}");
    }

    /// <summary>
    ///     Verifies that every corpus folder belongs to a registered target and every target has a corpus folder, so
    ///     a renamed target cannot silently leave its seeds out of the replay.
    /// </summary>
    [Fact]
    public void FuzzCorpus_Registry_EveryTarget_IsRegistered()
    {
        // Arrange - the corpus folders that exist next to the tests
        var corpusRoot = Path.Join(AppContext.BaseDirectory, "Fuzz", "Corpus");
        var folders = Directory.Exists(corpusRoot)
            ? Directory.GetDirectories(corpusRoot).Select(folder => Path.GetFileName(folder)).Order(StringComparer.Ordinal).ToList()
            : [];

        // Assert - the registry and the corpus folders name the same targets, and the registry is not empty
        Assert.NotEmpty(FuzzTargets.Names);
        Assert.Equal(FuzzTargets.Names, folders);
    }

    /// <summary>
    ///     Verifies that the replay deadline reports a target that never returns as a failure that names the input,
    ///     and that a target that returns in time, or throws, is reported by its own outcome.
    /// </summary>
    [Fact]
    public void FuzzCorpus_SeedReplay_HangingTarget_ReportsFailureNamingSeed()
    {
        // Arrange - an input file, a target that blocks until released, a quick target, and a throwing target
        using var inputs = new InputFiles(1);
        using var release = new ManualResetEventSlim(false);
        var input = inputs.Paths[0];
        FuzzTargetAction hanging = _ => release.Wait();
        FuzzTargetAction quick = _ => { };
        FuzzTargetAction throwing = _ => throw new InvalidOperationException("boom");

        try
        {
            // Act
            var hangResult = SeedReplay.Run(hanging, input, TimeSpan.FromMilliseconds(200));
            var quickResult = SeedReplay.Run(quick, input, SeedReplay.DefaultDeadline);
            var throwResult = SeedReplay.Run(throwing, input, SeedReplay.DefaultDeadline);

            // Assert - the hang names the input and the deadline; the other two behave as without a deadline
            Assert.NotNull(hangResult);
            Assert.StartsWith(Path.GetFileName(input), hangResult, StringComparison.Ordinal);
            Assert.Contains("did not finish within 0.2 seconds (a hang)", hangResult, StringComparison.Ordinal);
            Assert.Null(quickResult);
            Assert.Equal($"{Path.GetFileName(input)}: InvalidOperationException: boom", throwResult);
        }
        finally
        {
            // Let the blocked thread finish; it is a background thread, so it could not hold the process either way
            release.Set();
        }
    }

    /// <summary>
    ///     Verifies that replaying several inputs reports every defect, but ends at the first hang, so that the stuck
    ///     work of a hung input (which cannot be cancelled) is never joined by the work of later inputs.
    /// </summary>
    [Fact]
    public void FuzzCorpus_SeedReplay_RunAll_HangEndsReplay()
    {
        // Arrange - three inputs; the target throws for the first, blocks for the second, and would run the third
        using var inputs = new InputFiles(3);
        using var release = new ManualResetEventSlim(false);
        var calls = 0;
        FuzzTargetAction target = _ =>
        {
            var call = Interlocked.Increment(ref calls);
            if (call == 1)
            {
                throw new InvalidOperationException("boom");
            }

            release.Wait();
        };

        try
        {
            // Act
            var report = SeedReplay.RunAll(target, inputs.Paths, TimeSpan.FromMilliseconds(200));

            // Assert - the throw and the hang are reported, the third input was never started
            Assert.True(report.StoppedOnHang);
            Assert.Equal(2, report.Replayed);
            Assert.Equal(2, calls);
            Assert.Equal(2, report.Failures.Count);
            Assert.Equal(inputs.Paths[0], report.Failures[0].Path);
            Assert.Contains("InvalidOperationException: boom", report.Failures[0].Failure, StringComparison.Ordinal);
            Assert.Equal(inputs.Paths[1], report.Failures[1].Path);
            Assert.Contains("(a hang)", report.Failures[1].Failure, StringComparison.Ordinal);
        }
        finally
        {
            // Let the blocked thread finish
            release.Set();
        }
    }

    /// <summary>
    ///     Verifies that replaying several inputs that all return or throw replays every one of them.
    /// </summary>
    [Fact]
    public void FuzzCorpus_SeedReplay_RunAll_NoHang_ReplaysEveryInput()
    {
        // Arrange - every input throws
        using var inputs = new InputFiles(3);
        FuzzTargetAction target = _ => throw new InvalidOperationException("boom");

        // Act
        var report = SeedReplay.RunAll(target, inputs.Paths, SeedReplay.DefaultDeadline);

        // Assert - all inputs were replayed and all failures reported
        Assert.False(report.StoppedOnHang);
        Assert.Equal(inputs.Paths.Count, report.Replayed);
        Assert.Equal(inputs.Paths.Count, report.Failures.Count);
    }

    /// <summary>
    ///     Verifies that the replay describes an exception with its stack trace when asked, as the command line does.
    /// </summary>
    [Fact]
    public void FuzzCorpus_SeedReplay_IncludeStackTrace_DescribesExceptionWithStack()
    {
        // Arrange
        using var inputs = new InputFiles(1);
        var input = inputs.Paths[0];
        FuzzTargetAction throwing = _ => throw new InvalidOperationException("boom");

        // Act
        var result = SeedReplay.Run(throwing, input, SeedReplay.DefaultDeadline, includeStackTrace: true);

        // Assert - the type, the message, and a stack frame are present
        Assert.NotNull(result);
        Assert.StartsWith(Path.GetFileName(input), result, StringComparison.Ordinal);
        Assert.Contains("InvalidOperationException: boom", result, StringComparison.Ordinal);
        Assert.Contains("   at ", result, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Verifies that the replay throws an exception that signals resource exhaustion again, instead of
    ///     reporting it as the failure of one input.
    /// </summary>
    [Fact]
    public void FuzzCorpus_SeedReplay_ResourceFatalException_IsRethrown()
    {
        // Arrange
        using var inputs = new InputFiles(1);
        FuzzTargetAction exhausting = _ => throw new OutOfMemoryException("exhausted");

        // Act and Assert - the original exception type reaches the caller
        var exception = Assert.Throws<OutOfMemoryException>(() => SeedReplay.Run(exhausting, inputs.Paths[0], SeedReplay.DefaultDeadline));
        Assert.Equal("exhausted", exception.Message);
    }

    /// <summary>
    ///     Replays every seed of a target and fails with the name of each seed that exposed a defect.
    /// </summary>
    /// <param name="target">The name of the target.</param>
    private static void ReplayCorpus(string target)
    {
        // Arrange - a missing or empty corpus would replay nothing and pass vacuously
        var seeds = Seeds(target);
        Assert.True(seeds.Count > 0, $"Target '{target}' has no seed in its corpus folder (Fuzz/Corpus/{target}).");
        var action = FuzzTargets.Get(target);

        // Act - every seed is replayed so that all defects are reported at once; the first hang ends the replay,
        // because its stuck work cannot be cancelled in this process
        var report = SeedReplay.RunAll(action, seeds, SeedReplay.DefaultDeadline);

        // Assert
        var stopped = report.StoppedOnHang ? $"{Environment.NewLine}The replay stopped at the first hang." : string.Empty;
        Assert.True(
            report.Failures.Count == 0,
            $"Seeds of target '{target}' that exposed a defect:{Environment.NewLine}" +
            $"{string.Join(Environment.NewLine, report.Failures.Select(entry => entry.Failure))}{stopped}");
    }

    /// <summary>
    ///     Gets the seed files of a target, in ordinal order.
    /// </summary>
    /// <param name="target">The name of the target.</param>
    /// <returns>The paths of the seed files; empty when the corpus folder does not exist.</returns>
    private static List<string> Seeds(string target)
    {
        var folder = Path.Join(AppContext.BaseDirectory, "Fuzz", "Corpus", target);
        return Directory.Exists(folder)
            ? [.. Directory.EnumerateFiles(folder, "*.seed").Order(StringComparer.Ordinal)]
            : [];
    }

    /// <summary>
    ///     Small input files in a temporary folder of their own, deleted on disposal, for the tests of the replay
    ///     mechanism, which must not depend on the committed corpus.
    /// </summary>
    private sealed class InputFiles : IDisposable
    {
        /// <summary>The temporary folder that holds the files.</summary>
        private readonly DirectoryInfo _folder;

        /// <summary>
        ///     Initializes a new instance of the <see cref="InputFiles"/> class.
        /// </summary>
        /// <param name="count">The number of files to create, named <c>input-0.seed</c> and onward.</param>
        public InputFiles(int count)
        {
            _folder = Directory.CreateTempSubdirectory("apimark-fuzz-tests-");
            Paths = [.. Enumerable.Range(0, count).Select(index => Path.Join(_folder.FullName, $"input-{index}.seed"))];
            foreach (var path in Paths)
            {
                File.WriteAllText(path, "{}");
            }
        }

        /// <summary>Gets the paths of the files, in creation order.</summary>
        public List<string> Paths { get; }

        /// <inheritdoc/>
        public void Dispose() => _folder.Delete(recursive: true);
    }
}
