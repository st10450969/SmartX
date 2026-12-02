namespace SmartX.Api.Data.Structures;

public record RangeResult<TKey, TValue>(List<KeyValuePair<TKey, TValue>> Items, int NodesVisited);

// A plain, UNbalanced binary search tree. It is fast when keys arrive in random order, but timestamps
// arrive in sorted order, which turns it into a linked list of height n. It exists so the API can show
// side by side why the AVL tree is used instead. Everything is iterative, so a degenerate tree of
// 100,000 nodes cannot overflow the stack.
public class BinarySearchTree<TKey, TValue> where TKey : IComparable<TKey>
{
    private sealed class Node
    {
        public TKey Key;
        public TValue Value;
        public Node? Left;
        public Node? Right;

        public Node(TKey key, TValue value)
        {
            Key = key;
            Value = value;
        }
    }

    private Node? _root;

    public int Count { get; private set; }

    // Returns false when the key is already present.
    public bool TryInsert(TKey key, TValue value)
    {
        if (_root is null)
        {
            _root = new Node(key, value);
            Count++;
            return true;
        }

        var current = _root;
        while (true)
        {
            var compare = key.CompareTo(current.Key);
            if (compare == 0) return false;

            if (compare < 0)
            {
                if (current.Left is null)
                {
                    current.Left = new Node(key, value);
                    Count++;
                    return true;
                }
                current = current.Left;
            }
            else
            {
                if (current.Right is null)
                {
                    current.Right = new Node(key, value);
                    Count++;
                    return true;
                }
                current = current.Right;
            }
        }
    }

    // Number of levels, counted breadth-first.
    public int Height()
    {
        if (_root is null) return 0;

        var height = 0;
        var level = new List<Node> { _root };
        while (level.Count > 0)
        {
            height++;
            var next = new List<Node>();
            foreach (var node in level)
            {
                if (node.Left is not null) next.Add(node.Left);
                if (node.Right is not null) next.Add(node.Right);
            }
            level = next;
        }
        return height;
    }

    // All items with from <= key <= to, in key order, plus how many nodes were looked at.
    public RangeResult<TKey, TValue> RangeQuery(TKey from, TKey to)
    {
        var items = new List<KeyValuePair<TKey, TValue>>();
        var visited = 0;
        var stack = new Stack<Node>();
        var node = _root;

        while (node is not null || stack.Count > 0)
        {
            while (node is not null)
            {
                visited++;
                stack.Push(node);
                node = node.Key.CompareTo(from) > 0 ? node.Left : null; // left keys are smaller: skip if all < from
            }

            node = stack.Pop();
            if (node.Key.CompareTo(from) >= 0 && node.Key.CompareTo(to) <= 0)
                items.Add(new KeyValuePair<TKey, TValue>(node.Key, node.Value));

            node = node.Key.CompareTo(to) < 0 ? node.Right : null; // right keys are larger: skip if all > to
        }

        return new RangeResult<TKey, TValue>(items, visited);
    }
}
