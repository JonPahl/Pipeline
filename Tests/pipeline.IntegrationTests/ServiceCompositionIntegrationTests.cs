namespace pipeline.IntegrationTests;

/// <summary>
/// Verifies the full DI composition: AddPipeline → GetPipeline → AddStage → ExecuteAsync.
/// </summary>
public sealed class ServiceCompositionIntegrationTests
{
    public sealed record PipelineCtx
    {
        public List<string> Log { get; } = [];
        public int Score { get; set; }
    }

    private sealed class ScoreStage(int delta) : IPipelineStage<PipelineCtx>
    {
        public string Name => $"Score+{delta}";
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(PipelineCtx _) => true;
        public Task ExecuteAsync(PipelineCtx context, CancellationToken cancellationToken)
        {
            context.Log.Add(Name);
            context.Score += delta;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task AddPipelineThenExecuteScoreAccumulates()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILogger>(NullLogger.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddPipeline<PipelineCtx>();

        using var sp = services.BuildServiceProvider();
        var runner = sp.GetPipeline<PipelineCtx>();

        var ctx = new PipelineCtx();
        runner
            .AddStage(new ScoreStage(10))
            .AddStage(new ScoreStage(20))
            .AddStage(new ScoreStage(30));

        var result = await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Same(ctx, result);
        Assert.Equal(60, ctx.Score);
        Assert.Equal(3, ctx.Log.Count);
    }

    [Fact]
    public async Task AddPipelineWithRetryRecoversFromTransient()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILogger>(NullLogger.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddPipeline<PipelineCtx>();

        await using var sp = services.BuildServiceProvider();
        var runner = sp.GetPipeline<PipelineCtx>();

        var logger = Mock.Of<ILogger>();
        var writer = Mock.Of<IOutputWriter>();

        runner
            .UseMiddleware((ctx, next, ct) => new ExceptionHandlingMiddleware<PipelineCtx>(logger, writer).Invoke(ctx, next, ct))
            .UseMiddleware((ctx, next, ct) => new StageTimingMiddleware<PipelineCtx>(logger).Invoke(ctx, next, ct))
            .UseMiddleware((ctx, next, ct) => new ProgressMiddleware<PipelineCtx>(writer).Invoke(ctx, next, ct));

        var flaky = new Mock<IPipelineStage<PipelineCtx>>();
        flaky.SetupGet(s => s.Name).Returns("Flaky");
        flaky.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        flaky.Setup(s => s.ShouldRun(It.IsAny<PipelineCtx>())).Returns(true);

        var attempts = 0;
        flaky
            .Setup(s => s.ExecuteAsync(It.IsAny<PipelineCtx>(), It.IsAny<CancellationToken>()))
            .Callback<PipelineCtx, CancellationToken>((c, _) => attempts++)
            .ThrowsAsync(new TimeoutException("t1"));

        var policy = Policy
            .Handle<TimeoutException>()
            .WaitAndRetryAsync(2, _ => TimeSpan.FromMilliseconds(1));

        runner.AddStage(flaky.Object, policy);

        var ctx = new PipelineCtx();
        await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Equal(2, attempts);
    }

    [Fact]
    public void GetPipelineNonRunnerImplementationThrows()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILogger, NullLogger>();
        var fake = new Mock<IPipeline<PipelineCtx>>().Object;
        services.AddSingleton(fake);

        using var sp = services.BuildServiceProvider();

        var ex = Assert.Throws<InvalidOperationException>(() => sp.GetPipeline<PipelineCtx>());
        Assert.Contains("not a PipelineRunner", ex.Message);
    }

    [Fact]
    public void AddPipelineReturnsSameCollectionForFluentUse()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILogger, NullLogger>();

        var result = services.AddPipeline<PipelineCtx>();

        Assert.Same(services, result);
    }

    [Fact]
    public void GetPipelineResolvesIOutputWriterFromContainer()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILogger, NullLogger>();
        services.AddPipeline<PipelineCtx>();

        using var sp = services.BuildServiceProvider();

        var writer = sp.GetRequiredService<IOutputWriter>();
        Assert.IsType<ConsoleOutputWriter>(writer);
    }

    [Fact]
    public void MultipleResolutionsReturnSameSingletonRunner()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILogger>(NullLogger.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddPipeline<PipelineCtx>();

        using var sp = services.BuildServiceProvider();

        var first = sp.GetPipeline<PipelineCtx>();
        var second = sp.GetPipeline<PipelineCtx>();

        Assert.Same(first, second);
    }
}
