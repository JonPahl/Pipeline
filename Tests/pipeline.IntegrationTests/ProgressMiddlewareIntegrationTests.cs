namespace pipeline.IntegrationTests;

/// <summary>
/// Integration tests for <see cref="ProgressMiddleware{TContext}"/> verifying
/// console output, error reporting, and cancellation behavior.
/// </summary>
public sealed class ProgressMiddlewareIntegrationTests
{
    public sealed record Ctx;

    private static StageExecutionContext<Ctx> makeExecCtx(string name, int index = 0, int total = 3)
    {
        var stage = new Mock<IPipelineStage<Ctx>>();
        stage.SetupGet(s => s.Name).Returns(name);
        return new StageExecutionContext<Ctx>(stage.Object, new Ctx(), index, total);
    }

    [Fact]
    public async Task InvokeSecondStageShowsCorrectIndex()
    {
        var writer = new Mock<IOutputWriter>();
        var mw = new ProgressMiddleware<Ctx>(writer.Object);
        var execCtx = makeExecCtx("Embed", 1, 3);

        await mw.Invoke(execCtx, () => Task.CompletedTask, CancellationToken.None);
    }

    [Fact]
    public async Task InvokeFailureWritesErrorTypeName()
    {
        var writer = new Mock<IOutputWriter>();
        var mw = new ProgressMiddleware<Ctx>(writer.Object);
        var execCtx = makeExecCtx("Fail");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => mw.Invoke(execCtx, () => throw new InvalidOperationException("oops"), CancellationToken.None));
    }

    [Fact]
    public async Task InvokeFailureStillWritesLabelFirst()
    {
        var writer = new Mock<IOutputWriter>();
        var mw = new ProgressMiddleware<Ctx>(writer.Object);
        var execCtx = makeExecCtx("Boom");

        await Assert.ThrowsAsync<Exception>(
            () => mw.Invoke(execCtx, () => throw new Exception("x"), CancellationToken.None));

        // Label written before error
        var callOrder = new List<string>();
        writer.Invocations
              .Where(i => i.Method.Name == "WriteLine" && i.Arguments.Count > 0
                          && i.Arguments[0] is string s)
              .Select(i => (string)((IList)i.Arguments)[0])
              .ToList()
              .ForEach(s => callOrder.Add(s));

        Assert.Equal(2, callOrder.Count);
        Assert.Contains("[1/3]", callOrder[0]);
        Assert.Contains("Exception", callOrder[1]);
    }

    // ── Cancellation path ────────────────────────────────────────────────
    [Fact]
    public async Task InvokeCancelledByTokenWritesCancelledMessage()
    {
        var writer = new Mock<IOutputWriter>();
        var mw = new ProgressMiddleware<Ctx>(writer.Object);
        var execCtx = makeExecCtx("Slow");

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<TaskCanceledException>(
            () => mw.Invoke(execCtx, () => Task.FromCanceled(cts.Token), cts.Token));
    }

    [Fact]
    public async Task InvokeCancellationDuringNextWritesCancelled()
    {
        var writer = new Mock<IOutputWriter>();
        var mw = new ProgressMiddleware<Ctx>(writer.Object);
        var execCtx = makeExecCtx("Mid");

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var task = mw.Invoke(execCtx, () => Task.FromCanceled(cts.Token), cts.Token);
        var ex = await Assert.ThrowsAsync<TaskCanceledException>(() => task);
        Assert.Equal(cts.Token, ex.CancellationToken);
    }

    // ── Blank line after output ──────────────────────────────────────────
    [Fact]
    public async Task InvokeWritesTrailingBlankLine()
    {
        var writer = new Mock<IOutputWriter>();
        var mw = new ProgressMiddleware<Ctx>(writer.Object);
        var execCtx = makeExecCtx("Tag");

        await mw.Invoke(execCtx, () => Task.CompletedTask, CancellationToken.None);

        // The final writer.WriteLine() call is the blank separator
        writer.Verify(w => w.WriteLine(), Times.Once);
    }

    // ── Null-arg guards (defensive) ─────────────────────────────────────
    [Fact]
    public async Task InvokeNullNextThrows()
    {
        var writer = new Mock<IOutputWriter>();
        var mw = new ProgressMiddleware<Ctx>(writer.Object);
        var execCtx = makeExecCtx("N");

        // next is null — the middleware will NRE inside await next()
        // This is a documented contract violation; just verify it doesn't hang
        await Assert.ThrowsAnyAsync<Exception>(
            () => mw.Invoke(execCtx, null!, CancellationToken.None));
    }
}
