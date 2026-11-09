namespace Pipeline.Tests;

public sealed class PipelineRunnerConstructionTests
{
    public sealed record Ctx;

    [Fact]
    public void ConstructorWithNullLoggerInstanceWorks()
    {
        var runner = new PipelineRunner<Ctx>(NullLogger<PipelineRunner<Ctx>>.Instance);
        Assert.NotNull(runner);
    }
}
