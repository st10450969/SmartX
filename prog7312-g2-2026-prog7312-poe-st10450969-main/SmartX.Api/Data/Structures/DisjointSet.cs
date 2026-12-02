namespace SmartX.Api.Data.Structures;

// Union-find with path compression and union by rank. Kruskal's algorithm uses it to ask
// "are these two nodes already connected?" in near-constant time.
public class DisjointSet
{
    private readonly Dictionary<string, string> _parent = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _rank = new(StringComparer.OrdinalIgnoreCase);

    public int Components { get; private set; }

    public void Add(string item)
    {
        if (_parent.TryAdd(item, item))
        {
            _rank[item] = 0;
            Components++;
        }
    }

    public string Find(string item)
    {
        var root = item;
        while (!_parent[root].Equals(root, StringComparison.OrdinalIgnoreCase)) root = _parent[root];

        // Path compression: point everything on the way up straight at the root.
        while (!item.Equals(root, StringComparison.OrdinalIgnoreCase))
        {
            var next = _parent[item];
            _parent[item] = root;
            item = next;
        }
        return root;
    }

    // Joins the two sets. Returns false when they were already joined.
    public bool Union(string a, string b)
    {
        var rootA = Find(a);
        var rootB = Find(b);
        if (rootA.Equals(rootB, StringComparison.OrdinalIgnoreCase)) return false;

        if (_rank[rootA] < _rank[rootB]) (rootA, rootB) = (rootB, rootA);
        _parent[rootB] = rootA;
        if (_rank[rootA] == _rank[rootB]) _rank[rootA]++;

        Components--;
        return true;
    }

    public bool Connected(string a, string b) =>
        Find(a).Equals(Find(b), StringComparison.OrdinalIgnoreCase);
}
