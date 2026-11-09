namespace Pipeline.Tests;

// ─────────────────────────────────────────────────────────────────────────────
// PipelineRunner<TContext>.UseMiddleware – null guard & return value
// ─────────────────────────────────────────────────────────────────────────────
public sealed class PipelineRunnerUseMiddlewareTests
{
    public sealed record Ctx
    {
        public List<string> Log { get; } = [];
    }

    private sealed class Echo(Ctx ctx) : IPipelineStage<Ctx>
    {
        public string Name => "Echo";
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(Ctx _) => true;
        public Task ExecuteAsync(Ctx _, CancellationToken ct) => Task.CompletedTask;
    }

    [Fact]
    public void UseMiddlewareNullDelegateThrowsArgumentNull()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        Assert.Throws<ArgumentNullException>(() =>
            runner.UseMiddleware(null!));
    }

    [Fact]
    public async Task UseMiddlewareReturnsRunnerForChaining()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var result = runner.UseMiddleware(async (_, next, _) => await next().ConfigureAwait(false));
        Assert.Same(runner, result);
    }
}
