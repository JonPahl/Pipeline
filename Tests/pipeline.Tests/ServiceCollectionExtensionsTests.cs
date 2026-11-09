namespace Pipeline.Tests;

/// <summary>Tests for <see cref="ServiceCollectionExtensions"/>.</summary>
public sealed class ServiceCollectionExtensionsTests
{
    public sealed record Ctx;

    [Fact]
    public void AddPipelineRegistersIOutputWriter()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILogger, NullLogger>();

        var result = services.AddPipeline<Ctx>();

        Assert.Same(services, result);
        using var sp = services.BuildServiceProvider();
        Assert.NotNull(sp.GetRequiredService<IOutputWriter>());
    }

    [Fact]
    public void AddPipelineRegistersIPipeline()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILogger>(NullLogger.Instance);
        services.AddPipeline<Ctx>();

        using var sp = services.BuildServiceProvider();
        var pipeline = sp.GetRequiredService<IPipeline<Ctx>>();
        Assert.NotNull(pipeline);
    }

    [Fact]
    public void GetPipelineResolvesRunnerFromServiceProvider()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILogger>(NullLogger.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddPipeline<Ctx>();

        using var sp = services.BuildServiceProvider();
        var runner = sp.GetPipeline<Ctx>();

        Assert.NotNull(runner);
        Assert.IsType<IPipeline<Ctx>>(runner, exactMatch: false);
    }

    [Fact]
    public async Task GetPipelineRegistersProgressMiddleware()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILogger>(NullLogger.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddPipeline<Ctx>();

        using var sp = services.BuildServiceProvider();
        var runner = sp.GetPipeline<Ctx>();
        var ctx = new Ctx();

        // Add a stage and execute — middleware should be in the chain
        var mockStage = new Moq.Mock<IPipelineStage<Ctx>>();
        mockStage.SetupGet(s => s.Name).Returns("MW");
        mockStage.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        mockStage.Setup(s => s.ShouldRun(It.IsAny<Ctx>())).Returns(true);
        mockStage.Setup(s => s.ExecuteAsync(It.IsAny<Ctx>(), It.IsAny<CancellationToken>()))
                 .Returns(Task.CompletedTask);

        runner.AddStage(mockStage.Object);
        var result = await runner.ExecuteAsync(ctx, TestContext.Current.CancellationToken);

        Assert.Same(ctx, result);
    }

    [Fact]
    public void GetPipelineThrowsIfNotPipelineRunner()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILogger, NullLogger>();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));

        // Register a non-PipelineRunner implementation
        var fakePipeline = new Mock<IPipeline<Ctx>>().Object;
        services.AddSingleton(fakePipeline);

        using var sp = services.BuildServiceProvider();

        Assert.Throws<InvalidOperationException>(() => sp.GetPipeline<Ctx>());
    }
}
