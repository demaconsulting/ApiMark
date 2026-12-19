using DemaConsulting.FileScope;

namespace ApiMark.Core;

/// <summary>Collects source files from the file system with gitignore-style glob patterns.</summary>
/// <remarks>
///     <para>
///         Shared by the language generators that select their inputs with patterns (the C++
///         <c>--api-headers</c> and <c>--includes</c> options and the VHDL <c>--source</c> option), so the
///         pattern language, the treatment of links, and the order of the files are the same for every
///         language. The patterns are matched by DemaConsulting.FileScope's glob, walked through a trusted
///         scope, with these rules:
///     </para>
///     <list type="bullet">
///         <item>Patterns apply in order, a leading <c>!</c> excludes, and the last pattern that matches a
///         file decides whether it is selected.</item>
///         <item><c>*</c> matches within one name, <c>**</c> (a whole segment) matches any number of
///         folders, <c>?</c> matches one character, and <c>[abc]</c>, <c>[a-z]</c>, and <c>[!abc]</c> match
///         one character of, or not of, a set; braces are literal.</item>
///         <item>Names from the first wildcard on are compared ignoring case on every operating system; the
///         folder part before it is opened as a path, so its case follows the operating system.</item>
///         <item>An include pattern whose last segment is <c>*</c> or <c>**</c> selects only files with a
///         language extension; an exclusion removes every file it matches.</item>
///         <item>A symbolic link or junction to a folder found while walking is not entered (each is
///         reported as a warning), so a link loop cannot hang the walk or select a file twice; a link
///         named in the folder part of a pattern, or given as a folder to <see cref="CollectBelow"/>, is
///         used.</item>
///         <item>A pattern with a wildcard whose folder is missing selects nothing, silently, so optional
///         folders can stay in a shared configuration; an include pattern without wildcards names one
///         file, and when that file does not exist, or the pattern names a folder,
///         <see cref="Collect"/> throws <see cref="FileNotFoundException"/>.</item>
///         <item>Each file is returned once by its identity: a file reached under two names (through a
///         link and its real folder, or through two hard links) is returned under the name that sorts
///         first among its names that are not themselves links (the first name when every name is a
///         link).</item>
///     </list>
///     <para>
///         <see cref="GetReadRoots"/> names the real folders of the selected files that are not links,
///         from which a caller may read them. All members are stateless and thread-safe; each call
///         creates and disposes its own scope.
///     </para>
/// </remarks>
public static class GlobFileCollector
{
    /// <summary>The glob options used for every walk: the FileScope defaults, spelled out here.</summary>
    /// <remarks>
    ///     Names are compared ignoring case (a committed pattern selects the same files on every operating
    ///     system), links to folders found while walking are not entered (loop-safe, and a link cannot pull
    ///     in files from elsewhere), braces are literal, wildcards match names that start with a dot (as
    ///     they always did), and the depth is not limited.
    /// </remarks>
    private static readonly GlobOptions WalkOptions = new()
    {
        CaseSensitive = false,
        FollowLinks = false,
        Braces = false,
        DotEntriesLiteralOnly = false,
        MaxDepth = null,
    };

