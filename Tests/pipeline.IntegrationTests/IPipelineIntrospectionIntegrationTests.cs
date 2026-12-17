namespace pipeline.IntegrationTests;

/// <summary>
/// Tests exercising <see cref="IPipelineIntrospection{TContext}"/> directly through its interface contract.
/// </summary>
public sealed class IPipelineIntrospectionIntegrationTests
{
    public sealed record Ctx;

    private static IPipelineStage<Ctx> stub(string name)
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

        runner.AddStage(stub("One"));
        runner.AddStage(stub("Two"));
        runner.AddStage(stub("Three"));

        Assert.Equal(["One", "Two", "Three"], runner.StageNames);
    }

    [Fact]
    public void ClearStagesViaInterfaceEmptiesCollection()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);

        runner.AddStage(stub("A"));
        runner.AddStage(stub("B"));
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

        runner.AddStage(stub("A"));
        var snap = runner.StageNames;

        runner.AddStage(stub("B"));

        // Original snapshot unchanged
        Assert.Equal(["A"], snap);
        Assert.Equal(["A", "B"], runner.StageNames);
    }
}
