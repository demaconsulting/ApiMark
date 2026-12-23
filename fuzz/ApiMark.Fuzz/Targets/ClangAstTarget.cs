using System.Text;
using System.Text.Json;
using ApiMark.Core;
using ApiMark.Cpp;
using ApiMark.Cpp.CppAst;

namespace ApiMark.Fuzz.Targets;

/// <summary>
///     Fuzz target for the conversion of clang's JSON AST output into the C++ model, including the slicing of header
///     text at the byte offsets that the output names: converts the input as the C++ generator converts the output of
///     clang, with the header bytes from the input, and checks the result against what the conversion promises.
/// </summary>
/// <remarks>
///     <para>
///         Input format: the clang JSON AST output, then optionally one NUL byte (<c>0x00</c>) and the bytes of the
///         selected header (<see cref="ClangJsonTarget.SelectedHeader"/>). JSON text cannot hold a raw NUL (a control
///         character is invalid in a string and as whitespace), so the first NUL always ends the JSON part; every byte
///         after it, later NULs included, is the header, and nothing is ignored. Without a NUL the header has no source,
///         as for a header that cannot be read. The JSON part is decoded as UTF-8; the header bytes are passed as they
///         are, because the parser slices them at byte offsets and must handle invalid UTF-8 too.
///     </para>
///     <para>
///         The target calls <see cref="ClangAstParser.ParseAstForTests"/>, which shares its read and walk with
///         <see cref="ClangAstParser.Parse"/> but runs no clang and reads no header file. The layout is the fixed one of
///         <see cref="ClangJsonTarget"/>: the public include root <see cref="ClangJsonTarget.IncludeRoot"/> and the
///         selected header <see cref="ClangJsonTarget.SelectedHeader"/>, whose bytes are the header part of the input.
///     </para>
///     <para>
///         Documented outcomes for an input, which return normally (see <see cref="IsDocumentedFailure"/>): an
///         <see cref="InvalidOperationException"/> that wraps the <see cref="JsonException"/> of an input that is not
///         one valid JSON value or is cut short; the failure of System.Text.Json to decode a string or property name of
///         the input (an escaped lone surrogate, which clang never prints); and a scratch folder or temporary file that
///         cannot be used. Every other exception escapes and is a defect: the conversion must tolerate a value of an
///         unexpected JSON type, a missing property, an unknown node kind, and offsets that do not fit the header, by
///         skipping or degrading, because the shape of clang's output changes between versions.
///     </para>
///     <para>
///         Oracles (<see cref="CheckResult"/>): every source location in the result names the selected header (A1),
///         and the result has no errors (A2). Not checked, because it would be stricter than the contract: that a line
///         is at least 1 (a missing line degrades to 0 by design), the text that is sliced from the header (it cannot be
///         told apart from text rebuilt from the JSON), idempotence, and which declarations are owned (the location
///         replay is not repeated).
///     </para>
///     <para>
///         Coverage limits: only the selected header has a source; the comment-only clang run that parses the doc
///         comments above macro uses is not started, so those comments are sliced but not parsed; the inputs are at
///         most 64 KiB, so the growth of the 1 MiB read buffer is not reached; and the file paths in the input are
///         resolved against the real file system to decide ownership.
///     </para>
/// </remarks>
internal static class ClangAstTarget
{
    /// <summary>The byte that separates the JSON part of the input from the header part.</summary>
    internal const byte Separator = 0x00;

    /// <summary>The message prefix of the exception that wraps a JSON error of the conversion.</summary>
    internal const string JsonFailurePrefix = "Failed to parse clang JSON AST output: ";

    /// <summary>The generator options of the fixed layout; only the public include roots are read by the conversion.</summary>
    private static readonly CppGeneratorOptions Options = new()
    {
        LibraryName = "Fuzz",
        PublicIncludeRoots = [ClangJsonTarget.IncludeRoot]
    };

    /// <summary>
    ///     Runs the target.
    /// </summary>
    /// <param name="data">The input: the clang JSON AST output, optionally followed by a NUL byte and the header bytes.</param>
    /// <exception cref="FuzzCrashException">Thrown when the result breaks a promise of the conversion.</exception>
    internal static void Run(ReadOnlySpan<byte> data)
    {
        // The parser reads the JSON as UTF-8 bytes, so the validity check reads the same bytes
        var (json, header) = Split(data);
        var input = ClangJsonTarget.TryReadFirstValue(Encoding.UTF8.GetBytes(json), out var decodeFailures);

        CppCompilationResult result;
        try
        {
            result = Parse(json, header);
        }
        catch (InvalidOperationException ex) when (IsDocumentedFailure(ex, input != null, decodeFailures))
        {
            // Not valid JSON, a string that cannot be decoded, or a temporary file that cannot be used: the
            // documented outcomes. Any other exception escapes and is a defect
            return;
        }

        if (input == null)
        {
            throw new FuzzCrashException("The conversion accepted an input that is not one valid JSON value.");
        }

        CheckResult(result);
    }

