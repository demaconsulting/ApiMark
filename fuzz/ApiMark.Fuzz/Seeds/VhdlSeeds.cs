using System.Text;

namespace ApiMark.Fuzz.Seeds;

/// <summary>
///     Creates the seeds of the <c>vhdl</c> target: the VHDL fixtures of the tests, byte for byte, and hand-written
///     sources for the constructs, the documented errors, and the nesting limits of the parser.
/// </summary>
/// <remarks>
///     A VHDL source needs no tool to become a seed: the seed is the text itself. The hand-written seeds reach what
///     the fixtures do not: every kind of package item, generic packages, configurations and contexts, architecture
///     items, the doc comment commands, extended identifiers, the literals that the lexer must tell apart from a tick,
///     block comments, each line-ending convention, each error that the parser reports, and inputs at and beyond each
///     nesting limit.
/// </remarks>
internal static class VhdlSeeds
{
    /// <summary>The name of the target.</summary>
    private const string Target = "vhdl";

    /// <summary>The largest seed that is written; a larger fixture is skipped with a warning.</summary>
    private const int MaxSeedBytes = 8 * 1024;

    /// <summary>The deepest parenthesis nesting that the body skipper accepts outside a body.</summary>
    private const int ParenthesisLimit = 256;

    /// <summary>
    ///     The number of nested package declarations of the seed beyond the parser's rule-depth limit: about two
    ///     rules each, which with the rules of a value nested at the parenthesis limit inside the innermost package
    ///     goes beyond the limit of 1,000 rules, while the seed stays under the size limit.
    /// </summary>
    private const int DeepPackageCount = 400;

    /// <summary>The number of nested generate statements in an architecture body, which only the skipper reads.</summary>
    private const int DeepGenerateCount = 240;

    /// <summary>The number of invalid characters of the seed that reports more errors than the parser lists.</summary>
    private const int ManyErrorCount = 150;

    /// <summary>
    ///     Creates every seed of the target.
    /// </summary>
    /// <param name="settings">Where to find the VHDL fixtures.</param>
    /// <returns>The seeds.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the fixtures are not found.</exception>
    internal static IEnumerable<Seed> All(SeedSettings settings)
    {
        var fixtures = settings.VhdlFixturesFolder ??
            Path.Join(SeedGenerator.FindRepositoryFolder(), "test", "ApiMark.Vhdl.Tests", "Fixtures");
        if (!Directory.Exists(fixtures))
        {
            throw new InvalidOperationException($"The VHDL fixtures folder '{fixtures}' does not exist; pass --vhdl-fixtures.");
        }

        var seeds = new List<Seed>();
        foreach (var path in Directory.EnumerateFiles(fixtures, "*.vhd").Order(StringComparer.Ordinal))
        {
            // The fixture is the seed, byte for byte, so its line endings and encoding are kept
            var data = File.ReadAllBytes(path);
            var name = "fixture-" + Path.GetFileNameWithoutExtension(path);
            if (data.Length > MaxSeedBytes)
            {
                Console.Error.WriteLine($"Skipped seed '{name}': {data.Length} bytes is more than {MaxSeedBytes}.");
                continue;
            }

            seeds.Add(new Seed(Target, name, data));
        }

        seeds.AddRange(Synthetic());
        return seeds;
    }

