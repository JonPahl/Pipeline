namespace Pipeline.Tests;
/// <summary>
/// Verifies that multiple middleware delegates compose in the correct
/// onion-order (first-registered is outermost) and that exceptions
/// propagate through the chain.
/// </summary>
public sealed class PipelineRunnerMiddlewareOrderTests
{
    public sealed record Ctx
    {
        public List<string> Log { get; } = [];
    }

    private sealed class TrivialStage : IPipelineStage<Ctx>
    {
        public string Name => "Core";
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(Ctx _) => true;
        public Task ExecuteAsync(Ctx _, CancellationToken ct) => Task.CompletedTask;
    }

    [Fact]
    public async Task ThreeMiddlewaresExecuteInRegistrationOrderOutermostFirst()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(new TrivialStage());

        var order = new List<string>();
        runner.UseMiddleware(async (_, next, _) =>
        {
            order.Add("M1-in");
            await next().ConfigureAwait(false);
            order.Add("M1-out");
        });
        runner.UseMiddleware(async (_, next, _) =>
        {
            order.Add("M2-in");
            await next().ConfigureAwait(false);
            order.Add("M2-out");
        });
        runner.UseMiddleware(async (_, next, _) =>
        {
            order.Add("M3-in");
            await next().ConfigureAwait(false);
            order.Add("M3-out");
        });

        await runner.ExecuteAsync(new Ctx(), CancellationToken.None);

        // First-registered middleware is the outermost wrapper.
        Assert.Equal(["M1-in", "M2-in", "M3-in", "M3-out", "M2-out", "M1-out"], order);
    }

    [Fact]
    public async Task MiddlewareExceptionPropagatesAndShortCircuitsInner()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(new TrivialStage());

        var innerRan = false;
        runner.UseMiddleware(async (_, next, _) => throw new InvalidOperationException("outer-mw"));
        runner.UseMiddleware(async (_, next, _) =>
        {
            innerRan = true;
            await next().ConfigureAwait(false);
        });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            runner.ExecuteAsync(new Ctx(), CancellationToken.None));

        Assert.Equal("outer-mw", ex.Message);
        Assert.False(innerRan, "Inner middleware should not run when outer throws before next()");
    }

    [Fact]
    public async Task ZeroStagesExecuteAsyncReturnsContextImmediately()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx();

        var result = await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Same(ctx, result);
        Assert.Empty(ctx.Log);
    }

    [Fact]
    public async Task MiddlewareRunsForEachStageWithCorrectIndex()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);

        var s1 = new Mock<IPipelineStage<Ctx>>();
        s1.SetupGet(x => x.Name).Returns("One");
        s1.SetupGet(x => x.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        s1.Setup(x => x.ShouldRun(It.IsAny<Ctx>())).Returns(true);
        s1.Setup(x => x.ExecuteAsync(It.IsAny<Ctx>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var s2 = new Mock<IPipelineStage<Ctx>>();
        s2.SetupGet(x => x.Name).Returns("Two");
        s2.SetupGet(x => x.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        s2.Setup(x => x.ShouldRun(It.IsAny<Ctx>())).Returns(true);
        s2.Setup(x => x.ExecuteAsync(It.IsAny<Ctx>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        runner.AddStage(s1.Object);
        runner.AddStage(s2.Object);

        var indices = new List<int>();
        runner.UseMiddleware(async (execCtx, next, _) =>
        {
            indices.Add(execCtx.StageIndex);
            await next().ConfigureAwait(false);
        });

        await runner.ExecuteAsync(new Ctx(), CancellationToken.None);

        Assert.Equal([0, 1], indices);
    }

    [Fact]
    public async Task MiddlewareAfterSkippedStageDoesNotExecute()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);

        var skipper = new Mock<IPipelineStage<Ctx>>();
        skipper.SetupGet(x => x.Name).Returns("Skip");
        skipper.SetupGet(x => x.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        skipper.Setup(x => x.ShouldRun(It.IsAny<Ctx>())).Returns(false);
        skipper.Setup(x => x.ExecuteAsync(It.IsAny<Ctx>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        runner.AddStage(skipper.Object);

        var mwRan = false;
        runner.UseMiddleware(async (_, next, _) =>
        {
            mwRan = true;
            await next().ConfigureAwait(false);
        });

        await runner.ExecuteAsync(new Ctx(), CancellationToken.None);

        Assert.False(mwRan, "Middleware should not execute for a skipped stage");
    }

    [Fact]
    public async Task ConcurrentExecutionsWithMiddlewareAllComplete()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(new TrivialStage());

        runner.UseMiddleware(async (_, next, _) =>
        {
            await Task.Yield();
            await next().ConfigureAwait(false);
        });

        var tasks = Enumerable.Range(0, 5)
            .Select(_ => runner.ExecuteAsync(new Ctx(), CancellationToken.None))
            .ToArray();

        var results = await Task.WhenAll(tasks);

        Assert.All(results, r => Assert.NotNull(r));
    }
}
