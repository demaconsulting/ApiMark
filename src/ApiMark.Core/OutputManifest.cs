using System.Security.Cryptography;
using System.Text;

namespace ApiMark.Core;

/// <summary>
///     Keeps the page list of one output in an output folder (<see cref="FileName"/>, or
///     <c>.apimark-manifest-&lt;key&gt;</c> for an output with a key) and removes the pages its earlier
///     run wrote that the current run did not write again.
/// </summary>
/// <remarks>
///     <para>
///         Without this unit, pages of removed or renamed API items stay in the output folder forever,
///         mislead readers and AI agents, and get shipped when the folder is packed. Wiping the folder
///         is not an option because users may keep their own files there. So every run lists the files
///         it wrote in its page list, and the next run with the same list deletes only listed files that
///         it did not write again (plus old temporary copies of any page list that an interrupted run
///         left in the root). A file that ApiMark never listed or wrote is never deleted.
///     </para>
///     <para>
///         Ownership holds by content, not only by name: each entry records the start of the SHA-256
///         of the page as ApiMark wrote it, and a stale page is deleted only while its content still
///         matches. A page the user edited, or a file the user created at a listed path after
///         ApiMark's page was deleted, is kept with a warning and dropped from the list; so is an entry
///         without a recorded content (a list written before contents were recorded).
///     </para>
///     <para>
///         Several outputs may share one folder when each uses its own key: a run deletes only stale
///         pages of its own earlier list and never a page that another page list in the folder names;
///         such a page is handed over to that list (dropped from this one, kept on disk), so the output
///         that still lists it deletes it once it stops writing it.
///     </para>
///     <para>
///         Safety rules: only <c>.md</c> entries that are legal relative paths inside the output folder
///         are ever deleted; nothing is deleted through a linked folder (symbolic link or junction)
///         inside the output folder (the output folder itself is the user's choice and is not checked);
///         a page whose name changed only in case is kept when it is the file just written; a file
///         that cannot be deleted stays listed so a later run retries it; a page list of this output
///         that exists but cannot be read is left unchanged and nothing is deleted; when another page
///         list cannot be read, nothing is deleted. Only a proven absence counts as missing: a page
///         list, output folder, stale page or folder whose existence cannot be checked (for example
///         access denied) counts as present, so nothing is deleted through it, a stale page stays
///         listed for a later run, and an own list that cannot be checked is left unchanged. The new
///         list is in place before any page is
///         deleted, still naming the pages about to be deleted, so a run that stops at any moment
///         never loses the ownership of a page; a list that cannot be written deletes nothing. One run
///         at a time may use an output folder; each list is replaced atomically so a concurrent reader
///         never sees a partial list.
///     </para>
///     <para>Stateless and safe to call concurrently for different output folders.</para>
/// </remarks>
public static class OutputManifest
{
    /// <summary>
    ///     Name of the page list file in the root of the output folder for an output without a key;
    ///     also the prefix of every keyed page list name.
    /// </summary>
    /// <remarks>
    ///     The leading dot hides the file on Linux and macOS, and it is not a <c>.md</c> file, so it is
    ///     never mistaken for a page.
    /// </remarks>
    public const string FileName = ".apimark-manifest";

    /// <summary>Largest number of characters in a page list key (see <see cref="IsValidKey"/>).</summary>
    public const int MaxKeyLength = 64;

    /// <summary>Separator between <see cref="FileName"/> and the key in a keyed page list name.</summary>
    private const char KeySeparator = '-';

    /// <summary>Extension of a temporary page list, written before it replaces the list.</summary>
    private const string TemporaryExtension = ".tmp";

    /// <summary>Number of hexadecimal digits of the unique part of a temporary page list name.</summary>
    private const int TemporaryIdLength = 32;

    /// <summary>
    ///     The digits of the unique part of a temporary page list name: lower-case hexadecimal only, as
    ///     <c>Guid.ToString("N")</c> writes them.
    /// </summary>
    private const string LowerCaseHexDigits = "0123456789abcdef";

    /// <summary>Extension of every page ApiMark writes; only files with it are ever deleted.</summary>
    private const string PageExtension = ".md";

    /// <summary>Separator of the folder names in a page list entry, on every platform.</summary>
    private const char EntrySeparator = '/';

    /// <summary>
    ///     Number of lower-case hexadecimal digits of the recorded content of a page: the first 8 bytes
    ///     of the SHA-256 of its bytes.
    /// </summary>
    /// <remarks>
    ///     64 bits make an accidental match of different content negligible. The hash is not a security
    ///     boundary: anyone who can write the output folder can delete its files anyway.
    /// </remarks>
    private const int ContentHashLength = 16;

    /// <summary>
    ///     Separator between the recorded content and the path in a page list entry. A legal entry path
    ///     never holds a space (see <see cref="FileNameRules.IsLegalSegment"/>), so the split is unambiguous.
    /// </summary>
    private const char ContentHashSeparator = ' ';

    /// <summary>Comment lines written at the top of the page list to explain it to a reader.</summary>
    private static readonly string[] HeaderLines =
    [
        "# ApiMark page list v2: files ApiMark wrote to this folder, each after the start of its SHA-256. Do not edit.",
        "# A later run deletes listed files that it does not write again, if they are unchanged.",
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

    /// <summary>What <see cref="Update(string, string?, IReadOnlyCollection{string}, bool, IContext)"/> does with one stale entry.</summary>
    private enum StalePageAction
    {
        /// <summary>Drop the entry from the list and leave the disk as it is (the page is gone or was just written).</summary>
        Drop,

        /// <summary>Keep the entry listed and the page on disk, so a later run can retry.</summary>
        Carry,

        /// <summary>Delete the page, but only once the new list that still names it is in place.</summary>
        Delete,
    }

    /// <summary>What a path on disk is, as far as it can be determined (see <see cref="GetPathState"/>).</summary>
    internal enum PathState
    {
        /// <summary>Nothing is at the path, and that is proven (the file or a folder on the way is not found).</summary>
        Missing,

        /// <summary>A file is at the path.</summary>
        File,

        /// <summary>A folder is at the path.</summary>
        Directory,

        /// <summary>
        ///     It cannot be determined what is at the path (for example access denied, a sharing violation,
        ///     or an unreachable network path); it is treated as present, so nothing is forgotten or deleted.
        /// </summary>
        Inaccessible,
    }

    /// <summary>
    ///     Determines what is at a path without mistaking a path that cannot be checked for a missing one.
    /// </summary>
    /// <remarks>
    ///     <c>File.Exists</c> and <c>Directory.Exists</c> answer <see langword="false"/> both for a
    ///     missing path and for one that cannot be accessed, so a page list or a stale page behind a
    ///     denied folder would look absent and be forgotten. This probe reads the attributes instead and
    ///     classifies a failure with <see cref="ClassifyProbeFailure"/>. Stateless and thread-safe.
    /// </remarks>
    /// <param name="path">Full path to probe.</param>
    /// <returns>The state of the path.</returns>
    internal static PathState GetPathState(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            return (attributes & FileAttributes.Directory) != 0 ? PathState.Directory : PathState.File;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                                   System.Security.SecurityException or ArgumentException or NotSupportedException)
        {
            return ClassifyProbeFailure(ex);
        }
    }

