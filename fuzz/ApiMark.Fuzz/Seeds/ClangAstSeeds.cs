using System.Text;
using ApiMark.Fuzz.Targets;

namespace ApiMark.Fuzz.Seeds;

/// <summary>
///     Creates the seeds of the <c>clang-ast</c> target: real clang output for small C++ fixtures, each followed by a
///     NUL byte and the bytes of the fixture header that clang read, and hand-written inputs for the edges of the input
///     format and of the slicing of header text.
/// </summary>
/// <remarks>
///     <para>
///         A fixture seed is the JSON of the <c>clang-json</c> seed of the same fixture (see
///         <see cref="ClangJsonSeeds.FromFixture"/>: clang run with the flags of the C++ generator, reduced to a few
///         kilobytes, with the fixture presented as the selected header), then the separator, then the fixture header
///         byte for byte. The reduction removes nodes but never changes an offset, and the repository checks the
///         fixtures out with LF line endings, so the offsets in the JSON point into the header bytes exactly as they
///         pointed into the file that clang read.
///     </para>
///     <para>
///         The fixtures are chosen for the text the conversion slices from the header: default arguments, template
///         parameters and their defaults, concepts, the members of class templates that using-declarations name, field
///         declarators, explicit specifiers, doc comments, typedef-named records, unions, variables, operators,
///         specializations, and the doc comments above macro uses.
///     </para>
/// </remarks>
internal static class ClangAstSeeds
{
    /// <summary>The name of the target.</summary>
    private const string Target = "clang-ast";

    /// <summary>The largest seed that is written (the JSON, the separator, and the header); a larger one is skipped with a warning.</summary>
    private const int MaxSeedBytes = 24 * 1024;

    /// <summary>The number of header bytes of the seed whose offsets point past the end of its header.</summary>
    private const int ShortHeaderBytes = 16;

    /// <summary>The fixture whose JSON the short-header seed pairs with the first bytes of its header.</summary>
    private const string ShortHeaderFixture = "default-params";

    /// <summary>The text of the header of the hand-written seeds: one function with a default argument.</summary>
    private const string DefaultArgumentHeader = "void f(int x = 1 + 2);\n";

    /// <summary>The fixtures that become seeds, all presented as the selected header.</summary>
    private static readonly ClangJsonSeeds.FixtureSeed[] Fixtures =
    [
        Fixture("sample-class", "include", "SampleClass.h"),
        Fixture("sample-enum", "include", "SampleEnum.h"),
        Fixture("default-params", "include", "DefaultParamFixtures.h"),
        Fixture("using-declaration-base", "include", "UsingDeclarationBaseFixtures.h"),
        Fixture("using-declaration", "include", "UsingDeclarationFixtures.h"),
        Fixture("member-template", "include", "MemberTemplateFixtures.h"),
        Fixture("field-declarator", "include", "FieldDeclaratorFixtures.h"),
        Fixture("explicit-specifier", "include", "ExplicitSpecifierFixtures.h"),
        Fixture("doc-tags", "include", "DocTagFixtures.h"),
        Fixture("typedef-record", "include", "TypedefRecordFixtures.h"),
        Fixture("union", "include", "UnionFixtures.h"),
        Fixture("variable", "include", "VariableFixtures.h"),
        Fixture("operator-class", "include", "OperatorClass.h"),
        Fixture("specialization", "include", "SpecializationFixtures.h"),
        Fixture("concept", "include-cpp20", "ConceptFixtures.h", standard: "c++20"),
        Fixture("template-param", "include-cpp20", "TemplateParamFixtures.h", standard: "c++20"),
        Fixture("macro-test", "include-macros", "MacroTestFixtures.h", systemRoot: "macro-framework"),
    ];

    /// <summary>
    ///     Creates every seed of the target.
    /// </summary>
    /// <param name="settings">Where to find clang and the C++ fixtures.</param>
    /// <returns>The seeds.</returns>
    /// <exception cref="InvalidOperationException">Thrown when clang cannot be run, fails, or the fixtures are not found.</exception>
    internal static IEnumerable<Seed> All(SeedSettings settings)
    {
        var clang = settings.ClangPath ?? Environment.GetEnvironmentVariable("APIMARK_CLANG_PATH") ?? "clang";
        var fixtures = settings.FixturesFolder ?? Path.Join(SeedGenerator.FindRepositoryFolder(), "test", "ApiMark.Cpp.Fixtures");
        var seeds = new List<Seed>();
        string? shortHeaderJson = null;
        byte[]? shortHeaderSource = null;
        foreach (var fixture in Fixtures)
        {
            // The JSON of the fixture, then the header bytes that clang read
            var json = ClangJsonSeeds.FromFixture(clang, fixtures, fixture);
            var header = File.ReadAllBytes(Path.Join(fixtures, fixture.Root, "fixtures", fixture.Header));
            var data = Frame(json, header);
            if (data.Length > MaxSeedBytes)
            {
                Console.Error.WriteLine($"Skipped seed '{fixture.Name}': {data.Length} bytes is more than {MaxSeedBytes}.");
                continue;
            }

            seeds.Add(new Seed(Target, fixture.Name, data));
            if (fixture.Name == ShortHeaderFixture)
            {
                shortHeaderJson = json;
                shortHeaderSource = header;
            }
        }

        // Real offsets that point past the end of a header that is cut short
        if (shortHeaderJson != null && shortHeaderSource != null)
        {
            seeds.Add(new Seed(Target, "short-header", Frame(shortHeaderJson, shortHeaderSource[..Math.Min(ShortHeaderBytes, shortHeaderSource.Length)])));
        }

        seeds.AddRange(Synthetic());
        return seeds;
    }

