using Pipeline.Middleware;

namespace Pipeline.Tests;

public sealed class StageTimingMiddlewareTests
{
    public sealed record Ctx;

    private static StageExecutionContext<Ctx> makeContext(string name = "Timed")
    {
        var stage = new Mock<IPipelineStage<Ctx>>();
        stage.SetupGet(s => s.Name).Returns(name);
        return new StageExecutionContext<Ctx>(stage.Object, new Ctx(), 0, 1);
    }

    [Fact]
    public async Task InvokeSuccessSetsMetric()
    {
        var mw = new StageTimingMiddleware<Ctx>(NullLogger<StageTimingMiddleware<Ctx>>.Instance);
        var ctx = makeContext();

        await mw.Invoke(ctx, async () => await Task.Delay(10).ConfigureAwait(false), CancellationToken.None);

        Assert.NotNull(ctx.Metric);
        Assert.True(ctx.Metric.Success);
        Assert.Null(ctx.Metric.Error);
        Assert.Equal("Timed", ctx.Metric.StageName);
        Assert.True(ctx.Metric.Duration >= TimeSpan.FromMilliseconds(10));
    }

    [Fact]
    public async Task InvokeFailureSetsErrorMetric()
    {
        var mw = new StageTimingMiddleware<Ctx>(NullLogger<StageTimingMiddleware<Ctx>>.Instance);
        var ctx = makeContext("Broken");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            mw.Invoke(ctx, () => throw new InvalidOperationException("kaboom"), CancellationToken.None));

        Assert.Equal("kaboom", ex.Message);
        Assert.NotNull(ctx.Metric);
        Assert.False(ctx.Metric.Success);
        Assert.Contains("kaboom", ctx.Metric.Error);
    }

    [Fact]
    public async Task InvokeNullContextThrowsArgumentNull()
    {
        var mw = new StageTimingMiddleware<Ctx>(NullLogger<StageTimingMiddleware<Ctx>>.Instance);

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            mw.Invoke(null!, () => Task.CompletedTask, CancellationToken.None));
    }

    [Fact]
    public async Task InvokeNullNextThrowsArgumentNull()
    {
        var mw = new StageTimingMiddleware<Ctx>(NullLogger<StageTimingMiddleware<Ctx>>.Instance);
        var ctx = makeContext();

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            mw.Invoke(ctx, null!, CancellationToken.None));
    }

    [Fact]
    public async Task InvokeCancellationRequestedThrowsImmediately()
    {
        var mw = new StageTimingMiddleware<Ctx>(NullLogger<StageTimingMiddleware<Ctx>>.Instance);
        var ctx = makeContext();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            mw.Invoke(ctx, () => Task.CompletedTask, cts.Token));
    }

    [Fact]
    public async Task InvokeMetricRetryCountDefaultsToZero()
    {
        var mw = new StageTimingMiddleware<Ctx>(NullLogger<StageTimingMiddleware<Ctx>>.Instance);
        var ctx = makeContext();

        await mw.Invoke(ctx, async () => await Task.Yield(), CancellationToken.None);

        Assert.Equal(0, ctx.Metric!.RetryCount);
    }

    [Fact]
    public async Task InvokeMultipleStagesEachGetsOwnMetric()
    {
        var logger = NullLogger<StageTimingMiddleware<Ctx>>.Instance;
        var mw = new StageTimingMiddleware<Ctx>(logger);

        var ctx1 = makeContext("First");
        var ctx2 = makeContext("Second");

        await mw.Invoke(ctx1, async () => await Task.Delay(5).ConfigureAwait(false), CancellationToken.None);
        await mw.Invoke(ctx2, async () => await Task.Delay(5).ConfigureAwait(false), CancellationToken.None);

        Assert.Equal("First", ctx1.Metric!.StageName);
        Assert.Equal("Second", ctx2.Metric!.StageName);
    }
}
