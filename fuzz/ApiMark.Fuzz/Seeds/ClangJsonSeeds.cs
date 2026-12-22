using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ApiMark.Fuzz.Targets;

namespace ApiMark.Fuzz.Seeds;

/// <summary>
///     Creates the seeds of the <c>clang-json</c> target: real clang output for small C++ fixtures, reduced to a few
///     kilobytes, and hand-written documents for the edge paths of the reader and the pruner.
/// </summary>
/// <remarks>
///     <para>
///         A fixture seed is the output of clang for one fixture header of <c>test/ApiMark.Cpp.Fixtures</c>, run
///         with the flags that the C++ generator uses (<c>-Xclang -ast-dump=json -fsyntax-only -x c++ -std=...</c>,
///         <c>-I</c> for the fixture root, and a combined header that includes the fixture). It is reduced so that
///         it stays small and holds nothing of the machine that made it: the top-level declarations of other files
///         (the standard library) and every implicit declaration are removed, every path is rewritten to the fixed
///         layout of the target (the fixture becomes <c>/apimark-fuzz/include/api.h</c>, the selected header, or a
///         header that is not selected for the seeds that exercise pruning), the properties that the parser never
///         reads (<c>definitionData</c>, and every <c>includedFrom</c> but the first) are removed, and the long
///         pointer ids are replaced by short ones, consistently, so that the redeclaration links still hold. A
///         fixture that is still larger than about 8 KiB loses its documentation comments but the first, and then
///         the last elements of its longest child lists, until it fits.
///     </para>
///     <para>
///         A removed top-level declaration can carry the location that printed the file of the next declaration
///         (clang prints a location's file only when it changes), so each kept declaration whose location prints no
///         file is given its file explicitly.
///     </para>
/// </remarks>
internal static class ClangJsonSeeds
{
    /// <summary>The name of the target.</summary>
    private const string Target = "clang-json";

    /// <summary>The largest seed that is written; a larger reduced output is skipped with a warning.</summary>
    private const int MaxSeedBytes = 16 * 1024;

    /// <summary>The size a fixture seed is reduced to, when its comments and the tail of its child lists allow.</summary>
    private const int TargetSeedBytes = 8 * 1024;

    /// <summary>The depth of the deep-nesting seed: valid, and below the depth limit of the parser.</summary>
    private const int DeepNestingDepth = 2000;

    /// <summary>The maximum JSON nesting depth of the parser, used to read clang's output.</summary>
    private const int MaxJsonDepth = 2048;

    /// <summary>The path of the combined header in the fixed layout.</summary>
    private const string CombinedHeader = "/apimark-fuzz/apimark_combined.h";

    /// <summary>A header under the include root that is not selected.</summary>
    private const string OtherHeader = "/apimark-fuzz/include/other.h";

    /// <summary>A header outside the include root.</summary>
    private const string ExternalHeader = "/usr/include/ext.h";

    /// <summary>The folder that the paths outside the fixture folders are moved to.</summary>
    private const string SystemFolder = "/usr/include";

    /// <summary>The two path separators, either of which clang may print on Windows.</summary>
    private static readonly char[] PathSeparators = ['\\', '/'];

    /// <summary>The time clang may take for one fixture.</summary>
    private static readonly TimeSpan ClangTimeout = TimeSpan.FromMinutes(2);

