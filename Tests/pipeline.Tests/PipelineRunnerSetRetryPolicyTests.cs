namespace Pipeline.Tests;

// ─────────────────────────────────────────────────────────────────────────────
// PipelineRunner<TContext>.SetRetryPolicy – additional edge cases
// ─────────────────────────────────────────────────────────────────────────────
public sealed class PipelineRunnerSetRetryPolicyTests
{
    public sealed record Ctx
    {
        public int Calls { get; set; }
    }

    private sealed class FailingStage(Ctx ctx, Exception ex) : IPipelineStage<Ctx>
    {
        public string Name => "Fail";
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(Ctx _) => true;
        public Task ExecuteAsync(Ctx context, CancellationToken _)
        {
            context.Calls++;
            throw ex;
        }
    }

    [Fact]
    public void SetRetryPolicyNonExistentNameThrowsKeyNotFound()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ex = Assert.Throws<KeyNotFoundException>(
            () => runner.SetRetryPolicy("Missing", 3, a => TimeSpan.Zero));
        Assert.Contains("Missing", ex.Message);
    }

    [Fact]
    public void SetRetryPolicyReturnsRunnerForChaining()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var stage = new Mock<IPipelineStage<Ctx>>();
        stage.SetupGet(s => s.Name).Returns("S");
        stage.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        runner.AddStage(stage.Object);

        IPipeline<Ctx> result = runner.SetRetryPolicy("S", 2, a => TimeSpan.FromMilliseconds(1));
        Assert.Same(runner, result);
    }

    [Fact]
    public async Task SetRetryPolicyWithOneAttemptAllowsExactlyOneRetry()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx();
        runner.AddStage(new FailingStage(ctx, new TimeoutException("t")));
        runner.SetRetryPolicy("Fail", 1, a => TimeSpan.FromMilliseconds(1));

        await Assert.ThrowsAsync<TimeoutException>(() => runner.ExecuteAsync(ctx, CancellationToken.None));
        // initial + 1 retry = 2 calls
        Assert.Equal(2, ctx.Calls);
    }
}
