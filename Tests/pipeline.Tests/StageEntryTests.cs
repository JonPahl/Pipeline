namespace Pipeline.Tests;

/// <summary>Tests for <see cref="StageEntry{T}"/> record and its properties.</summary>
public sealed class StageEntryTests
{
    public sealed record Ctx;

    private static IPipelineStage<Ctx> makeStage(string name)
    {
        var mock = new Mock<IPipelineStage<Ctx>>();
        mock.SetupGet(s => s.Name).Returns(name);
        mock.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        return mock.Object;
    }

    [Fact]
    public void NameDelegatesToStage()
    {
        var entry = new StageEntry<Ctx>(makeStage("MyStage"), null);

        Assert.Equal("MyStage", entry.Name);
    }

    [Fact]
    public void MaxAttemptsDefaultsToThree()
    {
        var entry = new StageEntry<Ctx>(makeStage("S"), null);

        Assert.Equal(3, entry.MaxAttempts);
    }

    [Fact]
    public void MaxAttemptsIsSettable()
    {
        var entry = new StageEntry<Ctx>(makeStage("S"), null)
        {
            MaxAttempts = 10
        };

        Assert.Equal(10, entry.MaxAttempts);
    }

    [Fact]
    public void BackOffDefaultsToExponential()
    {
        var entry = new StageEntry<Ctx>(makeStage("S"), null);

        Assert.NotNull(entry.Backoff);
        // Default: a => TimeSpan.FromSeconds(Math.Pow(2, a))
        Assert.Equal(TimeSpan.FromSeconds(1), entry.Backoff(0));
        Assert.Equal(TimeSpan.FromSeconds(2), entry.Backoff(1));
        Assert.Equal(TimeSpan.FromSeconds(4), entry.Backoff(2));
        Assert.Equal(TimeSpan.FromSeconds(8), entry.Backoff(3));
    }

    [Fact]
    public void BackOffIsSettable()
    {
        var entry = new StageEntry<Ctx>(makeStage("S"), null)
        {
            Backoff = a => TimeSpan.FromMilliseconds(a * 100)
        };

        Assert.Equal(TimeSpan.FromMilliseconds(200), entry.Backoff(2));
    }

    [Fact]
    public void CachedPolicyDefaultsToConstructorPolicy()
    {
        var policy = Policy.Handle<TimeoutException>().WaitAndRetryAsync(1, _ => TimeSpan.Zero);
        var entry = new StageEntry<Ctx>(makeStage("S"), policy);

        Assert.Same(policy, entry.CachedPolicy);
    }

    [Fact]
    public void CachedPolicyNullWhenNoPolicy()
    {
        var entry = new StageEntry<Ctx>(makeStage("S"), null);

        Assert.Null(entry.CachedPolicy);
    }

