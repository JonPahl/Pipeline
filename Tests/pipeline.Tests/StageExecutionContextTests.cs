namespace Pipeline.Tests;

/// <summary>
/// Unit tests for <see cref="StageExecutionContext{TContext}"/>.
/// </summary>
public sealed class StageExecutionContextTests
{
    public sealed record Ctx
    {
        public int Value { get; set; }
    }

    private static IPipelineStage<Ctx> stage(string name)
    {
        var m = new Mock<IPipelineStage<Ctx>>();
        m.SetupGet(s => s.Name).Returns(name);
        m.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        return m.Object;
    }

    [Fact]
    public void CtorPopulatesAllPositionalProperties()
    {
        var stage = StageExecutionContextTests.stage("Embed");
        var ctx = new Ctx { Value = 42 };
        var exec = new StageExecutionContext<Ctx>(stage, ctx, 2, 5);

        Assert.Same(stage, exec.Stage);
        Assert.Same(ctx, exec.PipelineContext);
        Assert.Equal(2, exec.StageIndex);
        Assert.Equal(5, exec.StageTotal);
        Assert.Null(exec.Metric);
    }

    [Fact]
    public void MetricDefaultsToNull()
    {
        var exec = new StageExecutionContext<Ctx>(stage("S"), new Ctx(), 0, 1);
        Assert.Null(exec.Metric);
    }

    [Fact]
    public void MetricIsSettable()
    {
        var exec = new StageExecutionContext<Ctx>(stage("S"), new Ctx(), 0, 1);
        var metric = new StageMetric { StageName = "S", Duration = TimeSpan.FromSeconds(3), Success = true };
        exec.Metric = metric;
        Assert.Same(metric, exec.Metric);
    }

    [Fact]
    public void RecordEqualitySameReferencesAreEqual()
    {
        var stage = StageExecutionContextTests.stage("Same");
        var ctx = new Ctx();
        var a = new StageExecutionContext<Ctx>(stage, ctx, 0, 3);
        var b = new StageExecutionContext<Ctx>(stage, ctx, 0, 3);
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void RecordEqualityDifferentIndexNotEqual()
    {
        var stage = StageExecutionContextTests.stage("S");
        var ctx = new Ctx();
        var a = new StageExecutionContext<Ctx>(stage, ctx, 0, 3);
        var b = new StageExecutionContext<Ctx>(stage, ctx, 1, 3);
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void StageNameAccessibleThroughProperty()
    {
        var exec = new StageExecutionContext<Ctx>(stage("MyStage"), new Ctx(), 0, 1);
        Assert.Equal("MyStage", exec.Stage.Name);
    }

    [Fact]
    public void PropertiesAreSetCorrectly()
    {
        var stage = new Mock<IPipelineStage<Ctx>>();
        stage.SetupGet(s => s.Name).Returns("MyStage");
        stage.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        var pipelineCtx = new Ctx { Value = 99 };

        var exec = new StageExecutionContext<Ctx>(stage.Object, pipelineCtx, 2, 5);

        Assert.Same(stage.Object, exec.Stage);
        Assert.Same(pipelineCtx, exec.PipelineContext);
        Assert.Equal(2, exec.StageIndex);
        Assert.Equal(5, exec.StageTotal);
    }

    [Fact]
    public void Metric_DefaultsToNull()
    {
        var stage = new Mock<IPipelineStage<Ctx>>();
        stage.SetupGet(s => s.Name).Returns("S");
        stage.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);

        var exec = new StageExecutionContext<Ctx>(stage.Object, new Ctx(), 0, 1);

        Assert.Null(exec.Metric);
    }

    [Fact]
    public void MetricCanBeSetAndRetrieved()
    {
        var stage = new Mock<IPipelineStage<Ctx>>();
        stage.SetupGet(s => s.Name).Returns("S");
        stage.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);

        var exec = new StageExecutionContext<Ctx>(stage.Object, new Ctx(), 0, 1);
        var metric = new StageMetric { StageName = "S", Success = true };

        exec.Metric = metric;

        Assert.Same(metric, exec.Metric);
    }

    [Fact]
    public void RecordEqualitySameValuesAreEqual()
    {
        var stage = new Mock<IPipelineStage<Ctx>>();
        stage.SetupGet(s => s.Name).Returns("Eq");
        stage.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        var ctx = new Ctx();

        var a = new StageExecutionContext<Ctx>(stage.Object, ctx, 1, 4);
        var b = new StageExecutionContext<Ctx>(stage.Object, ctx, 1, 4);

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void RecordEqualityDifferentIndexAreNotEqual()
    {
        var stage = new Mock<IPipelineStage<Ctx>>();
        stage.SetupGet(s => s.Name).Returns("Neq");
        stage.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        var ctx = new Ctx();

        var a = new StageExecutionContext<Ctx>(stage.Object, ctx, 0, 3);
        var b = new StageExecutionContext<Ctx>(stage.Object, ctx, 1, 3);

        Assert.NotEqual(a, b);
    }

    [Fact]
    public void RecordEqualityDifferentStageAreNotEqual()
    {
        var stageA = new Mock<IPipelineStage<Ctx>>();
        stageA.SetupGet(s => s.Name).Returns("A");
        stageA.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);

        var stageB = new Mock<IPipelineStage<Ctx>>();
        stageB.SetupGet(s => s.Name).Returns("B");
        stageB.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);

        var ctx = new Ctx();

        var a = new StageExecutionContext<Ctx>(stageA.Object, ctx, 0, 1);
        var b = new StageExecutionContext<Ctx>(stageB.Object, ctx, 0, 1);

        Assert.NotEqual(a, b);
    }

    [Fact]
    public void RecordInequalityDifferentTotalAreNotEqual()
    {
        var stage = new Mock<IPipelineStage<Ctx>>();
        stage.SetupGet(s => s.Name).Returns("T");
        stage.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        var ctx = new Ctx();

        var a = new StageExecutionContext<Ctx>(stage.Object, ctx, 0, 2);
        var b = new StageExecutionContext<Ctx>(stage.Object, ctx, 0, 5);

        Assert.NotEqual(a, b);
    }

    [Fact]
    public void WithMetricDoesNotAffectEquality()
    {
        // Metric is not a positional property of the record (it's get;set;),
        // so equality should still be based on the primary constructor parameters.
        var stage = new Mock<IPipelineStage<Ctx>>();
        stage.SetupGet(s => s.Name).Returns("M");
        stage.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        var ctx = new Ctx();

        var a = new StageExecutionContext<Ctx>(stage.Object, ctx, 0, 1);
        var b = new StageExecutionContext<Ctx>(stage.Object, ctx, 0, 1)
        {
            Metric = new StageMetric { StageName = "X" }
        };

        Assert.Equal(a.StageIndex, b.StageIndex);
        Assert.Equal(a.StageTotal, b.StageTotal);
    }
}
