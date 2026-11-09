namespace Pipeline.Tests;

// ─────────────────────────────────────────────────────────────────────────────
// PipelineRunner<TContext>.ExecuteAsync – empty pipeline (zero stages)
// ─────────────────────────────────────────────────────────────────────────────
public sealed class PipelineRunnerEmptyPipelineTests
{
    public sealed record Ctx
    {
        public int Value { get; set; }
    }

    [Fact]
    public async Task ExecuteAsyncWithNoStagesReturnsContextUnchanged()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx { Value = 99 };

        var result = await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Same(ctx, result);
        Assert.Equal(99, result.Value);
    }

    [Fact]
    public async Task ExecuteAsyncWithNoStagesAndCancelledTokenThrows()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => runner.ExecuteAsync(ctx, cts.Token));
    }
}
