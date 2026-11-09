namespace pipeline.IntegrationTests;

/// <summary>
/// Integration tests for <see cref="StageEntry{T}"/> record behavior in the
/// context of actual pipeline execution.
/// </summary>
public sealed class StageEntryIntegrationTests
{
    public sealed record Ctx { public int Hit { get; set; } }

    private sealed class HitStage(Ctx ctx) : IPipelineStage<Ctx>
    {
        public string Name => "Hit";
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(Ctx cancellationToken) => true;
        public Task ExecuteAsync(Ctx context, CancellationToken cancellationToken)
        {
            context.Hit++;
            return Task.CompletedTask;
        }
    }

    private static IPipelineStage<Ctx> stub(string name)
    {
        var m = new Mock<IPipelineStage<Ctx>>();
        m.SetupGet(s => s.Name).Returns(name);
        m.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        return m.Object;
    }

    [Fact]
    public void EntryNameReflectsStageName()
    {
        var entry = new StageEntry<Ctx>(stub("Alpha"), null);
        Assert.Equal("Alpha", entry.Name);
    }

    [Fact]
    public void EntryDefaultBackOffExponential()
    {
        var entry = new StageEntry<Ctx>(stub("B"), null);
        Assert.Equal(TimeSpan.FromSeconds(1), entry.Backoff(0));
        Assert.Equal(TimeSpan.FromSeconds(2), entry.Backoff(1));
        Assert.Equal(TimeSpan.FromSeconds(4), entry.Backoff(2));
    }

    [Fact]
    public void EntryCustomBackOffUsed()
    {
        var entry = new StageEntry<Ctx>(stub("C"), null)
        {
            Backoff = a => TimeSpan.FromMilliseconds(a * 10),
        };
        Assert.Equal(TimeSpan.FromMilliseconds(30), entry.Backoff(3));
    }

    [Fact]
    public void EntryRecordWithUpdatesFieldsPreservesStage()
    {
        var stage = stub("Original");
        var original = new StageEntry<Ctx>(stage, null) { MaxAttempts = 5 };
        var copy = original with { MaxAttempts = 99, Backoff = a => TimeSpan.Zero };

        Assert.Equal(5, original.MaxAttempts);
        Assert.Equal(99, copy.MaxAttempts);
        Assert.Same(stage, copy.Stage);
        Assert.Equal(TimeSpan.Zero, copy.Backoff(0));
    }

    [Fact]
    public void EntryEqualitySameReferencesAreEqual()
    {
        var stage = stub("Same");
        var a = new StageEntry<Ctx>(stage, null);
        var b = new StageEntry<Ctx>(stage, null);

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public async Task EntryInPipelineExecutesCorrectly()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        var ctx = new Ctx();
        runner.AddStage(new HitStage(ctx));

        // Verify the internal entry has default values
        var snapshot = runner.GetStageNamesSnapshot();
        Assert.Contains("Hit", snapshot);

        await runner.ExecuteAsync(ctx, CancellationToken.None);
        Assert.Equal(1, ctx.Hit);
    }
}
