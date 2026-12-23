using ApiMark.Fuzz.Seeds;
using ApiMark.Fuzz.Targets;
using SharpFuzz;

namespace ApiMark.Fuzz;

/// <summary>
///     Entry point of the fuzz harness. It only selects a mode; the target code is in the <c>Targets</c> folder.
/// </summary>
/// <remarks>
///     <para>
///         Modes: <c>list</c> prints the target names; <c>replay {target} {file-or-folder}...</c> runs every input
///         once, with no fuzzer and with a deadline of 30 seconds per input (an input that does not finish is
///         reported as a hang, and the first hang ends the replay), and exits 1 when any input exposes a defect;
///         <c>fuzz {target}</c> (or no command with the <c>APIMARK_FUZZ_TARGET</c> environment variable set) runs
///         the libFuzzer loop, in which the instrumented code reports its coverage to the fuzzer;
///         <c>seed {folder}</c> regenerates the seed corpora with clang.
///     </para>
///     <para>
///         This assembly must never be instrumented: the instrumentation of the assembly that holds the libFuzzer
///         loop crashes the process at start-up. Only the libraries under test are instrumented.
///     </para>
/// </remarks>
internal static class Program
{
    /// <summary>The environment variable that selects the target in the libFuzzer mode.</summary>
    private const string TargetVariable = "APIMARK_FUZZ_TARGET";

    /// <summary>
    ///     Runs the harness.
    /// </summary>
    /// <param name="args">The command-line arguments.</param>
    /// <returns>0 on success; 1 when an input exposed a defect or seeding failed; 2 for a usage error.</returns>
    internal static int Main(string[] args)
    {
        return SelectCommand(args) switch
        {
            "list" => List(),
            "replay" => Replay(args),
            "fuzz" => Fuzz(args.Length > 1 ? args[1] : Environment.GetEnvironmentVariable(TargetVariable)),
            "seed" => Seed(args),
            _ => Usage()
        };
    }

    /// <summary>
    ///     Selects the command: the first argument, or <c>fuzz</c> when no argument is given and the target is selected
    ///     by the environment, which is how the libFuzzer driver starts the process.
    /// </summary>
    /// <param name="args">The command-line arguments.</param>
    /// <returns>The name of the command.</returns>
    private static string SelectCommand(string[] args)
    {
        if (args.Length > 0)
        {
            return args[0];
        }

        return Environment.GetEnvironmentVariable(TargetVariable) != null ? "fuzz" : "help";
    }

    /// <summary>
    ///     Prints the usage text.
    /// </summary>
    /// <returns>The exit code 2.</returns>
    private static int Usage()
    {
        Console.Error.WriteLine(
            """
            Usage: ApiMark.Fuzz <command>
              list                              Print the fuzz target names.
              replay <target> <path>...         Run every file (or every file under a folder) once, 30 seconds at most each; exit 1 on a defect or hang.
              fuzz <target>                     Run the libFuzzer loop (or set APIMARK_FUZZ_TARGET and give no command).
              seed <folder> [--clang <path>] [--fixtures <folder>] [--vhdl-fixtures <folder>]
                                                Regenerate the seed corpora under <folder>/<target>/ with clang
                                                (default: APIMARK_CLANG_PATH, else clang on the PATH) and the
                                                C++ and VHDL fixtures of the tests (default: found next to ApiMark.slnx).
            Use fuzz/run-fuzz.ps1 for the complete workflow (build, instrument, fuzz, replay).
            """);
        return 2;
    }

    /// <summary>
    ///     Prints the target names, one per line.
    /// </summary>
    /// <returns>The exit code 0.</returns>
    private static int List()
    {
        foreach (var name in FuzzTargets.Names)
        {
            Console.WriteLine(name);
        }

        return 0;
    }

