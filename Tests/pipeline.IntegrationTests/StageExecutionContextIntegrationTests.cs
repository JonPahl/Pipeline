namespace pipeline.IntegrationTests;

/// <summary>
/// Tests for <see cref="StageExecutionContext{T}"/> record construction,
/// immutability, and interaction with middleware.
/// </summary>
public sealed class StageExecutionContextIntegrationTests
{
    public sealed record Ctx;

    private static IPipelineStage<Ctx> stubStage(string name)
    {
        var m = new Mock<IPipelineStage<Ctx>>();
        m.SetupGet(s => s.Name).Returns(name);
        m.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        return m.Object;
    }

    [Fact]
    public void ConstructorStoresAllParameters()
    {
        var stage = stubStage("Core");
        var ctx = new Ctx();
        var execCtx = new StageExecutionContext<Ctx>(stage, ctx, 2, 5);

        Assert.Same(stage, execCtx.Stage);
        Assert.Same(ctx, execCtx.PipelineContext);
        Assert.Equal(2, execCtx.StageIndex);
        Assert.Equal(5, execCtx.StageTotal);
    }

    [Fact]
    public void MetricInitiallyNull()
    {
        var stage = stubStage("M");
        var execCtx = new StageExecutionContext<Ctx>(stage, new Ctx(), 0, 1);
        Assert.Null(execCtx.Metric);
    }

    [Fact]
    public void MetricSettableByMiddleware()
    {
        var stage = stubStage("M");
        var execCtx = new StageExecutionContext<Ctx>(stage, new Ctx(), 0, 1)
        {
            Metric = new StageMetric
            {
                StageName = "M",
                Duration = TimeSpan.FromMilliseconds(42),
                Success = true,
                RetryCount = 1,
                Error = null
            }
        };

        Assert.NotNull(execCtx.Metric);
        Assert.Equal(42, execCtx.Metric.Duration.TotalMilliseconds);
        Assert.True(execCtx.Metric.Success);
    }

    [Fact]
    public void RecordValueEqualitySameParamsAreEqual()
    {
        var stage = stubStage("Eq");
        var ctx = new Ctx();
        var a = new StageExecutionContext<Ctx>(stage, ctx, 0, 1);
        var b = new StageExecutionContext<Ctx>(stage, ctx, 0, 1);

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void RecordDifferentParamsAreNotEqual()
    {
        var stage = stubStage("Diff");
        var ctx = new Ctx();
        var a = new StageExecutionContext<Ctx>(stage, ctx, 0, 1);
        var b = new StageExecutionContext<Ctx>(stage, ctx, 1, 1);

        Assert.NotEqual(a, b);
    }

    [Fact]
    public void WithExpressionCreatesModifiedCopy()
    {
        var stage = stubStage("W");
        var ctx = new Ctx();
        var original = new StageExecutionContext<Ctx>(stage, ctx, 0, 1);
        var copy = original with { Metric = new StageMetric { StageName = "W", Success = true } };

        Assert.Null(original.Metric);
        Assert.NotNull(copy.Metric);
        Assert.Same(stage, copy.Stage);
    }
}
