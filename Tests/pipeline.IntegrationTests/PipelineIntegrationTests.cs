namespace pipeline.IntegrationTests;

/// <summary>
/// End-to-end integration tests exercising the full pipeline stack:
/// stages → middleware chain → output writer → context flow.
/// </summary>
public sealed class PipelineIntegrationTests : IDisposable
{
    public sealed record FlowCtx
    {
        public List<string> ExecutionTrace { get; } = [];
        public int Counter { get; set; }
        public string? LastError { get; set; }
    }

    private sealed class TracingStage(string name) : IPipelineStage<FlowCtx>
    {
        public string Name => name;
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(FlowCtx cancellationToken) => true;
        public Task ExecuteAsync(FlowCtx context, CancellationToken cancellationToken)
        {
            context.ExecutionTrace.Add($"exec:{Name}");
            context.Counter++;
            return Task.CompletedTask;
        }
    }

    private sealed class ConditionalStage(bool gate) : IPipelineStage<FlowCtx>
    {
        public string Name => "Conditional";
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(FlowCtx cancellationToken) => gate;
        public Task ExecuteAsync(FlowCtx context, CancellationToken cancellationToken)
        {
            context.ExecutionTrace.Add("exec:Conditional");
            return Task.CompletedTask;
        }
    }

    private sealed class FailingStage(Exception ex) : IPipelineStage<FlowCtx>
    {
        public string Name => "Failing";
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(FlowCtx cancellationToken) => true;
        public Task ExecuteAsync(FlowCtx context, CancellationToken cancellationToken) => throw ex;
    }

    private sealed class FlakyStage(int succeedAfter) : IPipelineStage<FlowCtx>
    {
        private int _attempts;
        public string Name => "Flaky";
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(FlowCtx cancellationToken) => true;

        public Task ExecuteAsync(FlowCtx context, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _attempts);
            if (_attempts <= succeedAfter)
            {
                throw new TimeoutException($"transient #{_attempts}");
            }