    /// <summary>
    ///     Creates the hand-written seeds.
    /// </summary>
    /// <returns>The seeds.</returns>
    private static IEnumerable<Seed> Synthetic()
    {
        // Declarations: every kind of package item, and the design units that are accepted but not documented
        yield return Text(
            "package-full",
            """
            --! @brief A package with every kind of item.
            package full_pkg is
                --! An enumeration.
                type state_t is (idle, busy, 'x');
                --! A record.
                type pair_t is record
                    a, b : integer; --! The two halves.
                end record pair_t;
                --! A physical type.
                type length_t is range 0 to 1e9 units nm; um = 1000 nm; end units length_t;
                --! An array.
                type mem_t is array (natural range <>) of bit_vector(7 downto 0);
                subtype small_t is integer range -8 to 7;
                --! A protected type.
                type counter_t is protected
                    procedure inc(n : in natural := 1);
                    impure function get return natural;
                end protected counter_t;
                constant WIDTH, DEPTH : positive := 16;
                constant deferred : integer;
                signal shared_sig : bit := '0';
                shared variable cnt : counter_t;
                alias w is WIDTH;
                attribute keep : boolean;
                attribute keep of shared_sig : signal is true;
                file log_f : text open write_mode is "log.txt";
                --! A component.
                component comp is
                    generic (G : natural := 2);
                    port (a : in bit; y : out bit_vector(G - 1 downto 0));
                end component comp;
                --! @brief Adds.
                --! @param x The first.
                --! @return The sum.
                function "+" (x, y : pair_t) return pair_t;
                procedure reset(signal s : out bit; constant v : in bit := '0');
                pure function f(file fh : text) return integer;
            end package full_pkg;

            package body full_pkg is
                constant deferred : integer := 3;
                function "+" (x, y : pair_t) return pair_t is begin return (x.a + y.a, x.b + y.b); end function;
            end package body full_pkg;
            """);

        yield return Text(
            "generic-package-instantiation",
            """
            --! A generic package.
            package gen_pkg is
                generic (
                    N : positive := 4; --! The size.
                    type elem_t;
                    function eq(a, b : elem_t) return boolean is <>
                );
                constant SIZE : positive := N;
            end package gen_pkg;

            --! An instance of it.
            package int_pkg is new work.gen_pkg generic map (N => 8, elem_t => integer);
            """);

        yield return Text(
            "configuration-context",
            """
            context my_ctx is
                library ieee;
                use ieee.std_logic_1164.all;
            end context my_ctx;

            context work.my_ctx;
            library work;
            use work.all;

            configuration cfg of top is
                for rtl
                    for u1 : comp use entity work.comp(rtl) generic map (G => 3); end for;
                end for;
            end configuration cfg;
            """);

        yield return Text(
            "architecture-items",
            """
            --! An entity with generics and ports of every mode.
            entity top is
                generic (W : natural := 8; type T; constant C : string := "a""b");
                port (
                    clk, rst : in  std_logic := '0'; --! Clock and reset.
                    d        : inout std_logic_vector(W - 1 downto 0);
                    q        : buffer bit;
                    l        : linkage bit;
                    o        : out integer range 0 to 7
                );
            begin
                assert W > 0 report "bad" severity failure;
            end entity top;

            --! The architecture.
            architecture rtl of top is
                --! A type.
                type st is (a, b);
                subtype byte is std_logic_vector(7 downto 0);
                --! A constant.
                constant K : natural := W * 2;
                --! Signals.
                signal s1, s2 : byte := (others => '0');
                component comp is port (a : in bit); end component;
                function f(x : natural) return natural is begin return x; end function;
            begin
                --! A labeled process.
                p1 : process (clk) is
                    variable v : natural := 0;
                begin
                    if rising_edge(clk) then v := v + 1; end if;
                end process p1;
                b1 : block is
                    signal inner : bit;
                begin
                    inner <= '1';
                end block b1;
                g1 : for i in 0 to 3 generate
                    u : comp port map (a => q);
                end generate g1;
                g2 : if W > 4 generate
                    s1 <= s2;
                elsif W > 2 generate
                else generate
                end generate g2;
                g3 : case W generate
                    when 1 => s2 <= s1;
                    when others =>
                end generate g3;
                s2 <= s1 when rst = '1' else (others => 'Z');
            end architecture rtl;
            """);

        // Comments and literals
        yield return Text(
            "doc-comments",
            """
            --! @file doc.vhd
            --! @brief The file.
            --! @details Details with @b bold, @c code, and @p param words.
            --!
            --! - A list item.
            --! - Another one.
            --!   1. A nested numbered item.
            --!
            --! @code
            --!   x <= y;
            --! @endcode
            --! ```
            --! fenced
            --! ```
            --! @note A note.
            --! @warning A warning.
            --! @see other
            --! @test Test one.
            --! @return Nothing.
            entity documented is
                port (
                    --! @brief A port documented above.
                    a : in bit;
                    b : out bit --! A port documented after.
                );
            end entity;

            --! @brief A function.
            --! @param x The value.
            --! @param missing A parameter that does not exist.
            --! @return The result.
            package doc_pkg is
                --! @brief f.
                --! @param x The value.
                --! @return The result.
                function f(x : integer) return integer;
            end package;
            """);

        yield return Text(
            "extended-identifiers",
            """
            --! An entity with an extended name.
            entity \my entity\ is
                generic (\G#1\ : integer := 1);
                port (\a b\ : in bit; \c\\d\ : out bit);
            end entity \my entity\;

            architecture \rtl arch\ of \my entity\ is
            begin
            end architecture;

            package \pkg.x\ is
                constant \K K\ : integer := 0;
            end package;
            """);

        yield return Text(
            "literals",
            """
            package literals is
                constant a : bit_vector := x"FF" & b"1010" & o"17" & B"1_0" & 8x"0F" & 12SX"F" & D"10";
                constant b : integer := 16#FF# + 2#1010_1010# + 8#17#E2 + 1_000 + 1E3;
                constant c : real := 3.14 + 1.0e-3 + 16#F.F#E+1;
                constant d : character := '(';
                constant e : character := ')';
                constant f : string := "say ""hi"" now" & "'" & "--not a comment";
                constant g : integer := t'('a', 'b')'length + t'high + s'left;
                constant h : boolean := q'event and clk'event;
                constant i : character := ''';
            end package;
            """);

        yield return Text(
            "block-comment",
            """
            /* A VHDL-2008 block comment
               over several lines, with -- inside it */
            --! @brief An entity after a block comment.
            entity e is /* inline */ port (a /* between */ : in bit); end entity;
            -- a line comment with /* that does not open a block
            """);

        // Line endings: each convention is normalized before the line lookups of the doc comments
        const string Endings =
            "--! @brief Line endings.\n--! Second line.\nentity le is\n    port (a : in bit); --! A port.\nend entity le;\n" +
            "architecture a of le is\nbegin\nend architecture;\n";
        yield return Text("crlf-line-endings", Endings.Replace("\n", "\r\n", StringComparison.Ordinal));
        yield return Text("cr-line-endings", Endings.Replace("\n", "\r", StringComparison.Ordinal));

        // Documented errors
        yield return Text("unterminated-block-comment", "entity e is end entity;\n/* never closed\n");
        yield return Text("invalid-character", "entity e is\n  port (a : in bit) $ ;\nend entity;\n");
        yield return Text("unclosed-design-unit", "entity e is\n  port (a : in bit);\n");
        yield return Text("end-without-semicolon", "architecture a of e is\nbegin\nend architecture a\n");
        yield return Text("empty-file", string.Empty);
        yield return Text("many-errors", "entity e is end;\n" + string.Concat(Enumerable.Repeat("$\n", ManyErrorCount)));

        // Depth limits: at and beyond the parenthesis limit of the skipper, a deep body that only the iterative
        // skipper reads, and package declarations nested beyond the rule-depth limit of the parser
        yield return Text(
            "paren-depth-at-limit",
            $"package p is constant k : integer := {Nested(ParenthesisLimit)}; end package;\n");
        yield return Text(
            "paren-depth-over-limit",
            $"package p is constant k : integer := {Nested(ParenthesisLimit + 1)}; end package;\n");
        yield return Text(
            "deep-generate-nesting",
            "architecture a of e is\nbegin\n" +
            string.Concat(Enumerable.Repeat("g:if t generate\n", DeepGenerateCount)) +
            string.Concat(Enumerable.Repeat("end generate;\n", DeepGenerateCount)) +
            "end architecture;\n");
        yield return Text(
            "deep-package-nesting",
            string.Concat(Enumerable.Repeat("package p is ", DeepPackageCount)) +
            $"constant k : integer := {Nested(ParenthesisLimit)}; " +
            string.Concat(Enumerable.Repeat("end;", DeepPackageCount)));
    }

    /// <summary>
    ///     Creates a seed from text, failing when it is larger than the seed size limit.
    /// </summary>
    /// <param name="name">The file name without the extension.</param>
    /// <param name="text">The VHDL text, written as UTF-8 without a byte order mark.</param>
    /// <returns>The seed.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the seed is larger than the limit.</exception>
    private static Seed Text(string name, string text)
    {
        var size = Encoding.UTF8.GetByteCount(text);
        return size <= MaxSeedBytes
            ? SeedGenerator.FromText(Target, name, text)
            : throw new InvalidOperationException($"The hand-written seed '{name}' has {size} bytes, more than {MaxSeedBytes}.");
    }

    /// <summary>
    ///     Builds a literal nested in parentheses.
    /// </summary>
    /// <param name="depth">The number of parenthesis levels.</param>
    /// <returns>The text, such as <c>((1))</c> for a depth of 2.</returns>
    private static string Nested(int depth) => new string('(', depth) + "1" + new string(')', depth);
}
