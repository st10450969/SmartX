using SmartX.Api.Data;

public static class GraphTests
{
    private static MeshGraph RandomGraph(Random rng, int nodes, double density, bool integerCosts)
    {
        var g = new MeshGraph();
        var ids = new List<string> { MeshGraph.Gateway };
        for (var i = 1; i < nodes; i++) { ids.Add("N" + i); g.AddNode("N" + i); }
        for (var i = 0; i < nodes; i++)
            for (var j = i + 1; j < nodes; j++)
                if (rng.NextDouble() < density) g.SetLink(ids[i], ids[j], integerCosts ? rng.Next(1, 10) : Math.Round(rng.NextDouble() * 9 + 0.1, 3));
        return g;
    }

    // Reference answers: Floyd-Warshall for distances, flood fill for connectivity, subset search for the MST.
    private static double[,] FloydWarshall(MeshGraph g, List<string> ids)
    {
        var n = ids.Count; var d = new double[n, n];
        for (var i = 0; i < n; i++) for (var j = 0; j < n; j++) d[i, j] = i == j ? 0 : double.PositiveInfinity;
        foreach (var e in g.Links())
        {
            if (!g.IsOnline(e.A) || !g.IsOnline(e.B)) continue;
            int a = ids.IndexOf(e.A), b = ids.IndexOf(e.B);
            d[a, b] = Math.Min(d[a, b], e.Cost); d[b, a] = d[a, b];
        }
        for (var k = 0; k < n; k++) for (var i = 0; i < n; i++) for (var j = 0; j < n; j++)
            if (d[i, k] + d[k, j] < d[i, j]) d[i, j] = d[i, k] + d[k, j];
        return d;
    }

    private static int ComponentCount(MeshGraph g)
    {
        var seen = new HashSet<string>(); var count = 0;
        foreach (var start in g.Nodes.Where(g.IsOnline))
        {
            if (!seen.Add(start)) continue;
            count++;
            var stack = new Stack<string>(); stack.Push(start);
            while (stack.Count > 0) { var c = stack.Pop(); foreach (var (nx, _) in g.Neighbours(c)) if (g.IsOnline(nx) && seen.Add(nx)) stack.Push(nx); }
        }
        return count;
    }

    // Brute force: the cheapest set of (V-1) edges that connects every node of the root's component.
    private static double BruteForceMst(MeshGraph g, string root)
    {
        var comp = g.Bfs(root).Keys.ToList();
        var edges = g.Links().Where(e => comp.Contains(e.A) && comp.Contains(e.B)).ToList();
        if (comp.Count == 1) return 0;
        var need = comp.Count - 1; var best = double.PositiveInfinity;
        for (var mask = 0; mask < (1 << edges.Count); mask++)
        {
            if (System.Numerics.BitOperations.PopCount((uint)mask) != need) continue;
            var parent = comp.ToDictionary(c => c, c => c);
            string Find(string x) { while (parent[x] != x) x = parent[x]; return x; }
            double sum = 0; var ok = true;
            for (var i = 0; i < edges.Count && ok; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                var ra = Find(edges[i].A); var rb = Find(edges[i].B);
                if (ra == rb) ok = false; else { parent[ra] = rb; sum += edges[i].Cost; }
            }
            if (ok && sum < best) best = sum;
        }
        return best;
    }

