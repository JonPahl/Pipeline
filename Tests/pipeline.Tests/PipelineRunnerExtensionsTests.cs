namespace Pipeline.Tests;

/// <summary>Tests for C# 14 extension methods on <see cref="PipelineRunner{TContext}"/>.</summary>
public sealed class PipelineRunnerExtensionsTests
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
    public void GetStageNamesSnapshotNoStagesReturnsEmpty()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);

        var snapshot = runner.GetStageNamesSnapshot();

        Assert.Empty(snapshot);
    }

    [Fact]
    public void GetStageNamesSnapshotMultipleStagesReturnsInOrder()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(stage("Alpha"));
        runner.AddStage(stage("Beta"));
        runner.AddStage(stage("Gamma"));

        var snapshot = runner.GetStageNamesSnapshot();

        Assert.Equal(["Alpha", "Beta", "Gamma"], snapshot);
    }

    [Fact]
    public void GetStageNamesSnapshotReturnsReadOnlyList()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(stage("X"));

        var snapshot = runner.GetStageNamesSnapshot();

        Assert.IsType<IReadOnlyList<string>>(snapshot, exactMatch: false);
    }

    [Fact]
    public void ClearStagesCoreAfterAddingRemovesAll()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(stage("A"));
        runner.AddStage(stage("B"));

        runner.ClearStagesCore();

        Assert.Empty(runner.GetStageNamesSnapshot());
    }

    //[Fact]
    //public void ClearStagesCore_NoStages_NoException()
    //{
    //    var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);

    //    Assert.DoesNotThrow(() => runner.ClearStagesCore());
    //}

    [Fact]
    public void GetStageNamesSnapshotAfterRemoveReflectsRemoval()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(stage("A"));
        runner.AddStage(stage("B"));
        runner.AddStage(stage("C"));
        runner.RemoveStage("B");

        Assert.Equal(["A", "C"], runner.GetStageNamesSnapshot());
    }
}
