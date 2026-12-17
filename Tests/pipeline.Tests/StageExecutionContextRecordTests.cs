namespace Pipeline.Tests;

public sealed class StageExecutionContextRecordTests
{
    public sealed record Ctx;

    private static IPipelineStage<Ctx> stage(string name)
    {
        var m = new Mock<IPipelineStage<Ctx>>();
        m.SetupGet(s => s.Name).Returns(name);
        m.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        return m.Object;
    }

    [Fact]
    public void MetricDefaultsToNull()
    {
        var ctx = new StageExecutionContext<Ctx>(stage("A"), new Ctx(), 0, 1);
        Assert.Null(ctx.Metric);
    }

    [Fact]
    public void MetricCanBeSet()
    {
        var ctx = new StageExecutionContext<Ctx>(stage("A"), new Ctx(), 0, 1);
        var metric = new StageMetric { StageName = "A", Success = true };
        ctx.Metric = metric;
        Assert.Same(metric, ctx.Metric);
    }

    [Fact]
    public void RecordEqualityByValue()
    {
        var stage = StageExecutionContextRecordTests.stage("Same");
        var ctx = new Ctx();
        var a = new StageExecutionContext<Ctx>(stage, ctx, 2, 5);
        var b = new StageExecutionContext<Ctx>(stage, ctx, 2, 5);
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void RecordInequalityWhenIndexDiffers()
    {
        var stage = StageExecutionContextRecordTests.stage("X");
        var ctx = new Ctx();
        var a = new StageExecutionContext<Ctx>(stage, ctx, 0, 3);
        var b = new StageExecutionContext<Ctx>(stage, ctx, 1, 3);
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void WithExpressionPreservesOtherFields()
    {
        var stage = StageExecutionContextRecordTests.stage("Original");
        var ctx = new Ctx();
        var original = new StageExecutionContext<Ctx>(stage, ctx, 1, 4) { Metric = new StageMetric() };
        var copy = original with { StageIndex = 9 };

        Assert.Same(stage, copy.Stage);
        Assert.Same(ctx, copy.PipelineContext);
        Assert.Equal(4, copy.StageTotal);
        Assert.Same(original.Metric, copy.Metric);
        Assert.Equal(9, copy.StageIndex);
        Assert.Equal(1, original.StageIndex);
    }

    [Fact]
    public void StagePropertyReturnsCorrectStage()
    {
        var stage = StageExecutionContextRecordTests.stage("MyStage");
        var ctx = new StageExecutionContext<Ctx>(stage, new Ctx(), 0, 1);
        Assert.Same(stage, ctx.Stage);
    }

    [Fact]
    public void PipelineContextPropertyReturnsCorrectContext()
    {
        var pipelineCtx = new Ctx();
        var ctx = new StageExecutionContext<Ctx>(stage("A"), pipelineCtx, 0, 1);
        Assert.Same(pipelineCtx, ctx.PipelineContext);
    }
}
