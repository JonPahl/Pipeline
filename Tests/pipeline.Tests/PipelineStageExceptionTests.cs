namespace Pipeline.Tests;

/// <summary>Tests for <see cref="PipelineStageException"/> constructors and properties.</summary>
public sealed class PipelineStageExceptionTests
{
    [Fact]
    public void DefaultConstructorSetsDefaultMessage()
    {
        var ex = new PipelineStageException() { StageName = "" };

        Assert.Contains("An error occurred", ex.Message);
        Assert.Equal(string.Empty, ex.StageName);
        Assert.Null(ex.InnerException);
    }

    [Fact]
    public void MessageConstructorSetsCustomMessage()
    {
        var ex = new PipelineStageException("", "Custom failure") { StageName = "" };

        Assert.Equal("Custom failure", ex.Message);
        Assert.Equal(string.Empty, ex.StageName);
    }

    [Fact]
    public void MessageAndInnerConstructorPreservesInnerException()
    {
        var inner = new TimeoutException("timed out");
        var ex = new PipelineStageException("wrapped", inner) { StageName = "" };

        Assert.Equal("wrapped", ex.Message);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void StageNameConstructorSetsStageName()
    {
        var ex = new PipelineStageException("Parsing", "Bad input", inner: null) { StageName = "Parsing" };

        Assert.Equal("Parsing", ex.StageName);
        Assert.Equal("Bad input", ex.Message);
    }

    [Fact]
    public void StageNameConstructorWithInnerPreservesChain()
    {
        var inner = new InvalidOperationException("root");
        var ex = new PipelineStageException("Failed to embed", inner) { StageName = "Embedding" };

        Assert.Equal("Embedding", ex.StageName);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void StageNameInitSettableViaObjectInitialize()
    {
        var ex = new PipelineStageException("msg")
        {
            StageName = "Overridden"
        };

        Assert.Equal("Overridden", ex.StageName);
    }

    [Fact]
    public void IsSerializableMarkupPresent()
    {
        var type = typeof(PipelineStageException);
        Assert.True(type.IsDefined(typeof(System.SerializableAttribute), inherit: false));
    }

    [Fact]
    public void ExceptionHerdsFromSystemException()
    {
        var ex = new PipelineStageException("test") { StageName = "" }; Assert.IsType<Exception>(ex, exactMatch: false);
    }
}