    /// <summary>
    ///     Maps the exception of a failed existence probe to a <see cref="PathState"/>.
    /// </summary>
    /// <remarks>
    ///     Only a proven absence (<see cref="FileNotFoundException"/> or
    ///     <see cref="DirectoryNotFoundException"/>) is <see cref="PathState.Missing"/>; every other
    ///     failure is <see cref="PathState.Inaccessible"/>, the fail-safe answer. Stateless and thread-safe.
    /// </remarks>
    /// <param name="ex">The exception the probe threw.</param>
    /// <returns><see cref="PathState.Missing"/> or <see cref="PathState.Inaccessible"/>.</returns>
    internal static PathState ClassifyProbeFailure(Exception ex) =>
        ex is FileNotFoundException or DirectoryNotFoundException ? PathState.Missing : PathState.Inaccessible;

    /// <summary>
    ///     Determines whether a value can be used as a page list key.
    /// </summary>
    /// <remarks>
    ///     The key becomes part of a file name in the root of the output folder, so the grammar is
    ///     deliberately narrow: 1 to <see cref="MaxKeyLength"/> ASCII letters, digits, <c>-</c> and
    ///     <c>_</c>, starting with a letter or digit. It holds no <c>.</c>, <c>/</c> or <c>\</c>, so a
    ///     page list name can never leave the folder or look like a temporary page list, and it never
    ///     starts with <c>-</c>, so a key on a command line is never mistaken for an option. Stateless and
    ///     thread-safe.
    /// </remarks>
    /// <param name="key">The value to check; may be null.</param>
    /// <returns><see langword="true"/> when <paramref name="key"/> follows the grammar; otherwise <see langword="false"/>.</returns>
    public static bool IsValidKey(string? key)
    {
        return key is { Length: > 0 and <= MaxKeyLength } &&
               char.IsAsciiLetterOrDigit(key[0]) &&
               key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    }

    /// <summary>
    ///     Returns the name of the page list file for a key.
    /// </summary>
    /// <remarks>
    ///     The key is stored in lower case, so keys that differ only in case name the same list on every
    ///     file system, whether it ignores case or not. Stateless and thread-safe.
    /// </remarks>
    /// <param name="key">The key, or <see langword="null"/> for an output without a key.</param>
    /// <returns>
    ///     <see cref="FileName"/> when <paramref name="key"/> is <see langword="null"/>; otherwise
    ///     <c>.apimark-manifest-</c> followed by the key in lower case.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="key"/> is not null and not a valid key (see <see cref="IsValidKey"/>).
    /// </exception>
    public static string GetFileName(string? key)
    {
        if (key == null)
        {
            return FileName;
        }

        if (!IsValidKey(key))
        {
            throw new ArgumentException(
                $"Page list key '{key}' is not valid: it must be 1 to {MaxKeyLength} letters, digits, '-' or '_', starting with a letter or digit.",
                nameof(key));
        }

        return FileName + KeySeparator + key.ToLowerInvariant();
    }

    /// <summary>
    ///     Determines whether a file name in the root of an output folder is a page list or a temporary
    ///     page list, rather than a page or a user's file.
    /// </summary>
    /// <remarks>
    ///     Exact, so that only the names ApiMark writes are recognized and a user's file with a similar
    ///     name is not: <c>.apimark-manifest</c>, <c>.apimark-manifest-&lt;key&gt;</c> with a valid
    ///     lower-case key, and either of them followed by <c>.&lt;32 lower-case hex digits&gt;.tmp</c>,
    ///     all in exactly that case. The pack exclusion of the MSBuild package uses the same grammar.
    ///     A name that holds a folder separator is never a page list. Stateless and thread-safe.
    /// </remarks>
    /// <param name="fileName">The file name (or relative path with <c>/</c> separators) to check; must not be null.</param>
    /// <returns><see langword="true"/> for a page list or temporary page list name; otherwise <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="fileName"/> is null.</exception>
    public static bool IsPageListFile(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return IsPageListName(fileName, strict: true) || IsTemporaryPageListName(fileName);
    }

    /// <summary>
    ///     Records the files written by this run in the plain page list (<see cref="FileName"/>) and, when
    ///     <paramref name="removeStale"/> is <see langword="true"/>, deletes the files the previous run
    ///     listed that this run did not write again, and the folders that leaves empty.
    /// </summary>
    /// <remarks>
    ///     Same as <see cref="Update(string, string?, IReadOnlyCollection{string}, bool, IContext)"/> with
    ///     no key; see there for the behavior, side effects and thread safety. Replaces the page list
    ///     before it deletes any page, naming the pages it is about to delete; when the list cannot be
    ///     written, it deletes nothing, leaves the earlier list as it was, and writes a warning.
    /// </remarks>
    /// <param name="outputDirectory">Output folder, absolute or relative. Must not be null, empty, or white space.</param>
    /// <param name="writtenFiles">
    ///     Paths of the files written by this run, relative to <paramref name="outputDirectory"/>, with
    ///     <c>/</c> separators. Must not be null; every path must be a legal relative <c>.md</c> path
    ///     inside the folder.
    /// </param>
    /// <param name="removeStale">
    ///     <see langword="true"/> to delete stale pages; <see langword="false"/> (keep mode) to delete
    ///     nothing and list both the earlier and the new pages, so a later run can still delete them.
    /// </param>
    /// <param name="context">Receives the warning and note lines. Must not be null.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="outputDirectory"/> is null, empty, or white space, or when an entry
    ///     of <paramref name="writtenFiles"/> is not a legal relative <c>.md</c> path inside the folder.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="writtenFiles"/> or <paramref name="context"/> is null.
    /// </exception>
    public static void Update(string outputDirectory, IReadOnlyCollection<string> writtenFiles, bool removeStale, IContext context) =>
        Update(outputDirectory, key: null, writtenFiles, removeStale, context);