    public static void Run()
    {
        var rng = new Random(2026);

        // ---------- 300 random graphs: every algorithm against its reference ----------
        var bfsOk = true; var dijkstraOk = true; var primKruskalOk = true; var treeOk = true;
        var cutOk = true; var compOk = true; var pathCostOk = true;
        var dfsGraphs = 0;
        for (var round = 0; round < 300; round++)
        {
            var nodes = rng.Next(2, 9);
            var g = RandomGraph(rng, nodes, rng.NextDouble() * 0.7 + 0.2, integerCosts: round % 2 == 0);
            foreach (var id in g.Nodes.Skip(1)) if (rng.NextDouble() < 0.2) g.SetOnline(id, false);
            var ids = g.Nodes.ToList();

            // BFS hop counts vs Floyd-Warshall on unit costs
            var unit = new MeshGraph(); foreach (var id in ids) unit.AddNode(id);
            foreach (var e in g.Links()) unit.SetLink(e.A, e.B, 1);
            foreach (var id in ids) unit.SetOnline(id, g.IsOnline(id));
            var hops = FloydWarshall(unit, ids); var levels = g.Bfs(MeshGraph.Gateway);
            for (var j = 0; j < ids.Count; j++)
            {
                var reachable = g.IsOnline(MeshGraph.Gateway) && g.IsOnline(ids[j]) && !double.IsInfinity(hops[0, j]);
                if (reachable != levels.ContainsKey(ids[j]) || (reachable && levels[ids[j]] != (int)hops[0, j])) bfsOk = false;
            }

            // Dijkstra vs Floyd-Warshall
            var dist = FloydWarshall(g, ids);
            for (var j = 0; j < ids.Count; j++)
            {
                var sp = g.ShortestPath(MeshGraph.Gateway, ids[j]);
                var want = g.IsOnline(MeshGraph.Gateway) && g.IsOnline(ids[j]) ? dist[0, j] : double.PositiveInfinity;
                if (double.IsInfinity(want) != (sp is null) || (sp is not null && Math.Abs(sp.Cost - want) > 1e-6)) dijkstraOk = false;
                if (sp is not null)
                {   // the returned path must really exist and add up to the reported cost
                    double sum = 0;
                    for (var k = 0; k + 1 < sp.Path.Count; k++)
                    {
                        var link = g.Neighbours(sp.Path[k]).FirstOrDefault(p => p.Key == sp.Path[k + 1]);
                        if (link.Key is null || !g.IsOnline(sp.Path[k + 1])) { pathCostOk = false; break; }
                        sum += link.Value;
                    }
                    if (Math.Abs(sum - sp.Cost) > 1e-6) pathCostOk = false;
                }
            }

            // Prim vs Kruskal vs brute force (small graphs only for the subset search)
            var prim = g.PrimMst(MeshGraph.Gateway); var kruskal = g.KruskalMst(MeshGraph.Gateway);
            if (Math.Abs(prim.TotalCost - kruskal.TotalCost) > 1e-6 || prim.Nodes.Count != kruskal.Nodes.Count) primKruskalOk = false;
            var edgeCount = g.Links().Count(e => g.Bfs(MeshGraph.Gateway).ContainsKey(e.A) && g.Bfs(MeshGraph.Gateway).ContainsKey(e.B));
            if (edgeCount <= 14 && Math.Abs(BruteForceMst(g, MeshGraph.Gateway) - prim.TotalCost) > 1e-6) primKruskalOk = false;
            if (prim.Edges.Count != Math.Max(0, prim.Nodes.Count - 1) || kruskal.Edges.Count != Math.Max(0, kruskal.Nodes.Count - 1)) treeOk = false;

            // Components and articulation points vs "remove the node and count again"
            if (g.Components().Count != ComponentCount(g)) compOk = false;
            var baseline = ComponentCount(g);
            var cuts = g.ArticulationPoints();
            foreach (var id in ids.Where(g.IsOnline))
            {
                // Removing a node also removes its own component if it had no online neighbours.
                var hadNeighbours = g.Neighbours(id).Any(n => g.IsOnline(n.Key));
                g.SetOnline(id, false);
                var after = ComponentCount(g);
                g.SetOnline(id, true);

                var expectedWithoutSplit = baseline - (hadNeighbours ? 0 : 1);
                if ((after > expectedWithoutSplit) != cuts.Contains(id)) cutOk = false;
            }
            dfsGraphs++;
        }
        Check.That("bfs: hop counts match Floyd-Warshall on 300 random graphs (with offline nodes)", bfsOk);
        Check.That("dijkstra: cheapest-path cost matches Floyd-Warshall for every node pair from the gateway", dijkstraOk);
        Check.That("dijkstra: every returned path exists link by link and sums to its reported cost", pathCostOk);
        Check.That("prim == kruskal == brute-force minimum total cost", primKruskalOk);
        Check.That("mst: a tree over V nodes has exactly V-1 edges", treeOk);
        Check.That("components: BFS subnets match an independent flood fill", compOk);
        Check.That($"dfs: articulation points match 'remove the node and recount' on {dfsGraphs} graphs", cutOk);

        // ---------- The demo network, checked by hand ----------
        var g1 = new MeshGraph();
        // Gateway - A(2) - B(1) ; Gateway - C(4) ; A - C(1) ; B - D(5) ; C - D(1) ; D - E(1)
        g1.SetLink("GATEWAY", "A", 2); g1.SetLink("A", "B", 1); g1.SetLink("GATEWAY", "C", 4);
        g1.SetLink("A", "C", 1); g1.SetLink("B", "D", 5); g1.SetLink("C", "D", 1); g1.SetLink("D", "E", 1);
        var mst = g1.PrimMst("GATEWAY");
        Check.That("prim: hand-checked tree cost is 2+1+1+1+1 = 6", Math.Abs(mst.TotalCost - 6) < 1e-9 && mst.Edges.Count == 5, $"total={mst.TotalCost}");
        Check.That("kruskal: same total on the same network", Math.Abs(g1.KruskalMst("GATEWAY").TotalCost - 6) < 1e-9);
        var route = MeshGraph.TreePath(mst.Edges, "E", "GATEWAY");
        Check.That("tree route from E to the gateway is E-D-C-A-GATEWAY costing 5", route is not null && string.Join(">", route.Path) == "E>D>C>A>GATEWAY" && Math.Abs(route.Cost - 5) < 1e-9, route is null ? "null" : string.Join(">", route.Path));
        Check.That("dijkstra: E to the gateway costs 5", Math.Abs(g1.ShortestPath("E", "GATEWAY")!.Cost - 5) < 1e-9);
        var cutsDemo = g1.ArticulationPoints();
        Check.That("dfs: D is the only articulation point (it alone connects E)", cutsDemo.SetEquals(new[] { "D" }), string.Join(",", cutsDemo));

        g1.SetOnline("D", false);
        var levels1 = g1.Bfs("GATEWAY");
        Check.That("bfs: with D down, E is unreachable and the others keep their hop counts", !levels1.ContainsKey("E") && levels1["B"] == 2 && levels1["C"] == 1);
        Check.That("components: D down leaves the gateway's subnet and E isolated", g1.Components().Count == 2 && g1.Components()[1].SequenceEqual(new[] { "E" }));
        Check.That("dijkstra: E has no route while D is down", g1.ShortestPath("E", "GATEWAY") is null);
        g1.SetOnline("D", true);
        g1.SetOnline("A", false);
        var reroute = g1.ShortestPath("B", "GATEWAY");
        Check.That("failover: with A down, B reroutes B-D-C-GATEWAY costing 10", reroute is not null && string.Join(">", reroute.Path) == "B>D>C>GATEWAY" && Math.Abs(reroute.Cost - 10) < 1e-9, reroute is null ? "null" : string.Join(">", reroute.Path));

        // ---------- Guard rails ----------
        var threw = 0;
        try { g1.SetLink("A", "A", 1); } catch (ArgumentException) { threw++; }
        try { g1.SetLink("A", "B", 0); } catch (ArgumentException) { threw++; }
        try { g1.SetLink("A", "B", double.NaN); } catch (ArgumentException) { threw++; }
        Check.That("graph: self-links, zero and NaN costs are rejected", threw == 3);
        Check.That("graph: removing a link works both ways", g1.RemoveLink("B", "D") && !g1.Neighbours("D").Any(n => n.Key == "B") && !g1.RemoveLink("B", "D"));
        Check.That("graph: a 2,000-node chain is handled without trouble", ChainWorks());
    }

    private static bool ChainWorks()
    {
        var g = new MeshGraph(); var prev = MeshGraph.Gateway;
        for (var i = 1; i <= 2000; i++) { g.SetLink(prev, "C" + i, 1); prev = "C" + i; }
        return g.Bfs(MeshGraph.Gateway)["C2000"] == 2000 && Math.Abs(g.PrimMst(MeshGraph.Gateway).TotalCost - 2000) < 1e-9
            && Math.Abs(g.ShortestPath("C2000", MeshGraph.Gateway)!.Cost - 2000) < 1e-9 && g.ArticulationPoints().Count == 1999;
    }
}
