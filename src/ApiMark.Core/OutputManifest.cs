using System.Text;

namespace ApiMark.Core;

/// <summary>
///     Keeps the page list (<see cref="FileName"/>) of an output folder and removes the pages an
///     earlier run wrote that the current run did not write again.
/// </summary>
/// <remarks>
///     <para>
///         Without this unit, pages of removed or renamed API items stay in the output folder forever,
///         mislead readers and AI agents, and get shipped when the folder is packed. Wiping the folder
///         is not an option because users may keep their own files there. So every run lists the files
///         it wrote in <see cref="FileName"/>, and the next run deletes only listed files that it did
///         not write again (plus old temporary copies of the list that an interrupted run left in the
///         root). A file that ApiMark never listed or wrote is never deleted.
///     </para>
///     <para>
///         Safety rules: only <c>.md</c> entries that are legal relative paths inside the output folder
///         are ever deleted; nothing is deleted through a linked folder (symbolic link or junction)
///         inside the output folder (the output folder itself is the user's choice and is not checked);
///         a page whose name changed only in case is kept when it is the file just written; a file
///         that cannot be deleted stays listed so a later run retries it; a page list that exists but
///         cannot be read is left unchanged and nothing is deleted. One run at a time may use
///         an output folder; the list itself is replaced atomically so a concurrent reader never sees
///         a partial list.
///     </para>
///     <para>Stateless and safe to call concurrently for different output folders.</para>
/// </remarks>
public static class OutputManifest
{
    /// <summary>Name of the page list file in the root of the output folder.</summary>
    /// <remarks>
    ///     The leading dot hides the file on Linux and macOS, and it is not a <c>.md</c> file, so it is
    ///     never mistaken for a page.
    /// </remarks>
    public const string FileName = ".apimark-manifest";

    /// <summary>Extension of every page ApiMark writes; only files with it are ever deleted.</summary>
    private const string PageExtension = ".md";

    /// <summary>Separator of the folder names in a page list entry, on every platform.</summary>
    private const char EntrySeparator = '/';

    /// <summary>Comment lines written at the top of the page list to explain it to a reader.</summary>
    private static readonly string[] HeaderLines =
    [
        "# ApiMark page list v1: files ApiMark wrote to this folder. Do not edit.",
        "# A later run deletes listed files that it does not write again.",
    ];

    /// <summary>UTF-8 without a byte-order mark, so the list is clean for version control and tools.</summary>
    private static readonly UTF8Encoding ManifestEncoding = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    ///     Minimum age (time since the last write) of a leftover temporary page list before it is deleted.
    /// </summary>
    /// <remarks>
    ///     A run keeps its temporary list only for the moment between writing and moving it, so ten
    ///     minutes is far longer than any live temporary file exists, and leaves a wide margin for clock
    ///     differences between a build machine and a network share. A younger file may belong to another
    ///     run that is using the folder right now, so it is kept; a later run removes it.
    /// </remarks>
    private static readonly TimeSpan LeftoverTemporaryFileAge = TimeSpan.FromMinutes(10);

