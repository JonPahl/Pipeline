namespace pipeline.IntegrationTests;

/// <summary>
/// Integration tests for <see cref="StylesExtensions.EnsureValidStyle"/> covering
/// null, valid, and edge-case style inputs.
/// </summary>
public sealed class StylesExtensionsIntegrationTests
{
    [Fact]
    public void NullStyleReturnsPlain()
    {
        Style? nullStyle = null;
        var result = nullStyle.EnsureValidStyle();

        Assert.Equal(Style.Plain, result);
    }

    [Fact]
    public void ValidStyleReturnsSameInstance()
    {
        var style = Style.Parse("red bold");
        var result = StylesExtensions.EnsureValidStyle(style);

        Assert.Equal(style, result);
    }

    [Fact]
    public void ComplexStylePreserved()
    {
        var style = Style.Parse("cyan underline bold");
        var result = StylesExtensions.EnsureValidStyle(style);

        Assert.Equal(Style.Parse("cyan underline bold"), result);
    }

    [Fact]
    public void MultipleCallsReturnConsistentResults()
    {
        Style? a = null;
        var b = Style.Parse("green");
        var result = StylesExtensions.EnsureValidStyle(b);

        Assert.Equal(Style.Plain, StylesExtensions.EnsureValidStyle(a));
        Assert.Equal(Style.Parse("green"), StylesExtensions.EnsureValidStyle(result));

        // Idempotent
        Assert.Equal(Style.Plain, StylesExtensions.EnsureValidStyle(a));
        Assert.Equal(Style.Parse("green"), StylesExtensions.EnsureValidStyle(result));
    }

    [Fact]
    public void EnsureValidStyleUsedInWriterPipeline()
    {
        var writer = new ConsoleOutputWriter();
        Style? nullStyle = null;
        var resolved = nullStyle.EnsureValidStyle();
        // Act
        Exception? ex = Record.Exception(() => writer.Markup("[bold]test[/]", resolved));

        // Assert
        Assert.Null(ex);
    }
}
