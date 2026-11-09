namespace pipeline.IntegrationTests;

/// <summary>
/// Tests for <see cref="StageMetric"/> record including validation attributes.
/// </summary>
public sealed class StageMetricValidationTests
{
    [Fact]
    public void DefaultValuesAreSane()
    {
        var metric = new StageMetric();

        Assert.Equal(string.Empty, metric.StageName);
        Assert.Equal(TimeSpan.Zero, metric.Duration);
        Assert.False(metric.Success);
        Assert.Equal(0, metric.RetryCount);
        Assert.Null(metric.Error);
    }

    [Fact]
    public void RetryCountHasRangeAttribute()
    {
        var prop = typeof(StageMetric).GetProperty(nameof(StageMetric.RetryCount))!;
        var rangeAttr = prop.GetCustomAttribute<RangeAttribute>();

        Assert.NotNull(rangeAttr);
        Assert.Equal(0, rangeAttr.Minimum);
        Assert.Equal(10, rangeAttr.Maximum);
    }

    [Fact]
    public void RetryCountWithinRangeIsValid()
    {
        var metric = new StageMetric { RetryCount = 5 };
        var ctx = new ValidationContext(metric);

        var results = new List<ValidationResult>();
        Assert.True(Validator.TryValidateObject(metric, ctx, results, validateAllProperties: true));
    }

    [Fact]
    public void RetryCountBeyondRangeFailsValidation()
    {
        var metric = new StageMetric { RetryCount = 11 };
        var ctx = new ValidationContext(metric);

        var results = new List<ValidationResult>();
        Assert.False(Validator.TryValidateObject(metric, ctx, results, validateAllProperties: true));
        Assert.Contains(results, r => r.MemberNames.Contains(nameof(StageMetric.RetryCount)));
    }

    [Fact]
    public void ErrorIsNullableAndNullOnSuccess()
    {
        var success = new StageMetric { StageName = "OK", Success = true, Error = null };
        Assert.Null(success.Error);

        var failure = new StageMetric { StageName = "Bad", Success = false, Error = "disk full" };
        Assert.Equal("disk full", failure.Error);
    }

    [Fact]
    public void RecordEqualityByValue()
    {
        var a = new StageMetric { StageName = "X", Duration = TimeSpan.FromSeconds(1), Success = true };
        var b = new StageMetric { StageName = "X", Duration = TimeSpan.FromSeconds(1), Success = true };

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void RecordInequalityWhenFieldDiffers()
    {
        var a = new StageMetric { StageName = "A", Success = true };
        var b = new StageMetric { StageName = "B", Success = true };

        Assert.NotEqual(a, b);
    }
}