    /// <summary>
    ///     Records the files written by this run and, when <paramref name="removeStale"/> is
    ///     <see langword="true"/>, deletes the files the previous run listed that this run did not write
    ///     again, and the folders that leaves empty.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         With no earlier page list (the first run, or the first run after an upgrade), nothing is
    ///         deleted, because ApiMark cannot tell its own old pages from the user's files. When
    ///         <paramref name="removeStale"/> is <see langword="true"/> and the folder holds Markdown files
    ///         this run did not write, one <c>Warning:</c> line says so, so the user can delete stale pages
    ///         by hand once.
    ///     </para>
    ///     <para>
    ///         Side effects: deletes files and empty folders under <paramref name="outputDirectory"/>,
    ///         deletes temporary page list files an interrupted run left in its root (only those older
    ///         than ten minutes, so another run's in-flight file is kept), replaces
    ///         <see cref="FileName"/> there, and writes <c>Warning:</c> lines to
    ///         <paramref name="context"/> through <see cref="IContext.WriteLine"/> for entries that are
    ///         ignored and pages that could not be deleted. When the earlier page list exists but cannot
    ///         be read, nothing is deleted and the list is left unchanged, with a warning. Warnings
    ///         never fail the run.
    ///     </para>
    ///     <para>Not safe to call concurrently for the same output folder.</para>
    /// </remarks>
    /// <param name="outputDirectory">Output folder, absolute or relative. Must not be null, empty, or white space.</param>
    /// <param name="writtenFiles">
    ///     Paths of the files written by this run, relative to <paramref name="outputDirectory"/>, with
    ///     <c>/</c> separators (for example <see cref="FileMarkdownWriterFactory.WrittenFiles"/>). Must not
    ///     be null; every path must be a legal relative <c>.md</c> path inside the folder.
    /// </param>
    /// <param name="removeStale">
    ///     <see langword="true"/> to delete stale pages; <see langword="false"/> (keep mode) to delete
    ///     nothing and list both the earlier and the new pages, so a later run can still delete them.
    /// </param>
    /// <param name="context">Receives the warning lines. Must not be null.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="outputDirectory"/> is null, empty, or white space, or when an entry
    ///     of <paramref name="writtenFiles"/> is not a legal relative <c>.md</c> path inside the folder.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="writtenFiles"/> or <paramref name="context"/> is null.
    /// </exception>
    /// <exception cref="IOException">
    ///     Thrown when the page list cannot be written; the caller should report an error, because the
    ///     next run could not clean up otherwise.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">Thrown when the page list may not be written.</exception>
    public static void Update(string outputDirectory, IReadOnlyCollection<string> writtenFiles, bool removeStale, IContext context)
    {
        // Validate the arguments before touching the disk
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        ArgumentNullException.ThrowIfNull(writtenFiles);
        ArgumentNullException.ThrowIfNull(context);

        var root = Path.GetFullPath(outputDirectory);
        var invalid = writtenFiles.FirstOrDefault(entry => !IsSafeEntry(root, entry));
        if (invalid != null)
        {
            throw new ArgumentException($"Written file '{invalid}' is not a relative Markdown page path inside the output folder.", nameof(writtenFiles));
        }

        // Nothing was written and there is no folder: there is nothing to record or clean up
        var written = new HashSet<string>(writtenFiles, StringComparer.Ordinal);
        if (written.Count == 0 && !Directory.Exists(root))
        {
            return;
        }

        // Clear temporary lists left by a run that stopped between writing and replacing the list
        DeleteLeftoverTemporaryFiles(root);

        // An earlier list that exists but cannot be read still owns its pages: delete nothing and
        // leave it in place, so a later run that can read it still removes those pages
        if (!TryReadPreviousEntries(root, context, out var previous))
        {
            return;
        }

        // Decide which earlier entries stay listed: deleted or vanished pages are dropped, kept or
        // undeletable pages are carried over so a later run can still remove them
        var carried = new List<string>();
        if (previous == null)
        {
            // First run: nothing is known to be ApiMark's, so nothing is deleted
            if (removeStale)
            {
                WarnAboutUnlistedPages(root, written, context);
            }
        }
        else
        {
            foreach (var entry in previous.Where(entry => !written.Contains(entry)))
            {
                var keepListing = removeStale
                    ? TryRemoveStalePage(root, entry, written, context)
                    : File.Exists(ToFullPath(root, entry));
                if (keepListing)
                {
                    carried.Add(entry);
                }
            }
        }

        // Record the new list last, so a failure above never loses the ownership of a page
        WriteManifest(root, written.Concat(carried));
    }

    /// <summary>
    ///     Reads the valid entries of the earlier page list.
    /// </summary>
    /// <param name="root">Full path of the output folder.</param>
    /// <param name="context">Receives a warning for every ignored entry and for an unreadable list.</param>
    /// <param name="entries">
    ///     <see langword="null"/> when there is no page list or it cannot be read; otherwise the distinct
    ///     valid entries (invalid entries are dropped with a warning).
    /// </param>
    /// <returns>
    ///     <see langword="false"/> when the page list exists but cannot be read (a file-system or
    ///     permission error), so the caller must delete nothing and leave the list as it is;
    ///     otherwise <see langword="true"/>.
    /// </returns>
    private static bool TryReadPreviousEntries(string root, IContext context, out HashSet<string>? entries)
    {
        // No list means no earlier run in this folder (or one from before page lists existed)
        entries = null;
        var manifestPath = Path.Join(root, FileName);
        if (!File.Exists(manifestPath))
        {
            return true;
        }

        string[] lines;
        try
        {
            lines = File.ReadAllLines(manifestPath, ManifestEncoding);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            context.WriteLine($"Warning: could not read the ApiMark page list '{manifestPath}', so no stale pages were deleted and the list was left unchanged: {ex.Message}");
            return false;
        }

        // Keep only entries that are legal pages inside the folder; anything else may have been
        // edited by hand or written by someone else, so it is never deleted and never carried over
        entries = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in lines.Where(line => line.Length > 0 && !line.StartsWith('#')))
        {
            if (IsSafeEntry(root, line))
            {
                entries.Add(line);
            }
            else
            {
                context.WriteLine($"Warning: ignored page list entry '{line}' in '{manifestPath}': it is not a Markdown page inside the output folder.");
            }
        }

