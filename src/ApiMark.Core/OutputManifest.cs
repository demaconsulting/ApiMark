using System.Security.Cryptography;
using System.Text;
using DemaConsulting.FileScope;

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
///         it did not write again. A file that ApiMark never listed or wrote is never deleted.
///     </para>
///     <para>
///         Ownership holds by content, not only by name: each entry records the start of the SHA-256
///         of the page as ApiMark wrote it, and a stale page is deleted only while its content still
///         matches. A page the user edited, or a file the user created at a listed path after
///         ApiMark's page was deleted, is kept with a warning and dropped from the list; so is an entry
///         without a recorded content (a list written before contents were recorded) and a listed page
///         that was replaced by a symbolic link or junction, which ApiMark never writes.
///     </para>
///     <para>
///         Several outputs may share one folder when each uses its own key: a run deletes only stale
///         pages of its own earlier list and never a page that another page list in the folder names;
///         such a page is handed over to that list (dropped from this one, kept on disk), so the output
///         that still lists it deletes it once it stops writing it.
///     </para>
///     <para>
///         File-system access goes through DemaConsulting.FileScope. Everything this unit reads, lists,
///         checks, writes, or deletes in the output folder goes through one scope in the block link
///         mode over the folder's real path: decisions are made on handles walked from the held folder,
///         so nothing is read or deleted through a symbolic link or junction inside the output folder,
///         also when the link appears while the run checks the page (on local file systems; on network
///         and unknown file systems FileScope falls back to name-based checks). The output folder
///         itself is the user's choice and may be reached through a link. Only the pages this run
///         wrote are read back through a trusted scope (faster): the page writer created them without
///         passing a link, so a link swapped in since then can only change the recorded content, never
///         what is deleted.
///     </para>
///     <para>
///         Safety rules: only <c>.md</c> entries that are legal relative paths inside the output folder
///         are ever deleted (checked by name rules and by <see cref="FsPath.TryResolveUnder"/>); a page
///         whose name changed only in case is kept when it is the file just written; a file that cannot
///         be deleted stays listed so a later run retries it; a page list of this output that exists
///         but cannot be read is left unchanged and nothing is deleted; when another page list cannot
///         be read, nothing is deleted. Only a proven absence counts as missing: a page list, output
///         folder, stale page or folder whose existence cannot be checked (for example access denied)
///         counts as present, so nothing is deleted through it, a stale page stays listed for a later
///         run, and an own list that cannot be checked is left unchanged. The new list is in place
///         before any page is deleted, still naming the pages about to be deleted, so a run that stops
///         at any moment never loses the ownership of a page; a list that cannot be written deletes
///         nothing, and the list on disk (the earlier or the new one) still names the stale pages for
///         a later run. One run at a time may use an output folder; each list is replaced atomically by
///         FileScope (written to a temporary file next to it and renamed over it), so a concurrent
///         reader never sees a partial list. A symbolic link or junction at the list's name is never
///         read or written through: it is left in place, with a warning, and nothing is deleted.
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

    /// <summary>
    ///     The digits of a recorded content: lower-case hexadecimal only, as
    ///     <see cref="Convert.ToHexStringLower(byte[], int, int)"/> writes them.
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

    /// <summary>What happened when a stale page marked for deletion was to be deleted.</summary>
    private enum DeleteOutcome
    {
        /// <summary>The page was deleted, or it is already gone.</summary>
        Deleted,

        /// <summary>
        ///     The page was not deleted: it was replaced or changed after its content was checked (its
        ///     identity, size, or last write time differs, or it is no longer a file).
        /// </summary>
        Changed,

        /// <summary>The page could not be checked again or deleted (a refusal or an operating-system error).</summary>
        Failed,
    }

    /// <summary>What a path on disk is, as far as it can be determined (see <see cref="GetPathState"/>).</summary>
    internal enum PathState
    {
        /// <summary>Nothing is at the path, and that is proven (the entry or a folder on the way is not found).</summary>
        Missing,

        /// <summary>A regular file is at the path.</summary>
        File,

        /// <summary>A folder is at the path.</summary>
        Directory,

        /// <summary>
        ///     The path is, or goes through, a symbolic link or junction that the scope refuses (the block
        ///     link mode); nothing is read or deleted through it.
        /// </summary>
        Link,

        /// <summary>Something other than a file, folder, or link is at the path (a device, pipe, or socket).</summary>
        Other,

        /// <summary>
        ///     It cannot be determined what is at the path (for example access denied, a sharing violation,
        ///     an unreachable network path, or a refusal of FileScope other than a link); it is treated as
        ///     present, so nothing is forgotten or deleted.
        /// </summary>
        Inaccessible,
    }

    /// <summary>
    ///     Determines what is at a path through a FileScope scope, without mistaking a path that cannot
    ///     be checked for a missing one.
    /// </summary>
    /// <remarks>
    ///     <c>File.Exists</c> and <c>Directory.Exists</c> answer <see langword="false"/> both for a
    ///     missing path and for one that cannot be accessed, so a page list or a stale page behind a
    ///     denied folder would look absent and be forgotten. <see cref="Scope.TryGetInfo"/> answers
    ///     with the kind of the entry, or refuses with a stable <see cref="PathFault"/> that
    ///     <see cref="ClassifyRefusal"/> maps; an operating-system error (thrown by the <c>Try</c> form)
    ///     is <see cref="PathState.Inaccessible"/>. In the block link mode a link at or on the way to
    ///     the path is refused, so it is <see cref="PathState.Link"/>; in the follow mode it is
    ///     followed. Stateless and thread-safe.
    /// </remarks>
    /// <param name="scope">The scope to ask. Must not be null.</param>
    /// <param name="path">The path to probe, absolute or relative to the scope's base folder.</param>
    /// <returns>The state of the path.</returns>
    internal static PathState GetPathState(Scope scope, string path)
    {
        try
        {
            if (scope.TryGetInfo(path, out var info, out var decision))
            {
                return info.Kind switch
                {
                    EntryKind.File => PathState.File,
                    EntryKind.Folder => PathState.Directory,
                    EntryKind.Link => PathState.Link,
                    _ => PathState.Other,
                };
            }

            return ClassifyRefusal(decision.Fault);
        }
        catch (Exception ex) when (IsFileScopeFailure(ex))
        {
            // An operating-system error that is not a decision proves nothing about absence
            return PathState.Inaccessible;
        }
    }

    /// <summary>
    ///     Maps the fault of a FileScope refusal to a <see cref="PathState"/>.
    /// </summary>
    /// <remarks>
    ///     Only <see cref="PathFault.NotFound"/> (the entry, or a folder on the way, does not exist) is a
    ///     proven absence, <see cref="PathState.Missing"/>; <see cref="PathFault.LinkRefused"/> is
    ///     <see cref="PathState.Link"/>; every other fault (for example a mount crossing, a changed
    ///     entry, or a network path the scope refuses) is <see cref="PathState.Inaccessible"/>, the
    ///     fail-safe answer. Stateless and thread-safe.
    /// </remarks>
    /// <param name="fault">The fault of the refusal.</param>
    /// <returns><see cref="PathState.Missing"/>, <see cref="PathState.Link"/>, or <see cref="PathState.Inaccessible"/>.</returns>
    internal static PathState ClassifyRefusal(PathFault fault) => fault switch
    {
        PathFault.NotFound => PathState.Missing,
        PathFault.LinkRefused => PathState.Link,
        _ => PathState.Inaccessible,
    };

    /// <summary>
    ///     Determines whether a value can be used as a page list key.
    /// </summary>
    /// <remarks>
    ///     The key becomes part of a file name in the root of the output folder, so the grammar is
    ///     deliberately narrow: 1 to <see cref="MaxKeyLength"/> ASCII letters, digits, <c>-</c> and
    ///     <c>_</c>, starting with a letter or digit. It holds no <c>.</c>, <c>/</c> or <c>\</c>, so a
    ///     page list name can never leave the folder or carry an extension, and it never starts with
    ///     <c>-</c>, so a key on a command line is never mistaken for an option. Stateless and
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
    ///     Determines whether a file name in the root of an output folder is a page list, rather than a
    ///     page or a user's file.
    /// </summary>
    /// <remarks>
    ///     Exact, so that only the names ApiMark writes are recognized and a user's file with a similar
    ///     name is not: <c>.apimark-manifest</c> and <c>.apimark-manifest-&lt;key&gt;</c> with a valid
    ///     lower-case key, both in exactly that case. The pack exclusion of the MSBuild package uses the
    ///     same grammar. A name that holds a folder separator is never a page list. No temporary name
    ///     is recognized: the temporary files of a page (<c>.apimark-&lt;hex&gt;.tmp</c>) and of a page
    ///     list (FileScope's <c>.fs-&lt;hex&gt;.tmp</c>) are neither page lists nor pages. Stateless and
    ///     thread-safe.
    /// </remarks>
    /// <param name="fileName">The file name (or relative path with <c>/</c> separators) to check; must not be null.</param>
    /// <returns><see langword="true"/> for a page list name; otherwise <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="fileName"/> is null.</exception>
    public static bool IsPageListFile(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return IsPageListName(fileName, strict: true);
    }

    /// <summary>
    ///     Finds the peer folder, if any, that is the same folder as the output folder once links,
    ///     junctions, short names, and case are resolved.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Two outputs that use the same page list in one physical folder would each delete the
    ///         other's pages as stale on every run. The MSBuild task cannot see through links on every
    ///         host, so it passes each run the folders of the other outputs that use the same page list
    ///         (<c>--page-list-peer</c>), and the tool calls this method before it writes anything.
    ///     </para>
    ///     <para>
    ///         Each path is resolved through <paramref name="workingDirectory"/>, so a relative path is
    ///         resolved against the working directory that scope captured, with the real path FileScope
    ///         reports (<see cref="Scope.TryGetRealPath"/>): symbolic links and junctions are followed, 8.3 short
    ///         names are expanded, every existing name is in its on-disk case, and the names that do not
    ///         exist yet are kept as written below the nearest existing folder, so a folder about to be
    ///         created is compared where it will be. The real paths are compared with
    ///         <see cref="PathIdentity.Comparer"/> (ignoring case on Windows and macOS). A path whose real
    ///         path cannot be determined (invalid, refused, or an operating-system error) never matches,
    ///         so a failure never reports a conflict that would hide the tool's own error for that path.
    ///     </para>
    ///     <para>Reads the file system, writes nothing. Stateless and thread-safe.</para>
    /// </remarks>
    /// <param name="workingDirectory">
    ///     The trusted scope of the run, which resolves relative paths and follows links. Must not be
    ///     null; it is not disposed here.
    /// </param>
    /// <param name="outputDirectory">The output folder of this run, absolute or relative. Must not be null.</param>
    /// <param name="peerDirectories">
    ///     The output folders of the other outputs that use the same page list, absolute or relative.
    ///     Must not be null; may be empty.
    /// </param>
    /// <returns>
    ///     The first entry of <paramref name="peerDirectories"/>, as given, that is the same folder as
    ///     <paramref name="outputDirectory"/>; <see langword="null"/> when none is, or when the real path
    ///     of <paramref name="outputDirectory"/> cannot be determined.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="workingDirectory"/>, <paramref name="outputDirectory"/>, or
    ///     <paramref name="peerDirectories"/> is null.
    /// </exception>
    public static string? FindPeerSharingFolder(Scope workingDirectory, string outputDirectory, IReadOnlyCollection<string> peerDirectories)
    {
        ArgumentNullException.ThrowIfNull(workingDirectory);
        ArgumentNullException.ThrowIfNull(outputDirectory);
        ArgumentNullException.ThrowIfNull(peerDirectories);

        // Resolve the output folder first; without it there is nothing to compare
        var ownRealPath = TryGetRealFolderPath(workingDirectory, outputDirectory);
        if (ownRealPath == null)
        {
            return null;
        }

        // The first peer that is the same physical folder is the conflict to report
        return peerDirectories.FirstOrDefault(peer =>
            TryGetRealFolderPath(workingDirectory, peer) is { } peerRealPath &&
            PathIdentity.Comparer.Equals(peerRealPath, ownRealPath));
    }

    /// <summary>
    ///     Gets the real path of a folder, which may not exist yet, without a trailing separator.
    /// </summary>
    /// <param name="scope">The trusted scope that resolves a relative path.</param>
    /// <param name="folder">The folder as given; may be empty or invalid.</param>
    /// <returns>The real path, or <see langword="null"/> when it cannot be determined.</returns>
    private static string? TryGetRealFolderPath(Scope scope, string folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return null;
        }

        try
        {
            return scope.TryGetRealPath(folder.Trim(), out var realPath, out _)
                ? Path.TrimEndingDirectorySeparator(realPath)
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Never a conflict from a failure: the tool reports its own error for the path
            _ = ex;
            return null;
        }
    }

    /// <summary>
    ///     Records the files written by this run in the plain page list (<see cref="FileName"/>) and, when
    ///     <paramref name="removeStale"/> is <see langword="true"/>, deletes the files the previous run
    ///     listed that this run did not write again; it never deletes a folder.
    /// </summary>
    /// <remarks>
    ///     Same as <see cref="Update(string, string?, IReadOnlyCollection{string}, bool, IContext)"/> with
    ///     no key; see there for the behavior, side effects and thread safety. Replaces the page list
    ///     before it deletes any page, naming the pages it is about to delete; when the list cannot be
    ///     written, it deletes nothing and writes a warning, and the list on disk is either the earlier
    ///     one or the new one, both still naming the stale pages for a later run.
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
    ///     Thrown when <paramref name="outputDirectory"/> is null, empty, white space, or a path form
    ///     that cannot be resolved, or when an entry of <paramref name="writtenFiles"/> is not a legal
    ///     relative <c>.md</c> path inside the folder.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="writtenFiles"/> or <paramref name="context"/> is null.
    /// </exception>
    public static void Update(string outputDirectory, IReadOnlyCollection<string> writtenFiles, bool removeStale, IContext context) =>
        Update(outputDirectory, key: null, writtenFiles, removeStale, context);

    /// <summary>
    ///     Records the files written by this run in this output's page list and, when
    ///     <paramref name="removeStale"/> is <see langword="true"/>, deletes the files the previous run with
    ///     the same list listed that this run did not write again; it never deletes a folder.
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
    ///         by the user after ApiMark's page was deleted), whose entry records no content, or that
    ///         was replaced by a symbolic link or junction is kept on disk, dropped from the list, and
    ///         named in one <c>Warning:</c> line; a page that cannot be read to check it stays listed so
    ///         a later run retries it, and so does a page that was replaced or changed between that
    ///         check and its deletion (its identity, size, and last write time are compared again right
    ///         before the deletion). Entries carried over keep the content recorded when ApiMark wrote
    ///         the page; only pages written by this run are read.
    ///     </para>
    ///     <para>
    ///         Side effects: deletes files under <paramref name="outputDirectory"/> (never a folder, so a
    ///         folder that the deletion leaves empty stays in place),
    ///         reads the other page lists in the root, replaces this output's page list there, and writes
    ///         <c>Warning:</c> and <c>Note:</c> lines to <paramref name="context"/> through
    ///         <see cref="IContext.WriteLine"/> for entries that are ignored, pages that could not be
    ///         deleted, and pages kept for another list. When this output's earlier page list exists but
    ///         cannot be read (or is a link), nothing is deleted and the list is left unchanged, with a
    ///         warning; when another page list cannot be read, nothing is deleted, with a warning, and
    ///         this output's list keeps naming its earlier pages that still exist. A page list, output
    ///         folder, stale page or folder whose existence cannot be checked (for example access denied)
    ///         counts as present: nothing is deleted through it, such a stale page stays listed with a
    ///         warning so a later run retries it, and when this output's own page list or the output
    ///         folder cannot be checked, nothing is deleted and the list is left unchanged, with a
    ///         warning. Warnings never fail the run.
    ///     </para>
    ///     <para>
    ///         Replaces the page list before it deletes any page, naming the pages it is about to
    ///         delete, so a run that stops at any moment leaves a list that owns every page still on
    ///         disk; once the pages are deleted, the list is written again without them (best effort:
    ///         when that fails, the published list still names the deleted pages with the content
    ///         ApiMark wrote, so the next run drops those entries and never deletes a file the user
    ///         created at such a path later, because its content differs). When
    ///         the list cannot be written, it deletes nothing and writes a warning; the list on disk is
    ///         then either the earlier one or the new one, and both still name the stale pages for a
    ///         later run.
    ///     </para>
    ///     <para>Not safe to call concurrently for the same output folder.</para>
    /// </remarks>
    /// <param name="outputDirectory">
    ///     Output folder, absolute or relative to the working directory. Must not be null, empty, or
    ///     white space.
    /// </param>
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
    ///     Thrown when <paramref name="outputDirectory"/> is null, empty, white space, or a path form
    ///     that cannot be resolved (a <see cref="PathException"/>), when <paramref name="key"/> is not
    ///     null and not valid, or when an entry of <paramref name="writtenFiles"/> is not a legal
    ///     relative <c>.md</c> path inside the folder. Nothing on disk is changed.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="writtenFiles"/> or <paramref name="context"/> is null.
    /// </exception>
    public static void Update(string outputDirectory, string? key, IReadOnlyCollection<string> writtenFiles, bool removeStale, IContext context) =>
        Update(outputDirectory, key, writtenFiles, removeStale, context, static (_, state) => state);

    /// <summary>
    ///     Same as <see cref="Update(string, string?, IReadOnlyCollection{string}, bool, IContext)"/>, with
    ///     a filter applied to every existence probe and a hook called right before each deletion.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Test seam: a test passes a filter that answers <see cref="PathState.Inaccessible"/> for chosen
    ///         paths, to check on every platform, without access-control setups, that a path that cannot be
    ///         checked is treated as present. The filter receives the full path as the user sees it (the
    ///         output folder as given, resolved against the working directory, joined with the entry) and
    ///         the state FileScope reported. Production code always passes the identity filter.
    ///     </para>
    ///     <para>
    ///         A test also passes a hook that replaces or changes a stale page after its content was
    ///         checked and before it is deleted, to check that such a page is kept. The hook receives the
    ///         full path of the page as the user sees it, after the page list is published and before the
    ///         page is checked again and deleted. Production code passes none.
    ///     </para>
    /// </remarks>
    /// <param name="outputDirectory">Output folder, absolute or relative. Must not be null, empty, or white space.</param>
    /// <param name="key">Key that names this output's page list, or <see langword="null"/> for the plain list.</param>
    /// <param name="writtenFiles">Paths of the files written by this run, relative to <paramref name="outputDirectory"/>.</param>
    /// <param name="removeStale"><see langword="true"/> to delete stale pages; <see langword="false"/> for keep mode.</param>
    /// <param name="context">Receives the warning and note lines. Must not be null.</param>
    /// <param name="probeFilter">Maps the full path and the probed state to the state to use. Must not be null.</param>
    /// <param name="beforeDelete">
    ///     Called with the full path of each stale page right before it is checked again and deleted;
    ///     <see langword="null"/> (the default) for none.
    /// </param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="outputDirectory"/> is null, empty, white space, or a path form
    ///     that cannot be resolved, when <paramref name="key"/> is not null and not valid, or when an
    ///     entry of <paramref name="writtenFiles"/> is not a legal relative <c>.md</c> path inside the folder.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="writtenFiles"/>, <paramref name="context"/> or <paramref name="probeFilter"/> is null.
    /// </exception>
    internal static void Update(
        string outputDirectory,
        string? key,
        IReadOnlyCollection<string> writtenFiles,
        bool removeStale,
        IContext context,
        Func<string, PathState, PathState> probeFilter,
        Action<string>? beforeDelete = null)
    {
        // Validate the arguments before touching the disk
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        ArgumentNullException.ThrowIfNull(writtenFiles);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(probeFilter);
        var manifestName = GetFileName(key);

        // Resolve the output folder once against the working directory, as the page writer does
        using var workingDirectory = Scope.Trusted();
        var root = workingDirectory.Resolve(outputDirectory);
        var invalid = writtenFiles.FirstOrDefault(entry => !IsSafeEntry(root, entry));
        if (invalid != null)
        {
            throw new ArgumentException($"Written file '{invalid}' is not a relative Markdown page path inside the output folder.", nameof(writtenFiles));
        }

        // The output folder itself is the user's choice, so it is probed following links. A folder
        // that cannot be checked may hold an earlier list, so it is left exactly as it is; with
        // nothing written and no folder, there is nothing to record or clean up
        var written = new HashSet<string>(writtenFiles, StringComparer.Ordinal);
        var rootState = probeFilter(root, GetPathState(workingDirectory, root));
        if (rootState == PathState.Inaccessible)
        {
            context.WriteLine($"Warning: could not check the output folder '{root}', so no stale pages were deleted and the page list was left unchanged.");
            return;
        }

        if (rootState != PathState.Directory)
        {
            if (written.Count > 0)
            {
                context.WriteLine($"Warning: could not record the pages in the output folder '{root}', so no stale pages were deleted: it is not a folder.");
            }

            return;
        }

        // Every read, listing, check, write, and deletion below goes through one scope in the block
        // link mode over the folder, so nothing is ever read or deleted through a link inside it
        using var folder = OutputFolder.TryOpen(workingDirectory, root, probeFilter, out var openFailure);
        if (folder == null)
        {
            context.WriteLine($"Warning: could not check the output folder '{root}', so no stale pages were deleted and the page list was left unchanged: {openFailure}");
            return;
        }

        // An earlier list that exists but cannot be read or checked still owns its pages: delete
        // nothing and leave it in place, so a later run that can read it still removes those pages
        if (!TryReadPreviousEntries(folder, manifestName, context, out var previous))
        {
            return;
        }

        // The pages of other outputs that share the folder are never deleted; when one of their
        // lists cannot be read, its pages are unknown, so nothing at all is deleted this run
        var otherEntries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (removeStale && !TryReadOtherPageLists(folder, manifestName, context, otherEntries))
        {
            removeStale = false;
        }

        // Decide what happens to each earlier entry without deleting anything yet: vanished pages are
        // dropped, kept pages are carried over so a later run can still remove them, pages another
        // list names are handed over to that list, and stale pages are marked for deletion together
        // with the stamp of the file whose content was checked. Carried and pending entries keep the
        // content recorded when ApiMark wrote the page
        var carried = new List<KeyValuePair<string, string?>>();
        var pending = new List<(KeyValuePair<string, string?> Entry, FileStamp Stamp)>();
        var keptForOthers = 0;
        var keepingLists = new SortedSet<string>(StringComparer.Ordinal);
        if (previous == null)
        {
            // First run: nothing is known to be ApiMark's, so nothing is deleted; the pages of
            // other lists are known to be ApiMark's, so they are not counted as unlisted
            if (removeStale)
            {
                WarnAboutUnlistedPages(folder, written.Concat(otherEntries.Keys), context);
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
                    // be checked, or that sits behind a link, may still be there, so it is counted as kept
                    if (folder.GetState(entry) is PathState.File or PathState.Inaccessible or PathState.Link)
                    {
                        keptForOthers++;
                        keepingLists.Add(otherList);
                    }

                    continue;
                }

                // Keep mode deletes nothing and reads no stale page: every earlier page still on
                // disk, or that cannot be checked, stays listed with its recorded content
                var action = StalePageAction.Drop;
                var stamp = default(FileStamp);
                if (removeStale)
                {
                    action = ClassifyStalePage(folder, entry, earlier.Value, written, context, out stamp);
                }
                else if (folder.GetState(entry) is PathState.File or PathState.Inaccessible or PathState.Link)
                {
                    action = StalePageAction.Carry;
                }

                if (action == StalePageAction.Carry)
                {
                    carried.Add(earlier);
                }
                else if (action == StalePageAction.Delete)
                {
                    pending.Add((earlier, stamp));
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
            .Select(entry => new KeyValuePair<string, string?>(entry, HashWrittenPage(workingDirectory, root, entry, context)))
            .ToList();

        // Publish the new list before deleting anything, still naming the pages about to be deleted:
        // a run that stops at any later moment leaves a list that owns every page still on disk, and
        // a list that cannot be written leaves every page as it was (the earlier list, or the new one
        // when the refusal came after the replacement; both name every stale page)
        var published = writtenEntries.Concat(carried).Concat(pending.Select(p => p.Entry)).ToList();
        if (!folder.WriteText(manifestName, BuildManifestText(published), out var writeFailure))
        {
            context.WriteLine($"Warning: could not write the ApiMark page list '{folder.DisplayPath(manifestName)}', so no stale pages were deleted; the list on disk is either the earlier or the new one, and both still name the stale pages for a later run: {writeFailure}");
            return;
        }

        // Delete the stale pages and track exactly the ones that are gone; a page that cannot be
        // deleted, or that was replaced or changed since its content was checked, is not tracked
        var deleted = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (earlier, stamp) in pending)
        {
            beforeDelete?.Invoke(folder.DisplayPath(earlier.Key));
            if (TryDeleteStalePage(folder, earlier.Key, stamp, context))
            {
                deleted.Add(earlier.Key);
            }
        }

        // Rewrite the published list minus exactly the deleted pages, so every other entry (a written
        // or carried page, and a pending page that was not deleted) stays listed with its recorded
        // content and a later run checks it again. Best effort and silent: the published list is
        // already consistent, and it names each deleted page with the content ApiMark wrote, so the
        // next run drops the entry and keeps any file created at that path since (other content)
        if (deleted.Count > 0)
        {
            _ = folder.WriteText(manifestName, BuildManifestText(published.Where(entry => !deleted.Contains(entry.Key))), out _);
        }
    }

    /// <summary>
    ///     Reads the entries of every other page list in the root of the output folder: every file-system
    ///     entry with a page list name.
    /// </summary>
    /// <param name="folder">The output folder.</param>
    /// <param name="manifestName">Name of this output's own page list, which is skipped (in any case).</param>
    /// <param name="context">Receives a warning when a list cannot be read.</param>
    /// <param name="entries">
    ///     Filled with the path of every entry of the other lists (case ignored; the recorded content is
    ///     not needed), mapped to the name of the first list that names it. Entries are not validated:
    ///     an invalid entry never equals a valid own entry.
    /// </param>
    /// <returns>
    ///     <see langword="false"/> when the folder cannot be listed or another list cannot be read, so the
    ///     caller must delete nothing; otherwise <see langword="true"/>.
    /// </returns>
    /// <remarks>
    ///     Names are matched leniently (any case of the prefix and key), so a list that might be another
    ///     output's always protects its pages; the own list is compared ignoring case, so on a file system
    ///     that ignores case it is never read as another list. An entry with a page list name that is not
    ///     a file (such as a folder, a link, or an entry that cannot be checked) counts as a list that
    ///     cannot be read, so nothing is deleted.
    /// </remarks>
    private static bool TryReadOtherPageLists(
        OutputFolder folder,
        string manifestName,
        IContext context,
        Dictionary<string, string> entries)
    {
        // List the root only: page lists are never written to subfolders
        var listing = folder.List(string.Empty, out _, out var listFailure);
        if (listing == null)
        {
            context.WriteLine($"Warning: could not list the ApiMark page lists of other outputs in '{folder.Root}', so no stale pages were deleted: {listFailure}");
            return false;
        }

        // Lenient on case on purpose: a list in another case may still own pages, and treating it
        // as another output's list can only keep pages, never delete them
        var names = listing
            .Select(entry => entry.Name)
            .Where(name => IsPageListName(name, strict: false) &&
                           !string.Equals(name, manifestName, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .ToArray();

        // Collect every entry; the first list that names a page is the one reported in the note
        foreach (var name in names)
        {
            var path = folder.DisplayPath(name);
            if (folder.GetState(name) != PathState.File)
            {
                // A folder, a link, an entry that cannot be checked, or one that has just vanished
                context.WriteLine($"Warning: could not read the ApiMark page list '{path}' of another output, so no stale pages were deleted: it is not a file or cannot be checked.");
                return false;
            }

            var text = folder.ReadText(name, out var readFailure);
            if (text == null)
            {
                context.WriteLine($"Warning: could not read the ApiMark page list '{path}' of another output, so no stale pages were deleted: {readFailure}");
                return false;
            }

            // Protection is by path, whatever content an entry records: the path is the text after
            // the first space, or the whole line for an entry without a recorded content
            foreach (var line in SplitLines(text).Where(line => line.Length > 0 && !line.StartsWith('#')))
            {
                var separator = line.IndexOf(ContentHashSeparator);
                entries.TryAdd(separator < 0 ? line : line[(separator + 1)..], name);
            }
        }

        return true;
    }

    /// <summary>
    ///     Determines whether a file name is a page list name.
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
    ///     Reads the valid entries of this output's earlier page list.
    /// </summary>
    /// <param name="folder">The output folder.</param>
    /// <param name="manifestName">Name of this output's page list.</param>
    /// <param name="context">Receives a warning for every ignored entry and for an unreadable list.</param>
    /// <param name="entries">
    ///     <see langword="null"/> when there is no page list or it cannot be read or checked; otherwise the distinct
    ///     valid entries, each path mapped to its recorded content, or to <see langword="null"/> when
    ///     the entry records none (the first occurrence of a path wins; invalid entries are dropped
    ///     with a warning).
    /// </param>
    /// <returns>
    ///     <see langword="false"/> when the page list exists but cannot be read (a file-system or
    ///     permission error, or a link, which is never read), or when whether it exists cannot be
    ///     checked, so the caller must delete nothing and leave the list as it is; otherwise
    ///     <see langword="true"/>.
    /// </returns>
    /// <remarks>
    ///     An entry is either <c>&lt;16 lower-case hex digits&gt; &lt;path&gt;</c> or a path alone (no
    ///     recorded content). A valid path never holds a space, so any other line with a space is
    ///     invalid. Only a list proven missing means a first run; a folder at the list's path falls
    ///     through to the read, which fails and is reported as an unreadable list.
    /// </remarks>
    private static bool TryReadPreviousEntries(
        OutputFolder folder,
        string manifestName,
        IContext context,
        out Dictionary<string, string?>? entries)
    {
        // No list means no earlier run in this folder (or one from before page lists existed); a
        // list that cannot be checked may exist and own pages, so it is never taken for a first run
        entries = null;
        var manifestPath = folder.DisplayPath(manifestName);
        var manifestState = folder.GetState(manifestName);
        if (manifestState == PathState.Missing)
        {
            return true;
        }

        if (manifestState == PathState.Inaccessible)
        {
            context.WriteLine($"Warning: could not read the ApiMark page list '{manifestPath}', so no stale pages were deleted and the list was left unchanged: its access could not be checked.");
            return false;
        }

        if (manifestState == PathState.Link)
        {
            context.WriteLine($"Warning: could not read the ApiMark page list '{manifestPath}', so no stale pages were deleted and the list was left unchanged: it is a symbolic link or junction, which ApiMark never reads.");
            return false;
        }

        var text = folder.ReadText(manifestName, out var readFailure);
        if (text == null)
        {
            context.WriteLine($"Warning: could not read the ApiMark page list '{manifestPath}', so no stale pages were deleted and the list was left unchanged: {readFailure}");
            return false;
        }

        // Keep only entries that are legal pages inside the folder; anything else may have been
        // edited by hand or written by someone else, so it is never deleted and never carried over
        entries = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var line in SplitLines(text).Where(line => line.Length > 0 && !line.StartsWith('#')))
        {
            if (TryParseEntry(line, out var path, out var hash) && IsSafeEntry(folder.Root, path))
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
    ///     Splits a page list into its lines, as <c>File.ReadAllLines</c> does.
    /// </summary>
    /// <param name="text">The text of a page list.</param>
    /// <returns>The lines, split at <c>\n</c>, <c>\r</c>, and <c>\r\n</c>, without the line ends.</returns>
    private static List<string> SplitLines(string text)
    {
        var lines = new List<string>();
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            lines.Add(line);
        }

        return lines;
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

        // Exactly the form BuildManifestText writes; anything else is not ApiMark's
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
    ///     letters, and back slashes; <see cref="FsPath.TryResolveUnder"/> is a second, independent
    ///     check that refuses rooted, device, reserved, and escaping paths.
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

        // Second layer: FileScope must resolve the entry under the folder
        return FsPath.TryResolveUnder(root, entry, out _, out _);
    }

    /// <summary>
    ///     Decides what happens to one stale page in remove mode, without changing anything on disk.
    /// </summary>
    /// <param name="folder">The output folder.</param>
    /// <param name="entry">A valid earlier entry that this run did not write.</param>
    /// <param name="recordedHash">
    ///     The content recorded for the entry when ApiMark wrote the page, or <see langword="null"/>
    ///     when the entry records none.
    /// </param>
    /// <param name="written">The entries written by this run.</param>
    /// <param name="context">Receives a warning when the page is kept on disk.</param>
    /// <param name="stamp">
    ///     For <see cref="StalePageAction.Delete"/>, the identity, size, and last write time of the file
    ///     whose content was checked, taken right before it was read, so the deletion can check that it
    ///     is still that file; otherwise <see langword="default"/>.
    /// </param>
    /// <returns>
    ///     <see cref="StalePageAction.Drop"/> when the page is gone, may be the file just written, has
    ///     no recorded content, changed since ApiMark wrote it, or is now a link;
    ///     <see cref="StalePageAction.Carry"/> when a safety rule keeps it for a later run (including a
    ///     page or folder that cannot be checked, and a page inside a linked folder);
    ///     otherwise (the page is unchanged) <see cref="StalePageAction.Delete"/>.
    /// </returns>
    /// <remarks>
    ///     The scope refuses links before the page is read, so nothing is ever read through a link.
    ///     Only a page proven missing is dropped as gone; one that cannot be checked stays listed.
    /// </remarks>
    private static StalePageAction ClassifyStalePage(
        OutputFolder folder,
        string entry,
        string? recordedHash,
        HashSet<string> written,
        IContext context,
        out FileStamp stamp)
    {
        stamp = default;

        // A name that changed only in case may be the very file just written, on a file system that
        // ignores case; delete only when both spellings exist as separate entries on disk. A spelling
        // that cannot be checked proves nothing, so the entry is kept listed for a later run
        var twin = written.FirstOrDefault(w => string.Equals(w, entry, StringComparison.OrdinalIgnoreCase));
        if (twin != null)
        {
            var entryState = ExistsWithExactCase(folder, entry);
            if (entryState == PathState.Missing)
            {
                return StalePageAction.Drop;
            }

            var twinState = ExistsWithExactCase(folder, twin);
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
        var pageState = folder.GetState(entry);
        if (pageState == PathState.Inaccessible)
        {
            WarnUncheckableStalePage(entry, context);
            return StalePageAction.Carry;
        }

        // Never read or delete through a linked folder, or one that cannot be checked: it may point
        // outside. The scope refuses a path through a link, so a linked folder is found here too
        if (pageState is PathState.File or PathState.Link && IsInsideLinkedFolder(folder, entry))
        {
            context.WriteLine($"Warning: did not delete stale page '{entry}': it is inside a linked folder or one that cannot be checked.");
            return StalePageAction.Carry;
        }

        // A page that the user replaced by a link is not the file ApiMark wrote: keep it for good
        if (pageState == PathState.Link)
        {
            context.WriteLine($"Warning: did not delete stale page '{entry}': it is now a symbolic link or junction, which ApiMark never writes, so ApiMark no longer lists it.");
            return StalePageAction.Drop;
        }

        if (pageState != PathState.File)
        {
            return StalePageAction.Drop;
        }

        // Without a record of the content ApiMark wrote, the file may not be ApiMark's: keep it for good
        if (recordedHash == null)
        {
            context.WriteLine($"Warning: did not delete stale page '{entry}': its page list entry has no record of the content ApiMark wrote, so it may not be ApiMark's.");
            return StalePageAction.Drop;
        }

        // A page that cannot be read now may be readable later, so it stays listed for a retry. The
        // stamp of the file is taken before it is read, so any change after that shows at the deletion
        var currentHash = folder.ComputeContentHash(entry, out var checkedStamp, out var readFailure);
        if (currentHash == null)
        {
            context.WriteLine($"Warning: could not read stale page '{entry}' to check it, so it was not deleted: {readFailure}");
            return StalePageAction.Carry;
        }

        // Changed content is the user's (an edit, or a new file at a path whose page was deleted)
        if (!string.Equals(currentHash, recordedHash, StringComparison.Ordinal))
        {
            context.WriteLine($"Warning: did not delete stale page '{entry}': it changed since ApiMark wrote it, so ApiMark no longer lists it.");
            return StalePageAction.Drop;
        }

        stamp = checkedStamp;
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
    /// <param name="workingDirectory">
    ///     The trusted scope of the run. It follows links: the page writer created the page without
    ///     passing a link, so a link swapped in since then can only change the recorded content.
    /// </param>
    /// <param name="root">Full path of the output folder.</param>
    /// <param name="entry">A valid entry written by this run.</param>
    /// <param name="context">Receives a warning when the page cannot be read.</param>
    /// <returns>
    ///     The content hash of the page, or <see langword="null"/> when it cannot be read; such an entry
    ///     records no content, so a later run never deletes the page.
    /// </returns>
    private static string? HashWrittenPage(Scope workingDirectory, string root, string entry, IContext context)
    {
        string reason;
        try
        {
            if (workingDirectory.TryOpenRead(FsPath.ResolveUnder(root, entry), out var file, out var decision))
            {
                using var opened = file;
                return HashContent(opened.Stream);
            }

            reason = decision.Message;
        }
        catch (Exception ex) when (IsFileScopeFailure(ex))
        {
            reason = ex.Message;
        }

        context.WriteLine($"Warning: could not read page '{entry}' to record its content, so a later run will not delete it: {reason}");
        return null;
    }

    /// <summary>
    ///     Computes the recorded content of a file: the first <see cref="ContentHashLength"/> lower-case
    ///     hex digits of the SHA-256 of its bytes.
    /// </summary>
    /// <param name="stream">The content, read from its start to its end.</param>
    /// <returns>The content hash.</returns>
    /// <exception cref="IOException">Thrown when the content cannot be read.</exception>
    private static string HashContent(Stream stream) =>
        Convert.ToHexStringLower(SHA256.HashData(stream), 0, ContentHashLength / 2);

    /// <summary>
    ///     Deletes one stale page, unless it was replaced or changed since its content was checked; the
    ///     folders it was in are never deleted, also when they are now empty.
    /// </summary>
    /// <param name="folder">The output folder.</param>
    /// <param name="entry">An entry that <see cref="ClassifyStalePage"/> marked for deletion.</param>
    /// <param name="checkedStamp">The stamp of the file whose content <see cref="ClassifyStalePage"/> checked.</param>
    /// <param name="context">Receives a warning when the page is not deleted.</param>
    /// <returns>
    ///     <see langword="true"/> when the page was deleted or is gone; <see langword="false"/> when it
    ///     was not deleted (it cannot be deleted, or it is no longer the file that was checked) and must
    ///     stay listed so a later run checks it again.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         The content check and the deletion are separate steps, and FileScope cannot delete the
    ///         very handle that was hashed, so right before the deletion the file's identity, size, and
    ///         last write time are compared with those taken before the hash; a page replaced (for
    ///         example by a rename over it) or rewritten in between is kept. A swap in the short moment
    ///         between this check and the deletion by name, or a rewrite that keeps identity, size, and
    ///         time, is not detected (pending demaconsulting/FileScope#31); the one-run-per-folder rule
    ///         excludes both in practice.
    ///     </para>
    ///     <para>
    ///         FileScope has no race-safe deletion of an empty folder (only a name-based one, which a link
    ///         swapped in on the way could redirect), and an empty folder holds no stale content, so
    ///         emptied folders are left in place (pending demaconsulting/FileScope#30).
    ///     </para>
    /// </remarks>
    private static bool TryDeleteStalePage(OutputFolder folder, string entry, FileStamp checkedStamp, IContext context)
    {
        switch (folder.Delete(entry, checkedStamp, out var deleteFailure))
        {
            case DeleteOutcome.Deleted:
                return true;

            case DeleteOutcome.Changed:
                // Not the file whose content was checked: it may be the user's, so check it again later
                context.WriteLine($"Warning: did not delete stale page '{entry}': it was replaced or changed after ApiMark checked it, so it stays listed for a later run.");
                return false;

            default:
                // A read-only or locked page, or one the scope now refuses, stays listed so a later run retries it
                context.WriteLine($"Warning: could not delete stale page '{entry}': {deleteFailure}");
                return false;
        }
    }

    /// <summary>
    ///     Determines whether any folder between the output folder and an entry's file is a link, or
    ///     cannot be checked.
    /// </summary>
    /// <param name="folder">The output folder (itself not checked; the user chose it).</param>
    /// <param name="entry">A valid entry.</param>
    /// <returns>
    ///     <see langword="true"/> when a folder on the way is a symbolic link or junction, or cannot be
    ///     checked.
    /// </returns>
    private static bool IsInsideLinkedFolder(OutputFolder folder, string entry)
    {
        var segments = entry.Split(EntrySeparator);
        for (var depth = 1; depth < segments.Length; depth++)
        {
            var state = folder.GetState(string.Join(EntrySeparator, segments[..depth]));
            if (state is PathState.Inaccessible or PathState.Link)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Determines whether an entry exists on disk with exactly the given case in every segment.
    /// </summary>
    /// <param name="folder">The output folder.</param>
    /// <param name="entry">A valid entry.</param>
    /// <returns>
    ///     <see cref="PathState.File"/> when each folder and the file are listed by their parent with
    ///     exactly this spelling (on a file system that ignores case, only the stored spelling matches);
    ///     <see cref="PathState.Missing"/> when a folder on the way is proven missing or a parent does
    ///     not list the spelling; <see cref="PathState.Link"/> when a folder on the way is a link;
    ///     <see cref="PathState.Inaccessible"/> when a folder on the way cannot be checked or listed.
    /// </returns>
    /// <remarks>
    ///     The operating system says nothing reliable about case sensitivity (see
    ///     <see cref="PathHelpers.Comparer"/>), so the folder listings, which report names as stored,
    ///     are the source of truth. A folder that cannot be listed is reported, not skipped: an empty
    ///     listing would wrongly prove absence.
    /// </remarks>
    private static PathState ExistsWithExactCase(OutputFolder folder, string entry)
    {
        var parent = string.Empty;
        foreach (var segment in entry.Split(EntrySeparator))
        {
            // Only a plain folder is listed; a link is reported, and anything else proves absence
            var parentState = folder.GetState(parent);
            if (parentState != PathState.Directory)
            {
                return parentState is PathState.Inaccessible or PathState.Link ? parentState : PathState.Missing;
            }

            // A folder that vanished proves absence; one that cannot be listed proves nothing
            var listing = folder.List(parent, out var listFailure, out _);
            if (listing == null)
            {
                return listFailure is PathState.Missing or PathState.Link ? listFailure : PathState.Inaccessible;
            }

            if (!listing.Any(child => string.Equals(child.Name, segment, StringComparison.Ordinal)))
            {
                return PathState.Missing;
            }

            parent = parent.Length == 0 ? segment : parent + EntrySeparator + segment;
        }

        return PathState.File;
    }

    /// <summary>
    ///     Writes one <c>Warning:</c> line when the folder holds Markdown files that are not known to be
    ///     ApiMark's.
    /// </summary>
    /// <param name="folder">The output folder.</param>
    /// <param name="known">
    ///     The entries written by this run and the entries other page lists in the folder name; these
    ///     are ApiMark's pages and are not counted.
    /// </param>
    /// <param name="context">Receives the warning.</param>
    /// <remarks>
    ///     Only the first run warns: later runs know which files are ApiMark's, and files they did not
    ///     write are deliberately the user's. The scope's listings report a symbolic link or junction
    ///     as a link, which the walk never enters; other reparse points, such as cloud-storage
    ///     placeholders, are listed as folders and searched. Case is ignored in the comparison,
    ///     because a file system that ignores case keeps the stored spelling of a page that was
    ///     overwritten under a different spelling. A folder that cannot be listed is skipped: the count
    ///     only feeds a warning.
    /// </remarks>
    private static void WarnAboutUnlistedPages(OutputFolder folder, IEnumerable<string> known, IContext context)
    {
        var knownIgnoringCase = new HashSet<string>(known, StringComparer.OrdinalIgnoreCase);
        var unlisted = 0;
        var pending = new Stack<string>();
        pending.Push(string.Empty);
        while (pending.Count > 0)
        {
            var parent = pending.Pop();
            var listing = folder.List(parent, out _, out _);
            foreach (var child in listing ?? Enumerable.Empty<ScopedEntry>())
            {
                var path = parent.Length == 0 ? child.Name : parent + EntrySeparator + child.Name;
                if (child.Kind == EntryKind.Folder)
                {
                    pending.Push(path);
                }
                else if (child.Kind == EntryKind.File &&
                         child.Name.EndsWith(PageExtension, StringComparison.OrdinalIgnoreCase) &&
                         !knownIgnoringCase.Contains(path))
                {
                    unlisted++;
                }
            }
        }

        if (unlisted > 0)
        {
            context.WriteLine(
                $"Warning: '{folder.Root}' has no ApiMark page list from an earlier run; {unlisted} Markdown file(s) " +
                "that this run did not write were left in place. Delete any stale pages by hand once.");
        }
    }

    /// <summary>
    ///     Builds the text of a page list.
    /// </summary>
    /// <param name="entries">
    ///     The entries to list, each path with its recorded content or <see langword="null"/>; the first
    ///     entry of a path wins, and the list is sorted by path.
    /// </param>
    /// <returns>
    ///     The header lines and one line per entry, each ended by <c>\n</c>: <c>&lt;content hash&gt; &lt;path&gt;</c>,
    ///     or the path alone when no content is recorded.
    /// </returns>
    private static string BuildManifestText(IEnumerable<KeyValuePair<string, string?>> entries)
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

        return builder.ToString();
    }

    /// <summary>
    ///     Determines whether an exception is a file-system failure that a FileScope <c>Try</c> form or
    ///     the scope creation can throw, which this unit reports instead of failing the run.
    /// </summary>
    /// <param name="ex">The exception.</param>
    /// <returns>
    ///     <see langword="true"/> for <see cref="IOException"/>, <see cref="UnauthorizedAccessException"/>
    ///     (including <see cref="PathAccessException"/>), and <see cref="PathException"/>; otherwise
    ///     <see langword="false"/>.
    /// </returns>
    private static bool IsFileScopeFailure(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or PathException;

    /// <summary>
    ///     The identity, size, and last write time of a stale page, taken from FileScope's
    ///     <see cref="ScopedEntryInfo"/> right before its content is read, and compared again right
    ///     before it is deleted.
    /// </summary>
    /// <remarks>
    ///     FileScope cannot delete the very handle whose content was hashed, so the deletion checks that
    ///     the name still leads to the same, unchanged file: a different <see cref="FileId"/> means it was
    ///     replaced (for example by a rename over it), a different size or time means it was rewritten.
    ///     Under reduced guarantees the identity may be <see langword="default"/> on both sides, and then
    ///     only the size and time tell.
    /// </remarks>
    /// <param name="Id">The identity of the file (volume and index, or device and inode).</param>
    /// <param name="Length">The length of the file in bytes.</param>
    /// <param name="LastWriteTimeUtc">The time the file's content was last written, in UTC.</param>
    private readonly record struct FileStamp(FileId Id, long Length, DateTime LastWriteTimeUtc)
    {
        /// <summary>Takes the stamp of a queried entry.</summary>
        /// <param name="info">The metadata FileScope read from the entry's handle.</param>
        /// <returns>The stamp.</returns>
        public static FileStamp Of(ScopedEntryInfo info) => new(info.FileId, info.Length, info.LastWriteTimeUtc);
    }

    /// <summary>
    ///     The output folder as the page list machinery reads, lists, checks, writes, and deletes in it:
    ///     one FileScope scope in the block link mode over the folder's real path.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The scope is created once per update with <see cref="LinkMode.Block"/> over the real path of
    ///         the output folder (so a linked output folder, an 8.3 short name, or a link such as
    ///         <c>/var</c> on macOS above it does not matter), holds the folder's handle, and walks every
    ///         path one name at a time from it without following links, deciding on the opened handles:
    ///         a symbolic link or junction at or on the way to an entry is refused
    ///         (<see cref="PathFault.LinkRefused"/>), also when it appears while the run checks the
    ///         entry. <see cref="ScopeOptions.AllowHardLinks"/> is set, because ApiMark only hashes a
    ///         stale page and removes one name, both harmless for a file with a second hard link (for
    ///         example after a copy with hard links). <see cref="ScopeOptions.AcceptReducedGuarantees"/>
    ///         is set, so stale pages are still removed in containers (overlay file systems), on network
    ///         shares, and on other file systems that FileScope does not know to be local; there it
    ///         falls back to name-based checks, which are never weaker than plain .NET calls.
    ///     </para>
    ///     <para>
    ///         Entries are <c>/</c>-separated paths relative to the output folder, already checked by
    ///         <see cref="IsSafeEntry"/>; the empty string is the folder itself. Every operation turns a
    ///         refusal or an operating-system error into a reason, so a fault never escapes as an
    ///         exception. Used from one thread.
    ///     </para>
    /// </remarks>
    private sealed class OutputFolder : IDisposable
    {
        /// <summary>UTF-8 without a byte-order mark, the encoding of every page list.</summary>
        private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

        /// <summary>The block-mode scope over <see cref="_realRoot"/>.</summary>
        private readonly Scope _scope;

        /// <summary>The real path of the output folder: links, short names, and case resolved.</summary>
        private readonly string _realRoot;

        /// <summary>The test seam applied to every existence probe (identity in production).</summary>
        private readonly Func<string, PathState, PathState> _probeFilter;

        /// <summary>
        ///     Initializes a new instance that owns <paramref name="scope"/>.
        /// </summary>
        /// <param name="scope">The block-mode scope over <paramref name="realRoot"/>.</param>
        /// <param name="root">The full path of the output folder as the user gave it.</param>
        /// <param name="realRoot">The real path of the output folder.</param>
        /// <param name="probeFilter">The test seam applied to every existence probe.</param>
        private OutputFolder(Scope scope, string root, string realRoot, Func<string, PathState, PathState> probeFilter)
        {
            _scope = scope;
            Root = root;
            _realRoot = realRoot;
            _probeFilter = probeFilter;
        }

        /// <summary>Gets the full path of the output folder as the user gave it, for messages.</summary>
        public string Root { get; }

        /// <summary>
        ///     Creates the block-mode scope over an existing output folder.
        /// </summary>
        /// <param name="workingDirectory">The trusted scope of the run, used to find the real path.</param>
        /// <param name="root">The full path of an existing output folder.</param>
        /// <param name="probeFilter">The test seam applied to every existence probe.</param>
        /// <param name="reason">Why the scope could not be created; empty when it was.</param>
        /// <returns>The output folder, or <see langword="null"/> when the scope cannot be created.</returns>
        public static OutputFolder? TryOpen(
            Scope workingDirectory,
            string root,
            Func<string, PathState, PathState> probeFilter,
            out string reason)
        {
            try
            {
                if (!workingDirectory.TryGetRealPath(root, out var realRoot, out var decision))
                {
                    reason = decision.Message;
                    return null;
                }

                var scope = Scope.Create(new ScopeOptions
                {
                    BaseDirectory = realRoot,
                    Roots = [realRoot],
                    LinkMode = LinkMode.Block,
                    AllowHardLinks = true,
                    AcceptReducedGuarantees = true,
                });
                reason = string.Empty;
                return new OutputFolder(scope, root, realRoot, probeFilter);
            }
            catch (Exception ex) when (IsFileScopeFailure(ex))
            {
                reason = ex.Message;
                return null;
            }
        }

        /// <summary>Gets the full path of an entry as the user sees it, for messages and the probe filter.</summary>
        /// <param name="entry">A valid entry, or the empty string for the output folder.</param>
        /// <returns>The full path below <see cref="Root"/>.</returns>
        public string DisplayPath(string entry) => entry.Length == 0 ? Root : FsPath.ResolveUnder(Root, entry);

        /// <summary>Determines what is at an entry, with the probe filter applied.</summary>
        /// <param name="entry">A valid entry, or the empty string for the output folder.</param>
        /// <returns>The state of the entry; <see cref="PathState.Link"/> for a link at or on the way to it.</returns>
        public PathState GetState(string entry) => _probeFilter(DisplayPath(entry), GetPathState(_scope, RealPath(entry)));

        /// <summary>Lists a folder without following links; a link is listed as <see cref="EntryKind.Link"/>.</summary>
        /// <param name="entry">A valid folder entry, or the empty string for the output folder.</param>
        /// <param name="failure">
        ///     <see cref="PathState.Missing"/>, <see cref="PathState.Link"/>, or
        ///     <see cref="PathState.Inaccessible"/> when the folder cannot be listed; otherwise
        ///     <see cref="PathState.Directory"/>.
        /// </param>
        /// <param name="reason">Why the folder cannot be listed; empty when it was.</param>
        /// <returns>The listing, or <see langword="null"/> when the folder cannot be listed.</returns>
        public ScopedListing? List(string entry, out PathState failure, out string reason)
        {
            try
            {
                if (_scope.TryList(RealPath(entry), out var listing, out var decision))
                {
                    failure = PathState.Directory;
                    reason = string.Empty;
                    return listing;
                }

                failure = ClassifyRefusal(decision.Fault);
                reason = decision.Message;
            }
            catch (Exception ex) when (IsFileScopeFailure(ex))
            {
                failure = PathState.Inaccessible;
                reason = ex.Message;
            }

            return null;
        }

        /// <summary>Reads a whole file as text (UTF-8 unless a byte-order mark says otherwise).</summary>
        /// <param name="entry">A valid file entry.</param>
        /// <param name="reason">Why the file cannot be read; empty when it was.</param>
        /// <returns>The text, or <see langword="null"/> when the file cannot be read.</returns>
        public string? ReadText(string entry, out string reason)
        {
            try
            {
                if (_scope.TryReadAllText(RealPath(entry), out var text, out var decision))
                {
                    reason = string.Empty;
                    return text;
                }

                reason = decision.Message;
            }
            catch (Exception ex) when (IsFileScopeFailure(ex))
            {
                reason = ex.Message;
            }

            return null;
        }

        /// <summary>
        ///     Computes the recorded content of a file from the very handle the scope decided on, and the
        ///     stamp of the file taken right before it is read.
        /// </summary>
        /// <param name="entry">A valid file entry.</param>
        /// <param name="stamp">
        ///     The identity, size, and last write time of the file, taken before its content is read, so
        ///     any change after that moment shows when it is compared again; <see langword="default"/>
        ///     when the file cannot be read.
        /// </param>
        /// <param name="reason">Why the file cannot be read; empty when it was.</param>
        /// <returns>The content hash, or <see langword="null"/> when the file cannot be queried or read.</returns>
        public string? ComputeContentHash(string entry, out FileStamp stamp, out string reason)
        {
            stamp = default;
            try
            {
                // Take the stamp first: a change between the stamp and the read then shows at the deletion
                var path = RealPath(entry);
                if (!_scope.TryGetInfo(path, out var info, out var infoDecision))
                {
                    reason = infoDecision.Message;
                    return null;
                }

                if (_scope.TryOpenRead(path, out var file, out var decision))
                {
                    using var opened = file;
                    var hash = HashContent(opened.Stream);
                    stamp = FileStamp.Of(info);
                    reason = string.Empty;
                    return hash;
                }

                reason = decision.Message;
            }
            catch (Exception ex) when (IsFileScopeFailure(ex))
            {
                reason = ex.Message;
            }

            return null;
        }

        /// <summary>
        ///     Removes one file as a name relative to its verified folder, never following a link, but
        ///     only while it is still the file that was checked; a file that is already gone counts as
        ///     deleted.
        /// </summary>
        /// <param name="entry">A valid file entry.</param>
        /// <param name="expected">The stamp taken right before the file's content was checked.</param>
        /// <param name="reason">Why the file could not be checked again or deleted; empty otherwise.</param>
        /// <returns>
        ///     <see cref="DeleteOutcome.Deleted"/> when the file was deleted or is gone;
        ///     <see cref="DeleteOutcome.Changed"/> when it is no longer a file with the expected stamp,
        ///     and was not deleted; otherwise <see cref="DeleteOutcome.Failed"/>, with the reason.
        /// </returns>
        /// <remarks>
        ///     The stamp is checked again right before the deletion, which narrows the window between
        ///     the content check and the deletion by name to the moment between these two calls.
        /// </remarks>
        public DeleteOutcome Delete(string entry, FileStamp expected, out string reason)
        {
            reason = string.Empty;
            try
            {
                // Check again that the name still leads to the very file whose content was checked
                var path = RealPath(entry);
                if (!_scope.TryGetInfo(path, out var info, out var infoDecision))
                {
                    if (infoDecision.Fault == PathFault.NotFound)
                    {
                        return DeleteOutcome.Deleted;
                    }

                    reason = infoDecision.Message;
                    return DeleteOutcome.Failed;
                }

                if (info.Kind != EntryKind.File || FileStamp.Of(info) != expected)
                {
                    return DeleteOutcome.Changed;
                }

                // Delete it as one name; a file that vanished in the meantime counts as deleted
                if (_scope.TryDelete(path, out var decision) || decision.Fault == PathFault.NotFound)
                {
                    return DeleteOutcome.Deleted;
                }

                reason = decision.Message;
            }
            catch (Exception ex) when (IsFileScopeFailure(ex))
            {
                reason = ex.Message;
            }

            return DeleteOutcome.Failed;
        }

        /// <summary>
        ///     Writes text as a file atomically (UTF-8 without a byte-order mark): a temporary file next to
        ///     it replaces it in one step, so a reader never sees a partial file and a link at the name is
        ///     replaced, never written through.
        /// </summary>
        /// <remarks>
        ///     Uses FileScope's stream write (<c>TryWrite</c>), which closes the temporary file before it
        ///     replaces the destination, not <c>TryWriteAllText</c>: in FileScope 0.1.0 the text write
        ///     confirms the destination by name while the temporary file is still open, which WSL2 DrvFs
        ///     (9p) cannot answer, so every write there was refused as changed although it had replaced
        ///     the file (demaconsulting/FileScope#42).
        /// </remarks>
        /// <param name="entry">A valid file entry.</param>
        /// <param name="text">The text to write.</param>
        /// <param name="reason">Why the file was not written; empty when it was.</param>
        /// <returns>
        ///     <see langword="true"/> when the file was written; otherwise <see langword="false"/>. A refusal
        ///     before the replacement leaves the earlier file as it was, but a refusal from the check after
        ///     it (<see cref="PathFault.Changed"/>) can come after the file was already replaced.
        /// </returns>
        public bool WriteText(string entry, string text, out string reason)
        {
            try
            {
                var bytes = Utf8NoBom.GetBytes(text);
                if (_scope.TryWrite(RealPath(entry), stream => stream.Write(bytes), out var decision))
                {
                    reason = string.Empty;
                    return true;
                }

                reason = decision.Message;
            }
            catch (Exception ex) when (IsFileScopeFailure(ex))
            {
                reason = ex.Message;
            }

            return false;
        }

        /// <summary>Closes the held handle of the output folder.</summary>
        public void Dispose() => _scope.Dispose();

        /// <summary>Gets the path of an entry below the real path of the output folder, for the scope.</summary>
        /// <param name="entry">A valid entry, or the empty string for the output folder.</param>
        /// <returns>The full path below the real output folder.</returns>
        private string RealPath(string entry) => entry.Length == 0 ? _realRoot : FsPath.ResolveUnder(_realRoot, entry);
    }
}
