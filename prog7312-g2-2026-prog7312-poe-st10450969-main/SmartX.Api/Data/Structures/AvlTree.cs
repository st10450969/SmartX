namespace SmartX.Api.Data.Structures;

// Self-balancing binary search tree (Adelson-Velsky and Landis). After every insert each node's two
// subtrees differ in height by at most 1, so the height stays about 1.44 * log2(n) however the keys
// arrive. Telemetry timestamps arrive in sorted order, the worst case for a plain BST, so the archive
// uses this tree: insert, lookup and range queries stay O(log n) (range queries O(log n + k)).
public class AvlTree<TKey, TValue> where TKey : IComparable<TKey>
{
    private sealed class Node
    {
        public TKey Key;
        public TValue Value;
        public Node? Left;
        public Node? Right;
        public int Height = 1;

        public Node(TKey key, TValue value)
        {
            Key = key;
            Value = value;
        }
    }

    private Node? _root;

    public int Count { get; private set; }
    public int Height => _root?.Height ?? 0;

    // Returns false (and changes nothing) when the key is already present.
    public bool TryInsert(TKey key, TValue value)
    {
        var inserted = false;
        _root = Insert(_root, key, value, ref inserted);
        if (inserted) Count++;
        return inserted;
    }

    private static Node Insert(Node? node, TKey key, TValue value, ref bool inserted)
    {
        if (node is null)
        {
            inserted = true;
            return new Node(key, value);
        }

        var compare = key.CompareTo(node.Key);
        if (compare < 0) node.Left = Insert(node.Left, key, value, ref inserted);
        else if (compare > 0) node.Right = Insert(node.Right, key, value, ref inserted);
        else return node; // duplicate key

        return Rebalance(node);
    }

    private static int HeightOf(Node? node) => node?.Height ?? 0;

    private static int BalanceOf(Node? node) => node is null ? 0 : HeightOf(node.Left) - HeightOf(node.Right);

    private static void UpdateHeight(Node node) => node.Height = 1 + Math.Max(HeightOf(node.Left), HeightOf(node.Right));

    private static Node Rebalance(Node node)
    {
        UpdateHeight(node);
        var balance = BalanceOf(node);

        if (balance > 1) // left side too tall
        {
            if (BalanceOf(node.Left) < 0) node.Left = RotateLeft(node.Left!); // left-right case
            return RotateRight(node);
        }

        if (balance < -1) // right side too tall
        {
            if (BalanceOf(node.Right) > 0) node.Right = RotateRight(node.Right!); // right-left case
            return RotateLeft(node);
        }

        return node;
    }

    //     y                x
    //    / \              / \
    //   x   C    ==>     A   y
    //  / \                  / \
    // A   B                B   C
    private static Node RotateRight(Node y)
    {
        var x = y.Left!;
        y.Left = x.Right;
        x.Right = y;
        UpdateHeight(y);
        UpdateHeight(x);
        return x;
    }

    private static Node RotateLeft(Node x)
    {
        var y = x.Right!;
        x.Right = y.Left;
        y.Left = x;
        UpdateHeight(x);
        UpdateHeight(y);
        return y;
    }

    public bool TryGetFirst(out TKey key, out TValue value)
    {
        var node = _root;
        if (node is null)
        {
            key = default!;
            value = default!;
            return false;
        }
        while (node.Left is not null) node = node.Left;
        key = node.Key;
        value = node.Value;
        return true;
    }

    public bool TryGetLast(out TKey key, out TValue value)
    {
        var node = _root;
        if (node is null)
        {
            key = default!;
            value = default!;
            return false;
        }
        while (node.Right is not null) node = node.Right;
        key = node.Key;
        value = node.Value;
        return true;
    }

    // All items with from <= key <= to, in key order. Whole subtrees that cannot contain a match are
    // skipped, so only the two boundary paths and the matches themselves are visited.
    public RangeResult<TKey, TValue> RangeQuery(TKey from, TKey to)
    {
        var items = new List<KeyValuePair<TKey, TValue>>();
        var visited = 0;
        CollectRange(_root, from, to, items, ref visited);
        return new RangeResult<TKey, TValue>(items, visited);
    }

    private static void CollectRange(Node? node, TKey from, TKey to, List<KeyValuePair<TKey, TValue>> items, ref int visited)
    {
        if (node is null) return;
        visited++;

        if (node.Key.CompareTo(from) > 0) CollectRange(node.Left, from, to, items, ref visited);

        if (node.Key.CompareTo(from) >= 0 && node.Key.CompareTo(to) <= 0)
            items.Add(new KeyValuePair<TKey, TValue>(node.Key, node.Value));

        if (node.Key.CompareTo(to) < 0) CollectRange(node.Right, from, to, items, ref visited);
    }

    // The newest `count` items (largest keys), returned oldest first. Walks the tree right to left and
    // stops as soon as it has enough: O(log n + count).
    public RangeResult<TKey, TValue> Latest(int count)
    {
        var items = new List<KeyValuePair<TKey, TValue>>();
        var visited = 0;
        CollectDescending(_root, count, items, ref visited);
        items.Reverse();
        return new RangeResult<TKey, TValue>(items, visited);
    }

    private static void CollectDescending(Node? node, int count, List<KeyValuePair<TKey, TValue>> items, ref int visited)
    {
        if (node is null || items.Count >= count) return;
        visited++;

        CollectDescending(node.Right, count, items, ref visited);
        if (items.Count >= count) return;

        items.Add(new KeyValuePair<TKey, TValue>(node.Key, node.Value));
        CollectDescending(node.Left, count, items, ref visited);
    }

    public List<KeyValuePair<TKey, TValue>> InOrder()
    {
        var items = new List<KeyValuePair<TKey, TValue>>(Count);
        var visited = 0;
        if (_root is not null) CollectRange(_root, MinKey(), MaxKey(), items, ref visited);
        return items;
    }

    private TKey MinKey() { TryGetFirst(out var k, out _); return k; }
    private TKey MaxKey() { TryGetLast(out var k, out _); return k; }

    // Verifies BST ordering, stored heights and the AVL balance rule for every node (used by the tests).
    public bool IsValid()
    {
        return Check(_root, default, false, default, false) >= 0;
    }

    private static int Check(Node? node, TKey? min, bool hasMin, TKey? max, bool hasMax)
    {
        if (node is null) return 0;
        if (hasMin && node.Key.CompareTo(min!) <= 0) return -1;
        if (hasMax && node.Key.CompareTo(max!) >= 0) return -1;

        var left = Check(node.Left, min, hasMin, node.Key, true);
        var right = Check(node.Right, node.Key, true, max, hasMax);
        if (left < 0 || right < 0) return -1;
        if (Math.Abs(left - right) > 1) return -1;

        var height = 1 + Math.Max(left, right);
        return node.Height == height ? height : -1;
    }
}
