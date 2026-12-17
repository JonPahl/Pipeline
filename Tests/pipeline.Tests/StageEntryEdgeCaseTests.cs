namespace Pipeline.Tests;

// ─────────────────────────────────────────────────────────────────────────────
// StageEntry<T> – Backoff custom function & MaxAttempts boundary
// ─────────────────────────────────────────────────────────────────────────────
public sealed class StageEntryEdgeCaseTests
{
    public sealed record Ctx;

    private static IPipelineStage<Ctx> stage(string name)
    {
        var m = new Mock<IPipelineStage<Ctx>>();
        m.SetupGet(s => s.Name).Returns(name);
        m.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        return m.Object;
    }

    [Fact]
    public void CustomBackoffFunctionIsUsed()
    {
        var entry = new StageEntry<Ctx>(stage("A"), null)
        {
            Backoff = a => TimeSpan.FromMilliseconds(a * 10)
        };
        Assert.Equal(TimeSpan.Zero, entry.Backoff(0));
        Assert.Equal(TimeSpan.FromMilliseconds(10), entry.Backoff(1));
        Assert.Equal(TimeSpan.FromMilliseconds(20), entry.Backoff(2));
    }

    [Fact]
    public void MaxAttemptsCanBeSetToZero()
    {
        var entry = new StageEntry<Ctx>(stage("A"), null) { MaxAttempts = 0 };
        Assert.Equal(0, entry.MaxAttempts);
    }

    [Fact]
    public void MaxAttemptsCanBeSetToLargeValue()
    {
        var entry = new StageEntry<Ctx>(stage("A"), null) { MaxAttempts = 100 };
        Assert.Equal(100, entry.MaxAttempts);
    }

    [Fact]
    public void RecordCtorParametersAreStored()
    {
        var stage = StageEntryEdgeCaseTests.stage("Stored");
        var policy = Policy.Handle<Exception>().WaitAndRetryAsync(1, _ => TimeSpan.Zero);
        var entry = new StageEntry<Ctx>(stage, policy);
        Assert.Same(stage, entry.Stage);
        Assert.Same(policy, entry.CachedPolicy);
    }
}
