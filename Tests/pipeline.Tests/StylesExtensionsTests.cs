namespace Pipeline.Tests;

/// <summary>Tests for the C# 14 extension member <c>EnsureValidStyle</c>.</summary>
public sealed class StylesExtensionsTests
{
    [Fact]
    public void EnsureValidStyleNullReturnsPlain()
    {
        // Arrange
        Style? input = null;

        // Act
        var result = input.EnsureValidStyle();

        // Assert
        Assert.Equal(Style.Plain, result);
    }

    [Fact]
    public void EnsureValidStyleNonNullReturnsSameInstance()
    {
        // Arrange
        var expected = new Style(Color.Red, decoration: Decoration.Bold);

        // Act
        var result = StylesExtensions.EnsureValidStyle(expected);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void EnsureValidStyleGreenBoldReturnsUnchanged()
    {
        // Arrange
        Style style = Style.Parse("green bold underline");

        // Act
        var result = StylesExtensions.EnsureValidStyle(style);

        // Assert
        Assert.Equal(style, result);
    }

    [Fact]
    public void EnsureValidStyleChainedCallsAllProduceValidStyle()
    {
        // Arrange & Act — exercise the extension in a realistic rendering pipeline
        var output = new List<Style>();
        Style? first = null;
        Style? second = Style.Parse("cyan");
        Style? third = null;

        output.Add(first.EnsureValidStyle());
        output.Add(second.EnsureValidStyle());
        output.Add(third.EnsureValidStyle());

        // Assert
        //Assert.All(output, s => Assert.Equal(Style.Plain, s));
        Assert.Equal(Style.Plain, output[0]);
        Assert.Equal(Style.Parse("cyan"), output[1]);
        Assert.Equal(Style.Plain, output[2]);
    }
}
