namespace Pipeline.Tests;

/// <summary>
/// Additional unit tests for <see cref="StageEntry{T}"/> focusing on
/// record semantics and default-value contracts.
/// </summary>
public sealed class StageEntryAdditionalTests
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
    public void DefaultMaxAttemptsIsThree()
    {
        var entry = new StageEntry<Ctx>(stage("A"), null);
        Assert.Equal(3, entry.MaxAttempts);
    }

    [Fact]
    public void DefaultBackOffIsExponentialBase2()
    {
        var entry = new StageEntry<Ctx>(stage("A"), null);
        Assert.Equal(TimeSpan.FromSeconds(1), entry.Backoff(0)); // 2^0
        Assert.Equal(TimeSpan.FromSeconds(2), entry.Backoff(1)); // 2^1
        Assert.Equal(TimeSpan.FromSeconds(4), entry.Backoff(2)); // 2^2
        Assert.Equal(TimeSpan.FromSeconds(8), entry.Backoff(3)); // 2^3
    }

    [Fact]
    public void CachedPolicyDefaultsToProvidedPolicy()
    {
        var policy = Policy.Handle<TimeoutException>().WaitAndRetryAsync(1, _ => TimeSpan.Zero);
        var entry = new StageEntry<Ctx>(stage("A"), policy);
        Assert.Same(policy, entry.CachedPolicy);
    }

    [Fact]
    public void CachedPolicyNullWhenNoPolicyProvided()
    {
        var entry = new StageEntry<Ctx>(stage("A"), null);
        Assert.Null(entry.CachedPolicy);
    }

    [Fact]
    public void WithExpressionPreservesStageAndPolicy()
    {
        var policy = Policy.Handle<Exception>().WaitAndRetryAsync(1, _ => TimeSpan.Zero);
        var original = new StageEntry<Ctx>(stage("Keep"), policy) { MaxAttempts = 10 };
        var copy = original with { MaxAttempts = 99 };
        Assert.Same(original.Stage, copy.Stage);
        Assert.Same(policy, copy.CachedPolicy);
        Assert.Equal(10, original.MaxAttempts);
        Assert.Equal(99, copy.MaxAttempts);
    }

    [Fact]
    public void NameDelegatesToStageName()
    {
        var entry = new StageEntry<Ctx>(stage("DisplayName"), null);
        Assert.Equal("DisplayName", entry.Name);
    }
}