    /// <summary>
    ///     Records the files written by this run in this output's page list and, when
    ///     <paramref name="removeStale"/> is <see langword="true"/>, deletes the files the previous run with
    ///     the same list listed that this run did not write again, and the folders that leaves empty.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The page list is <see cref="FileName"/> without a key, or <c>.apimark-manifest-&lt;key&gt;</c>
    ///         (see <see cref="GetFileName"/>), so outputs that share one folder with different keys each
    ///         keep their own list. Only this list's own stale pages are ever deleted: a stale page that
    ///         another page list in the folder also names is kept on disk and dropped from this list, and
    ///         one <c>Note:</c> line names the other lists, so the output that still lists the page
    ///         deletes it once it stops writing it (handing it over rather than keeping it in both lists
    ///         avoids two lists protecting a page from each other forever).
    ///     </para>
    ///     <para>
    ///         With no earlier page list (the first run, or the first run after an upgrade), nothing is
    ///         deleted, because ApiMark cannot tell its own old pages from the user's files. When
    ///         <paramref name="removeStale"/> is <see langword="true"/> and the folder holds Markdown files
    ///         that neither this run wrote nor another page list names, one <c>Warning:</c> line says so,
    ///         so the user can delete stale pages by hand once.
    ///     </para>
    ///     <para>
    ///         Each entry records the content of its page (the first 16 lower-case hex digits of the
    ///         SHA-256 of the file, read back after it was written), and a stale page is deleted only
    ///         when its current content still matches. A page that changed since (edited, or re-created
    ///         by the user after ApiMark's page was deleted), or whose entry records no content, is kept
    ///         on disk, dropped from the list, and named in one <c>Warning:</c> line; a page that cannot
    ///         be read to check it stays listed so a later run retries it. Entries carried over keep the
    ///         content recorded when ApiMark wrote the page; only pages written by this run are read.
    ///     </para>
    ///     <para>
    ///         Side effects: deletes files and empty folders under <paramref name="outputDirectory"/>,
    ///         deletes temporary page list files of any output that an interrupted run left in its root
    ///         (only those older than ten minutes, so another run's in-flight file is kept), reads the
    ///         other page lists in the root, replaces this output's page list there, and writes
    ///         <c>Warning:</c> and <c>Note:</c> lines to <paramref name="context"/> through
    ///         <see cref="IContext.WriteLine"/> for entries that are ignored, pages that could not be
    ///         deleted, and pages kept for another list. When this output's earlier page list exists but
    ///         cannot be read, nothing is deleted and the list is left unchanged, with a warning; when
    ///         another page list cannot be read, nothing is deleted, with a warning, and this output's
    ///         list keeps naming its earlier pages that still exist. A page list, output folder, stale
    ///         page or folder whose existence cannot be checked (for example access denied) counts as
    ///         present: nothing is deleted through it, such a stale page stays listed with a warning so
    ///         a later run retries it, and when this output's own page list or the output folder cannot
    ///         be checked, nothing is deleted and the list is left unchanged, with a warning. Warnings
    ///         never fail the run.
    ///     </para>
    ///     <para>
    ///         Replaces the page list before it deletes any page, naming the pages it is about to
    ///         delete, so a run that stops at any moment leaves a list that owns every page still on
    ///         disk; once the pages are deleted, the list is written again without them (best effort:
    ///         when that fails, the published list still names the deleted pages with the content
    ///         ApiMark wrote, so the next run drops those entries and never deletes a file the user
    ///         created at such a path later, because its content differs). When
    ///         the list cannot be written, it deletes nothing, leaves the earlier list as it was, and
    ///         writes a warning.
    ///     </para>
    ///     <para>Not safe to call concurrently for the same output folder.</para>
    /// </remarks>
    /// <param name="outputDirectory">Output folder, absolute or relative. Must not be null, empty, or white space.</param>
    /// <param name="key">
    ///     Key that names this output's page list, or <see langword="null"/> for the plain list. Keys that
    ///     differ only in case name the same list. Must be null or valid (see <see cref="IsValidKey"/>).
    /// </param>
    /// <param name="writtenFiles">
    ///     Paths of the files written by this run, relative to <paramref name="outputDirectory"/>, with
    ///     <c>/</c> separators (for example <see cref="FileMarkdownWriterFactory.WrittenFiles"/>). Must not
    ///     be null; every path must be a legal relative <c>.md</c> path inside the folder.
    /// </param>
    /// <param name="removeStale">
    ///     <see langword="true"/> to delete stale pages; <see langword="false"/> (keep mode) to delete
    ///     nothing and list both the earlier and the new pages, so a later run can still delete them.
    /// </param>
    /// <param name="context">Receives the warning and note lines. Must not be null.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="outputDirectory"/> is null, empty, or white space, when
    ///     <paramref name="key"/> is not null and not valid, or when an entry of
    ///     <paramref name="writtenFiles"/> is not a legal relative <c>.md</c> path inside the folder.
    ///     Nothing on disk is changed.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="writtenFiles"/> or <paramref name="context"/> is null.
    /// </exception>
    public static void Update(string outputDirectory, string? key, IReadOnlyCollection<string> writtenFiles, bool removeStale, IContext context) =>
        Update(outputDirectory, key, writtenFiles, removeStale, context, GetPathState);

