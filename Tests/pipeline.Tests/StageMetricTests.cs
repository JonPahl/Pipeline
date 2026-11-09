namespace Pipeline.Tests;

/// <summary>
/// Unit tests for the <see cref="StageMetric"/> record.
/// </summary>
public sealed class StageMetricTests
{
    [Fact]
    public void CtorSetsAllProperties()
    {
        var ts = TimeSpan.FromSeconds(2.5);
        var m = new StageMetric
        {
            StageName = "Parse",
            Duration = ts,
            Success = true,
            RetryCount = 1,
            Error = null
        };

        Assert.Equal("Parse", m.StageName);
        Assert.Equal(ts, m.Duration);
        Assert.True(m.Success);
        Assert.Equal(1, m.RetryCount);
        Assert.Null(m.Error);
    }

    [Fact]
    public void DefaultsAreSane()
    {
        var m = new StageMetric();
        Assert.Equal(string.Empty, m.StageName);
        Assert.Equal(TimeSpan.Zero, m.Duration);
        Assert.False(m.Success);
        Assert.Equal(0, m.RetryCount);
        Assert.Null(m.Error);
    }

    [Fact]
    public void RecordEqualitySameValuesAreEqual()
    {
        var a = new StageMetric { StageName = "X", Duration = TimeSpan.FromSeconds(1), Success = true, RetryCount = 2, Error = null };
        var b = new StageMetric { StageName = "X", Duration = TimeSpan.FromSeconds(1), Success = true, RetryCount = 2, Error = null };
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void RecordEqualityDifferentValuesAreNotEqual()
    {
        var a = new StageMetric { StageName = "X", Success = true };
        var b = new StageMetric { StageName = "Y", Success = false };
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void RangeAttributePresentOnRetryCount()
    {
        var prop = typeof(StageMetric).GetProperty(nameof(StageMetric.RetryCount))!;
        var range = prop.GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.RangeAttribute), inherit: false)
                         .Cast<System.ComponentModel.DataAnnotations.RangeAttribute>()
                         .FirstOrDefault();
        Assert.NotNull(range);
        Assert.Equal(0, range.Minimum);
        Assert.Equal(10, range.Maximum);
    }

    [Fact]
    public void ErrorPropertyAcceptsNullAndNonNull()
    {
        var ok = new StageMetric { Error = null };
        var fail = new StageMetric { Error = "timeout" };
        Assert.Null(ok.Error);
        Assert.Equal("timeout", fail.Error);
    }
}
