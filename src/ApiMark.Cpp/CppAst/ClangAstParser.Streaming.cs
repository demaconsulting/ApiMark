using System.Text;
using System.Text.Json;
using ApiMark.Core;
using Microsoft.Win32.SafeHandles;

namespace ApiMark.Cpp.CppAst;

/// <summary>
///     Streaming input of the clang JSON AST: the temporary file that holds clang's output, the
///     location replay and pruning pass that turns it into a small document for the declaration
///     walk, and the lookup of base-class declarations that the pruned document leaves out.
/// </summary>
/// <remarks>
///     clang's JSON for one translation unit can be larger than the longest .NET string (a test file
///     that includes GoogleTest with C++20 prints over a billion characters), so it is never held in
///     memory whole. clang's output is copied byte for byte into a temporary file
///     (<see cref="AstSpool"/>), and one forward-only pass over that file (<see cref="ReadAstDocument"/>)
///     replays every printed location, exactly as clang printed them, while writing a pruned copy of the
///     document that keeps only what the walk reads: every namespace and <c>extern</c> block, every
///     namespace-scope declaration with all its properties, and the children (<c>inner</c>) of the
///     declarations in owned files. The walk then runs on the pruned document unchanged. Memory follows
///     the documented declarations rather than the size of the dump; the temporary file needs about as
///     much disk space as clang's output. Not thread-safe, like the rest of the parser.
/// </remarks>
internal sealed partial class ClangAstParser
{
    // =========================================================================
    // Streaming constants and state
    // =========================================================================

    /// <summary>
    ///     The initial size of the buffer that the spooled output is read through; it doubles whenever
    ///     a single JSON token (such as a very long string) does not fit.
    /// </summary>
    private const int InitialReadBufferBytes = 1024 * 1024;

    /// <summary>The size of the buffer used to copy clang's stdout pipe into the temporary file.</summary>
    private const int SpoolCopyBufferBytes = 1024 * 1024;

    /// <summary>
    ///     The number of bytes first read from the temporary file to inspect a location object that
    ///     crosses the end of the read buffer; the read grows fourfold until the object is complete.
    /// </summary>
    private const int ProbeReadBytes = 4096;

    /// <summary>The initial capacity of the pruned document; it doubles as needed.</summary>
    private const int InitialPrunedDocumentBytes = 64 * 1024;

    /// <summary>The file name prefix of the temporary file that holds clang's JSON output.</summary>
    private const string SpoolFilePrefix = "apimark_ast_";

    /// <summary>The longest JSON string, in bytes, that the parser decodes without allocating a new string.</summary>
    private const int MaxInternedTokenBytes = 128;

    /// <summary>JSON node "kind" value of a namespace.</summary>
    private const string NamespaceDeclKind = "NamespaceDecl";

    /// <summary>JSON node "kind" value of an <c>extern "C"</c> or <c>extern "C++"</c> block.</summary>
    private const string LinkageSpecDeclKind = "LinkageSpecDecl";

    /// <summary>The reader options for clang's JSON: the deep nesting of the dump needs <see cref="MaxJsonDepth"/>.</summary>
    private static readonly JsonReaderOptions AstReaderOptions = new() { MaxDepth = MaxJsonDepth };

    /// <summary>The document options for the pruned and extracted documents, matching <see cref="AstReaderOptions"/>.</summary>
    private static readonly JsonDocumentOptions AstDocumentOptions = new() { MaxDepth = MaxJsonDepth };

    /// <summary>
    ///     The temporary file holding the clang output being parsed, set by <see cref="ReadAstDocument"/>
    ///     and read again by <see cref="EnsureDeclarationIndex"/> when a base declaration is needed;
    ///     owned and disposed by <see cref="Parse"/>.
    /// </summary>
    private AstSpool? _spool;

    /// <summary>
    ///     The ids of the declarations whose children the pruned document leaves out (declarations in
    ///     files that are not owned, and template wrappers whose children are reduced the same way), so
    ///     <see cref="EnsureDeclarationIndex"/> never takes such a reduced node for the full declaration.
    /// </summary>
    private readonly HashSet<string> _stubIds = new(StringComparer.Ordinal);

    /// <summary>
    ///     The documents of the base declarations read back from the temporary file by
    ///     <see cref="EnsureDeclarationIndex"/>; disposed by <see cref="ReleaseDeclarationDocuments"/>.
    /// </summary>
    private readonly List<JsonDocument> _declarationDocuments = [];

    /// <summary>
    ///     The <c>spellingLoc</c> and <c>expansionLoc</c> parts of the node location being replayed,
    ///     reused by <see cref="ReplayNodeLocation(ref Utf8JsonReader, long)"/>.
    /// </summary>
    private readonly List<LocationPart> _locationParts = [];

    /// <summary>Interns the node kind names read from the dump, so each distinct kind is allocated once.</summary>
    private readonly AsciiStringTable _kindNames = new();

    // =========================================================================
    // Temporary file of clang's output
    // =========================================================================

    /// <summary>
    ///     A temporary file that holds clang's JSON output, written by <see cref="RunProcess"/> and read
    ///     back with positioned reads by the streaming passes.
    /// </summary>
    /// <remarks>
    ///     The file is created in the scratch folder of the parse and never outlives the process, even
    ///     one that is killed: on Windows it is opened with
    ///     <see cref="FileOptions.DeleteOnClose"/>, so the system deletes it when its handle closes; on
    ///     Linux and macOS, where .NET can only emulate that flag on a normal dispose, its name is removed
    ///     right after it is opened, so the system frees it when the last descriptor closes. All reads and
    ///     writes go through the open handle. The file is unbuffered, so data the copy task has written is
    ///     visible to positioned reads at once. Reads
    ///     never move the write position, so reading the head of a partial output while a copy is still
    ///     running is safe. Not thread-safe beyond that.
    /// </remarks>
    private sealed class AstSpool : IDisposable
    {
        /// <summary>
        ///     Creates and opens a new, empty temporary file in the given folder.
        /// </summary>
        /// <param name="folder">
        ///     The fully qualified scratch folder of the parse (see <see cref="Parse"/>); the file is
        ///     given a unique name in it.
        /// </param>
        /// <exception cref="InvalidOperationException">
        ///     Thrown when the temporary file cannot be created, naming the file and the reason.
        /// </exception>
        public AstSpool(string folder)
        {
            FilePath = Path.Join(folder, $"{SpoolFilePrefix}{Guid.NewGuid():N}.json");
            try
            {
                // A buffer size of 1 disables FileStream buffering; reads use RandomAccess directly
                Stream = new FileStream(
                    FilePath,
                    new FileStreamOptions
                    {
                        Mode = FileMode.CreateNew,
                        Access = FileAccess.ReadWrite,
                        Share = FileShare.None,
                        BufferSize = 1,
                        Options = OperatingSystem.IsWindows() ? FileOptions.DeleteOnClose : FileOptions.None,
                    });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException(
                    $"Failed to create the temporary file '{FilePath}' for clang's JSON output: {ex.Message}",
                    ex);
            }

            // Capture the handle before any write starts: reading the property later can flush the stream
            Handle = Stream.SafeFileHandle;

            // Outside Windows, remove the name at once so that the open file is freed even if the
            // process is killed; should that fail, the file is deleted on dispose instead
            if (!OperatingSystem.IsWindows())
            {
                try
                {
                    File.Delete(FilePath);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _deleteOnDispose = true;
                }
            }
        }

        /// <summary>Whether <see cref="Dispose"/> must delete the file by name (its name could not be removed at once).</summary>
        private readonly bool _deleteOnDispose;

        /// <summary>Gets the full path of the temporary file, for diagnostics.</summary>
        public string FilePath { get; }

        /// <summary>Gets the stream that clang's stdout is copied into.</summary>
        public FileStream Stream { get; }

        /// <summary>Gets the operating-system handle used for positioned reads.</summary>
        private SafeFileHandle Handle { get; }

        /// <summary>Gets the current length of the file in bytes.</summary>
        /// <exception cref="InvalidOperationException">Thrown when the length cannot be read, naming the file.</exception>
        public long Length
        {
            get
            {
                try
                {
                    return RandomAccess.GetLength(Handle);
                }
                catch (IOException ex)
                {
                    throw CreateReadException(ex);
                }
            }
        }

        /// <summary>
        ///     Reads bytes at an absolute file offset without moving the stream position.
        /// </summary>
        /// <param name="buffer">Receives the bytes.</param>
        /// <param name="fileOffset">The absolute offset to read from; must not be negative.</param>
        /// <returns>The number of bytes read; zero at the end of the file.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the read fails, naming the file.</exception>
        public int Read(Span<byte> buffer, long fileOffset)
        {
            try
            {
                return RandomAccess.Read(Handle, buffer, fileOffset);
            }
            catch (IOException ex)
            {
                throw CreateReadException(ex);
            }
        }

        /// <summary>
        ///     Creates the error for a failed read of the file, so it is reported like the other failures
        ///     of the parse rather than as a bare I/O error.
        /// </summary>
        /// <param name="cause">The I/O failure, kept as the inner exception.</param>
        /// <returns>The exception to throw.</returns>
        private InvalidOperationException CreateReadException(IOException cause) =>
            new($"Failed to read clang's JSON output from the temporary file '{FilePath}': {cause.Message}", cause);

        /// <summary>
        ///     Reads exactly <paramref name="buffer"/>.Length bytes at an absolute file offset.
        /// </summary>
        /// <param name="buffer">Receives the bytes.</param>
        /// <param name="fileOffset">The absolute offset to read from.</param>
        /// <exception cref="JsonException">Thrown when the file ends first, which means the output was cut short.</exception>
        public void ReadExactly(Span<byte> buffer, long fileOffset)
        {
            var total = 0;
            while (total < buffer.Length)
            {
                var read = Read(buffer[total..], fileOffset + total);
                if (read == 0)
                {
                    throw new JsonException("The clang JSON AST output ended unexpectedly.");
                }

                total += read;
            }
        }

