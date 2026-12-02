namespace SmartX.Api.Data.Structures;

// Array-backed binary min-heap: the smallest item (by the comparer) is always at the root.
// Push and Pop are O(log n), Peek is O(1). Used by Prim's algorithm and Dijkstra's shortest path.
public class BinaryHeap<T>
{
    private readonly List<T> _items = new();
    private readonly IComparer<T> _comparer;

    public BinaryHeap(IComparer<T>? comparer = null)
    {
        _comparer = comparer ?? Comparer<T>.Default;
    }

    public int Count => _items.Count;

    public void Push(T item)
    {
        _items.Add(item);
        SiftUp(_items.Count - 1);
    }

    public T Peek()
    {
        if (_items.Count == 0) throw new InvalidOperationException("The heap is empty.");
        return _items[0];
    }

    public T Pop()
    {
        if (_items.Count == 0) throw new InvalidOperationException("The heap is empty.");

        var root = _items[0];
        var last = _items[_items.Count - 1];
        _items.RemoveAt(_items.Count - 1);

        if (_items.Count > 0)
        {
            _items[0] = last; // move the last leaf to the root, then let it sink to its place
            SiftDown(0);
        }
        return root;
    }

    public bool TryPop(out T item)
    {
        if (_items.Count == 0)
        {
            item = default!;
            return false;
        }
        item = Pop();
        return true;
    }

    // Heap sort: push everything, then pop in order. O(n log n).
    public static List<T> HeapSort(IEnumerable<T> items, IComparer<T>? comparer = null)
    {
        var heap = new BinaryHeap<T>(comparer);
        foreach (var item in items) heap.Push(item);

        var sorted = new List<T>(heap.Count);
        while (heap.TryPop(out var next)) sorted.Add(next);
        return sorted;
    }

    // Checks the heap property for every parent/child pair (used by the tests).
    public bool IsValidHeap()
    {
        for (var i = 1; i < _items.Count; i++)
        {
            if (_comparer.Compare(_items[(i - 1) / 2], _items[i]) > 0) return false;
        }
        return true;
    }

    private void SiftUp(int index)
    {
        while (index > 0)
        {
            var parent = (index - 1) / 2;
            if (_comparer.Compare(_items[index], _items[parent]) >= 0) break;
            Swap(index, parent);
            index = parent;
        }
    }

    private void SiftDown(int index)
    {
        while (true)
        {
            var left = 2 * index + 1;
            var right = left + 1;
            var smallest = index;

            if (left < _items.Count && _comparer.Compare(_items[left], _items[smallest]) < 0) smallest = left;
            if (right < _items.Count && _comparer.Compare(_items[right], _items[smallest]) < 0) smallest = right;
            if (smallest == index) return;

            Swap(index, smallest);
            index = smallest;
        }
    }

    private void Swap(int a, int b) => (_items[a], _items[b]) = (_items[b], _items[a]);
}
