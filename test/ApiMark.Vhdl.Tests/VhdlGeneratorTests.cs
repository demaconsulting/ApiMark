using ApiMark.Core;
using ApiMark.Core.TestHelpers;
using DemaConsulting.FileScope;
using Xunit;

namespace ApiMark.Vhdl.Tests;

/// <summary>Unit tests for <see cref="VhdlGenerator"/>.</summary>
public class VhdlGeneratorTests
{
    /// <summary>Validates that null options throw ArgumentNullException.</summary>
    [Fact]
    public void VhdlGenerator_Constructor_NullOptions_ThrowsArgumentNullException()
    {
        // Arrange / Act / Assert
        Assert.Throws<ArgumentNullException>(() => new VhdlGenerator(null!));
    }

    /// <summary>Validates that empty LibraryName throws ArgumentException.</summary>
    [Fact]
    public void VhdlGenerator_Constructor_EmptyLibraryName_ThrowsArgumentException()
    {
        // Arrange: options with an empty LibraryName
        var options = new VhdlGeneratorOptions { LibraryName = string.Empty };

        // Act / Assert: empty LibraryName must be rejected at construction time
        Assert.Throws<ArgumentException>(() => new VhdlGenerator(options));
    }

    /// <summary>Validates that a whitespace-only LibraryName throws ArgumentException.</summary>
    [Fact]
    public void VhdlGenerator_Constructor_WhitespaceLibraryName_ThrowsArgumentException()
    {
        // Arrange: options with a whitespace-only LibraryName
        var options = new VhdlGeneratorOptions { LibraryName = "   " };

        // Act / Assert: whitespace LibraryName must be rejected at construction time
        Assert.Throws<ArgumentException>(() => new VhdlGenerator(options));
    }

    /// <summary>Validates that a source pattern matching no files emits an error and returns an emitter that produces no output.</summary>
    [Fact]
    public void VhdlGenerator_Parse_NoFilesMatched_EmitsErrorAndReturnsEmptyEmitter()
    {
        // Arrange: use a pattern that will not match any files
        var options = new VhdlGeneratorOptions
        {
            LibraryName = "TestLib",
            WorkingDirectory = FixturePaths.FixturesDirectory,
            Sources = ["*.nonexistent"],
        };
        var generator = new VhdlGenerator(options);
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act: parse with a non-matching pattern
        var emitter = generator.Parse(context);
        emitter.Emit(factory, new EmitConfig(), context);

        // Assert: an error message was written and no output was produced
        Assert.NotEmpty(context.Errors);
        Assert.Empty(factory.Writers);
    }

    /// <summary>Validates that the generator creates the api entrypoint file from the fixture.</summary>
    [Fact]
    public void VhdlGenerator_Generate_FixtureFile_CreatesApiEntrypoint()
    {
        // Arrange
        var options = new VhdlGeneratorOptions
        {
            LibraryName = "TestLib",
            WorkingDirectory = FixturePaths.FixturesDirectory,
            Sources = ["*.vhd"],
        };
        var generator = new VhdlGenerator(options);
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        generator.Parse(context).Emit(factory, new EmitConfig(), context);

        // Assert
        Assert.True(factory.HasWriter("", "api"), "Expected api entrypoint to be created");
    }

    /// <summary>Validates that the generator creates an entity page from the fixture.</summary>
    [Fact]
    public void VhdlGenerator_Generate_FixtureFile_CreatesEntityPage()
    {
        // Arrange
        var options = new VhdlGeneratorOptions
        {
            LibraryName = "TestLib",
            WorkingDirectory = FixturePaths.FixturesDirectory,
            Sources = ["*.vhd"],
        };
        var generator = new VhdlGenerator(options);
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        generator.Parse(context).Emit(factory, new EmitConfig(), context);

        // Assert
        Assert.True(
            factory.Writers.Keys.Any(k => k.Contains("counter", StringComparison.OrdinalIgnoreCase)),
            "Expected a page containing 'counter'");
    }