        /// <summary>
        ///     Returns whether the file holds anything other than ASCII whitespace, so a failed run that
        ///     printed nothing (or only blank lines) can be told apart from one that printed JSON.
        /// </summary>
        /// <returns><see langword="true"/> when a non-whitespace byte is found.</returns>
        public bool HasContent()
        {
            var buffer = new byte[64 * 1024];
            long offset = 0;
            int read;
            while ((read = Read(buffer, offset)) > 0)
            {
                foreach (var b in buffer.AsSpan(0, read))
                {
                    if (b is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or (byte)'\v' or (byte)'\f'))
                    {
                        return true;
                    }
                }

                offset += read;
            }

            return false;
        }

        /// <summary>
        ///     Reads the whole file, for the small output of the comment-only clang run.
        /// </summary>
        /// <returns>The file's bytes.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the file is too large for one array.</exception>
        public byte[] ReadAllBytes()
        {
            var length = Length;
            if (length > Array.MaxLength)
            {
                throw new InvalidOperationException(
                    $"The clang JSON output in '{FilePath}' is too large ({length} bytes) to read at once.");
            }

            var bytes = new byte[length];
            ReadExactly(bytes, 0);
            return bytes;
        }

        /// <summary>
        ///     Decodes the beginning of the file as UTF-8 for a diagnostic message, reading no more of the
        ///     file than that needs.
        /// </summary>
        /// <param name="maxChars">The number of leading characters wanted.</param>
        /// <returns>At least the first <paramref name="maxChars"/> characters, when the file has that many.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the file cannot be read, naming the file.</exception>
        public string ReadTextHead(int maxChars)
        {
            var decoder = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false).GetDecoder();
            var bytes = new byte[64 * 1024];
            var chars = new char[bytes.Length + 1];
            var head = new StringBuilder();
            long offset = 0;
            int read;
            while (head.Length <= maxChars && (read = Read(bytes, offset)) > 0)
            {
                offset += read;
                var decoded = decoder.GetChars(bytes, 0, read, chars, 0, flush: false);
                head.Append(chars, 0, decoded);
            }