        return true;
    }

    /// <summary>
    ///     Determines whether a page list entry names a Markdown page inside the output folder.
    /// </summary>
    /// <param name="root">Full path of the output folder.</param>
    /// <param name="entry">The entry to check.</param>
    /// <returns>
    ///     <see langword="true"/> when the entry is a relative path with <c>/</c> separators whose every
    ///     folder name is legal, whose file name is a legal name ending in <c>.md</c>, and which stays
    ///     inside <paramref name="root"/>; otherwise <see langword="false"/>.
    /// </returns>
    /// <remarks>
    ///     The legal-name rule rejects empty segments (so rooted paths), <c>.</c>, <c>..</c>, drive
    ///     letters, and back slashes; the safe combine is a second, independent check against escapes.
    /// </remarks>
    private static bool IsSafeEntry(string root, string? entry)
    {
        if (string.IsNullOrEmpty(entry) || entry.Contains('\\'))
        {
            return false;
        }

        // Every folder name and the file name must be legal single segments on every platform
        var segments = entry.Split(EntrySeparator);
        var fileName = segments[^1];
        if (!segments[..^1].All(FileNameRules.IsLegalSegment) ||
            !fileName.EndsWith(PageExtension, StringComparison.Ordinal) ||
            !FileNameRules.IsLegalSegment(fileName) ||
            !FileNameRules.IsLegalSegment(fileName[..^PageExtension.Length]))
        {
            return false;
        }

        // Second layer: the combined path must resolve inside the folder
        try
        {
            PathHelpers.SafePathCombine(root, entry);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    ///     Deletes one stale page, unless a safety rule says to keep it.
    /// </summary>
    /// <param name="root">Full path of the output folder.</param>
    /// <param name="entry">A valid earlier entry that this run did not write.</param>
    /// <param name="written">The entries written by this run.</param>
    /// <param name="context">Receives a warning when the page is kept for a later run.</param>
    /// <returns>
    ///     <see langword="true"/> when the entry must stay listed (the page is still there and a later run
    ///     should retry); <see langword="false"/> when it was deleted, is gone, or is the file just written.
    /// </returns>
    private static bool TryRemoveStalePage(string root, string entry, HashSet<string> written, IContext context)
    {
        // A name that changed only in case may be the very file just written, on a file system that
        // ignores case; delete only when both spellings exist as separate entries on disk
        var twin = written.FirstOrDefault(w => string.Equals(w, entry, StringComparison.OrdinalIgnoreCase));
        if (twin != null && !(ExistsWithExactCase(root, entry) && ExistsWithExactCase(root, twin)))
        {
            return false;
        }

        // A page that is already gone needs nothing more
        var path = ToFullPath(root, entry);
        if (!File.Exists(path))
        {
            return false;
        }

        // Never delete through a linked folder: it may point outside the output folder
        if (IsInsideLinkedFolder(root, entry))
        {
            context.WriteLine($"Warning: did not delete stale page '{entry}': it is inside a linked folder.");
            return true;
        }

        // Delete the page; a read-only or locked page stays listed so a later run retries it
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            context.WriteLine($"Warning: could not delete stale page '{entry}': {ex.Message}");
            return true;
        }

        RemoveEmptyFolders(root, entry);
        return false;
    }

    /// <summary>
    ///     Removes the folders of a deleted page that are now empty, from the innermost outward.
    /// </summary>
    /// <param name="root">Full path of the output folder, which is never removed.</param>
    /// <param name="entry">The entry of the deleted page.</param>
    /// <remarks>
    ///     Stops at the first folder that is not empty, is a link, or cannot be removed; a folder that
    ///     gains a file at the same time simply fails to delete and is kept.
    /// </remarks>
    private static void RemoveEmptyFolders(string root, string entry)
    {
        var segments = entry.Split(EntrySeparator);
        for (var depth = segments.Length - 1; depth > 0; depth--)
        {
            var folder = Path.Join(root, string.Join(Path.DirectorySeparatorChar, segments[..depth]));
            try
            {
                if (!Directory.Exists(folder) || IsLink(folder) || Directory.EnumerateFileSystemEntries(folder).Any())
                {
                    return;
                }

                Directory.Delete(folder, recursive: false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The folder changed or is protected: keep it, and every folder above it
                return;
            }
        }
    }

    /// <summary>
    ///     Determines whether any folder between the output folder and an entry's file is a link.
    /// </summary>
    /// <param name="root">Full path of the output folder (itself not checked; the user chose it).</param>
    /// <param name="entry">A valid entry.</param>
    /// <returns><see langword="true"/> when a folder on the way is a symbolic link or junction.</returns>
    private static bool IsInsideLinkedFolder(string root, string entry)
    {
        var segments = entry.Split(EntrySeparator);
        for (var depth = 1; depth < segments.Length; depth++)
        {
            var folder = Path.Join(root, string.Join(Path.DirectorySeparatorChar, segments[..depth]));
            if (Directory.Exists(folder) && IsLink(folder))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Determines whether a folder is a symbolic link or junction.</summary>
    /// <param name="folder">Full path of an existing folder.</param>
    /// <returns>
    ///     <see langword="true"/> when the folder is a symbolic link or junction, or when that cannot be
    ///     determined; <see langword="false"/> for a plain folder.
    /// </returns>
    /// <remarks>
    ///     Only real links count: other reparse points, such as cloud-storage placeholders, are plain
    ///     folders whose stale pages must still be removed. A folder whose link state cannot be read is
    ///     treated as a link, so nothing is ever deleted through an unknown kind of folder.
    /// </remarks>
    private static bool IsLink(string folder)
    {
        try
        {
            return new DirectoryInfo(folder).LinkTarget != null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Fail safe: an unknown folder is never deleted through
            _ = ex;
            return true;
        }
    }

    /// <summary>
    ///     Determines whether an entry exists on disk with exactly the given case in every segment.
    /// </summary>
    /// <param name="root">Full path of the output folder.</param>
    /// <param name="entry">A valid entry.</param>
    /// <returns>
    ///     <see langword="true"/> when each folder and the file are listed by their parent with exactly
    ///     this spelling; on a file system that ignores case, only the stored spelling matches.
    /// </returns>
    /// <remarks>
    ///     The operating system says nothing reliable about case sensitivity (see
    ///     <see cref="PathHelpers.Comparer"/>), so the folder listings are the source of truth.
    /// </remarks>
    private static bool ExistsWithExactCase(string root, string entry)
    {
        // Legal segments hold no wildcard characters, so each one is a literal search pattern
        var options = new EnumerationOptions
        {
            MatchCasing = MatchCasing.CaseInsensitive,
            MatchType = MatchType.Simple,
            IgnoreInaccessible = true,
            AttributesToSkip = 0,
        };

        var parent = root;
        try
        {
            foreach (var segment in entry.Split(EntrySeparator))
            {
                if (!Directory.Exists(parent) ||
                    !Directory.EnumerateFileSystemEntries(parent, segment, options)
                        .Any(path => string.Equals(Path.GetFileName(path), segment, StringComparison.Ordinal)))
                {
                    return false;
                }

                parent = Path.Join(parent, segment);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A folder that cannot be listed proves nothing, so the safe answer keeps the page
            return false;
        }

        return true;
    }

    /// <summary>
    ///     Writes one <c>Warning:</c> line when the folder holds Markdown files this run did not write.
    /// </summary>
    /// <param name="root">Full path of the output folder.</param>
    /// <param name="written">The entries written by this run.</param>
    /// <param name="context">Receives the warning.</param>
    /// <remarks>
    ///     Only the first run warns: later runs know which files are ApiMark's, and files they did not
    ///     write are deliberately the user's. Linked folders (symbolic links and junctions, the same
    ///     test as the deletion uses) are not searched, so the walk never follows a link; other reparse
    ///     points, such as cloud-storage placeholders, are searched. Case is ignored in the
    ///     comparison, because a file system that ignores case keeps the stored spelling of a page that
    ///     was overwritten under a different spelling.
    /// </remarks>
    private static void WarnAboutUnlistedPages(string root, HashSet<string> written, IContext context)
    {
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            AttributesToSkip = 0,
        };

        // Walk the folders by hand, so that only real links are skipped (the same test as IsLink):
        // other reparse points, such as cloud-storage placeholders, are searched like plain folders
        var writtenIgnoringCase = new HashSet<string>(written, StringComparer.OrdinalIgnoreCase);
        var unlisted = 0;
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var folder = pending.Pop();
            try
            {
                unlisted += Directory.EnumerateFiles(folder, "*" + PageExtension, options)
                    .Select(path => Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, EntrySeparator))
                    .Count(relative => relative.EndsWith(PageExtension, StringComparison.OrdinalIgnoreCase) &&
                                       !writtenIgnoringCase.Contains(relative));
                foreach (var child in Directory.EnumerateDirectories(folder, "*", options).Where(child => !IsLink(child)))
                {
                    pending.Push(child);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The count only feeds a warning: a folder that cannot be listed is skipped
                _ = ex;
            }
        }

        if (unlisted > 0)
        {
            context.WriteLine(
                $"Warning: '{root}' has no ApiMark page list from an earlier run; {unlisted} Markdown file(s) " +
                "that this run did not write were left in place. Delete any stale pages by hand once.");
        }
    }

    /// <summary>
    ///     Writes the page list atomically: to a temporary file first, which then replaces the list.
    /// </summary>
    /// <param name="root">Full path of the output folder, which must exist.</param>
    /// <param name="entries">The entries to list; duplicates are removed and the list is sorted.</param>
    /// <exception cref="IOException">Thrown when the list cannot be written or replaced.</exception>
    /// <exception cref="UnauthorizedAccessException">Thrown when the list may not be written.</exception>
    private static void WriteManifest(string root, IEnumerable<string> entries)
    {
        // Sorted and with '\n' line endings, so the same pages always give the same bytes
        var builder = new StringBuilder();
        foreach (var line in HeaderLines.Concat(entries.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)))
        {
            builder.Append(line).Append('\n');
        }

        // Write next to the list and move it into place, so no reader ever sees a partial list
        var manifestPath = Path.Join(root, FileName);
        var temporaryPath = Path.Join(root, $"{FileName}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporaryPath, builder.ToString(), ManifestEncoding);
            File.Move(temporaryPath, manifestPath, overwrite: true);
        }
        finally
        {
            // After a failed move, do not leave the temporary file behind
            DeleteTemporaryFile(temporaryPath);
        }
    }

    /// <summary>
    ///     Deletes the temporary page list files that a run which stopped between writing and replacing
    ///     the list left in the root of the output folder.
    /// </summary>
    /// <param name="root">Full path of the output folder.</param>
    /// <remarks>
    ///     Best effort and never throws: only files in the root itself whose name is exactly
    ///     <c>.apimark-manifest.&lt;32 hex digits&gt;.tmp</c> (the name <see cref="WriteManifest"/> uses)
    ///     and that were last written more than <see cref="LeftoverTemporaryFileAge"/> ago are deleted,
    ///     so the in-flight temporary file of another run on the same folder is never touched; a file
    ///     that cannot be deleted is left for a later run.
    /// </remarks>
    private static void DeleteLeftoverTemporaryFiles(string root)
    {
        const string prefix = FileName + ".";
        const string suffix = ".tmp";
        try
        {
            if (!Directory.Exists(root))
            {
                return;
            }

            var cutoff = DateTime.UtcNow - LeftoverTemporaryFileAge;
            var options = new EnumerationOptions { MatchType = MatchType.Simple, IgnoreInaccessible = true, AttributesToSkip = 0 };
            foreach (var path in Directory.EnumerateFiles(root, prefix + "*" + suffix, options))
            {
                // Confirm the exact name: the pattern also matches names a user may have chosen
                var name = Path.GetFileName(path);
                if (name.Length == prefix.Length + 32 + suffix.Length &&
                    name.StartsWith(prefix, StringComparison.Ordinal) &&
                    name.EndsWith(suffix, StringComparison.Ordinal) &&
                    Guid.TryParseExact(name.AsSpan(prefix.Length, 32), "N", out _) &&
                    File.GetLastWriteTimeUtc(path) < cutoff)
                {
                    DeleteTemporaryFile(path);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort only: a leftover temporary file is harmless and never packed
            _ = ex;
        }
    }

    /// <summary>
    ///     Deletes the temporary page list file when it is still there after a failed write or move.
    /// </summary>
    /// <param name="temporaryPath">Full path of the temporary file.</param>
    /// <remarks>
    ///     Never throws, so it cannot hide the error that made the write fail; a leftover temporary file
    ///     is harmless and is never packed (see the MSBuild package exclusion).
    /// </remarks>
    private static void DeleteTemporaryFile(string temporaryPath)
    {
        try
        {
            File.Delete(temporaryPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort only: the original failure is the one to report
            _ = ex;
        }
    }

    /// <summary>Converts a valid entry to the full path of its file.</summary>
    /// <param name="root">Full path of the output folder.</param>
    /// <param name="entry">A valid entry.</param>
    /// <returns>The full path, inside <paramref name="root"/>.</returns>
    private static string ToFullPath(string root, string entry) =>
        PathHelpers.SafePathCombine(root, entry.Replace(EntrySeparator, Path.DirectorySeparatorChar));
}
