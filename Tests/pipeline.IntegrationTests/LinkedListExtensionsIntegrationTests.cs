namespace pipeline.IntegrationTests;

/// <summary>
/// Integration tests for <see cref="LinkedListExtensions"/> used within
/// pipeline stage reordering scenarios.
/// </summary>
public sealed class LinkedListExtensionsIntegrationTests
{
    [Fact]
    public void MoveToWithinPipelineSimulationReordersCorrectly()
    {
        var list = new LinkedList<string>(["S1", "S2", "S3", "S4"]);
        list.MoveTo("S4", targetIndex: 1);
        Assert.Equal(["S1", "S4", "S2", "S3"], [.. list]);
    }

    [Fact]
    public void ReplaceAtSimulatesRetryPolicySwap()
    {
        var list = new LinkedList<int>([10, 20, 30]);
        list.ReplaceAt(1, 99);
        Assert.Equal([10, 99, 30], [.. list]);
    }

    [Fact]
    public void MoveToIdempotentSamePositionNoChange()
    {
        var list = new LinkedList<string>(["A", "B", "C"]);
        list.MoveTo("A", 0);
        Assert.Equal(["A", "B", "C"], [.. list]);
    }

    [Fact]
    public void MoveToSingleElementRemainsIntact()
    {
        var list = new LinkedList<int>([42]);
        list.MoveTo(42, 0);
        Assert.Equal([42], [.. list]);
    }

    [Fact]
    public void MoveToOutOfBoundsClampsToLast()
    {
        var list = new LinkedList<int>([1, 2, 3]);
        list.MoveTo(1, 999);
        Assert.Equal([2, 3, 1], [.. list]);
    }

    [Fact]
    public void ReplaceAtBoundaryIndicesBothWork()
    {
        var list = new LinkedList<char>(['a', 'b', 'c']);
        list.ReplaceAt(0, 'X');
        list.ReplaceAt(2, 'Z');
        Assert.Equal(['X', 'b', 'Z'], [.. list]);
    }

    [Fact]
    public void ReplaceAtInvalidIndicesThrow()
    {
        var list = new LinkedList<int>([1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => list.ReplaceAt(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => list.ReplaceAt(1, 0));
    }

    //[Fact]
    //public void ReplaceAt_NullReference_Throws()
    //{
    //    LinkedList<int> ? null = null;
    //    Assert.Throws<ArgumentNullException>("list", () => null!.ReplaceAt(0, 1));
    //}

    [Fact]
    public void ChainedMoveToMultipleReordersConsistentState()
    {
        var list = new LinkedList<string>(["A", "B", "C", "D"]);
        list.MoveTo("D", 0);  // D A B C
        list.MoveTo("A", 3);  // D B C A
        list.MoveTo("C", 1);  // D C B A
        Assert.Equal(["D", "C", "B", "A"], [.. list]);
    }
}