    /// <summary>The fixtures that become seeds, and how each is presented.</summary>
    private static readonly FixtureSeed[] Fixtures =
    [
        new("final-class", "include", "FinalClass.h", ClangJsonTarget.SelectedHeader),
        new("sample-enum", "include", "SampleEnum.h", ClangJsonTarget.SelectedHeader),
        new("free-functions", "include", "FreeFunctions.h", ClangJsonTarget.SelectedHeader),
        new("template-class", "include", "TemplateClass.h", ClangJsonTarget.SelectedHeader),
        new("type-alias", "include", "TypeAliasFixtures.h", ClangJsonTarget.SelectedHeader),
        new("extern-c", "include", "ExternCFixtures.h", ClangJsonTarget.SelectedHeader),
        new("nested-class", "include", "NestedClassFixtures.h", ClangJsonTarget.SelectedHeader),
        new("inheritance", "include", "InheritanceClass.h", ClangJsonTarget.SelectedHeader),
        new("deprecated-class", "include", "DeprecatedClass.h", ClangJsonTarget.SelectedHeader),
        new("remarks-class", "include", "RemarksClass.h", ClangJsonTarget.SelectedHeader),
        new("protected-members", "include", "ProtectedMembersClass.h", ClangJsonTarget.SelectedHeader),
        new("variadic-function", "include", "VariadicFunction.h", ClangJsonTarget.SelectedHeader),
        new("macro-test", "include-macros", "MacroTestFixtures.h", ClangJsonTarget.SelectedHeader, SystemRoot: "macro-framework"),
        new("concept", "include-cpp20", "ConceptFixtures.h", ClangJsonTarget.SelectedHeader, Standard: "c++20"),
        new("final-class-not-owned", "include", "FinalClass.h", OtherHeader),
        new("template-class-not-owned", "include", "TemplateClass.h", OtherHeader),
        new("nested-class-external", "include", "NestedClassFixtures.h", ExternalHeader),
    ];

