namespace greyGhoul.pipeline.consoleWriter;

/// <summary>
/// output writer to wrap spectre console output.
/// </summary>
public class ConsoleOutputWriter : IOutputWriter
{
    private readonly CultureInfo _provider = CultureInfo.InvariantCulture;

    /// <summary>Writes Spectre markup text to the console without a trailing newline.</summary>
    /// <param name="text">Markup string to render inline.</param>
    /// <param name="style">Optional style applied to the markup content.</param>
    /// <example><![CDATA[writer.Markup("[bold]Hello[/]", Style.Green);]]></example>
    public void Markup(string text, Style? style = null) => AnsiConsole.Markup(provider: _provider, text, style.EnsureValidStyle());

    /// <summary>Writes a Spectre markup line terminated with a newline.</summary>
    /// <param name="text">Markup string to render as a standalone line.</param>
    /// <param name="style">Optional style applied to the markup content.</param>
    /// <example><![CDATA[writer.MarkupLine("[green]Done[/]");]]></example>
    public void MarkupLine(string text, Style? style = null) => AnsiConsole.MarkupLine(provider: _provider, text, style.EnsureValidStyle());

    /// <summary>Writes plain text to the console without appending a newline.</summary>
    /// <param name="text">Plain text string to render inline.</param>
    /// <param name="style">Optional style applied to the text.</param>
    /// <example><![CDATA[writer.Write("Processing…", Style.Dim);]]></example>
    public void Write(string text, Style? style = null) => AnsiConsole.Write(provider: _provider, text, style.EnsureValidStyle());

    /// <summary>Writes a renderable element (table, panel, rule) to the console.</summary>
    /// <param name="element">The Spectre.Console renderable to output (panel, table, rule, etc.).</param>
    /// <example><![CDATA[writer.Write(new Panel("Hello"));]]></example>
    public void Write(IRenderable element) => AnsiConsole.Write(element);

    /// <summary>Writes a formatted exception to the console for diagnostic purposes.</summary>
    /// <param name="ex">The exception instance to render with its full stack trace.</param>
    /// <example><![CDATA[writer.WriteException(ex);]]></example>
    public void WriteException(Exception ex)
        => AnsiConsole.WriteException(ex);

    /// <summary>Writes a single blank line (newline) to the console output stream.</summary>
    /// <example><![CDATA[writer.WriteLine();]]></example>
    public void WriteLine() => AnsiConsole.WriteLine();

    /// <summary>Writes a line of plain text to the console with an optional style.</summary>
    /// <param name="text">The text content to render on a new line.</param>
    /// <param name="style">Optional Spectre.Console style applied to the output.</param>
    /// <example><![CDATA[writer.WriteLine("Done", Style.Bold);]]></example>
    public void WriteLine(string text, Style? style = null) => AnsiConsole.WriteLine(provider: _provider, text, style.EnsureValidStyle());

    /// <summary>Writes a horizontal rule separator line across the console width.</summary>
    /// <example><![CDATA[writer.WriteRule();]]></example>
    public void WriteRule() => AnsiConsole.Write(new Rule());
}
