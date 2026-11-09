namespace Pipeline.Tests;

// ─────────────────────────────────────────────────────────────────────────────
// PipelineRunner<TContext>.Reorder – additional edge cases
// ─────────────────────────────────────────────────────────────────────────────
public sealed class PipelineRunnerReorderTests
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
    public void ReorderSingleStageToAnyIndexIsNoOp()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(Stage("Solo"));
        runner.Reorder("Solo", 5); // clamped to 0
        Assert.Equal(["Solo"], runner.StageNames);
    }

    [Fact]
    public void ReorderToLastIndexMovesToBack()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(Stage("A")).AddStage(Stage("B")).AddStage(Stage("C"));
        runner.Reorder("A", 2);
        Assert.Equal(["B", "A", "C"], runner.StageNames);
    }

    [Fact]
    public void ReorderReturnsRunnerForChaining()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(Stage("A")).AddStage(Stage("B"));
        IPipeline<Ctx> result = runner.Reorder("B", 0);
        Assert.Same(runner, result);
    }
}