    [Fact]
    public void RecordEqualitySameValuesAreEqual()
    {
        // StageEntry is a record; two instances with identical stage & policy should compare equal
        // (using the same stage instance for reference equality on the Stage property)
        var stage = makeStage("Same");
        var a = new StageEntry<Ctx>(stage, null);
        var b = new StageEntry<Ctx>(stage, null);

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void RecordCopyWithUpdatesNewFields()
    {
        var stage = makeStage("Orig");
        var original = new StageEntry<Ctx>(stage, null) { MaxAttempts = 5 };

        var copy = original with { MaxAttempts = 99 };

        Assert.Equal(5, original.MaxAttempts);
        Assert.Equal(99, copy.MaxAttempts);
        Assert.Same(stage, copy.Stage);
    }


    private static IPipelineStage<Ctx> MakeStage(string name)
    {
        var m = new Mock<IPipelineStage<Ctx>>();
        m.SetupGet(s => s.Name).Returns(name);
        m.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        return m.Object;
    }

    [Fact]
    public void NameReturnsUnderlyingStageName()
    {
        var entry = new StageEntry<Ctx>(MakeStage("Parse"), null);

        Assert.Equal("Parse", entry.Name);
    }

    [Fact]
    public void MaxAttempts_DefaultsToThree()
    {
        var entry = new StageEntry<Ctx>(MakeStage("A"), null);

        Assert.Equal(3, entry.MaxAttempts);
    }

    [Fact]
    public void MaxAttemptsCanBeSet()
    {
        var entry = new StageEntry<Ctx>(MakeStage("A"), null)
        {
            MaxAttempts = 7
        };

        Assert.Equal(7, entry.MaxAttempts);
    }

    [Fact]
    public void BackoffDefaultsToExponential()
    {
        var entry = new StageEntry<Ctx>(MakeStage("A"), null);

        // Default is a => TimeSpan.FromSeconds(Math.Pow(2, a))
        var delay0 = entry.Backoff(0);
        var delay1 = entry.Backoff(1);
        var delay2 = entry.Backoff(2);

        Assert.Equal(TimeSpan.FromSeconds(1), delay0);
        Assert.Equal(TimeSpan.FromSeconds(2), delay1);
        Assert.Equal(TimeSpan.FromSeconds(4), delay2);
    }

    [Fact]
    public void BackoffCanBeOverridden()
    {
        var entry = new StageEntry<Ctx>(MakeStage("A"), null)
        {
            Backoff = a => TimeSpan.FromMilliseconds(a * 10)
        };

        Assert.Equal(TimeSpan.FromMilliseconds(30), entry.Backoff(3));
    }

    [Fact]
    public void CachedPolicyDefaultsToProvidedPolicy()
    {
        var policy = Policy.Handle<TimeoutException>().WaitAndRetryAsync(2, _ => TimeSpan.Zero);
        var entry = new StageEntry<Ctx>(MakeStage("A"), policy);

        Assert.Same(policy, entry.CachedPolicy);
    }

    [Fact]
    public void CachedPolicyCanBeNull()
    {
        var entry = new StageEntry<Ctx>(MakeStage("A"), null);

        Assert.Null(entry.CachedPolicy);
    }

    [Fact]
    public void CachedPolicyCanBeReplaced()
    {
        var entry = new StageEntry<Ctx>(MakeStage("A"), null);
        var newPolicy = Policy.Handle<Exception>().WaitAndRetryAsync(5, _ => TimeSpan.FromMilliseconds(1));

        entry.CachedPolicy = newPolicy;

        Assert.Same(newPolicy, entry.CachedPolicy);
    }

    [Fact]
    public void RecordEqualitySameStageAndPolicyAreEqual()
    {
        var stage = MakeStage("X");
        var policy = Policy.Handle<TimeoutException>().WaitAndRetryAsync(1, _ => TimeSpan.Zero);

        var a = new StageEntry<Ctx>(stage, policy);
        var b = new StageEntry<Ctx>(stage, policy);

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void RecordEqualityDifferentStageAreNotEqual()
    {
        var a = new StageEntry<Ctx>(MakeStage("A"), null);
        var b = new StageEntry<Ctx>(MakeStage("B"), null);

        Assert.NotEqual(a, b);
    }

    [Fact]
    public void RecordEqualityDifferentPolicyAreNotEqual()
    {
        var policy1 = Policy.Handle<TimeoutException>().WaitAndRetryAsync(1, _ => TimeSpan.Zero);
        var policy2 = Policy.Handle<TimeoutException>().WaitAndRetryAsync(3, _ => TimeSpan.Zero);

        var a = new StageEntry<Ctx>(MakeStage("S"), policy1);
        var b = new StageEntry<Ctx>(MakeStage("S"), policy2);

        Assert.NotEqual(a, b);
    }

    [Fact]
    public void WithCtorPolicyNullCachedPolicyIsNull()
    {
        var entry = new StageEntry<Ctx>(MakeStage("N"), null);

        Assert.Null(entry.CachedPolicy);
    }

    [Fact]
    public void StagePropertyReturnsSameReference()
    {
        var stage = MakeStage("Ref");
        var entry = new StageEntry<Ctx>(stage, null);

        Assert.Same(stage, entry.Stage);
    }

    [Fact]
    public void PolicyPropertyReturnsSameReference()
    {
        var policy = Policy.Handle<Exception>().WaitAndRetryAsync(1, _ => TimeSpan.Zero);
        var entry = new StageEntry<Ctx>(MakeStage("P"), policy);

        Assert.Same(policy, entry.Policy);
    }

}