    /// <summary>Validates that generator against all fixtures confirms entities, package, and no standalone arch pages.</summary>
    [Fact]
    public void VhdlGenerator_Generate_AllFixtures_ProducesExpectedOutputStructure()
    {
        // Arrange
        var options = new VhdlGeneratorOptions
        {
            LibraryName = "TestLib",
            WorkingDirectory = FixturePaths.FixturesDirectory,
            Sources = ["*.vhd"],
        };
        var generator = new VhdlGenerator(options);
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        generator.Parse(context).Emit(factory, new EmitConfig(), context);

        // Assert
        Assert.True(factory.HasWriter("", "api"), "Expected api entrypoint to be created");
        Assert.True(
            factory.Writers.Keys.Any(k => k.Contains("mux", StringComparison.OrdinalIgnoreCase)),
            "Expected a page containing 'mux'");
        Assert.True(
            factory.Writers.Keys.Any(k => k.Contains("common_types", StringComparison.OrdinalIgnoreCase)),
            "Expected a page containing 'common_types'");
        Assert.DoesNotContain(factory.Writers.Keys, k => k.Contains("_arch", StringComparison.Ordinal));
    }

    /// <summary>Validates that a test bench with @test tags renders a Tests list and no empty sections or literal tags.</summary>
    [Fact]
    public void VhdlGenerator_Generate_InverterTbFixture_RendersTestsWithoutEmptySections()
    {
        // Arrange: the inverter_tb fixture is the issue example (no generics or ports, a Test Abstract, two @test tags)
        var options = new VhdlGeneratorOptions
        {
            LibraryName = "TestLib",
            WorkingDirectory = FixturePaths.FixturesDirectory,
            Sources = ["inverter_tb.vhd"],
        };
        var generator = new VhdlGenerator(options);
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        generator.Parse(context).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, context);