            context.ExecutionTrace.Add("exec:Flaky-recovered");
            return Task.CompletedTask;
        }
    }

    // ── Full Pipeline Execution ─────────────────────────────────────────

    [Fact]
    public async Task ExecuteAsyncThreeStagesAllExecuteInOrder()
    {
        var runner = new PipelineRunner<FlowCtx>(NullLogger<PipelineRunner<FlowCtx>>.Instance);
        var ctx = new FlowCtx();

        runner
            .AddStage(new TracingStage("Parse"))
            .AddStage(new TracingStage("Transform"))
            .AddStage(new TracingStage("Emit"));

        var result = await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Same(ctx, result);
        Assert.Equal(3, ctx.Counter);
        Assert.Equal(["exec:Parse", "exec:Transform", "exec:Emit"], ctx.ExecutionTrace);
    }

    [Fact]
    public async Task ExecuteAsyncConditionalStageFalseSkipsButContinues()
    {
        var runner = new PipelineRunner<FlowCtx>(NullLogger<PipelineRunner<FlowCtx>>.Instance);
        var ctx = new FlowCtx();

        runner
            .AddStage(new TracingStage("A"))
            .AddStage(new ConditionalStage(gate: false))
            .AddStage(new TracingStage("C"));

        await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Equal(2, ctx.Counter);
        Assert.DoesNotContain("exec:Conditional", ctx.ExecutionTrace);
        Assert.Equal(["exec:A", "exec:C"], ctx.ExecutionTrace);
    }

    [Fact]
    public async Task ExecuteAsyncFailingStageThrowsPipelineStageException()
    {
        var runner = new PipelineRunner<FlowCtx>(NullLogger<PipelineRunner<FlowCtx>>.Instance);

        var logger = Mock.Of<ILogger>();
        var writer = Mock.Of<IOutputWriter>();

        runner.UseMiddleware((ctx, next, ct) => new ExceptionHandlingMiddleware<FlowCtx>(logger, writer).Invoke(ctx, next, ct))
            .UseMiddleware((ctx, next, ct) => new StageTimingMiddleware<FlowCtx>(logger).Invoke(ctx, next, ct))
            .UseMiddleware((ctx, next, ct) => new ProgressMiddleware<FlowCtx>(writer).Invoke(ctx, next, ct));

        var ctx = new FlowCtx();
        var inner = new InvalidOperationException("disk full");

        runner.AddStage(new TracingStage("Good"));
        runner.AddStage(new FailingStage(inner));
        runner.AddStage(new TracingStage("Never"));

        var ex = await Assert.ThrowsAsync<PipelineStageException>(
            () => runner.ExecuteAsync(ctx, CancellationToken.None));

        Assert.Equal("Failing", ex.StageName);
        Assert.Contains("disk full", ex.Message);
        Assert.Same(inner, ex.InnerException);
        // "Never" must not have executed
        Assert.DoesNotContain("exec:Never", ctx.ExecutionTrace);
        Assert.Equal(1, ctx.Counter);
    }

    [Fact]
    public async Task ExecuteAsyncAlreadyCancelledTokenThrowsBeforeAnyStage()
    {
        var runner = new PipelineRunner<FlowCtx>(NullLogger<PipelineRunner<FlowCtx>>.Instance);
        var ctx = new FlowCtx();

        var tokenCheckingStage = new Mock<IPipelineStage<FlowCtx>>();
        tokenCheckingStage.SetupGet(s => s.Name).Returns("TokenChecker");
        tokenCheckingStage.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        tokenCheckingStage.Setup(s => s.ShouldRun(It.IsAny<FlowCtx>())).Returns(true);
        tokenCheckingStage
            .Setup(s => s.ExecuteAsync(It.IsAny<FlowCtx>(), It.IsAny<CancellationToken>()))
            .Callback<FlowCtx, CancellationToken>((_, ct) => ct.ThrowIfCancellationRequested())
            .Returns(Task.CompletedTask);

        runner.AddStage(tokenCheckingStage.Object);

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => runner.ExecuteAsync(ctx, cts.Token));

        Assert.Empty(ctx.ExecutionTrace);
        Assert.Equal(0, ctx.Counter);
    }

    // ── Retry Policy Integration ────────────────────────────────────────

    [Fact]
    public async Task ExecuteAsyncRetryPolicyTransientFailureSucceedsAfterRetry()
    {
        var runner = new PipelineRunner<FlowCtx>(NullLogger<PipelineRunner<FlowCtx>>.Instance);
        var ctx = new FlowCtx();

        var flaky = new FlakyStage(succeedAfter: 2);
        var policy = Policy
            .Handle<TimeoutException>()
            .WaitAndRetryAsync(3, _ => TimeSpan.FromMilliseconds(1));

        runner.AddStage(flaky, policy);

        var result = await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Same(ctx, result);
        Assert.Contains("exec:Flaky-recovered", ctx.ExecutionTrace);
    }

    [Fact]
    public async Task ExecuteAsyncRetryPolicyExhaustedRetriesThrows()
    {
        var runner = new PipelineRunner<FlowCtx>(NullLogger<PipelineRunner<FlowCtx>>.Instance);
        var ctx = new FlowCtx();

        var alwaysFails = new FailingStage(new TimeoutException("always"));
        var policy = Policy
            .Handle<TimeoutException>()
            .WaitAndRetryAsync(2, _ => TimeSpan.FromMilliseconds(1));

        runner.AddStage(alwaysFails, policy);

        await Assert.ThrowsAsync<TimeoutException>(
            () => runner.ExecuteAsync(ctx, CancellationToken.None));
    }

    [Fact]
    public async Task SetRetryPolicyUpdatesExistingStageAffectsSubsequentRuns()
    {
        var runner = new PipelineRunner<FlowCtx>(NullLogger<PipelineRunner<FlowCtx>>.Instance);
        var ctx = new FlowCtx();
        var flaky = new FlakyStage(succeedAfter: 1);

        runner.AddStage(flaky);
        runner.SetRetryPolicy("Flaky", maxAttempts: 3, backOff: _ => TimeSpan.FromMilliseconds(1));

        var result = await runner.ExecuteAsync(ctx, CancellationToken.None);
        Assert.Contains("exec:Flaky-recovered", ctx.ExecutionTrace);
    }

    [Fact]
    public async Task ReorderMovesStageExecutionReflectsNewOrder()
    {
        var runner = new PipelineRunner<FlowCtx>(NullLogger<PipelineRunner<FlowCtx>>.Instance);
        var ctx = new FlowCtx();

        runner
            .AddStage(new TracingStage("First"))
            .AddStage(new TracingStage("Second"))
            .AddStage(new TracingStage("Third"));

        runner.Reorder("Third", 0);

        await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Equal(["exec:Third", "exec:First", "exec:Second"], ctx.ExecutionTrace);
    }

    [Fact]
    public void ReorderInvalidNameThrowsKeyNotFound()
    {
        var runner = new PipelineRunner<FlowCtx>(NullLogger<PipelineRunner<FlowCtx>>.Instance);
        runner.AddStage(new TracingStage("A"));

        Assert.Throws<KeyNotFoundException>(() => runner.Reorder("Ghost", 0));
    }

    // ── RemoveStage Integration ─────────────────────────────────────────

    [Fact]
    public async Task RemoveStageRemovedStageDoesNotExecute()
    {
        var runner = new PipelineRunner<FlowCtx>(NullLogger<PipelineRunner<FlowCtx>>.Instance);
        var ctx = new FlowCtx();

        runner
            .AddStage(new TracingStage("Keep"))
            .AddStage(new TracingStage("Drop"));

        runner.RemoveStage("Drop");

        await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Equal(["exec:Keep"], ctx.ExecutionTrace);
    }

    // ── Fluent Chaining ─────────────────────────────────────────────────

    [Fact]
    public void FluentChainAddRemoveReorderConfiguresCorrectly()
    {
        var runner = new PipelineRunner<FlowCtx>(NullLogger<PipelineRunner<FlowCtx>>.Instance);

        var result = runner
            .AddStage(new TracingStage("A"))
            .AddStage(new TracingStage("B"))
            .AddStage(new TracingStage("C"))
            .RemoveStage("B")
            .Reorder("C", 0)
            .SetRetryPolicy("A", 3, a => TimeSpan.FromMilliseconds(10));

        Assert.Same(runner, result);
        Assert.Equal(["C", "A"], runner.GetStageNamesSnapshot());
    }

    public void Dispose() { }
}
