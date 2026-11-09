namespace pipeline.IntegrationTests;

/// <summary>
/// Focused integration tests for retry-policy behavior in
/// <see cref="PipelineRunner{TContext}"/>: success-after-retry, retry
/// exhaustion, per-stage isolation, and policy replacement.
/// </summary>
public sealed class PipelineRunnerRetryIntegrationTests
{
    private sealed record Ctx
    {
        public int Attempts { get; set; }
    }

    private sealed class FlakyStage(Ctx ctx, int succeedAfter, string name = "Flaky") : IPipelineStage<Ctx>
    {
        public string Name => name;
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(Ctx _) => true;

        public Task ExecuteAsync(Ctx context, CancellationToken cancellationToken)
        {
            context.Attempts++;
            if (context.Attempts <= succeedAfter)
                throw new TimeoutException($"fail #{context.Attempts}");

            return Task.CompletedTask;
        }
    }

    private sealed class AlwaysFailStage(Ctx ctx) : IPipelineStage<Ctx>
    {
        public string Name => "AlwaysFail";
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(Ctx _) => true;
        public Task ExecuteAsync(Ctx _, CancellationToken cancellationToken) => throw new TimeoutException("permanent");
    }

    [Fact]
    public async Task RetrySucceedsOnSecondAttempt()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx();
        var policy = Policy.Handle<TimeoutException>()
                          .WaitAndRetryAsync(3, _ => TimeSpan.FromMilliseconds(1));

        runner.AddStage(new FlakyStage(ctx, succeedAfter: 1), policy);
        await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Equal(2, ctx.Attempts); // initial + 1 retry
    }

    [Fact]
    public async Task RetrySucceedsOnLastAllowedAttempt()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx();
        var policy = Policy.Handle<TimeoutException>()
                          .WaitAndRetryAsync(2, _ => TimeSpan.FromMilliseconds(1));

        runner.AddStage(new FlakyStage(ctx, succeedAfter: 2), policy);
        await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Equal(3, ctx.Attempts); // initial + 2 retries
    }

    [Fact]
    public async Task RetryExhaustedThrowsOriginalException()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx();
        var policy = Policy.Handle<TimeoutException>()
                          .WaitAndRetryAsync(2, _ => TimeSpan.FromMilliseconds(1));

        runner.AddStage(new AlwaysFailStage(ctx), policy);
        var ex = await Assert.ThrowsAsync<TimeoutException>(
            () => runner.ExecuteAsync(ctx, CancellationToken.None));

        Assert.Equal("permanent", ex.Message);
        Assert.Equal(3, ctx.Attempts); // initial + 2 retries
    }

    [Fact]
    public async Task NonMatchingExceptionNotRetried()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx();
        var policy = Policy.Handle<TimeoutException>()
                          .WaitAndRetryAsync(5, _ => TimeSpan.FromMilliseconds(1));

        // Stage throws a non-TimeoutException → policy won't catch it
        runner.AddStage(new ThrowOtherStage(ctx), policy);
        await Assert.ThrowsAsync<ArgumentException>(
            () => runner.ExecuteAsync(ctx, CancellationToken.None));

        Assert.Equal(1, ctx.Attempts); // no retry
    }

    private sealed class ThrowOtherStage(Ctx ctx) : IPipelineStage<Ctx>
    {
        public string Name => "Other";
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(Ctx _) => true;
        public Task ExecuteAsync(Ctx context, CancellationToken cancellationToken)
        {
            context.Attempts++;
            throw new ArgumentException("not retryable");
        }
    }

    [Fact]
    public async Task PerStageRetryIsolationOtherStagesUnaffected()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx();
        var policy = Policy.Handle<TimeoutException>()
                          .WaitAndRetryAsync(3, _ => TimeSpan.FromMilliseconds(1));

        var order = new List<string>();
        runner.AddStage(new TracingStage(ctx, "Before", order));
        runner.AddStage(new FlakyStage(ctx, 1, "RetryMe"), policy);
        runner.AddStage(new TracingStage(ctx, "After", order));

        await runner.ExecuteAsync(ctx, CancellationToken.None);
        Assert.Equal(["Before", "After"], order);
        Assert.Equal(2, ctx.Attempts); // only FlakyStage was attempted multiple times
    }

    private sealed class TracingStage(Ctx ctx, string name, List<string> order) : IPipelineStage<Ctx>
    {
        public string Name => name;
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(Ctx _) => true;
        public Task ExecuteAsync(Ctx _, CancellationToken cancellationToken)
        {
            order.Add(Name);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task SetRetryPolicyAfterAddOverridesNullPolicy()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx();
        runner.AddStage(new FlakyStage(ctx, 1, "Configured"));

        // Initially no policy → would throw on first failure
        runner.SetRetryPolicy("Configured", maxAttempts: 2, backOff: a => TimeSpan.FromMilliseconds(1));

        await runner.ExecuteAsync(ctx, CancellationToken.None);
        Assert.Equal(2, ctx.Attempts);
    }
}
