using ApiMark.Vhdl.VhdlAst;

namespace ApiMark.Fuzz.Targets;

/// <summary>
///     Fuzz target for the VHDL parser: parses the input as the text of a VHDL source file, through the lexer, the
///     body skipper, and the declaration parser, and checks the returned model against what the parser promises.
/// </summary>
/// <remarks>
///     <para>
///         The target calls <see cref="VhdlAstParser.Parse(string, string)"/> with a fixed display name
///         (<see cref="DisplayName"/>), which the parser uses only to name the file in its messages and in the model,
///         and never reads. VHDL source is written by the user, so any text is a legitimate input.
///     </para>
///     <para>
///         Documented outcome for an input, which returns normally: an <see cref="InvalidOperationException"/> of
///         exactly that type, thrown by the VHDL library without an inner exception, whose message starts with
///         <c>VHDL syntax errors in '{DisplayName}': </c>. The parser throws it for every error it reports: a lexer
///         error (an invalid character or an unterminated block comment), a structural error of the body skipper (a
///         design unit that is not closed, an end clause without its semicolon, parentheses nested deeper than the
///         limit outside a body), a syntax error of the declaration parser, and declarations nested deeper than the
///         rule-depth limit of the parser. Every other exception escapes and is a defect, including a
///         <c>ParseCanceledException</c> (which the parser rethrows only when it reported nothing), a subtype of
///         <see cref="InvalidOperationException"/>, and one thrown elsewhere. A stack overflow cannot be caught: the
///         driver reports it as a crash, and the nesting limits of the parser exist to prevent it.
///     </para>
///     <para>
///         Oracles (<see cref="CheckModel"/>): the model names the file by the display name (V1), and every name that
///         the parser takes from a single identifier token (entities and their generics and ports, architectures,
///         packages and their generics) is non-empty and written verbatim in the input (V2). Not checked, because it
///         would be stricter than the contract: the entity name of an architecture (the text of its tokens joined
///         without whitespace), type and value text, documentation text, the count and form of the error messages,
///         and determinism.
///     </para>
///     <para>
///         Coverage limits: the inputs are at most 64 KiB, and they are decoded as UTF-8, so the byte order mark and
///         encoding detection of the file read that the generator does before the parser are not reached.
///     </para>
/// </remarks>
internal static class VhdlTarget
{
    /// <summary>The file path that the target gives the parser: a rooted Unix-style path that does not exist.</summary>
    internal const string DisplayName = "/apimark-fuzz/src/fuzz.vhd";

    /// <summary>The start of the message of every syntax error that the parser reports for <see cref="DisplayName"/>.</summary>
    internal const string SyntaxErrorPrefix = $"VHDL syntax errors in '{DisplayName}': ";

    /// <summary>
    ///     Runs the target.
    /// </summary>
    /// <param name="data">The bytes of the VHDL source, read as UTF-8.</param>
    /// <exception cref="FuzzCrashException">Thrown when the model breaks a promise of the parser.</exception>
    internal static void Run(ReadOnlySpan<byte> data)
    {
        // Any text is VHDL source a user could write; invalid UTF-8 becomes U+FFFD, which the lexer must handle too
        var text = TargetSupport.Decode(data);

        VhdlFileModel model;
        try
        {
            model = VhdlAstParser.Parse(DisplayName, text);
        }
        catch (InvalidOperationException ex) when (IsDocumentedFailure(ex))
        {
            // The parser reported the errors of the input: the documented outcome
            return;
        }

        CheckModel(model, text);
    }

    /// <summary>
    ///     Tells whether an <see cref="InvalidOperationException"/> from the parser is its documented syntax error
    ///     rather than a defect.
    /// </summary>
    /// <remarks>
    ///     The exception is correlated with its own cause, with no input-wide flag: it must be of exactly that type
    ///     (so a subtype such as <see cref="ObjectDisposedException"/> is a defect), have no inner exception (the
    ///     parser builds it from the collected messages), be thrown by a method of the VHDL library (its
    ///     <see cref="Exception.TargetSite"/>; this holds whether or not the error listener's throwing method is
    ///     inlined into the parser), and have the message prefix of the syntax error for <see cref="DisplayName"/>.
    ///     Matching the names of stack frames was not chosen: they are internal and can change with any refactoring.
    ///     Accepting any <see cref="InvalidOperationException"/> of the VHDL library was not chosen either: it would
    ///     accept a future one that is not documented, and the assembly check already rejects the exceptions that
    ///     System.Linq throws for an empty sequence.
    /// </remarks>
    /// <param name="exception">The exception that the parser threw.</param>
    /// <returns>True when the exception is the documented syntax error; false when it is a defect.</returns>
    internal static bool IsDocumentedFailure(InvalidOperationException exception) =>
        exception.GetType() == typeof(InvalidOperationException) &&
        exception.InnerException == null &&
        exception.TargetSite?.DeclaringType?.Assembly == typeof(VhdlFileModel).Assembly &&
        exception.Message.StartsWith(SyntaxErrorPrefix, StringComparison.Ordinal);

    /// <summary>
    ///     Checks a model that the parser returned against the promises of the parser, and throws for the first one
    ///     it breaks.
    /// </summary>
    /// <remarks>
    ///     V1: the file path of the model is the display name, because the parser uses the path only to name the
    ///     file (<see cref="VhdlAstParser.Parse(string, string)"/>). V2: the name of each entity, entity generic,
    ///     entity port, architecture, package, and package generic is the text of the one identifier token of its
    ///     declaration (an identifier or an extended identifier of the grammar), so it is non-empty and occurs
    ///     verbatim in the source. Every element of every list is checked.
    /// </remarks>
    /// <param name="model">The model that the parser returned.</param>
    /// <param name="source">The source text that was parsed.</param>
    /// <exception cref="FuzzCrashException">Thrown when the model breaks a promise.</exception>
    internal static void CheckModel(VhdlFileModel model, string source)
    {
        // V1: the path only names the file
        if (!string.Equals(model.FilePath, DisplayName, StringComparison.Ordinal))
        {
            throw new FuzzCrashException($"The model names the file '{model.FilePath}' instead of '{DisplayName}'.");
        }

        // V2: every name that comes from one identifier token is written in the source
        foreach (var entity in model.Entities)
        {
            RequireWritten(entity.Name, source, "entity");
            foreach (var generic in entity.Generics)
            {
                RequireWritten(generic.Name, source, $"generic of entity '{entity.Name}'");
            }

            foreach (var port in entity.Ports)
            {
                RequireWritten(port.Name, source, $"port of entity '{entity.Name}'");
            }
        }

        foreach (var architecture in model.Architectures)
        {
            RequireWritten(architecture.Name, source, "architecture");
        }

        foreach (var package in model.Packages)
        {
            RequireWritten(package.Name, source, "package");
            foreach (var generic in package.Generics)
            {
                RequireWritten(generic.Name, source, $"generic of package '{package.Name}'");
            }
        }
    }

    /// <summary>
    ///     Requires a name taken from one identifier token to be non-empty and written verbatim in the source.
    /// </summary>
    /// <param name="name">The name in the model.</param>
    /// <param name="source">The source text.</param>
    /// <param name="what">What the name names, for the message.</param>
    /// <exception cref="FuzzCrashException">Thrown when the name is empty or not in the source.</exception>
    private static void RequireWritten(string name, string source, string what)
    {
        if (name.Length == 0 || !source.Contains(name, StringComparison.Ordinal))
        {
            throw new FuzzCrashException($"The name '{name}' of a {what} is empty or not written in the source.");
        }
    }
}
