namespace pipeline.IntegrationTests;

/// <summary>
/// Unit-level integration tests for <see cref="StageEntry{T}"/> focusing on
/// default backoff computation, policy caching, and record-with semantics.
/// </summary>
public sealed class StageEntryUnitIntegrationTests
{
    public sealed record Ctx;

    private static IPipelineStage<Ctx> Stub(string name)
    {
        var m = new Mock<IPipelineStage<Ctx>>();
        m.SetupGet(s => s.Name).Returns(name);
        m.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        return m.Object;
    }

    [Fact]
    public void NameDelegatesToStage()
    {
        var entry = new StageEntry<Ctx>(Stub("Dispatch"), null);
        Assert.Equal("Dispatch", entry.Name);
    }

    [Fact]
    public void DefaultMaxAttemptsIsThree()
    {
        var entry = new StageEntry<Ctx>(Stub("D"), null);
        Assert.Equal(3, entry.MaxAttempts);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 4)]
    [InlineData(3, 8)]
    [InlineData(4, 16)]
    public void DefaultBackOffIsExponentialBase2(int attempt, int expectedSeconds)
    {
        var entry = new StageEntry<Ctx>(Stub("E"), null);
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), entry.Backoff(attempt));
    }

    [Fact]
    public void CustomBackOffOverridesDefault()
    {
        var entry = new StageEntry<Ctx>(Stub("C"), null)
        {
            Backoff = a => TimeSpan.FromMilliseconds(a * 100)
        };

        Assert.Equal(TimeSpan.FromMilliseconds(500), entry.Backoff(5));
    }

    [Fact]
    public void CachedPolicyInitiallyMatchesConstructorPolicy()
    {
        var policy = Policy.Handle<TimeoutException>().WaitAndRetryAsync(1, _ => TimeSpan.Zero);
        var entry = new StageEntry<Ctx>(Stub("P"), policy);

        Assert.Same(policy, entry.CachedPolicy);
    }

    [Fact]
    public void CachedPolicyCanBeReplaced()
    {
        var entry = new StageEntry<Ctx>(Stub("R"), null);
        Assert.Null(entry.CachedPolicy);

        var newPolicy = Policy.Handle<Exception>().WaitAndRetryAsync(2, _ => TimeSpan.FromMilliseconds(10));
        entry.CachedPolicy = newPolicy;

        Assert.Same(newPolicy, entry.CachedPolicy);
    }

    [Fact]
    public void WithExpressionPreservesStageReference()
    {
        var stage = Stub("Original");
        var original = new StageEntry<Ctx>(stage, null) { MaxAttempts = 5 };
        var clone = original with { MaxAttempts = 10, Backoff = _ => TimeSpan.Zero };

        Assert.Same(stage, clone.Stage);
        Assert.Equal(5, original.MaxAttempts);
        Assert.Equal(10, clone.MaxAttempts);
    }

    [Fact]
    public void EqualityBasedOnAllFields()
    {
        var stage = Stub("Eq");
        var a = new StageEntry<Ctx>(stage, null) { MaxAttempts = 3 };
        var b = new StageEntry<Ctx>(stage, null) { MaxAttempts = 3 };

        // Same stage reference + same defaults → equal
        Assert.Equal(a, b);
    }

    [Fact]
    public void InequalityWhenMaxAttemptsDiffers()
    {
        var stage = Stub("Neq");
        var a = new StageEntry<Ctx>(stage, null) { MaxAttempts = 1 };
        var b = new StageEntry<Ctx>(stage, null) { MaxAttempts = 2 };

        Assert.NotEqual(a, b);
    }
}
