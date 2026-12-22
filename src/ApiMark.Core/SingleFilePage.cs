namespace ApiMark.Core;

/// <summary>
///     Opens the one page of <see cref="OutputFormat.SingleFile"/> output, <c>api.md</c>, the same way
///     for every language.
/// </summary>
/// <remarks>
///     <para>
///         Single-file output holds a whole API on one page, so it legitimately repeats heading texts:
///         every type has its own <c>Parameters</c> or <c>Ports</c> section, and overloads and members
///         of different types share names. A Markdown linter reports each repeat as a duplicate
///         heading (markdownlint rule MD024, LintMark <c>heading-duplicate</c>), so the page starts with
///         <see cref="DuplicateHeadingsDirective"/>, which turns that rule off for the page. Opening the
///         page here gives the .NET, C++, and VHDL emitters the same first line, and the same
///         compact-members handling, instead of one copy each that can drift apart.
///     </para>
///     <para>
///         Gradual-disclosure pages hold one item each and do not get the directive. Stateless and
///         thread-safe; each call creates its own writer.
///     </para>
/// </remarks>
public static class SingleFilePage
{
    /// <summary>The file name, without extension, of the single page.</summary>
    public const string PageName = "api";

    /// <summary>
    ///     The first line of every single-file page: a markdownlint directive, honored by LintMark too,
    ///     that turns off the duplicate-heading rule (MD024) for the page. It is an HTML comment, so it
    ///     does not render.
    /// </summary>
    public const string DuplicateHeadingsDirective = "<!-- markdownlint-disable MD024 -->";

    /// <summary>
    ///     Creates the writer of the single page <c>api.md</c> at the output root, wrapped in a
    ///     <see cref="CompactHeadingMarkdownWriter"/> when <see cref="EmitConfig.CompactMembers"/> is
    ///     set, with <see cref="DuplicateHeadingsDirective"/> already written as its first block.
    /// </summary>
    /// <remarks>
    ///     Exceptions of <see cref="IMarkdownWriterFactory.CreateMarkdown"/> propagate unchanged. When
    ///     writing the directive fails, the writer is disposed, so nothing is published, and the
    ///     exception propagates.
    /// </remarks>
    /// <param name="factory">The factory that creates the page. Must not be null.</param>
    /// <param name="config">The emit configuration; only <see cref="EmitConfig.CompactMembers"/> is read. Must not be null.</param>
    /// <param name="maxHeadingLevel">
    ///     The deepest heading level kept as a heading when <see cref="EmitConfig.CompactMembers"/> is
    ///     set (the type, entity, or package level of the page); deeper headings become compact
    ///     entries. Checked with <see cref="CompactHeadingMarkdownWriter.ValidateMaxHeadingLevel"/>
    ///     only when compact members are set, and ignored otherwise.
    /// </param>
    /// <returns>
    ///     The page writer. The caller writes the rest of the page, calls
    ///     <see cref="IMarkdownWriter.Complete"/> to publish it, and disposes it.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="factory"/> or <paramref name="config"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when compact members are set and <paramref name="maxHeadingLevel"/> is less than 0 or
    ///     greater than 6, before the page is created, so no writer is opened or leaked.
    /// </exception>
    public static IMarkdownWriter Open(IMarkdownWriterFactory factory, EmitConfig config, int maxHeadingLevel)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(config);

        // Check the compact level before opening, so an invalid level never creates the page
        if (config.CompactMembers)
        {
            CompactHeadingMarkdownWriter.ValidateMaxHeadingLevel(maxHeadingLevel);
        }

        // Open the page, keeping members out of the headings when compact members are set
        var fileWriter = factory.CreateMarkdown("", PageName);
        IMarkdownWriter writer = config.CompactMembers
            ? new CompactHeadingMarkdownWriter(fileWriter, maxHeadingLevel)
            : fileWriter;

        // Start the page with the directive; release the writer if that fails, publishing nothing
        try
        {
            writer.WriteParagraph(DuplicateHeadingsDirective);
        }
        catch
        {
            writer.Dispose();
            throw;
        }

        return writer;
    }
}
