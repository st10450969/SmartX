using SmartX.Api.Data.Structures;

public static class StructureTests
{
    public static void Run()
    {
        var rng = new Random(12345);

        // ---------- Binary heap ----------
        var nums = Enumerable.Range(0, 20000).Select(_ => rng.Next(-5000, 5000)).ToList();
        var sorted = BinaryHeap<int>.HeapSort(nums);
        var expected = nums.OrderBy(x => x).ToList();
        Check.That("heap: HeapSort equals the reference sort (20,000 ints, with duplicates)", sorted.SequenceEqual(expected));

        var heap = new BinaryHeap<int>();
        var reference = new List<int>();
        var ok = true;
        for (var i = 0; i < 30000; i++)
        {
            if (reference.Count == 0 || rng.Next(3) > 0)
            {
                var v = rng.Next(1000);
                heap.Push(v); reference.Add(v);
            }
            else
            {
                var min = reference.Min();
                reference.Remove(min);
                if (heap.Pop() != min) ok = false;
            }
            if (i % 500 == 0 && !heap.IsValidHeap()) ok = false;
            if (reference.Count > 0 && heap.Peek() != reference.Min()) ok = false;
        }
        Check.That("heap: 30,000 random push/pop operations match a reference and keep the heap property", ok && heap.Count == reference.Count);

        var empty = new BinaryHeap<int>();
        var threw = false;
        try { empty.Pop(); } catch (InvalidOperationException) { threw = true; }
        Check.That("heap: popping an empty heap throws, TryPop returns false", threw && !empty.TryPop(out _));

        var tupleHeap = new BinaryHeap<(double Cost, string Node)>(Comparer<(double Cost, string Node)>.Create((a, b) =>
            a.Cost != b.Cost ? a.Cost.CompareTo(b.Cost) : string.Compare(a.Node, b.Node, StringComparison.Ordinal)));
        tupleHeap.Push((3, "c")); tupleHeap.Push((1, "z")); tupleHeap.Push((1, "a")); tupleHeap.Push((2, "m"));
        Check.That("heap: custom comparer orders by cost then name", tupleHeap.Pop() == (1, "a") && tupleHeap.Pop() == (1, "z") && tupleHeap.Pop() == (2, "m"));

        // ---------- Disjoint set ----------
        var dsu = new DisjointSet();
        var labels = new int[200];
        for (var i = 0; i < 200; i++) { dsu.Add("n" + i); labels[i] = i; }
        var dsuOk = true;
        for (var i = 0; i < 400; i++)
        {
            int a = rng.Next(200), b = rng.Next(200);
            var joined = dsu.Union("n" + a, "n" + b);
            var same = labels[a] == labels[b];
            if (joined == same) dsuOk = false;
            if (!same) { var old = labels[b]; for (var k = 0; k < 200; k++) if (labels[k] == old) labels[k] = labels[a]; }
        }
        for (var a = 0; a < 200 && dsuOk; a += 7)
            for (var b = 0; b < 200; b += 11)
                if (dsu.Connected("n" + a, "n" + b) != (labels[a] == labels[b])) dsuOk = false;
        Check.That("union-find: 400 random unions agree with naive component labelling", dsuOk && dsu.Components == labels.Distinct().Count());

        // ---------- AVL tree ----------
        var avlSorted = new AvlTree<long, long>();
        const int N = 100_000;
        for (long i = 0; i < N; i++) avlSorted.TryInsert(i, i);
        var bound = 1.4405 * Math.Log2(N + 2) - 0.3277;
        Check.That("avl: 100,000 SORTED inserts keep the tree valid", avlSorted.IsValid() && avlSorted.Count == N);
        Check.That("avl: height stays within the AVL bound 1.44*log2(n+2)", avlSorted.Height <= Math.Ceiling(bound) + 1, $"height={avlSorted.Height} bound={bound:F1}");

        var avlRandom = new AvlTree<int, int>();
        var keys = Enumerable.Range(0, 5000).OrderBy(_ => rng.Next()).ToList();
        var avlOk = true;
        for (var i = 0; i < keys.Count; i++)
        {
            avlOk &= avlRandom.TryInsert(keys[i], keys[i] * 2);
            if (i % 250 == 0) avlOk &= avlRandom.IsValid();
        }
        avlOk &= avlRandom.IsValid();
        Check.That("avl: 5,000 random inserts stay valid at every checkpoint", avlOk && avlRandom.Count == 5000);
        Check.That("avl: a duplicate key is refused and changes nothing", !avlRandom.TryInsert(42, -1) && avlRandom.Count == 5000 && avlRandom.RangeQuery(42, 42).Items[0].Value == 84);

        var rangeOk = true;
        for (var t = 0; t < 300; t++)
        {
            int a = rng.Next(-100, 5100), b = rng.Next(-100, 5100);
            var (from, to) = a <= b ? (a, b) : (b, a);
            var got = avlRandom.RangeQuery(from, to).Items.Select(kv => kv.Key).ToList();
            var want = keys.Where(k => k >= from && k <= to).OrderBy(k => k).ToList();
            if (!got.SequenceEqual(want)) rangeOk = false;
        }
        Check.That("avl: 300 random range queries match a brute-force filter (including empty and out-of-range)", rangeOk);

        var latestOk = true;
        foreach (var count in new[] { 0, 1, 10, 777, 5000, 9000 })
        {
            var got = avlRandom.Latest(count).Items.Select(kv => kv.Key).ToList();
            var want = keys.OrderBy(k => k).TakeLast(count).ToList();
            if (!got.SequenceEqual(want)) latestOk = false;
        }
        Check.That("avl: Latest(n) returns the n newest items oldest-first, for n = 0 up to more than Count", latestOk);

        var inOrder = avlRandom.InOrder().Select(kv => kv.Key).ToList();
        Check.That("avl: InOrder is sorted and complete", inOrder.SequenceEqual(Enumerable.Range(0, 5000)));
        Check.That("avl: first and last keys", avlRandom.TryGetFirst(out var f, out _) && f == 0 && avlRandom.TryGetLast(out var l, out _) && l == 4999);

        // efficiency: a 1% window of 100,000 sorted readings
        var window = avlSorted.RangeQuery(50_000, 50_000 + 999);
        Check.That("avl: a 1,000-reading window of 100,000 visits about 1,000 + 2*height nodes, not 100,000",
            window.Items.Count == 1000 && window.NodesVisited <= 1000 + 4 * avlSorted.Height, $"visited={window.NodesVisited} height={avlSorted.Height}");
        var latest = avlSorted.Latest(30);
        Check.That("avl: Latest(30) of 100,000 visits about 30 + height nodes", latest.Items.Count == 30 && latest.NodesVisited <= 30 + 2 * avlSorted.Height, $"visited={latest.NodesVisited}");

        var emptyAvl = new AvlTree<int, int>();
        Check.That("avl: empty tree behaves", emptyAvl.Height == 0 && emptyAvl.IsValid() && emptyAvl.RangeQuery(0, 10).Items.Count == 0 && !emptyAvl.TryGetFirst(out _, out _) && emptyAvl.Latest(5).Items.Count == 0);

        // ---------- Plain BST ----------
        var bst = new BinarySearchTree<long, long>();
        const int M = 3000;
        for (long i = 0; i < M; i++) bst.TryInsert(i, i);
        Check.That("bst: SORTED inserts degenerate into a chain, height == n", bst.Height() == M && bst.Count == M, $"height={bst.Height()}");
        var bstWindow = bst.RangeQuery(1500, 1509);
        Check.That("bst: the same 10-reading window must walk the whole chain down to it", bstWindow.Items.Count == 10 && bstWindow.NodesVisited >= 1500, $"visited={bstWindow.NodesVisited}");
        var bstRandom = new BinarySearchTree<int, int>();
        foreach (var k in keys) bstRandom.TryInsert(k, k);
        var bstOk = !bstRandom.TryInsert(7, 7);
        for (var t = 0; t < 200; t++)
        {
            int a = rng.Next(-100, 5100), b = rng.Next(-100, 5100);
            var (from, to) = a <= b ? (a, b) : (b, a);
            if (!bstRandom.RangeQuery(from, to).Items.Select(kv => kv.Key).SequenceEqual(keys.Where(k => k >= from && k <= to).OrderBy(k => k))) bstOk = false;
        }
        Check.That("bst: 200 random range queries match brute force", bstOk);
        var deep = new BinarySearchTree<int, int>();
        for (var i = 0; i < 100_000; i++) deep.TryInsert(i, i);
        Check.That("bst: a 100,000-node chain does not overflow the stack (iterative)", deep.Height() == 100_000 && deep.RangeQuery(0, 5).Items.Count == 6);
    }
}
