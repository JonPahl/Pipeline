namespace Pipeline.Tests;

/// <summary>Tests for <see cref="LinkedListExtensions"/> helper methods.</summary>
public sealed class LinkedListExtensionsTests
{
    [Fact]
    public void MoveToMoveFirstToEndPlacesAtLastPosition()
    {
        // Arrange
        var list = new LinkedList<int>([1, 2, 3, 4, 5]);

        // Act
        list.MoveTo(1, targetIndex: 5);

        // Assert
        Assert.Equal([2, 3, 4, 5, 1], [.. list]);
    }

    [Fact]
    public void MoveToMoveLastToFirstPlacesAtHead()
    {
        // Arrange
        var list = new LinkedList<int>([10, 20, 30]);

        // Act
        list.MoveTo(30, targetIndex: 0);

        // Assert
        Assert.Equal([30, 10, 20], [.. list]);
    }

    [Fact]
    public void MoveToMoveMiddleToFrontPlacesAtIndexZero()
    {
        // Arrange
        var list = new LinkedList<int>([1, 2, 3, 4]);

        // Act
        list.MoveTo(3, targetIndex: 0);

        // Assert
        Assert.Equal([3, 1, 2, 4], [.. list]);
    }

    [Fact]
    public void MoveToMoveToFrontSameAsCurrentPositionNoOp()
    {
        // Arrange
        var list = new LinkedList<int>([1, 2, 3]);

        // Act
        list.MoveTo(1, targetIndex: 0);

        // Assert — list unchanged
        Assert.Equal([1, 2, 3], [.. list]);
    }

    [Fact]
    public void MoveToTargetIndexOutOfRangeAppendsToLast()
    {
        // Arrange
        var list = new LinkedList<int>([1, 2, 3]);

        // Act
        list.MoveTo(1, targetIndex: 99);

        // Assert
        Assert.Equal([2, 3, 1], [.. list]);
    }

    [Fact]
    public void MoveToSingleElementNoChange()
    {
        // Arrange
        var list = new LinkedList<int>([42]);

        // Act
        list.MoveTo(42, targetIndex: 0);

        // Assert
        Assert.Equal([42], [.. list]);
    }

    [Fact]
    public void ReplaceAtIndexZeroReplacesHead()
    {
        // Arrange
        var list = new LinkedList<int>([1, 2, 3]);

        // Act
        list.ReplaceAt(0, 99);

        // Assert
        Assert.Equal([99, 2, 3], [.. list]);
    }

    [Fact]
    public void ReplaceAtLastIndexReplacesTail()
    {
        // Arrange
        var list = new LinkedList<int>([1, 2, 3]);

        // Act
        list.ReplaceAt(2, 99);

        // Assert
        Assert.Equal([1, 2, 99], [.. list]);
    }

    [Fact]
    public void ReplaceAtNegativeIndexThrowsArgumentOutOfRange()
    {
        // Arrange
        var list = new LinkedList<int>([1, 2, 3]);

        // Act & Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => list.ReplaceAt(-1, 0));
    }

    [Fact]
    public void ReplaceAtIndexBeyondCountThrowsArgumentOutOfRange()
    {
        // Arrange
        var list = new LinkedList<int>([1, 2, 3]);

        // Act & Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => list.ReplaceAt(3, 99));
    }

    [Fact]
    public void ReplaceAtNullListThrowsArgumentNullException()
    {
        // Arrange
        LinkedList<int>? list = null;

        // Act & Assert
        Assert.Throws<ArgumentNullException>("list", () => list!.ReplaceAt(0, 1));
    }
}