    /// <summary>
    ///     Collects the files that an ordered list of glob patterns selects, for a language whose files
    ///     have the given extensions.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Relative patterns are resolved against <paramref name="workingDirectory"/>; absolute patterns
    ///         walk from their own folder part. The last pattern that matches a file decides: an include
    ///         selects it, a <c>!</c> exclusion removes it, and a later include brings it back. Empty
    ///         patterns, and a lone <c>!</c>, are skipped.
    ///     </para>
    ///     <para>
    ///         An include pattern whose last segment is <c>*</c> or <c>**</c> (for example <c>src/*</c> or
    ///         <c>include/**</c>) selects only files whose extension appears in
    ///         <paramref name="languageExtensions"/>; any other pattern is taken as written. An absolute
    ///         pattern without wildcards whose extension is not a language extension is ignored, unless it
    ///         names an existing folder.
    ///     </para>
    ///     <para>
    ///         A symbolic link or junction to a folder found while walking is not entered, and one
    ///         <c>Warning:</c> line per link is written to <paramref name="context"/> through
    ///         <see cref="IContext.WriteLine"/>; folders that cannot be read, folders reached twice, and
    ///         entries that are refused are reported the same way. A pattern with a wildcard whose folder
    ///         is missing selects nothing, without a message. An include pattern without wildcards names
    ///         one file that the user expects to be documented, so when that file does not exist, or the
    ///         pattern names a folder (for example <c>rtl</c> where <c>rtl/**</c> was meant), the call
    ///         throws <see cref="FileNotFoundException"/> naming every such pattern; an exclusion of a
    ///         missing file or of a folder is fine. Reads the file system; writes nothing.
    ///     </para>
    ///     <para>
    ///         A file that the patterns reach under more than one name (for example <c>src/*.vhd</c> and
    ///         <c>alias/a.vhd</c> with <c>alias</c> a link to <c>src</c>, or two hard links of one file) is
    ///         returned once, under the name that sorts first, so a header without an include guard is not
    ///         given to clang twice and an entity is not documented twice; a name that is itself a symbolic
    ///         link or junction gives way to another name of the file. This costs one identity query (one
    ///         handle opened and closed) per selected file; a file whose identity cannot be read keeps its
    ///         name.
    ///     </para>
    /// </remarks>
    /// <param name="patterns">
    ///     Ordered glob patterns; entries prefixed with <c>!</c> exclude. Must not be null; leading and
    ///     trailing white space of each entry is ignored.
    /// </param>
    /// <param name="languageExtensions">
    ///     The extensions of the language's files, with the leading dot (e.g. <c>.vhd</c>, <c>.h</c>),
    ///     compared ignoring case. Must not be null.
    /// </param>
    /// <param name="workingDirectory">
    ///     The fully qualified folder relative patterns are resolved against. Must not be null.
    /// </param>
    /// <param name="context">Receives the warnings of the walk. Must not be null.</param>
    /// <returns>
    ///     The fully qualified paths of the selected files, each once (also by identity, under the first
    ///     name that is not a link, see the remarks), every existing name in its on-disk case, sorted by
    ///     ordinal comparison of their forward-slash form, so the order is the same on every operating
    ///     system.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="patterns"/>, <paramref name="languageExtensions"/>,
    ///     <paramref name="workingDirectory"/>, <paramref name="context"/>, or a pattern is null.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when a pattern cannot be parsed (for example <c>**</c> inside a name, an unclosed
    ///     <c>[</c>, or a drive-relative <c>C:foo.h</c>), with a message that names the pattern, or when
    ///     <paramref name="workingDirectory"/> is not fully qualified while a pattern is given; the caller
    ///     reports it to the user, who corrects the pattern.
    /// </exception>
    /// <exception cref="FileNotFoundException">
    ///     Thrown when an include pattern without wildcards names a file that does not exist (also when its
    ///     folder is missing) or names an existing folder, with a message that names each such pattern
    ///     once, as written, and its full path when that differs from the pattern, and for a folder the
    ///     pattern that selects its files; <see cref="FileNotFoundException.FileName"/> is the full path
    ///     of the first. The caller reports it to the user, who corrects the pattern or the current folder.
    /// </exception>
    public static IReadOnlyList<string> Collect(
        IEnumerable<string> patterns,
        IEnumerable<string> languageExtensions,
        string workingDirectory,
        IContext context)
    {
        // Guard against null arguments — empty patterns and extensions are valid
        ArgumentNullException.ThrowIfNull(patterns);
        ArgumentNullException.ThrowIfNull(languageExtensions);
        ArgumentNullException.ThrowIfNull(workingDirectory);
        ArgumentNullException.ThrowIfNull(context);

        // Clean the patterns as written and refuse an invalid one before anything is walked, so the
        // error names the pattern the user wrote rather than an expanded form of it
        var extensions = languageExtensions.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var written = CleanPatterns(patterns, extensions);
        if (written.Count == 0)
        {
            return [];
        }

        _ = PatternList.Of(written.Select(p => p.ToString()));

        // Expand the include patterns that end in a bare wildcard into one pattern per extension
        var expanded = written.SelectMany(p => ExpandForLanguage(p, extensions)).ToList();

        // Walk once through a trusted scope based on the working directory
        using var scope = Scope.Trusted(workingDirectory);
        var result = scope.Glob(PatternList.Of(expanded), WalkOptions);
        ReportDiagnostics(result, workingDirectory, context, new HashSet<string>(StringComparer.Ordinal));
        ThrowIfLiteralsNameNoFile(result, written, workingDirectory);
        return OrderFiles(result.Matches.Select(m => m.FullPath));
    }

