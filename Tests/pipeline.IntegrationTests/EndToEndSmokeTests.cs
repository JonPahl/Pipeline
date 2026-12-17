namespace pipeline.IntegrationTests;

/// <summary>
/// High-level smoke tests that exercise the complete public surface
/// of the pipeline framework in a single execution path.
/// </summary>
public sealed class EndToEndSmokeTests
{
    public sealed record AppCtx
    {
        public List<string> Steps { get; } = [];
        public double TotalScore { get; set; }
        public bool WasCancelled { get; set; }
    }

    private sealed class StepStage(string label, double score) : IPipelineStage<AppCtx>
    {
        public string Name => label;
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(AppCtx _) => true;
        public Task ExecuteAsync(AppCtx context, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            context.Steps.Add(label);
            context.TotalScore += score;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task FullSmokeRegisterConfigureExecuteVerify()
    {
        // ── 1. Compose via DI ──────────────────────────────────────────
        var services = new ServiceCollection();
        services.AddSingleton<ILogger>(NullLogger.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));

        services.AddPipeline<AppCtx>();

        await using var sp = services.BuildServiceProvider();
        var runner = sp.GetPipeline<AppCtx>();

        // ── 2. Configure stages ────────────────────────────────────────
        var ctx = new AppCtx();
        runner.AddStage(new StepStage("Ingest", 1.0))
            .AddStage(new StepStage("Transform", 2.0))
            .AddStage(new StepStage("Emit", 3.0));

        // ── 3. Verify registration ─────────────────────────────────────
        var names = runner.GetStageNamesSnapshot();
        Assert.Equal(["Ingest", "Transform", "Emit"], names);

        // ── 4. Reorder ─────────────────────────────────────────────────
        runner.Reorder("Emit", 0);
        Assert.Equal(["Emit", "Ingest", "Transform"], runner.GetStageNamesSnapshot());

        // ── 5. Execute ─────────────────────────────────────────────────
        var result = await runner.ExecuteAsync(ctx, CancellationToken.None);

        // ── 6. Verify ──────────────────────────────────────────────────
        Assert.Same(ctx, result);
        Assert.Equal(6.0, ctx.TotalScore, precision: 5);
        Assert.Equal(["Emit", "Ingest", "Transform"], ctx.Steps);

        // ── 7. Remove & verify ─────────────────────────────────────────
        runner.RemoveStage("Transform");
        Assert.Equal(["Emit", "Ingest"], runner.GetStageNamesSnapshot());

        // ── 8. Clear & verify ──────────────────────────────────────────
        runner.ClearStagesCore();
        Assert.Empty(runner.GetStageNamesSnapshot());
    }

    [Fact]
    public async Task SmokeFailurePropagatesAndLeavesPartialState()
    {
        var runner = new PipelineRunner<AppCtx>(NullLogger<PipelineRunner<AppCtx>>.Instance);
        var ctx = new AppCtx();
        var logger = Mock.Of<ILogger>();
        var writer = Mock.Of<IOutputWriter>();

        runner.AddStage(new StepStage("Good1", 5.0));
        runner.AddStage(new AlwaysFails("BadStage"));
        runner.AddStage(new StepStage("Never", 100.0));

        runner.UseMiddleware((ctx, next, ct) => new ExceptionHandlingMiddleware<AppCtx>(logger, writer).Invoke(ctx, next, ct));

        var ex = await Assert.ThrowsAsync<PipelineStageException>(
            () => runner.ExecuteAsync(ctx, CancellationToken.None));

        Assert.Equal("BadStage", ex.StageName);
        Assert.Equal(5.0, ctx.TotalScore, precision: 5);
        Assert.Equal(["Good1"], ctx.Steps);
        Assert.DoesNotContain("Never", ctx.Steps);
    }

    private sealed class AlwaysFails(string name) : IPipelineStage<AppCtx>
    {
        public string Name => name;
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(AppCtx _) => true;
        public Task ExecuteAsync(AppCtx _, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("always fails");
    }

    [Fact]
    public void SmokeExtensionMembersWorkAcrossAssemblies()
    {
        // C# 14 extension members on Style?
        Style? s1 = null;
        Style? s2 = Style.Parse("blue");

        Assert.Equal(Style.Plain, s1.EnsureValidStyle());
        Assert.Equal(s2, s2.EnsureValidStyle());

        // Static extension on PipelineRunner
        var runner = new PipelineRunner<AppCtx>(NullLogger<PipelineRunner<AppCtx>>.Instance);
        Assert.Empty(runner.GetStageNamesSnapshot());
    }
}
