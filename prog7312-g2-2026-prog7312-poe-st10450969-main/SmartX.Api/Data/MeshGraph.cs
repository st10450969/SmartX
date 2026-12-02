using SmartX.Api.Data.Structures;

namespace SmartX.Api.Data;

public record MeshEdge(string A, string B, double Cost);
public record PathResult(List<string> Path, double Cost);
public record MstResult(string Algorithm, List<MeshEdge> Edges, double TotalCost, HashSet<string> Nodes);

// The wireless mesh as an undirected weighted graph. Vertices are the gateway and the ESP32 sensors;
// an edge is a radio link whose cost is its relative power draw. Nodes can be marked offline, and every
// algorithm below ignores offline nodes, so the same code answers "what does the network look like now?".
// Adjacency lists keep memory proportional to the number of links, and each algorithm is O(E log V) or better.
public class MeshGraph
{
    public const string Gateway = "GATEWAY";

    private readonly Dictionary<string, Dictionary<string, double>> _adjacency = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _offline = new(StringComparer.OrdinalIgnoreCase);

    public MeshGraph()
    {
        AddNode(Gateway);
    }

    // ---------- Building the graph ----------

    public IEnumerable<string> Nodes => _adjacency.Keys.OrderBy(n => n, StringComparer.OrdinalIgnoreCase);

    public bool HasNode(string id) => _adjacency.ContainsKey(id);

    public void AddNode(string id)
    {
        if (!_adjacency.ContainsKey(id)) _adjacency[id] = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
    }

    public void SetLink(string a, string b, double cost)
    {
        if (a.Equals(b, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("A node cannot link to itself.");
        if (double.IsNaN(cost) || double.IsInfinity(cost) || cost <= 0) throw new ArgumentException("A link cost must be a positive number.");

        AddNode(a);
        AddNode(b);
        _adjacency[a][b] = cost;
        _adjacency[b][a] = cost;
    }

    public bool RemoveLink(string a, string b)
    {
        if (!_adjacency.TryGetValue(a, out var neighbours) || !neighbours.Remove(b)) return false;
        _adjacency[b].Remove(a);
        return true;
    }

    // Each undirected link once.
    public IEnumerable<MeshEdge> Links()
    {
        foreach (var (a, neighbours) in _adjacency.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
            foreach (var (b, cost) in neighbours.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
                if (string.Compare(a, b, StringComparison.OrdinalIgnoreCase) < 0) yield return new MeshEdge(a, b, cost);
    }

    public IEnumerable<KeyValuePair<string, double>> Neighbours(string id) =>
        _adjacency.TryGetValue(id, out var n) ? n : Enumerable.Empty<KeyValuePair<string, double>>();

    public void SetOnline(string id, bool online)
    {
        if (online) _offline.Remove(id);
        else _offline.Add(id);
    }

    public bool IsOnline(string id) => HasNode(id) && !_offline.Contains(id);

    // A copy of the same network with every node switched on: the "as designed" topology.
    public MeshGraph CloneAllOnline()
    {
        var copy = new MeshGraph();
        foreach (var id in Nodes) copy.AddNode(id);
        foreach (var edge in Links()) copy.SetLink(edge.A, edge.B, edge.Cost);
        return copy;
    }

    // ---------- Breadth-first search ----------

    // Hop count from `start` to every node it can reach through online nodes. BFS visits nodes in
    // order of distance, so the first time a node is seen is by its fewest-hop route.
    public Dictionary<string, int> Bfs(string start)
    {
        var levels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (!IsOnline(start)) return levels;

        var queue = new Queue<string>();
        levels[start] = 0;
        queue.Enqueue(start);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var (next, _) in _adjacency[current])
            {
                if (!IsOnline(next) || levels.ContainsKey(next)) continue;
                levels[next] = levels[current] + 1;
                queue.Enqueue(next);
            }
        }
        return levels;
    }

    // Groups of online nodes that can still talk to each other (the "subnets"), largest first.
    public List<List<string>> Components()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var groups = new List<List<string>>();

        foreach (var node in Nodes.Where(IsOnline))
        {
            if (seen.Contains(node)) continue;
            var members = Bfs(node).Keys.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var m in members) seen.Add(m);
            groups.Add(members);
        }
        return groups.OrderByDescending(g => g.Count).ThenBy(g => g[0], StringComparer.OrdinalIgnoreCase).ToList();
    }

