namespace pipeline.IntegrationTests;

/// <summary>
/// Verifies that CancellationToken propagates correctly through every layer:
/// runner → middleware → stage, and that partial state is preserved.
/// </summary>
public sealed class CancellationPropagationIntegrationTests
{
    public sealed record Ctx
    {
        public List<string> Completed { get; } = [];
    }

    private sealed class SlowStage(Ctx ctx, int delayMs) : IPipelineStage<Ctx>
    {
        public string Name => $"Slow_{delayMs}";
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(Ctx cancellationToken) => true;

        public async Task ExecuteAsync(Ctx context, CancellationToken cancellationToken)
        {
            await Task.Delay(delayMs, cancellationToken).ConfigureAwait(false);
            context.Completed.Add(Name);
        }
    }

    private sealed class ImmediateStage(Ctx ctx) : IPipelineStage<Ctx>
    {
        public string Name => "Immediate";
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(Ctx cancellationToken) => true;
        public Task ExecuteAsync(Ctx context, CancellationToken cancellationToken)
        {
            context.Completed.Add(Name);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task CancelledBeforeStartNoStagesExecute()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx();
        runner.AddStage(new ImmediateStage(ctx));

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => runner.ExecuteAsync(ctx, cts.Token));

        Assert.Empty(ctx.Completed);
    }

    [Fact]
    public async Task CancelDuringStageOnlyPriorStagesComplete()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx();

        runner
            .AddStage(new ImmediateStage(ctx))
            .AddStage(new SlowStage(ctx, delayMs: 5000));

        using var cts = new CancellationTokenSource(50);
        cts.CancelAfter(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => runner.ExecuteAsync(ctx, cts.Token));

        // Only the first (immediate) stage should have completed
        Assert.Contains("Immediate", ctx.Completed);
        Assert.DoesNotContain("Slow_5000", ctx.Completed);
    }

    //[Fact]
    //public async Task Middleware_Cancellation_WritesCancelledMessage()
    //{
    //    var writer = new Mock<IOutputWriter>();
    //    var progress = new ProgressMiddleware<Ctx>(writer.Object);
    //    var stage = new Mock<IPipelineStage<Ctx>>();
    //    stage.SetupGet(s => s.Name).Returns("Slow");

    //    var execCtx = new StageExecutionContext<Ctx>(stage.Object, new Ctx(), 0, 1);

    //    using var cts = new CancellationTokenSource();
    //    cts.Cancel();

    //    await Assert.ThrowsAsync<OperationCanceledException>(
    //        () => progress.Invoke(
    //            execCtx,
    //            () => Task.FromException(new OperationCanceledException(cts.Token)),
    //            cts.Token));

    //    writer.Verify(
    //        w => w.WriteLine(It.Is<string>(s => s.Contains("cancelled")),
    //        Times.Once));
    //}

    [Fact]
    public async Task StageChecksTokenInExecuteAsyncThrows()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);

        var cancelling = new Mock<IPipelineStage<Ctx>>();
        cancelling.SetupGet(s => s.Name).Returns("Checker");
        cancelling.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        cancelling.Setup(s => s.ShouldRun(It.IsAny<Ctx>())).Returns(true);
        cancelling
            .Setup(s => s.ExecuteAsync(It.IsAny<Ctx>(), It.IsAny<CancellationToken>()))
            .Callback<Ctx, CancellationToken>((_, ct) => ct.ThrowIfCancellationRequested())
            .Returns(Task.CompletedTask);

        runner.AddStage(cancelling.Object);

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => runner.ExecuteAsync(new Ctx(), cts.Token));
    }
}
