namespace Pipeline.Tests;

public sealed class ExceptionHandlingMiddlewareTests
{
    public sealed record Ctx;
    public Mock<IOutputWriter> Writer;

    public ExceptionHandlingMiddlewareTests()
    {
        Writer = new Mock<IOutputWriter>();
    }

    private static StageExecutionContext<Ctx> makeContext(string stageName = "Test", int index = 0, int total = 1)
    {
        var stage = new Mock<IPipelineStage<Ctx>>();
        stage.SetupGet(s => s.Name).Returns(stageName);
        return new StageExecutionContext<Ctx>(stage.Object, new Ctx(), index, total);
    }

    [Fact]
    public async Task InvokeSuccessCallsNext()
    {
        var middleware = new ExceptionHandlingMiddleware<Ctx>(NullLogger<ExceptionHandlingMiddleware<Ctx>>.Instance, Writer.Object);
        var ctx = makeContext();
        var called = false;

        await middleware.Invoke(ctx, async () => { called = true; await Task.CompletedTask.ConfigureAwait(false); }, CancellationToken.None);

        Assert.True(called);
    }

    [Fact]
    public async Task InvokeNextThrowsWrapsInPipelineStageException()
    {
        var middleware = new ExceptionHandlingMiddleware<Ctx>(NullLogger<ExceptionHandlingMiddleware<Ctx>>.Instance, Writer.Object);
        var ctx = makeContext("BrokenStage");

        var ex = await Assert.ThrowsAsync<PipelineStageException>(() =>
            middleware.Invoke(ctx, () => throw new InvalidOperationException("oops"), CancellationToken.None));

        Assert.Equal("BrokenStage", ex.StageName);
        Assert.Contains("oops", ex.Message);
    }

    [Fact]
    public async Task InvokeNextThrowsSetsMetricError()
    {
        var middleware = new ExceptionHandlingMiddleware<Ctx>(NullLogger<ExceptionHandlingMiddleware<Ctx>>.Instance, Writer.Object);
        var ctx = makeContext();

        _ = await Assert.ThrowsAsync<PipelineStageException>(() =>
            middleware.Invoke(ctx, () => throw new Exception("fail"), CancellationToken.None));

        Assert.NotNull(ctx.Metric);
        Assert.False(ctx.Metric.Success);
        Assert.Contains("fail", ctx.Metric.Error);
    }

    [Fact]
    public async Task InvokeCancellationRequestedPropagatesOperationCanceled()
    {
        var middleware = new ExceptionHandlingMiddleware<Ctx>(NullLogger<ExceptionHandlingMiddleware<Ctx>>.Instance, Writer.Object);
        var ctx = makeContext();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            middleware.Invoke(ctx, () => Task.FromException(new OperationCanceledException(cts.Token)), cts.Token));
    }

    [Fact]
    public async Task InvokeNoPriorMetricCreatesNew()
    {
        var middleware = new ExceptionHandlingMiddleware<Ctx>(NullLogger<ExceptionHandlingMiddleware<Ctx>>.Instance, Writer.Object);
        var ctx = makeContext("Fresh");
        Assert.Null(ctx.Metric);

        _ = await Assert.ThrowsAsync<PipelineStageException>(() =>
            middleware.Invoke(ctx, () => throw new Exception("e"), CancellationToken.None));

        Assert.NotNull(ctx.Metric);
        Assert.Equal("Fresh", ctx.Metric.StageName);
    }
}