    /// <summary>
    ///     Same as <see cref="Update(string, string?, IReadOnlyCollection{string}, bool, IContext)"/>, with
    ///     the existence probe passed in.
    /// </summary>
    /// <remarks>
    ///     Test seam: a test passes a probe that answers <see cref="PathState.Inaccessible"/> for chosen
    ///     paths, to check on every platform, without access-control setups, that a path that cannot be
    ///     checked is treated as present. Production code always passes <see cref="GetPathState"/>.
    /// </remarks>
    /// <param name="outputDirectory">Output folder, absolute or relative. Must not be null, empty, or white space.</param>
    /// <param name="key">Key that names this output's page list, or <see langword="null"/> for the plain list.</param>
    /// <param name="writtenFiles">Paths of the files written by this run, relative to <paramref name="outputDirectory"/>.</param>
    /// <param name="removeStale"><see langword="true"/> to delete stale pages; <see langword="false"/> for keep mode.</param>
    /// <param name="context">Receives the warning and note lines. Must not be null.</param>
    /// <param name="probe">Determines what is at a full path. Must not be null.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="outputDirectory"/> is null, empty, or white space, when
    ///     <paramref name="key"/> is not null and not valid, or when an entry of
    ///     <paramref name="writtenFiles"/> is not a legal relative <c>.md</c> path inside the folder.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="writtenFiles"/>, <paramref name="context"/> or <paramref name="probe"/> is null.
    /// </exception>
    internal static void Update(
        string outputDirectory,
        string? key,
        IReadOnlyCollection<string> writtenFiles,
        bool removeStale,
        IContext context,
        Func<string, PathState> probe)
    {
        // Validate the arguments before touching the disk
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        ArgumentNullException.ThrowIfNull(writtenFiles);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(probe);
        var manifestName = GetFileName(key);

        var root = Path.GetFullPath(outputDirectory);
        var invalid = writtenFiles.FirstOrDefault(entry => !IsSafeEntry(root, entry));
        if (invalid != null)
        {
            throw new ArgumentException($"Written file '{invalid}' is not a relative Markdown page path inside the output folder.", nameof(writtenFiles));
        }

        // Nothing was written and there is no folder: there is nothing to record or clean up. A folder
        // that cannot be checked may hold an earlier list, so it is left exactly as it is
        var written = new HashSet<string>(writtenFiles, StringComparer.Ordinal);
        if (written.Count == 0)
        {
            var rootState = probe(root);
            if (rootState == PathState.Inaccessible)
            {
                context.WriteLine($"Warning: could not check the output folder '{root}', so no stale pages were deleted and the page list was left unchanged.");
                return;
            }

            if (rootState != PathState.Directory)
            {
                return;
            }
        }

        // Clear temporary lists left by a run that stopped between writing and replacing a list
        DeleteLeftoverTemporaryFiles(root, probe);

        // An earlier list that exists but cannot be read or checked still owns its pages: delete
        // nothing and leave it in place, so a later run that can read it still removes those pages
        if (!TryReadPreviousEntries(root, manifestName, context, probe, out var previous))
        {
            return;
        }

        // The pages of other outputs that share the folder are never deleted; when one of their
        // lists cannot be read, its pages are unknown, so nothing at all is deleted this run
        var otherEntries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (removeStale && !TryReadOtherPageLists(root, manifestName, context, otherEntries, probe))
        {
            removeStale = false;
        }

        // Decide what happens to each earlier entry without deleting anything yet: vanished pages are
        // dropped, kept pages are carried over so a later run can still remove them, pages another
        // list names are handed over to that list, and stale pages are marked for deletion. Carried
        // and pending entries keep the content recorded when ApiMark wrote the page
        var carried = new List<KeyValuePair<string, string?>>();
        var pending = new List<KeyValuePair<string, string?>>();
        var keptForOthers = 0;
        var keepingLists = new SortedSet<string>(StringComparer.Ordinal);
        if (previous == null)
        {
            // First run: nothing is known to be ApiMark's, so nothing is deleted; the pages of
            // other lists are known to be ApiMark's, so they are not counted as unlisted
            if (removeStale)
            {
                WarnAboutUnlistedPages(root, written.Concat(otherEntries.Keys), context);
            }
        }
        else
        {
            foreach (var earlier in previous.Where(earlier => !written.Contains(earlier.Key)))
            {
                var entry = earlier.Key;
                if (removeStale && otherEntries.TryGetValue(entry, out var otherList))
                {
                    // Hand the page over: keep it on disk, drop it from this list. A page that cannot
                    // be checked may still be there, so it is counted as kept
                    if (probe(ToFullPath(root, entry)) is PathState.File or PathState.Inaccessible)
                    {
                        keptForOthers++;
                        keepingLists.Add(otherList);
                    }

                    continue;
                }

                // Keep mode deletes nothing and reads no stale page: every earlier page still on
                // disk, or that cannot be checked, stays listed with its recorded content
                var action = StalePageAction.Drop;
                if (removeStale)
                {
                    action = ClassifyStalePage(root, entry, earlier.Value, written, context, probe);
                }
                else if (probe(ToFullPath(root, entry)) is PathState.File or PathState.Inaccessible)
                {
                    action = StalePageAction.Carry;
                }

                if (action == StalePageAction.Carry)
                {
                    carried.Add(earlier);
                }
                else if (action == StalePageAction.Delete)
                {
                    pending.Add(earlier);
                }
            }
        }

        // One line surfaces a list that keeps stale pages, for example one left by a renamed output
        if (keptForOthers > 0)
        {
            context.WriteLine(
                $"Note: kept {keptForOthers} stale page(s) in '{root}' that another ApiMark page list also names " +
                $"({string.Join(", ", keepingLists)}); if no output uses such a list any more, delete it and those pages by hand.");
        }

        // Record the content of every page written by this run, as it is on disk now
        var writtenEntries = written
            .Order(StringComparer.Ordinal)
            .Select(entry => new KeyValuePair<string, string?>(entry, HashWrittenPage(root, entry, context)))
            .ToList();

        // Publish the new list before deleting anything, still naming the pages about to be deleted:
        // a run that stops at any later moment leaves a list that owns every page still on disk, and
        // a list that cannot be written leaves the earlier list (and so every page) as it was
        var manifestPath = Path.Join(root, manifestName);
        try
        {
            WriteManifest(root, manifestName, writtenEntries.Concat(carried).Concat(pending));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            context.WriteLine($"Warning: could not write the ApiMark page list '{manifestPath}', so no stale pages were deleted and the list was left as it was: {ex.Message}");
            return;
        }

        // Delete the stale pages; a page that cannot be deleted stays listed so a later run retries it
        var deletedAny = false;
        foreach (var earlier in pending)
        {
            if (TryDeleteStalePage(root, earlier.Key, context, probe))
            {
                deletedAny = true;
            }
            else
            {
                carried.Add(earlier);
            }
        }

        // Drop the deleted pages from the list. Best effort and silent: the list written above is
        // already consistent, and it names each deleted page with the content ApiMark wrote, so the
        // next run drops the entry and keeps any file created at that path since (other content)
        if (deletedAny)
        {
            try
            {
                WriteManifest(root, manifestName, writtenEntries.Concat(carried));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The first list stays in place; beyond this run's list it only names deleted pages
                _ = ex;
            }
        }
    }