    /// <summary>The JSON options of the written seeds: minified, with the characters clang prints kept readable.</summary>
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false
    };

    /// <summary>The pattern of a clang pointer id.</summary>
    private static readonly Regex PointerId = new("^0x[0-9a-fA-F]+$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>The pattern of a Windows path that no fixture folder matched; it is moved to the system folder.</summary>
    private static readonly Regex DrivePath = new(
        @"[A-Za-z]:[\\/](?:[^\\/:*?""<>|\r\n()']+[\\/])*(?<name>[^\\/:*?""<>|\s()']+)",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>
    ///     Creates every seed of the target.
    /// </summary>
    /// <param name="settings">Where to find clang and the fixtures.</param>
    /// <returns>The seeds.</returns>
    /// <exception cref="InvalidOperationException">Thrown when clang cannot be run, fails, or the fixtures are not found.</exception>
    internal static IEnumerable<Seed> All(SeedSettings settings)
    {
        var clang = settings.ClangPath ?? Environment.GetEnvironmentVariable("APIMARK_CLANG_PATH") ?? "clang";
        var fixtures = settings.FixturesFolder ?? FindFixturesFolder();
        var seeds = new List<Seed>();
        foreach (var fixture in Fixtures)
        {
            var text = FromFixture(clang, fixtures, fixture);
            var size = Encoding.UTF8.GetByteCount(text);
            if (size > MaxSeedBytes)
            {
                Console.Error.WriteLine($"Skipped seed '{fixture.Name}': {size} bytes is more than {MaxSeedBytes}.");
                continue;
            }

            seeds.Add(SeedGenerator.FromText(Target, fixture.Name, text));
        }

        seeds.AddRange(Synthetic());
        return seeds;
    }

    /// <summary>
    ///     Finds the C++ fixtures folder above the current folder.
    /// </summary>
    /// <returns>The path of <c>test/ApiMark.Cpp.Fixtures</c>.</returns>
    /// <exception cref="InvalidOperationException">Thrown when no folder above holds <c>ApiMark.slnx</c>.</exception>
    private static string FindFixturesFolder()
    {
        for (var folder = new DirectoryInfo(Directory.GetCurrentDirectory()); folder != null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "ApiMark.slnx")))
            {
                return Path.Combine(folder.FullName, "test", "ApiMark.Cpp.Fixtures");
            }
        }

        throw new InvalidOperationException("No folder above the current folder holds ApiMark.slnx; pass --fixtures.");
    }

    /// <summary>
    ///     Runs clang for one fixture and reduces its output to a seed.
    /// </summary>
    /// <param name="clang">The clang executable.</param>
    /// <param name="fixtures">The fixtures folder.</param>
    /// <param name="fixture">The fixture.</param>
    /// <returns>The text of the seed.</returns>
    /// <exception cref="InvalidOperationException">Thrown when clang cannot be run or fails.</exception>
    private static string FromFixture(string clang, string fixtures, FixtureSeed fixture)
    {
        var root = Path.GetFullPath(Path.Combine(fixtures, fixture.Root));
        var header = Path.Combine(root, "fixtures", fixture.Header);
        var scratch = Directory.CreateTempSubdirectory("apimark-seed-");
        try
        {
            // The combined header includes the fixture as the generator's combined header does
            var combined = Path.Combine(scratch.FullName, "apimark_combined.h");
            File.WriteAllText(combined, $"#include \"fixtures/{fixture.Header}\"\n");

            var arguments = new List<string> { "-Xclang", "-ast-dump=json", "-fsyntax-only", "-x", "c++", $"-std={fixture.Standard}", "-I", root };
            string? systemRoot = null;
            if (fixture.SystemRoot != null)
            {
                systemRoot = Path.GetFullPath(Path.Combine(fixtures, fixture.SystemRoot));
                arguments.AddRange(["-isystem", systemRoot]);
            }

            arguments.Add(combined);
            var output = RunClang(clang, arguments);

            // Map the fixture folders and the combined header onto the fixed layout
            var mappings = new List<(Regex Pattern, Func<string, string> Map)>
            {
                (ExactPath(combined), _ => CombinedHeader),
                (FolderPath(root), rest => rest == "/fixtures/" + fixture.Header ? fixture.PresentedAs : "/apimark-fuzz/include" + rest)
            };
            if (systemRoot != null)
            {
                mappings.Add((FolderPath(systemRoot), rest => SystemFolder + rest));
            }

            return Reduce(output, header, mappings);
        }
        finally
        {
            scratch.Delete(recursive: true);
        }
    }

    /// <summary>
    ///     Runs clang and returns its standard output.
    /// </summary>
    /// <param name="clang">The clang executable.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The bytes clang wrote to its standard output.</returns>
    /// <exception cref="InvalidOperationException">Thrown when clang cannot be started, times out, or fails.</exception>
    private static byte[] RunClang(string clang, List<string> arguments)
    {
        var start = new ProcessStartInfo(clang)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        arguments.ForEach(start.ArgumentList.Add);

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new InvalidOperationException($"Clang '{clang}' did not start.");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new InvalidOperationException($"Clang '{clang}' could not be started: {ex.Message}", ex);
        }

        using (process)
        {
            // Read both streams at once, so that a full error stream cannot block clang
            using var output = new MemoryStream();
            var copy = process.StandardOutput.BaseStream.CopyToAsync(output);
            var errors = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(ClangTimeout))
            {
                process.Kill(entireProcessTree: true);
                throw new InvalidOperationException($"Clang did not finish within {ClangTimeout.TotalSeconds} seconds.");
            }

            copy.GetAwaiter().GetResult();
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"Clang failed with exit code {process.ExitCode}: {errors.GetAwaiter().GetResult()}");
            }

            return output.ToArray();
        }
    }

    /// <summary>
    ///     Reduces the output of clang to a seed: the top-level declarations of the fixture only, without implicit
    ///     declarations, with paths on the fixed layout and short ids.
    /// </summary>
    /// <param name="output">The JSON output of clang.</param>
    /// <param name="header">The full path of the fixture header.</param>
    /// <param name="mappings">The path mappings, applied in order; the first match wins.</param>
    /// <returns>The minified text of the seed.</returns>
    private static string Reduce(byte[] output, string header, List<(Regex Pattern, Func<string, string> Map)> mappings)
    {
        using var document = JsonDocument.Parse(output, new JsonDocumentOptions { MaxDepth = MaxJsonDepth });
        var unit = document.RootElement;

        // Keep the root's own properties, and of its children only the declarations of the fixture, each with an
        // explicit file on its location
        var reduced = new JsonObject();
        string? current = null;
        foreach (var property in unit.EnumerateObject())
        {
            if (property.Name != "inner")
            {
                reduced[property.Name] = JsonNode.Parse(property.Value.GetRawText(), documentOptions: new JsonDocumentOptions { MaxDepth = MaxJsonDepth });
                current = LastFile(property.Value, current);
                continue;
            }

            var kept = new JsonArray();
            foreach (var node in property.Value.EnumerateArray())
            {
                var file = AttributedFile(node, current);
                current = LastFile(node, current);
                if (file == null || !SamePath(file, header) || IsImplicit(node))
                {
                    continue;
                }

                var copy = JsonNode.Parse(node.GetRawText(), documentOptions: new JsonDocumentOptions { MaxDepth = MaxJsonDepth })!.AsObject();
                GiveExplicitFile(copy, file);
                kept.Add(copy);
            }

            reduced["inner"] = kept;
        }

        // Drop every implicit declaration and move every path onto the fixed layout
        RemoveImplicit(reduced);
        RewriteStrings(reduced, value => RewritePaths(value, mappings));

        // Drop the bulky properties that nothing reads, keeping one includedFrom so the shape stays represented
        var keptIncludedFrom = false;
        RemoveProperties(reduced, name =>
        {
            if (name == "definitionData")
            {
                return true;
            }

            if (name != "includedFrom")
            {
                return false;
            }

            var drop = keptIncludedFrom;
            keptIncludedFrom = true;
            return drop;
        });

        // Bring a large fixture down to the target size: first its documentation comments (the first one stays,
        // whole), then the tail of its longest child lists
        if (SizeOf(reduced) > TargetSeedBytes)
        {
            var keptComment = false;
            RemoveElements(reduced, node =>
            {
                if (node["kind"]?.GetValueKind() != JsonValueKind.String || node["kind"]!.GetValue<string>() != "FullComment")
                {
                    return false;
                }

                var drop = keptComment;
                keptComment = true;
                return drop;
            });
        }

        while (SizeOf(reduced) > TargetSeedBytes && TrimLongestInner(reduced))
        {
            // Each round removes the last element of the longest inner array
        }

        // Shorten the ids last, so they are numbered in the order of the reduced document
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        RewriteStrings(reduced, value => ShortenId(value, ids));
        return reduced.ToJsonString(WriteOptions);
    }

    /// <summary>
    ///     Measures a value as it would be written.
    /// </summary>
    /// <param name="node">The value.</param>
    /// <returns>The number of UTF-8 bytes of its minified text.</returns>
    private static int SizeOf(JsonNode node) => Encoding.UTF8.GetByteCount(node.ToJsonString(WriteOptions));

    /// <summary>
    ///     Removes, everywhere in a value, the properties whose name a predicate selects, in document order.
    /// </summary>
    /// <param name="node">The value, changed in place.</param>
    /// <param name="drop">Selects the property names to remove; called once per property, in document order.</param>
    private static void RemoveProperties(JsonNode? node, Func<string, bool> drop)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (name, value) in obj.ToList())
                {
                    if (drop(name))
                    {
                        obj.Remove(name);
                    }
                    else
                    {
                        RemoveProperties(value, drop);
                    }
                }

                break;

            case JsonArray array:
                foreach (var item in array.ToList())
                {
                    RemoveProperties(item, drop);
                }

                break;
        }
    }

    /// <summary>
    ///     Removes, from every <c>inner</c> array of a value, the nodes that a predicate selects, in document order.
    /// </summary>
    /// <param name="node">The value, changed in place.</param>
    /// <param name="drop">Selects the nodes to remove; called once per node, in document order.</param>
    private static void RemoveElements(JsonNode? node, Func<JsonObject, bool> drop)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (name, value) in obj.ToList())
                {
                    if (name == "inner" && value is JsonArray inner)
                    {
                        foreach (var item in inner.ToList())
                        {
                            if (item is JsonObject child && drop(child))
                            {
                                inner.Remove(item);
                            }
                            else
                            {
                                RemoveElements(item, drop);
                            }
                        }
                    }
                    else
                    {
                        RemoveElements(value, drop);
                    }
                }

                break;

            case JsonArray array:
                foreach (var item in array.ToList())
                {
                    RemoveElements(item, drop);
                }

                break;
        }
    }

    /// <summary>
    ///     Removes the last element of the longest <c>inner</c> array of a value that has more than one element.
    /// </summary>
    /// <param name="root">The value, changed in place.</param>
    /// <returns>False when no <c>inner</c> array has more than one element.</returns>
    private static bool TrimLongestInner(JsonNode root)
    {
        JsonArray? longest = null;
        var pending = new Stack<JsonNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            var children = node switch
            {
                JsonObject obj => obj.Select(property => property.Value),
                JsonArray array => array.AsEnumerable(),
                _ => []
            };

            if (node is JsonObject owner && owner["inner"] is JsonArray inner && inner.Count > 1 && inner.Count > (longest?.Count ?? 1))
            {
                longest = inner;
            }

            foreach (var child in children.OfType<JsonNode>())
            {
                pending.Push(child);
            }
        }

        if (longest == null)
        {
            return false;
        }

        longest.RemoveAt(longest.Count - 1);
        return true;
    }

    /// <summary>
    ///     Finds the file a top-level declaration is attributed to: the file of its own location, or the file in
    ///     effect before it when its location prints none.
    /// </summary>
    /// <param name="node">The declaration.</param>
    /// <param name="current">The file in effect before the declaration.</param>
    /// <returns>The file; null when none is known.</returns>
    private static string? AttributedFile(JsonElement node, string? current)
    {
        if (node.ValueKind != JsonValueKind.Object || !node.TryGetProperty("loc", out var loc) || loc.ValueKind != JsonValueKind.Object)
        {
            return current;
        }

        // A declaration from a macro expansion is attributed to where the macro is used
        if (loc.TryGetProperty("expansionLoc", out var expansion) && expansion.ValueKind == JsonValueKind.Object)
        {
            loc = expansion;
        }

        return loc.TryGetProperty("file", out var file) && file.ValueKind == JsonValueKind.String ? file.GetString() : current;
    }

    /// <summary>
    ///     Finds the file in effect after a value: the last <c>file</c> it prints, in document order.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="current">The file in effect before the value.</param>
    /// <returns>The file in effect after the value.</returns>
    private static string? LastFile(JsonElement value, string? current)
    {
        var pending = new Stack<JsonElement>();
        pending.Push(value);
        while (pending.Count > 0)
        {
            var element = pending.Pop();
            if (element.ValueKind == JsonValueKind.Object)
            {
                // Push in reverse so that the properties are visited in document order
                foreach (var property in element.EnumerateObject().Reverse())
                {
                    pending.Push(property.Value);
                }

                if (element.TryGetProperty("file", out var file) && file.ValueKind == JsonValueKind.String)
                {
                    current = file.GetString();
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in element.EnumerateArray().Reverse())
                {
                    pending.Push(item);
                }
            }
        }

        return current;
    }

    /// <summary>
    ///     Adds the attributed file to a declaration's location when the location prints none.
    /// </summary>
    /// <param name="node">The declaration.</param>
    /// <param name="file">The attributed file.</param>
    private static void GiveExplicitFile(JsonObject node, string file)
    {
        if (node["loc"] is not JsonObject loc)
        {
            return;
        }

        var target = loc["expansionLoc"] as JsonObject ?? loc;
        if (target.ContainsKey("file") || !target.ContainsKey("offset"))
        {
            return;
        }

        // The file comes right after the offset, where clang prints it
        var index = target.IndexOf("offset") + 1;
        target.Insert(index, "file", file);
    }

    /// <summary>
    ///     Tells whether a declaration is implicit.
    /// </summary>
    /// <param name="node">The declaration.</param>
    /// <returns>True when the declaration has <c>"isImplicit": true</c>.</returns>
    private static bool IsImplicit(JsonElement node) =>
        node.ValueKind == JsonValueKind.Object &&
        node.TryGetProperty("isImplicit", out var flag) &&
        flag.ValueKind == JsonValueKind.True;

    /// <summary>
    ///     Removes every implicit declaration from every <c>inner</c> array.
    /// </summary>
    /// <param name="node">The value to clean, in place.</param>
    private static void RemoveImplicit(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                if (obj["inner"] is JsonArray inner)
                {
                    foreach (var item in inner.Where(item => item is JsonObject child && child["isImplicit"]?.GetValueKind() == JsonValueKind.True).ToList())
                    {
                        inner.Remove(item);
                    }
                }

                foreach (var property in obj.ToList())
                {
                    RemoveImplicit(property.Value);
                }

                break;

            case JsonArray array:
                foreach (var item in array.ToList())
                {
                    RemoveImplicit(item);
                }

                break;
        }
    }

    /// <summary>
    ///     Replaces every string value of a value, in document order.
    /// </summary>
    /// <param name="node">The value to rewrite, in place.</param>
    /// <param name="rewrite">The rewrite of one string.</param>
    private static void RewriteStrings(JsonNode node, Func<string, string> rewrite)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (name, value) in obj.ToList())
                {
                    if (value is JsonValue scalar && scalar.GetValueKind() == JsonValueKind.String)
                    {
                        obj[name] = rewrite(scalar.GetValue<string>());
                    }
                    else if (value != null)
                    {
                        RewriteStrings(value, rewrite);
                    }
                }

                break;

            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    if (array[index] is JsonValue scalar && scalar.GetValueKind() == JsonValueKind.String)
                    {
                        array[index] = rewrite(scalar.GetValue<string>());
                    }
                    else if (array[index] is { } item)
                    {
                        RewriteStrings(item, rewrite);
                    }
                }

                break;
        }
    }

    /// <summary>
    ///     Rewrites a pointer id to a short id, numbered in order of first appearance; any other string is kept.
    /// </summary>
    /// <param name="value">The string.</param>
    /// <param name="ids">The short ids given so far, by original id.</param>
    /// <returns>The short id, or the string unchanged.</returns>
    private static string ShortenId(string value, Dictionary<string, string> ids)
    {
        if (!PointerId.IsMatch(value))
        {
            return value;
        }

        if (!ids.TryGetValue(value, out var id))
        {
            id = $"0x{ids.Count + 1:x}";
            ids[value] = id;
        }

        return id;
    }

    /// <summary>
    ///     Rewrites every path in one string to a path of the fixed layout.
    /// </summary>
    /// <param name="value">The string.</param>
    /// <param name="mappings">The path mappings.</param>
    /// <returns>The rewritten string.</returns>
    private static string RewritePaths(string value, List<(Regex Pattern, Func<string, string> Map)> mappings)
    {
        foreach (var (pattern, map) in mappings)
        {
            value = pattern.Replace(value, match => map(match.Groups["rest"].Value.Replace('\\', '/')));
        }

        return DrivePath.Replace(value, match => $"{SystemFolder}/{match.Groups["name"].Value}");
    }

    /// <summary>
    ///     Creates a pattern that matches one path, with either separator and in any case.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The pattern; its <c>rest</c> group is empty.</returns>
    private static Regex ExactPath(string path) =>
        new(SeparatorAgnostic(path) + "(?<rest>)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>
    ///     Creates a pattern that matches a folder and the path below it, with either separator and in any case.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <returns>The pattern; its <c>rest</c> group is the path below the folder, starting with a separator.</returns>
    private static Regex FolderPath(string folder) =>
        new(
            SeparatorAgnostic(folder) + @"(?<rest>(?:[\\/]+[^\\/:*?""<>|\s()']+)*)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(1));

    /// <summary>
    ///     Turns a path into a pattern that accepts either separator between its segments.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The pattern text.</returns>
    private static string SeparatorAgnostic(string path) =>
        string.Join(@"[\\/]+", path.Split(PathSeparators).Select(Regex.Escape));

    /// <summary>
    ///     Tells whether two spellings of a path name the same file, ignoring the separator and the case.
    /// </summary>
    /// <param name="first">The first path.</param>
    /// <param name="second">The second path.</param>
    /// <returns>True when they are the same after normalization.</returns>
    private static bool SamePath(string first, string second) =>
        string.Equals(
            Path.GetFullPath(first).Replace('\\', '/'),
            Path.GetFullPath(second).Replace('\\', '/'),
            StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     Creates the hand-written seeds, one per edge path of the reader and the pruner.
    /// </summary>
    /// <returns>The seeds.</returns>
    private static IEnumerable<Seed> Synthetic()
    {
        const string Owned = ClangJsonTarget.SelectedHeader;
        const string Unit = "\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"loc\":{},\"range\":{\"begin\":{},\"end\":{}}";

        // A record with one field, in a file given by its location
        static string Record(string id, string name, string loc) =>
            $"{{\"id\":\"{id}\",\"kind\":\"CXXRecordDecl\",\"loc\":{loc},\"name\":\"{name}\",\"tagUsed\":\"struct\"," +
            $"\"completeDefinition\":true,\"inner\":[{{\"id\":\"{id}1\",\"kind\":\"FieldDecl\",\"loc\":{{\"offset\":20,\"col\":9,\"tokLen\":1}}," +
            $"\"name\":\"{name}Field\",\"type\":{{\"qualType\":\"int\"}}}}]}}";

        static string Loc(int offset, string? file) =>
            file == null
                ? $"{{\"offset\":{offset},\"line\":1,\"col\":8,\"tokLen\":1}}"
                : $"{{\"offset\":{offset},\"file\":\"{file}\",\"line\":1,\"col\":8,\"tokLen\":1}}";

        // The location of a declaration comes before its id and kind, in owned and other files
        yield return SeedGenerator.FromText(
            Target,
            "location-before-id",
            $"{{{Unit},\"inner\":[" +
            Record("0x10", "Foreign", Loc(7, OtherHeader)) + "," +
            $"{{\"loc\":{Loc(57, null)},\"id\":\"0x20\",\"kind\":\"CXXRecordDecl\",\"name\":\"Stranger\",\"inner\":[{{\"id\":\"0x21\",\"kind\":\"FieldDecl\",\"name\":\"s\"}}]}}," +
            $"{{\"loc\":{Loc(7, Owned)},\"id\":\"0x30\",\"kind\":\"CXXRecordDecl\",\"name\":\"Widget\",\"inner\":[{{\"id\":\"0x31\",\"kind\":\"FieldDecl\",\"name\":\"w\"}}]}}," +
            Record("0x40", "Gadget", Loc(57, null)) + "]}");

        // A namespace with a reserved name is skipped whole; an ordinary one holds namespace-scope nodes
        yield return SeedGenerator.FromText(
            Target,
            "reserved-namespace",
            $"{{{Unit},\"inner\":[" +
            $"{{\"id\":\"0x2\",\"kind\":\"NamespaceDecl\",\"loc\":{Loc(10, Owned)},\"name\":\"__detail\",\"inner\":[{Record("0x3", "Hidden", Loc(30, null))}]}}," +
            $"{{\"id\":\"0x4\",\"kind\":\"NamespaceDecl\",\"loc\":{Loc(60, null)},\"name\":\"api\",\"inner\":[{Record("0x5", "Shown", Loc(80, null))},{Record("0x6", "Elsewhere", Loc(5, OtherHeader))}]}}]}}");

        // An empty location attributes nothing, so the node keeps its children
        yield return SeedGenerator.FromText(
            Target,
            "empty-loc",
            $"{{{Unit},\"inner\":[{Record("0x2", "Unplaced", "{}")},{Record("0x3", "Placed", Loc(4, OtherHeader))},{Record("0x4", "AfterPlaced", "{}")}]}}");

        // Roots that are not a translation unit are copied whole
        yield return SeedGenerator.FromText(Target, "array-root", "[{\"id\":\"0x1\",\"kind\":\"CXXRecordDecl\",\"inner\":[]},1,\"x\",null,true]");
        yield return SeedGenerator.FromText(Target, "scalar-root", "\"TranslationUnitDecl\"");

        // A declaration spelled in clang's scratch space by a macro, expanded in the selected header
        yield return SeedGenerator.FromText(
            Target,
            "macro-scratch-space",
            $"{{{Unit},\"inner\":[{Record("0x2", "Pasted", "{\"spellingLoc\":{\"offset\":3,\"file\":\"<scratch space>\",\"line\":1,\"col\":1,\"tokLen\":6},\"expansionLoc\":{\"offset\":40,\"file\":\"" + Owned + "\",\"line\":3,\"col\":1,\"tokLen\":5,\"isMacroArgExpansion\":true}}")}," +
            Record("0x3", "Spelled", "{\"spellingLoc\":{\"offset\":5,\"file\":\"" + OtherHeader + "\",\"line\":2,\"col\":1,\"tokLen\":6,\"includedFrom\":{\"file\":\"" + CombinedHeader + "\"}},\"expansionLoc\":{\"offset\":60,\"file\":\"" + Owned + "\",\"line\":4,\"col\":1,\"tokLen\":5}}") + "]}");

        // Names that are escaped: the reader compares them after unescaping
        yield return SeedGenerator.FromText(
            Target,
            "escaped-names",
            // textlint:disable-next-line
            "{\"\\u0069d\":\"0x1\",\"kind\":\"Translation\\u0055nitDecl\",\"\\u0069nner\":[{\"id\":\"0x2\",\"kind\":\"CXXRecord\\u0044ecl\"," +
            "\"loc\":{\"offset\":1,\"file\":\"\\/apimark-fuzz\\/include\\/other.h\",\"line\":1,\"col\":1,\"tokLen\":1},\"name\":\"A\\u00e9\"," +
            // textlint:disable-next-line
            "\"\\u0069nner\":[{\"id\":\"0x3\",\"kind\":\"FieldDecl\",\"name\":\"f\"}]}]}");

        // Valid nesting close to the depth limit
        yield return SeedGenerator.FromText(
            Target,
            "deep-nesting",
            $"{{{Unit},\"inner\":[{{\"id\":\"0x2\",\"kind\":\"VarDecl\",\"loc\":{Loc(1, Owned)},\"inner\":" +
            new string('[', DeepNestingDepth) + new string(']', DeepNestingDepth) + "}]}");

        // A location value of an unexpected JSON type, which pruning ignores, and an id that cannot be decoded, a
        // documented error
        yield return SeedGenerator.FromText(
            Target,
            "file-wrong-type",
            $"{{{Unit},\"inner\":[{Record("0x2", "Typed", "{\"offset\":1,\"file\":1,\"line\":1,\"col\":1,\"tokLen\":1}")}]}}");
        yield return SeedGenerator.FromText(
            Target,
            "lone-surrogate-id",
            $"{{{Unit},\"inner\":[{Record("\\uD800", "Broken", Loc(1, Owned))}]}}");

        // Repeated inner properties, on the root and on a node of a file that is not selected
        yield return SeedGenerator.FromText(
            Target,
            "duplicate-inner",
            $"{{{Unit},\"inner\":[{Record("0x2", "First", Loc(1, OtherHeader))}],\"inner\":[" +
            $"{{\"id\":\"0x3\",\"kind\":\"CXXRecordDecl\",\"loc\":{Loc(9, null)},\"name\":\"Twice\",\"inner\":[{{\"id\":\"0x4\",\"kind\":\"FieldDecl\"}}],\"inner\":[{{\"id\":\"0x5\",\"kind\":\"FieldDecl\"}}]}}]}}");

        // Anything after the first value is ignored
        yield return SeedGenerator.FromText(
            Target,
            "trailing-content",
            $"{{{Unit},\"inner\":[{Record("0x2", "Done", Loc(1, Owned))}]}}\n{{\"id\":\"0x9\",\"kind\": not json at all");
    }

    /// <summary>
    ///     A fixture that becomes a seed.
    /// </summary>
    /// <param name="Name">The name of the seed.</param>
    /// <param name="Root">The include root folder under the fixtures folder.</param>
    /// <param name="Header">The header file name under the root's <c>fixtures</c> folder.</param>
    /// <param name="PresentedAs">The path the header is given in the seed.</param>
    /// <param name="Standard">The C++ language standard.</param>
    /// <param name="SystemRoot">A system include folder under the fixtures folder, or null for none.</param>
    private sealed record FixtureSeed(
        string Name,
        string Root,
        string Header,
        string PresentedAs,
        string Standard = "c++17",
        string? SystemRoot = null);
}
