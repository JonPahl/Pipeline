using Pipeline.Middleware;

namespace Pipeline.Tests;

public sealed class ProgressMiddlewareTests
{
    public sealed record Ctx;

    private static StageExecutionContext<Ctx> MakeCtx(string name = "Work", int idx = 0, int total = 1)
    {
        var stage = new Mock<IPipelineStage<Ctx>>();
        stage.SetupGet(s => s.Name).Returns(name);
        stage.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        return new StageExecutionContext<Ctx>(stage.Object, new Ctx(), idx, total);
    }


    [Fact]
    public async Task InvokeFailureWritesErrorAndReThrows()
    {
        var writer = new Mock<IOutputWriter>();
        writer.Setup(w => w.WriteLine(It.IsAny<string>()));
        var mw = new ProgressMiddleware<Ctx>(writer.Object);
        var ctx = MakeCtx("Broken");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => mw.Invoke(ctx, () => throw new InvalidOperationException("boom"), CancellationToken.None));

        Assert.Equal("boom", ex.Message);
        writer.Verify(w => w.WriteLine(It.Is<string>(s => s.Contains("InvalidOperationException")), null), Times.Once);
    }

    [Fact]
    public async Task InvokeCancellationWritesCancelledAndReThrows()
    {
        var writerMock = new Mock<IOutputWriter>();
        writerMock.Setup(w => w.WriteLine(It.IsAny<string>()));
        var mw = new ProgressMiddleware<Ctx>(writerMock.Object);
        var ctx = MakeCtx("Slow");

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => mw.Invoke(ctx,
                () => Task.FromCanceled(cts.Token),
                cts.Token));
    }

    [Fact]
    public async Task InvokeNullContextThrowsArgumentNull()
    {
        var writer = new Mock<IOutputWriter>();
        writer.Setup(w => w.WriteLine(It.IsAny<string>()));
        var mw = new ProgressMiddleware<Ctx>(writer.Object);

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => mw.Invoke(null!, () => Task.CompletedTask, CancellationToken.None));
    }

    [Fact]
    public async Task InvokeNullNextThrowsArgumentNull()
    {
        var writer = new Mock<IOutputWriter>();
        writer.Setup(w => w.WriteLine(It.IsAny<string>()));
        var mw = new ProgressMiddleware<Ctx>(writer.Object);
        var ctx = MakeCtx();

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => mw.Invoke(ctx, null!, CancellationToken.None));
    }

    [Fact]
    public async Task InvokeAlreadyCancelledTokenThrowsBeforeAnyWork()
    {
        var writer = new Mock<IOutputWriter>();
        writer.Setup(w => w.WriteLine(It.IsAny<string>()));
        var mw = new ProgressMiddleware<Ctx>(writer.Object);
        var ctx = MakeCtx();

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => mw.Invoke(ctx, () => Task.CompletedTask, cts.Token));
    }

    [Fact]
    public async Task InvokeShowsCorrectIndexAndTotalInLabel()
    {
        var writer = new Mock<IOutputWriter>();
        writer.Setup(w => w.WriteLine(It.IsAny<string>()));
        var mw = new ProgressMiddleware<Ctx>(writer.Object);
        var ctx = MakeCtx("Third", idx: 2, total: 5);

        await mw.Invoke(ctx, () => Task.CompletedTask, CancellationToken.None);

        writer.Verify(w => w.WriteLine(It.Is<string>(s => s.Contains("[3/5]"))), Times.Once);
    }

    private static StageExecutionContext<Ctx> MakeContext(string name = "TestStage", int index = 0, int total = 3)
    {
        var stage = new Mock<IPipelineStage<Ctx>>();
        stage.SetupGet(s => s.Name).Returns(name);
        stage.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        return new StageExecutionContext<Ctx>(stage.Object, new Ctx(), index, total);
    }

    [Fact]
    public async Task InvokeAlreadyCancelledTokenThrowsBeforeNext()
    {
        var writer = new Mock<IOutputWriter>();
        var mw = new ProgressMiddleware<Ctx>(writer.Object);
        var ctx = MakeContext();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => mw.Invoke(ctx, () => Task.CompletedTask, cts.Token));

        // next() should never have been called
        writer.Verify(w => w.WriteLine(It.Is<string>(s => s.Contains('✓')), null), Times.Never);
    }

    [Fact]
    public async Task InvokeMultipleStagesEachWritesOwnLabel()
    {
        var writer = new Mock<IOutputWriter>();
        var mw = new ProgressMiddleware<Ctx>(writer.Object);

        var ctx1 = MakeContext("Alpha", 0, 5);
        var ctx2 = MakeContext("Beta", 2, 5);

        await mw.Invoke(ctx1, () => Task.CompletedTask, CancellationToken.None);
        await mw.Invoke(ctx2, () => Task.CompletedTask, CancellationToken.None);

        writer.Verify(w => w.WriteLine(It.Is<string>(s => s.Contains("[1/5]")), null), Times.Once);
        writer.Verify(w => w.WriteLine(It.Is<string>(s => s.Contains("[3/5]")), null), Times.Once);
    }

    [Fact]
    public async Task InvokeNonCancellationExceptionReThrowsOriginalType()
    {
        var writer = new Mock<IOutputWriter>();
        var mw = new ProgressMiddleware<Ctx>(writer.Object);
        var ctx = MakeContext();

        var ex = await Assert.ThrowsAsync<TimeoutException>(
            () => mw.Invoke(ctx, () => throw new TimeoutException("t/o"), CancellationToken.None));

        Assert.IsType<TimeoutException>(ex);
    }
}