    /// <summary>
    ///     Reads the entries of every other page list in the root of the output folder: every file-system
    ///     entry with a page list name.
    /// </summary>
    /// <param name="root">Full path of the output folder.</param>
    /// <param name="manifestName">Name of this output's own page list, which is skipped (in any case).</param>
    /// <param name="context">Receives a warning when a list cannot be read.</param>
    /// <param name="entries">
    ///     Filled with the path of every entry of the other lists (case ignored; the recorded content is
    ///     not needed), mapped to the name of the first list that names it. Entries are not validated:
    ///     an invalid entry never equals a valid own entry.
    /// </param>
    /// <param name="probe">Determines what is at a full path (see <see cref="GetPathState"/>).</param>
    /// <returns>
    ///     <see langword="false"/> when the folder cannot be listed or another list cannot be read, so the
    ///     caller must delete nothing; otherwise <see langword="true"/>.
    /// </returns>
    /// <remarks>
    ///     Names are matched leniently (any case of the prefix and key), so a list that might be another
    ///     output's always protects its pages; the own list is compared ignoring case, so on a file system
    ///     that ignores case it is never read as another list. An entry with a page list name that is not
    ///     a file (such as a folder, or an entry that cannot be checked) counts as a list that cannot be
    ///     read, so nothing is deleted.
    /// </remarks>
    private static bool TryReadOtherPageLists(
        string root,
        string manifestName,
        IContext context,
        Dictionary<string, string> entries,
        Func<string, PathState> probe)
    {
        // List the root only: page lists are never written to subfolders
        var options = new EnumerationOptions
        {
            MatchCasing = MatchCasing.CaseInsensitive,
            MatchType = MatchType.Simple,
            IgnoreInaccessible = false,
            AttributesToSkip = 0,
        };

        string[] names;
        try
        {
            // Lenient on case on purpose: a list in another case may still own pages, and treating it
            // as another output's list can only keep pages, never delete them
            names = Directory.EnumerateFileSystemEntries(root, FileName + "*", options)
                .Select(path => Path.GetFileName(path))
                .Where(name => IsPageListName(name, strict: false) &&
                               !string.Equals(name, manifestName, StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.Ordinal)
                .ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            context.WriteLine($"Warning: could not list the ApiMark page lists of other outputs in '{root}', so no stale pages were deleted: {ex.Message}");
            return false;
        }

        // Collect every entry; the first list that names a page is the one reported in the note
        foreach (var name in names)
        {
            var path = Path.Join(root, name);
            if (probe(path) != PathState.File)
            {
                // A folder, an entry that cannot be checked, or one that has just vanished
                context.WriteLine($"Warning: could not read the ApiMark page list '{path}' of another output, so no stale pages were deleted: it is not a file or cannot be checked.");
                return false;
            }

            string[] lines;
            try
            {
                lines = File.ReadAllLines(path, ManifestEncoding);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                context.WriteLine($"Warning: could not read the ApiMark page list '{path}' of another output, so no stale pages were deleted: {ex.Message}");
                return false;
            }

            // Protection is by path, whatever content an entry records: the path is the text after
            // the first space, or the whole line for an entry without a recorded content
            foreach (var line in lines.Where(line => line.Length > 0 && !line.StartsWith('#')))
            {
                var separator = line.IndexOf(ContentHashSeparator);
                entries.TryAdd(separator < 0 ? line : line[(separator + 1)..], name);
            }
        }

        return true;
    }

    /// <summary>
    ///     Determines whether a file name is a page list name (not a temporary one).
    /// </summary>
    /// <param name="name">The file name to check.</param>
    /// <param name="strict">
    ///     <see langword="true"/> to accept only names ApiMark writes (exact-case prefix, lower-case key);
    ///     <see langword="false"/> to accept any case, used only to find the page lists of other outputs
    ///     so that their pages are kept (the safe direction).
    /// </param>
    /// <returns>
    ///     <see langword="true"/> for <c>.apimark-manifest</c> or <c>.apimark-manifest-&lt;key&gt;</c>
    ///     with a valid key; otherwise <see langword="false"/>.
    /// </returns>
    private static bool IsPageListName(string name, bool strict)
    {
        var comparison = strict ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (!name.StartsWith(FileName, comparison))
        {
            return false;
        }

        if (name.Length == FileName.Length)
        {
            return true;
        }

        var key = name[(FileName.Length + 1)..];
        return name[FileName.Length] == KeySeparator &&
               IsValidKey(key) &&
               (!strict || string.Equals(key, key.ToLowerInvariant(), StringComparison.Ordinal));
    }

    /// <summary>
    ///     Determines whether a file name is exactly a temporary page list name ApiMark writes:
    ///     <c>&lt;page list name&gt;.&lt;32 lower-case hex digits&gt;.tmp</c>.
    /// </summary>
    /// <param name="name">The file name to check.</param>
    /// <returns><see langword="true"/> for a temporary page list name; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    ///     Exact case only, because a matching file may be deleted: the prefix and the <c>.tmp</c>
    ///     extension must match exactly, the key must be lower case, and the unique part must be the
    ///     32 lower-case hex digits <c>Guid.ToString("N")</c> writes (<c>Guid.TryParseExact</c> is not
    ///     used, because it also accepts upper case).
    ///     A key never holds a <c>.</c>, so the unique part is always after the last <c>.</c> of the
    ///     name without its extension, and a temporary name can never be a page list name.
    /// </remarks>
    private static bool IsTemporaryPageListName(string name)
    {
        if (!name.EndsWith(TemporaryExtension, StringComparison.Ordinal))
        {
            return false;
        }

        var stem = name[..^TemporaryExtension.Length];
        var dot = stem.LastIndexOf('.');
        return dot > 0 &&
               stem.Length - dot - 1 == TemporaryIdLength &&
               stem.AsSpan(dot + 1).IndexOfAnyExcept(LowerCaseHexDigits) < 0 &&
               IsPageListName(stem[..dot], strict: true);
    }

    /// <summary>
    ///     Reads the valid entries of this output's earlier page list.
    /// </summary>
    /// <param name="root">Full path of the output folder.</param>
    /// <param name="manifestName">Name of this output's page list.</param>
    /// <param name="context">Receives a warning for every ignored entry and for an unreadable list.</param>
    /// <param name="probe">Determines what is at a full path (see <see cref="GetPathState"/>).</param>
    /// <param name="entries">
    ///     <see langword="null"/> when there is no page list or it cannot be read or checked; otherwise the distinct
    ///     valid entries, each path mapped to its recorded content, or to <see langword="null"/> when
    ///     the entry records none (the first occurrence of a path wins; invalid entries are dropped
    ///     with a warning).
    /// </param>
    /// <returns>
    ///     <see langword="false"/> when the page list exists but cannot be read (a file-system or
    ///     permission error), or when whether it exists cannot be checked, so the caller must delete
    ///     nothing and leave the list as it is; otherwise <see langword="true"/>.
    /// </returns>
    /// <remarks>
    ///     An entry is either <c>&lt;16 lower-case hex digits&gt; &lt;path&gt;</c> or a path alone (no
    ///     recorded content). A valid path never holds a space, so any other line with a space is
    ///     invalid. Only a list proven missing means a first run; a folder at the list's path falls
    ///     through to the read, which fails and is reported as an unreadable list.
    /// </remarks>
    private static bool TryReadPreviousEntries(
        string root,
        string manifestName,
        IContext context,
        Func<string, PathState> probe,
        out Dictionary<string, string?>? entries)
    {
        // No list means no earlier run in this folder (or one from before page lists existed); a
        // list that cannot be checked may exist and own pages, so it is never taken for a first run
        entries = null;
        var manifestPath = Path.Join(root, manifestName);
        var manifestState = probe(manifestPath);
        if (manifestState == PathState.Missing)
        {
            return true;
        }

        if (manifestState == PathState.Inaccessible)
        {
            context.WriteLine($"Warning: could not read the ApiMark page list '{manifestPath}', so no stale pages were deleted and the list was left unchanged: its access could not be checked.");
            return false;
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
        entries = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var line in lines.Where(line => line.Length > 0 && !line.StartsWith('#')))
        {
            if (TryParseEntry(line, out var path, out var hash) && IsSafeEntry(root, path))
            {
                entries.TryAdd(path, hash);
            }
            else
            {
                context.WriteLine($"Warning: ignored page list entry '{line}' in '{manifestPath}': it is not a valid entry for a Markdown page inside the output folder.");
            }
        }

        return true;
    }

    /// <summary>
    ///     Splits a page list entry line into its path and its recorded content.
    /// </summary>
    /// <param name="line">A non-empty line that is not a comment.</param>
    /// <param name="path">The path part of the line; not yet checked to be safe.</param>
    /// <param name="hash">The recorded content, or <see langword="null"/> when the line has none.</param>
    /// <returns>
    ///     <see langword="true"/> for a line without a space (a path alone) or a line that starts with
    ///     exactly <see cref="ContentHashLength"/> lower-case hex digits and one space followed by a
    ///     path; otherwise <see langword="false"/>.
    /// </returns>
    private static bool TryParseEntry(string line, out string path, out string? hash)
    {
        // A path alone: an entry without a recorded content
        if (!line.Contains(ContentHashSeparator))
        {
            path = line;
            hash = null;
            return true;
        }

        // Exactly the form WriteManifest writes; anything else is not ApiMark's
        if (line.Length > ContentHashLength + 1 &&
            line[ContentHashLength] == ContentHashSeparator &&
            line.AsSpan(0, ContentHashLength).IndexOfAnyExcept(LowerCaseHexDigits) < 0)
        {
            path = line[(ContentHashLength + 1)..];
            hash = line[..ContentHashLength];
            return true;
        }

        path = line;
        hash = null;
        return false;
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
    ///     Decides what happens to one stale page in remove mode, without changing anything on disk.
    /// </summary>
    /// <param name="root">Full path of the output folder.</param>
    /// <param name="entry">A valid earlier entry that this run did not write.</param>
    /// <param name="recordedHash">
    ///     The content recorded for the entry when ApiMark wrote the page, or <see langword="null"/>
    ///     when the entry records none.
    /// </param>
    /// <param name="written">The entries written by this run.</param>
    /// <param name="context">Receives a warning when the page is kept on disk.</param>
    /// <param name="probe">Determines what is at a full path (see <see cref="GetPathState"/>).</param>
    /// <returns>
    ///     <see cref="StalePageAction.Drop"/> when the page is gone, may be the file just written, has
    ///     no recorded content, or changed since ApiMark wrote it;
    ///     <see cref="StalePageAction.Carry"/> when a safety rule keeps it for a later run (including a
    ///     page or folder that cannot be checked);
    ///     otherwise (the page is unchanged) <see cref="StalePageAction.Delete"/>.
    /// </returns>
    /// <remarks>
    ///     The link check comes before the page is read, so nothing is ever read through a link. Only a
    ///     page proven missing is dropped as gone; one that cannot be checked stays listed.
    /// </remarks>
    private static StalePageAction ClassifyStalePage(
        string root,
        string entry,
        string? recordedHash,
        HashSet<string> written,
        IContext context,
        Func<string, PathState> probe)
    {
        // A name that changed only in case may be the very file just written, on a file system that
        // ignores case; delete only when both spellings exist as separate entries on disk. A spelling
        // that cannot be checked proves nothing, so the entry is kept listed for a later run
        var twin = written.FirstOrDefault(w => string.Equals(w, entry, StringComparison.OrdinalIgnoreCase));
        if (twin != null)
        {
            var entryState = ExistsWithExactCase(root, entry, probe);
            if (entryState == PathState.Missing)
            {
                return StalePageAction.Drop;
            }

            var twinState = ExistsWithExactCase(root, twin, probe);
            if (twinState == PathState.Missing)
            {
                return StalePageAction.Drop;
            }

            if (entryState == PathState.Inaccessible || twinState == PathState.Inaccessible)
            {
                WarnUncheckableStalePage(entry, context);
                return StalePageAction.Carry;
            }
        }

        // A page that is already gone (or a folder the user put at its path) needs nothing more; one
        // that cannot be checked may still be there, so it stays listed for a later run
        var fullPath = ToFullPath(root, entry);
        var pageState = probe(fullPath);
        if (pageState == PathState.Inaccessible)
        {
            WarnUncheckableStalePage(entry, context);
            return StalePageAction.Carry;
        }

        if (pageState != PathState.File)
        {
            return StalePageAction.Drop;
        }

        // Never delete through a linked folder, or one that cannot be checked: it may point outside
        if (IsInsideLinkedFolder(root, entry, probe))
        {
            context.WriteLine($"Warning: did not delete stale page '{entry}': it is inside a linked folder or one that cannot be checked.");
            return StalePageAction.Carry;
        }

        // Without a record of the content ApiMark wrote, the file may not be ApiMark's: keep it for good
        if (recordedHash == null)
        {
            context.WriteLine($"Warning: did not delete stale page '{entry}': its page list entry has no record of the content ApiMark wrote, so it may not be ApiMark's.");
            return StalePageAction.Drop;
        }

        // A page that cannot be read now may be readable later, so it stays listed for a retry
        string currentHash;
        try
        {
            currentHash = ComputeContentHash(fullPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            context.WriteLine($"Warning: could not read stale page '{entry}' to check it, so it was not deleted: {ex.Message}");
            return StalePageAction.Carry;
        }

        // Changed content is the user's (an edit, or a new file at a path whose page was deleted)
        if (!string.Equals(currentHash, recordedHash, StringComparison.Ordinal))
        {
            context.WriteLine($"Warning: did not delete stale page '{entry}': it changed since ApiMark wrote it, so ApiMark no longer lists it.");
            return StalePageAction.Drop;
        }

        return StalePageAction.Delete;
    }

    /// <summary>
    ///     Writes the warning for a stale page that is kept listed because it, or its spelling on disk,
    ///     cannot be checked.
    /// </summary>
    /// <param name="entry">The stale entry.</param>
    /// <param name="context">Receives the warning.</param>
    private static void WarnUncheckableStalePage(string entry, IContext context) =>
        context.WriteLine($"Warning: could not check stale page '{entry}', so it was not deleted; it stays listed for a later run.");

    /// <summary>
    ///     Records the content of one page written by this run.
    /// </summary>
    /// <param name="root">Full path of the output folder.</param>
    /// <param name="entry">A valid entry written by this run.</param>
    /// <param name="context">Receives a warning when the page cannot be read.</param>
    /// <returns>
    ///     The content hash of the page, or <see langword="null"/> when it cannot be read; such an entry
    ///     records no content, so a later run never deletes the page.
    /// </returns>
    private static string? HashWrittenPage(string root, string entry, IContext context)
    {
        try
        {
            return ComputeContentHash(ToFullPath(root, entry));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            context.WriteLine($"Warning: could not read page '{entry}' to record its content, so a later run will not delete it: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    ///     Computes the recorded content of a file: the first <see cref="ContentHashLength"/> lower-case
    ///     hex digits of the SHA-256 of its bytes.
    /// </summary>
    /// <param name="fullPath">Full path of the file.</param>
    /// <returns>The content hash.</returns>
    /// <exception cref="IOException">Thrown when the file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Thrown when the file may not be read.</exception>
    private static string ComputeContentHash(string fullPath)
    {
        using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexStringLower(SHA256.HashData(stream), 0, ContentHashLength / 2);
    }

    /// <summary>
    ///     Deletes one stale page and the folders that leaves empty.
    /// </summary>
    /// <param name="root">Full path of the output folder.</param>
    /// <param name="entry">An entry that <see cref="ClassifyStalePage"/> marked for deletion.</param>
    /// <param name="context">Receives a warning when the page cannot be deleted.</param>
    /// <param name="probe">Determines what is at a full path (see <see cref="GetPathState"/>).</param>
    /// <returns>
    ///     <see langword="true"/> when the page was deleted or is gone; <see langword="false"/> when it
    ///     could not be deleted and must stay listed so a later run retries it.
    /// </returns>
    private static bool TryDeleteStalePage(string root, string entry, IContext context, Func<string, PathState> probe)
    {
        // A read-only or locked page stays listed so a later run retries it
        try
        {
            File.Delete(ToFullPath(root, entry));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            context.WriteLine($"Warning: could not delete stale page '{entry}': {ex.Message}");
            return false;
        }

        RemoveEmptyFolders(root, entry, probe);
        return true;
    }

    /// <summary>
    ///     Removes the folders of a deleted page that are now empty, from the innermost outward.
    /// </summary>
    /// <param name="root">Full path of the output folder, which is never removed.</param>
    /// <param name="entry">The entry of the deleted page.</param>
    /// <param name="probe">Determines what is at a full path (see <see cref="GetPathState"/>).</param>
    /// <remarks>
    ///     Stops at the first folder that is not empty, is not a plain folder, cannot be checked, is a
    ///     link, or cannot be removed; a folder that gains a file at the same time simply fails to
    ///     delete and is kept.
    /// </remarks>
    private static void RemoveEmptyFolders(string root, string entry, Func<string, PathState> probe)
    {
        var segments = entry.Split(EntrySeparator);
        for (var depth = segments.Length - 1; depth > 0; depth--)
        {
            var folder = Path.Join(root, string.Join(Path.DirectorySeparatorChar, segments[..depth]));
            try
            {
                if (probe(folder) != PathState.Directory || IsLink(folder) || Directory.EnumerateFileSystemEntries(folder).Any())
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
    ///     Determines whether any folder between the output folder and an entry's file is a link, or
    ///     cannot be checked.
    /// </summary>
    /// <param name="root">Full path of the output folder (itself not checked; the user chose it).</param>
    /// <param name="entry">A valid entry.</param>
    /// <param name="probe">Determines what is at a full path (see <see cref="GetPathState"/>).</param>
    /// <returns>
    ///     <see langword="true"/> when a folder on the way is a symbolic link or junction, or cannot be
    ///     checked (the same fail-safe policy as <see cref="IsLink"/>).
    /// </returns>
    private static bool IsInsideLinkedFolder(string root, string entry, Func<string, PathState> probe)
    {
        var segments = entry.Split(EntrySeparator);
        for (var depth = 1; depth < segments.Length; depth++)
        {
            var folder = Path.Join(root, string.Join(Path.DirectorySeparatorChar, segments[..depth]));
            var state = probe(folder);
            if (state == PathState.Inaccessible || (state == PathState.Directory && IsLink(folder)))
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
    /// <param name="probe">Determines what is at a full path (see <see cref="GetPathState"/>).</param>
    /// <returns>
    ///     <see cref="PathState.File"/> when each folder and the file are listed by their parent with
    ///     exactly this spelling (on a file system that ignores case, only the stored spelling matches);
    ///     <see cref="PathState.Missing"/> when a folder on the way is proven missing or a parent does
    ///     not list the spelling; <see cref="PathState.Inaccessible"/> when a folder on the way cannot be
    ///     checked or listed.
    /// </returns>
    /// <remarks>
    ///     The operating system says nothing reliable about case sensitivity (see
    ///     <see cref="PathHelpers.Comparer"/>), so the folder listings are the source of truth. A folder
    ///     that cannot be listed is reported, not skipped: an empty listing would wrongly prove absence.
    /// </remarks>
    private static PathState ExistsWithExactCase(string root, string entry, Func<string, PathState> probe)
    {
        // Legal segments hold no wildcard characters, so each one is a literal search pattern
        var options = new EnumerationOptions
        {
            MatchCasing = MatchCasing.CaseInsensitive,
            MatchType = MatchType.Simple,
            IgnoreInaccessible = false,
            AttributesToSkip = 0,
        };

        var parent = root;
        try
        {
            foreach (var segment in entry.Split(EntrySeparator))
            {
                var parentState = probe(parent);
                if (parentState != PathState.Directory)
                {
                    return parentState == PathState.Inaccessible ? PathState.Inaccessible : PathState.Missing;
                }

                if (!Directory.EnumerateFileSystemEntries(parent, segment, options)
                        .Any(path => string.Equals(Path.GetFileName(path), segment, StringComparison.Ordinal)))
                {
                    return PathState.Missing;
                }

                parent = Path.Join(parent, segment);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A folder that vanished proves absence; one that cannot be listed proves nothing
            return ClassifyProbeFailure(ex);
        }

        return PathState.File;
    }

    /// <summary>
    ///     Writes one <c>Warning:</c> line when the folder holds Markdown files that are not known to be
    ///     ApiMark's.
    /// </summary>
    /// <param name="root">Full path of the output folder.</param>
    /// <param name="known">
    ///     The entries written by this run and the entries other page lists in the folder name; these
    ///     are ApiMark's pages and are not counted.
    /// </param>
    /// <param name="context">Receives the warning.</param>
    /// <remarks>
    ///     Only the first run warns: later runs know which files are ApiMark's, and files they did not
    ///     write are deliberately the user's. Linked folders (symbolic links and junctions, the same
    ///     test as the deletion uses) are not searched, so the walk never follows a link; other reparse
    ///     points, such as cloud-storage placeholders, are searched. Case is ignored in the
    ///     comparison, because a file system that ignores case keeps the stored spelling of a page that
    ///     was overwritten under a different spelling.
    /// </remarks>
    private static void WarnAboutUnlistedPages(string root, IEnumerable<string> known, IContext context)
    {
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            AttributesToSkip = 0,
        };

        // Walk the folders by hand, so that only real links are skipped (the same test as IsLink):
        // other reparse points, such as cloud-storage placeholders, are searched like plain folders
        var knownIgnoringCase = new HashSet<string>(known, StringComparer.OrdinalIgnoreCase);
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
                                       !knownIgnoringCase.Contains(relative));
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
    ///     Writes a page list atomically: to a temporary file first, which then replaces the list.
    /// </summary>
    /// <param name="root">Full path of the output folder, which must exist.</param>
    /// <param name="manifestName">Name of the page list to write (see <see cref="GetFileName"/>).</param>
    /// <param name="entries">
    ///     The entries to list, each path with its recorded content or <see langword="null"/>; the first
    ///     entry of a path wins, and the list is sorted by path.
    /// </param>
    /// <remarks>
    ///     Each line is <c>&lt;content hash&gt; &lt;path&gt;</c>, or the path alone when no content is
    ///     recorded. The temporary name is <c>&lt;page list name&gt;.&lt;32 lower-case hex digits&gt;.tmp</c>; a key never
    ///     holds a <c>.</c>, so a temporary name can never be the name of any page list.
    /// </remarks>
    /// <exception cref="IOException">Thrown when the list cannot be written or replaced.</exception>
    /// <exception cref="UnauthorizedAccessException">Thrown when the list may not be written.</exception>
    private static void WriteManifest(string root, string manifestName, IEnumerable<KeyValuePair<string, string?>> entries)
    {
        // Sorted by path and with '\n' line endings, so the same pages always give the same bytes
        var lines = entries
            .DistinctBy(entry => entry.Key, StringComparer.Ordinal)
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => entry.Value == null ? entry.Key : entry.Value + ContentHashSeparator + entry.Key);
        var builder = new StringBuilder();
        foreach (var line in HeaderLines.Concat(lines))
        {
            builder.Append(line).Append('\n');
        }

        // Write next to the list and move it into place, so no reader ever sees a partial list
        var manifestPath = Path.Join(root, manifestName);
        var temporaryPath = Path.Join(root, $"{manifestName}.{Guid.NewGuid():N}{TemporaryExtension}");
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
    ///     a list left in the root of the output folder, for every output that shares the folder.
    /// </summary>
    /// <param name="root">Full path of the output folder.</param>
    /// <param name="probe">Determines what is at a full path (see <see cref="GetPathState"/>).</param>
    /// <remarks>
    ///     Best effort and never throws: only files in the root itself whose name is exactly a name
    ///     <see cref="WriteManifest"/> uses (<c>.apimark-manifest.&lt;32 hex digits&gt;.tmp</c> or
    ///     <c>.apimark-manifest-&lt;key&gt;.&lt;32 hex digits&gt;.tmp</c> with a lower-case key and lower-case
    ///     hex digits) and that were last written more than <see cref="LeftoverTemporaryFileAge"/> ago are
    ///     deleted, so the in-flight
    ///     temporary file of another run on the same folder is never touched; a file that cannot be
    ///     checked or deleted is left for a later run, and the sweep goes on with the next one.
    ///     Sweeping the temporary files of every output also clears the leftovers of an output that
    ///     was removed or renamed.
    /// </remarks>
    private static void DeleteLeftoverTemporaryFiles(string root, Func<string, PathState> probe)
    {
        try
        {
            if (probe(root) != PathState.Directory)
            {
                return;
            }

            var cutoff = DateTime.UtcNow - LeftoverTemporaryFileAge;
            var options = new EnumerationOptions { MatchType = MatchType.Simple, IgnoreInaccessible = true, AttributesToSkip = 0 };
            // The pattern also matches names a user may have chosen, so only exact names count
            var candidates = Directory.EnumerateFiles(root, FileName + "*" + TemporaryExtension, options)
                .Where(path => IsTemporaryPageListName(Path.GetFileName(path)));
            foreach (var path in candidates)
            {
                // One file that cannot be checked is skipped; it does not stop the sweep
                try
                {
                    if (probe(path) == PathState.File && File.GetLastWriteTimeUtc(path) < cutoff)
                    {
                        DeleteTemporaryFile(path);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Best effort only: a leftover temporary file is harmless and never packed
                    _ = ex;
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
