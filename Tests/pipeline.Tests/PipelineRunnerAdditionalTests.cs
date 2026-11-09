using Pipeline.Extensions;

namespace Pipeline.Tests;

/// <summary>
/// Additional unit tests for <see cref="PipelineRunner{TContext}"/> covering
/// argument-validation and duplicate-registration scenarios that were not
/// exercised by the existing test suites.
/// </summary>
public sealed class PipelineRunnerAdditionalTests
{
    public sealed record Ctx
    {
        public int N { get; set; }
    }

    private sealed class CountingStage(Ctx ctx) : IPipelineStage<Ctx>
    {
        public string Name => "Count";
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(Ctx cancellationToken) => true;
        public Task ExecuteAsync(Ctx context, CancellationToken cancellationToken)
        {
            context.N++;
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
    public void AddStageNullStageThrowsArgumentNullException()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        Assert.Throws<ArgumentNullException>(() => runner.AddStage(null!));
    }

    [Fact]
    public void AddStageDuplicateNameThrowsArgumentException()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(stub("Dup"));
        var ex = Assert.Throws<ArgumentException>(() => runner.AddStage(stub("Dup")));
        Assert.Contains("already registered", ex.Message);
    }

    [Fact]
    public async Task ExecuteAsyncNullContextThrowsArgumentNullException()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => runner.ExecuteAsync(null!, CancellationToken.None));
    }

    [Fact]
    public void StageNamesPropertyReflectsRegistrationOrder()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(stub("One"));
        runner.AddStage(stub("Two"));
        runner.AddStage(stub("Three"));
        Assert.Equal(["One", "Two", "Three"], runner.StageNames);
    }

    [Fact]
    public void StageNamesAfterRemoveReflectsRemoval()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(stub("A"));
        runner.AddStage(stub("B"));
        runner.AddStage(stub("C"));
        runner.RemoveStage("B");
        Assert.Equal(["A", "C"], runner.StageNames);
    }

    [Fact]
    public void ReorderNewIndexBeyondCountClampsToLast()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(stub("A"));
        runner.AddStage(stub("B"));
        runner.AddStage(stub("C"));
        runner.Reorder("A", 99); // should clamp to index 2
        Assert.Equal(["B", "A", "C"], runner.GetStageNamesSnapshot());
    }

    [Fact]
    public void ReorderNegativeIndexClampsToFirst()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(stub("A"));
        runner.AddStage(stub("B"));
        runner.AddStage(stub("C"));
        runner.Reorder("C", -5); // should clamp to index 0
        Assert.Equal(["C", "A", "B"], runner.GetStageNamesSnapshot());
    }

    [Fact]
    public void AllMutationMethodsReturnSameRunnerInstance()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(stub("A"));
        runner.AddStage(stub("B"));

        var r1 = runner.RemoveStage("B");
        var r2 = runner.Reorder("A", 0);
        var r3 = runner.SetRetryPolicy("A", 5, _ => TimeSpan.Zero);
        var r4 = runner.UseMiddleware(async (ctx, next, ct) => await next().ConfigureAwait(false));

        Assert.Same(runner, r1);
        Assert.Same(runner, r2);
        Assert.Same(runner, r3);
        Assert.Same(runner, r4);
    }
}
