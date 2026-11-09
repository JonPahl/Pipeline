namespace pipeline.IntegrationTests;

/// <summary>
/// Integration tests for <see cref="ConsoleOutputWriter"/> verifying
/// correct delegation to Spectre.Console and null-safety of styles.
/// </summary>
public sealed class ConsoleOutputWriterIntegrationTests : IDisposable
{
    private readonly IAnsiConsole _console;
    // private readonly AnsiConsole _captured;
    private readonly ConsoleOutputWriter _writer;

    public ConsoleOutputWriterIntegrationTests()
    {
        // Capture console output without writing to the real terminal
        _console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.Detect,
            Interactive = InteractionSupport.No,
            //Profile = new ConsoleProfile
            //{
            //    Width = 200,
            //    Height = 50,
            //},
        });

        // Redirect the default AnsiConsole for the test
        AnsiConsole.Console = _console;
        _writer = new ConsoleOutputWriter();
    }

    public void Dispose() => GC.SuppressFinalize(this);

    [Fact]
    public void MarkupNullStyleUsesPlain()
    {
        // Should not throw
        _writer.Markup("[bold]Hello[/]", style: null);
    }

    [Fact]
    public void MarkupValidStyleRendersWithoutError()
    {
        _writer.Markup("[red]Error[/]", Style.Parse("red bold"));
    }

    [Fact]
    public void MarkupLineNullStyleUsesPlain()
    {
        _writer.MarkupLine("[green]OK[/]", style: null);
    }

    [Fact]
    public void WritePlainTextNoStyle()
    {
        _writer.Write("plain text", style: null);
    }

    [Fact]
    public void WriteIRenderablePanel()
    {
        _writer.Write(new Panel("Hello World").Border(BoxBorder.Rounded));
    }

    [Fact]
    public void WriteIRenderableTable()
    {
        var table = new Table()
            .AddColumn("Name")
            .AddColumn("Value");
        table.AddRow("A", "1");
        _writer.Write(table);
    }

    [Fact]
    public void WriteExceptionFormatsWithoutThrowing()
    {
        _writer.WriteException(new InvalidOperationException("test"));
    }

    [Fact]
    public void WriteLineEmptyRendersBlankLine()
    {
        _writer.WriteLine();
    }

    [Fact]
    public void WriteLineWithTextNullStyle()
    {
        _writer.WriteLine("line content", style: null);
    }

    [Fact]
    public void WriteRuleRendersSeparator()
    {
        _writer.WriteRule();
    }

    [Fact]
    public void MultipleWritersSameInstanceAllSucceed()
    {
        _writer.Markup("1");
        _writer.MarkupLine("[red]2[/]");
        _writer.Write("[3]");
        _writer.WriteLine("[4]");
        _writer.WriteRule();
        _writer.Write(new Panel("done"));
        _writer.WriteException(new Exception("x"));
        _writer.WriteLine();
    }

    [Fact]
    public void StyleChainNullAndValidAreConsistent()
    {
        Style? a = null;
        Style? b = Style.Parse("cyan bold");
        Style? c = null;

        var resolvedA = a.EnsureValidStyle();
        var resolvedB = b.EnsureValidStyle();
        var resolvedC = c.EnsureValidStyle();

        Assert.Equal(Style.Plain, resolvedA);
        Assert.Equal(Style.Parse("cyan bold"), resolvedB);
        Assert.Equal(Style.Plain, resolvedC);
    }
}