    /// <summary>
    ///     Runs every input once through a target, with no fuzzer.
    /// </summary>
    /// <param name="args">The command-line arguments: <c>replay {target} {path}...</c>.</param>
    /// <returns>0 when every input was handled; 1 when an input exposed a defect or there was no input; 2 for a usage error.</returns>
    private static int Replay(string[] args)
    {
        if (args.Length < 3 || !FuzzTargets.IsRegistered(args[1]))
        {
            return Usage();
        }

        var target = FuzzTargets.Get(args[1]);
        var inputs = args.Skip(2).SelectMany(ExpandInputs).ToList();

        // A replay that ran nothing would pass vacuously, so it is an error
        if (inputs.Count == 0)
        {
            Console.Error.WriteLine($"No input found for target '{args[1]}'.");
            return 1;
        }

        // Every input is replayed so that all defects are reported, not only the first; a hang is the exception,
        // because its stuck work cannot be cancelled in this process, so the replay ends there
        var report = SeedReplay.RunAll(target, inputs, SeedReplay.DefaultDeadline, includeStackTrace: true);
        foreach (var (path, failure) in report.Failures)
        {
            Console.Error.WriteLine($"FAIL {path}{Environment.NewLine}{failure}");
        }

        Console.WriteLine(
            $"Replayed {report.Replayed} of {inputs.Count} input(s) of target '{args[1]}': {report.Failures.Count} failure(s).");
        if (report.StoppedOnHang)
        {
            Console.Error.WriteLine(
                "The replay stopped at the first hang: the stuck input cannot be cancelled in this process. " +
                "Replay the remaining inputs in a new process (one file per run).");
        }

        return report.Failures.Count == 0 ? 0 : 1;
    }

    /// <summary>
    ///     Expands a path that names a file or a folder into the files to replay.
    /// </summary>
    /// <param name="path">A file, or a folder whose files (recursively) are replayed in ordinal order.</param>
    /// <returns>The file paths; none when the path does not exist.</returns>
    private static IEnumerable<string> ExpandInputs(string path)
    {
        if (Directory.Exists(path))
        {
            return Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal);
        }

        return File.Exists(path) ? [path] : [];
    }

    /// <summary>
    ///     Runs the libFuzzer loop for a target; returns only when the fuzzer stops the process normally.
    /// </summary>
    /// <param name="name">The name of the target.</param>
    /// <returns>The exit code 0, or 2 for a usage error.</returns>
    private static int Fuzz(string? name)
    {
        if (name == null || !FuzzTargets.IsRegistered(name))
        {
            return Usage();
        }

        // An exception that escapes the action ends the process, which is how libFuzzer detects a crash
        var target = FuzzTargets.Get(name);
        Fuzzer.LibFuzzer.Run((ReadOnlySpan<byte> span) => target(span));
        return 0;
    }

    /// <summary>
    ///     Regenerates the seed corpora.
    /// </summary>
    /// <param name="args">
    ///     The command-line arguments: <c>seed {folder} [--clang {path}] [--fixtures {folder}] [--vhdl-fixtures {folder}]</c>.
    /// </param>
    /// <returns>The exit code 0; 1 when clang failed; 2 for a usage error.</returns>
    private static int Seed(string[] args)
    {
        if (args.Length < 2 || args.Length % 2 != 0)
        {
            return Usage();
        }

        // Read the optional settings, which come in name and value pairs after the folder
        string? clang = null;
        string? fixtures = null;
        string? vhdlFixtures = null;
        for (var index = 2; index < args.Length; index += 2)
        {
            switch (args[index])
            {
                case "--clang":
                    clang = args[index + 1];
                    break;
                case "--fixtures":
                    fixtures = args[index + 1];
                    break;
                case "--vhdl-fixtures":
                    vhdlFixtures = args[index + 1];
                    break;
                default:
                    return Usage();
            }
        }

        try
        {
            var count = SeedGenerator.Generate(args[1], new SeedSettings(clang, fixtures, vhdlFixtures));
            Console.WriteLine($"Wrote {count} seed file(s) under {args[1]}.");
            return 0;
        }
        catch (InvalidOperationException ex)
        {
            // Clang could not be run, failed, or the fixtures could not be found; nothing useful can be written
            Console.Error.WriteLine($"Seeding failed: {ex.Message}");
            return 1;
        }
    }
}