    /// <summary>
    ///     Collects every file with a language extension below each of the given folders.
    /// </summary>
    /// <remarks>
    ///     Used for include folders given without patterns (C++ <c>--includes</c>). Each folder is the base
    ///     of its own walk, so its name is taken literally even when it contains <c>[</c>, <c>*</c>, or
    ///     <c>?</c>, and a folder that is itself a symbolic link or junction is entered. Below it, the walk
    ///     follows the rules of <see cref="Collect"/>: links to folders are not entered and each is reported
    ///     as a <c>Warning:</c> line through <see cref="IContext.WriteLine"/>. A missing folder selects
    ///     nothing (callers check existence first when that is an error). A file found below two folders
    ///     that are one folder (one is a link to the other), or under two hard links, is returned once,
    ///     under the first name that is not a link. Reads the file system; writes nothing.
    /// </remarks>
    /// <param name="folders">Fully qualified folders to search. Must not be null or contain null.</param>
    /// <param name="languageExtensions">
    ///     The extensions of the language's files, with the leading dot, compared ignoring case. Must not
    ///     be null.
    /// </param>
    /// <param name="context">Receives the warnings of the walk. Must not be null.</param>
    /// <returns>
    ///     The fully qualified paths of the files found, each once (also by identity, under the first name
    ///     that is not a link), every existing name in its on-disk case, sorted by ordinal comparison of
    ///     their forward-slash form.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="folders"/>, <paramref name="languageExtensions"/>,
    ///     <paramref name="context"/>, or a folder is null.
    /// </exception>
    /// <exception cref="ArgumentException">Thrown when a folder is not fully qualified.</exception>
    public static IReadOnlyList<string> CollectBelow(
        IEnumerable<string> folders,
        IEnumerable<string> languageExtensions,
        IContext context)
    {
        // Guard against null arguments
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(languageExtensions);
        ArgumentNullException.ThrowIfNull(context);

        // One pattern per extension selects the language files at any depth below the base folder
        var extensions = languageExtensions.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (extensions.Count == 0)
        {
            return [];
        }

        var patterns = PatternList.Of(extensions.Select(ext => "**/*" + ext));

        // Walk each folder from itself as the base, so its name is never read as a pattern; a warning
        // is written once even when overlapping folders meet the same link
        var files = new List<string>();
        var written = new HashSet<string>(StringComparer.Ordinal);
        foreach (var folder in folders)
        {
            if (folder is null)
            {
                throw new ArgumentNullException(nameof(folders), "A folder is null.");
            }

            using var scope = Scope.Trusted(folder);
            var result = scope.Glob(patterns, WalkOptions);
            ReportDiagnostics(result, folder, context, written);
            files.AddRange(result.Matches.Select(m => m.FullPath));
        }

        return OrderFiles(files);
    }

