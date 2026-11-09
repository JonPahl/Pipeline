namespace pipeline.IntegrationTests;

/// <summary>
/// Tests for the C# 14 extension-member and static-extension integration
/// with <see cref="PipelineRunner{TContext}"/>.
/// </summary>
public sealed class PipelineRunnerExtensionsIntegrationTests
{
    public sealed record Ctx { public int N { get; set; } }

    private sealed class NStage(Ctx ctx) : IPipelineStage<Ctx>
    {
        public string Name => $"N{++_counter}";
        private static int _counter;
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(Ctx cancellationToken) => true;
        public Task ExecuteAsync(Ctx context, CancellationToken cancellationToken)
        {
            context.N++;
            return Task.CompletedTask;
        }
    }

    private static IPipelineStage<Ctx> Stub(string name)
    {
        var m = new Mock<IPipelineStage<Ctx>>();
        m.SetupGet(s => s.Name).Returns(name);
        m.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        return m.Object;
    }

    [Fact]
    public void GetStageNamesSnapshotEmptyReturnsEmptyReadOnly()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var snap = runner.GetStageNamesSnapshot();
        Assert.Empty(snap);
        Assert.IsType<IReadOnlyList<string>>(snap, exactMatch: false);
    }

    [Fact]
    public void GetStageNamesSnapshotAfterAddAndRemoveReflectsState()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(Stub("X"));
        runner.AddStage(Stub("Y"));
        runner.AddStage(Stub("Z"));
        runner.RemoveStage("Y");

        Assert.Equal(["X", "Z"], runner.GetStageNamesSnapshot());
    }

    [Fact]
    public void ClearStagesCoreWipesAllSubsequentAddsWork()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(Stub("A"));
        runner.AddStage(Stub("B"));
        runner.ClearStagesCore();
        Assert.Empty(runner.GetStageNamesSnapshot());

        // Pipeline should still be usable after clear
        runner.AddStage(Stub("C"));
        Assert.Equal(["C"], runner.GetStageNamesSnapshot());
    }

    [Fact]
    public async Task FullLifecycleAddExecuteInspectClearReAdd()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx();
        var s1 = new NStage(ctx);
        var s2 = new NStage(ctx);

        runner.AddStage(s1).AddStage(s2);
        Assert.Equal(2, runner.GetStageNamesSnapshot().Count);

        await runner.ExecuteAsync(ctx, CancellationToken.None);
        Assert.Equal(2, ctx.N);

        runner.ClearStagesCore();
        Assert.Empty(runner.GetStageNamesSnapshot());

        // Re-add after clear
        runner.AddStage(Stub("PostClear"));
        Assert.Equal(["PostClear"], runner.GetStageNamesSnapshot());
    }

    [Fact]
    public void SnapshotIsImmutableCopy()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(Stub("A"));
        var snap = runner.GetStageNamesSnapshot();

        runner.AddStage(Stub("B"));

        // Original snapshot unchanged
        Assert.Equal(["A"], snap);
        Assert.Equal(["A", "B"], runner.GetStageNamesSnapshot());
    }
}
