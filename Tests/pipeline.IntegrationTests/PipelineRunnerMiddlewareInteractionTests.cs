namespace pipeline.IntegrationTests;

/// <summary>
/// Integration tests verifying middleware interaction patterns:
/// ordering, exception propagation through the chain, and
/// middleware visibility into stage context.
/// </summary>
public sealed class PipelineRunnerMiddlewareInteractionTests
{
    private sealed record Ctx
    {
        public List<string> Log { get; } = [];
    }

    private sealed class EchoStage(Ctx ctx) : IPipelineStage<Ctx>
    {
        public string Name => "Echo";
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(Ctx _) => true;
        public Task ExecuteAsync(Ctx context, CancellationToken cancellationToken)
        {
            context.Log.Add("stage-executed");
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task SingleMiddlewareWrapsStage()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx();
        runner.AddStage(new EchoStage(ctx));

        runner.UseMiddleware(async (execCtx, next, _) =>
        {
            ctx.Log.Add($"mw-before:{execCtx.Stage.Name}");
            await next().ConfigureAwait(false);
            ctx.Log.Add("mw-after");
        });

        await runner.ExecuteAsync(ctx, CancellationToken.None);
        Assert.Equal(["mw-before:Echo", "stage-executed", "mw-after"], ctx.Log);
    }

    [Fact]
    public async Task ThreeMiddlewaresExecuteInLIFOOrder()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx();
        runner.AddStage(new EchoStage(ctx));

        runner.UseMiddleware(async (_, next, _) =>
        {
            ctx.Log.Add("M1-in");
            await next().ConfigureAwait(false);
            ctx.Log.Add("M1-out");
        });
        runner.UseMiddleware(async (_, next, _) =>
        {
            ctx.Log.Add("M2-in");
            await next().ConfigureAwait(false);
            ctx.Log.Add("M2-out");
        });
        runner.UseMiddleware(async (_, next, _) =>
        {
            ctx.Log.Add("M3-in");
            await next().ConfigureAwait(false);
            ctx.Log.Add("M3-out");
        });

        await runner.ExecuteAsync(ctx, CancellationToken.None);

        // Last registered is outermost
        Assert.Equal(
            ["M1-in", "M2-in", "M3-in", "stage-executed", "M3-out", "M2-out", "M1-out"],
            ctx.Log);
    }

    [Fact]
    public async Task MiddlewareSeesCorrectStageIndexAndTotal()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx();

        runner.AddStage(new EchoStage(ctx));
        // Add two more distinct stages
        runner.AddStage(new NamedStage(ctx, "Second"));
        runner.AddStage(new NamedStage(ctx, "Third"));

        var indices = new List<string>();
        runner.UseMiddleware(async (execCtx, next, _) =>
        {
            indices.Add($"{execCtx.StageIndex}:{execCtx.StageTotal}");
            await next().ConfigureAwait(false);
        });

        await runner.ExecuteAsync(ctx, CancellationToken.None);
        Assert.Equal(["0:3", "1:3", "2:3"], indices);
    }

    private sealed class NamedStage(Ctx ctx, string name) : IPipelineStage<Ctx>
    {
        public string Name => name;
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(Ctx _) => true;
        public Task ExecuteAsync(Ctx context, CancellationToken cancellationToken)
        {
            context.Log.Add(Name);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task MiddlewareExceptionPropagatesThroughOuterLinks()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx();
        runner.AddStage(new EchoStage(ctx));

        var outerTrace = new List<string>();
        runner.UseMiddleware(async (_, next, _) =>
        {
            outerTrace.Add("outer-start");
            try
            {
                await next().ConfigureAwait(false);
            }
            finally
            {
                outerTrace.Add("outer-finally");
            }
        });
        runner.UseMiddleware(async (_, next, _) =>
        {
            await next().ConfigureAwait(false);
            throw new InvalidOperationException("inner-mw-fail");
        });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => runner.ExecuteAsync(ctx, CancellationToken.None));

        Assert.Equal(["outer-start", "outer-finally"], outerTrace);
    }

    [Fact]
    public async Task SkippedStageDoesNotTriggerMiddleware()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx();
        var mwCount = 0;

        runner.UseMiddleware(async (_, next, _) =>
        {
            mwCount++;
            await next().ConfigureAwait(false);
        });

        runner.AddStage(new SkipStage());
        runner.AddStage(new EchoStage(ctx));

        await runner.ExecuteAsync(ctx, CancellationToken.None);

        // Middleware only fires for stages that actually run
        Assert.Equal(1, mwCount);
    }

    private sealed class SkipStage : IPipelineStage<Ctx>
    {
        public string Name => "Skip";
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(Ctx _) => false;
        public Task ExecuteAsync(Ctx _, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Fact]
    public async Task MiddlewareReceivesCancellationAndPropagates()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx();
        runner.AddStage(new EchoStage(ctx));

        runner.UseMiddleware(async (_, next, ct) =>
        {
            ct.ThrowIfCancellationRequested(); // will throw
            await next().ConfigureAwait(false);
        });

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => runner.ExecuteAsync(ctx, cts.Token));
    }
}