            return head.ToString();
        }

        /// <summary>Closes the file, which deletes it.</summary>
        public void Dispose()
        {
            Stream.Dispose();
            if (_deleteOnDispose)
            {
                try
                {
                    File.Delete(FilePath);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Best effort: the file is in the scratch folder of the parse, which is removed next
                }
            }
        }
    }

    // =========================================================================
    // Buffered reading of the spooled output
    // =========================================================================

    /// <summary>Receives the JSON tokens of the spooled output, in document order.</summary>
    private interface IAstTokenVisitor
    {
        /// <summary>Handles one token.</summary>
        /// <param name="reader">The reader, positioned on the token; the visitor may copy it to look ahead.</param>
        /// <param name="bufferOffset">The absolute file offset of the reader's first byte.</param>
        /// <returns><see langword="false"/> once the root value is complete and reading must stop.</returns>
        bool OnToken(ref Utf8JsonReader reader, long bufferOffset);
    }

    /// <summary>
    ///     Reads the spooled JSON once, from the start, and passes every token of its root value to a
    ///     visitor.
    /// </summary>
    /// <remarks>
    ///     The file is read through a buffer with a resumable <see cref="Utf8JsonReader"/>: when the
    ///     buffer holds no further complete token, the unread bytes move to its start, more of the file is
    ///     read after them, and the reader resumes from its saved state. The buffer doubles when one token
    ///     is larger than it. Offsets are 64-bit because the output can exceed 2 GiB. Anything after the
    ///     root value is ignored, as clang prints nothing there.
    /// </remarks>
    /// <param name="spool">The temporary file of clang's output.</param>
    /// <param name="visitor">Receives the tokens.</param>
    /// <exception cref="JsonException">Thrown when the output is not valid JSON or ends before its root value does.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the temporary file cannot be read.</exception>
    private static void ReadSpool(AstSpool spool, IAstTokenVisitor visitor)
    {
        var length = spool.Length;
        var buffer = new byte[InitialReadBufferBytes];
        var dataLength = 0;
        long bufferOffset = 0;
        var fileOffset = 0L;
        var state = new JsonReaderState(AstReaderOptions);
        while (true)
        {
            // Fill the free end of the buffer; a short file is treated as ending where reading stops
            var endOfFile = false;
            while (dataLength < buffer.Length && !endOfFile)
            {
                var read = fileOffset < length ? spool.Read(buffer.AsSpan(dataLength), fileOffset) : 0;
                dataLength += read;
                fileOffset += read;
                endOfFile = read == 0;
            }

            // Pass every complete token in the buffer to the visitor
            var reader = new Utf8JsonReader(buffer.AsSpan(0, dataLength), endOfFile, state);
            while (reader.Read())
            {
                if (!visitor.OnToken(ref reader, bufferOffset))
                {
                    return;
                }
            }

            // The whole file was read, but the root value never ended
            if (endOfFile)
            {
                throw new JsonException("The clang JSON AST output ended before its root value was complete.");
            }

            // Keep the bytes of the incomplete token for the next round, growing the buffer when that
            // token alone fills it
            state = reader.CurrentState;
            var consumed = (int)reader.BytesConsumed;
            var remaining = dataLength - consumed;
            if (consumed == 0 && remaining == buffer.Length)
            {
                Array.Resize(ref buffer, checked(buffer.Length * 2));
            }
            else
            {
                Buffer.BlockCopy(buffer, consumed, buffer, 0, remaining);
            }

            bufferOffset += consumed;
            dataLength = remaining;
        }
    }

    // =========================================================================
    // Pass 1: location replay and pruning
    // =========================================================================

    /// <summary>
    ///     Reads the spooled clang output once, replaying its locations into <see cref="_nodeOrigins"/>,
    ///     <see cref="_useSites"/>, and <see cref="_argumentNamedUseSites"/>, and returns the pruned
    ///     document that the walk reads.
    /// </summary>
    /// <remarks>
    ///     See <see cref="AstPruner"/> for what the pruned document keeps. Every location is replayed,
    ///     in document order, including those in the parts the pruned document leaves out, because
    ///     clang prints a location's file only when it changes. The spool is kept for
    ///     <see cref="EnsureDeclarationIndex"/>.
    /// </remarks>
    /// <param name="spool">The temporary file of clang's output; owned by the caller.</param>
    /// <returns>The pruned document; the caller disposes it.</returns>
    /// <exception cref="JsonException">Thrown when the output is not valid JSON or is cut short.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the temporary file cannot be read.</exception>
    private JsonDocument ReadAstDocument(AstSpool spool)
    {
        _spool = spool;
        var pruner = new AstPruner(this);
        ReadSpool(spool, pruner);
        return JsonDocument.Parse(pruner.Output, AstDocumentOptions);
    }

    /// <summary>
    ///     Test-only: prunes the given clang JSON AST output as <see cref="Parse"/> does, without
    ///     running clang, and returns the text of the pruned document.
    /// </summary>
    /// <param name="json">The clang JSON AST output.</param>
    /// <param name="headers">The selected header paths, as given to <see cref="Parse"/>.</param>
    /// <param name="options">The generator options; only <see cref="CppGeneratorOptions.PublicIncludeRoots"/> is used.</param>
    /// <returns>The JSON text of the pruned document.</returns>
    /// <exception cref="JsonException">Thrown when the output is not valid JSON or is cut short.</exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when a string the replay reads cannot be decoded (such as an escaped lone surrogate), or when
    ///     the temporary file or scratch folder cannot be created or read.
    /// </exception>
    internal static string PruneAstForTests(string json, IReadOnlyList<string> headers, CppGeneratorOptions options)
    {
        var directoryEntryCache = new Dictionary<string, string[]>(PathHelpers.Comparer);
        var selectedHeaders = headers
            .Select(h => PathHelpers.NormalizeCase(Path.GetFullPath(h), directoryEntryCache))
            .ToHashSet(PathHelpers.Comparer);
        using var scratch = CreateScratchFolder();
        using var spool = new AstSpool(scratch.Path);
        spool.Stream.Write(Encoding.UTF8.GetBytes(json));
        var parser = new ClangAstParser(options, selectedHeaders, directoryEntryCache);
        using var doc = parser.ReadAstDocument(spool);
        return doc.RootElement.GetRawText();
    }

    /// <summary>
    ///     Test-only: converts the given clang JSON AST output into a <see cref="CppCompilationResult"/> as
    ///     <see cref="Parse"/> does once clang has run, without running clang and without reading any header file:
    ///     the header text comes only from <paramref name="sources"/>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Exists so that the conversion of clang's output, including the slicing of header bytes at the offsets
    ///         that the output names (default arguments, template parameters, concepts, and doc comments above macro
    ///         uses), can be driven with arbitrary JSON and arbitrary header bytes, for the fuzz harness and the unit
    ///         tests. It shares the read and walk with <see cref="Parse"/> (<see cref="ReadAndWalk"/>), so a defect
    ///         found here is a defect of <see cref="Parse"/>. The only difference is the use-site doc comments: they
    ///         are read from the header bytes as <see cref="Parse"/> reads them, but the comment-only clang run that
    ///         parses them is not started, so no declaration gets a use-site doc comment.
    ///     </para>
    ///     <para>
    ///         Side effects: like <see cref="PruneAstForTests"/>, it writes the JSON to a temporary file in a private
    ///         scratch folder, removed before it returns, and resolves the file paths that the JSON names against the
    ///         real file system (read-only) to decide ownership. Thread-safe: every call has its own state.
    ///     </para>
    /// </remarks>
    /// <param name="json">The clang JSON AST output. Must not be null.</param>
    /// <param name="headers">The selected header paths, as given to <see cref="Parse"/>. Must not be null.</param>
    /// <param name="options">
    ///     The generator options; only <see cref="CppGeneratorOptions.PublicIncludeRoots"/> is used. Must not be null.
    /// </param>
    /// <param name="sources">
    ///     The bytes of each header file, keyed by the path exactly as the JSON spells it (ordinal). A file that is
    ///     not in the map is treated as a file that cannot be read: the text recovered from it falls back to what the
    ///     JSON holds. Must not be null.
    /// </param>
    /// <returns>The merged namespaces of the owned declarations, and no errors.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the output is not one valid JSON value or is cut short (wrapping the
    ///     <see cref="JsonException"/>, with a message that starts with <c>Failed to parse clang JSON AST output: </c>);
    ///     when a string or property name the parser reads cannot be decoded (an escaped lone surrogate, thrown by
    ///     System.Text.Json without an inner exception); or when the scratch folder or the temporary file cannot be
    ///     created, written, or read (wrapping the <see cref="IOException"/> or
    ///     <see cref="UnauthorizedAccessException"/>).
    /// </exception>
    internal static CppCompilationResult ParseAstForTests(
        string json,
        IReadOnlyList<string> headers,
        CppGeneratorOptions options,
        IReadOnlyDictionary<string, byte[]> sources)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(sources);

        // Select the headers as Parse does
        var directoryEntryCache = new Dictionary<string, string[]>(PathHelpers.Comparer);
        var selectedHeaders = headers
            .Select(h => PathHelpers.NormalizeCase(Path.GetFullPath(h), directoryEntryCache))
            .ToHashSet(PathHelpers.Comparer);

        // Spool the JSON as clang's output is spooled
        using var scratch = CreateScratchFolder();
        using var spool = new AstSpool(scratch.Path);
        try
        {
            spool.Stream.Write(Encoding.UTF8.GetBytes(json));
        }
        catch (IOException ex)
        {
            throw new InvalidOperationException(
                $"Failed to write the temporary file '{spool.FilePath}' for clang's JSON output: {ex.Message}",
                ex);
        }

        // Convert it along the path of Parse, with the header bytes from memory; the use-site comments are read and
        // sliced as Parse reads them, but the comment-only clang run that would parse them is not started
        var parser = new ClangAstParser(
            options,
            selectedHeaders,
            directoryEntryCache,
            file => sources.TryGetValue(file, out var bytes) ? bytes : null);
        var namespaces = ReadAndWalk(parser, spool, p => _ = p.CollectUseSiteComments());
        return new CppCompilationResult(namespaces, []);
    }

    /// <summary>How the replay treats the value of the property being read.</summary>
    private enum ReplayProperty
    {
        /// <summary>The value is inside a part the replay does not traverse (a location, or an <c>id</c> or <c>kind</c> value).</summary>
        Ignored,

        /// <summary>The value is the node's <c>id</c>.</summary>
        Id,

        /// <summary>The value is the node's <c>kind</c>.</summary>
        Kind,

        /// <summary>The value is the node's own <c>loc</c>, after its <c>id</c> and <c>kind</c>.</summary>
        NodeLocation,

        /// <summary>
        ///     The value is the node's own <c>loc</c>, before its <c>id</c> or <c>kind</c>: replayed now,
        ///     its origin recorded once both are read.
        /// </summary>
        EarlyNodeLocation,

        /// <summary>Any other value: a bare location is replayed, any other array or object is traversed.</summary>
        Value,
    }

    /// <summary>The role of an open array or object in the pruned document.</summary>
    private enum PruneRole
    {
        /// <summary>Copied or left out as a whole, following its parent.</summary>
        Plain,

        /// <summary>The root object (the <c>TranslationUnitDecl</c>): a container whose <c>inner</c> holds namespace-scope nodes.</summary>
        Root,

        /// <summary>A namespace-scope node, whose <c>inner</c> is decided when it is reached.</summary>
        Scoped,

        /// <summary>The <c>loc</c> object of a namespace-scope node, until its first property shows it is not empty.</summary>
        ScopedLocation,

        /// <summary>An <c>inner</c> array whose objects are namespace-scope nodes.</summary>
        ScopedElements,
    }

    /// <summary>How the pruned document treats the value of the property being read.</summary>
    private enum PruneValue
    {
        /// <summary>The value is written as a whole.</summary>
        Copy,

        /// <summary>The value, and its property name, are left out.</summary>
        Drop,

        /// <summary>The value is an <c>inner</c> array whose objects are namespace-scope nodes.</summary>
        ScopedElements,

        /// <summary>The value is a namespace-scope node's <c>loc</c>, written whole and checked for emptiness.</summary>
        ScopedLocation,

        /// <summary>The value is a namespace-scope node's <c>name</c>, written whole and remembered.</summary>
        ScopedName,
    }

    /// <summary>One open array or object of the streaming pass, with its replay and pruning state.</summary>
    private struct PruneFrame
    {
        /// <summary>Whether this frame is an array rather than an object.</summary>
        public bool IsArray;

        /// <summary>Whether this container is written to the pruned document.</summary>
        public bool Emit;

        /// <summary>Whether a comma must precede the next property or element written in this container.</summary>
        public bool NeedsComma;

        /// <summary>The role of this container in the pruned document.</summary>
        public PruneRole Role;

        /// <summary>How the value of the property being read is written (objects only).</summary>
        public PruneValue PendingValue;

        /// <summary>How the value of the property being read is replayed (objects only).</summary>
        public ReplayProperty PendingReplay;

        /// <summary>Whether the replay skips this container (it is a location, or an <c>id</c>, <c>kind</c>, or <c>loc</c> value).</summary>
        public bool ReplayIgnored;

        /// <summary>Whether this container is nested inside a node the declaration walk never enters.</summary>
        public bool InSkippedSubtree;

        /// <summary>Whether this container is, or is nested inside, a node the declaration walk never enters.</summary>
        public bool IsSkippedSubtree;

        /// <summary>Whether an <c>id</c> property was read.</summary>
        public bool HasNodeId;

        /// <summary>The <c>id</c> string; <see langword="null"/> when it is not a string or the node is inside a skipped subtree.</summary>
        public string? NodeId;

        /// <summary>Whether a <c>kind</c> property was read.</summary>
        public bool HasNodeKind;

        /// <summary>The <c>kind</c> string; <see langword="null"/> when it is not a string or the node is inside a skipped subtree.</summary>
        public string? NodeKind;

        /// <summary>Whether this namespace-scope node's <c>loc</c> is an object with at least one property.</summary>
        public bool LocIsNonEmpty;

        /// <summary>
        ///     Whether this node's own <c>loc</c> object was replayed and its <c>id</c> and <c>kind</c>
        ///     are read, so the replay could record its origin; until then a missing origin says nothing
        ///     about ownership.
        /// </summary>
        public bool LocationAttributed;

        /// <summary>Whether this node's own <c>loc</c> object was replayed before its <c>id</c> and <c>kind</c> were both read.</summary>
        public bool HasEarlyLocation;

        /// <summary>
        ///     The attribution of a <c>loc</c> replayed before the <c>id</c> and <c>kind</c>, recorded once
        ///     both are read; <see langword="null"/> when that location held none.
        /// </summary>
        public NodeLocationReplay? EarlyLocation;

        /// <summary>The <c>name</c> string of this namespace-scope node, when one was read.</summary>
        public string? Name;
    }

    /// <summary>
    ///     The token visitor of pass 1: replays every location through the parser and writes the pruned
    ///     document.
    /// </summary>
    /// <remarks>
    ///     The pruned document mirrors what the declaration walk reads. The root and every
    ///     <c>NamespaceDecl</c> and <c>LinkageSpecDecl</c> are containers: all their properties are
    ///     written and the nodes of their <c>inner</c> array are namespace-scope nodes. A namespace whose
    ///     name is reserved loses its <c>inner</c>, because the walk skips it. A namespace-scope node
    ///     loses only its <c>inner</c> when, as that property is reached, its <c>id</c> and <c>kind</c>
    ///     were read, the kind is a declaration the walk enters, its <c>loc</c> is a non-empty object
    ///     whose attribution is complete (the location replayed and the <c>id</c> and <c>kind</c> read, in
    ///     either order), and the replay recorded no origin for its id: a
    ///     case in which <see cref="UpdateCurrentFile"/> treats it as not owned, so every parser checks
    ///     ownership first and reads nothing else of it. All its other properties stay, for the
    ///     redeclaration chains (<c>previousDecl</c>), names, and flags the walk reads before the
    ///     ownership check. A class, function, or variable template in a file that is not owned keeps its
    ///     <c>inner</c>, but each of its children is treated as a namespace-scope node, because the walk
    ///     reads the children's locations and template parameters. Every other node, including any node
    ///     whose properties come in an unexpected order that leaves its attribution incomplete when its
    ///     <c>inner</c> is reached, is written whole, so correctness never depends on clang's property
    ///     order. A node's <c>loc</c> that comes before its <c>id</c> or <c>kind</c> moves the replayed
    ///     file and line at once, in document order; its attribution is kept and the origin recorded once
    ///     both are read. Strings and numbers are written with their original bytes, so the
    ///     pruned document reads back exactly the same values.
    /// </remarks>
    /// <param name="parser">The parser whose replay state is filled.</param>
    private sealed class AstPruner(ClangAstParser parser) : IAstTokenVisitor
    {
        /// <summary>The pruned document being written.</summary>
        private readonly PrunedJsonWriter _output = new();

        /// <summary>The open arrays and objects, innermost last.</summary>
        private PruneFrame[] _frames = new PruneFrame[64];

        /// <summary>The number of open arrays and objects.</summary>
        private int _count;

        /// <summary>Gets the bytes of the pruned document written so far.</summary>
        public ReadOnlyMemory<byte> Output => _output.WrittenMemory;

        /// <inheritdoc/>
        public bool OnToken(ref Utf8JsonReader reader, long bufferOffset)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.PropertyName:
                    OnPropertyName(ref reader);
                    return true;

                case JsonTokenType.EndObject:
                case JsonTokenType.EndArray:
                    return OnEnd();

                default:
                    return OnValue(ref reader, bufferOffset);
            }
        }

        /// <summary>Classifies a property for the replay and the pruned document, and writes its name when kept.</summary>
        /// <param name="reader">The reader, on the property name.</param>
        private void OnPropertyName(ref Utf8JsonReader reader)
        {
            ref var frame = ref _frames[_count - 1];

            // The first property of a namespace-scope node's location shows that the location is not empty
            if (frame.Role == PruneRole.ScopedLocation)
            {
                _frames[_count - 2].LocIsNonEmpty = true;
                frame.Role = PruneRole.Plain;
            }

            // The replay handles a node's id, kind, and own location itself; every other value is traversed
            if (frame.ReplayIgnored)
            {
                frame.PendingReplay = ReplayProperty.Ignored;
            }
            else if (reader.ValueTextEquals("id"u8))
            {
                frame.PendingReplay = ReplayProperty.Id;
            }
            else if (reader.ValueTextEquals("kind"u8))
            {
                frame.PendingReplay = ReplayProperty.Kind;
            }
            else if (reader.ValueTextEquals("loc"u8))
            {
                frame.PendingReplay = frame.HasNodeId && frame.HasNodeKind
                    ? ReplayProperty.NodeLocation
                    : ReplayProperty.EarlyNodeLocation;
            }
            else
            {
                frame.PendingReplay = ReplayProperty.Value;
            }

            // Only the properties of the root and of namespace-scope nodes can be pruned
            frame.PendingValue = frame.Emit && frame.Role is PruneRole.Root or PruneRole.Scoped
                ? ClassifyNodeProperty(ref reader, ref frame)
                : PruneValue.Copy;

            if (frame.Emit && frame.PendingValue != PruneValue.Drop)
            {
                _output.WritePropertyName(ref frame.NeedsComma, reader.ValueSpan);
            }
        }

        /// <summary>Decides how a property of the root or of a namespace-scope node is written.</summary>
        /// <param name="reader">The reader, on the property name.</param>
        /// <param name="frame">The node's frame.</param>
        /// <returns>How the property's value is written.</returns>
        private PruneValue ClassifyNodeProperty(ref Utf8JsonReader reader, ref PruneFrame frame)
        {
            if (reader.ValueTextEquals("inner"u8))
            {
                return DecideInner(ref frame);
            }

            if (frame.Role == PruneRole.Scoped)
            {
                if (reader.ValueTextEquals("loc"u8))
                {
                    return PruneValue.ScopedLocation;
                }

                if (reader.ValueTextEquals("name"u8))
                {
                    return PruneValue.ScopedName;
                }
            }

            return PruneValue.Copy;
        }

        /// <summary>Decides how the <c>inner</c> array of the root or of a namespace-scope node is written.</summary>
        /// <param name="frame">The node's frame, with the properties read before <c>inner</c>.</param>
        /// <returns>How the <c>inner</c> value is written.</returns>
        private PruneValue DecideInner(ref PruneFrame frame)
        {
            // The root, namespaces, and extern blocks hold namespace-scope nodes; the walk skips a
            // namespace with a reserved name whole
            if (frame.Role == PruneRole.Root)
            {
                return PruneValue.ScopedElements;
            }

            if (frame.NodeKind is NamespaceDeclKind or LinkageSpecDeclKind)
            {
                return frame.NodeKind == NamespaceDeclKind && frame.Name is { } name && IsReservedIdentifier(name)
                    ? PruneValue.Drop
                    : PruneValue.ScopedElements;
            }

            // A node not known to be in a file that is not owned is written whole
            if (!IsKnownNotOwned(ref frame))
            {
                return PruneValue.Copy;
            }

            // A template wrapper keeps its children, reduced in turn; any other node loses its children
            parser._stubIds.Add(frame.NodeId!);
            return frame.NodeKind is "ClassTemplateDecl" or "FunctionTemplateDecl" or "VarTemplateDecl"
                ? PruneValue.ScopedElements
                : PruneValue.Drop;
        }

        /// <summary>
        ///     Returns whether <see cref="UpdateCurrentFile"/> will treat a namespace-scope node as being in
        ///     a file that is not owned: a declaration the walk enters, with a non-empty location whose
        ///     attribution is complete, and no recorded origin for its id.
        /// </summary>
        /// <remarks>
        ///     Until the node's own location is replayed and its <c>id</c> and <c>kind</c> are read, in
        ///     either order, its origin cannot have been recorded, so a missing origin says nothing about
        ///     ownership; such a node is not known to be outside the owned files and is written whole.
        /// </remarks>
        /// <param name="frame">The node's frame.</param>
        /// <returns><see langword="true"/> when the node is known not to be owned.</returns>
        private bool IsKnownNotOwned(ref PruneFrame frame) =>
            frame.NodeId != null &&
            IsWalkedDeclarationKind(frame.NodeKind) &&
            frame.LocIsNonEmpty &&
            frame.LocationAttributed &&
            !parser._nodeOrigins.ContainsKey(frame.NodeId);

        /// <summary>Replays and writes a value token, opening a frame for an array or object.</summary>
        /// <param name="reader">The reader, on the value token.</param>
        /// <param name="bufferOffset">The absolute file offset of the reader's first byte.</param>
        /// <returns><see langword="false"/> when the value is a root scalar, which ends the document.</returns>
        private bool OnValue(ref Utf8JsonReader reader, long bufferOffset)
        {
            var token = reader.TokenType;
            var isContainer = token is JsonTokenType.StartObject or JsonTokenType.StartArray;
            bool emit;
            PruneRole role;
            bool inSkippedSubtree;
            bool replayIgnored;
            if (_count == 0)
            {
                // The root: an object is the translation unit, anything else is written as it is
                emit = true;
                role = token == JsonTokenType.StartObject ? PruneRole.Root : PruneRole.Plain;
                inSkippedSubtree = false;
                replayIgnored = ReplayValue(ref reader, bufferOffset, -1, ReplayProperty.Value);
            }
            else
            {
                ref var parent = ref _frames[_count - 1];
                if (parent.IsArray)
                {
                    // An element: the objects of a scoped inner array are namespace-scope nodes
                    emit = parent.Emit;
                    if (emit)
                    {
                        _output.WriteSeparator(ref parent.NeedsComma);
                    }

                    role = parent.Role == PruneRole.ScopedElements && token == JsonTokenType.StartObject
                        ? PruneRole.Scoped
                        : PruneRole.Plain;
                }
                else
                {
                    // A property value: its role follows the decision made at the property name
                    emit = parent.Emit && parent.PendingValue != PruneValue.Drop;
                    role = (parent.PendingValue, token) switch
                    {
                        (PruneValue.ScopedElements, JsonTokenType.StartArray) => PruneRole.ScopedElements,
                        (PruneValue.ScopedLocation, JsonTokenType.StartObject) => PruneRole.ScopedLocation,
                        _ => PruneRole.Plain,
                    };
                    if (parent.PendingValue == PruneValue.ScopedName && token == JsonTokenType.String)
                    {
                        parent.Name = reader.GetString();
                    }
                }

                // An array element is replayed as a value, unless the whole array is skipped by the replay
                inSkippedSubtree = parent.IsSkippedSubtree;
                var replay = parent.PendingReplay;
                if (parent.IsArray)
                {
                    replay = parent.ReplayIgnored ? ReplayProperty.Ignored : ReplayProperty.Value;
                }

                replayIgnored = ReplayValue(ref reader, bufferOffset, _count - 1, replay);
            }

            if (emit)
            {
                _output.WriteToken(ref reader);
            }

            if (!isContainer)
            {
                return _count != 0;
            }

            Push(new PruneFrame
            {
                IsArray = token == JsonTokenType.StartArray,
                Emit = emit,
                Role = role,
                ReplayIgnored = replayIgnored,
                InSkippedSubtree = inSkippedSubtree,
                IsSkippedSubtree = inSkippedSubtree,
            });
            return true;
        }

        /// <summary>
        ///     Replays one value, as <c>ReplayLocations</c> did over the whole document: a node's
        ///     <c>id</c> and <c>kind</c> are remembered, its <c>loc</c> is replayed and recorded (once the
        ///     <c>id</c> and <c>kind</c> are read, when it comes before them), a bare
        ///     location anywhere else updates the replayed file and line, and any other array or object is
        ///     traversed.
        /// </summary>
        /// <param name="reader">The reader, on the value token.</param>
        /// <param name="bufferOffset">The absolute file offset of the reader's first byte.</param>
        /// <param name="parentIndex">The index of the parent frame, or -1 for the root.</param>
        /// <param name="property">How the value is replayed.</param>
        /// <returns><see langword="true"/> when the replay does not traverse the value's contents.</returns>
        private bool ReplayValue(ref Utf8JsonReader reader, long bufferOffset, int parentIndex, ReplayProperty property)
        {
            switch (property)
            {
                case ReplayProperty.Ignored:
                    return true;

                case ReplayProperty.Id:
                    {
                        // Only nodes outside skipped subtrees can be recorded, so only their ids are kept
                        ref var node = ref _frames[parentIndex];
                        node.HasNodeId = true;
                        node.NodeId = reader.TokenType == JsonTokenType.String && !node.InSkippedSubtree
                            ? reader.GetString()
                            : null;
                        RecordEarlyLocation(ref node);
                        return true;
                    }

                case ReplayProperty.Kind:
                    {
                        // The kind decides, before the node's location and children, whether they can need an origin
                        ref var node = ref _frames[parentIndex];
                        node.HasNodeKind = true;
                        node.NodeKind = reader.TokenType == JsonTokenType.String && !node.InSkippedSubtree
                            ? parser._kindNames.Get(ref reader)
                            : null;
                        node.IsSkippedSubtree = node.InSkippedSubtree || !IsWalkedDeclarationKind(node.NodeKind);
                        RecordEarlyLocation(ref node);
                        return true;
                    }

                case ReplayProperty.NodeLocation:
                    {
                        ref var node = ref _frames[parentIndex];
                        if (reader.TokenType == JsonTokenType.StartObject)
                        {
                            if (parser.ReplayNodeLocation(ref reader, bufferOffset) is { } location)
                            {
                                parser.RecordNodeOrigin(location, node.NodeId, node.NodeKind, node.IsSkippedSubtree);
                            }

                            node.LocationAttributed = true;
                        }

                        return true;
                    }

                case ReplayProperty.EarlyNodeLocation:
                    {
                        // The location moves the replayed state now, in document order; the origin waits
                        // for the id and kind (a non-object is handled like any other value)
                        if (reader.TokenType != JsonTokenType.StartObject)
                        {
                            return false;
                        }

                        ref var node = ref _frames[parentIndex];
                        var location = parser.ReplayNodeLocation(ref reader, bufferOffset);
                        if (!node.HasEarlyLocation)
                        {
                            node.HasEarlyLocation = true;
                            node.EarlyLocation = location;
                        }

                        return true;
                    }

                default:
                    return reader.TokenType == JsonTokenType.StartObject && parser.TryReplayBareLocation(ref reader, bufferOffset);
            }
        }

        /// <summary>
        ///     Records the origin of a node whose own <c>loc</c> came before its <c>id</c> and <c>kind</c>,
        ///     once both are read, from the attribution saved when the location was replayed.
        /// </summary>
        /// <param name="node">The node's frame.</param>
        private void RecordEarlyLocation(ref PruneFrame node)
        {
            if (!node.HasEarlyLocation || !node.HasNodeId || !node.HasNodeKind || node.LocationAttributed)
            {
                return;
            }

            if (node.EarlyLocation is { } location)
            {
                parser.RecordNodeOrigin(location, node.NodeId, node.NodeKind, node.IsSkippedSubtree);
            }

            node.LocationAttributed = true;
        }

        /// <summary>Closes the innermost array or object.</summary>
        /// <returns><see langword="false"/> when the root value is complete.</returns>
        private bool OnEnd()
        {
            var frame = _frames[--_count];
            if (frame.Emit)
            {
                _output.WriteEnd(frame.IsArray);
            }

            return _count != 0;
        }

        /// <summary>Opens a frame, growing the frame array as needed.</summary>
        /// <param name="frame">The new frame.</param>
        private void Push(PruneFrame frame)
        {
            if (_count == _frames.Length)
            {
                Array.Resize(ref _frames, _frames.Length * 2);
            }

            _frames[_count++] = frame;
        }
    }

    /// <summary>
    ///     Writes the pruned document token by token, with the original bytes of every string, number,
    ///     and property name.
    /// </summary>
    /// <remarks>
    ///     The tokens come from a validating <see cref="Utf8JsonReader"/>, so copying their raw bytes
    ///     (escapes included) and adding only structure and separators yields valid JSON whose values
    ///     read back identically to the original's.
    /// </remarks>
    private sealed class PrunedJsonWriter
    {
        /// <summary>The written bytes, followed by free capacity.</summary>
        private byte[] _buffer = new byte[InitialPrunedDocumentBytes];

        /// <summary>The number of bytes written.</summary>
        private int _length;

        /// <summary>Gets the bytes written so far.</summary>
        public ReadOnlyMemory<byte> WrittenMemory => _buffer.AsMemory(0, _length);

        /// <summary>Writes a comma when one is needed before the next item of a container.</summary>
        /// <param name="needsComma">The container's comma flag; set afterwards.</param>
        public void WriteSeparator(ref bool needsComma)
        {
            if (needsComma)
            {
                Append((byte)',');
            }

            needsComma = true;
        }

        /// <summary>Writes a property name with its raw (escaped) bytes, preceded by a comma when needed.</summary>
        /// <param name="needsComma">The object's comma flag.</param>
        /// <param name="rawName">The name's bytes as they appear between the quotes.</param>
        public void WritePropertyName(ref bool needsComma, ReadOnlySpan<byte> rawName)
        {
            WriteSeparator(ref needsComma);
            Append((byte)'"');
            Append(rawName);
            Append("\":"u8);
        }

        /// <summary>Writes a value token: the start of an array or object, or a scalar with its raw bytes.</summary>
        /// <param name="reader">The reader, on the token.</param>
        public void WriteToken(ref Utf8JsonReader reader)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                    Append((byte)'{');
                    break;

                case JsonTokenType.StartArray:
                    Append((byte)'[');
                    break;

                case JsonTokenType.String:
                    Append((byte)'"');
                    Append(reader.ValueSpan);
                    Append((byte)'"');
                    break;

                default:
                    // Numbers, true, false, and null: their bytes are the token itself
                    Append(reader.ValueSpan);
                    break;
            }
        }

        /// <summary>Writes the end of an array or object.</summary>
        /// <param name="isArray">Whether an array is closed.</param>
        public void WriteEnd(bool isArray) => Append(isArray ? (byte)']' : (byte)'}');

        /// <summary>Appends one byte.</summary>
        /// <param name="value">The byte.</param>
        private void Append(byte value)
        {
            EnsureCapacity(1);
            _buffer[_length++] = value;
        }

        /// <summary>Appends bytes.</summary>
        /// <param name="value">The bytes.</param>
        private void Append(ReadOnlySpan<byte> value)
        {
            EnsureCapacity(value.Length);
            value.CopyTo(_buffer.AsSpan(_length));
            _length += value.Length;
        }

        /// <summary>Grows the buffer so that <paramref name="count"/> more bytes fit.</summary>
        /// <param name="count">The number of bytes about to be written.</param>
        private void EnsureCapacity(int count)
        {
            var needed = checked(_length + count);
            if (needed > _buffer.Length)
            {
                Array.Resize(ref _buffer, Math.Max(needed, (int)Math.Min(Array.MaxLength, _buffer.Length * 2L)));
            }
        }
    }

    // =========================================================================
    // Streaming location replay
    // =========================================================================

    /// <summary>The outcome of inspecting a JSON object as a location.</summary>
    private enum ProbeStatus
    {
        /// <summary>The object continues past the data available, so it must be inspected again with more.</summary>
        Incomplete,

        /// <summary>The object is not a bare location.</summary>
        NotLocation,

        /// <summary>The object is a bare location.</summary>
        Location,
    }

    /// <summary>The parts of a clang bare location that the replay uses.</summary>
    /// <param name="Offset">The byte offset; -1 when the object is not a bare location.</param>
    /// <param name="File">The printed <c>file</c>, or <see langword="null"/> when it was not printed (it did not change).</param>
    /// <param name="Line">The printed <c>line</c>, or <see langword="null"/> when it was not printed.</param>
    /// <param name="IsMacroArgExpansion">Whether the object has <c>isMacroArgExpansion: true</c>.</param>
    private readonly record struct BareLocation(int Offset, string? File, int? Line, bool IsMacroArgExpansion);

    /// <summary>A <c>spellingLoc</c> or <c>expansionLoc</c> property of a node location, in printed order.</summary>
    /// <param name="IsExpansion">Whether the property is <c>expansionLoc</c> rather than <c>spellingLoc</c>.</param>
    /// <param name="IsObject">Whether the property's value is an object.</param>
    /// <param name="Status">Whether the value is a bare location.</param>
    /// <param name="Location">The value's location parts.</param>
    private readonly record struct LocationPart(bool IsExpansion, bool IsObject, ProbeStatus Status, BareLocation Location);

    /// <summary>
    ///     Inspects the object at the reader as a clang bare location, without changing any state.
    /// </summary>
    /// <remarks>
    ///     A bare location is an object whose first property is a numeric <c>offset</c> that fits an
    ///     <see cref="int"/>, with <c>col</c> and <c>tokLen</c>; its <c>file</c> and <c>line</c> are taken
    ///     when printed as a string and as a number that fits an <see cref="int"/>, and are ignored when
    ///     printed as another JSON type, as is an <c>offset</c> of another type, so that a change to clang's
    ///     output cannot fail the parse. <c>presumedFile</c> and <c>includedFrom</c> are ignored, as clang does not
    ///     de-duplicate them with the file and line. When <paramref name="parts"/> is given (a node's own
    ///     location), its <c>spellingLoc</c> and <c>expansionLoc</c> values are inspected too, in order.
    ///     The reader is advanced through the whole object, unless <paramref name="stopIfNotLocation"/>
    ///     ends the inspection at a first property that rules a bare location out.
    /// </remarks>
    /// <param name="reader">A reader on the object's start; advanced as the object is read.</param>
    /// <param name="stopIfNotLocation">Whether to stop as soon as the object cannot be a bare location.</param>
    /// <param name="parts">Receives the location parts of a node location, or <see langword="null"/>.</param>
    /// <param name="location">Receives the location when <see cref="ProbeStatus.Location"/> is returned.</param>
    /// <returns>Whether the object is a bare location, or <see cref="ProbeStatus.Incomplete"/> when the data ends first.</returns>
    /// <exception cref="InvalidOperationException">Thrown when <c>file</c> holds a string that cannot be decoded (an escaped lone surrogate).</exception>
    private static ProbeStatus ReadLocationObject(
        ref Utf8JsonReader reader,
        bool stopIfNotLocation,
        List<LocationPart>? parts,
        out BareLocation location)
    {
        location = new BareLocation(-1, null, null, false);
        var depth = reader.CurrentDepth;
        var isFirst = true;
        var isCandidate = false;
        var offset = -1;
        var fields = default(LocationFields);
        while (true)
        {
            if (!reader.Read())
            {
                return ProbeStatus.Incomplete;
            }

            if (reader.TokenType == JsonTokenType.EndObject && reader.CurrentDepth == depth)
            {
                break;
            }

            // The first property must be a numeric offset that fits an int
            if (isFirst)
            {
                isFirst = false;
                if (reader.ValueTextEquals("offset"u8))
                {
                    if (!reader.Read())
                    {
                        return ProbeStatus.Incomplete;
                    }

                    // An offset of another JSON type is not a location's; a nested value is skipped whole
                    isCandidate = reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out offset);
                    if (!isCandidate && stopIfNotLocation)
                    {
                        return ProbeStatus.NotLocation;
                    }

                    if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray && !reader.TrySkip())
                    {
                        return ProbeStatus.Incomplete;
                    }

                    continue;
                }

                if (stopIfNotLocation)
                {
                    return ProbeStatus.NotLocation;
                }
            }

            var status = ReadLocationProperty(ref reader, isCandidate, parts, ref fields);
            if (status == ProbeStatus.Incomplete)
            {
                return status;
            }
        }

        if (!isCandidate || !fields.HasColumn || !fields.HasTokenLength)
        {
            location = new BareLocation(-1, null, null, fields.IsMacroArgExpansion);
            return ProbeStatus.NotLocation;
        }

        location = new BareLocation(offset, fields.File, fields.Line, fields.IsMacroArgExpansion);
        return ProbeStatus.Location;
    }

    /// <summary>The fields of a location object that <see cref="ReadLocationProperty"/> has read so far.</summary>
    private struct LocationFields
    {
        /// <summary>The <c>file</c> read so far.</summary>
        public string? File;

        /// <summary>The <c>line</c> read so far.</summary>
        public int? Line;

        /// <summary>Whether a <c>col</c> was read.</summary>
        public bool HasColumn;

        /// <summary>Whether a <c>tokLen</c> was read.</summary>
        public bool HasTokenLength;

        /// <summary>Whether <c>isMacroArgExpansion</c> was last read as <see langword="true"/>.</summary>
        public bool IsMacroArgExpansion;
    }

    /// <summary>Reads one property of a location object for <see cref="ReadLocationObject"/>.</summary>
    /// <param name="reader">A reader on the property name; advanced past its value.</param>
    /// <param name="isCandidate">Whether the object started with a valid <c>offset</c>, so its <c>file</c> and <c>line</c> are read.</param>
    /// <param name="parts">Receives <c>spellingLoc</c> and <c>expansionLoc</c> parts, or <see langword="null"/> to skip them.</param>
    /// <param name="fields">The fields read so far; updated with the property's value.</param>
    /// <returns><see cref="ProbeStatus.Incomplete"/> when the data ends first; otherwise <see cref="ProbeStatus.NotLocation"/>.</returns>
    private static ProbeStatus ReadLocationProperty(
        ref Utf8JsonReader reader,
        bool isCandidate,
        List<LocationPart>? parts,
        ref LocationFields fields)
    {
        var name = LocationPropertyName.Other;
        if (reader.ValueTextEquals("file"u8))
        {
            name = LocationPropertyName.File;
        }
        else if (reader.ValueTextEquals("line"u8))
        {
            name = LocationPropertyName.Line;
        }
        else if (reader.ValueTextEquals("col"u8))
        {
            fields.HasColumn = true;
        }
        else if (reader.ValueTextEquals("tokLen"u8))
        {
            fields.HasTokenLength = true;
        }
        else if (reader.ValueTextEquals("isMacroArgExpansion"u8))
        {
            name = LocationPropertyName.MacroArgExpansion;
        }
        else if (parts != null && reader.ValueTextEquals("spellingLoc"u8))
        {
            name = LocationPropertyName.Spelling;
        }
        else if (parts != null && reader.ValueTextEquals("expansionLoc"u8))
        {
            name = LocationPropertyName.Expansion;
        }

        if (!reader.Read())
        {
            return ProbeStatus.Incomplete;
        }

        // A file or line of another JSON type is ignored, as if it were not printed
        switch (name)
        {
            case LocationPropertyName.File when isCandidate && reader.TokenType == JsonTokenType.String:
                fields.File = reader.GetString();
                break;

            case LocationPropertyName.Line when isCandidate && reader.TokenType == JsonTokenType.Number:
                if (reader.TryGetInt32(out var lineValue))
                {
                    fields.Line = lineValue;
                }

                break;

            case LocationPropertyName.MacroArgExpansion:
                fields.IsMacroArgExpansion = reader.TokenType == JsonTokenType.True;
                break;

            case LocationPropertyName.Spelling:
            case LocationPropertyName.Expansion:
                return ReadLocationPart(ref reader, name == LocationPropertyName.Expansion, parts!);
        }

        // Skip a nested array or object that is not inspected (such as includedFrom)
        return reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray && !reader.TrySkip()
            ? ProbeStatus.Incomplete
            : ProbeStatus.NotLocation;
    }

    /// <summary>Reads a <c>spellingLoc</c> or <c>expansionLoc</c> value into <paramref name="parts"/>.</summary>
    /// <param name="reader">A reader on the value; advanced past it.</param>
    /// <param name="isExpansion">Whether the value is the <c>expansionLoc</c>.</param>
    /// <param name="parts">Receives the part.</param>
    /// <returns><see cref="ProbeStatus.Incomplete"/> when the data ends first; otherwise <see cref="ProbeStatus.NotLocation"/>.</returns>
    private static ProbeStatus ReadLocationPart(ref Utf8JsonReader reader, bool isExpansion, List<LocationPart> parts)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            parts.Add(new LocationPart(isExpansion, false, ProbeStatus.NotLocation, new BareLocation(-1, null, null, false)));
            return reader.TokenType == JsonTokenType.StartArray && !reader.TrySkip()
                ? ProbeStatus.Incomplete
                : ProbeStatus.NotLocation;
        }

        var status = ReadLocationObject(ref reader, stopIfNotLocation: false, parts: null, out var location);
        if (status == ProbeStatus.Incomplete)
        {
            return status;
        }

        parts.Add(new LocationPart(isExpansion, true, status, location));
        return ProbeStatus.NotLocation;
    }

    /// <summary>The location properties that <see cref="ReadLocationProperty"/> reads the value of.</summary>
    private enum LocationPropertyName
    {
        /// <summary>A property whose value is skipped.</summary>
        Other,

        /// <summary>The <c>file</c> property.</summary>
        File,

        /// <summary>The <c>line</c> property.</summary>
        Line,

        /// <summary>The <c>isMacroArgExpansion</c> property.</summary>
        MacroArgExpansion,

        /// <summary>The <c>spellingLoc</c> property of a node location.</summary>
        Spelling,

        /// <summary>The <c>expansionLoc</c> property of a node location.</summary>
        Expansion,
    }

    /// <summary>
    ///     Inspects the object at the reader as a location, reading it again from the temporary file
    ///     when it crosses the end of the reader's buffer.
    /// </summary>
    /// <param name="reader">The reader, on the object's start; not moved (a copy is advanced).</param>
    /// <param name="bufferOffset">The absolute file offset of the reader's first byte.</param>
    /// <param name="parts">Receives the parts of a node location (cleared first), or <see langword="null"/> for any other object.</param>
    /// <param name="location">Receives the location when <see cref="ProbeStatus.Location"/> is returned.</param>
    /// <returns><see cref="ProbeStatus.Location"/> or <see cref="ProbeStatus.NotLocation"/>.</returns>
    /// <exception cref="JsonException">Thrown when the object is not valid JSON or the output ends inside it.</exception>
    private ProbeStatus ProbeLocation(ref Utf8JsonReader reader, long bufferOffset, List<LocationPart>? parts, out BareLocation location)
    {
        // Most locations are inside the buffer: inspect them on a copy of the reader
        parts?.Clear();
        var probe = reader;
        var status = ReadLocationObject(ref probe, parts == null, parts, out location);
        if (status != ProbeStatus.Incomplete)
        {
            return status;
        }

        // A location that crosses the end of the buffer is read again from the file, with a fresh
        // reader that starts at the object, reading more until the object is complete
        var start = bufferOffset + reader.TokenStartIndex;
        var length = _spool!.Length;
        var size = (long)ProbeReadBytes;
        while (true)
        {
            var count = (int)Math.Min(size, length - start);
            var bytes = new byte[count];
            _spool.ReadExactly(bytes, start);
            var isFinal = start + count >= length;
            var fileReader = new Utf8JsonReader(bytes, isFinal, new JsonReaderState(AstReaderOptions));
            fileReader.Read();
            parts?.Clear();
            status = ReadLocationObject(ref fileReader, parts == null, parts, out location);
            if (status != ProbeStatus.Incomplete)
            {
                return status;
            }

            if (isFinal)
            {
                throw new JsonException("The clang JSON AST output ended inside a location.");
            }

            size = Math.Min(size * 4, Array.MaxLength);
        }
    }

    /// <summary>
    ///     Applies a bare location to the replayed state: its <c>file</c> and <c>line</c>, when printed,
    ///     become the last printed file and line.
    /// </summary>
    /// <param name="location">The bare location.</param>
    private void ApplyBareLocation(BareLocation location)
    {
        // Ownership is recomputed only when the file changes, which is far rarer than locations
        if (location.File != null && !string.Equals(location.File, _replayFile, StringComparison.Ordinal))
        {
            _replayFile = location.File;
            _replayFileOwned = IsOwned(location.File);
        }

        if (location.Line is { } newLine)
        {
            _replayLine = newLine;
        }
    }

    /// <summary>
    ///     Replays the object at the reader when it is a bare location (the <c>begin</c> or <c>end</c> of a
    ///     range, or a location nested in any other value).
    /// </summary>
    /// <param name="reader">The reader, on the object's start; not moved.</param>
    /// <param name="bufferOffset">The absolute file offset of the reader's first byte.</param>
    /// <returns><see langword="true"/> when the object is a bare location, whose contents need no traversal.</returns>
    private bool TryReplayBareLocation(ref Utf8JsonReader reader, long bufferOffset)
    {
        if (ProbeLocation(ref reader, bufferOffset, null, out var location) != ProbeStatus.Location)
        {
            return false;
        }

        ApplyBareLocation(location);
        return true;
    }

    /// <summary>
    ///     The replayed attribution of a node's own <c>loc</c> object: the state right after the whole
    ///     location, kept so the node's origin can be recorded once its <c>id</c> and <c>kind</c> are known.
    /// </summary>
    /// <param name="File">The replayed file after the location.</param>
    /// <param name="Line">The replayed line after the location.</param>
    /// <param name="FileOwned">Whether <paramref name="File"/> is owned.</param>
    /// <param name="Offset">The byte offset of the attributed location, or -1 when it has none.</param>
    /// <param name="FromMacro">Whether the location has an expansion location (the node comes from a macro).</param>
    /// <param name="FromMacroArgument">Whether the expansion location is a macro argument expansion.</param>
    /// <param name="FixedMacroName">Whether the name is fixed by the body of a macro of a header that is not owned.</param>
    private readonly record struct NodeLocationReplay(
        string File,
        int Line,
        bool FileOwned,
        int Offset,
        bool FromMacro,
        bool FromMacroArgument,
        bool FixedMacroName);

    /// <summary>
    ///     Replays a node's own <c>loc</c> object and returns its attribution, for
    ///     <see cref="RecordNodeOrigin"/>.
    /// </summary>
    /// <remarks>
    ///     A macro location prints its spelling location and then its expansion location, so right after
    ///     the whole <c>loc</c> is replayed the state is the declaration's attribution: the outermost macro
    ///     use. The replayed file right after the spelling location is where the name is written. The
    ///     location is always replayed, because every printed location moves clang's de-duplication state.
    ///     An empty location (<c>{}</c>) prints nothing and moves nothing.
    /// </remarks>
    /// <param name="reader">The reader, on the start of the <c>loc</c> object; not moved.</param>
    /// <param name="bufferOffset">The absolute file offset of the reader's first byte.</param>
    /// <returns>The attribution, or <see langword="null"/> when the object holds no location.</returns>
    private NodeLocationReplay? ReplayNodeLocation(ref Utf8JsonReader reader, long bufferOffset)
    {
        var fromMacro = false;
        var fromMacroArgument = false;
        string? spellingFile = null;
        var spellingOwned = false;
        int offset;
        if (ProbeLocation(ref reader, bufferOffset, _locationParts, out var bare) == ProbeStatus.Location)
        {
            ApplyBareLocation(bare);
            offset = bare.Offset;
        }
        else
        {
            // Replay the spelling and expansion locations in the order they are printed
            offset = -1;
            var hasLocation = false;
            foreach (var part in _locationParts)
            {
                var isLocation = part.Status == ProbeStatus.Location;
                if (isLocation)
                {
                    ApplyBareLocation(part.Location);
                    hasLocation = true;
                }

                if (part.IsExpansion)
                {
                    fromMacro = true;
                    fromMacroArgument = part.IsObject && part.Location.IsMacroArgExpansion;
                    offset = isLocation ? part.Location.Offset : -1;
                }
                else
                {
                    spellingFile = _replayFile;
                    spellingOwned = _replayFileOwned;
                }
            }

            if (!hasLocation)
            {
                return null;
            }
        }

        // A name from the body of an undocumented header's macro is fixed by the framework, not chosen
        // by the macro user; pasted names (spelled in the scratch space) and macro arguments are chosen
        var fixedMacroName = fromMacro && !fromMacroArgument && !spellingOwned &&
            !string.Equals(spellingFile, ScratchSpaceFile, StringComparison.Ordinal);
        return new NodeLocationReplay(_replayFile, _replayLine, _replayFileOwned, offset, fromMacro, fromMacroArgument, fixedMacroName);
    }

    /// <summary>
    ///     Records the <see cref="NodeOrigin"/> of a node whose own location was replayed (and, for a
    ///     declaration produced by a macro, its macro use site) when the node is a declaration the walk
    ///     can enter in an owned file.
    /// </summary>
    /// <remarks>
    ///     The recording is skipped for nodes the walk never looks up, so the stored origins follow the
    ///     documented declarations rather than function bodies.
    /// </remarks>
    /// <param name="location">The replayed attribution of the node's <c>loc</c>.</param>
    /// <param name="nodeId">The node's <c>id</c>, or <see langword="null"/> when it is not a string (or not kept).</param>
    /// <param name="nodeKind">The node's <c>kind</c>, or <see langword="null"/> when it is not a string (or not kept).</param>
    /// <param name="isSkipped">
    ///     Whether the node is not a walked declaration kind or is nested inside a node the walk never
    ///     enters (a statement, expression, type, attribute, comment, or parameter).
    /// </param>
    private void RecordNodeOrigin(in NodeLocationReplay location, string? nodeId, string? nodeKind, bool isSkipped)
    {
        // Only declarations the walk can enter, in owned files, are recorded: comments, parameters,
        // and declarations inside function bodies or initializers are never looked up
        if (isSkipped || !location.FileOwned || nodeId == null || nodeKind == null)
        {
            return;
        }

        _nodeOrigins.TryAdd(
            nodeId,
            new NodeOrigin(location.File, location.Line, location.Offset, location.FromMacro, location.FixedMacroName));
        if (location.FromMacro && location.Offset >= 0)
        {
            _useSites.Add((location.File, location.Offset));
            if (location.FromMacroArgument && IsDocumentedDeclarationKind(nodeKind))
            {
                _argumentNamedUseSites.Add((location.File, location.Offset));
            }
        }
    }

    /// <summary>
    ///     Returns the string value of a JSON string token, allocating each distinct ASCII value once.
    /// </summary>
    /// <remarks>
    ///     Node kinds repeat millions of times in a large dump, and every node id is compared with the
    ///     wanted ids of the declaration search; decoding them into a reused character buffer and looking
    ///     them up avoids a new string for each. Escaped, non-ASCII, or long
    ///     values fall back to <see cref="Utf8JsonReader.GetString"/>. Not thread-safe.
    /// </remarks>
    private sealed class AsciiStringTable
    {
        /// <summary>The distinct values seen so far.</summary>
        private readonly HashSet<string> _values = new(StringComparer.Ordinal);

        /// <summary>The span-keyed view of <see cref="_values"/>.</summary>
        private readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> _lookup;

        /// <summary>Creates an empty table.</summary>
        public AsciiStringTable() => _lookup = _values.GetAlternateLookup<ReadOnlySpan<char>>();

        /// <summary>Returns the value of the string token at the reader.</summary>
        /// <param name="reader">The reader, on a string token.</param>
        /// <returns>The string value.</returns>
        public string Get(ref Utf8JsonReader reader)
        {
            Span<char> chars = stackalloc char[MaxInternedTokenBytes];
            if (!TryDecodeAscii(reader.ValueSpan, reader.ValueIsEscaped, chars, out var length))
            {
                return reader.GetString()!;
            }

            var key = chars[..length];
            if (!_lookup.TryGetValue(key, out var value))
            {
                value = new string(key);
                _values.Add(value);
            }

            return value;
        }

        /// <summary>Returns whether the string token at the reader is one of the values added so far.</summary>
        /// <param name="reader">The reader, on a string token.</param>
        /// <returns><see langword="true"/> when the value is in the table.</returns>
        public bool Contains(ref Utf8JsonReader reader)
        {
            Span<char> chars = stackalloc char[MaxInternedTokenBytes];
            return TryDecodeAscii(reader.ValueSpan, reader.ValueIsEscaped, chars, out var length)
                ? _lookup.Contains(chars[..length])
                : _values.Contains(reader.GetString()!);
        }

        /// <summary>Adds a value.</summary>
        /// <param name="value">The value.</param>
        public void Add(string value) => _values.Add(value);

        /// <summary>Decodes a short, unescaped ASCII string token into a character buffer.</summary>
        /// <param name="raw">The token's bytes, as they appear between the quotes.</param>
        /// <param name="isEscaped">Whether the token contains escape sequences.</param>
        /// <param name="chars">The buffer, <see cref="MaxInternedTokenBytes"/> long.</param>
        /// <param name="length">Receives the number of characters.</param>
        /// <returns><see langword="false"/> when the token is escaped, non-ASCII, or too long.</returns>
        private static bool TryDecodeAscii(ReadOnlySpan<byte> raw, bool isEscaped, Span<char> chars, out int length)
        {
            length = raw.Length;
            if (isEscaped || raw.Length > chars.Length)
            {
                return false;
            }

            for (var i = 0; i < raw.Length; i++)
            {
                if (raw[i] >= 0x80)
                {
                    return false;
                }

                chars[i] = (char)raw[i];
            }

            return true;
        }
    }

    // =========================================================================
    // Pass 2: base declarations from the temporary file
    // =========================================================================

    /// <summary>
    ///     Reads back from the temporary file the declarations with the given ids that the pruned
    ///     document leaves out, each with the class that declares it, and returns their roots.
    /// </summary>
    /// <remarks>
    ///     Only needed for a using-declaration in an owned class that names a member of a base class in a
    ///     header that is not owned: clang versions that do not copy the member into the using-declaration
    ///     need the member itself, and every version needs the class that declares it, for the access of
    ///     an inherited constructor (see <see cref="RecordMemberAccess"/>). One more forward-only pass over
    ///     the file finds, among the nodes reachable through <c>inner</c> arrays, those that the
    ///     declaration index would take (a candidate kind, a string <c>id</c> in the set, and a
    ///     <c>range</c>), and the byte range of each one's parent class (or of the node itself when its
    ///     parent is not a class). Each range is parsed into its own small document, kept until
    ///     <see cref="ReleaseDeclarationDocuments"/>. The roots are returned in document order.
    /// </remarks>
    /// <param name="ids">The ids of the declarations wanted.</param>
    /// <returns>The roots of the extracted documents, in document order.</returns>
    /// <exception cref="JsonException">Thrown when the output is not valid JSON.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the temporary file cannot be read.</exception>
    private List<JsonElement> ExtractDeclarations(IReadOnlySet<string> ids)
    {
        var locator = new AstDeclarationLocator(this, ids);
        ReadSpool(_spool!, locator);

        var roots = new List<JsonElement>();
        foreach (var (start, end) in locator.Ranges.Distinct().OrderBy(range => range.Start))
        {
            var bytes = new byte[end - start];
            _spool!.ReadExactly(bytes, start);
            var document = JsonDocument.Parse(bytes, AstDocumentOptions);
            _declarationDocuments.Add(document);
            roots.Add(document.RootElement);
        }

        return roots;
    }

    /// <summary>Disposes the documents read back by <see cref="ExtractDeclarations"/>.</summary>
    private void ReleaseDeclarationDocuments()
    {
        foreach (var document in _declarationDocuments)
        {
            document.Dispose();
        }

        _declarationDocuments.Clear();
    }

    /// <summary>One open array or object of the declaration search.</summary>
    private struct LocatorFrame
    {
        /// <summary>Whether this frame is an array rather than an object.</summary>
        public bool IsArray;

        /// <summary>Whether the declaration index reaches this container: the root, an <c>inner</c> array of such an object, or an object in such an array.</summary>
        public bool OnInnerChain;

        /// <summary>The absolute file offset of the container's first byte.</summary>
        public long Start;

        /// <summary>The property being read (objects only).</summary>
        public LocatorProperty Pending;

        /// <summary>Whether the object's <c>kind</c> is one the declaration index takes.</summary>
        public bool IsCandidateKind;

        /// <summary>Whether the object's <c>kind</c> is a class whose members' access is recorded.</summary>
        public bool IsRecord;

        /// <summary>Whether the object has a <c>range</c>.</summary>
        public bool HasRange;

        /// <summary>Whether the object's <c>id</c> is one of those wanted.</summary>
        public bool IsWanted;

        /// <summary>Whether the whole object must be extracted when it ends (a class that declares a wanted member).</summary>
        public bool ExtractOnEnd;
    }

    /// <summary>The properties the declaration search reads the value of.</summary>
    private enum LocatorProperty
    {
        /// <summary>A property whose value is only traversed.</summary>
        Other,

        /// <summary>The <c>id</c> property.</summary>
        Id,

        /// <summary>The <c>kind</c> property.</summary>
        Kind,

        /// <summary>The <c>inner</c> property.</summary>
        Inner,
    }

    /// <summary>The token visitor of pass 2: finds the byte ranges of wanted declarations and their classes.</summary>
    /// <param name="parser">The parser, for its interned kind names.</param>
    /// <param name="ids">The ids of the declarations wanted.</param>
    private sealed class AstDeclarationLocator(ClangAstParser parser, IReadOnlySet<string> ids) : IAstTokenVisitor
    {
        /// <summary>The wanted ids, looked up without allocating.</summary>
        private readonly AsciiStringTable _ids = CreateIdTable(ids);

        /// <summary>The open arrays and objects, innermost last.</summary>
        private LocatorFrame[] _frames = new LocatorFrame[64];

        /// <summary>The number of open arrays and objects.</summary>
        private int _count;

        /// <summary>Gets the absolute byte ranges (start inclusive, end exclusive) to extract.</summary>
        public List<(long Start, long End)> Ranges { get; } = [];

        /// <inheritdoc/>
        public bool OnToken(ref Utf8JsonReader reader, long bufferOffset)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.PropertyName:
                    OnPropertyName(ref reader);
                    return true;

                case JsonTokenType.EndObject:
                case JsonTokenType.EndArray:
                    return OnEnd(bufferOffset + reader.TokenStartIndex + 1);

                default:
                    return OnValue(ref reader, bufferOffset);
            }
        }

        /// <summary>Builds the lookup table of the wanted ids.</summary>
        /// <param name="ids">The ids.</param>
        /// <returns>The table.</returns>
        private static AsciiStringTable CreateIdTable(IReadOnlySet<string> ids)
        {
            var table = new AsciiStringTable();
            foreach (var id in ids)
            {
                table.Add(id);
            }

            return table;
        }

        /// <summary>Notes which property of an indexed object is being read.</summary>
        /// <param name="reader">The reader, on the property name.</param>
        private void OnPropertyName(ref Utf8JsonReader reader)
        {
            ref var frame = ref _frames[_count - 1];
            frame.Pending = LocatorProperty.Other;
            if (!frame.OnInnerChain)
            {
                return;
            }

            if (reader.ValueTextEquals("id"u8))
            {
                frame.Pending = LocatorProperty.Id;
            }
            else if (reader.ValueTextEquals("kind"u8))
            {
                frame.Pending = LocatorProperty.Kind;
            }
            else if (reader.ValueTextEquals(InnerProperty))
            {
                frame.Pending = LocatorProperty.Inner;
            }
            else if (reader.ValueTextEquals("range"u8))
            {
                frame.HasRange = true;
            }
        }

        /// <summary>Reads an indexed object's <c>id</c> or <c>kind</c>, and opens a frame for an array or object.</summary>
        /// <param name="reader">The reader, on the value token.</param>
        /// <param name="bufferOffset">The absolute file offset of the reader's first byte.</param>
        /// <returns><see langword="false"/> when the value is a root scalar.</returns>
        private bool OnValue(ref Utf8JsonReader reader, long bufferOffset)
        {
            var token = reader.TokenType;
            var onInnerChain = _count == 0;
            if (_count > 0)
            {
                ref var parent = ref _frames[_count - 1];
                if (parent.IsArray)
                {
                    onInnerChain = parent.OnInnerChain && token == JsonTokenType.StartObject;
                }
                else
                {
                    onInnerChain = parent.Pending == LocatorProperty.Inner && token == JsonTokenType.StartArray;
                    ReadNodeProperty(ref reader, ref parent);
                }
            }

            if (token is not (JsonTokenType.StartObject or JsonTokenType.StartArray))
            {
                return _count != 0;
            }

            if (_count == _frames.Length)
            {
                Array.Resize(ref _frames, _frames.Length * 2);
            }

            _frames[_count++] = new LocatorFrame
            {
                IsArray = token == JsonTokenType.StartArray,
                OnInnerChain = onInnerChain,
                Start = bufferOffset + reader.TokenStartIndex,
            };
            return true;
        }

        /// <summary>Records an indexed object's wanted <c>id</c> and the kind of declaration it is.</summary>
        /// <param name="reader">The reader, on the property value.</param>
        /// <param name="node">The object's frame.</param>
        private void ReadNodeProperty(ref Utf8JsonReader reader, ref LocatorFrame node)
        {
            if (reader.TokenType != JsonTokenType.String)
            {
                return;
            }

            if (node.Pending == LocatorProperty.Id)
            {
                node.IsWanted = _ids.Contains(ref reader);
            }
            else if (node.Pending == LocatorProperty.Kind)
            {
                var kind = parser._kindNames.Get(ref reader);
                node.IsCandidateKind = IsIndexedDeclarationKind(kind);
                node.IsRecord = kind is CxxRecordDeclKind or "ClassTemplateSpecializationDecl" or "ClassTemplatePartialSpecializationDecl";
            }
        }

        /// <summary>Closes the innermost container, recording the range of a wanted declaration or its class.</summary>
        /// <param name="end">The absolute file offset just after the container's last byte.</param>
        /// <returns><see langword="false"/> when the root value is complete.</returns>
        private bool OnEnd(long end)
        {
            var frame = _frames[--_count];
            if (!frame.IsArray && frame.OnInnerChain)
            {
                // A wanted declaration is extracted with the class whose inner array holds it, if any
                if (frame.IsWanted && frame.IsCandidateKind && frame.HasRange)
                {
                    if (_count >= 2 && _frames[_count - 1].IsArray && _frames[_count - 2].IsRecord)
                    {
                        _frames[_count - 2].ExtractOnEnd = true;
                    }
                    else
                    {
                        Ranges.Add((frame.Start, end));
                    }
                }

                if (frame.ExtractOnEnd)
                {
                    Ranges.Add((frame.Start, end));
                }
            }

            return _count != 0;
        }
    }

    /// <summary>
    ///     Returns whether a node kind is one the declaration index takes: a declaration a
    ///     using-declaration can name.
    /// </summary>
    /// <param name="kind">The node kind.</param>
    /// <returns><see langword="true"/> for a method, conversion, constructor, field, variable, function template, alias, typedef, class, or enum.</returns>
    private static bool IsIndexedDeclarationKind(string? kind) => kind is
        "CXXMethodDecl" or "CXXConversionDecl" or "CXXConstructorDecl" or "FieldDecl" or "VarDecl" or
        "FunctionTemplateDecl" or "TypeAliasDecl" or "TypedefDecl" or CxxRecordDeclKind or "EnumDecl";
}
