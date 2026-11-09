namespace Pipeline.Tests;

// ─────────────────────────────────────────────────────────────────────────────
// PipelineRunner<TContext>.StageNames – direct property access
// ─────────────────────────────────────────────────────────────────────────────
public sealed class PipelineRunnerStageNamesTests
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
    public void StageNamesEmptyWhenNoStagesRegistered()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        Assert.Empty(runner.StageNames);
    }

    [Fact]
    public void StageNamesReflectsRegistrationOrder()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(Stage("Alpha")).AddStage(Stage("Beta")).AddStage(Stage("Gamma"));
        Assert.Equal(new[] { "Alpha", "Beta", "Gamma" }, runner.StageNames);
    }

    [Fact]
    public void StageNamesReflectsAfterReorder()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(Stage("A")).AddStage(Stage("B")).AddStage(Stage("C"));
        runner.Reorder("C", 0);
        Assert.Equal(new[] { "C", "A", "B" }, runner.StageNames);
    }

    [Fact]
    public void StageNamesReflectsAfterRemove()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(Stage("A")).AddStage(Stage("B")).AddStage(Stage("C"));
        runner.RemoveStage("B");
        Assert.Equal(new[] { "A", "C" }, runner.StageNames);
    }

    [Fact]
    public void StageNamesReturnsIReadOnlyList()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(Stage("X"));
        Assert.IsType<IReadOnlyList<string>>(runner.StageNames, exactMatch: false);
    }
}