    /// <summary>
    ///     Creates the hand-written seeds, one per edge of the input format and of the slicing.
    /// </summary>
    /// <returns>The seeds.</returns>
    private static IEnumerable<Seed> Synthetic()
    {
        var json = DefaultArgumentAst();
        var header = Encoding.UTF8.GetBytes(DefaultArgumentHeader);

        // The JSON alone: the header has no source, so the text falls back to what the JSON holds
        yield return new Seed(Target, "json-only", Encoding.UTF8.GetBytes(json));

        // An empty header: every offset is past its end
        yield return new Seed(Target, "empty-header", Frame(json, []));

        // A header with NUL bytes of its own, after the separator
        yield return new Seed(
            Target,
            "header-with-nul",
            Frame(json, [.. Encoding.UTF8.GetBytes("void\0f(int x = 1 + 2);"), 0x00, 0x00, (byte)'\n']));

        // No JSON before the separator: not valid JSON, the documented error
        yield return new Seed(Target, "not-json", [0x00, .. Encoding.UTF8.GetBytes("#include")]);

        // JSON cut short, then a header: the documented error, with a header that is never read
        yield return new Seed(Target, "truncated-json", Frame(json[..(json.Length / 2)], header));

        // The whole input, for the paths that the header text reaches
        yield return new Seed(Target, "default-argument", Frame(json, header));
    }

    /// <summary>
    ///     Builds clang JSON AST output for <see cref="DefaultArgumentHeader"/> in the selected header, as clang prints
    ///     it: the function's name at offset 5 and the default argument from offset 15 to 19.
    /// </summary>
    /// <returns>The JSON text.</returns>
    private static string DefaultArgumentAst() =>
        "{\"id\":\"0x1\",\"kind\":\"TranslationUnitDecl\",\"loc\":{},\"range\":{\"begin\":{},\"end\":{}},\"inner\":[" +
        $"{{\"id\":\"0x10\",\"kind\":\"FunctionDecl\",\"loc\":{{\"offset\":5,\"file\":\"{ClangJsonTarget.SelectedHeader}\",\"line\":1,\"col\":6,\"tokLen\":1}}," +
        "\"range\":{\"begin\":{\"offset\":0,\"col\":1,\"tokLen\":4},\"end\":{\"offset\":20,\"col\":21,\"tokLen\":1}}," +
        "\"name\":\"f\",\"type\":{\"qualType\":\"void (int)\"},\"inner\":[" +
        "{\"id\":\"0x11\",\"kind\":\"ParmVarDecl\",\"loc\":{\"offset\":11,\"col\":12,\"tokLen\":1}," +
        "\"range\":{\"begin\":{\"offset\":7,\"col\":8,\"tokLen\":3},\"end\":{\"offset\":19,\"col\":20,\"tokLen\":1}}," +
        "\"name\":\"x\",\"type\":{\"qualType\":\"int\"},\"init\":\"c\",\"inner\":[" +
        "{\"id\":\"0x12\",\"kind\":\"BinaryOperator\",\"range\":{\"begin\":{\"offset\":15,\"col\":16,\"tokLen\":1}," +
        // textlint:disable-next-line
        "\"end\":{\"offset\":19,\"col\":20,\"tokLen\":1}},\"type\":{\"qualType\":\"int\"},\"valueCategory\":\"prvalue\",\"opcode\":\"+\"," +
        "\"inner\":[{\"id\":\"0x13\",\"kind\":\"IntegerLiteral\",\"range\":{\"begin\":{\"offset\":15,\"col\":16,\"tokLen\":1}," +
        // textlint:disable-next-line
        "\"end\":{\"offset\":15,\"col\":16,\"tokLen\":1}},\"type\":{\"qualType\":\"int\"},\"valueCategory\":\"prvalue\",\"value\":\"1\"}," +
        "{\"id\":\"0x14\",\"kind\":\"IntegerLiteral\",\"range\":{\"begin\":{\"offset\":19,\"col\":20,\"tokLen\":1}," +
        // textlint:disable-next-line
        "\"end\":{\"offset\":19,\"col\":20,\"tokLen\":1}},\"type\":{\"qualType\":\"int\"},\"valueCategory\":\"prvalue\",\"value\":\"2\"}]}]}]}]}";

    /// <summary>
    ///     Frames an input of the target: the JSON as UTF-8, the separator, and the header bytes.
    /// </summary>
    /// <param name="json">The JSON text.</param>
    /// <param name="header">The header bytes.</param>
    /// <returns>The bytes of the input.</returns>
    private static byte[] Frame(string json, byte[] header) =>
        [.. Encoding.UTF8.GetBytes(json), ClangAstTarget.Separator, .. header];

    /// <summary>
    ///     Describes a fixture presented as the selected header.
    /// </summary>
    /// <param name="name">The name of the seed.</param>
    /// <param name="root">The include root folder under the fixtures folder.</param>
    /// <param name="header">The header file name under the root's <c>fixtures</c> folder.</param>
    /// <param name="standard">The C++ language standard.</param>
    /// <param name="systemRoot">A system include folder under the fixtures folder, or null for none.</param>
    /// <returns>The fixture.</returns>
    private static ClangJsonSeeds.FixtureSeed Fixture(string name, string root, string header, string standard = "c++17", string? systemRoot = null) =>
        new(name, root, header, ClangJsonTarget.SelectedHeader, standard, systemRoot);
}
