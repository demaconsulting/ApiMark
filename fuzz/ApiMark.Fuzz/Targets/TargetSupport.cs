namespace ApiMark.Fuzz.Targets;

/// <summary>
///     Helpers shared by the fuzz targets.
/// </summary>
internal static class TargetSupport
{
    /// <summary>
    ///     Decodes fuzz bytes as UTF-8 text, replacing invalid sequences, so every input is some text.
    /// </summary>
    /// <remarks>
    ///     The code paths under test take text, as ApiMark reads it from a process or a file. A replaced sequence
    ///     becomes U+FFFD, which the code under test must handle like any other character.
    /// </remarks>
    /// <param name="data">The bytes to decode.</param>
    /// <returns>The decoded text.</returns>
    internal static string Decode(ReadOnlySpan<byte> data) => System.Text.Encoding.UTF8.GetString(data);
}
