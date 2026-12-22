using System.Xml.Linq;
using ApiMark.DotNet;
using Mono.Cecil;
using Xunit;

namespace ApiMark.DotNet.Tests;

/// <summary>Unit tests for <see cref="XmlDocReader"/>.</summary>
public class XmlDocReaderTests
{
    /// <summary>Validates that bold and italic XML elements render as Markdown emphasis.</summary>
    [Fact]
    public void XmlDocReader_GetSummary_EmphasisElements_RendersMarkdownEmphasis()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>Is <b>bold </b>, <strong>strong</strong>, <i>italic</i> and <em>em</em>; <b><strong>nested</strong></b> and <b>  </b>x.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Equal("Is **bold** , **strong**, *italic* and *em*; **nested** and x.", reader.GetSummary("T:Foo.Bar"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that nested different-family emphasis preserves both styles.</summary>
    [Fact]
    public void XmlDocReader_GetSummary_NestedMixedEmphasis_PreservesBothStyles()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>A <b><i>x</i></b> and <i><b>y</b></i>.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Equal("A ***x*** and ***y***.", reader.GetSummary("T:Foo.Bar"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Writes a minimal XML doc file containing remarks <c>&lt;code&gt;</c> blocks and checks fence languages.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_CodeBlockLanguage_HonorsHintAndDefaults()
    {
        // Arrange: lang attribute, language alias, invalid hint, and no hint
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>
                <code lang="xml">
                &lt;a/&gt;
                &lt;b/&gt;
                </code>
                <code language="python">
                x = 1
                y = 2
                </code>
                <code lang="bad lang!">
                p
                q
                </code>
                <code>
                m
                n
                </code>
              </remarks>
            </member>
            """);
        try
        {
            // Act
            var remarks = new XmlDocReader(path).GetRemarks("T:Foo.Bar");

            // Assert
            Assert.NotNull(remarks);
            Assert.Contains("```xml\n<a/>", remarks);
            Assert.Contains("```python\nx = 1", remarks);
            Assert.Contains("```csharp\np\nq", remarks);
            Assert.Contains("```csharp\nm\nn", remarks);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Writes a minimal XML doc file containing <paramref name="membersXml"/> and returns the
    ///     path so the caller can clean it up after use.
    /// </summary>
    /// <param name="membersXml">Raw XML to embed inside the &lt;members&gt; element.</param>
    /// <returns>Path to the temporary XML documentation file.</returns>
    private static string WriteXmlDoc(string membersXml)
    {
        var path = Path.GetTempFileName();
        var xml = $"""
            <?xml version="1.0"?>
            <doc>
              <assembly><name>TestAssembly</name></assembly>
              <members>
                {membersXml}
              </members>
            </doc>
            """;
        File.WriteAllText(path, xml);
        return path;
    }

    /// <summary>Validates that constructing an <see cref="XmlDocReader"/> with a missing file throws <see cref="FileNotFoundException"/>.</summary>
    [Fact]
    public void XmlDocReader_Constructor_FileDoesNotExist_ThrowsFileNotFoundException()
    {
        // Arrange / Act / Assert
        Assert.Throws<FileNotFoundException>(() => new XmlDocReader("/nonexistent/path.xml"));
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetSummary"/> returns trimmed summary text for a known member.</summary>
    [Fact]
    public void XmlDocReader_GetSummary_MemberPresent_ReturnsTrimmedText()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>  A bar class.  </summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Equal("A bar class.", reader.GetSummary("T:Foo.Bar"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetSummary"/> preserves inline symbol references and language keywords.</summary>
    [Fact]
    public void XmlDocReader_GetSummary_WithInlineReferences_PreservesReferencedNames()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.IsPassed(Foo.SampleStatus)">
              <summary>Returns <see langword="true"/> when <paramref name="status"/> is <see cref="F:Foo.SampleStatus.Active"/> or <see cref="F:Foo.SampleStatus.Pending"/>.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Equal(
                "Returns `true` when `status` is `SampleStatus.Active` or `SampleStatus.Pending`.",
                reader.GetSummary("M:Foo.Bar.IsPassed(Foo.SampleStatus)"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetSummary"/> returns null for a member not in the XML doc file.</summary>
    [Fact]
    public void XmlDocReader_GetSummary_MemberAbsent_ReturnsNull()
    {
        // Arrange
        var path = WriteXmlDoc(string.Empty);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Null(reader.GetSummary("T:Missing.Type"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetRemarks"/> returns trimmed remarks text for a known member.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_MemberPresent_ReturnsTrimmedText()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Compute">
              <summary>Summary.</summary>
              <remarks>  Some remarks.  </remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Equal("Some remarks.", reader.GetRemarks("M:Foo.Bar.Compute"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetExceptions"/> returns all documented exception cref values.</summary>
    [Fact]
    public void XmlDocReader_GetExceptions_MemberWithExceptions_ReturnsCrefValues()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Open(System.String)">
              <exception cref="T:System.InvalidOperationException">Already open.</exception>
              <exception cref="T:System.ArgumentNullException">host is null.</exception>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var exs = reader.GetExceptions("M:Foo.Bar.Open(System.String)");

            // Assert
            Assert.Equal(2, exs.Count);
            Assert.Contains("T:System.InvalidOperationException", exs);
            Assert.Contains("T:System.ArgumentNullException", exs);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetParams"/> returns parameter names and descriptions in order.</summary>
    [Fact]
    public void XmlDocReader_GetParams_MemberWithParams_ReturnsNamesAndDescriptions()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Go(System.String,System.Int32)">
              <param name="host">The host.</param>
              <param name="port">The port.</param>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var ps = reader.GetParams("M:Foo.Bar.Go(System.String,System.Int32)");

            // Assert
            Assert.Equal(2, ps.Count);
            Assert.Equal("host", ps[0].Name);
            Assert.Equal("The host.", ps[0].Description);
            Assert.Equal("port", ps[1].Name);
            Assert.Equal("The port.", ps[1].Description);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetParams"/> renders a multi-line
    ///     <c>&lt;code&gt;</c> element inside a <c>&lt;param&gt;</c> description as a flattened
    ///     single-line inline code span, not a fenced Markdown code block — every caller writes
    ///     this description into a raw pipe-delimited table row, where an embedded literal newline
    ///     would corrupt the table (inject extra rows).
    /// </summary>
    [Fact]
    public void XmlDocReader_GetParams_DescriptionWithMultiLineCodeAndBr_FlattensToSingleLineNoEmbeddedNewline()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Go(System.String)">
              <param name="host">Before.<br/><code>
            line one
            line two
            </code>After.</param>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var ps = reader.GetParams("M:Foo.Bar.Go(System.String)");

            // Assert: no embedded newline anywhere in the description, and it is still backtick-wrapped
            Assert.Single(ps);
            Assert.NotNull(ps[0].Description);
            Assert.DoesNotContain('\n', ps[0].Description!);
            Assert.Equal("Before. `line one line two`After.", ps[0].Description);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetParams"/> preserves significant internal
    ///     whitespace (multiple consecutive spaces and a tab) inside an inline <c>&lt;code&gt;</c>
    ///     span within a <c>&lt;param&gt;</c> description, proving the placeholder-token mechanism
    ///     also shields single-line/table-cell rendering, not just the fenced-block path.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetParams_DescriptionWithInlineCodeContainingInternalWhitespace_PreservesExactWhitespace()
    {
        // Arrange: CollapseWhitespace would otherwise reduce "a  b\tc" to "a b c"
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Go(System.String)">
              <param name="host"><code>a  b	c</code></param>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var ps = reader.GetParams("M:Foo.Bar.Go(System.String)");

            // Assert
            Assert.Single(ps);
            Assert.Equal("`a  b\tc`", ps[0].Description);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetReturns"/> returns trimmed returns text for a known member.</summary>
    [Fact]
    public void XmlDocReader_GetReturns_MemberWithReturns_ReturnsTrimmedText()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Compute">
              <returns>  The result.  </returns>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Equal("The result.", reader.GetReturns("M:Foo.Bar.Compute"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetExample"/> returns trimmed example text for a known member.</summary>
    [Fact]
    public void XmlDocReader_GetExample_MemberWithExample_ReturnsTrimmedText()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>  var x = new Bar();  </example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Equal("var x = new Bar();", reader.GetExample("M:Foo.Bar.Sample"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetExample"/> returns <c>null</c> when the example element contains only whitespace.</summary>
    [Fact]
    public void XmlDocReader_GetExample_WhitespaceOnly_ReturnsNull()
    {
        // Arrange: create a member whose <example> element holds only whitespace
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>   </example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert: whitespace-only content must collapse to null, not an empty string
            Assert.Null(reader.GetExample("M:Foo.Bar.Sample"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExampleParts"/> returns the whole text as a single
    ///     code part when the example has no <c>&lt;code&gt;</c> child element.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_NoCodeElement_ReturnsWholeTextAsProsePart()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>var x = new Bar();</example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Sample");

            // Assert: single part, treated as prose (text-only examples are never fenced)
            Assert.Single(parts);
            Assert.False(parts[0].IsCode);
            Assert.Equal("var x = new Bar();", parts[0].Content);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that the <c>lang</c> attribute on <c>&lt;code&gt;</c> selects the fence language, with a sanitized csharp fallback.</summary>
    [Fact]
    public void XmlDocReader_GetExampleBlocks_LangAttribute_SelectsLanguageWithFallback()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example><code lang="xml">&lt;a /&gt;</code><code lang="c++">int x;</code><code lang="bad lang!">y</code><code lang="">z</code><code>w</code></example>
            </member>
            """);
        try
        {
            // Act
            var blocks = new XmlDocReader(path).GetExampleBlocks("M:Foo.Bar.Sample");

            // Assert
            Assert.Equal(["xml", "c++", "csharp", "csharp", "csharp"], blocks.Select(b => b.Language).ToArray());
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <c>GetExampleBlocks</c> returns content and code flags together with the language, and trims padded <c>lang</c> values.</summary>
    [Fact]
    public void XmlDocReader_GetExampleBlocks_PaddedLang_TrimmedAndContentPreserved()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example><code lang=" xml ">&lt;a /&gt;</code></example>
            </member>
            """);
        try
        {
            // Act
            var blocks = new XmlDocReader(path).GetExampleBlocks("M:Foo.Bar.Sample");

            // Assert
            var block = Assert.Single(blocks);
            Assert.True(block.IsCode);
            Assert.Equal("<a />", block.Content);
            Assert.Equal("xml", block.Language);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that an example without a <c>&lt;code&gt;</c> child is one prose block, never a csharp fence.</summary>
    [Fact]
    public void XmlDocReader_GetExampleBlocks_NoCodeChild_SingleProseBlock()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>var x = 1;</example>
            </member>
            """);
        try
        {
            // Act
            var blocks = new XmlDocReader(path).GetExampleBlocks("M:Foo.Bar.Sample");

            // Assert
            var block = Assert.Single(blocks);
            Assert.False(block.IsCode);
            Assert.Equal("var x = 1;", block.Content);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that a <c>&lt;code lang&gt;</c> nested in a <c>&lt;para&gt;</c> is honored and prose parts carry an empty language.</summary>
    [Fact]
    public void XmlDocReader_GetExampleBlocks_CodeInsidePara_HonorsLangAndProseHasEmptyLanguage()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example><code>first</code><para>Intro text<code lang="xml">&lt;a /&gt;</code></para><para>Tail text</para></example>
            </member>
            """);
        try
        {
            // Act
            var blocks = new XmlDocReader(path).GetExampleBlocks("M:Foo.Bar.Sample");

            // Assert
            Assert.Equal(
                [(true, "first", "csharp"), (false, "Intro text", string.Empty), (true, "<a />", "xml"), (false, "Tail text", string.Empty)],
                blocks.ToArray());
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that a <c>&lt;code lang&gt;</c> nested in a <c>&lt;para&gt;</c> is honored when the example has no direct <c>&lt;code&gt;</c> child.</summary>
    [Fact]
    public void XmlDocReader_GetExampleBlocks_OnlyCodeInsidePara_HonorsLangAndKeepsProseOrdinary()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example><para>Intro text<code lang="xml">&lt;a /&gt;</code></para></example>
            </member>
            """);
        try
        {
            // Act
            var blocks = new XmlDocReader(path).GetExampleBlocks("M:Foo.Bar.Sample");

            // Assert
            Assert.Equal(
                [(false, "Intro text", string.Empty), (true, "<a />", "xml")],
                blocks.ToArray());
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that a <c>&lt;code lang&gt;</c> nested two <c>&lt;para&gt;</c> levels deep is honored.</summary>
    [Fact]
    public void XmlDocReader_GetExampleBlocks_CodeInsideNestedPara_HonorsLang()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example><para><para>Intro text<code lang="xml">&lt;a /&gt;</code></para></para></example>
            </member>
            """);
        try
        {
            // Act
            var blocks = new XmlDocReader(path).GetExampleBlocks("M:Foo.Bar.Sample");

            // Assert
            Assert.Equal(
                [(false, "Intro text", string.Empty), (true, "<a />", "xml")],
                blocks.ToArray());
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that the two-part <c>GetExampleParts</c> projection drops the language.</summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_WithLang_ProjectsWithoutLanguage()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>Text<code lang="xml">x</code></example>
            </member>
            """);
        try
        {
            // Act
            var parts = new XmlDocReader(path).GetExampleParts("M:Foo.Bar.Sample");

            // Assert
            Assert.Equal([(false, "Text"), (true, "x")], parts.ToArray());
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExampleParts"/> separates prose text nodes from
    ///     <c>&lt;code&gt;</c> child elements when both are present.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_WithCodeElement_SeparatesProseFromCode()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>Use this method like so:<code>var x = new Bar();
            x.Run();</code></example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Sample");

            // Assert: prose part followed by code part
            Assert.Equal(2, parts.Count);
            Assert.False(parts[0].IsCode);
            Assert.Equal("Use this method like so:", parts[0].Content);
            Assert.True(parts[1].IsCode);
            Assert.Equal("var x = new Bar();\nx.Run();", parts[1].Content);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExampleParts"/> returns an empty list when
    ///     the member identifier is not present in the XML doc file.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_MemberAbsent_ReturnsEmpty()
    {
        // Arrange
        var path = WriteXmlDoc(string.Empty);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Missing.Type.Method");

            // Assert
            Assert.Empty(parts);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetExceptionDetails"/> returns formatted type names and descriptions.</summary>
    [Fact]
    public void XmlDocReader_GetExceptionDetails_MemberWithExceptions_ReturnsFormattedTypesAndDescriptions()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Open(System.String)">
              <exception cref="T:System.InvalidOperationException">Already open.</exception>
              <exception cref="T:System.ArgumentNullException">host is null.</exception>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var details = reader.GetExceptionDetails("M:Foo.Bar.Open(System.String)");

            // Assert
            Assert.Equal(2, details.Count);
            Assert.Equal("InvalidOperationException", details[0].Type);
            Assert.Equal("Already open.", details[0].Description);
            Assert.Equal("ArgumentNullException", details[1].Type);
            Assert.Equal("host is null.", details[1].Description);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExceptionDetails"/> renders a multi-line
    ///     <c>&lt;code&gt;</c> element inside an <c>&lt;exception&gt;</c> description as a
    ///     flattened single-line inline code span, not a fenced Markdown code block — every
    ///     caller writes this description into a raw pipe-delimited table row, where an embedded
    ///     literal newline would corrupt the table (inject extra rows).
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExceptionDetails_DescriptionWithMultiLineCode_FlattensToSingleLineNoEmbeddedNewline()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Open(System.String)">
              <exception cref="T:System.InvalidOperationException">Thrown when:<br/><code>
            line one
            line two
            </code></exception>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var details = reader.GetExceptionDetails("M:Foo.Bar.Open(System.String)");

            // Assert: no embedded newline anywhere in the description
            Assert.Single(details);
            Assert.NotNull(details[0].Description);
            Assert.DoesNotContain('\n', details[0].Description!);
            Assert.Equal("Thrown when: `line one line two`", details[0].Description);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetRemarks"/> returns null when the member is absent.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_MemberAbsent_ReturnsNull()
    {
        // Arrange
        var path = WriteXmlDoc(string.Empty);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Null(reader.GetRemarks("T:Missing.Type"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetReturns"/> returns null when the member is absent.</summary>
    [Fact]
    public void XmlDocReader_GetReturns_MemberAbsent_ReturnsNull()
    {
        // Arrange
        var path = WriteXmlDoc(string.Empty);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Null(reader.GetReturns("T:Missing.Type"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetExample"/> returns null when the member is absent.</summary>
    [Fact]
    public void XmlDocReader_GetExample_MemberAbsent_ReturnsNull()
    {
        // Arrange
        var path = WriteXmlDoc(string.Empty);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Null(reader.GetExample("T:Missing.Type"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> follows a <c>cref</c> inheritdoc reference
    ///     and returns the summary from the referenced target member.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_InheritDocWithCref_ReturnsSummaryFromTarget()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.MyClass.MyMethod">
                <inheritdoc cref="M:MyNamespace.BaseClass.BaseMethod" />
            </member>
            <member name="M:MyNamespace.BaseClass.BaseMethod">
                <summary>Base summary text.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("M:MyNamespace.MyClass.MyMethod");

            // Assert
            Assert.Equal("Base summary text.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetRemarks"/> follows a <c>cref</c> inheritdoc reference
    ///     and returns the remarks from the referenced target member.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetRemarks_InheritDocWithCref_ReturnsRemarksFromTarget()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.MyClass.MyMethod">
                <inheritdoc cref="M:MyNamespace.BaseClass.BaseMethod" />
            </member>
            <member name="M:MyNamespace.BaseClass.BaseMethod">
                <remarks>Base remarks text.</remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("M:MyNamespace.MyClass.MyMethod");

            // Assert
            Assert.Equal("Base remarks text.", remarks);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetParams"/> follows a <c>cref</c> inheritdoc reference
    ///     and returns parameters from the referenced target member.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetParams_InheritDocWithCref_ReturnsParamsFromTarget()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.MyClass.MyMethod(System.String)">
                <inheritdoc cref="M:MyNamespace.BaseClass.BaseMethod(System.String)" />
            </member>
            <member name="M:MyNamespace.BaseClass.BaseMethod(System.String)">
                <param name="input">The input value.</param>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parameters = reader.GetParams("M:MyNamespace.MyClass.MyMethod(System.String)");

            // Assert
            Assert.Single(parameters);
            Assert.Equal("input", parameters[0].Name);
            Assert.Equal("The input value.", parameters[0].Description);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetReturns"/> follows a <c>cref</c> inheritdoc reference
    ///     and returns the returns text from the referenced target member.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetReturns_InheritDocWithCref_ReturnsReturnsFromTarget()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.MyClass.MyMethod">
                <inheritdoc cref="M:MyNamespace.BaseClass.BaseMethod" />
            </member>
            <member name="M:MyNamespace.BaseClass.BaseMethod">
                <returns>The computed result.</returns>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var returns = reader.GetReturns("M:MyNamespace.MyClass.MyMethod");

            // Assert
            Assert.Equal("The computed result.", returns);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> returns <c>null</c> when the
    ///     <c>cref</c> target referenced by <c>&lt;inheritdoc /&gt;</c> does not exist in the XML doc file.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_InheritDocWithCref_MissingTarget_ReturnsNull()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.MyClass.MyMethod">
                <inheritdoc cref="M:MyNamespace.BaseClass.MissingMethod" />
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("M:MyNamespace.MyClass.MyMethod");

            // Assert: missing cref target must degrade gracefully to null
            Assert.Null(summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> returns <c>null</c> rather than
    ///     throwing when a cyclic <c>&lt;inheritdoc cref="..." /&gt;</c> chain is encountered.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_InheritDocWithCref_CyclicReference_ReturnsNull()
    {
        // Arrange: A -> B -> A forms a cycle
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.A.Method">
                <inheritdoc cref="M:MyNamespace.B.Method" />
            </member>
            <member name="M:MyNamespace.B.Method">
                <inheritdoc cref="M:MyNamespace.A.Method" />
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("M:MyNamespace.A.Method");

            // Assert: cycle must degrade gracefully to null without throwing
            Assert.Null(summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> applies the <c>path</c> XPath
    ///     filter from <c>&lt;inheritdoc /&gt;</c> and returns only the matching section.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_InheritDocWithPath_ReturnsFilteredSummary()
    {
        // Arrange: cref points to a member with both summary and remarks; path selects only summary
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.MyClass.MyMethod">
                <inheritdoc cref="M:MyNamespace.BaseClass.BaseMethod" path="//summary" />
            </member>
            <member name="M:MyNamespace.BaseClass.BaseMethod">
                <summary>Filtered summary text.</summary>
                <remarks>These remarks must not appear.</remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("M:MyNamespace.MyClass.MyMethod");

            // Assert: path filter must select only the summary element
            Assert.Equal("Filtered summary text.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> returns <c>null</c> when the
    ///     <c>path</c> XPath expression does not match any node in the resolved source member.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_InheritDocWithPath_NonMatchingPath_ReturnsNull()
    {
        // Arrange: source has summary, but path expression selects a non-existent element
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.MyClass.MyMethod">
                <inheritdoc cref="M:MyNamespace.BaseClass.BaseMethod" path="//nonexistent" />
            </member>
            <member name="M:MyNamespace.BaseClass.BaseMethod">
                <summary>A summary.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("M:MyNamespace.MyClass.MyMethod");

            // Assert: non-matching path must degrade gracefully to null
            Assert.Null(summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> resolves an explicit <c>cref</c>
    ///     target and applies a <c>path</c> filter to return only the matching section.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_InheritDocWithCrefAndPath_ReturnsFilteredSummaryFromTarget()
    {
        // Arrange: cref selects an explicit target; path restricts to the summary element only
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.MyClass.MyMethod">
                <inheritdoc cref="M:MyNamespace.OtherClass.OtherMethod" path="//summary" />
            </member>
            <member name="M:MyNamespace.OtherClass.OtherMethod">
                <summary>Other summary text.</summary>
                <remarks>Other remarks text.</remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("M:MyNamespace.MyClass.MyMethod");

            // Assert: cref + path must select only the summary from the named target
            Assert.Equal("Other summary text.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> resolves a bare
    ///     <c>&lt;inheritdoc /&gt;</c> (no cref) using an injected inheritance chain and returns
    ///     the summary from the base member.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_InheritDocBare_WithChain_ReturnsSummaryFromBase()
    {
        // Arrange: XML doc has bare inheritdoc; chain maps derived -> base
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.MyClass.MyMethod">
                <inheritdoc />
            </member>
            <member name="M:MyNamespace.BaseClass.BaseMethod">
                <summary>Base summary text.</summary>
            </member>
            """);
        var chain = new Dictionary<string, IReadOnlyList<string>>
        {
            ["M:MyNamespace.MyClass.MyMethod"] = new List<string> { "M:MyNamespace.BaseClass.BaseMethod" },
        };
        try
        {
            // Act
            var reader = new XmlDocReader(path, chain);
            var summary = reader.GetSummary("M:MyNamespace.MyClass.MyMethod");

            // Assert: bare inheritdoc must follow the chain to the base member
            Assert.Equal("Base summary text.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> returns <c>null</c> for a bare
    ///     <c>&lt;inheritdoc /&gt;</c> when no inheritance chain is provided.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_InheritDocBare_NoChain_ReturnsNull()
    {
        // Arrange: bare inheritdoc with no chain injected
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.MyClass.MyMethod">
                <inheritdoc />
            </member>
            """);
        try
        {
            // Act: construct without an inheritance chain
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("M:MyNamespace.MyClass.MyMethod");

            // Assert: without a chain, bare inheritdoc must degrade gracefully to null
            Assert.Null(summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> returns <c>null</c> for a bare
    ///     <c>&lt;inheritdoc /&gt;</c> when the chain entry's target member is absent from the XML doc file.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_InheritDocBare_ChainMemberAbsent_ReturnsNull()
    {
        // Arrange: chain points to a member not present in the XML doc file
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.MyClass.MyMethod">
                <inheritdoc />
            </member>
            """);
        var chain = new Dictionary<string, IReadOnlyList<string>>
        {
            ["M:MyNamespace.MyClass.MyMethod"] = new List<string> { "M:MyNamespace.BaseClass.MissingMethod" },
        };
        try
        {
            // Act
            var reader = new XmlDocReader(path, chain);
            var summary = reader.GetSummary("M:MyNamespace.MyClass.MyMethod");

            // Assert: absent chain target must degrade gracefully to null
            Assert.Null(summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> resolves a multi-hop
    ///     <c>&lt;inheritdoc cref="..." /&gt;</c> chain transitively (A inherits from B, B inherits from C).
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_InheritDocChained_ResolvesTransitively()
    {
        // Arrange: A -> B via cref, B -> C via cref; summary is on C
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.A.Method">
                <inheritdoc cref="M:MyNamespace.B.Method" />
            </member>
            <member name="M:MyNamespace.B.Method">
                <inheritdoc cref="M:MyNamespace.C.Method" />
            </member>
            <member name="M:MyNamespace.C.Method">
                <summary>Transitive summary text.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("M:MyNamespace.A.Method");

            // Assert: multi-hop chain must resolve transitively
            Assert.Equal("Transitive summary text.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExceptions"/> follows a <c>cref</c>
    ///     inheritdoc reference and returns exceptions from the referenced target member.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExceptions_InheritDocWithCref_ReturnsExceptionsFromTarget()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:TestClass.Method">
                <inheritdoc cref="M:TargetClass.Method" />
            </member>
            <member name="M:TargetClass.Method">
                <exception cref="T:System.ArgumentNullException">Null arg</exception>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var exceptions = reader.GetExceptions("M:TestClass.Method");

            // Assert: exceptions must be inherited from the cref target
            Assert.Single(exceptions);
            Assert.Contains("T:System.ArgumentNullException", exceptions);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExceptionDetails"/> follows a <c>cref</c>
    ///     inheritdoc reference and returns exception details from the referenced target member.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExceptionDetails_InheritDocWithCref_ReturnsExceptionDetailsFromTarget()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:TestClass.Method">
                <inheritdoc cref="M:TargetClass.Method" />
            </member>
            <member name="M:TargetClass.Method">
                <exception cref="T:System.ArgumentNullException">Null arg</exception>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var details = reader.GetExceptionDetails("M:TestClass.Method");

            // Assert: exception details must be inherited from the cref target
            Assert.Single(details);
            Assert.Equal("ArgumentNullException", details[0].Type);
            Assert.Equal("Null arg", details[0].Description);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExample"/> follows a <c>cref</c>
    ///     inheritdoc reference and returns the example from the referenced target member.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExample_InheritDocWithCref_ReturnsExampleFromTarget()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:TestClass.Method">
                <inheritdoc cref="M:TargetClass.Method" />
            </member>
            <member name="M:TargetClass.Method">
                <example>Example text</example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var example = reader.GetExample("M:TestClass.Method");

            // Assert: example must be inherited from the cref target
            Assert.Equal("Example text", example);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExampleParts"/> follows a <c>cref</c>
    ///     inheritdoc reference and returns example parts from the referenced target member.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_InheritDocWithCref_ReturnsExamplePartsFromTarget()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:TestClass.Method">
                <inheritdoc cref="M:TargetClass.Method" />
            </member>
            <member name="M:TargetClass.Method">
                <example>Example text</example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:TestClass.Method");

            // Assert: example parts must be inherited from the cref target
            Assert.Single(parts);
            Assert.False(parts[0].IsCode);
            Assert.Equal("Example text", parts[0].Content);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExampleParts"/> renders a <c>&lt;see cref="..." /&gt;</c>
    ///     inline reference in prose correctly — the referenced name must appear in the prose part
    ///     and must not be silently dropped.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_WithSeeCref_RendersInlineReferenceInProsePart()
    {
        // Arrange: example prose contains a self-closing <see cref> element followed by a code block
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>Call <see cref="M:Foo.Bar.Run(System.Int32)" /> to run:<code>bar.Run(1);</code></example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Sample");

            // Assert: prose part must contain the formatted cref text, not be empty or dropped
            Assert.Equal(2, parts.Count);
            Assert.False(parts[0].IsCode);
            Assert.Contains("`Bar.Run(int)`", parts[0].Content);
            Assert.True(parts[1].IsCode);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExampleParts"/> accumulates surrounding text
    ///     and inline elements into a single coherent prose part rather than emitting each node
    ///     as a separate, disconnected fragment.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_WithMixedInlineElements_ProseAccumulatedAsOnePart()
    {
        // Arrange: prose run spans two text nodes with a <see cref> element between them,
        // followed by a code block — without accumulation the prose would be split into
        // three separate parts ("prefer ", "RegisterService", " which registers...")
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>prefer <see cref="M:Foo.Bar.RegisterService(System.Type)" /> which registers automatically.<code>bar.RegisterService(typeof(MyService));</code></example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Sample");

            // Assert: exactly two parts — one prose part and one code part
            Assert.Equal(2, parts.Count);
            Assert.False(parts[0].IsCode);

            // The prose part must include the text before the reference, the formatted
            // cref name, and the text after — all in one coherent string
            Assert.Contains("prefer", parts[0].Content);
            Assert.Contains("`Bar.RegisterService(Type)`", parts[0].Content);
            Assert.Contains("which registers automatically.", parts[0].Content);

            Assert.True(parts[1].IsCode);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExampleParts"/> renders <c>&lt;c&gt;</c>
    ///     inline code elements as backtick-wrapped text in the prose part.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_WithInlineCode_BackticksApplied()
    {
        // Arrange: example prose contains a <c> inline code element
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>Use <c>IHostedService</c> for background work.<code>services.AddHostedService&lt;MyService&gt;();</code></example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Sample");

            // Assert: prose part must render <c> as backtick-wrapped inline code
            Assert.Equal(2, parts.Count);
            Assert.False(parts[0].IsCode);
            Assert.Contains("`IHostedService`", parts[0].Content);
            Assert.True(parts[1].IsCode);
        }
        finally
        {
            File.Delete(path);
        }
    }


    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExampleParts"/> produces a valid CommonMark
    ///     code span when the <c>&lt;c&gt;</c> content contains a single backtick (e.g. generic
    ///     arity notation <c>TypeName`1</c>). The fence must use double backticks so the lone
    ///     backtick inside cannot close the span prematurely.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_WithInlineCodeContainingSingleBacktick_UsesTwoBacktickFence()
    {
        // Arrange: <c> content contains one backtick (generic arity notation TypeName`1)
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>Use <c>TypeName`1</c> here.<code>var x = new TypeName&lt;int&gt;();</code></example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Sample");

            // Assert: prose uses a double-backtick fence so the internal backtick cannot end the span
            Assert.Equal(2, parts.Count);
            Assert.False(parts[0].IsCode);
            Assert.Contains("``TypeName`1``", parts[0].Content);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExampleParts"/> produces a valid CommonMark
    ///     code span when the <c>&lt;c&gt;</c> content contains two consecutive backticks. The fence
    ///     must use three backticks so neither the single nor the double run inside can close it.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_WithInlineCodeContainingDoubleBacktick_UsesThreeBacktickFence()
    {
        // Arrange: <c> content contains two consecutive backticks
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>Use <c>a``b</c> here.<code>foo();</code></example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Sample");

            // Assert: fence must be three backticks — longer than the double run inside
            Assert.Equal(2, parts.Count);
            Assert.False(parts[0].IsCode);
            Assert.Contains("```a``b```", parts[0].Content);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExampleParts"/> adds padding spaces when the
    ///     <c>&lt;c&gt;</c> content starts with a backtick, so Markdown parsers do not mistake the
    ///     leading backtick for part of the fence delimiter (CommonMark §6.1).
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_WithInlineCodeStartingWithBacktick_AddsPaddingSpaces()
    {
        // Arrange: <c> content begins with a backtick
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>Use <c>`leading</c> here.<code>foo();</code></example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Sample");

            // Assert: content is padded with spaces inside the fence (CommonMark §6.1 padding rule)
            Assert.Equal(2, parts.Count);
            Assert.False(parts[0].IsCode);
            Assert.Contains("`` `leading ``", parts[0].Content);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExampleParts"/> adds padding spaces when the
    ///     <c>&lt;c&gt;</c> content ends with a backtick, so Markdown parsers do not mistake the
    ///     trailing backtick for part of the fence delimiter (CommonMark §6.1).
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_WithInlineCodeEndingWithBacktick_AddsPaddingSpaces()
    {
        // Arrange: <c> content ends with a backtick
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>Use <c>trailing`</c> here.<code>foo();</code></example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Sample");

            // Assert: content is padded with spaces inside the fence (CommonMark §6.1 padding rule)
            Assert.Equal(2, parts.Count);
            Assert.False(parts[0].IsCode);
            Assert.Contains("`` trailing` ``", parts[0].Content);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExampleParts"/> emits nothing for an empty or
    ///     whitespace-only <c>&lt;c&gt;</c> element, rather than rendering stray <c>``</c> backtick pairs.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_WithEmptyInlineCode_EmitsNoBackticks()
    {
        // Arrange: example prose contains an empty <c> element followed by a code block
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>Use <c></c> carefully.<code>bar.Sample();</code></example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Sample");

            // Assert: prose must not contain stray backtick pairs from the empty <c> element
            Assert.Equal(2, parts.Count);
            Assert.False(parts[0].IsCode);
            Assert.DoesNotContain("``", parts[0].Content);
        }
        finally
        {
            File.Delete(path);
        }
    }


    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExampleParts"/> renders a <c>&lt;see langword="..." /&gt;</c>
    ///     element as its keyword text within a prose part, rather than dropping it.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_WithSeeLangword_RendersKeywordInProsePart()
    {
        // Arrange: example prose contains a <see langword> element followed by a code block
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>Returns <see langword="null" /> when not found.<code>var x = bar.Find();</code></example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Sample");

            // Assert: prose part must contain the langword text, not drop it
            Assert.Equal(2, parts.Count);
            Assert.False(parts[0].IsCode);
            Assert.Contains("null", parts[0].Content);
            Assert.True(parts[1].IsCode);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExampleParts"/> renders a <c>&lt;paramref name="..." /&gt;</c>
    ///     element as its parameter name within a prose part, rather than dropping it.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_WithParamref_RendersParameterNameInProsePart()
    {
        // Arrange: example prose contains a <paramref> element followed by a code block
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>Pass <paramref name="timeout" /> in milliseconds.<code>bar.Sample(5000);</code></example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Sample");

            // Assert: prose part must contain the parameter name, not drop it
            Assert.Equal(2, parts.Count);
            Assert.False(parts[0].IsCode);
            Assert.Contains("timeout", parts[0].Content);
            Assert.True(parts[1].IsCode);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Regression test for the branch-local visited-set fix: verifies that when a bare
    ///     <c>&lt;inheritdoc /&gt;</c> has multiple chain candidates, a failed traversal
    ///     of the first candidate does not poison the visited set seen by the second candidate.
    ///     <para>
    ///         Setup: <c>A.Method</c> has a bare inheritdoc with chain <c>[B.Method, C.Method]</c>.
    ///         <c>B.Method</c> has <c>&lt;inheritdoc cref="M:C.Method" path="//remarks" /&gt;</c>
    ///         — it visits <c>C.Method</c> via the explicit cref, but the <c>path</c> filter
    ///         returns nothing because <c>C.Method</c> has no <c>&lt;remarks&gt;</c> element,
    ///         so candidate 1 (B) fails.  <c>C.Method</c> has only a <c>&lt;summary&gt;</c>.
    ///         Candidate 2 (C) must then resolve independently and return C's summary.
    ///     </para>
    ///     <para>
    ///         Without the branch-local fix a shared visited set would contain <c>C.Method</c>
    ///         after B's failed traversal, causing A's attempt to try C directly to be blocked
    ///         by the cycle guard and returning <c>null</c> instead of the summary.
    ///     </para>
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_InheritDocBare_MultipleChainCandidates_SecondCandidateNotBlockedByFirstsVisited()
    {
        // Arrange: A bare inheritdoc, chain [B, C]; B crefs to C with a path filter that
        // selects //remarks — C has no remarks, so B's candidate fails after visiting C.
        // A's second candidate C must still succeed independently via a fresh branch copy.
        var path = WriteXmlDoc("""
            <member name="M:A.Method">
                <inheritdoc />
            </member>
            <member name="M:B.Method">
                <inheritdoc cref="M:C.Method" path="//remarks" />
            </member>
            <member name="M:C.Method">
                <summary>C direct summary.</summary>
            </member>
            """);
        var chain = new Dictionary<string, IReadOnlyList<string>>
        {
            ["M:A.Method"] = new List<string> { "M:B.Method", "M:C.Method" },
        };
        try
        {
            // Act: candidate 1 (B) visits C but fails (no remarks); candidate 2 (C) must succeed
            var reader = new XmlDocReader(path, chain);
            var summary = reader.GetSummary("M:A.Method");

            // Assert: without the branch-local fix C would be blocked by B's visited traversal
            // and summary would be null; with the fix each candidate gets its own visited copy
            // so A's second candidate C resolves independently and returns C's summary
            Assert.Equal("C direct summary.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExampleParts"/> strips the common leading
    ///     indentation from a multi-line <c>&lt;code&gt;</c> block where every content line carries
    ///     the same number of leading spaces, producing flush-left output.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_MultiLineCodeUniformIndent_StripsCommonIndent()
    {
        // Arrange: both content lines carry 8 spaces of leading indentation from XML formatting
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>Use this:
                <code>
                    var x = new Bar();
                    x.Run();
                </code>
              </example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Sample");

            // Assert: code part must have the common indent stripped so both lines are flush-left
            Assert.Equal(2, parts.Count);
            Assert.False(parts[0].IsCode);
            Assert.True(parts[1].IsCode);
            Assert.Equal("var x = new Bar();\nx.Run();", parts[1].Content);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExampleParts"/> strips the common (base)
    ///     indentation from a multi-line <c>&lt;code&gt;</c> block where inner lines carry additional
    ///     indentation, preserving the relative indentation between lines.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_MultiLineCodeMixedIndent_StripsCommonIndentPreservesRelative()
    {
        // Arrange: base lines carry 8 spaces; the inner body line carries 12 spaces (8 + 4)
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>
                <code>
                    var x = new Bar();
                    if (true)
                    {
                        x.Run();
                    }
                </code>
              </example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Sample");

            // Assert: common 8-space prefix stripped; inner body line retains 4 spaces of relative indent
            Assert.Single(parts);
            Assert.True(parts[0].IsCode);
            Assert.Equal("var x = new Bar();\nif (true)\n{\n    x.Run();\n}", parts[0].Content);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExampleParts"/> handles a single-line
    ///     <c>&lt;code&gt;</c> block without regression — no spurious characters are added or removed.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_SingleLineCode_NoRegression()
    {
        // Arrange: code element contains a single line with no leading whitespace
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>Use this:<code>var x = new Bar();</code></example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Sample");

            // Assert: single-line code is returned unchanged
            Assert.Equal(2, parts.Count);
            Assert.False(parts[0].IsCode);
            Assert.True(parts[1].IsCode);
            Assert.Equal("var x = new Bar();", parts[1].Content);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExampleParts"/> preserves blank lines within
    ///     a <c>&lt;code&gt;</c> block and does not count them when computing the common indent,
    ///     so they do not artificially reduce the shared prefix.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_CodeWithBlankLinesInMiddle_PreservesBlankLines()
    {
        // Arrange: blank line between two indented content lines; the blank must not
        // shrink the common indent or be removed from the middle of the result
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>
                <code>
                    var x = new Bar();

                    x.Run();
                </code>
              </example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Sample");

            // Assert: blank line is preserved between the two content lines
            Assert.Single(parts);
            Assert.True(parts[0].IsCode);
            Assert.Equal("var x = new Bar();\n\nx.Run();", parts[0].Content);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetExampleParts"/> normalizes blank lines that
    ///     carry residual indentation (more spaces than the common indent) to empty strings,
    ///     so fenced code block output contains no trailing spaces on blank lines.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_BlankLineWithExtraIndent_NormalizesToEmptyLine()
    {
        // Arrange: blank line between two content lines carries extra spaces beyond the common
        // indent — after stripping the common prefix the blank line still has residual spaces
        var path = WriteXmlDoc(
            "<member name=\"M:Foo.Bar.Sample\">\n" +
            "  <example>\n" +
            "    <code>\n" +
            "        var x = new Bar();\n" +
            "                \n" +         // 16 spaces — more than the 8-space common indent
            "        x.Run();\n" +
            "    </code>\n" +
            "  </example>\n" +
            "</member>");
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Sample");

            // Assert: middle line must be truly empty, not a run of residual spaces
            Assert.Single(parts);
            Assert.True(parts[0].IsCode);
            var lines = parts[0].Content.Split('\n');
            Assert.Equal(3, lines.Length);
            Assert.Equal("var x = new Bar();", lines[0]);
            Assert.Equal(string.Empty, lines[1]);   // no trailing spaces
            Assert.Equal("x.Run();", lines[2]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that the no-<c>&lt;code&gt;</c>-children fallback path in
    ///     <see cref="XmlDocReader.GetExampleParts"/> returns the entire <c>&lt;example&gt;</c>
    ///     element value as a single prose part with its indentation and whitespace collapsed.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_NoCodeElement_IndentedContent_StripsCommonIndentAsProse()
    {
        // Arrange: <example> carries no <code> child — the whole text is treated as prose;
        // the content lines carry 8 spaces of leading indentation from XML formatting
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>
                    var x = new Bar();
                    x.Run();
              </example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Sample");

            // Assert: prose whitespace is normalized (no fence, no stray indentation)
            Assert.Single(parts);
            Assert.False(parts[0].IsCode);
            Assert.Equal("var x = new Bar(); x.Run();", parts[0].Content);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> renders a generic type cref
    ///     (e.g. <c>T:System.Collections.Generic.List`1</c>) using angle-bracket type-parameter
    ///     placeholders rather than stripping the arity entirely, and wraps the result in an inline
    ///     code span using the raw, unescaped brackets (a code span's content is literal, so escaped
    ///     backslashes would display as stray visible characters).
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_WithSeeGenericTypeCref_FormatsWithTypeParameters()
    {
        // Arrange: summary contains a see cref referencing a generic type with arity backtick
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.UseList">
              <summary>Returns a <see cref="T:System.Collections.Generic.List`1"/>.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("M:Foo.Bar.UseList");

            // Assert: arity marker renders as raw angle brackets inside a backtick code span
            Assert.Equal("Returns a `List<T>`.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetRemarks"/> renders a bullet <c>&lt;list&gt;</c> as dash items.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_BulletList_RendersDashItems()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>
              <list type="bullet">
                <item><description>First item.</description></item>
                <item><description>Second item.</description></item>
              </list>
              </remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert
            Assert.NotNull(remarks);
            var lines = remarks.Split('\n');
            Assert.Contains("- First item.", lines);
            Assert.Contains("- Second item.", lines);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetRemarks"/> renders a numbered <c>&lt;list&gt;</c> as ordered items.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_NumberList_RendersOrderedItems()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>
              <list type="number">
                <item><description>Restore.</description></item>
                <item><description>Build.</description></item>
              </list>
              </remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert
            Assert.NotNull(remarks);
            var lines = remarks.Split('\n');
            Assert.Contains("1. Restore.", lines);
            Assert.Contains("1. Build.", lines);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetRemarks"/> does not emit a stray marker line for a bullet <c>&lt;list&gt;</c> item whose content is empty or whitespace.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_BulletListWithEmptyItem_OmitsStrayMarker()
    {
        // Arrange: the middle item has an empty <description> and the last only whitespace
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>
              <list type="bullet">
                <item><description>First item.</description></item>
                <item><description></description></item>
                <item><description>   </description></item>
                <item><description>Last item.</description></item>
              </list>
              </remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert: only the non-empty items render, and no bare "- " marker line is emitted
            Assert.NotNull(remarks);
            var lines = remarks.Split('\n');
            Assert.Contains("- First item.", lines);
            Assert.Contains("- Last item.", lines);
            Assert.DoesNotContain(lines, line => line.Trim() == "-");
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetRemarks"/> does not emit a stray marker line for a numbered <c>&lt;list&gt;</c> item whose content is empty or whitespace.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_NumberListWithEmptyItem_OmitsStrayMarker()
    {
        // Arrange: the middle item renders empty and must not produce a bare "1. " marker
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>
              <list type="number">
                <item><description>Restore.</description></item>
                <item><description>   </description></item>
                <item><description>Build.</description></item>
              </list>
              </remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert: only the non-empty items render, and no bare "1." marker line is emitted
            Assert.NotNull(remarks);
            var lines = remarks.Split('\n');
            Assert.Contains("1. Restore.", lines);
            Assert.Contains("1. Build.", lines);
            Assert.DoesNotContain(lines, line => line.Trim() == "1.");
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetRemarks"/> renders a table <c>&lt;list&gt;</c> as a Markdown table.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_TableList_RendersMarkdownTable()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>
              <list type="table">
                <listheader><term>Name</term><description>Detail</description></listheader>
                <item><term>A</term><description>Alpha</description></item>
                <item><term>B</term><description>Beta</description></item>
              </list>
              </remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert
            Assert.NotNull(remarks);
            var lines = remarks.Split('\n');
            Assert.Contains("| Name | Detail |", lines);
            Assert.Contains("| --- | --- |", lines);
            Assert.Contains("| A | Alpha |", lines);
            Assert.Contains("| B | Beta |", lines);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that a <c>&lt;list&gt;</c> item with both <c>&lt;term&gt;</c> and <c>&lt;description&gt;</c> renders as a bold term followed by an em-dash and the description.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_ListItemWithTermAndDescription_RendersBoldTermDashDescription()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>
              <list type="bullet">
                <item><term>Key</term><description>The lookup key.</description></item>
              </list>
              </remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert
            Assert.NotNull(remarks);
            Assert.Contains("- **Key** — The lookup key.", remarks, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that inline elements such as <c>&lt;c&gt;</c> inside a <c>&lt;list&gt;</c> item are rendered via the inline-element dispatch.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_ListItemWithInlineCode_PreservesInlineRendering()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>
              <list type="bullet">
                <item><description>Use <c>Foo()</c> to start.</description></item>
              </list>
              </remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert
            Assert.NotNull(remarks);
            Assert.Contains("- Use `Foo()` to start.", remarks, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that a <c>&lt;list&gt;</c> surrounded by prose keeps a blank-line separation on each side so the Markdown list renders correctly.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_ListSurroundedByProse_KeepsBlankLineSeparation()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>
              Prose before.
              <list type="bullet">
                <item><description>First item.</description></item>
              </list>
              Prose after.
              </remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert: prose, the bullet, and trailing prose all appear on separate lines with a
            // blank line separating the prose from the list block
            Assert.NotNull(remarks);
            var lines = remarks.Split('\n');
            var proseBeforeIndex = Array.IndexOf(lines, "Prose before.");
            var bulletIndex = Array.IndexOf(lines, "- First item.");
            var proseAfterIndex = Array.IndexOf(lines, "Prose after.");
            Assert.True(proseBeforeIndex >= 0, "Expected 'Prose before.' on its own line");
            Assert.True(bulletIndex > proseBeforeIndex, "Expected the bullet after the leading prose");
            Assert.True(proseAfterIndex > bulletIndex, "Expected trailing prose after the bullet");

            // A blank line must exist between the leading prose and the bullet
            Assert.Contains(lines[(proseBeforeIndex + 1)..bulletIndex], line => line.Length == 0);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that literal pipe characters in a <c>&lt;list type="table"&gt;</c> cell (for example a <c>&lt;c&gt;</c> code span containing <c>|</c>) are escaped as <c>\|</c> so the Markdown table stays well-formed.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_TableListCellWithPipe_EscapesPipe()
    {
        // Arrange: the description cell contains a code span with a literal pipe character,
        // which would otherwise split the table row into extra columns.
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>
              <list type="table">
                <listheader><term>Name</term><description>Detail</description></listheader>
                <item><term>Flags</term><description><c>Flags.A | Flags.B</c></description></item>
              </list>
              </remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert: the literal pipe inside the cell is escaped so the row keeps exactly two
            // columns and the table structure is preserved.
            Assert.NotNull(remarks);
            var lines = remarks.Split('\n');
            Assert.Contains(@"| Flags | `Flags.A \| Flags.B` |", lines);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that a <c>&lt;list&gt;</c> nested inside an <c>&lt;item&gt;</c>/<c>&lt;description&gt;</c> degrades to readable inline text on a single line, without emitting a stray newline that would break the surrounding Markdown list item.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_NestedListInsideItem_RendersInlineWithoutBrokenMarkdown()
    {
        // Arrange: a bullet list whose item description itself contains a nested list. A Markdown
        // list item cannot contain a block-level nested list, so the nested content must collapse
        // to inline text rather than emit row-breaking newlines.
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>
              <list type="bullet">
                <item><description>Outer item with nested list:
                  <list type="bullet">
                    <item><description>Inner one.</description></item>
                    <item><description>Inner two.</description></item>
                  </list>
                </description></item>
              </list>
              </remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert: the outer item and both nested items render inline on a single bullet line;
            // the nested items do not appear as their own broken bullet lines.
            Assert.NotNull(remarks);
            var lines = remarks.Split('\n');
            Assert.Contains("- Outer item with nested list: - Inner one. - Inner two.", lines);
            Assert.DoesNotContain("- Inner one.", lines);
            Assert.DoesNotContain("- Inner two.", lines);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetSummaryMarkdown"/> returns trimmed summary text for a known member with no <c>&lt;list&gt;</c> content, matching <see cref="XmlDocReader.GetSummary"/>'s plain-text behavior.</summary>
    [Fact]
    public void XmlDocReader_GetSummaryMarkdown_MemberPresent_ReturnsTrimmedText()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>  A bar class.  </summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Equal("A bar class.", reader.GetSummaryMarkdown("T:Foo.Bar"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetSummaryMarkdown"/> returns null for a member not in the XML doc file.</summary>
    [Fact]
    public void XmlDocReader_GetSummaryMarkdown_MemberAbsent_ReturnsNull()
    {
        // Arrange
        var path = WriteXmlDoc(string.Empty);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Null(reader.GetSummaryMarkdown("T:Missing.Type"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummaryMarkdown"/> follows a <c>cref</c> inheritdoc
    ///     reference and returns the summary from the referenced target member, matching
    ///     <see cref="XmlDocReader.GetSummary"/>'s inheritdoc-resolution behavior.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummaryMarkdown_InheritDocWithCref_ReturnsSummaryFromTarget()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.MyClass.MyMethod">
                <inheritdoc cref="M:MyNamespace.BaseClass.BaseMethod" />
            </member>
            <member name="M:MyNamespace.BaseClass.BaseMethod">
                <summary>Base summary text.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummaryMarkdown("M:MyNamespace.MyClass.MyMethod");

            // Assert
            Assert.Equal("Base summary text.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetSummaryMarkdown"/> renders a numbered <c>&lt;list&gt;</c> in a <c>&lt;summary&gt;</c> as real multi-line Markdown, with trailing prose as a separate paragraph.</summary>
    [Fact]
    public void XmlDocReader_GetSummaryMarkdown_NumberList_RendersMultiLineOrderedItems()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>
              Follow these steps:
              <list type="number">
                <item><description>Restore.</description></item>
                <item><description>Build.</description></item>
              </list>
              Trailing prose.
              </summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummaryMarkdown("T:Foo.Bar");

            // Assert: each list item is on its own line, and trailing prose is a separate paragraph
            Assert.NotNull(summary);
            var lines = summary.Split('\n');
            Assert.Contains("1. Restore.", lines);
            Assert.Contains("1. Build.", lines);
            Assert.Contains("Trailing prose.", lines);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetSummary"/> renders a numbered <c>&lt;list&gt;</c> in a <c>&lt;summary&gt;</c> inline as single-line numbered markers, instead of running the items together with no separation.</summary>
    [Fact]
    public void XmlDocReader_GetSummary_NumberList_RendersInlineNumberedMarkers()
    {
        // Arrange: identical content to the multi-line test above
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>
              Follow these steps:
              <list type="number">
                <item><description>Restore.</description></item>
                <item><description>Build.</description></item>
              </list>
              Trailing prose.
              </summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("T:Foo.Bar");

            // Assert: the list collapses to a single line using "(1) ... (2) ..." markers
            Assert.Equal("Follow these steps: (1) Restore. (2) Build. Trailing prose.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetSummaryMarkdown"/> renders a bullet <c>&lt;list&gt;</c> in a <c>&lt;summary&gt;</c> as real multi-line Markdown dash items.</summary>
    [Fact]
    public void XmlDocReader_GetSummaryMarkdown_BulletList_RendersMultiLineDashItems()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>
              <list type="bullet">
                <item><description>First item.</description></item>
                <item><description>Second item.</description></item>
              </list>
              </summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummaryMarkdown("T:Foo.Bar");

            // Assert
            Assert.NotNull(summary);
            var lines = summary.Split('\n');
            Assert.Contains("- First item.", lines);
            Assert.Contains("- Second item.", lines);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetSummary"/> renders a bullet <c>&lt;list&gt;</c> in a <c>&lt;summary&gt;</c> inline using the same numbered-marker convention as other list types (bullet lists have no intrinsic single-line ordering, so numbering is still used for separation).</summary>
    [Fact]
    public void XmlDocReader_GetSummary_BulletList_RendersInlineNumberedMarkers()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>
              <list type="bullet">
                <item><description>First item.</description></item>
                <item><description>Second item.</description></item>
              </list>
              </summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal("(1) First item. (2) Second item.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetSummaryMarkdown"/> renders a table <c>&lt;list&gt;</c> in a <c>&lt;summary&gt;</c> as a real multi-line Markdown table.</summary>
    [Fact]
    public void XmlDocReader_GetSummaryMarkdown_TableList_RendersMultiLineTable()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>
              <list type="table">
                <listheader><term>Name</term><description>Detail</description></listheader>
                <item><term>Alpha</term><description>First.</description></item>
                <item><term>Beta</term><description>Second.</description></item>
              </list>
              </summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummaryMarkdown("T:Foo.Bar");

            // Assert
            Assert.NotNull(summary);
            var lines = summary.Split('\n');
            Assert.Contains("| Alpha | First. |", lines);
            Assert.Contains("| Beta | Second. |", lines);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetSummary"/> renders a table <c>&lt;list&gt;</c> in a <c>&lt;summary&gt;</c> inline using numbered markers over the term/description pairs, instead of a broken single-line table, and preserves the <c>&lt;listheader&gt;</c> column labels rather than silently dropping them.</summary>
    [Fact]
    public void XmlDocReader_GetSummary_TableList_RendersInlineNumberedMarkers()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>
              <list type="table">
                <listheader><term>Name</term><description>Detail</description></listheader>
                <item><term>Alpha</term><description>First.</description></item>
                <item><term>Beta</term><description>Second.</description></item>
              </list>
              </summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("T:Foo.Bar");

            // Assert
            Assert.NotNull(summary);
            Assert.Contains("(1)", summary, StringComparison.Ordinal);
            Assert.Contains("(2)", summary, StringComparison.Ordinal);
            Assert.Contains("Alpha", summary, StringComparison.Ordinal);
            Assert.Contains("Beta", summary, StringComparison.Ordinal);
            Assert.Contains("Name", summary, StringComparison.Ordinal);
            Assert.Contains("Detail", summary, StringComparison.Ordinal);

            // Exact-output assertion: the header must be bolded once per part, not
            // double-wrapped (for example "****Name** — Detail**"), since this compact
            // single-line form cannot rely on surrounding structure to disambiguate the header.
            Assert.Equal("**Name** — **Detail** (1) **Alpha** — First. (2) **Beta** — Second.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetSummary"/> renders a <c>&lt;see cref="P:..."/&gt;</c> reference to another type's property using the <c>Type.Member</c> form, not the bare member name.</summary>
    [Fact]
    public void XmlDocReader_GetSummary_SeeCrefToProperty_RendersTypeDotMember()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>See <see cref="P:Foo.Widget.Count"/> for details.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal("See `Widget.Count` for details.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetSummary"/> renders a <c>&lt;see cref="F:..."/&gt;</c> reference to another type's field using the <c>Type.Member</c> form, not the bare member name.</summary>
    [Fact]
    public void XmlDocReader_GetSummary_SeeCrefToField_RendersTypeDotMember()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>See <see cref="F:Foo.Widget.MaxCount"/> for details.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal("See `Widget.MaxCount` for details.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetSummary"/> renders a <c>&lt;see cref="E:..."/&gt;</c> reference to another type's event using the <c>Type.Member</c> form, not the bare member name.</summary>
    [Fact]
    public void XmlDocReader_GetSummary_SeeCrefToEvent_RendersTypeDotMember()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>See <see cref="E:Foo.Widget.Changed"/> for details.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal("See `Widget.Changed` for details.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetSummary"/> continues to render a <c>&lt;see cref="M:..."/&gt;</c> reference using the <c>Type.Member</c> form (unaffected regression guard for the P/F/E fix).</summary>
    [Fact]
    public void XmlDocReader_GetSummary_SeeCrefToMethod_StillRendersTypeDotMember()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>See <see cref="M:Foo.Widget.Reset"/> for details.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal("See `Widget.Reset` for details.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> does not throw when a <c>&lt;see
    ///     cref="M:"/&gt;</c> reference has a member-kind prefix but no target name, which yields
    ///     an empty formatted display text while still being classified as a member reference;
    ///     the inline code-span wrapping must be skipped for empty text instead of indexing into
    ///     it (regression guard for the empty-member-cref <see cref="IndexOutOfRangeException"/>).
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_SeeCrefWithEmptyMemberTarget_DoesNotThrowAndRendersEmpty()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>Before <see cref="M:"/> after.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal("Before after.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> wraps a type-only (<c>T:</c>) cref
    ///     with no explicit display text in an inline code span, the same as a member cref, so a
    ///     reference to a type reads as code rather than as plain, indistinguishable prose.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_SeeCrefToTypeOnly_RendersAsInlineCodeSpan()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>Validated by <see cref="T:Foo.ArgumentValidator"/>.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal("Validated by `ArgumentValidator`.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> renders a constructor cref
    ///     (<c>M:Type.#ctor</c>) as the bare type name with no inline code-span wrapping,
    ///     distinguishing it from a non-constructor member cref.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_SeeCrefToConstructor_RendersUnwrappedTypeName()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>See <see cref="M:Foo.Widget.#ctor"/> for details.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("T:Foo.Bar");

            // Assert: constructor cref renders as the bare type name, with no surrounding backticks
            Assert.Equal("See Widget for details.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> renders a static constructor cref
    ///     (<c>M:Type.#cctor</c>) like an instance constructor cref: as the bare type name with no
    ///     inline code-span wrapping, not as the raw <c>Type.#cctor</c> member reference.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_SeeCrefToStaticConstructor_RendersUnwrappedTypeName()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>See <see cref="M:Foo.Widget.#cctor"/> for details.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("T:Foo.Bar");

            // Assert: static constructor cref renders as the bare type name, with no surrounding backticks
            Assert.Equal("See Widget for details.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> renders a member cref whose
    ///     declaring type is generic using raw, unescaped angle brackets inside the code span
    ///     (e.g. <c>List&lt;T&gt;.Add()</c>), not the backslash-escaped prose form
    ///     (<c>List\&lt;T\&gt;.Add()</c>) — a code span's content is literal, so escaped
    ///     backslashes would display as stray visible characters instead of being interpreted.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_SeeCrefToMemberOnGenericType_RendersUnescapedAngleBracketsInCodeSpan()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>See <see cref="M:System.Collections.Generic.List`1.Add(`0)"/> for details.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("T:Foo.Bar");

            // Assert: raw "<T>", not "\<T\>", inside the backtick span
            Assert.Equal("See `List<T>.Add(T)` for details.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> wraps a type-only (<c>T:</c>) cref
    ///     referring to a generic type in an inline code span using the raw, unescaped angle
    ///     brackets (e.g. <c>`List&lt;T&gt;`</c>), matching how a member cref on a generic type is
    ///     rendered — a code span's content is literal, so the escaped prose form would display as
    ///     stray backslashes.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_SeeCrefToGenericTypeOnly_RendersUnescapedAngleBracketsInCodeSpan()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>See <see cref="T:System.Collections.Generic.List`1"/> for details.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("T:Foo.Bar");

            // Assert: raw "<T>" inside a backtick code span
            Assert.Equal("See `List<T>` for details.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> resolves a bare
    ///     <c>&lt;inheritdoc /&gt;</c> whose only inheritance-chain candidate is absent locally, by
    ///     falling back to the injected external member lookup delegate.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_InheritDocBare_ChainCandidateExternal_ResolvesFromExternalResolver()
    {
        // Arrange: chain candidate is not present in the local XML doc file
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.MyClass.MyMethod">
                <inheritdoc />
            </member>
            """);
        var chain = new Dictionary<string, IReadOnlyList<string>>
        {
            ["M:MyNamespace.MyClass.MyMethod"] = new List<string> { "M:External.BaseClass.BaseMethod" },
        };
        var externalMember = new XElement("member",
            new XAttribute("name", "M:External.BaseClass.BaseMethod"),
            new XElement("summary", "External base summary text."));
        try
        {
            // Act: the external lookup delegate resolves the chain candidate that is missing locally
            var reader = new XmlDocReader(path, chain, id => id == "M:External.BaseClass.BaseMethod" ? externalMember : null);
            var summary = reader.GetSummary("M:MyNamespace.MyClass.MyMethod");

            // Assert
            Assert.Equal("External base summary text.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates <see cref="XmlDocReader"/>'s own isolated behavior when the supplied
    ///     <c>_inheritanceChain</c> has no entry for an externally-resolved member: resolution
    ///     cannot continue past that hop, because the bare (<c>cref</c>-less) branch of
    ///     <see cref="XmlDocReader.GetSummary"/> looks up the target purely by chain-entry
    ///     presence and has no other means of continuing. This is a hand-constructed chain
    ///     without an entry for <c>M:External.I1.Method</c>, deliberately simulating what
    ///     <c>DotNetGenerator</c> would produce for an external base type that could not be
    ///     resolved (e.g. one living outside the configured reference paths) — it does not
    ///     represent every real cross-assembly scenario. When <c>DotNetGenerator</c> is
    ///     able to resolve the external base type via Mono.Cecil, it recursively populates the
    ///     chain with that type's own members too, and a bare <c>&lt;inheritdoc /&gt;</c> then
    ///     resolves correctly across that further external hop (see
    ///     <c>DotNetGenerator_Parse_ExternalBaseTwoHops_ResolvesInheritedDocumentationAcrossBothHops</c>
    ///     in <c>DotNetGeneratorTests</c>). An explicit <c>cref</c> at the external hop is
    ///     unaffected by any of this and continues to resolve correctly across any number of hops
    ///     (see the sibling <c>...InheritDocWithCref_ExternalTarget...</c> tests).
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_InheritDocBareChain_TwoExternalHops_SecondHopUnresolved()
    {
        // Arrange: local M.Method (bare inheritdoc) -> external I1.Method (bare inheritdoc, no
        // local chain entry exists for it) -> external I2.Method (would carry the real summary)
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.MyClass.Method">
                <inheritdoc />
            </member>
            """);
        var chain = new Dictionary<string, IReadOnlyList<string>>
        {
            ["M:MyNamespace.MyClass.Method"] = new List<string> { "M:External.I1.Method" },
        };
        var firstExternalMember = new XElement("member",
            new XAttribute("name", "M:External.I1.Method"),
            new XElement("inheritdoc"));
        var secondExternalMember = new XElement("member",
            new XAttribute("name", "M:External.I2.Method"),
            new XElement("summary", "Second-hop external summary text."));
        XElement? Lookup(string id) => id switch
        {
            "M:External.I1.Method" => firstExternalMember,
            "M:External.I2.Method" => secondExternalMember,
            _ => null,
        };
        try
        {
            // Act: resolution reaches the first external hop, but has no inheritance-chain
            // candidate for it to continue on to the second external hop
            var reader = new XmlDocReader(path, chain, Lookup);
            var summary = reader.GetSummary("M:MyNamespace.MyClass.Method");

            // Assert: current documented behavior — the second hop is NOT reached, so the
            // summary is absent rather than "Second-hop external summary text."
            Assert.Null(summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> resolves an explicit
    ///     <c>&lt;inheritdoc cref="..." /&gt;</c> whose target is absent locally, by falling back
    ///     to the injected external member lookup delegate.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_InheritDocWithCref_ExternalTarget_ResolvesFromExternalResolver()
    {
        // Arrange: explicit cref target is not present in the local XML doc file
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.MyClass.MyMethod">
                <inheritdoc cref="M:External.BaseClass.BaseMethod" />
            </member>
            """);
        var externalMember = new XElement("member",
            new XAttribute("name", "M:External.BaseClass.BaseMethod"),
            new XElement("summary", "External cref summary text."));
        try
        {
            // Act
            var reader = new XmlDocReader(path, null, id => id == "M:External.BaseClass.BaseMethod" ? externalMember : null);
            var summary = reader.GetSummary("M:MyNamespace.MyClass.MyMethod");

            // Assert
            Assert.Equal("External cref summary text.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that the <c>path</c> XPath filter on <c>&lt;inheritdoc /&gt;</c> is applied
    ///     to content resolved from the external member lookup delegate exactly as it is for
    ///     locally-resolved content.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_InheritDocWithCrefAndPath_ExternalTarget_AppliesPathFilter()
    {
        // Arrange: cref selects an external target; path restricts to the summary element only
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.MyClass.MyMethod">
                <inheritdoc cref="M:External.OtherClass.OtherMethod" path="//summary" />
            </member>
            """);
        var externalMember = new XElement("member",
            new XAttribute("name", "M:External.OtherClass.OtherMethod"),
            new XElement("summary", "External other summary text."),
            new XElement("remarks", "External other remarks text."));
        try
        {
            // Act
            var reader = new XmlDocReader(path, null, id => id == "M:External.OtherClass.OtherMethod" ? externalMember : null);
            var summary = reader.GetSummary("M:MyNamespace.MyClass.MyMethod");

            // Assert: cref + path must select only the summary from the externally-resolved target
            Assert.Equal("External other summary text.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> returns <c>null</c> for a bare
    ///     <c>&lt;inheritdoc /&gt;</c> when the chain candidate is absent both locally and from the
    ///     external member lookup delegate.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_InheritDocBare_ExternalCandidateAlsoMissing_ReturnsNull()
    {
        // Arrange: chain candidate is absent locally, and the external delegate also misses
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.MyClass.MyMethod">
                <inheritdoc />
            </member>
            """);
        var chain = new Dictionary<string, IReadOnlyList<string>>
        {
            ["M:MyNamespace.MyClass.MyMethod"] = new List<string> { "M:External.BaseClass.MissingMethod" },
        };
        try
        {
            // Act
            var reader = new XmlDocReader(path, chain, externalMemberLookup: _ => null);
            var summary = reader.GetSummary("M:MyNamespace.MyClass.MyMethod");

            // Assert: both local and external misses must degrade gracefully to null, not throw
            Assert.Null(summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that cycle detection still applies when an <c>&lt;inheritdoc /&gt;</c>
    ///     resolution chain crosses the local/external boundary: a local member resolves
    ///     externally to a member whose own <c>cref</c> points back to the original local member.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_InheritDocChain_CrossesLocalAndExternalBoundary_CycleDetected()
    {
        // Arrange: local A has a bare inheritdoc resolved externally to B; B's cref points back to A
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.A.Method">
                <inheritdoc />
            </member>
            """);
        var chain = new Dictionary<string, IReadOnlyList<string>>
        {
            ["M:MyNamespace.A.Method"] = new List<string> { "M:External.B.Method" },
        };
        var externalMember = new XElement("member",
            new XAttribute("name", "M:External.B.Method"),
            new XElement("inheritdoc", new XAttribute("cref", "M:MyNamespace.A.Method")));
        try
        {
            // Act
            var reader = new XmlDocReader(path, chain, id => id == "M:External.B.Method" ? externalMember : null);
            var summary = reader.GetSummary("M:MyNamespace.A.Method");

            // Assert: the shared visited set must catch the cross-boundary cycle and return null
            // without a stack overflow
            Assert.Null(summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Regression test confirming that constructing an <see cref="XmlDocReader"/> without an
    ///     external member lookup (the 2-arg overload) preserves the prior local-miss behavior
    ///     exactly — a local miss with no external resolver configured still returns <c>null</c>.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_NoExternalResolverConfigured_LocalMiss_ReturnsNullUnchanged()
    {
        // Arrange: bare inheritdoc whose chain candidate is not present locally, no external resolver
        var path = WriteXmlDoc("""
            <member name="M:MyNamespace.MyClass.MyMethod">
                <inheritdoc />
            </member>
            """);
        var chain = new Dictionary<string, IReadOnlyList<string>>
        {
            ["M:MyNamespace.MyClass.MyMethod"] = new List<string> { "M:MyNamespace.BaseClass.MissingMethod" },
        };
        try
        {
            // Act: 2-arg overload — externalMemberLookup defaults to null
            var reader = new XmlDocReader(path, chain);
            var summary = reader.GetSummary("M:MyNamespace.MyClass.MyMethod");

            // Assert: behavior identical to before this feature was added
            Assert.Null(summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Regression test for the fix that scopes the external member lookup delegate to
    ///     <c>&lt;inheritdoc /&gt;</c> target resolution only: a member that is simply undocumented
    ///     locally (no <c>&lt;inheritdoc /&gt;</c> at all, and no local <c>&lt;member&gt;</c> entry)
    ///     must never be satisfied by an incidentally-colliding member ID in the external member
    ///     lookup delegate.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_LocalMemberUndocumented_ExternalLookupNotConsulted_ReturnsNull()
    {
        // Arrange: local XML doc has no entry at all for the target member; the external lookup
        // delegate DOES have a colliding entry with a summary for that exact ID
        var path = WriteXmlDoc(string.Empty);
        var externalMember = new XElement("member",
            new XAttribute("name", "M:MyNamespace.MyClass.Undocumented"),
            new XElement("summary", "External summary that must not leak onto the local member."));
        try
        {
            // Act: top-level call, no inheritdoc anywhere in the resolution path
            var reader = new XmlDocReader(path, null, id => id == "M:MyNamespace.MyClass.Undocumented" ? externalMember : null);
            var summary = reader.GetSummary("M:MyNamespace.MyClass.Undocumented");

            // Assert: the external lookup must not be consulted for a top-level, non-inheritdoc lookup
            Assert.Null(summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetRemarks"/> renders a <c>&lt;br/&gt;</c> element as a paragraph break (two lines separated by exactly one blank line), rather than silently dropping it.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_BrElement_InsertsParagraphBreak()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>Line one.<br/>Line two.</remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert
            Assert.Equal("Line one.\n\nLine two.", remarks);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetSummary"/> collapses a <c>&lt;br/&gt;</c> element into a single space rather than leaving residual markup or a newline, since the single-line summary context cannot represent a paragraph break.</summary>
    [Fact]
    public void XmlDocReader_GetSummary_BrElement_CollapsesToSingleSpace()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>Line one.<br/>Line two.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal("Line one. Line two.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetRemarks"/> renders a single-line <c>&lt;code&gt;</c> element as an inline backtick span, not a fenced block.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_SingleLineCodeElement_RendersAsInlineBacktickSpan()
    {
        // Arrange: code content with internal whitespace runs but no embedded newline
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>Pattern: <code>[ \t]{2,}</code></remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert
            Assert.Equal("Pattern: `[ \\t]{2,}`", remarks);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetRemarks"/> renders a multi-line <c>&lt;code&gt;</c> element as a fenced Markdown code block, surrounded by blank-line separators.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_MultiLineCodeElement_RendersAsFencedBlock()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>Before.<code>
            line one
            line two
            </code>After.</remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert: fence lines and content lines are each on their own line, with blank-line
            // separators from the surrounding prose.
            Assert.Equal("Before.\n\n```csharp\nline one\nline two\n```\n\nAfter.", remarks);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Mandatory regression guard: validates that a fenced <c>&lt;code&gt;</c> block's internal
    ///     whitespace (multiple consecutive spaces and a tab) survives
    ///     <see cref="XmlDocReader.GetRemarks"/>'s whitespace-collapsing normalization byte-for-byte,
    ///     proving the placeholder-token mechanism correctly shields fenced content.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetRemarks_MultiLineCodeElementWithInternalMultipleSpacesAndTabs_PreservesExactWhitespace()
    {
        // Arrange: content with multiple consecutive spaces and a tab that CollapseWhitespace
        // would otherwise reduce to a single space each
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks><code>
            a  b	c   d
            second line
            </code></remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert: the exact whitespace inside the fenced block is preserved
            Assert.NotNull(remarks);
            Assert.Contains("a  b\tc   d", remarks, StringComparison.Ordinal);
            Assert.Equal("```csharp\na  b\tc   d\nsecond line\n```", remarks.Trim());
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetRemarks"/> emits nothing for an empty or whitespace-only <c>&lt;code&gt;</c> element, mirroring the existing empty-skip guard for <c>&lt;c&gt;</c>.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_EmptyOrWhitespaceOnlyCodeElement_EmitsNothing()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>Before.<code>   </code>After.</remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert: no stray backticks or fences are emitted
            Assert.Equal("Before.After.", remarks);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetSummary"/> flattens a multi-line <c>&lt;code&gt;</c> element to a single-line inline backtick span rather than a fenced block, since a fenced block is never valid in a single-line context.</summary>
    [Fact]
    public void XmlDocReader_GetSummary_MultiLineCodeElement_FlattensToInlineBacktickSpanNotFencedBlock()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>Before. <code>
            line one
            line two
            </code> After.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("T:Foo.Bar");

            // Assert: single line, no fence, newlines flattened
            Assert.Equal("Before. `line one line two` After.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSummary"/> preserves each line's significant
    ///     internal whitespace (multiple spaces, tabs) when flattening a multi-line <c>&lt;code&gt;</c>
    ///     element into a single-line inline backtick span — only the line boundaries collapse to a
    ///     single joining space, not the whitespace within a line (regression guard for the
    ///     single-line code-flattening whitespace-collapse bug).
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_MultiLineCodeElementWithInternalMultipleSpacesAndTabs_PreservesInternalWhitespace()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>Before. <code>
            a  b
            c	d
            </code> After.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("T:Foo.Bar");

            // Assert: internal double space and embedded tab survive; only the line break becomes a joining space
            Assert.Equal("Before. `a  b c\td` After.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that a fenced <c>&lt;code&gt;</c> block whose content contains an embedded 3-backtick run uses a longer (4-backtick) fence so the delimiter is unambiguous.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_CodeElementContainingBacktickRun_UsesLongerFence()
    {
        // Arrange: content contains a literal ``` run on one of its lines
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks><code>
            line with ``` in it
            second line
            </code></remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert: the fence uses 4 backticks, not 3, so it cannot be confused with content
            Assert.NotNull(remarks);
            Assert.StartsWith("````csharp\n", remarks, StringComparison.Ordinal);
            Assert.EndsWith("\n````", remarks, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     End-to-end regression test reproducing the exact field-reported symptom: a
    ///     generated-regex-example remarks block mixing <c>&lt;br/&gt;</c> and <c>&lt;code&gt;</c>
    ///     (one single-line, one multi-line containing a nested, content-less <c>&lt;br/&gt;</c>).
    ///     Verifies "Pattern:" and "Explanation:" render as distinct, non-run-together lines, the
    ///     first code block is an inline span, the second is a fenced block, special Markdown
    ///     characters survive literally, and no blank-line run exceeds one line anywhere.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetRemarks_BrAndCodeFromGeneratedRegexExample_RendersAsDistinctBlocks()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>Pattern:<br/><code>[ \t]{2,}</code><br/>Explanation:<br/><code>
            Matches two or more consecutive space or tab characters, used to detect
            indentation that repeats atomically at least twice.<br/></code></remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert
            Assert.NotNull(remarks);
            var lines = remarks.Split('\n');

            // "Pattern:" and "Explanation:" appear as their own distinct lines, never run together
            Assert.Contains("Pattern:", lines);
            Assert.Contains("Explanation:", lines);

            // The first code block is rendered inline, immediately following "Pattern:"
            Assert.Contains("[ \\t]{2,}", remarks, StringComparison.Ordinal);
            Assert.DoesNotContain("Pattern: [ \\t]{2,} Explanation:", remarks, StringComparison.Ordinal);

            // The second code block (with its nested <br/>) renders as a fenced block
            Assert.Contains("```", remarks, StringComparison.Ordinal);
            Assert.Contains(
                "atomically at least twice.",
                remarks,
                StringComparison.Ordinal);

            // Special Markdown characters survive literally — no stray escaping/mangling
            Assert.Contains("[ \\t]{2,}", remarks, StringComparison.Ordinal);

            // No run of 3 or more consecutive newlines (i.e. no run of 2+ blank lines) anywhere
            Assert.DoesNotContain("\n\n\n", remarks, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetRemarks"/> leaves exactly one blank line between a <c>&lt;list&gt;</c> and an immediately following multi-line <c>&lt;code&gt;</c> block, never a run of two or more.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_ListImmediatelyFollowedByCode_AtMostOneBlankLineBetween()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>
              <list type="bullet">
                <item><description>Item one.</description></item>
              </list>
              <code>
            example code
            </code>
              </remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert: no run of 3+ consecutive newlines (2+ blank lines), and no stray
            // leading/trailing blank lines
            Assert.NotNull(remarks);
            Assert.DoesNotContain("\n\n\n", remarks, StringComparison.Ordinal);
            Assert.False(remarks.StartsWith('\n'));
            Assert.False(remarks.EndsWith('\n'));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that <see cref="XmlDocReader.GetRemarks"/> collapses three or more consecutive <c>&lt;br/&gt;</c> tags to at most one blank line between the surrounding text.</summary>
    [Fact]
    public void XmlDocReader_GetRemarks_MultipleConsecutiveBrTags_AtMostOneBlankLineBetween()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>Line one.<br/><br/><br/>Line two.</remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert: exactly one blank line between the two lines of text, never a run of two
            // or more
            Assert.Equal("Line one.\n\nLine two.", remarks);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that a multi-line <c>&lt;code&gt;</c> element nested inside a
    ///     <c>&lt;list&gt;&lt;item&gt;&lt;description&gt;</c> renders as an inline span joined into
    ///     the single bullet line, not a broken fenced block — proving the fenced-vs-inline
    ///     dispatch is gated on the <c>codeBlocks</c> placeholder map being supplied (only true for
    ///     <see cref="XmlDocReader.GetRemarks"/>'s top-level call), not on the <c>singleLine</c> flag.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetRemarks_NestedCodeInsideListItemDescription_RendersAsInlineSpanNotFencedBlock()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>
              <list type="bullet">
                <item><description>Example:<code>
            line one
            line two
            </code></description></item>
              </list>
              </remarks>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var remarks = reader.GetRemarks("T:Foo.Bar");

            // Assert: the bullet line contains the inline-flattened code span, not a fence
            Assert.NotNull(remarks);
            var lines = remarks.Split('\n');
            Assert.Contains("- Example:`line one line two`", lines);
            Assert.DoesNotContain("```", remarks, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that a multi-line <c>&lt;code&gt;</c> nested in a wrapping <c>&lt;para&gt;</c>
    ///     inside <c>&lt;example&gt;</c> becomes its own fenced code part (so its <c>lang</c> can be
    ///     honored) rather than being flattened into the surrounding prose.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_WithMixedInlineElementsContainingMultiLineCodeInsidePara_SplitsIntoCodePart()
    {
        // Arrange: a direct <code> child forces BuildMixedExampleParts dispatch; the <para> here
        // contains a second, nested <code> that must be emitted as its own code part
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example><code>bar.Run();</code><para>See:<code>
            line one
            line two
            </code></para></example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Sample");

            // Assert: code part, prose part, then the nested code as a second code part
            Assert.Equal(3, parts.Count);
            Assert.True(parts[0].IsCode);
            Assert.False(parts[1].IsCode);
            Assert.Equal("See:", parts[1].Content);
            Assert.True(parts[2].IsCode);
            Assert.Contains("line one", parts[2].Content, StringComparison.Ordinal);
            Assert.Contains("line two", parts[2].Content, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    #region CrefLinkContext fallback/success paths

    /// <summary>
    ///     Builds a <see cref="CrefLinkContext"/> over the fixture assembly, so cref-linking tests
    ///     can resolve real intra-assembly types/members without needing a full emitter run.
    /// </summary>
    /// <param name="isTypeEmitted">Delegate controlling which resolved types count as "emitted".</param>
    /// <param name="isMemberEmitted">Delegate controlling which resolved members count as "emitted".</param>
    /// <param name="memberPageIndex">The member XML-doc-ID-to-page-path index; defaults to empty.</param>
    /// <param name="currentFolder">The folder of the page doing the rendering; defaults to the root.</param>
    /// <returns>A tuple of the loaded assembly (caller must dispose) and the constructed context.</returns>
    private static (AssemblyDefinition Assembly, CrefLinkContext Context) BuildFixtureLinkContext(
        Func<TypeDefinition, bool>? isTypeEmitted = null,
        Func<IMemberDefinition, bool>? isMemberEmitted = null,
        IReadOnlyDictionary<string, string>? memberPageIndex = null,
        string currentFolder = "ApiMark.DotNet.Fixtures")
    {
        var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var targets = new CrefTargetResolver(assembly);
        var resolver = new TypeLinkResolver(["ApiMark.DotNet.Fixtures"], generateLinks: true);
        var context = new CrefLinkContext(
            targets,
            resolver,
            memberPageIndex ?? new Dictionary<string, string>(),
            isTypeEmitted ?? (_ => true),
            isMemberEmitted ?? (_ => true),
            currentFolder);
        return (assembly, context);
    }

    /// <summary>
    ///     Validates that, with a <see langword="null"/> link context, a resolvable intra-assembly
    ///     type cref still renders exactly as today (code-span, no link) — the baseline unchanged
    ///     behavior that all ~100 existing call sites rely on.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_NullLinkContext_RendersCodeSpanOnlyNoLink()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>See <see cref="T:ApiMark.DotNet.Fixtures.SampleClass"/>.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("T:Foo.Bar", null);

            // Assert
            Assert.Equal("See `SampleClass`.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that a cref resolving to an intra-assembly type whose
    ///     <c>IsTypeEmitted</c> delegate returns <see langword="true"/> renders as a real Markdown
    ///     link wrapped in the same code span the plain text would have used.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ResolvedEmittedType_RendersLinkedCodeSpan()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            var path = WriteXmlDoc("""
                <member name="T:Foo.Bar">
                  <summary>See <see cref="T:ApiMark.DotNet.Fixtures.SampleClass"/>.</summary>
                </member>
                """);
            try
            {
                // Act
                var reader = new XmlDocReader(path);
                var summary = reader.GetSummary("T:Foo.Bar", context);

                // Assert
                Assert.Equal("See [`SampleClass`](SampleClass.md).", summary);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>
    ///     Validates that a cref resolving to an intra-assembly member whose
    ///     <c>IsMemberEmitted</c> delegate returns <see langword="true"/> and which has an entry
    ///     in the member page index renders as a real Markdown link.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ResolvedEmittedMember_RendersLinkedCodeSpan()
    {
        // Arrange
        var (assembly, baseContext) = BuildFixtureLinkContext();
        using (assembly)
        {
            var type = assembly.MainModule.Types.First(t => t.Name == "SampleClass");
            var method = type.Methods.First(m => m.Name == "Reset");
            var memberId = DotNetEmitter.BuildMemberId(method);
            var context = baseContext with { MemberPageIndex = new Dictionary<string, string> { [memberId] = "ApiMark.DotNet.Fixtures/SampleClass/Reset" } };

            var path = WriteXmlDoc($"""
                <member name="T:Foo.Bar">
                  <summary>See <see cref="{memberId}"/>.</summary>
                </member>
                """);
            try
            {
                // Act
                var reader = new XmlDocReader(path);
                var summary = reader.GetSummary("T:Foo.Bar", context);

                // Assert
                Assert.Equal("See [`SampleClass.Reset`](SampleClass/Reset.md).", summary);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>
    ///     Validates that a cref resolving to an intra-assembly type/member whose corresponding
    ///     <c>IsTypeEmitted</c>/<c>IsMemberEmitted</c> delegate returns <see langword="false"/>
    ///     (filtered out of the generated documentation, e.g. by visibility) falls back to the
    ///     existing code-span-only, no-link behavior.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ResolvedButNotEmittedMember_FallsBackToCodeSpanOnly()
    {
        // Arrange
        var (assembly, baseContext) = BuildFixtureLinkContext(isMemberEmitted: _ => false);
        using (assembly)
        {
            var type = assembly.MainModule.Types.First(t => t.Name == "ProtectedMembersClass");
            var method = type.Methods.First(m => m.Name == "PrivateMethod");
            var memberId = DotNetEmitter.BuildMemberId(method);

            var path = WriteXmlDoc($"""
                <member name="T:Foo.Bar">
                  <summary>See <see cref="{memberId}"/>.</summary>
                </member>
                """);
            try
            {
                // Act
                var reader = new XmlDocReader(path);
                var summary = reader.GetSummary("T:Foo.Bar", baseContext);

                // Assert: unlinked, same as the null-context baseline
                Assert.Equal("See `ProtectedMembersClass.PrivateMethod(int)`.", summary);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>
    ///     Validates that a cref to an external (out-of-assembly) type falls back to the existing
    ///     code-span-only, no-link behavior, since <see cref="CrefTargetResolver"/> cannot resolve
    ///     it.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ExternalTypeCref_FallsBackToCodeSpanOnly()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            var path = WriteXmlDoc("""
                <member name="T:Foo.Bar">
                  <summary>See <see cref="T:System.ArgumentNullException"/>.</summary>
                </member>
                """);
            try
            {
                // Act
                var reader = new XmlDocReader(path);
                var summary = reader.GetSummary("T:Foo.Bar", context);

                // Assert
                Assert.Equal("See `ArgumentNullException`.", summary);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>
    ///     Validates that an unresolved cref (the compiler's <c>!:</c> prefix), which is written as
    ///     prose rather than a code span, has its Markdown syntax characters escaped.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_UnresolvedBangCref_EscapesMarkdown()
    {
        // Arrange / Act
        var summary = RenderCrefSummary("!:M(delegate*&lt;int, void&gt;, _flag)", context: null);

        // Assert
        Assert.Equal(@"See M(delegate\*\<int, void\>, \_flag).", summary);
    }

    /// <summary>
    ///     Validates that a cref to a method with function pointer parameters reads in C# syntax: from
    ///     the method's metadata when it resolves, and with a <c>delegate*</c> placeholder for each
    ///     empty slot of the identifier when it does not, instead of empty slots or the IL name of a
    ///     conversion to a function pointer.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_FunctionPointerMethodCrefs_RenderCSharpSyntax()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            // Act
            var resolved = RenderCrefSummary("M:ApiMark.DotNet.Fixtures.FunctionPointerShapes.Store([],@,*,System.Int32)", context);
            var unresolved = RenderCrefSummary("M:Other.Native.Invoke(,System.Int32)", context: null);
            var conversion = RenderCrefSummary("M:Other.Native.op_Explicit(Other.Native)~", context: null);

            // Assert
            Assert.Equal("See `FunctionPointerShapes.Store(delegate*<int, void>[], ref delegate*<int, void>, delegate*<int, void>*, int)`.", resolved);
            Assert.Equal("See `Native.Invoke(delegate*, int)`.", unresolved);
            Assert.Equal("See `Native.explicit operator delegate*(Native)`.", conversion);
        }
    }

    /// <summary>
    ///     Validates that a cref to an explicit implementation of an interface with a nullable type
    ///     argument is labeled with the annotation the type declares, like the member's heading.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ExplicitNullableInterfaceCref_ShowsAnnotation()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            var equals = assembly.MainModule.GetType("ApiMark.DotNet.Fixtures.NullableEquatable").Methods
                .Single(m => m.Name.EndsWith(".Equals", StringComparison.Ordinal));

            // Act
            var summary = RenderCrefSummary(DotNetEmitter.BuildMemberId(equals), context);

            // Assert
            Assert.Equal("See `NullableEquatable.IEquatable<NullableEquatable?>.Equals(NullableEquatable?)`.", summary);
        }
    }

    /// <summary>
    ///     Validates that a constructor cref, written as prose, escapes every Markdown syntax
    ///     character of its type name, not only the angle brackets.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ConstructorCrefWithUnderscoreName_EscapesName()
    {
        // Arrange / Act
        var summary = RenderCrefSummary("M:Foo._Builder`1.#ctor", context: null);

        // Assert
        Assert.Equal(@"See \_Builder\<T\>.", summary);
    }

    /// <summary>
    ///     Validates that the type cell of an exception table escapes a type name that starts with an
    ///     underscore and an unresolved cref, since the cell is prose.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExceptionDetails_UnderscoreAndUnresolvedCrefs_EscapesTypes()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Run">
              <exception cref="T:Foo._Fault`1">When it faults.</exception>
              <exception cref="!:Native*Error">When native code fails.</exception>
            </member>
            """);
        try
        {
            // Act
            var types = new XmlDocReader(path).GetExceptionDetails("M:Foo.Bar.Run").Select(e => e.Type).ToList();

            // Assert
            Assert.Equal([@"\_Fault\<T\>", @"Native\*Error"], types);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that a malformed/unresolvable cref (the compiler's <c>!:</c> prefix) falls
    ///     back to the existing behavior unchanged, with a non-null link context present.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_MalformedCref_FallsBackUnchanged()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            var path = WriteXmlDoc("""
                <member name="T:Foo.Bar">
                  <summary>See <see cref="!:NotAWellFormedCrefString"/>.</summary>
                </member>
                """);
            try
            {
                // Act
                var reader = new XmlDocReader(path);
                var summary = reader.GetSummary("T:Foo.Bar", context);

                // Assert
                Assert.Equal("See NotAWellFormedCrefString.", summary);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>
    ///     Validates that a constructor cref (which <c>FormatCref</c> already renders without a
    ///     code-span wrap) is never linkified, per existing precedent, even when the constructor
    ///     resolves and is "emitted".
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ConstructorCref_FallsBackUnchanged()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            var type = assembly.MainModule.Types.First(t => t.Name == "SampleClass");
            var ctor = type.Methods.First(m => m.IsConstructor);
            var memberId = DotNetEmitter.BuildMemberId(ctor);

            var path = WriteXmlDoc($"""
                <member name="T:Foo.Bar">
                  <summary>See <see cref="{memberId}"/>.</summary>
                </member>
                """);
            try
            {
                // Act
                var readerNoContext = new XmlDocReader(path);
                var withoutContext = readerNoContext.GetSummary("T:Foo.Bar", null);
                var readerWithContext = new XmlDocReader(path);
                var withContext = readerWithContext.GetSummary("T:Foo.Bar", context);

                // Assert: identical rendering with or without a link context
                Assert.Equal(withoutContext, withContext);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>
    ///     Validates that a <c>&lt;seealso cref&gt;</c> reference honors the same link-context
    ///     resolution as <c>&lt;see cref&gt;</c>.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetRemarks_SeeAlsoResolvedEmittedType_RendersLinkedCodeSpan()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            var path = WriteXmlDoc("""
                <member name="T:Foo.Bar">
                  <remarks>Also see <seealso cref="T:ApiMark.DotNet.Fixtures.SampleClass"/>.</remarks>
                </member>
                """);
            try
            {
                // Act
                var reader = new XmlDocReader(path);
                var remarks = reader.GetRemarks("T:Foo.Bar", context);

                // Assert
                Assert.Contains("[`SampleClass`](SampleClass.md)", remarks);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>
    ///     Validates that a <c>&lt;see cref&gt;</c> element carrying an explicit display label
    ///     (e.g. <c>&lt;see cref="..."&gt;the validator&lt;/see&gt;</c>) still resolves and links
    ///     the <c>cref</c> when it refers to a resolvable, emitted intra-assembly type, wrapping
    ///     the explicit label itself in the link rather than falling back to an unlinked label.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ExplicitLabelResolvedEmittedType_RendersLinkedLabel()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            var path = WriteXmlDoc("""
                <member name="T:Foo.Bar">
                  <summary>See <see cref="T:ApiMark.DotNet.Fixtures.SampleClass">the sample class</see>.</summary>
                </member>
                """);
            try
            {
                // Act
                var reader = new XmlDocReader(path);
                var summary = reader.GetSummary("T:Foo.Bar", context);

                // Assert
                Assert.Equal("See [the sample class](SampleClass.md).", summary);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>
    ///     Validates that a <c>&lt;see cref&gt;</c> element with an explicit display label falls
    ///     back to the unlinked, explicit-label-only rendering (existing behavior) when there is
    ///     no link context, matching the no-context baseline for a cref-only reference.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ExplicitLabelNullLinkContext_RendersLabelOnlyNoLink()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>See <see cref="T:ApiMark.DotNet.Fixtures.SampleClass">the sample class</see>.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("T:Foo.Bar", null);

            // Assert
            Assert.Equal("See the sample class.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that a <c>&lt;see cref&gt;</c> element with an explicit display label falls
    ///     back to the unlinked, explicit-label-only rendering when the <c>cref</c> does not
    ///     resolve (external/malformed), preserving the existing fallback exactly.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ExplicitLabelUnresolvedCref_RendersLabelOnlyNoLink()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            var path = WriteXmlDoc("""
                <member name="T:Foo.Bar">
                  <summary>See <see cref="T:System.ArgumentNullException">the exception type</see>.</summary>
                </member>
                """);
            try
            {
                // Act
                var reader = new XmlDocReader(path);
                var summary = reader.GetSummary("T:Foo.Bar", context);

                // Assert
                Assert.Equal("See the exception type.", summary);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>
    ///     Validates that a <c>&lt;see cref&gt;</c> element with an explicit display label is
    ///     never linked when the <c>cref</c> targets a constructor, even though the constructor's
    ///     declaring type is a resolvable, emitted intra-assembly type — matching the no-label
    ///     branch's existing precedent that a constructor cref's <c>ShouldWrapInCodeSpan</c>
    ///     result (always <see langword="false"/>) is never linked.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ExplicitLabelConstructorCref_RendersLabelOnlyNoLink()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            var path = WriteXmlDoc("""
                <member name="T:Foo.Bar">
                  <summary>See <see cref="M:ApiMark.DotNet.Fixtures.SampleClass.#ctor">the constructor</see>.</summary>
                </member>
                """);
            try
            {
                // Act
                var reader = new XmlDocReader(path);
                var summary = reader.GetSummary("T:Foo.Bar", context);

                // Assert
                Assert.Equal("See the constructor.", summary);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    #endregion

    #region Cref method labels

    /// <summary>Returns the single method of a fixture type with the given name and parameter count.</summary>
    /// <param name="assembly">The fixture assembly.</param>
    /// <param name="typeName">The metadata name of the declaring type (nested types included).</param>
    /// <param name="methodName">The metadata name of the method.</param>
    /// <param name="parameterCount">The parameter count, or -1 when the name is unique.</param>
    /// <returns>The method.</returns>
    private static MethodDefinition FixtureMethod(AssemblyDefinition assembly, string typeName, string methodName, int parameterCount = -1) =>
        assembly.MainModule.GetTypes()
            .Single(t => t.Name == typeName)
            .Methods.Single(m => m.Name == methodName && (parameterCount < 0 || m.Parameters.Count == parameterCount));

    /// <summary>Renders the summary "See {cref}." of a synthetic XML doc file through a reader built without cref targets.</summary>
    /// <param name="cref">The cref identifier to reference.</param>
    /// <param name="context">The cref link context, or <see langword="null"/>.</param>
    /// <returns>The rendered single-line summary.</returns>
    private static string? RenderCrefSummary(string cref, CrefLinkContext? context)
    {
        var path = WriteXmlDoc($"""
            <member name="T:Foo.Bar">
              <summary>See <see cref="{cref}"/>.</summary>
            </member>
            """);
        try
        {
            return new XmlDocReader(path).GetSummary("T:Foo.Bar", context);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that a cref to a method of the documented assembly shows the <c>scoped</c>, <c>out</c>,
    ///     <c>ref</c>, <c>in</c>, and <c>ref readonly</c> keywords of its parameters, including the
    ///     <c>in</c>/<c>ref readonly</c> parameters of virtual and interface methods, and reads exactly
    ///     like the method's own heading.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ResolvedMethodCref_RendersReferenceKindKeywords()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            var tryExport = FixtureMethod(assembly, "CrefSignatureClass", "TryExport", 3);

            // Act
            var tryExportSummary = RenderCrefSummary(DotNetEmitter.BuildMemberId(tryExport), context);
            var swap = RenderCrefSummary(DotNetEmitter.BuildMemberId(FixtureMethod(assembly, "CrefSignatureClass", "Swap")), context);
            var measure = RenderCrefSummary(DotNetEmitter.BuildMemberId(FixtureMethod(assembly, "CrefSignatureClass", "Measure")), context);
            var peek = RenderCrefSummary(DotNetEmitter.BuildMemberId(FixtureMethod(assembly, "CrefSignatureClass", "Peek")), context);
            var observe = RenderCrefSummary(DotNetEmitter.BuildMemberId(FixtureMethod(assembly, "InParameterDevice", "Observe")), context);
            var handle = RenderCrefSummary(DotNetEmitter.BuildMemberId(FixtureMethod(assembly, "IInParameterHandler", "Handle")), context);
            var scopedRef = RenderCrefSummary(DotNetEmitter.BuildMemberId(FixtureMethod(assembly, "ScopedParameterShapes", "TakeScopedRef")), context);

            // Assert: the keywords are shown, and the label is the declaring type plus the heading
            Assert.Equal("See `CrefSignatureClass.TryExport(out ExportedFile?, out string?, CancellationToken)`.", tryExportSummary);
            Assert.Equal($"See `CrefSignatureClass.{DotNetEmitter.BuildMethodDisplayName(tryExport)}`.", tryExportSummary);
            Assert.Equal("See `CrefSignatureClass.Swap(ref int)`.", swap);
            Assert.Equal("See `CrefSignatureClass.Measure(in InParameterEvent)`.", measure);
            Assert.Equal("See `CrefSignatureClass.Peek(ref readonly InParameterEvent)`.", peek);
            Assert.Equal("See `InParameterDevice.Observe(ref readonly InParameterEvent)`.", observe);
            Assert.Equal("See `IInParameterHandler.Handle(in InParameterEvent)`.", handle);
            Assert.Equal("See `ScopedParameterShapes.TakeScopedRef(scoped ref int)`.", scopedRef);
        }
    }

    /// <summary>
    ///     Validates that a cref to a method of the documented assembly shows a nullable value type
    ///     parameter as <c>T?</c> rather than <c>Nullable&lt;T&gt;</c>, and a nullable reference type
    ///     parameter with its <c>?</c> annotation.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ResolvedMethodCref_RendersNullableValueAndReferenceTypes()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            var run = FixtureMethod(assembly, "CrefSignatureClass", "Run");
            var tryExport = FixtureMethod(assembly, "CrefSignatureClass", "TryExport", 2);

            // Act
            var runSummary = RenderCrefSummary(DotNetEmitter.BuildMemberId(run), context);
            var tryExportSummary = RenderCrefSummary(DotNetEmitter.BuildMemberId(tryExport), context);

            // Assert
            Assert.Equal("See `CrefSignatureClass.Run(ExportedFile, InParameterEvent?, int?, CancellationToken)`.", runSummary);
            Assert.Equal("See `CrefSignatureClass.TryExport(string, out string?)`.", tryExportSummary);
        }
    }

    /// <summary>
    ///     Validates that a cref to a generic method, or to a method of a nested generic type, of the
    ///     documented assembly uses the declared type-parameter names rather than <c>T</c> placeholders.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ResolvedGenericMethodCref_UsesDeclaredTypeParameterNames()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            // Act
            var map = RenderCrefSummary(DotNetEmitter.BuildMemberId(FixtureMethod(assembly, "CrefSignatureClass", "Map")), context);
            var tryTake = RenderCrefSummary(DotNetEmitter.BuildMemberId(FixtureMethod(assembly, "Buffer`1", "TryTake")), context);

            // Assert
            Assert.Equal("See `CrefSignatureClass.Map<TSource>(TSource[], out TSource?)`.", map);
            Assert.Equal("See `Buffer<TItem>.TryTake(out TItem?)`.", tryTake);
        }
    }

    /// <summary>
    ///     Validates that a cref to a method of the documented assembly shows a <c>params</c> array
    ///     and a by-reference array parameter as its heading does, and a <c>params</c> span, which the
    ///     compiler marks implicitly scoped, with only the <c>params</c> keyword.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ResolvedParamsMethodCref_RendersParamsKeyword()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            // Act
            var sum = RenderCrefSummary(DotNetEmitter.BuildMemberId(FixtureMethod(assembly, "CrefSignatureClass", "Sum")), context);
            var fill = RenderCrefSummary(DotNetEmitter.BuildMemberId(FixtureMethod(assembly, "CrefSignatureClass", "Fill")), context);
            var paramsSpan = RenderCrefSummary(DotNetEmitter.BuildMemberId(FixtureMethod(assembly, "ScopedParameterShapes", "TakeParamsSpan")), context);

            // Assert
            Assert.Equal("See `CrefSignatureClass.Sum(params int[])`.", sum);
            Assert.Equal("See `CrefSignatureClass.Fill(ref int[])`.", fill);
            Assert.Equal("See `ScopedParameterShapes.TakeParamsSpan(params ReadOnlySpan<int>)`.", paramsSpan);
        }
    }

    /// <summary>
    ///     Validates that a cref to an operator of the documented assembly is labeled with the
    ///     operator's heading (<c>implicit operator double(…)</c>, <c>operator +(…)</c>), so two
    ///     conversion operators from the same source type get different labels.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ResolvedOperatorCref_RendersHeadingName()
    {
        // Arrange: two implicit conversions from OperatorsStruct, to double and to Wrapped
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            var conversions = assembly.MainModule.Types.Single(t => t.Name == "OperatorsStruct").Methods
                .Where(m => m.Name == "op_Implicit")
                .ToList();
            var toDouble = conversions.Single(m => m.ReturnType.FullName == "System.Double");
            var toWrapped = conversions.Single(m => m.ReturnType.Name == "Wrapped");
            var addition = FixtureMethod(assembly, "OperatorsStruct", "op_Addition");

            // Act
            var toDoubleSummary = RenderCrefSummary(DotNetEmitter.BuildMemberId(toDouble), context);
            var toWrappedSummary = RenderCrefSummary(DotNetEmitter.BuildMemberId(toWrapped), context);
            var additionSummary = RenderCrefSummary(DotNetEmitter.BuildMemberId(addition), context);

            // Assert: each label is the declaring type plus the operator's own heading
            Assert.Equal("See `OperatorsStruct.implicit operator double(OperatorsStruct)`.", toDoubleSummary);
            Assert.Equal($"See `OperatorsStruct.{DotNetEmitter.BuildMethodDisplayName(toWrapped)}`.", toWrappedSummary);
            Assert.NotEqual(toDoubleSummary, toWrappedSummary);
            Assert.Equal("See `OperatorsStruct.operator +(OperatorsStruct, OperatorsStruct)`.", additionSummary);
            Assert.Equal($"See `OperatorsStruct.{DotNetEmitter.BuildMethodDisplayName(addition)}`.", additionSummary);
        }
    }

    /// <summary>
    ///     Validates that a cref to a checked operator, a checked explicit conversion, or the unsigned
    ///     right shift operator of the documented assembly is labeled with that operator's heading
    ///     (<c>operator checked +(…)</c>, <c>explicit operator checked byte(…)</c>,
    ///     <c>operator &gt;&gt;&gt;(…)</c>), so a checked operator and its unchecked counterpart get
    ///     different labels.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ResolvedCheckedOperatorCref_RendersHeadingName()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            var operators = assembly.MainModule.Types.Single(t => t.Name == "CheckedOperatorsStruct").Methods;
            var checkedAddition = operators.Single(m => m.Name == "op_CheckedAddition");
            var addition = operators.Single(m => m.Name == "op_Addition");
            var checkedExplicit = operators.Single(m => m.Name == "op_CheckedExplicit");
            var shift = operators.Single(m => m.Name == "op_UnsignedRightShift");

            // Act
            var checkedAdditionSummary = RenderCrefSummary(DotNetEmitter.BuildMemberId(checkedAddition), context);
            var additionSummary = RenderCrefSummary(DotNetEmitter.BuildMemberId(addition), context);
            var checkedExplicitSummary = RenderCrefSummary(DotNetEmitter.BuildMemberId(checkedExplicit), context);
            var shiftSummary = RenderCrefSummary(DotNetEmitter.BuildMemberId(shift), context);

            // Assert: each label is the declaring type plus the operator's own heading
            Assert.Equal(
                "See `CheckedOperatorsStruct.operator checked +(CheckedOperatorsStruct, CheckedOperatorsStruct)`.",
                checkedAdditionSummary);
            Assert.Equal($"See `CheckedOperatorsStruct.{DotNetEmitter.BuildMethodDisplayName(checkedAddition)}`.", checkedAdditionSummary);
            Assert.NotEqual(additionSummary, checkedAdditionSummary);
            Assert.Equal("See `CheckedOperatorsStruct.explicit operator checked byte(CheckedOperatorsStruct)`.", checkedExplicitSummary);
            Assert.Equal($"See `CheckedOperatorsStruct.{DotNetEmitter.BuildMethodDisplayName(checkedExplicit)}`.", checkedExplicitSummary);
            Assert.Equal("See `CheckedOperatorsStruct.operator >>>(CheckedOperatorsStruct, int)`.", shiftSummary);
            Assert.Equal($"See `CheckedOperatorsStruct.{DotNetEmitter.BuildMethodDisplayName(shift)}`.", shiftSummary);
        }
    }

    /// <summary>
    ///     Validates that a cref to an explicit interface implementation of the documented assembly
    ///     is labeled with the implementation's own heading rather than the <c>#</c>-separated
    ///     identifier name.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ResolvedExplicitInterfaceCref_RendersHeadingName()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            var wrap = assembly.MainModule.Types.Single(t => t.Name == "GenericOverrideClass").Methods
                .Single(m => m.Name.EndsWith(".Wrap", StringComparison.Ordinal));

            // Act
            var summary = RenderCrefSummary(DotNetEmitter.BuildMemberId(wrap), context);

            // Assert
            Assert.Equal($"See `GenericOverrideClass.{DotNetEmitter.BuildMethodDisplayName(wrap)}`.", summary);
            Assert.DoesNotContain("#", summary, StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     Validates that a cref to a parameterless method of the documented assembly (whose
    ///     identifier has no parameter list) is resolved too: it uses the declared type-parameter
    ///     names and keeps the bare name without empty parentheses.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ResolvedParameterlessMethodCref_UsesDeclaredTypeParameterNames()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            var create = FixtureMethod(assembly, "CrefSignatureClass", "Create");
            var clear = FixtureMethod(assembly, "Buffer`1", "Clear");

            // Act
            var createSummary = RenderCrefSummary(DotNetEmitter.BuildMemberId(create), context);
            var clearSummary = RenderCrefSummary(DotNetEmitter.BuildMemberId(clear), context);
            var createUnresolved = RenderCrefSummary(DotNetEmitter.BuildMemberId(create), null);

            // Assert: the identifier has no parameter list; the resolved label has the real names
            Assert.Equal("M:ApiMark.DotNet.Fixtures.CrefSignatureClass.Create``1", DotNetEmitter.BuildMemberId(create));
            Assert.Equal("See `CrefSignatureClass.Create<TResult>`.", createSummary);
            Assert.Equal("See `Buffer<TItem>.Clear`.", clearSummary);
            Assert.Equal("See `CrefSignatureClass.Create<T>`.", createUnresolved);
        }
    }

    /// <summary>
    ///     Validates that a cref to an indexer is labeled <c>Type.Item[...]</c> with its parameter types in
    ///     brackets, matching the indexer's heading, whether or not it resolves: a resolved indexer is
    ///     labeled from metadata, an unresolved one from its identifier.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_IndexerCref_ListsParameterTypes()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            // Act
            var resolved = RenderCrefSummary("P:ApiMark.DotNet.Fixtures.CrefLinkingClass.Item(System.Int32)", context);
            var unresolved = RenderCrefSummary("P:Ext.Lib.Item(System.String,System.Int32[])", null);

            // Assert
            Assert.Equal("See `CrefLinkingClass.Item[int]`.", resolved);
            Assert.Equal("See `Lib.Item[string, int[]]`.", unresolved);
        }
    }

    /// <summary>
    ///     Validates that a by-reference parameter of a cref that cannot be resolved (an external
    ///     member) is shown with the general <c>ref</c> keyword rather than silently dropped.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_UnresolvedByRefCref_RendersRefKeyword()
    {
        // Arrange / Act
        var tryParse = RenderCrefSummary("M:Ext.Lib.TryParse(System.String,System.Int32@)", null);
        var fill = RenderCrefSummary("M:Ext.Lib.Fill(System.Int32[]@,System.Byte*@)", null);

        // Assert
        Assert.Equal("See `Lib.TryParse(string, ref int)`.", tryParse);
        Assert.Equal("See `Lib.Fill(ref int[], ref byte*)`.", fill);
    }

    /// <summary>
    ///     Validates that the array parameters of a cref that cannot be resolved list their rank
    ///     specifiers in C# order, outermost array first, although the identifier lists them
    ///     element-first.
    /// </summary>
    [Fact]
    public void XmlDocReader_FormatCref_UnresolvedJaggedArrayParameter_UsesCSharpRankOrder()
    {
        // Arrange / Act
        var jagged = RenderCrefSummary("M:Ext.Lib.Take(System.Int32[0:,0:][],System.String[0:,0:][][0:,0:,0:])", null);
        var plain = RenderCrefSummary("M:Ext.Lib.Plain(System.Int32[0:,0:],System.Int32[][])", null);

        // Assert
        Assert.Equal("See `Lib.Take(int[][,], string[,,][][,])`.", jagged);
        Assert.Equal("See `Lib.Plain(int[,], int[][])`.", plain);
    }

    /// <summary>
    ///     Validates that a <c>System.Nullable{X}</c> parameter of a cref that cannot be resolved is
    ///     shown as <c>X?</c> at any nesting depth, including array elements and by-reference
    ///     parameters.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_UnresolvedNullableCref_RendersQuestionMark()
    {
        // Arrange / Act
        var summary = RenderCrefSummary(
            "M:Ext.Lib.Run(System.Nullable{System.Int32},System.Collections.Generic.List{System.Nullable{System.Double}},System.Nullable{System.Int64}[],System.Nullable{``0}@)",
            null);

        // Assert
        Assert.Equal("See `Lib.Run(int?, List<double?>, long?[], ref T?)`.", summary);
    }

    /// <summary>
    ///     Validates that an operator cref that cannot be resolved is named by its C# operator name,
    ///     with a conversion operator's target type taken from the identifier's <c>~</c> return
    ///     suffix rather than shown as a parameter, so two conversions from the same source type
    ///     get different labels; an ordinary method whose name merely starts with <c>op_</c> keeps it.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_UnresolvedOperatorCref_RendersCSharpOperatorName()
    {
        // Arrange / Act
        var toDouble = RenderCrefSummary("M:Ext.Lib.op_Implicit(Ext.Lib)~System.Double", null);
        var toNullable = RenderCrefSummary("M:Ext.Lib.op_Explicit(Ext.Lib)~System.Nullable{System.Int32}", null);
        var addition = RenderCrefSummary("M:Ext.Lib.op_Addition(Ext.Lib,Ext.Lib)", null);
        var ordinary = RenderCrefSummary("M:Ext.Lib.op_Custom(System.Int32)", null);

        // Assert
        Assert.Equal("See `Lib.implicit operator double(Lib)`.", toDouble);
        Assert.Equal("See `Lib.explicit operator int?(Lib)`.", toNullable);
        Assert.Equal("See `Lib.operator +(Lib, Lib)`.", addition);
        Assert.Equal("See `Lib.op_Custom(int)`.", ordinary);
    }

    /// <summary>
    ///     Validates that a checked operator, checked explicit conversion, unsigned right shift, or
    ///     C# 14 compound-assignment or increment operator cref that cannot be resolved is named by
    ///     its C# operator syntax, with a checked conversion's target type taken from the
    ///     identifier's <c>~</c> return suffix.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_UnresolvedCheckedOperatorCref_RendersCSharpOperatorName()
    {
        // Arrange / Act
        var checkedAddition = RenderCrefSummary("M:Ext.Lib.op_CheckedAddition(Ext.Lib,Ext.Lib)", null);
        var checkedExplicit = RenderCrefSummary("M:Ext.Lib.op_CheckedExplicit(Ext.Lib)~System.Byte", null);
        var shift = RenderCrefSummary("M:Ext.Lib.op_UnsignedRightShift(Ext.Lib,System.Int32)", null);
        var additionAssignment = RenderCrefSummary("M:Ext.Lib.op_AdditionAssignment(System.Int32)", null);
        var checkedIncrement = RenderCrefSummary("M:Ext.Lib.op_CheckedIncrementAssignment", null);

        // Assert
        Assert.Equal("See `Lib.operator checked +(Lib, Lib)`.", checkedAddition);
        Assert.Equal("See `Lib.explicit operator checked byte(Lib)`.", checkedExplicit);
        Assert.Equal("See `Lib.operator >>>(Lib, int)`.", shift);
        Assert.Equal("See `Lib.operator +=(int)`.", additionAssignment);
        Assert.Equal("See `Lib.operator checked ++`.", checkedIncrement);
    }

    /// <summary>
    ///     Validates that a cref to an explicit interface implementation that cannot be resolved (a
    ///     member of another assembly) names the interface in C# syntax before the member, reversing
    ///     the compiler's <c>#</c> and <c>{}</c> escape: a method of a closed generic interface, a
    ///     generic method, a member of a nested generic interface, a property, an indexer, an explicit
    ///     operator, and an explicit conversion, whose direction keyword comes before the interface.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_UnresolvedExplicitInterfaceCref_RendersCSharpInterfaceName()
    {
        // Arrange / Act
        var method = RenderCrefSummary("M:Ext.Impl.Ext#IG{System#Int32,System#String}#Run(System.Int32)", null);
        var generic = RenderCrefSummary("M:Ext.Impl.Ext#IShape{System#Int32}#Map``1(``0)", null);
        var nested = RenderCrefSummary("M:Ext.Impl.Ext#Outer{System#String}#Inner{System#Int32}#INested{System#Int64}#Combine(System.String,System.Int32)", null);
        var property = RenderCrefSummary("P:Ext.Impl.Ext#IFoo#Value", null);
        var indexer = RenderCrefSummary("P:Ext.Impl.Ext#IFoo#Item(System.Int32)", null);
        var addition = RenderCrefSummary("M:Ext.Vector.System#Numerics#IAdditionOperators{Ext#Vector,Ext#Vector,Ext#Vector}#op_CheckedAddition(Ext.Vector,Ext.Vector)", null);
        var conversion = RenderCrefSummary("M:Ext.Shape.Ext#IConv{Ext#Shape}#op_Implicit(System.Int32)~Ext.Shape", null);

        // Assert
        Assert.Equal("See `Impl.IG<int, string>.Run(int)`.", method);
        Assert.Equal("See `Impl.IShape<int>.Map<T>(T)`.", generic);
        Assert.Equal("See `Impl.Outer<string>.Inner<int>.INested<long>.Combine(string, int)`.", nested);
        Assert.Equal("See `Impl.IFoo.Value`.", property);
        Assert.Equal("See `Impl.IFoo.Item[int]`.", indexer);
        Assert.Equal("See `Vector.IAdditionOperators<Vector, Vector, Vector>.operator checked +(Vector, Vector)`.", addition);
        Assert.Equal("See `Shape.implicit IConv<Shape>.operator Shape(int)`.", conversion);
    }

    /// <summary>
    ///     Validates that a conversion operator cref of a generic type nested in a generic type that
    ///     cannot be resolved names its target type by the identifier position's real owner: a
    ///     conversion to the nested type's own parameter (<c>`1</c>) reads <c>T2</c> and one to the
    ///     enclosing type's parameter (<c>`0</c>) reads <c>T1</c>, the same names the declaring type
    ///     and the constructed nested source type show.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_UnresolvedNestedGenericConversionCref_NamesInnerTypeParameter()
    {
        // Arrange / Act
        var toInner = RenderCrefSummary("M:Ext.Outer`1.Inner`1.op_Implicit(Ext.Outer{`0}.Inner{`1})~`1", null);
        var toOuter = RenderCrefSummary("M:Ext.Outer`1.Inner`1.op_Explicit(Ext.Outer{`0}.Inner{`1})~`0", null);

        // Assert
        Assert.Equal("See `Inner<T2>.implicit operator T2(Outer<T1>.Inner<T2>)`.", toInner);
        Assert.Equal("See `Inner<T2>.explicit operator T1(Outer<T1>.Inner<T2>)`.", toOuter);
    }

    /// <summary>
    ///     Validates that a method or type cref of a generic type nested in a generic type that cannot
    ///     be resolved numbers the enclosing type's parameter, the nested type's parameter, and the
    ///     method's own parameter in one sequence, and shows a constructed nested parameter type,
    ///     closed or open, generic or not, with every type's own arguments.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_UnresolvedNestedGenericMethodCref_NamesEachTypeParameter()
    {
        // Arrange / Act
        var put = RenderCrefSummary("M:Ext.Outer`1.Inner`1.Put(`0,`1)", null);
        var map = RenderCrefSummary("M:Ext.Outer`1.Inner`1.Map``1(``0,`1,`0)", null);
        var copyFrom = RenderCrefSummary("M:Ext.Outer`1.Inner`1.CopyFrom(Ext.Outer{System.Int32}.Inner{System.String})", null);
        var take = RenderCrefSummary("M:Ext.Outer`1.Plain.Take(Ext.Outer{`0}.Plain,`0)", null);
        var listOfInner = RenderCrefSummary("M:Ext.Outer`1.Inner`1.AddAll(System.Collections.Generic.List{Ext.Outer{`0}.Inner{`1}}[],Ext.Outer{`0}.Inner{`1}@)", null);
        var type = RenderCrefSummary("T:Ext.Outer`1.Inner`1", null);

        // Assert
        Assert.Equal("See `Inner<T2>.Put(T1, T2)`.", put);
        Assert.Equal("See `Inner<T2>.Map<T3>(T3, T2, T1)`.", map);
        Assert.Equal("See `Inner<T2>.CopyFrom(Outer<int>.Inner<string>)`.", copyFrom);
        Assert.Equal("See `Plain.Take(Outer<T>.Plain, T)`.", take);
        Assert.Equal("See `Inner<T2>.AddAll(List<Outer<T1>.Inner<T2>>[], ref Outer<T1>.Inner<T2>)`.", listOfInner);
        Assert.Equal("See `Inner<T2>`.", type);
    }

    /// <summary>
    ///     Validates that a cref of a generic type nested two levels deep that cannot be resolved
    ///     names the parameter of every enclosing level, including a two-parameter enclosing type,
    ///     and that a constructor cref (shown as prose) uses the same numbering.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_UnresolvedThreeLevelNestedGenericCref_NamesEachTypeParameter()
    {
        // Arrange / Act
        var fill = RenderCrefSummary("M:Ext.Outer`1.Inner`1.Leaf`1.Fill``1(`0,`1,`2,``0)", null);
        var toLeaf = RenderCrefSummary("M:Ext.Outer`1.Inner`1.Leaf`1.op_Implicit(Ext.Outer{`0}.Inner{`1}.Leaf{`2})~`2", null);
        var pairItem = RenderCrefSummary("M:Ext.Pair`2.Item`1.Go(`0,`1,`2)", null);
        var constructor = RenderCrefSummary("M:Ext.Outer`1.Inner`1.#ctor(`0,`1)", null);

        // Assert
        Assert.Equal("See `Leaf<T3>.Fill<T4>(T1, T2, T3, T4)`.", fill);
        Assert.Equal("See `Leaf<T3>.implicit operator T3(Outer<T1>.Inner<T2>.Leaf<T3>)`.", toLeaf);
        Assert.Equal("See `Item<T3>.Go(T1, T2, T3)`.", pairItem);
        Assert.Equal("See Inner\\<T2\\>.", constructor);
    }

    /// <summary>
    ///     Validates that a cref of a generic method of a generic type that cannot be resolved gives
    ///     the type's and the method's type parameters different names (they used to both read
    ///     <c>T</c>), while a cref with a single type parameter keeps the conventional <c>T</c>.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_UnresolvedGenericTypeAndMethodCref_KeepsTypeParametersDistinct()
    {
        // Arrange / Act
        var map = RenderCrefSummary("M:Ext.Box`1.Map``1(`0,``0)", null);
        var add = RenderCrefSummary("M:System.Collections.Generic.List`1.Add(`0)", null);

        // Assert
        Assert.Equal("See `Box<T1>.Map<T2>(T1, T2)`.", map);
        Assert.Equal("See `List<T>.Add(T)`.", add);
    }

    /// <summary>
    ///     Validates that a malformed cref that cannot be resolved and declares absurd generic arities
    ///     (each <see cref="int.MaxValue"/>, whose sum overflows an <see cref="int"/>) is rendered
    ///     without an exception, its arities clamped to a fixed cap, and that an arity too large
    ///     for an <see cref="int"/> is treated as no arity.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_UnresolvedOverflowingArityCref_ClampsArityWithoutException()
    {
        // Arrange
        string? type = null;
        string? method = null;
        string? huge = null;

        // Act
        var exception = Record.Exception(() =>
        {
            type = RenderCrefSummary("T:Ext.A`2147483647.B`2147483647.C`1", null);
            method = RenderCrefSummary("M:Ext.A`2147483647.B`1.Go``2(``0)", null);
            huge = RenderCrefSummary("M:Ext.Huge`99999999999.Go", null);
        });

        // Assert: the enclosing arities are clamped to 64, so C's own parameter is position 64
        Assert.Null(exception);
        Assert.Equal("See `C<T65>`.", type);
        Assert.Equal("See `B<T65>.Go<T65, T66>(T65)`.", method);
        Assert.Equal("See `Huge.Go`.", huge);
    }

    /// <summary>
    ///     Validates that a type-parameter position of an unresolved cref that its identifier's
    ///     arities do not declare (a malformed identifier) is given the numbered name of its place
    ///     in the sequence without an exception, even at <see cref="int.MaxValue"/>, where two such
    ///     positions may share a name.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_UnresolvedOutOfRangePositionCref_UsesNumberedName()
    {
        // Arrange / Act
        var outOfRange = RenderCrefSummary("M:Ext.Outer`1.Inner`1.Go(`5,``3)", null);
        var maximum = RenderCrefSummary("M:Ext.Box`1.Go(`2147483647,``2147483647)", null);

        // Assert: `5 is position 5 and ``3 is position 2 + 3 = 5, so both read T6
        Assert.Equal("See `Inner<T2>.Go(T6, T6)`.", outOfRange);
        Assert.Equal("See `Box<T>.Go(T2147483648, T2147483649)`.", maximum);
    }

    /// <summary>
    ///     Validates that a type-parameter position of an unresolved cref that is not a plain number
    ///     (signed, or too large for an <see cref="int"/>) is not treated as a position, so it keeps
    ///     its raw identifier text instead of borrowing the name of a real position.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_UnresolvedSignedPositionCref_KeepsRawText()
    {
        // Arrange / Act
        var signed = RenderCrefSummary("M:Ext.Outer`1.Inner`1.Go(``-1,`+0,`99999999999,`1)", null);

        // Assert: only `1 is a position; the code span fence outgrows the raw backticks
        Assert.Equal("See ```Inner<T2>.Go(``-1, `+0, `99999999999, T2)```.", signed);
    }

    /// <summary>
    ///     Validates that a cref, written exactly as the compiler writes it, to a conversion operator
    ///     or method of a generic type nested in a generic type of the documented assembly resolves
    ///     and is labeled from metadata with the declared type-parameter names.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ResolvedNestedGenericCref_UsesDeclaredTypeParameterNames()
    {
        // Arrange: the identifiers are the compiler's (see the fixture's XML documentation file),
        // not ones rebuilt by DotNetEmitter, so a mismatch in either builder fails here
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            var slot = assembly.MainModule.GetTypes().Single(t => t.Name == "Slot`1");
            var toInner = slot.Methods.Single(m => m.Name == "op_Implicit");

            // Act
            var toInnerSummary = RenderCrefSummary(
                "M:ApiMark.DotNet.Fixtures.CrefNestedHost`1.Slot`1.op_Implicit(ApiMark.DotNet.Fixtures.CrefNestedHost{`0}.Slot{`1})~`1",
                context);
            var toLeafSummary = RenderCrefSummary(
                "M:ApiMark.DotNet.Fixtures.CrefNestedHost`1.Slot`1.Cell`1.op_Implicit(ApiMark.DotNet.Fixtures.CrefNestedHost{`0}.Slot{`1}.Cell{`2})~`2",
                context);
            var putSummary = RenderCrefSummary("M:ApiMark.DotNet.Fixtures.CrefNestedHost`1.Slot`1.Put(`0,`1)", context);
            var mapSummary = RenderCrefSummary("M:ApiMark.DotNet.Fixtures.CrefNestedHost`1.Slot`1.Map``1(``0,`1,`0)", context);

            // Assert: the conversion reads like its own heading, with the declared names
            Assert.Equal($"See `Slot<TInner>.{DotNetEmitter.BuildMethodDisplayName(toInner)}`.", toInnerSummary);
            Assert.Equal("See `Slot<TInner>.implicit operator TInner(CrefNestedHost<TOuter>.Slot<TInner>)`.", toInnerSummary);
            Assert.Contains("`Slot<TInner>.implicit operator TInner(", toInnerSummary, StringComparison.Ordinal);
            Assert.Contains("`Cell<TLeaf>.implicit operator TLeaf(", toLeafSummary, StringComparison.Ordinal);
            Assert.Equal("See `Slot<TInner>.Put(TOuter, TInner)`.", putSummary);
            Assert.Equal("See `Slot<TInner>.Map<TResult>(TResult, TInner, TOuter)`.", mapSummary);
        }
    }

    /// <summary>
    ///     Validates that a reader built with the documented assembly's cref targets labels a method
    ///     cref from its metadata even through the public accessor (no link context), and never
    ///     produces a link — the single-file output path.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ReaderWithCrefTargets_NoContext_RendersResolvedLabelWithoutLink()
    {
        // Arrange
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var tryExport = FixtureMethod(assembly, "CrefSignatureClass", "TryExport", 3);
        var path = WriteXmlDoc($"""
            <member name="T:Foo.Bar">
              <summary>See <see cref="{DotNetEmitter.BuildMemberId(tryExport)}"/> and <see cref="T:ApiMark.DotNet.Fixtures.ExportedFile"/>.</summary>
            </member>
            """);
        try
        {
            var reader = new XmlDocReader(path, null, null, new CrefTargetResolver(assembly));

            // Act
            var summary = reader.GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal("See `CrefSignatureClass.TryExport(out ExportedFile?, out string?, CancellationToken)` and `ExportedFile`.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that crefs to C# 14 extension members are labeled after the static class and the
    ///     member's receiver when written in extension syntax (the member's ID), and from the implementation
    ///     method's metadata when written in static-call syntax.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ExtensionMemberCrefs_LabelsByStaticClassAndReceiver()
    {
        // Arrange — the fixture's real documentation of ExtensionCrefConsumer
        using var assembly = AssemblyDefinition.ReadAssembly(FixturePaths.GetFixtureDll());
        var reader = new XmlDocReader(FixturePaths.GetFixtureXmlDoc(), null, null, new CrefTargetResolver(assembly));

        // Act
        var summary = reader.GetSummary("T:ApiMark.DotNet.Fixtures.ExtensionBlocks.ExtensionCrefConsumer");

        // Assert
        Assert.Equal(
            "Refers to the extension members of `ExtensionBlockShapes`: the method " +
            "`ExtensionBlockShapes.extension(ExtensionReceiver).Add(int)`, the property " +
            "`ExtensionBlockShapes.extension(ExtensionReceiver).Doubled`, and the implementation methods " +
            "`ExtensionBlockShapes.Add(ExtensionReceiver, int)` and `ExtensionBlockShapes.get_Doubled(ExtensionReceiver)`; " +
            "and the same-named properties `ExtensionBlockShapes.extension(string?).Size` and " +
            "`ExtensionBlockShapes.extension(ref int).Size`.",
            summary);
    }

    /// <summary>
    ///     Validates that a cref to an extension member of another assembly, whose ID names the compiler's
    ///     grouping type, is labeled after the static class without the grouping segment.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_UnresolvedExtensionMemberCref_DropsGroupingSegment()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>See <see cref="M:Other.Lib.Ext.&lt;G&gt;$4AA5DD2C77F2F1A85B731351B13F83E7.Count(System.Int32)"/> and <see cref="P:Other.Lib.Ext.&lt;G&gt;$E09FCB5EB13C1AE2FC524F6744DE5322`1.Items"/>.</summary>
            </member>
            """);
        try
        {
            var reader = new XmlDocReader(path);

            // Act
            var summary = reader.GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal("See `Ext.Count(int)` and `Ext.Items`.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that a cref to a generic method of a generic extension block of another assembly lists
    ///     the block's type parameters before the method's own, as the compiler's implementation method
    ///     declares them, so every placeholder in the label is declared; a non-generic method of a generic
    ///     block gets the block's placeholder, and an operator gets no type-argument list.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_UnresolvedGenericExtensionMemberCref_DeclaresBlockTypeParameters()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>See <see cref="M:Other.Lib.Exts.&lt;G&gt;$E09FCB5EB13C1AE2FC524F6744DE5322`2.GetOr``1(`0,``0)"/>, <see cref="M:Other.Lib.Exts.&lt;G&gt;$E09FCB5EB13C1AE2FC524F6744DE5322`1.Count(`0)"/>, and <see cref="M:Other.Lib.Exts.&lt;G&gt;$E09FCB5EB13C1AE2FC524F6744DE5322`1.op_Addition(`0,`0)"/>.</summary>
            </member>
            """);
        try
        {
            var reader = new XmlDocReader(path);

            // Act
            var summary = reader.GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal("See `Exts.GetOr<T1, T2, T3>(T1, T3)`, `Exts.Count<T>(T)`, and `Exts.operator +(T, T)`.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    #endregion

    #region Inline parameter, type-parameter, and keyword references

    /// <summary>
    ///     Validates that <c>paramref</c>, <c>typeparamref</c>, and <c>langword</c> references are rendered
    ///     as inline code spans by every prose reader (summary, returns, remarks, param, typeparam,
    ///     exception, and example).
    /// </summary>
    [Fact]
    public void XmlDocReader_ProseReaders_ParamrefTypeparamrefAndLangword_RenderAsInlineCode()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Run``1(System.String,``0)">
              <summary>Runs <paramref name="name"/> as <typeparamref name="T"/> or <see langword="null"/>.</summary>
              <typeparam name="T">Type of <paramref name="value"/>, never <see langword="null"/>.</typeparam>
              <param name="name">The <typeparamref name="T"/> name; <see langword="null"/> is invalid.</param>
              <returns>The <paramref name="name"/> or <see langword="null"/>.</returns>
              <exception cref="T:System.ArgumentNullException">When <paramref name="name"/> is <see langword="null"/>.</exception>
              <remarks>See <paramref name="name"/> as <typeparamref name="T"/>; <see langword="true"/>.</remarks>
              <example>Use <paramref name="name"/> with <see langword="null"/>.</example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            const string id = "M:Foo.Bar.Run``1(System.String,``0)";

            // Assert
            Assert.Equal("Runs `name` as `T` or `null`.", reader.GetSummary(id));
            Assert.Equal("The `name` or `null`.", reader.GetReturns(id));
            Assert.Equal("See `name` as `T`; `true`.", reader.GetRemarks(id));
            Assert.Equal("The `T` name; `null` is invalid.", reader.GetParams(id).Single().Description);
            Assert.Equal("Type of `value`, never `null`.", reader.GetTypeParameters(id, null).Single().Description);
            Assert.Equal("When `name` is `null`.", reader.GetExceptionDetails(id).Single().Description);
            var example = reader.GetExampleParts(id).Single();
            Assert.Equal("Use `name` with `null`.", example.Content);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that a <c>langword</c> reference inside a single-line table-cell summary stays a pipe-safe code span.</summary>
    [Fact]
    public void XmlDocReader_GetSummary_LangwordWithPipeSummary_StaysSingleLineCodeSpan()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>Use <see langword="true"/> or <see langword="false"/>
              to choose.</summary>
            </member>
            """);
        try
        {
            // Act
            var summary = new XmlDocReader(path).GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal("Use `true` or `false` to choose.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates that a method cref with a parameter list keeps the C# short parameter types in its link text.</summary>
    [Fact]
    public void XmlDocReader_GetSummary_SeeCrefToOverload_KeepsSignatureInCodeSpan()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>See <see cref="M:Foo.Bar.Go(System.String,System.Action)"/>, <see cref="M:Foo.Bar.Go``1(System.String,System.Func{``0})"/>, <see cref="M:Foo.Bar.Go(System.Int32[])"/> and <see cref="M:Foo.Bar.Stop"/>.</summary>
            </member>
            """);
        try
        {
            // Act
            var summary = new XmlDocReader(path).GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal("See `Bar.Go(string, Action)`, `Bar.Go<T>(string, Func<T>)`, `Bar.Go(int[])` and `Bar.Stop`.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    #endregion

    /// <summary>
    ///     Validates that a cref to a property or event that explicitly implements an interface member is
    ///     labeled like its heading, with the interface in C# syntax, rather than with the escaped
    ///     identifier (<c>ApiMark#DotNet#Fixtures#IIndexerSource#Item</c>).
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_ResolvedExplicitPropertyCref_RendersDisplayName()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            // Act
            var indexer = RenderCrefSummary("P:ApiMark.DotNet.Fixtures.ExplicitIndexerClass.ApiMark#DotNet#Fixtures#IIndexerSource#Item(System.Int32)", context);
            var changed = RenderCrefSummary("E:ApiMark.DotNet.Fixtures.ExplicitNestedImpl.ApiMark#DotNet#Fixtures#NestedInterfaceHost{System#String}#Inner{System#Int32}#INested{System#Int64}#Changed", context);

            // Assert
            Assert.Equal("See `ExplicitIndexerClass.IIndexerSource.Item[int]`.", indexer);
            Assert.Equal("See `ExplicitNestedImpl.NestedInterfaceHost<string>.Inner<int>.INested<long>.Changed`.", changed);
        }
    }

    #region Doc prose headings and XML-escaped characters

    /// <summary>
    ///     Validates that ATX heading lines in remarks get a backslash before their first number sign,
    ///     so they render as paragraph text rather than headings the page's anchors do not know.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetRemarks_HeadingLines_RenderAsText()
    {
        // Arrange: remarks with an H1 and an H2 line between text lines
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>
                Intro.
                # Usage
                Call it.
                ## Process
                Then wait.
              </remarks>
            </member>
            """);
        try
        {
            // Act
            var remarks = new XmlDocReader(path).GetRemarks("T:Foo.Bar");

            // Assert
            Assert.Equal("Intro.\n\\# Usage\nCall it.\n\\## Process\nThen wait.", remarks);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that a line of hyphens or equals signs under remarks text gets a backslash, so it
    ///     cannot turn the text above it into a setext heading.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetRemarks_SetextUnderline_RendersAsText()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>
                Title
                ---
                Other title
                ===
                Body.
              </remarks>
            </member>
            """);
        try
        {
            // Act
            var remarks = new XmlDocReader(path).GetRemarks("T:Foo.Bar");

            // Assert
            Assert.Equal("Title\n\\---\nOther title\n\\===\nBody.", remarks);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that a single-line summary, a parameter description, and an example's prose that
    ///     start with a heading opening get a backslash before the number sign.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_HeadingOpening_RendersAsText()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Go(System.Int32)">
              <summary># Starts like a heading.</summary>
              <param name="x">## Also like a heading.</param>
              <example># Steps<code>var x = 1;</code></example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("M:Foo.Bar.Go(System.Int32)");
            var parameter = Assert.Single(reader.GetParams("M:Foo.Bar.Go(System.Int32)"));
            var example = reader.GetExampleParts("M:Foo.Bar.Go(System.Int32)");

            // Assert
            Assert.Equal(@"\# Starts like a heading.", summary);
            Assert.Equal(@"\## Also like a heading.", parameter.Description);
            Assert.Equal((false, @"\# Steps"), example[0]);
            Assert.Equal((true, "var x = 1;"), example[1]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that XML-escaped angle brackets in a summary render literally (backslash-escaped),
    ///     so a generic name such as <c>List&lt;T&gt;</c> is not dropped as an HTML tag.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_XmlEscapedAngleBrackets_RenderLiterally()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>Returns a List&lt;T&gt; when a &gt; b.</summary>
            </member>
            """);
        try
        {
            // Act
            var summary = new XmlDocReader(path).GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal(@"Returns a List\<T\> when a \> b.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that an XML-escaped HTML heading tag in remarks renders as text rather than as a raw
    ///     HTML heading, and that an XML heading element keeps only its text.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetRemarks_EscapedHtmlHeading_RendersAsText()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>&lt;h2&gt;Raw&lt;/h2&gt; and <h3>Element</h3>.</remarks>
            </member>
            """);
        try
        {
            // Act
            var remarks = new XmlDocReader(path).GetRemarks("T:Foo.Bar");

            // Assert
            Assert.Equal(@"\<h2\>Raw\</h2\> and Element.", remarks);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that an ampersand that would start a character reference renders literally, while
    ///     an ampersand that cannot start one stays as written.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_EscapedCharacterReference_RendersLiterally()
    {
        // Arrange: &amp;amp; is the text "&amp;", &amp;#35; is "&#35;", &amp;#x23; is "&#x23;"
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>Write &amp;amp;, &amp;#35;, and &amp;#x23;; A &amp; B, a &amp;&amp; b, and &amp;nope.</summary>
            </member>
            """);
        try
        {
            // Act
            var summary = new XmlDocReader(path).GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal(@"Write \&amp;, \&#35;, and \&#x23;; A & B, a && b, and &nope.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that an explicit <c>&lt;see&gt;</c> label is escaped like other text, so
    ///     <c>List&lt;T&gt;</c> renders literally in the label.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_SeeLabelWithAngleBrackets_RendersLiterally()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>See <see cref="T:Foo.Baz">the List&lt;T&gt; wrapper</see>.</summary>
            </member>
            """);
        try
        {
            // Act
            var summary = new XmlDocReader(path).GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal(@"See the List\<T\> wrapper.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that code is never escaped: a fenced <c>&lt;code&gt;</c> block keeps its heading
    ///     lines and angle brackets, and a <c>&lt;c&gt;</c> code span keeps its angle brackets and
    ///     ampersand reference.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetRemarks_CodeWithHeadingAndAngleBrackets_IsUnchanged()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>
                Use <c>List&lt;T&gt; &amp;amp;</c>:
                <code>
                # comment
                var list = new List&lt;int&gt;();
                ---
                </code>
              </remarks>
            </member>
            """);
        try
        {
            // Act
            var remarks = new XmlDocReader(path).GetRemarks("T:Foo.Bar");

            // Assert
            Assert.Equal("Use `List<T> &amp;`:\n\n```csharp\n# comment\nvar list = new List<int>();\n---\n```", remarks);
        }
        finally
        {
            File.Delete(path);
        }
    }

    #endregion

    #region Repeated summary and remarks

    /// <summary>
    ///     Validates that several <c>&lt;summary&gt;</c> elements of one entry are all rendered by the
    ///     single-line accessor, joined by one space in document order.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_RepeatedSummaries_JoinedInDocumentOrder()
    {
        // Arrange: the shape the compiler writes for a partial type documented on two parts
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>First part.</summary>
              <remarks>First remarks.</remarks>
              <summary>Second <c>part</c>.</summary>
            </member>
            """);
        try
        {
            // Act
            var summary = new XmlDocReader(path).GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal("First part. Second `part`.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that several <c>&lt;summary&gt;</c> elements of one entry render as separate
    ///     paragraphs in the multi-line summary, in document order.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummaryMarkdown_RepeatedSummaries_SeparateParagraphs()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>First part.</summary>
              <summary>Second part.</summary>
            </member>
            """);
        try
        {
            // Act
            var summary = new XmlDocReader(path).GetSummaryMarkdown("T:Foo.Bar");

            // Assert
            Assert.Equal("First part.\n\nSecond part.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that several <c>&lt;remarks&gt;</c> elements of one entry render as separate
    ///     paragraphs in document order, leaving out an empty one.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetRemarks_RepeatedRemarks_SeparateParagraphs()
    {
        // Arrange: the shape the compiler writes for merged extension blocks, with an empty middle element
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>First block.
              More of the first block.</remarks>
              <remarks>   </remarks>
              <remarks>Third block.</remarks>
            </member>
            """);
        try
        {
            // Act
            var remarks = new XmlDocReader(path).GetRemarks("T:Foo.Bar");

            // Assert
            Assert.Equal("First block.\nMore of the first block.\n\nThird block.", remarks);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that an empty first <c>&lt;summary&gt;</c> does not hide a later one: both summary
    ///     accessors return the later text, and an entry whose summaries are all empty has none.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_EmptyFirstSummary_UsesLaterSummary()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary/>
              <summary>Later.</summary>
            </member>
            <member name="T:Foo.Empty">
              <summary/>
              <summary>  </summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Equal("Later.", reader.GetSummary("T:Foo.Bar"));
            Assert.Equal("Later.", reader.GetSummaryMarkdown("T:Foo.Bar"));
            Assert.Null(reader.GetSummary("T:Foo.Empty"));
            Assert.Null(reader.GetSummaryMarkdown("T:Foo.Empty"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that several <c>&lt;returns&gt;</c> elements of one entry render as separate
    ///     paragraphs in document order, leaving out an empty one.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetReturns_RepeatedReturns_SeparateParagraphs()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Run">
              <returns>First.</returns>
              <returns>   </returns>
              <returns>Second <c>x</c>.</returns>
            </member>
            """);
        try
        {
            // Act
            var returns = new XmlDocReader(path).GetReturns("M:Foo.Bar.Run");

            // Assert
            Assert.Equal("First.\n\nSecond `x`.", returns);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that several <c>&lt;value&gt;</c> elements of one entry render as separate
    ///     paragraphs in document order, and that an empty first one does not hide a later one.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetValue_RepeatedValues_SeparateParagraphs()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="P:Foo.Bar.Count">
              <value/>
              <value>The count.</value>
              <value>Never negative.</value>
            </member>
            """);
        try
        {
            // Act
            var value = new XmlDocReader(path).GetValue("P:Foo.Bar.Count");

            // Assert
            Assert.Equal("The count.\n\nNever negative.", value);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that several <c>&lt;example&gt;</c> elements of one entry are all returned in
    ///     document order, leaving out an empty one: joined by a blank line in the raw example text,
    ///     and as consecutive parts in the structured example.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleParts_RepeatedExamples_AllPartsInDocumentOrder()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Run">
              <example>Call it once.</example>
              <example/>
              <example>Or twice: <code>Run(); Run();</code></example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var parts = reader.GetExampleParts("M:Foo.Bar.Run");
            var text = reader.GetExample("M:Foo.Bar.Run");

            // Assert
            Assert.Equal(
                [(false, "Call it once."), (false, "Or twice:"), (true, "Run(); Run();")],
                parts);
            Assert.Equal("Call it once.\n\nOr twice: Run(); Run();", text);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that an entry whose <c>&lt;returns&gt;</c>, <c>&lt;value&gt;</c>, and
    ///     <c>&lt;example&gt;</c> elements are all empty has no returns, value, or example.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetReturns_AllRepeatedElementsEmpty_ReturnsNull()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="P:Foo.Bar.Item(System.Int32)">
              <returns/>
              <returns>  </returns>
              <value/>
              <value> </value>
              <example/>
              <example>  </example>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Null(reader.GetReturns("P:Foo.Bar.Item(System.Int32)"));
            Assert.Null(reader.GetValue("P:Foo.Bar.Item(System.Int32)"));
            Assert.Null(reader.GetExample("P:Foo.Bar.Item(System.Int32)"));
            Assert.Empty(reader.GetExampleParts("P:Foo.Bar.Item(System.Int32)"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    #endregion

    #region Doc elements of issue 161

    /// <summary>
    ///     Validates that <c>&lt;see href="url"&gt;text&lt;/see&gt;</c> renders as a Markdown link with
    ///     the element text as its label, and that a cref wins over an href.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_SeeHref_RendersMarkdownLink()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>Read <see href="https://example.com/guide">the guide</see> or <see cref="T:Foo.Baz" href="https://example.com/x">Baz</see>.</summary>
            </member>
            """);
        try
        {
            // Act
            var summary = new XmlDocReader(path).GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal("Read [the guide](https://example.com/guide) or Baz.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that a <c>&lt;see href&gt;</c> without text uses the URL as its label, and that the
    ///     characters that would break a link destination (space, parentheses, angle brackets,
    ///     backslash, pipe) are percent-encoded while the label is escaped as a name.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_SeeHrefWithoutText_UsesUrlAsLabel()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>See <see href="https://example.com/a(b) c"/> and <see href="https://example.com/x|y\z?q=&lt;1&gt;"/>.</summary>
            </member>
            """);
        try
        {
            // Act
            var summary = new XmlDocReader(path).GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal(
                @"See [https://example.com/a(b) c](https://example.com/a%28b%29%20c) and [https://example.com/x|y\\z?q=\<1\>](https://example.com/x%7Cy%5Cz?q=%3C1%3E).",
                summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that a square bracket in the text of a <c>&lt;see href&gt;</c> is escaped, so the
    ///     label cannot close the link early.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_SeeHrefTextWithBrackets_EscapesBrackets()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>See <see href="https://example.com">[docs]</see>.</summary>
            </member>
            """);
        try
        {
            // Act
            var summary = new XmlDocReader(path).GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal(@"See [\[docs\]](https://example.com).", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that an HTML anchor <c>&lt;a href="url"&gt;text&lt;/a&gt;</c> renders as a Markdown
    ///     link, and that an anchor without an <c>href</c> keeps only its text.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_HtmlAnchor_RendersMarkdownLink()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>Read <a href="https://example.com/run">the run guide</a> and <a name="x">plain</a>.</summary>
            </member>
            """);
        try
        {
            // Act
            var summary = new XmlDocReader(path).GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal("Read [the run guide](https://example.com/run) and plain.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetSeeAlso(string)"/> returns the top-level
    ///     <c>&lt;seealso&gt;</c> references in document order: a cref as a code span, an href with text
    ///     as a link, and an href without text as a link labeled with the URL; an empty one is left out
    ///     and an inline <c>&lt;seealso&gt;</c> inside the summary is not listed.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSeeAlso_CrefAndHref_ReturnsReferencesInOrder()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>Inline <seealso cref="T:Foo.Inline"/>.</summary>
              <seealso cref="T:Foo.Baz"/>
              <seealso href="https://example.com/docs">Online docs</seealso>
              <seealso/>
              <seealso href="https://example.com/raw"/>
            </member>
            """);
        try
        {
            // Act
            var references = new XmlDocReader(path).GetSeeAlso("T:Foo.Bar");

            // Assert
            Assert.Equal(
                ["`Baz`", "[Online docs](https://example.com/docs)", "[https://example.com/raw](https://example.com/raw)"],
                references);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that a member without <c>&lt;seealso&gt;</c>, and an unknown member, have no
    ///     references.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSeeAlso_NoSeeAlso_ReturnsEmpty()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>Plain.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Empty(reader.GetSeeAlso("T:Foo.Bar"));
            Assert.Empty(reader.GetSeeAlso("T:Foo.Missing"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that a member with a bare <c>&lt;inheritdoc/&gt;</c> inherits the base member's
    ///     <c>&lt;seealso&gt;</c> references.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSeeAlso_InheritDoc_ReturnsInherited()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Derived.Run">
              <inheritdoc/>
            </member>
            <member name="M:Foo.Base.Run">
              <summary>Runs.</summary>
              <seealso href="https://example.com/run">Run guide</seealso>
            </member>
            """);
        var chain = new Dictionary<string, IReadOnlyList<string>>
        {
            ["M:Foo.Derived.Run"] = new List<string> { "M:Foo.Base.Run" },
        };
        try
        {
            // Act
            var references = new XmlDocReader(path, chain).GetSeeAlso("M:Foo.Derived.Run");

            // Assert
            Assert.Equal(["[Run guide](https://example.com/run)"], references);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <see cref="XmlDocReader.GetValue(string)"/> returns the rendered
    ///     <c>&lt;value&gt;</c> text, and <see langword="null"/> when the member has none.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetValue_MemberWithValue_ReturnsText()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="P:Foo.Bar.Count">
              <summary>Gets the count.</summary>
              <value>The number of <c>items</c>.</value>
            </member>
            <member name="P:Foo.Bar.Name">
              <summary>Gets the name.</summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Equal("The number of `items`.", reader.GetValue("P:Foo.Bar.Count"));
            Assert.Null(reader.GetValue("P:Foo.Bar.Name"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that a property with a bare <c>&lt;inheritdoc/&gt;</c> inherits the base property's
    ///     <c>&lt;value&gt;</c> text.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetValue_InheritDoc_ReturnsInherited()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="P:Foo.Derived.Count">
              <inheritdoc/>
            </member>
            <member name="P:Foo.Base.Count">
              <summary>Gets the count.</summary>
              <value>The base count.</value>
            </member>
            """);
        var chain = new Dictionary<string, IReadOnlyList<string>>
        {
            ["P:Foo.Derived.Count"] = new List<string> { "P:Foo.Base.Count" },
        };
        try
        {
            // Act
            var value = new XmlDocReader(path, chain).GetValue("P:Foo.Derived.Count");

            // Assert
            Assert.Equal("The base count.", value);
        }
        finally
        {
            File.Delete(path);
        }
    }

    #endregion

    #region Whitespace between inline elements

    /// <summary>
    ///     Validates that the space between two inline code elements, and between two adjacent
    ///     <c>&lt;see&gt;</c> references, is kept in the single-line summary.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_SpaceBetweenInlineElements_KeepsSpace()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary><c>a</c> <c>b</c> and <see langword="null"/> <see cref="T:Foo.Baz"/> or <paramref name="x"/>   <b>y</b>.</summary>
            </member>
            """);
        try
        {
            // Act
            var summary = new XmlDocReader(path).GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal("`a` `b` and `null` `Baz` or `x` **y**.", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that a line break between two inline elements is kept in multi-line text and
    ///     becomes one space in single-line text (a parameter description).
    /// </summary>
    [Fact]
    public void XmlDocReader_GetRemarks_LineBreakBetweenInlineElements_KeepsLineBreak()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Run(System.Int32)">
              <remarks>
                <c>a</c>
                <c>b</c>
              </remarks>
              <param name="x"><c>a</c>
                <c>b</c></param>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Equal("`a`\n`b`", reader.GetRemarks("M:Foo.Bar.Run(System.Int32)"));
            Assert.Equal("`a` `b`", Assert.Single(reader.GetParams("M:Foo.Bar.Run(System.Int32)")).Description);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that the indentation between paragraphs, lists, and code blocks adds no blank
    ///     line: consecutive <c>&lt;para&gt;</c> elements are separated by exactly one blank line, a
    ///     list stays separated by one blank line, and the code block content is unchanged.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetRemarks_IndentationBetweenBlocks_AddsNoBlankLine()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <remarks>
                <para>First.</para>
                <para>Second.</para>
                <list type="bullet">
                  <item><description>One.</description></item>
                  <item><description>Two.</description></item>
                </list>
                <code>
                if (x)
                    y();
                </code>
                <para>Last.</para>
              </remarks>
            </member>
            """);
        try
        {
            // Act
            var remarks = new XmlDocReader(path).GetRemarks("T:Foo.Bar");

            // Assert
            Assert.Equal(
                "First.\n\nSecond.\n\n- One.\n- Two.\n\n```csharp\nif (x)\n    y();\n```\n\nLast.",
                remarks);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that each <c>&lt;para&gt;</c> of a summary is its own paragraph in the multi-line
    ///     rendering, and that the single-line rendering keeps them on one line, separated by one space.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummaryMarkdown_ConsecutiveParas_SeparatedByBlankLine()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Widget">
              <summary>
                <para>First paragraph.</para>
                <para>Second paragraph.</para>
              </summary>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Equal("First paragraph.\n\nSecond paragraph.", reader.GetSummaryMarkdown("T:Foo.Widget"));
            Assert.Equal("First paragraph. Second paragraph.", reader.GetSummary("T:Foo.Widget"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that a <c>&lt;para&gt;</c> written right after text, without whitespace between them,
    ///     still starts a paragraph of its own, that text after it is a paragraph too, and that an empty
    ///     <c>&lt;para/&gt;</c> leaves one blank line rather than several.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetRemarks_ParaAdjacentToTextAndEmptyPara_EachParagraphSeparated()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Widget">
              <remarks>Intro<para>One.</para><para/>Tail<para/><para/>End.</remarks>
            </member>
            """);
        try
        {
            // Act
            var remarks = new XmlDocReader(path).GetRemarks("T:Foo.Widget");

            // Assert
            Assert.Equal("Intro\n\nOne.\n\nTail\n\nEnd.", remarks);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that a <c>&lt;para&gt;</c> holding a multi-line <c>&lt;code&gt;</c> block keeps the
    ///     block fenced between its prose and the next paragraph, each separated by one blank line.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetRemarks_ParaWithCodeBlock_FencesBlockBetweenParagraphs()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Widget">
              <remarks>
                <para>Use it like this:
                <code>
                var x = 1;
                var y = 2;
                </code>
                </para>
                <para>After.</para>
              </remarks>
            </member>
            """);
        try
        {
            // Act
            var remarks = new XmlDocReader(path).GetRemarks("T:Foo.Widget");

            // Assert
            Assert.Equal("Use it like this:\n\n```csharp\nvar x = 1;\nvar y = 2;\n```\n\nAfter.", remarks);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that the <c>&lt;para&gt;</c> elements of <c>&lt;returns&gt;</c> and
    ///     <c>&lt;value&gt;</c> are separate paragraphs.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetReturnsAndValue_Paras_SeparatedByBlankLine()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Widget.Run">
              <returns><para>R1.</para><para>R2.</para></returns>
            </member>
            <member name="P:Foo.Widget.Size">
              <value><para>V1.</para><para>V2.</para></value>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);

            // Assert
            Assert.Equal("R1.\n\nR2.", reader.GetReturns("M:Foo.Widget.Run"));
            Assert.Equal("V1.\n\nV2.", reader.GetValue("P:Foo.Widget.Size"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that the table-cell readers (parameters, type parameters, and exceptions) keep the
    ///     <c>&lt;para&gt;</c> paragraphs of a description on one line, separated by one space, including a
    ///     paragraph written right after text and one holding a multi-line code block.
    /// </summary>
    [Fact]
    public void XmlDocReader_TableCellReaders_Paras_JoinedBySpaceOnOneLine()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Widget.Run``1(System.Int32)">
              <typeparam name="T">Intro<para>T1.</para><para>T2.</para></typeparam>
              <param name="a"><para>P1.</para>
                <para>P2:
                <code>
                x = 1;
                y = 2;
                </code>
                </para>
              </param>
              <exception cref="T:System.Exception"><para>E1.</para><para/><para>E2.</para></exception>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var id = "M:Foo.Widget.Run``1(System.Int32)";

            // Assert
            Assert.Equal("Intro T1. T2.", Assert.Single(reader.GetTypeParameters(id)).Description);
            Assert.Equal("P1. P2: `x = 1; y = 2;`", Assert.Single(reader.GetParams(id)).Description);
            Assert.Equal("E1. E2.", Assert.Single(reader.GetExceptionDetails(id)).Description);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that <c>&lt;para&gt;</c> elements inside list items keep each item on one line, in
    ///     bullet and table lists alike, with the paragraphs separated by one space.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetRemarks_ParasInListItems_KeepItemsOnOneLine()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Widget">
              <remarks>
                <list type="bullet">
                  <item><description><para>A1.</para><para>A2.</para></description></item>
                </list>
                <list type="table">
                  <item><term><para>K</para></term><description><para>D1.</para><para>D2.</para></description></item>
                </list>
              </remarks>
            </member>
            """);
        try
        {
            // Act
            var remarks = new XmlDocReader(path).GetRemarks("T:Foo.Widget");

            // Assert
            Assert.Equal("- A1. A2.\n\n| Term | Description |\n| --- | --- |\n| K | D1. D2. |", remarks);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that the <c>&lt;para&gt;</c> paragraphs of documentation inherited through
    ///     <c>&lt;inheritdoc/&gt;</c> stay separate paragraphs.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetRemarks_InheritedParas_SeparatedByBlankLine()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Derived.Run">
              <inheritdoc cref="M:Foo.Base.Run" />
            </member>
            <member name="M:Foo.Base.Run">
              <remarks><para>First.</para><para>Second.</para></remarks>
            </member>
            """);
        try
        {
            // Act
            var remarks = new XmlDocReader(path).GetRemarks("M:Foo.Derived.Run");

            // Assert
            Assert.Equal("First.\n\nSecond.", remarks);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that an example's <c>&lt;para&gt;</c> is a prose part of its own, apart from the text
    ///     written right before and after it.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetExampleBlocks_ParaBetweenText_IsSeparateProsePart()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="M:Foo.Bar.Sample">
              <example>Intro<para>Middle.</para>Tail</example>
            </member>
            """);
        try
        {
            // Act
            var blocks = new XmlDocReader(path).GetExampleBlocks("M:Foo.Bar.Sample");

            // Assert
            Assert.Equal(
                [(false, "Intro", string.Empty), (false, "Middle.", string.Empty), (false, "Tail", string.Empty)],
                blocks.ToArray());
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that the space between two inline elements of documentation inherited from a
    ///     referenced assembly's XML file is kept too.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_InheritedExternalInlineElements_KeepsSpace()
    {
        // Arrange: the base member lives in a referenced assembly's XML documentation file
        var dir = Path.Join(Path.GetTempPath(), "ApiMarkTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = WriteXmlDoc("""
            <member name="M:Foo.Derived.Run">
              <inheritdoc/>
            </member>
            """);
        try
        {
            var dllPath = Path.Join(dir, "Base.dll");
            File.WriteAllBytes(dllPath, []);
            File.WriteAllText(Path.ChangeExtension(dllPath, ".xml"), """
                <?xml version="1.0"?>
                <doc>
                  <members>
                    <member name="M:Ext.Base.Run">
                      <summary>Runs <c>a</c> <c>b</c>.</summary>
                    </member>
                  </members>
                </doc>
                """);
            var resolver = new ExternalXmlDocResolver([dllPath]);
            var chain = new Dictionary<string, IReadOnlyList<string>>
            {
                ["M:Foo.Derived.Run"] = new List<string> { "M:Ext.Base.Run" },
            };

            // Act
            var summary = new XmlDocReader(path, chain, resolver.TryGetMember).GetSummary("M:Foo.Derived.Run");

            // Assert
            Assert.Equal("Runs `a` `b`.", summary);
        }
        finally
        {
            File.Delete(path);
            Directory.Delete(dir, recursive: true);
        }
    }

    #endregion

    #region Link labels with backslashes

    /// <summary>
    ///     Validates that a backslash written at the end of a <c>&lt;see href&gt;</c>,
    ///     <c>&lt;a href&gt;</c>, or <c>&lt;seealso href&gt;</c> label gets a second backslash, so it
    ///     cannot escape the closing bracket of the link.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_HrefLabelEndingInBackslash_KeepsLinkValid()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary>See <see href="https://example.com/u">a\</see> and <a href="https://example.com/d">C:\dir\</a>.</summary>
              <seealso href="https://example.com/p">path\</seealso>
            </member>
            """);
        try
        {
            // Act
            var reader = new XmlDocReader(path);
            var summary = reader.GetSummary("T:Foo.Bar");
            var seeAlso = reader.GetSeeAlso("T:Foo.Bar");

            // Assert
            Assert.Equal(@"See [a\\](https://example.com/u) and [C:\dir\\](https://example.com/d).", summary);
            Assert.Equal([@"[path\\](https://example.com/p)"], seeAlso);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that a backslash before a bracket in a link label cannot unescape the bracket:
    ///     an even run of backslashes gets one more before the bracket, while a bracket the author
    ///     escaped, the backslash added before an angle bracket, and an even run at the end are kept
    ///     without escaping anything twice.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_HrefLabelBackslashBeforeBracket_EscapesBracketOnce()
    {
        // Arrange
        var path = WriteXmlDoc("""
            <member name="T:Foo.Bar">
              <summary><see href="https://example.com/a">x\\]y</see> <see href="https://example.com/b">\[a\] &lt;b&gt; c\\</see></summary>
            </member>
            """);
        try
        {
            // Act
            var summary = new XmlDocReader(path).GetSummary("T:Foo.Bar");

            // Assert
            Assert.Equal(@"[x\\\]y](https://example.com/a) [\[a\] \<b\> c\\](https://example.com/b)", summary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     Validates that an explicit <c>&lt;see cref&gt;</c> label used as a link label has its
    ///     brackets and trailing backslash escaped, while the same label left unlinked keeps its text.
    /// </summary>
    [Fact]
    public void XmlDocReader_GetSummary_LinkedCrefLabelEndingInBackslash_KeepsLinkValid()
    {
        // Arrange
        var (assembly, context) = BuildFixtureLinkContext();
        using (assembly)
        {
            var path = WriteXmlDoc("""
                <member name="T:Foo.Bar">
                  <summary>See <see cref="T:ApiMark.DotNet.Fixtures.SampleClass">the [sample] class\</see> now.</summary>
                </member>
                """);
            try
            {
                // Act
                var reader = new XmlDocReader(path);
                var linked = reader.GetSummary("T:Foo.Bar", context);
                var unlinked = reader.GetSummary("T:Foo.Bar", null);

                // Assert
                Assert.Equal(@"See [the \[sample\] class\\](SampleClass.md) now.", linked);
                Assert.Equal(@"See the [sample] class\ now.", unlinked);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    #endregion
}
