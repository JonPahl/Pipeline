namespace greyGhoul.pipeline.extensions;

/// <summary>Provides extension methods for in-place manipulation of <see cref="LinkedList{T}"/>.</summary>
public static class LinkedListExtensions
{
    /// <summary>Removes a node and re-inserts it at the specified zero-based index.</summary>
    /// <param name="list">The linked list containing the target node.</param>
    /// <param name="nodeToMove">The value identifying the node to reposition.</param>
    /// <param name="targetIndex">Zero-based insertion index (clamped to list bounds).</param>
    /// <example><![CDATA[list.MoveTo("StageB", 0); // moves StageB to the front]]></example>
    public static void MoveTo<T>(
        this LinkedList<T> list,
        T nodeToMove,
        int targetIndex)
    {
        var targetNode = list.First;
        for (var currentIndex = 0; targetNode != null && currentIndex < targetIndex; currentIndex++)
        {
            targetNode = targetNode.Next;
        }

        list.Remove(nodeToMove);

        if (targetNode == null)
        {
            list.AddLast(nodeToMove);
        }
        else if (targetIndex <= 0 || targetNode == list.First)
        {
            list.AddFirst(nodeToMove);
        }
        else
        {
            list.AddBefore(targetNode, nodeToMove);
        }
    }

    /// <summary>Replaces the value at a given index without allocating a new node.</summary>
    /// <param name="list">The linked list to modify in place.</param>
    /// <param name="index">Zero-based index of the node whose value is replaced.</param>
    /// <param name="newValue">The replacement value stored in the existing node.</param>
    /// <example><![CDATA[list.ReplaceAt(2, "Replacement");]]></example>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when index is out of range.</exception>
    public static void ReplaceAt<T>(
        this LinkedList<T> list,
        int index,
        T newValue)
    {
        ArgumentNullException.ThrowIfNull(list);

        if (index < 0 || index >= list.Count) throw new ArgumentOutOfRangeException(nameof(index));

        var current = list.First;
        for (var i = 0; i < index; i++)
        {
            current = current.Next;
        }

        current.Value = newValue;
    }
}
