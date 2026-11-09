namespace Pipeline.Tests;

// ─────────────────────────────────────────────────────────────────────────────
// IPipelineIntrospection<TContext>.ClearStages – direct interface call
// ─────────────────────────────────────────────────────────────────────────────
public sealed class PipelineIntrospectionTests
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
    public void ClearStagesViaInterfaceRemovesAll()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        runner.AddStage(stage("A")).AddStage(stage("B"));
        IPipelineIntrospection<Ctx> introspection = runner;
        introspection.ClearStages();
        Assert.Empty(introspection.StageNames);
    }

    [Fact]
    public void ClearStagesViaInterfaceWhenEmptyDoesNotThrow()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        IPipelineIntrospection<Ctx> introspection = runner;
        var ex = Record.Exception(() => introspection.ClearStages());
        Assert.Null(ex);
    }
}