    /// <summary>
    ///     Returns the real paths of the folders that hold a given file that is not itself a symbolic link
    ///     or junction: the folders a caller may read the selected files from.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Pass the files <see cref="Collect"/> or <see cref="CollectBelow"/> returned. The folders come
    ///         from the files the selection kept, never from the patterns, so a pattern that selects nothing
    ///         (an exclusion removed its files, the pattern was ignored, or it names a folder) cannot widen
    ///         them. A file that is a link adds no folder, so a link can be read only into a folder that
    ///         holds a selected file that is not a link, or below it. Only the last name of each file is
    ///         checked for a link: a file named through a linked folder (<c>ip/*.vhd</c> with <c>ip</c> a
    ///         junction) is not a link, and its folder is the real folder the link points at. A hard link is
    ///         not a link.
    ///     </para>
    ///     <para>
    ///         Each folder is resolved through a trusted scope: links and junctions resolved, short 8.3
    ///         names expanded, every name in its on-disk case. A file whose link state cannot be read is
    ///         treated as a link. A folder that cannot be resolved or no longer exists is left out. The
    ///         answer is a snapshot: a caller that reads through a contained scope rooted at these folders
    ///         decides again on the file it opened. Reads the file system; writes nothing.
    ///     </para>
    /// </remarks>
    /// <param name="files">The fully qualified selected files. Must not be null or contain null.</param>
    /// <returns>
    ///     The real folders, each once (<see cref="PathIdentity.Comparer"/>), in the order of their first
    ///     file.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="files"/> or a file is null.</exception>
    /// <exception cref="ArgumentException">Thrown when a file is not fully qualified.</exception>
    public static IReadOnlyList<string> GetReadRoots(IEnumerable<string> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        // Check every file before the file system is touched
        var checkedFiles = new List<string>();
        foreach (var file in files)
        {
            if (file is null)
            {
                throw new ArgumentNullException(nameof(files), "A file is null.");
            }

            if (!Path.IsPathFullyQualified(file))
            {
                throw new ArgumentException($"The file '{file}' is not fully qualified.", nameof(files));
            }

            checkedFiles.Add(file);
        }

        // The folder of each file that is not a link; a link adds no folder, so it cannot make the folder
        // of its target readable. The folder is the one the file was named in, never the target's folder
        var folders = checkedFiles
            .Where(file => !IsLink(file))
            .Select(file => Path.GetDirectoryName(file)!)
            .Distinct(PathHelpers.Comparer)
            .ToList();
        if (folders.Count == 0)
        {
            return [];
        }

        // Resolve each folder to its real path through one trusted scope and keep the existing ones
        using var trusted = Scope.Trusted(folders[0]);
        return folders
            .Select(folder => TryGetRealFolder(trusted, folder))
            .OfType<string>()
            .Distinct(PathIdentity.Comparer)
            .ToList();
    }