    /// <summary>
    ///     Splits an input into its JSON part and its header part, at the first NUL byte.
    /// </summary>
    /// <param name="data">The input.</param>
    /// <returns>
    ///     The JSON part decoded as UTF-8, and the header bytes: every byte after the first NUL, or null when the input
    ///     has no NUL.
    /// </returns>
    internal static (string Json, byte[]? Header) Split(ReadOnlySpan<byte> data)
    {
        var separator = data.IndexOf(Separator);
        return separator < 0
            ? (TargetSupport.Decode(data), null)
            : (TargetSupport.Decode(data[..separator]), data[(separator + 1)..].ToArray());
    }

    /// <summary>
    ///     Converts the JSON with the fixed layout, with the header bytes as the source of the selected header.
    /// </summary>
    /// <param name="json">The clang JSON AST output.</param>
    /// <param name="header">The bytes of the selected header, or null when it has no source.</param>
    /// <returns>The result of the conversion.</returns>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the JSON is not one valid JSON value, a string cannot be decoded, or the temporary file or
    ///     scratch folder cannot be used.
    /// </exception>
    internal static CppCompilationResult Parse(string json, byte[]? header)
    {
        var sources = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (header != null)
        {
            sources[ClangJsonTarget.SelectedHeader] = header;
        }

        return ClangAstParser.ParseAstForTests(json, [ClangJsonTarget.SelectedHeader], Options, sources);
    }

    /// <summary>
    ///     Tells whether an <see cref="InvalidOperationException"/> from the conversion is a documented outcome for the
    ///     input rather than a defect.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Each accepted exception is correlated with its own cause, with no input-wide flag. A wrapped JSON error
    ///         is accepted only when all of these hold: the exception is of exactly that type, its inner exception is a
    ///         <see cref="JsonException"/>, the validity check rejected the input, its message starts with
    ///         <see cref="JsonFailurePrefix"/>, and it was thrown by the C++ library. A wrapped JSON error for an input
    ///         that the validity check accepts is a defect: the pruned document, or a part read back from the temporary
    ///         file, was not valid JSON.
    ///     </para>
    ///     <para>
    ///         The decode failure of a string and the file-system failures are accepted by the rule of the
    ///         <c>clang-json</c> target (<see cref="ClangJsonTarget.IsDocumentedFailure"/>): a decode failure only when
    ///         System.Text.Json threw it without an inner exception and with a message that the validity check got for a
    ///         string of this input; a file-system failure only when it wraps an <see cref="IOException"/> or
    ///         <see cref="UnauthorizedAccessException"/>.
    ///     </para>
    ///     <para>
    ///         Everything else is a defect, including a subtype, an exception that System.Text.Json throws because the
    ///         walk read a value of an unexpected JSON type, a <see cref="FormatException"/>, and an
    ///         <see cref="ArgumentOutOfRangeException"/> or <see cref="IndexOutOfRangeException"/> from offsets that do
    ///         not fit the header.
    ///     </para>
    /// </remarks>
    /// <param name="exception">The exception that the conversion threw.</param>
    /// <param name="inputIsJson">Whether the validity check read one valid JSON value from the input.</param>
    /// <param name="decodeFailures">The messages of the decode failures that the validity check got for the input.</param>
    /// <returns>True when the exception is documented for the input; false when it is a defect.</returns>
    internal static bool IsDocumentedFailure(InvalidOperationException exception, bool inputIsJson, IReadOnlySet<string> decodeFailures) =>
        IsWrappedJsonFailure(exception, inputIsJson) || ClangJsonTarget.IsDocumentedFailure(exception, decodeFailures);

    /// <summary>
    ///     Tells whether an <see cref="InvalidOperationException"/> is the conversion's wrapped JSON error for an input
    ///     that the validity check rejected.
    /// </summary>
    /// <param name="exception">The exception that the conversion threw.</param>
    /// <param name="inputIsJson">Whether the validity check read one valid JSON value from the input.</param>
    /// <returns>True when the exception is the documented JSON error.</returns>
    private static bool IsWrappedJsonFailure(InvalidOperationException exception, bool inputIsJson) =>
        !inputIsJson &&
        exception.GetType() == typeof(InvalidOperationException) &&
        exception.InnerException is JsonException &&
        exception.Message.StartsWith(JsonFailurePrefix, StringComparison.Ordinal) &&
        exception.TargetSite?.DeclaringType?.Assembly == typeof(ClangAstParser).Assembly;

