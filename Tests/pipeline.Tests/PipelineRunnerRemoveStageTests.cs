namespace Pipeline.Tests;

// ─────────────────────────────────────────────────────────────────────────────
// PipelineRunner<TContext>.RemoveStage – additional edge cases
// ─────────────────────────────────────────────────────────────────────────────
public sealed class PipelineRunnerRemoveStageTests
{
    public sealed record Ctx;

    private static IPipelineStage<Ctx> Stage(string name)
    {
        var m = new Mock<IPipelineStage<Ctx>>();
        m.SetupGet(s => s.Name).Returns(name);
        m.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        return m.Object;
    }

    [Fact]
    public void RemoveStageNonExistentNameThrowsKeyNotFound()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(Stage("Real"));
        var ex = Assert.Throws<KeyNotFoundException>(() => runner.RemoveStage("Ghost"));
        Assert.Contains("Ghost", ex.Message);
    }

    [Fact]
    public void RemoveStageLastRemainingStageLeavesEmptyPipeline()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(Stage("Only"));
        runner.RemoveStage("Only");
        Assert.Empty(runner.StageNames);
    }

    [Fact]
    public void RemoveStageReturnsRunnerForChaining()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(Stage("A")).AddStage(Stage("B"));
        IPipeline<Ctx> result = runner.RemoveStage("A");
        Assert.Same(runner, result);
    }
}
