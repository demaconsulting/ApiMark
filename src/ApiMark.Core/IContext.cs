namespace ApiMark.Core;

/// <summary>
///     Minimal output channel that language generators use to emit informational
///     and error messages without depending on <see cref="Console"/>.
/// </summary>
/// <remarks>
///     Decoupling generators from <see cref="Console"/> allows callers to capture,
///     suppress, or redirect output — for example in tests that use an in-memory
///     implementation, or in hosts that route messages to a log file or build system
///     diagnostic channel.
/// </remarks>
public interface IContext
{
    /// <summary>
    ///     Writes an informational message to the output channel.
    /// </summary>
    /// <param name="message">The message to write. Must not be null.</param>
    void WriteLine(string message);

    /// <summary>
    ///     Writes an error or warning message to the output channel.
    /// </summary>
    /// <param name="message">The error or warning message to write. Must not be null.</param>
    void WriteError(string message);

    /// <summary>
    ///     Writes a coded warning: advice that never fails the run, which a build system can recognize
    ///     by its code and let the user silence.
    /// </summary>
    /// <remarks>
    ///     The default implementation writes the single line <c>Warning {code}: {message}</c> through
    ///     <see cref="WriteLine"/>, so the warning goes to the same channel as the other progress
    ///     output and does not set a failing exit code. The format is a contract: the ApiMark MSBuild
    ///     task recognizes lines that start with <c>Warning APIMARK</c> and a number, and reports them
    ///     as MSBuild warnings with that code, so <c>NoWarn</c> can suppress them. Implementations that
    ///     override this method must keep that format.
    /// </remarks>
    /// <param name="code">The warning code, for example <c>APIMARK001</c>. Must not be null.</param>
    /// <param name="message">The warning text, on one line. Must not be null.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="code"/> or <paramref name="message"/> is null.</exception>
    void WriteWarning(string code, string message)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(message);
        WriteLine($"Warning {code}: {message}");
    }
}
