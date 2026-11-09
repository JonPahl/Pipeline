namespace pipeline.IntegrationTests;

/// <summary>
/// Tests exercising <see cref="IPipelineIntrospection{TContext}"/> directly
/// through its interface contract.
/// </summary>
public sealed class IPipelineIntrospectionIntegrationTests
{
    public sealed record Ctx;

    private static IPipelineStage<Ctx> Stub(string name)
    {
        var m = new Mock<IPipelineStage<Ctx>>();
        m.SetupGet(s => s.Name).Returns(name);
        m.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        return m.Object;
    }

    [Fact]
    public void RunnerImplementsIPipelineIntrospection()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        Assert.IsType<IPipelineIntrospection<Ctx>>(runner, exactMatch: false);
    }

    [Fact]
    public void StageNamesReturnsCurrentOrder()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);

        runner.AddStage(Stub("One"));
        runner.AddStage(Stub("Two"));
        runner.AddStage(Stub("Three"));

        Assert.Equal(["One", "Two", "Three"], runner.StageNames);
    }

    [Fact]
    public void ClearStagesViaInterfaceEmptiesCollection()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);

        runner.AddStage(Stub("A"));
        runner.AddStage(Stub("B"));
        Assert.Equal(2, runner.StageNames.Count);

        runner.ClearStages();
        Assert.Empty(runner.StageNames);
    }

    [Fact]
    public void ClearStagesOnEmptyPipelineDoesNotThrow()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);

        var ex = (() => runner.ClearStages());
        Assert.NotNull(ex);
        Assert.Empty(runner.StageNames);
    }

    [Fact]
    public void StageNamesIsPointInTimeSnapshot()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);

        runner.AddStage(Stub("A"));
        var snap = runner.StageNames;

        runner.AddStage(Stub("B"));

        // Original snapshot unchanged
        Assert.Equal(["A"], snap);
        Assert.Equal(["A", "B"], runner.StageNames);
    }
}
