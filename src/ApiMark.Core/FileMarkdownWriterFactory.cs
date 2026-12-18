using System.Text;
using DemaConsulting.FileScope;

namespace ApiMark.Core;

/// <summary>
///     File-system implementation of <see cref="IMarkdownWriterFactory"/> that
///     writes output files under a configured root directory.
/// </summary>
/// <remarks>
///     This is the production implementation of the factory interface. It writes every page
///     through a FileScope trusted scope as an atomic write: the content goes to a temporary file
///     next to the page and replaces the page in one step when the emitter calls
///     <see cref="IMarkdownWriter.Complete"/>, so a reader never sees a partly written page, an
///     earlier page stays readable until then, a page whose writer is disposed without completion
///     (an emitter that throws partway) is never published, and a symbolic link, junction, or hard
///     link at the page path is replaced, never written through. Missing
///     folders are created on demand so that callers do not need to manage the directory structure
///     manually; links on the way to a page are followed, as the user's own output folder may use
///     them. Language generators should accept an injected
///     <see cref="IMarkdownWriterFactory"/> rather than instantiating this class
///     directly, enabling test doubles to be substituted without touching the disk.
///     It also remembers every page it publishes (<see cref="WrittenFiles"/>), so the tool can
///     record which pages a run owns and remove the pages an earlier run wrote but this run did
///     not (see <see cref="OutputManifest"/>). Not thread-safe: emitters write their pages from a
///     single thread, so an instance must not be shared between concurrent writers.
/// </remarks>
public sealed class FileMarkdownWriterFactory : IMarkdownWriterFactory
{
    /// <summary>UTF-8 without a byte-order mark, so pages are clean for downstream tools and diffs.</summary>
    private static readonly UTF8Encoding PageEncoding = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>The fully qualified root directory under which all output files are written.</summary>
    private readonly string _outputDirectory;

    /// <summary>
    ///     Paths of the pages published so far, relative to the output root, with <c>/</c> separators.
    ///     Ordinal, because each path is spelled exactly as the emitter asked for it.
    /// </summary>
    private readonly HashSet<string> _writtenFiles = new(StringComparer.Ordinal);

    /// <summary>
    ///     Initializes a new instance that writes files under <paramref name="outputDirectory"/>.
    /// </summary>
    /// <param name="outputDirectory">
    ///     Absolute or relative path to the root output directory; a relative path is resolved
    ///     against the working directory once, here. The directory will be created on first use if
    ///     it does not already exist. Must not be null, empty, or whitespace.
    /// </param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="outputDirectory"/> is null, empty, or whitespace, or is a path
    ///     form that cannot be resolved (a <see cref="PathException"/>, for example a Windows
    ///     drive-relative path such as <c>C:docs</c>).
    /// </exception>
    public FileMarkdownWriterFactory(string outputDirectory)
    {
        // Validate upfront so callers get a clear error rather than an obscure
        // IO exception when the first file is created
        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            throw new ArgumentException("Output directory must not be null or whitespace.", nameof(outputDirectory));
        }

        // Resolve the root once, so every page lies under the same fully qualified folder even if
        // the working directory changes later
        using var workingDirectory = Scope.Trusted();
        _outputDirectory = workingDirectory.Resolve(outputDirectory);
    }

    /// <summary>
    ///     Gets the paths of every page this factory has published, relative to the output root, with
    ///     <c>/</c> as the separator (for example <c>api.md</c> or <c>Ns/Type.md</c>).
    /// </summary>
    /// <remarks>
    ///     Each path appears once, however often the page was written. A page is listed once
    ///     <see cref="IMarkdownWriter.Complete"/> has published it, so the list names exactly the pages
    ///     this run put on disk: a page whose writer was disposed without completion (for example in a
    ///     failed run) is not listed, and its earlier content, if any, stays on disk unchanged.
    ///     The collection is a live view; it changes when a writer of this factory completes a page.
    /// </remarks>
    public IReadOnlyCollection<string> WrittenFiles => _writtenFiles;

    /// <summary>
    ///     Creates a <see cref="FileMarkdownWriter"/> that writes to
    ///     <c>{outputDirectory}/{subFolder}/{name}.md</c>.
    /// </summary>
    /// <param name="subFolder">
    ///     Subfolder path relative to the output root. Pass an empty string or
    ///     whitespace to place the file directly under the output root. Folder names are
    ///     separated by forward slashes.
    /// </param>
    /// <param name="name">File name without extension. Must not be null, empty, or whitespace.</param>
    /// <returns>
    ///     A new <see cref="FileMarkdownWriter"/> ready for write calls. The caller calls
    ///     <see cref="IMarkdownWriter.Complete"/> when the page is finished, which publishes it in one
    ///     step, and is responsible for disposing the returned writer; disposal without completion
    ///     discards the page.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="name"/> is null, empty, or whitespace.
    ///     Also thrown when <paramref name="name"/> or any <c>/</c>-separated segment of
    ///     <paramref name="subFolder"/> is not a legal file or folder name on Windows and Linux
    ///     (see <see cref="FileNameRules.IsLegalSegment"/>), or when the page path would not stay
    ///     inside the output folder (a <see cref="PathException"/> from <see cref="FsPath.ResolveUnder"/>).
    /// </exception>
    /// <exception cref="IOException">
    ///     Thrown when a folder cannot be created or the temporary file cannot be opened, for example
    ///     because a file has a folder's name.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">Thrown when the operating system denies a step.</exception>
    public IMarkdownWriter CreateMarkdown(string subFolder, string name)
    {
        // Validate the file name so IO errors are immediately attributable
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("File name must not be null or whitespace.", nameof(name));
        }

        // Defense in depth: every segment must be legal on Windows and Linux so a naming bug in an
        // emitter fails loudly and identically on every platform instead of only on Windows.
        if (!FileNameRules.IsLegalSegment(name))
        {
            throw new ArgumentException($"File name '{name}' is not a legal file name on Windows and Linux.", nameof(name));
        }

        var segments = string.IsNullOrWhiteSpace(subFolder)
            ? Array.Empty<string>()
            : subFolder.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var illegal = segments.FirstOrDefault(segment => !FileNameRules.IsLegalSegment(segment));
        if (illegal != null)
        {
            throw new ArgumentException($"Folder name '{illegal}' is not a legal folder name on Windows and Linux.", nameof(subFolder));
        }

        // Second, independent layer: FileScope refuses a rooted, device, reserved, or escaping path,
        // so the page always lies inside the output folder
        var relativePath = string.Join('/', segments.Append(name + ".md"));
        var filePath = FsPath.ResolveUnder(_outputDirectory, relativePath);

        // Open the atomic write through a trusted scope (links on the way are followed, missing
        // folders are created); the writer owns the scope, the stream, and the text writer
        var scope = Scope.Trusted(_outputDirectory);
        AtomicWriteStream? stream = null;
        try
        {
            stream = scope.OpenWriteAtomic(filePath);
            var streamWriter = new StreamWriter(stream, PageEncoding, bufferSize: -1, leaveOpen: true);

            // Remember the page only once it is published, as a '/'-separated path relative to the
            // root, so the page list names exactly the pages this run put on disk
            return new FileMarkdownWriter(streamWriter, stream, scope, () => _writtenFiles.Add(relativePath));
        }
        catch
        {
            // Nothing was handed over: discard the write and release the scope
            stream?.Dispose();
            scope.Dispose();
            throw;
        }
    }
}