    // ---------- Depth-first search ----------

    // Nodes whose failure would split the network (Tarjan's low-link algorithm). One depth-first pass
    // records when each node was discovered and the earliest node reachable from its subtree.
    public HashSet<string> ArticulationPoints()
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var discovered = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var low = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var clock = 0;

        void Visit(string node, string? parent)
        {
            discovered[node] = low[node] = ++clock;
            var children = 0;

            foreach (var (next, _) in _adjacency[node])
            {
                if (!IsOnline(next)) continue;

                if (!discovered.ContainsKey(next))
                {
                    children++;
                    Visit(next, node);
                    low[node] = Math.Min(low[node], low[next]);

                    // The child's subtree cannot reach above this node, so removing it cuts the subtree off.
                    if (parent is not null && low[next] >= discovered[node]) found.Add(node);
                }
                else if (!next.Equals(parent, StringComparison.OrdinalIgnoreCase))
                {
                    low[node] = Math.Min(low[node], discovered[next]);
                }
            }

            if (parent is null && children > 1) found.Add(node); // a root is a cut vertex only with 2+ subtrees
        }

        foreach (var node in Nodes.Where(IsOnline))
            if (!discovered.ContainsKey(node)) Visit(node, null);

        return found;
    }

    // ---------- Dijkstra (uses the binary heap) ----------

    private static IComparer<(double Cost, string Node)> NodeOrder { get; } =
        Comparer<(double Cost, string Node)>.Create((x, y) =>
        {
            var c = x.Cost.CompareTo(y.Cost);
            return c != 0 ? c : string.Compare(x.Node, y.Node, StringComparison.OrdinalIgnoreCase);
        });

    // The cheapest path by total link cost through online nodes, or null when there is none.
    public PathResult? ShortestPath(string from, string to)
    {
        if (!IsOnline(from) || !IsOnline(to)) return null;

        var best = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { [from] = 0 };
        var previous = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var heap = new BinaryHeap<(double Cost, string Node)>(NodeOrder);
        heap.Push((0, from));

        while (heap.TryPop(out var current))
        {
            if (current.Cost > best[current.Node]) continue; // an older, more expensive entry for this node
            if (current.Node.Equals(to, StringComparison.OrdinalIgnoreCase)) break;

            foreach (var (next, cost) in _adjacency[current.Node])
            {
                if (!IsOnline(next)) continue;
                var candidate = current.Cost + cost;
                if (best.TryGetValue(next, out var known) && candidate >= known) continue;

                best[next] = candidate;
                previous[next] = current.Node;
                heap.Push((candidate, next));
            }
        }

        if (!best.ContainsKey(to)) return null;

        var path = new List<string> { to };
        while (!path[^1].Equals(from, StringComparison.OrdinalIgnoreCase)) path.Add(previous[path[^1]]);
        path.Reverse();
        return new PathResult(path, best[to]);
    }

    // ---------- Minimum spanning tree ----------

    private static IComparer<(double Cost, string From, string To)> EdgeOrder { get; } =
        Comparer<(double Cost, string From, string To)>.Create((x, y) =>
        {
            var c = x.Cost.CompareTo(y.Cost);
            if (c != 0) return c;
            c = string.Compare(x.From, y.From, StringComparison.OrdinalIgnoreCase);
            return c != 0 ? c : string.Compare(x.To, y.To, StringComparison.OrdinalIgnoreCase);
        });

    // Prim's algorithm: grow one tree from `root`, always adding the cheapest link that leaves it.
    // The binary heap holds the candidate links, so each step costs O(log E).
    public MstResult PrimMst(string root)
    {
        var edges = new List<MeshEdge>();
        var inTree = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        double total = 0;

        if (IsOnline(root))
        {
            var heap = new BinaryHeap<(double Cost, string From, string To)>(EdgeOrder);
            inTree.Add(root);
            foreach (var (next, cost) in _adjacency[root])
                if (IsOnline(next)) heap.Push((cost, root, next));

            while (heap.TryPop(out var edge))
            {
                if (inTree.Contains(edge.To)) continue; // would close a loop
                inTree.Add(edge.To);
                edges.Add(new MeshEdge(edge.From, edge.To, edge.Cost));
                total += edge.Cost;

                foreach (var (next, cost) in _adjacency[edge.To])
                    if (IsOnline(next) && !inTree.Contains(next)) heap.Push((cost, edge.To, next));
            }
        }
        return new MstResult("Prim", edges, total, inTree);
    }

    // Kruskal's algorithm: take links cheapest first, keep one only if it joins two separate pieces
    // (the union-find answers that in near-constant time). Finishes with the tree containing `root`.
    public MstResult KruskalMst(string root)
    {
        var heap = new BinaryHeap<(double Cost, string From, string To)>(EdgeOrder);
        var sets = new DisjointSet();

        foreach (var node in Nodes.Where(IsOnline)) sets.Add(node);
        foreach (var edge in Links())
            if (IsOnline(edge.A) && IsOnline(edge.B)) heap.Push((edge.Cost, edge.A, edge.B));

        var chosen = new List<MeshEdge>();
        while (heap.TryPop(out var edge))
            if (sets.Union(edge.From, edge.To)) chosen.Add(new MeshEdge(edge.From, edge.To, edge.Cost));

        if (!IsOnline(root)) return new MstResult("Kruskal", new List<MeshEdge>(), 0, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        var inRootTree = Nodes.Where(n => IsOnline(n) && sets.Connected(root, n)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var kept = chosen.Where(e => inRootTree.Contains(e.A)).ToList();
        return new MstResult("Kruskal", kept, kept.Sum(e => e.Cost), inRootTree);
    }

    public MstResult Mst(string algorithm, string root) =>
        algorithm.Equals("kruskal", StringComparison.OrdinalIgnoreCase) ? KruskalMst(root) : PrimMst(root);

    // The route a packet takes through a spanning tree: walk from `from` up to `to`.
    public static PathResult? TreePath(IEnumerable<MeshEdge> treeEdges, string from, string to)
    {
        var tree = new Dictionary<string, Dictionary<string, double>>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in treeEdges)
        {
            if (!tree.ContainsKey(e.A)) tree[e.A] = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            if (!tree.ContainsKey(e.B)) tree[e.B] = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            tree[e.A][e.B] = e.Cost;
            tree[e.B][e.A] = e.Cost;
        }
        if (from.Equals(to, StringComparison.OrdinalIgnoreCase)) return new PathResult(new List<string> { from }, 0);
        if (!tree.ContainsKey(from) || !tree.ContainsKey(to)) return null;

        // BFS from the destination, remembering each node's parent; the parents lead straight back to it.
        var parent = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<string>();
        queue.Enqueue(to);
        parent[to] = to;
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var next in tree[current].Keys)
            {
                if (parent.ContainsKey(next)) continue;
                parent[next] = current;
                queue.Enqueue(next);
            }
        }
        if (!parent.ContainsKey(from)) return null;

        var path = new List<string> { from };
        double cost = 0;
        while (!path[^1].Equals(to, StringComparison.OrdinalIgnoreCase))
        {
            var here = path[^1];
            var up = parent[here];
            cost += tree[here][up];
            path.Add(up);
        }
        return new PathResult(path, cost);
    }
}