        // Assert: the abstract and the Tests list are rendered, with no empty sections and no literal @test text
        Assert.Empty(context.Errors);
        var operations = factory.GetWriter("", "api").Operations.ToList();
        var headings = operations.OfType<HeadingOperation>().Select(h => h.Text).ToList();
        var paragraphs = operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains("Tests", headings);
        Assert.DoesNotContain("Generics", headings);
        Assert.DoesNotContain("Ports", headings);
        Assert.Contains("**Test Abstract**\n\nDrives the input high and low and checks the output.", paragraphs);
        Assert.Contains("- Output is low when input is high.\n- Output is high when input is low.", paragraphs);
        Assert.DoesNotContain(paragraphs, p => p.Contains("@test", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the sequencer fixture renders its @file description with the entity and lists only
    ///     the documented architecture internals, leaving out undocumented and nested ones.
    /// </summary>
    [Fact]
    public void VhdlGenerator_Generate_SequencerFixture_DocumentsFileAndArchitectureInternals()
    {
        // Arrange: the sequencer fixture is the issue example (an @file block and an architecture with internals)
        var options = new VhdlGeneratorOptions
        {
            LibraryName = "TestLib",
            WorkingDirectory = FixturePaths.FixturesDirectory,
            Sources = ["sequencer.vhd"],
        };
        var generator = new VhdlGenerator(options);
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        generator.Parse(context).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, context);

        // Assert
        Assert.Empty(context.Errors);
        var paragraphs = factory.GetWriter("", "api").Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        Assert.Contains("File `sequencer.vhd`: File-level description of the sequencer unit.", paragraphs);
        Assert.Contains("Two-state sequencer entity.", paragraphs);
        Assert.DoesNotContain(paragraphs, p => p.Contains("@file", StringComparison.Ordinal));
        var internals = Assert.Single(paragraphs, p => p.StartsWith("- **state_t**", StringComparison.Ordinal));
        Assert.Equal(
            new[]
            {
                "- **state_t** (type `(idle, running)`): State machine states.",
                "- **status_t** (type `RECORD state : state_t; ticks : NATURAL; END RECORD status_t`): Status record of the sequencer.",
                "- **RESET_VALUE** (constant `NATURAL` = `0`): Reset value of the counter.",
                "- **state** (signal `state_t` = `idle`): Current state.",
                "- **advance** (process): Advances the state on each clock edge.",
            },
            internals.Split('\n'));
        Assert.DoesNotContain(paragraphs, p => p.Contains("scratch", StringComparison.Ordinal));
        Assert.DoesNotContain(paragraphs, p => p.Contains("undocumented_proc", StringComparison.Ordinal));
        Assert.DoesNotContain(paragraphs, p => p.Contains("LOCAL_LIMIT", StringComparison.Ordinal));
        Assert.DoesNotContain(paragraphs, p => p.Contains("nested_proc", StringComparison.Ordinal));
    }

    /// <summary>Validates that the mode_select fixture renders its doc comment lists as Markdown lists.</summary>
    [Fact]
    public void VhdlGenerator_Generate_ModeSelectFixture_RendersMarkdownLists()
    {
        // Arrange: the mode_select fixture has a bullet list (with a nested item) and an ordered list directly after text
        var options = new VhdlGeneratorOptions
        {
            LibraryName = "TestLib",
            WorkingDirectory = FixturePaths.FixturesDirectory,
            Sources = ["mode_select.vhd"],
        };
        var generator = new VhdlGenerator(options);
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        generator.Parse(context).Emit(factory, new EmitConfig { Format = OutputFormat.SingleFile }, context);

        // Assert: a blank line separates each list from the text before it, and items stay on their own lines
        Assert.Empty(context.Errors);
        var paragraphs = factory.GetWriter("", "api").Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
        var details = Assert.Single(paragraphs, p => p.StartsWith("The inverter supports these modes:", StringComparison.Ordinal));
        Assert.Contains("these modes:\n\n- normal\n- inverted\n  - inverted with hold\n", details, StringComparison.Ordinal);
        Assert.Contains("in this order:\n\n1. reset\n2. configure", details, StringComparison.Ordinal);
    }

    /// <summary>Validates that a file that fails to parse emits an error and is skipped while valid files still produce output.</summary>
    [Fact]
    public void VhdlGenerator_Parse_InvalidVhdlFile_EmitsErrorAndSkipsFile()
    {
        // Arrange: create a temp directory with one valid and one invalid .vhd file
        var tempDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(tempDir);
        try
        {
            File.WriteAllText(Path.Join(tempDir, "valid.vhd"), "ENTITY minimal IS\nEND ENTITY minimal;\n");
            File.WriteAllText(Path.Join(tempDir, "invalid.vhd"), "this is not valid vhdl syntax!!!");
            var options = new VhdlGeneratorOptions
            {
                LibraryName = "TestLib",
                WorkingDirectory = tempDir,
                Sources = ["*.vhd"],
            };
            var generator = new VhdlGenerator(options);
            var factory = new InMemoryMarkdownWriterFactory();
            var context = new InMemoryContext();

            // Act: parse both files — invalid one should be skipped, valid one processed
            generator.Parse(context).Emit(factory, new EmitConfig(), context);

            // Assert: one error, naming the invalid file and its syntax errors; the valid file still produced output
            var error = Assert.Single(context.Errors);
            Assert.StartsWith("Error: failed to parse", error, StringComparison.Ordinal);
            Assert.Contains("invalid.vhd", error, StringComparison.Ordinal);
            Assert.Contains("VHDL syntax errors", error, StringComparison.Ordinal);
            Assert.Contains(factory.Writers.Keys, k => k.Contains("minimal", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates end to end that VHDL extended identifiers with Markdown-significant characters render
    ///     literally in gradual and single-file output, and that their heading ids are the GitHub slugs of
    ///     the identifiers as declared.
    /// </summary>
    [Fact]
    public void VhdlGenerator_Generate_ExtendedIdentifiers_RenderLiterally()
    {
        // Arrange: an entity and a port named with extended identifiers
        var tempDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(tempDir);
        try
        {
            File.WriteAllText(
                Path.Join(tempDir, "ext.vhd"),
                """
                --! @brief Extended entity.
                ENTITY \my*name\ IS
                    PORT (
                        \a|b\ : IN STD_LOGIC --! Extended port.
                    );
                END ENTITY \my*name\;
                """);
            var options = new VhdlGeneratorOptions { LibraryName = "TestLib", WorkingDirectory = tempDir, Sources = ["*.vhd"] };
            var context = new InMemoryContext();
            var parsed = new VhdlGenerator(options).Parse(context);
            var gradual = new InMemoryMarkdownWriterFactory();
            var single = new InMemoryMarkdownWriterFactory();

            // Act
            parsed.Emit(gradual, new EmitConfig(), context);
            parsed.Emit(single, new EmitConfig { Format = OutputFormat.SingleFile }, context);

            // Assert: the identifiers are escaped in headings and cells of both formats
            Assert.Empty(context.Errors);
            foreach (var factory in new[] { gradual, single })
            {
                var operations = factory.Writers.Values.SelectMany(w => w.Operations).ToList();
                var heading = Assert.Single(operations.OfType<HeadingOperation>(), h => h.Text == @"\\my\*name\\");
                Assert.Contains(operations.OfType<TableOperation>().SelectMany(t => t.Rows), r => r[0] == @"\\a|b\\");

                // Assert: the heading id is the slug of the identifier as declared
                Assert.Equal(PageAnchorAllocator.Slug(@"\my*name\"), PageAnchorAllocator.Slug(heading.Text));
            }
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    /// <summary>
    ///     Validates end to end, on the issue example, that the methods of a protected type are documented with
    ///     their signatures and <c>--!</c> documentation in both output formats, that its protected type body
    ///     is not, and that overloaded methods and package subprograms get distinct labels.
    /// </summary>
    [Fact]
    public void VhdlGenerator_Generate_ProtectedTypeAndOverloads_MethodsDocumentedAndLabelsDistinct()
    {
        // Arrange: a protected type whose comment and default value hold "end protected", and its body
        var tempDir = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(tempDir);
        try
        {
            File.WriteAllText(
                Path.Join(tempDir, "counter_pkg.vhd"),
                """
                --! Counter utilities.
                package counter_pkg is
                  --! A shared counter.
                  type counter_t is protected
                    --! Increments the counter.
                    --! @param n Amount to add.
                    procedure increment(n : natural := 1);
                    -- end protected counter_t; is only a comment
                    --! Returns the count.
                    impure function get return natural;
                    --! Sets the count from text.
                    procedure set(s : string := "end protected;");
                    --! Sets the count.
                    procedure set(v : natural);
                  end protected counter_t;

                  --! Logs a message.
                  procedure log(msg : string);
                  --! Logs a message at a level.
                  procedure log(msg : string; level : natural);
                end package counter_pkg;

                package body counter_pkg is
                  type counter_t is protected body
                    variable count : natural := 0;
                    procedure increment(n : natural := 1) is begin count := count + n; end procedure;
                    impure function get return natural is begin return count; end function;
                    procedure set(s : string := "end protected;") is begin end procedure;
                    procedure set(v : natural) is begin count := v; end procedure;
                  end protected body counter_t;
                  procedure log(msg : string) is begin report msg; end procedure;
                  procedure log(msg : string; level : natural) is begin report msg; end procedure;
                end package body counter_pkg;
                """);
            var options = new VhdlGeneratorOptions { LibraryName = "TestLib", WorkingDirectory = tempDir, Sources = ["*.vhd"] };
            var context = new InMemoryContext();
            var parsed = new VhdlGenerator(options).Parse(context);
            var gradual = new InMemoryMarkdownWriterFactory();
            var single = new InMemoryMarkdownWriterFactory();

            // Act
            parsed.Emit(gradual, new EmitConfig(), context);
            parsed.Emit(single, new EmitConfig { Format = OutputFormat.SingleFile }, context);

            // Assert: single file lists each method with its signature and documentation, overloads labeled
            Assert.Empty(context.Errors);
            var operations = single.GetWriter("", "api").Operations;
            var paragraphs = operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
            Assert.Contains("**counter_t** — `protected`", paragraphs);
            Assert.Contains("**increment** — *Procedure*", paragraphs);
            Assert.Contains("Increments the counter.", paragraphs);
            Assert.Contains("**get** — *Function*", paragraphs);
            Assert.Contains("**set(string)** — *Procedure*", paragraphs);
            Assert.Contains("**set(natural)** — *Procedure*", paragraphs);
            Assert.Contains(new SignatureOperation("vhdl", "procedure set(s : string := \"end protected;\")"), operations);
            Assert.Contains(new HeadingOperation(4, "log(string)"), operations);
            Assert.Contains(new HeadingOperation(4, "log(string, natural)"), operations);
            Assert.DoesNotContain(operations.OfType<SignatureOperation>(), s => s.Code.Contains(" is begin", StringComparison.Ordinal));

            // Assert: gradual disclosure links each method to its page in the type folder, overloads labeled
            var packagePage = gradual.GetWriter("", "counter_pkg").Operations.OfType<ParagraphOperation>().Select(p => p.Text).ToList();
            Assert.Contains("**[set(string)](counter_pkg/counter_t/set.md)** — *Procedure*", packagePage);
            Assert.Contains("**[set(natural)](counter_pkg/counter_t/set-2.md)** — *Procedure*", packagePage);
            Assert.Contains("**[log(string, natural)](counter_pkg/log-2.md)** — *Procedure*", packagePage);
            Assert.Equal(
                new HeadingOperation(1, "increment"),
                gradual.GetWriter("counter_pkg/counter_t", "increment").Operations[0]);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    // =========================================================================
    // Source reading through the source folders
    // =========================================================================

    /// <summary>
    ///     Validates that a source file that is a symbolic link to a file outside the folders of the selected
    ///     files is reported as an error, with a hint, and not read, while the other files are.
    /// </summary>
    /// <remarks>
    ///     The outside file is valid VHDL with a distinctive entity name, so a read would show as a page
    ///     or as that name in a message; neither may appear.
    /// </remarks>
    [Fact]
    public void VhdlGenerator_Parse_SourceFileLinkToOutside_ReportsErrorWithoutReading()
    {
        // Arrange: src holds a real source and a link to a file outside src
        using var scratch = ScratchDirectory.Create("ApiMarkVhdlTests_");
        scratch.WriteText("src/good.vhd", EntityText("good_unit"));
        scratch.WriteText("outside/secret.vhd", EntityText("secret_marker"));
        CreateLink(scratch, LinkKind.SymbolicLinkFile, "src/evil.vhd", "outside/secret.vhd");
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib", WorkingDirectory = scratch.Path, Sources = ["src/*.vhd"] };
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        new VhdlGenerator(options).Parse(context).Emit(factory, new EmitConfig(), context);

        // Assert: one error names the link, nothing of the outside file is read, and the real source is documented
        var error = Assert.Single(context.Errors);
        Assert.StartsWith("Error: did not read", error, StringComparison.Ordinal);
        Assert.Contains("evil.vhd", error, StringComparison.Ordinal);
        Assert.Contains("add a --source pattern that selects the file it points to", error, StringComparison.Ordinal);
        Assert.DoesNotContain(context.Errors.Concat(context.Lines), m => m.Contains("secret_marker", StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Writers.Keys, k => k.Contains("secret_marker", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(factory.Writers.Keys, k => k.Contains("good_unit", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Validates that a <c>--source</c> pattern the selection ignores (an absolute path to a file that is
    ///     not VHDL) does not allow reads in its folder: a source that links to a file there is reported and
    ///     not read.
    /// </summary>
    /// <remarks>
    ///     The linked file is valid VHDL with a distinctive entity name, so a read would show as a page or
    ///     as that name in a message; neither may appear.
    /// </remarks>
    [Fact]
    public void VhdlGenerator_Parse_SourceFileLinkIntoFolderOfIgnoredPattern_ReportsErrorWithoutReading()
    {
        // Arrange: an absolute pattern names a text file in outside, and src holds a link to a file there
        using var scratch = ScratchDirectory.Create("ApiMarkVhdlTests_");
        scratch.WriteText("src/good.vhd", EntityText("good_unit"));
        var allowed = scratch.WriteText("outside/allowed.txt", "not VHDL");
        scratch.WriteText("outside/secret.vhd", EntityText("secret_marker"));
        CreateLink(scratch, LinkKind.SymbolicLinkFile, "src/evil.vhd", "outside/secret.vhd");
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib", WorkingDirectory = scratch.Path, Sources = [allowed, "src/*.vhd"] };
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        new VhdlGenerator(options).Parse(context).Emit(factory, new EmitConfig(), context);

        // Assert: one error names the link, nothing of the linked file is read, and the real source is documented
        var error = Assert.Single(context.Errors);
        Assert.StartsWith("Error: did not read", error, StringComparison.Ordinal);
        Assert.Contains("evil.vhd", error, StringComparison.Ordinal);
        Assert.DoesNotContain(context.Errors.Concat(context.Lines), m => m.Contains("secret_marker", StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Writers.Keys, k => k.Contains("secret_marker", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(factory.Writers.Keys, k => k.Contains("good_unit", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Validates that a folder an include pattern names but a later exclusion empties does not allow
    ///     reads: a source that links to a file there is reported and not read.
    /// </summary>
    /// <remarks>
    ///     The linked file is valid VHDL with a distinctive entity name, so a read would show as a page or
    ///     as that name in a message; neither may appear.
    /// </remarks>
    [Fact]
    public void VhdlGenerator_Parse_SourceFileLinkIntoFolderOfExcludedPattern_ReportsErrorWithoutReading()
    {
        // Arrange: outside is named and then excluded, and src holds a link to a file there
        using var scratch = ScratchDirectory.Create("ApiMarkVhdlTests_");
        scratch.WriteText("src/good.vhd", EntityText("good_unit"));
        scratch.WriteText("outside/secret.vhd", EntityText("secret_marker"));
        CreateLink(scratch, LinkKind.SymbolicLinkFile, "src/evil.vhd", "outside/secret.vhd");
        var options = new VhdlGeneratorOptions
        {
            LibraryName = "TestLib",
            WorkingDirectory = scratch.Path,
            Sources = ["src/*.vhd", "outside/*.vhd", "!outside/**"],
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        new VhdlGenerator(options).Parse(context).Emit(factory, new EmitConfig(), context);

        // Assert: one error names the link, nothing of the linked file is read, and the real source is documented
        var error = Assert.Single(context.Errors);
        Assert.StartsWith("Error: did not read", error, StringComparison.Ordinal);
        Assert.Contains("evil.vhd", error, StringComparison.Ordinal);
        Assert.DoesNotContain(context.Errors.Concat(context.Lines), m => m.Contains("secret_marker", StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Writers.Keys, k => k.Contains("secret_marker", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(factory.Writers.Keys, k => k.Contains("good_unit", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Validates that a source file that is a symbolic link to a file below the folder of a selected file
    ///     that is not a link is read, at any depth.
    /// </summary>
    [Fact]
    public void VhdlGenerator_Parse_SourceFileLinkIntoFolderOfSelectedFile_IsRead()
    {
        // Arrange: src/real.vhd makes src readable; src/alias.vhd points at a file deeper in src that the
        // pattern itself does not select
        using var scratch = ScratchDirectory.Create("ApiMarkVhdlTests_");
        scratch.WriteText("src/real.vhd", EntityText("real_unit"));
        scratch.WriteText("src/lib/e.vhd", EntityText("aliased_unit"));
        CreateLink(scratch, LinkKind.SymbolicLinkFile, "src/alias.vhd", "src/lib/e.vhd");
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib", WorkingDirectory = scratch.Path, Sources = ["src/*.vhd"] };
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        new VhdlGenerator(options).Parse(context).Emit(factory, new EmitConfig(), context);

        // Assert: both entities are documented without an error
        Assert.Empty(context.Errors);
        Assert.Contains(factory.Writers.Keys, k => k.Contains("real_unit", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(factory.Writers.Keys, k => k.Contains("aliased_unit", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Validates that a symbolic link to another selected file gives one parse of the file, under the
    ///     name of the file itself.
    /// </summary>
    [Fact]
    public void VhdlGenerator_Parse_SourceFileLinkToSelectedFile_ParsesTargetOnce()
    {
        // Arrange: src/alias.vhd points at src/real.vhd, and both match the pattern
        using var scratch = ScratchDirectory.Create("ApiMarkVhdlTests_");
        scratch.WriteText("src/real.vhd", EntityText("real_unit"));
        CreateLink(scratch, LinkKind.SymbolicLinkFile, "src/alias.vhd", "src/real.vhd");
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib", WorkingDirectory = scratch.Path, Sources = ["src/*.vhd"] };
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        new VhdlGenerator(options).Parse(context).Emit(factory, new EmitConfig(), context);

        // Assert: one parse, of real.vhd, and the entity is documented without an error
        Assert.Single(context.Lines, l => l.StartsWith("Parsing ", StringComparison.Ordinal));
        Assert.Single(
            context.Lines,
            l => l.StartsWith("Parsing ", StringComparison.Ordinal) && l.EndsWith("real.vhd", StringComparison.Ordinal));
        Assert.Empty(context.Errors);
        Assert.Contains(factory.Writers.Keys, k => k.Contains("real_unit", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Validates that when the only selected source is a link there is no folder that may be read, so
    ///     the link is reported, with a hint, and not read.
    /// </summary>
    /// <remarks>
    ///     The linked file is valid VHDL with a distinctive entity name, so a read would show as a page; none
    ///     may appear.
    /// </remarks>
    [Fact]
    public void VhdlGenerator_Parse_OnlySourceIsLink_ReportsErrorWithoutReading()
    {
        // Arrange: src/alias.vhd points at a file deeper in src that the pattern does not select
        using var scratch = ScratchDirectory.Create("ApiMarkVhdlTests_");
        scratch.WriteText("src/lib/e.vhd", EntityText("aliased_unit"));
        CreateLink(scratch, LinkKind.SymbolicLinkFile, "src/alias.vhd", "src/lib/e.vhd");
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib", WorkingDirectory = scratch.Path, Sources = ["src/*.vhd"] };
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        new VhdlGenerator(options).Parse(context).Emit(factory, new EmitConfig(), context);

        // Assert: one error names the link with the hint, nothing is parsed, and the entity is not documented
        var error = Assert.Single(context.Errors);
        Assert.StartsWith("Error: did not read", error, StringComparison.Ordinal);
        Assert.Contains("alias.vhd", error, StringComparison.Ordinal);
        Assert.Contains("selects the file it points to", error, StringComparison.Ordinal);
        Assert.DoesNotContain(context.Lines, l => l.StartsWith("Parsing ", StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Writers.Keys, k => k.Contains("aliased_unit", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Validates that sources in a folder that a pattern names and that is itself a link are read.
    /// </summary>
    [Fact]
    public void VhdlGenerator_Parse_SourceFolderIsLink_ReadsSources()
    {
        // Arrange: ip points at a folder elsewhere that holds a source
        using var scratch = ScratchDirectory.Create("ApiMarkVhdlTests_");
        scratch.WriteText("outside/ip/core.vhd", EntityText("ip_core"));
        CreateLink(scratch, FolderLinkKind, "ip", "outside/ip");
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib", WorkingDirectory = scratch.Path, Sources = ["ip/**/*.vhd"] };
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        new VhdlGenerator(options).Parse(context).Emit(factory, new EmitConfig(), context);

        // Assert: the entity is documented without an error
        Assert.Empty(context.Errors);
        Assert.Contains(factory.Writers.Keys, k => k.Contains("ip_core", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Validates that a link loop below a source folder neither hangs the run nor parses a file twice,
    ///     and that it is reported as a warning rather than an error.
    /// </summary>
    [Fact]
    public void VhdlGenerator_Parse_LinkLoopBelowSourceFolder_ParsesEachFileOnce()
    {
        // Arrange: src/loop points back at src
        using var scratch = ScratchDirectory.Create("ApiMarkVhdlTests_");
        scratch.WriteText("src/a.vhd", EntityText("unit_a"));
        scratch.WriteText("src/sub/b.vhd", EntityText("unit_b"));
        CreateLink(scratch, FolderLinkKind, "src/loop", "src");
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib", WorkingDirectory = scratch.Path, Sources = ["src/**/*.vhd"] };
        var context = new InMemoryContext();

        // Act
        new VhdlGenerator(options).Parse(context);

        // Assert: two files parsed once each, a warning about the link, and no error
        Assert.Equal(2, context.Lines.Count(l => l.StartsWith("Parsing ", StringComparison.Ordinal)));
        Assert.Contains(context.Lines, l => l.StartsWith("Warning:", StringComparison.Ordinal) && l.Contains("loop", StringComparison.Ordinal));
        Assert.Empty(context.Errors);
    }

    /// <summary>
    ///     Validates that a source file with a second hard link elsewhere is read.
    /// </summary>
    [Fact]
    public void VhdlGenerator_Parse_SourceWithSecondHardLink_IsRead()
    {
        // Arrange: src/h.vhd is a second name of a file outside src
        using var scratch = ScratchDirectory.Create("ApiMarkVhdlTests_");
        scratch.WriteText("outside/h.vhd", EntityText("hard_unit"));
        CreateLink(scratch, LinkKind.HardLink, "src/h.vhd", "outside/h.vhd");
        var options = new VhdlGeneratorOptions { LibraryName = "TestLib", WorkingDirectory = scratch.Path, Sources = ["src/*.vhd"] };
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        new VhdlGenerator(options).Parse(context).Emit(factory, new EmitConfig(), context);

        // Assert: the entity is documented without an error
        Assert.Empty(context.Errors);
        Assert.Contains(factory.Writers.Keys, k => k.Contains("hard_unit", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Validates that a source reached through a folder link and through its real folder is parsed and
    ///     documented once.
    /// </summary>
    [Fact]
    public void VhdlGenerator_Parse_SourceReachedThroughLinkAndRealFolder_ParsesItOnce()
    {
        // Arrange: src/a.vhd, and alias pointing at src
        using var scratch = ScratchDirectory.Create("ApiMarkVhdlTests_");
        scratch.WriteText("src/a.vhd", EntityText("unit_a"));
        CreateLink(scratch, FolderLinkKind, "alias", "src");
        var options = new VhdlGeneratorOptions
        {
            LibraryName = "TestLib",
            WorkingDirectory = scratch.Path,
            Sources = ["src/*.vhd", "alias/a.vhd"],
        };
        var factory = new InMemoryMarkdownWriterFactory();
        var context = new InMemoryContext();

        // Act
        new VhdlGenerator(options).Parse(context).Emit(factory, new EmitConfig(), context);

        // Assert: one file parsed, no error, and the entity documented
        Assert.Single(context.Lines, l => l.StartsWith("Parsing ", StringComparison.Ordinal));
        Assert.Empty(context.Errors);
        Assert.Contains(factory.Writers.Keys, k => k.Contains("unit_a", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Validates that a source pattern without wildcards that names a missing file stops the parse with
    ///     <see cref="FileNotFoundException"/> naming it, before any file is parsed.
    /// </summary>
    [Fact]
    public void VhdlGenerator_Parse_MissingNamedSourceFile_ThrowsFileNotFoundException()
    {
        // Arrange: src/good.vhd exists, src/typo.vhd does not
        using var scratch = ScratchDirectory.Create("ApiMarkVhdlTests_");
        scratch.WriteText("src/good.vhd", EntityText("good_unit"));
        var options = new VhdlGeneratorOptions
        {
            LibraryName = "TestLib",
            WorkingDirectory = scratch.Path,
            Sources = ["src/good.vhd", "src/typo.vhd"],
        };
        var context = new InMemoryContext();

        // Act
        var ex = Assert.Throws<FileNotFoundException>(() => new VhdlGenerator(options).Parse(context));

        // Assert: the missing file is named, and no file was parsed or reported
        Assert.Contains("src/typo.vhd", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(context.Lines, l => l.StartsWith("Parsing ", StringComparison.Ordinal));
        Assert.Empty(context.Errors);
    }

    /// <summary>
    ///     Validates that a source pattern without wildcards that names a folder stops the parse with
    ///     <see cref="FileNotFoundException"/> naming it and the pattern that selects its files, before any
    ///     file is parsed.
    /// </summary>
    [Fact]
    public void VhdlGenerator_Parse_NamedSourceFolder_ThrowsFileNotFoundException()
    {
        // Arrange: src/good.vhd and rtl/other.vhd exist; rtl is named without wildcards
        using var scratch = ScratchDirectory.Create("ApiMarkVhdlTests_");
        scratch.WriteText("src/good.vhd", EntityText("good_unit"));
        scratch.WriteText("rtl/other.vhd", EntityText("other_unit"));
        var options = new VhdlGeneratorOptions
        {
            LibraryName = "TestLib",
            WorkingDirectory = scratch.Path,
            Sources = ["src/*.vhd", "rtl"],
        };
        var context = new InMemoryContext();

        // Act
        var ex = Assert.Throws<FileNotFoundException>(() => new VhdlGenerator(options).Parse(context));

        // Assert: the folder and the pattern for its files are named, and no file was parsed or reported
        Assert.Contains("'rtl'", ex.Message, StringComparison.Ordinal);
        Assert.Contains("use 'rtl/**'", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(context.Lines, l => l.StartsWith("Parsing ", StringComparison.Ordinal));
        Assert.Empty(context.Errors);
    }

    /// <summary>The kind of folder link that needs no privilege: a junction on Windows, a symbolic link elsewhere.</summary>
    private static LinkKind FolderLinkKind => OperatingSystem.IsWindows() ? LinkKind.Junction : LinkKind.SymbolicLinkFolder;

    /// <summary>Returns the text of a minimal documented entity.</summary>
    /// <param name="name">The entity name.</param>
    /// <returns>VHDL source text.</returns>
    private static string EntityText(string name) =>
        $"--! @brief The {name} entity.\nENTITY {name} IS\n    PORT (\n        clk : IN BIT --! Clock.\n    );\nEND ENTITY {name};\n";

    /// <summary>
    ///     Creates a link below a scratch folder, skipping the test when this machine cannot create the
    ///     kind (and failing it when the run requires links with <c>FILESCOPE_REQUIRE_LINKS=1</c>).
    /// </summary>
    /// <param name="scratch">The scratch folder.</param>
    /// <param name="kind">The kind of link.</param>
    /// <param name="linkRelative">The link, relative to the scratch folder.</param>
    /// <param name="targetRelative">The target, relative to the scratch folder.</param>
    private static void CreateLink(ScratchDirectory scratch, LinkKind kind, string linkRelative, string targetRelative)
    {
        try
        {
            scratch.RequireLink(kind);
        }
        catch (LinkUnavailableException ex)
        {
            Assert.Skip(ex.Message);
        }

        Assert.True(scratch.TryCreateLink(kind, linkRelative, targetRelative, out _, out var reason), reason);
    }
}
