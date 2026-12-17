namespace ApiMark.Core;

/// <summary>
///     File-system implementation of <see cref="IMarkdownWriterFactory"/> that
///     writes output files under a configured root directory.
/// </summary>
/// <remarks>
///     This is the production implementation of the factory interface. It creates
///     output directories on demand so that callers do not need to manage the
///     directory structure manually. Language generators should accept an injected
///     <see cref="IMarkdownWriterFactory"/> rather than instantiating this class
///     directly, enabling test doubles to be substituted without touching the disk.
///     It also remembers every file it creates (<see cref="WrittenFiles"/>), so the tool can
///     record which pages a run owns and remove the pages an earlier run wrote but this run did
///     not (see <see cref="OutputManifest"/>). Not thread-safe: emitters write their pages from a
///     single thread, so an instance must not be shared between concurrent writers.
/// </remarks>
public sealed class FileMarkdownWriterFactory : IMarkdownWriterFactory
{
    /// <summary>The root directory under which all output files are written.</summary>
    private readonly string _outputDirectory;

    /// <summary>
    ///     Paths of the files created so far, relative to the output root, with <c>/</c> separators.
    ///     Ordinal, because each path is spelled exactly as the emitter asked for it.
    /// </summary>
    private readonly HashSet<string> _writtenFiles = new(StringComparer.Ordinal);

    /// <summary>
    ///     Initializes a new instance that writes files under <paramref name="outputDirectory"/>.
    /// </summary>
    /// <param name="outputDirectory">
    ///     Absolute or relative path to the root output directory. The directory
    ///     will be created on first use if it does not already exist. Must not be
    ///     null, empty, or whitespace.
    /// </param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="outputDirectory"/> is null, empty, or whitespace.
    /// </exception>
    public FileMarkdownWriterFactory(string outputDirectory)
    {
        // Validate upfront so callers get a clear error rather than an obscure
        // IO exception when the first file is created
        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            throw new ArgumentException("Output directory must not be null or whitespace.", nameof(outputDirectory));
        }

        _outputDirectory = outputDirectory;
    }

    /// <summary>
    ///     Gets the paths of every file this factory has created, relative to the output root, with
    ///     <c>/</c> as the separator (for example <c>api.md</c> or <c>Ns/Type.md</c>).
    /// </summary>
    /// <remarks>
    ///     Each path appears once, however often the file was created. A file is listed as soon as it
    ///     has been opened for writing, so a page that a failed run wrote only in part is still listed.
    ///     The collection is a live view; it changes when <see cref="CreateMarkdown"/> is called.
    /// </remarks>
    public IReadOnlyCollection<string> WrittenFiles => _writtenFiles;

    /// <summary>
    ///     Creates a <see cref="FileMarkdownWriter"/> that writes to
    ///     <c>{outputDirectory}/{subFolder}/{name}.md</c>.
    /// </summary>
    /// <param name="subFolder">
    ///     Subfolder path relative to the output root. Pass an empty string or
    ///     whitespace to place the file directly under the output root. Forward
    ///     slashes are acceptable; the implementation normalizes path separators.
    /// </param>
    /// <param name="name">File name without extension. Must not be null, empty, or whitespace.</param>
    /// <returns>
    ///     A new <see cref="FileMarkdownWriter"/> ready for write calls. The caller
    ///     is responsible for disposing the returned writer when finished.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="name"/> is null, empty, or whitespace.
    ///     Also thrown when <paramref name="name"/> or any <c>/</c>-separated segment of
    ///     <paramref name="subFolder"/> is not a legal file or folder name on Windows and Linux
    ///     (see <see cref="FileNameRules.IsLegalSegment"/>).
    /// </exception>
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

        if (!string.IsNullOrWhiteSpace(subFolder))
        {
            var illegal = subFolder.Split('/', StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault(segment => !FileNameRules.IsLegalSegment(segment));
            if (illegal != null)
            {
                throw new ArgumentException($"Folder name '{illegal}' is not a legal folder name on Windows and Linux.", nameof(subFolder));
            }
        }

        // Build the target directory: combine the root with the optional subfolder using the
        // safe combiner that rejects rooted or traversal segments; forward slashes in the
        // subfolder are handled natively by Path.Join inside SafePathCombine.
        var targetDirectory = string.IsNullOrWhiteSpace(subFolder)
            ? _outputDirectory
            : PathHelpers.SafePathCombine(_outputDirectory, subFolder);

        // Create the directory tree if it does not already exist so that callers
        // never need to pre-create directories
        Directory.CreateDirectory(targetDirectory);

        // Compose the full file path using the safe combiner, appending the .md extension
        var filePath = PathHelpers.SafePathCombine(targetDirectory, name + ".md");

        // Use UTF-8 without a BOM so generated files are clean for downstream tools
        // and VCS diffs that do not tolerate the byte-order mark
        var streamWriter = new StreamWriter(filePath, append: false, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        // Remember the file only once it exists, as a '/'-separated path relative to the root, so the
        // page list names exactly the files this run created
        var segments = string.IsNullOrWhiteSpace(subFolder)
            ? Array.Empty<string>()
            : subFolder.Split('/', StringSplitOptions.RemoveEmptyEntries);
        _writtenFiles.Add(string.Join('/', segments.Append(name + ".md")));

        return new FileMarkdownWriter(streamWriter);
    }
}