    /// <summary>Decides whether the last name of a path is a symbolic link or junction, without following it.</summary>
    /// <remarks>
    ///     FileScope's trusted scope follows a final link when it reports an entry, and lists a link only by
    ///     its stored name (not by a short 8.3 name), so the link is read from the name itself
    ///     (<see cref="FileSystemInfo.LinkTarget"/>). Links in the folder part are followed, a hard link or a
    ///     missing file is not a link, and a short 8.3 name is understood. A path whose link state cannot be
    ///     read counts as a link, so it never adds a folder that may be read and never wins over another name
    ///     of its file.
    /// </remarks>
    /// <param name="path">A fully qualified path.</param>
    /// <returns><see langword="true"/> when the last name is a link, or its state cannot be read.</returns>
    private static bool IsLink(string path)
    {
        try
        {
            return new FileInfo(path).LinkTarget is not null;
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>Resolves an existing folder to its real path through a trusted scope.</summary>
    /// <param name="trusted">The trusted scope that resolves the folder.</param>
    /// <param name="folder">A fully qualified folder.</param>
    /// <returns>The real path, or <see langword="null"/> when it cannot be resolved or does not exist.</returns>
    private static string? TryGetRealFolder(Scope trusted, string folder)
    {
        try
        {
            // A missing entry resolves to the path as written, so the folder must also exist: a missing
            // root would make the caller's contained scope fail for every file
            return trusted.TryGetRealPath(folder, out var real, out _) && real is not null && Directory.Exists(real)
                ? Path.TrimEndingDirectorySeparator(real)
                : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Trims the patterns, skips the empty ones, and drops an absolute wildcard-free pattern whose
    ///     extension is not a language extension, unless it names an existing folder.
    /// </summary>
    /// <remarks>
    ///     A pattern such as <c>C:/sdk/readme.txt</c> cannot name a source file of the language, so it is
    ///     ignored rather than passed on to the parser of the language. A pattern such as <c>C:/sdk/rtl</c>
    ///     that names a folder is kept, so that <see cref="Collect"/> refuses it with the pattern that
    ///     selects the files of the folder.
    /// </remarks>
    /// <param name="patterns">The patterns as given. Must not contain null.</param>
    /// <param name="extensions">The language extensions, with the leading dot, compared ignoring case.</param>
    /// <returns>The cleaned patterns, in order.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a pattern is null.</exception>
    /// <exception cref="ArgumentException">Thrown when a pattern cannot be parsed, naming the pattern.</exception>
    private static List<CleanPattern> CleanPatterns(IEnumerable<string> patterns, IReadOnlyCollection<string> extensions)
    {
        var cleaned = new List<CleanPattern>();
        foreach (var pattern in patterns)
        {
            if (pattern is null)
            {
                throw new ArgumentNullException(nameof(patterns), "A pattern is null.");
            }

            // Split off the exclusion mark and skip what is empty after it
            var trimmed = pattern.Trim();
            var isExclusion = trimmed.StartsWith('!');
            var body = isExclusion ? trimmed[1..].Trim() : trimmed;
            if (body.Length == 0)
            {
                continue;
            }

            // Ignore an absolute file path of another language; an existing folder is kept, so that
            // Collect can refuse it rather than ignore it
            if (Path.IsPathFullyQualified(body) &&
                !GlobPattern.Parse(body).HasWildcard &&
                !extensions.Contains(Path.GetExtension(body), StringComparer.OrdinalIgnoreCase) &&
                !Directory.Exists(body))
            {
                continue;
            }

            cleaned.Add(new CleanPattern(body, isExclusion));
        }

        return cleaned;
    }

    /// <summary>
    ///     Expands an include pattern whose last segment is a bare <c>*</c> or <c>**</c> into one pattern
    ///     per language extension; returns any other pattern unchanged.
    /// </summary>
    /// <remarks>
    ///     <c>src/*</c> becomes <c>src/*.h</c>, <c>src/*.hpp</c>, …; <c>include/**</c> becomes
    ///     <c>include/**/*.h</c>, …, so "everything in this folder" means every file of the language and
    ///     never a text file or a source file of another language.
    /// </remarks>
    /// <param name="pattern">The cleaned pattern.</param>
    /// <param name="extensions">The language extensions.</param>
    /// <returns>The patterns to match, as <see cref="PatternList"/> text.</returns>
    private static IEnumerable<string> ExpandForLanguage(CleanPattern pattern, IReadOnlyList<string> extensions)
    {
        // Exclusions and patterns with an explicit last segment are matched as written
        var lastSegment = GetLastSegment(pattern.Body);
        if (pattern.IsExclusion || lastSegment is not ("*" or "**"))
        {
            return [pattern.ToString()];
        }

        // "*" keeps its folder and gains the extension; "**" gains a "*.ext" segment below it
        return lastSegment == "*"
            ? extensions.Select(ext => pattern.Body + ext)
            : extensions.Select(ext => pattern.Body + "/*" + ext);
    }

    /// <summary>Returns the last segment of a pattern, splitting on <c>/</c> and, on Windows, <c>\</c>.</summary>
    /// <param name="body">The pattern without its exclusion mark.</param>
    /// <returns>The text after the last separator, or the whole pattern when it has none.</returns>
    private static string GetLastSegment(string body)
    {
        var lastSeparator = Path.DirectorySeparatorChar == '\\'
            ? body.LastIndexOfAny(['/', '\\'])
            : body.LastIndexOf('/');
        return body[(lastSeparator + 1)..];
    }

    /// <summary>
    ///     Throws when an include pattern without wildcards names a file that does not exist, or names a
    ///     folder.
    /// </summary>
    /// <remarks>
    ///     A file named exactly is never optional: a misspelled name would otherwise leave the file out of
    ///     the documentation without a message, and a later step would delete its pages as stale. A folder
    ///     named without wildcards selects no file (the walk matches files only), so it is refused the same
    ///     way, with the pattern that selects its files. Every such pattern is named in one message, once
    ///     and as written, with its full path when that differs from the pattern, missing files first, so
    ///     the user can correct them all in one pass. Only include patterns are checked, so an exclusion of
    ///     a missing file or of a folder is not reported.
    /// </remarks>
    /// <param name="result">The outcome of the walk.</param>
    /// <param name="written">The cleaned patterns, as written.</param>
    /// <param name="workingDirectory">The folder relative patterns were resolved against.</param>
    /// <exception cref="FileNotFoundException">
    ///     Thrown when <see cref="GlobResult.MissingLiterals"/> is not empty or an include pattern without
    ///     wildcards names an existing folder; the file name is the full path of the first pattern named.
    /// </exception>
    private static void ThrowIfLiteralsNameNoFile(GlobResult result, IReadOnlyList<CleanPattern> written, string workingDirectory)
    {
        // A missing path is listed by FileScope; a folder exists, so it is found from the patterns
        var missing = result.MissingLiterals
            .Distinct(StringComparer.Ordinal)
            .Select(pattern => (Pattern: pattern, FullPath: ToFullPath(pattern, workingDirectory), IsFolder: false));
        var folders = written
            .Where(p => !p.IsExclusion && !GlobPattern.Parse(p.Body).HasWildcard)
            .Select(p => p.Body)
            .Distinct(StringComparer.Ordinal)
            .Select(pattern => (Pattern: pattern, FullPath: ToFullPath(pattern, workingDirectory), IsFolder: true))
            .Where(literal => Directory.Exists(literal.FullPath));
        var problems = missing.Concat(folders).ToList();
        if (problems.Count == 0)
        {
            return;
        }

        // Name each pattern as written, followed by the full path it was resolved to when that differs,
        // and tell the user how to select the files of a folder
        var names = string.Join(", ", problems.Select(DescribeLiteral));
        var message = problems.Count == 1
            ? $"File not found: {names}. A pattern without wildcards must name an existing file."
            : $"Files not found: {names}. A pattern without wildcards must name an existing file.";
        throw new FileNotFoundException(message, problems[0].FullPath);
    }

    /// <summary>Describes one pattern without wildcards that names no file, for the error message.</summary>
    /// <param name="literal">The pattern as written, its full path, and whether that path is a folder.</param>
    /// <returns>
    ///     The quoted pattern, followed in parentheses by its full path when that differs from the pattern
    ///     (an absolute pattern is not repeated) and, for a folder, the pattern that selects its files.
    /// </returns>
    private static string DescribeLiteral((string Pattern, string FullPath, bool IsFolder) literal)
    {
        var isSpelledInFull = string.Equals(literal.Pattern, literal.FullPath, StringComparison.Ordinal);
        if (!literal.IsFolder)
        {
            return isSpelledInFull ? $"'{literal.Pattern}'" : $"'{literal.Pattern}' ({literal.FullPath})";
        }

        // Suggest the pattern that selects every file of the language in the folder
        var folderPattern = literal.Pattern.TrimEnd('/', Path.DirectorySeparatorChar) + "/**";
        var folder = isSpelledInFull ? "a folder" : $"{literal.FullPath} is a folder";
        return $"'{literal.Pattern}' ({folder}; use '{folderPattern}' to select its files)";
    }

    /// <summary>
    ///     Writes one <c>Warning:</c> line for each thing the walk could not do, ignoring patterns that
    ///     matched nothing.
    /// </summary>
    /// <remarks>
    ///     A link not entered gets a message of its own that tells the user how to include its files; the
    ///     other kinds (a folder reached twice, a folder that cannot be read, an entry refused, a depth
    ///     limit) use FileScope's message. A pattern with a wildcard without a match is not reported,
    ///     because optional folders are common in shared configurations, and a missing literal path is
    ///     not a warning because <see cref="Collect"/> throws for it. Each message is written once
    ///     per call of <see cref="Collect"/> or <see cref="CollectBelow"/>, and a link is named by its
    ///     full path in its on-disk case, so a pattern that spells a folder in another case, or folders
    ///     that overlap, do not repeat a link warning. The other kinds name a path relative to the walk's
    ///     folder, so folders that overlap can report one such problem once per walk.
    /// </remarks>
    /// <param name="result">The outcome of the walk.</param>
    /// <param name="baseDirectory">The base folder of the walk, to turn relative diagnostic paths into full paths.</param>
    /// <param name="context">Receives the warnings.</param>
    /// <param name="written">The messages already written by the call, shared across its walks.</param>
    private static void ReportDiagnostics(GlobResult result, string baseDirectory, IContext context, HashSet<string> written)
    {
        foreach (var diagnostic in result.Diagnostics.Where(d => d.Kind is not (PathDiagnosticKind.NoMatch or PathDiagnosticKind.MissingLiteral)))
        {
            var message = diagnostic.Kind == PathDiagnosticKind.LinkNotEntered
                ? $"Warning: the folder link '{ToFullPath(diagnostic.Path, baseDirectory)}' was not searched: links " +
                  "found while expanding file patterns are not followed. To include its files, name the folder " +
                  "itself (in a pattern before its first wildcard, or as an include folder)."
                : $"Warning: {diagnostic.Message}";
            if (written.Add(message))
            {
                context.WriteLine(message);
            }
        }
    }

    /// <summary>Turns the path of a diagnostic into a full native path in its on-disk case.</summary>
    /// <param name="diagnosticPath">The forward-slash path relative to the base folder, or a full path.</param>
    /// <param name="baseDirectory">The base folder of the walk.</param>
    /// <returns>
    ///     The fully qualified path with native separators, every existing name in its on-disk case
    ///     (FileScope spells the folder part as the pattern wrote it).
    /// </returns>
    private static string ToFullPath(string diagnosticPath, string baseDirectory) =>
        PathHelpers.NormalizeCase(Path.GetFullPath(Path.IsPathFullyQualified(diagnosticPath)
            ? diagnosticPath
            : Path.Join(baseDirectory, diagnosticPath)));

    /// <summary>
    ///     Normalizes the matched paths to their on-disk case, removes duplicates, sorts them by the
    ///     ordinal order of their forward-slash form, and keeps one name per file.
    /// </summary>
    /// <remarks>
    ///     FileScope returns the folder part of a match as the pattern spelled it, so two patterns that
    ///     spell one folder in different case would otherwise yield two strings for one file. Sorting the
    ///     forward-slash form gives the same order on every operating system, and removing other names of
    ///     one file after sorting keeps the first name that is not a link (see
    ///     <see cref="RemoveOtherNamesOfSameFile"/>), whatever the order of the patterns.
    /// </remarks>
    /// <param name="fullPaths">The full paths of the matches.</param>
    /// <returns>The ordered, distinct, normalized paths, one per file.</returns>
    private static List<string> OrderFiles(IEnumerable<string> fullPaths)
    {
        var directoryEntryCache = new Dictionary<string, string[]>(PathHelpers.Comparer);
        var ordered = fullPaths
            .Select(path => PathHelpers.NormalizeCase(Path.GetFullPath(path), directoryEntryCache))
            .Distinct(PathHelpers.Comparer)
            .OrderBy(ToForwardSlashes, StringComparer.Ordinal);
        return RemoveOtherNamesOfSameFile(ordered);
    }

    /// <summary>
    ///     Keeps one name of each file, comparing files by their identity: the first name that is not itself
    ///     a symbolic link or junction, or the first name when every name is one.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Names cannot tell that two paths are one file: a file reached through a link and through
    ///         its real folder, or through two hard links, has two different names. FileScope's walk enters
    ///         each folder once within one glob, but files reached by separate patterns, separate walks
    ///         (<see cref="CollectBelow"/>), or hard links are all returned. The identity (volume and file
    ///         index on Windows, device and inode on Linux and macOS, read after links) is the same for
    ///         every name of one file.
    ///     </para>
    ///     <para>
    ///         A name that is itself a link gives way to another name of its file (with <c>src/alias.vhd</c>
    ///         a link to <c>src/real.vhd</c>, <c>src/real.vhd</c> is kept although the link sorts first), so
    ///         the pages name the real file and the folder that holds it is a folder of a selected file that
    ///         is not a link (<see cref="GetReadRoots"/>). Only a file with more than one name is checked for
    ///         links. When no name is a link (a folder reached through a link and through its real folder,
    ///         or two hard links), the name that sorts first is kept. The names kept are sorted again,
    ///         because a later name may have been kept.
    ///     </para>
    ///     <para>
    ///         A name whose identity cannot be read (the file vanished or cannot be opened), or whose file
    ///         system reports no file index, is kept: a duplicate is less harmful than a file silently
    ///         dropped because two different files were taken for one.
    ///     </para>
    /// </remarks>
    /// <param name="orderedPaths">The fully qualified paths, in result order.</param>
    /// <returns>One name of each file, sorted by the ordinal order of their forward-slash form.</returns>
    private static List<string> RemoveOtherNamesOfSameFile(IEnumerable<string> orderedPaths) =>
        // GroupBy keeps the order of first appearance and the order of the names in each group. A known
        // identity is the key, so the names of one file form one group; a path whose identity is unknown
        // (unreadable, or no file index) is its own key, and the paths are already distinct, so it is
        // always kept. Of several names, keep the first that is not a link, or the first when all are
        orderedPaths
            .GroupBy(GetIdentityKey)
            .Select(names => names.Skip(1).Any()
                ? names.FirstOrDefault(name => !IsLink(name)) ?? names.First()
                : names.First())
            .OrderBy(ToForwardSlashes, StringComparer.Ordinal)
            .ToList();

    /// <summary>Returns the key that groups the names of one file.</summary>
    /// <param name="path">A fully qualified path.</param>
    /// <returns>
    ///     The file identity when it is known and has a file index; otherwise the path itself, so that a file
    ///     of unknown identity is never merged with another.
    /// </returns>
    private static (FileId? Id, string? Path) GetIdentityKey(string path) =>
        FileId.TryGet(path, out var id) && id.Index != UInt128.Zero ? (id, null) : (null, path);

    /// <summary>Returns a path with the Windows separator replaced by <c>/</c>; unchanged elsewhere.</summary>
    /// <param name="path">A native path.</param>
    /// <returns>The forward-slash form used as the sort key.</returns>
    private static string ToForwardSlashes(string path) =>
        Path.DirectorySeparatorChar == '\\' ? path.Replace('\\', '/') : path;

    /// <summary>One cleaned pattern: its text without the exclusion mark, and whether it excludes.</summary>
    /// <param name="Body">The pattern text, trimmed, without a leading <c>!</c>; never empty.</param>
    /// <param name="IsExclusion">Whether the pattern was written with a leading <c>!</c>.</param>
    private readonly record struct CleanPattern(string Body, bool IsExclusion)
    {
        /// <summary>Returns the pattern as <see cref="PatternList"/> text, with its exclusion mark.</summary>
        /// <returns>The pattern text.</returns>
        public override string ToString() => IsExclusion ? "!" + Body : Body;
    }
}
