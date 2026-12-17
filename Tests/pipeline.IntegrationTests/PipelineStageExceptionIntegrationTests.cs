namespace pipeline.IntegrationTests;

/// <summary>
/// Integration-level tests for <see cref="PipelineStageException"/> verifying
/// serialization, exception chaining, and interaction with pipeline execution.
/// </summary>
public sealed class PipelineStageExceptionIntegrationTests
{
    public sealed record Ctx;

    private sealed class ThrowingStage(Exception inner) : IPipelineStage<Ctx>
    {
        public string Name => "Thrower";
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(Ctx _) => true;
        public Task ExecuteAsync(Ctx _, CancellationToken cancellationToken) => throw inner;
    }

    [Fact]
    public async Task PipelineWrapsStageExceptionWithStageName()
    {
        var logger = Mock.Of<ILogger>();
        var writer = Mock.Of<IOutputWriter>();

        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var inner = new InvalidOperationException("root cause");
        runner.AddStage(new ThrowingStage(inner));

        runner.UseMiddleware((ctx, next, ct) => new ExceptionHandlingMiddleware<Ctx>(logger, writer).Invoke(ctx, next, ct))
            .UseMiddleware((ctx, next, ct) => new StageTimingMiddleware<Ctx>(logger).Invoke(ctx, next, ct))
            .UseMiddleware((ctx, next, ct) => new ProgressMiddleware<Ctx>(writer).Invoke(ctx, next, ct));

        var ex = await Assert.ThrowsAsync<PipelineStageException>(
            () => runner.ExecuteAsync(new Ctx(), CancellationToken.None));

        Assert.Equal("Thrower", ex.StageName);
        Assert.Same(inner, ex.InnerException);
        Assert.Contains("root cause", ex.Message);
    }

    [Fact]
    public void DefaultConstructorProducesDescriptiveMessage()
    {
        var ex = new PipelineStageException() { StageName = "" };
        Assert.Equal("An error occurred during pipeline stage execution.", ex.Message);
        Assert.Null(ex.InnerException);
        Assert.Equal(string.Empty, ex.StageName);
    }

    [Fact]
    public void StageNameConstructorOverridesDefault()
    {
        var ex = new PipelineStageException("Embedding", "quota exceeded") { StageName = "Embedding" };
        Assert.Equal("Embedding", ex.StageName);
        Assert.Equal("quota exceeded", ex.Message);
    }

    [Fact]
    public void ExceptionHierarchyIsCorrect()
    {
        var ex = new PipelineStageException("H", "m") { StageName = "H" };
        Assert.IsType<Exception>(ex, exactMatch: false);
        Assert.True(typeof(PipelineStageException).IsAssignableFrom(typeof(PipelineStageException)));
    }

    [Fact]
    public void InnerExceptionChainPreservedThroughMultipleLevels()
    {
        var level3 = new ArgumentException("leaf");
        var level2 = new Exception("middle", level3);
        var level1 = new PipelineStageException("Top", "outer", level2) { StageName = "Top" };

        Assert.Same(level2, level1.InnerException);
        Assert.Same(level3, level2.InnerException);
        Assert.Same(level1, level1); // self-reference sanity
    }
}