    /// <summary>
    ///     Checks a result of the conversion against its promises, and throws for the first one it breaks.
    /// </summary>
    /// <remarks>
    ///     A1: the conversion includes a declaration only when its source file is both a selected header and under a
    ///     public include root (the contract of <see cref="ClangAstParser"/>), and builds every location from the
    ///     origin recorded for such a declaration, so every location names the selected header. A location's file is
    ///     resolved as ownership resolves it: made absolute, then normalized to its casing on disk; a file that cannot
    ///     be made absolute is never owned, so it is a defect too. Every location-bearing record is visited, at every
    ///     depth, without recursion: the classes, free functions, enums, type aliases, concepts, and variables of each
    ///     namespace, and the members, fields, nested classes, enums, type aliases, and using-declarations of each
    ///     class. A2: the conversion of <see cref="ClangAstParser.ParseAstForTests"/> reports no errors, because no
    ///     clang runs.
    /// </remarks>
    /// <param name="result">The result of the conversion.</param>
    /// <exception cref="FuzzCrashException">Thrown when the result breaks a promise.</exception>
    internal static void CheckResult(CppCompilationResult result)
    {
        // A2: no clang ran, so there is no error line
        if (result.Errors.Count > 0)
        {
            throw new FuzzCrashException($"The conversion reported {result.Errors.Count} errors without running clang.");
        }

        // A1: every location names the selected header, resolved as ownership resolves it
        var cache = new Dictionary<string, string[]>(PathHelpers.Comparer);
        var selected = PathHelpers.NormalizeCase(Path.GetFullPath(ClangJsonTarget.SelectedHeader), cache);
        var pending = new Stack<CppClass>();
        foreach (var ns in result.Namespaces)
        {
            var scope = $"namespace '{ns.QualifiedName}'";
            foreach (var cls in ns.Classes)
            {
                RequireSelected(cls.Location, selected, cache, $"class '{cls.Name}' of {scope}");
                pending.Push(cls);
            }

            var records = ns.FreeFunctions.Select(f => (f.Location, $"function '{f.Name}'"))
                .Concat(ns.Enums.Select(e => (e.Location, $"enum '{e.Name}'")))
                .Concat(ns.TypeAliases.Select(a => (a.Location, $"type alias '{a.Name}'")))
                .Concat(ns.Concepts.Select(c => (c.Location, $"concept '{c.Name}'")))
                .Concat(ns.Variables.Select(v => (v.Location, $"variable '{v.Name}'")));
            foreach (var (location, what) in records)
            {
                RequireSelected(location, selected, cache, $"{what} of {scope}");
            }
        }

        // Classes nest as deep as the walk allows, so they are visited with an explicit stack
        while (pending.Count > 0)
        {
            var cls = pending.Pop();
            var scope = $"class '{cls.Name}'";
            var records = cls.Members.Select(m => (m.Location, $"member '{m.Name}'"))
                .Concat(cls.Fields.Select(f => (f.Location, $"field '{f.Name}'")))
                .Concat(cls.Enums.Select(e => (e.Location, $"enum '{e.Name}'")))
                .Concat(cls.TypeAliases.Select(a => (a.Location, $"type alias '{a.Name}'")))
                .Concat(cls.UsingDeclarations.Select(u => (u.Location, $"using-declaration '{u.Name}'")));
            foreach (var (location, what) in records)
            {
                RequireSelected(location, selected, cache, $"{what} of {scope}");
            }

            foreach (var nested in cls.NestedClasses)
            {
                RequireSelected(nested.Location, selected, cache, $"nested class '{nested.Name}' of {scope}");
                pending.Push(nested);
            }
        }
    }

    /// <summary>
    ///     Requires a location, when present, to name the selected header.
    /// </summary>
    /// <param name="location">The location of a record; null when the record has none.</param>
    /// <param name="selected">The selected header, absolute and normalized to its casing on disk.</param>
    /// <param name="cache">The directory-entry cache of the normalization.</param>
    /// <param name="what">The record, for the message.</param>
    /// <exception cref="FuzzCrashException">Thrown when the location names another file or a file that cannot be resolved.</exception>
    private static void RequireSelected(CppSourceLocation? location, string selected, Dictionary<string, string[]> cache, string what)
    {
        if (location == null)
        {
            return;
        }

        string full;
        try
        {
            full = Path.GetFullPath(location.File);
        }
        catch (ArgumentException)
        {
            throw new FuzzCrashException($"The {what} is located in '{location.File}', which cannot be resolved and is never owned.");
        }

        if (!PathHelpers.Comparer.Equals(PathHelpers.NormalizeCase(full, cache), selected))
        {
            throw new FuzzCrashException($"The {what} is located in '{location.File}', which is not the selected header.");
        }
    }
}
