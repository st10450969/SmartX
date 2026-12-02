using SmartX.Api.Models;

namespace SmartX.Api.Data;

// Owns the mesh graph and answers the questions the dashboard asks of it. One lock guards the graph.
public class MeshService
{
    private readonly object _sync = new();
    private readonly SensorStore _sensors;
    private readonly ZoneTree _zones;
    private readonly TelemetryArchive _archive;
    private MeshGraph _graph = new();

    public MeshService(SensorStore sensors, ZoneTree zones, TelemetryArchive archive)
    {
        _sensors = sensors;
        _zones = zones;
        _archive = archive;
    }

    private List<SensorRecord> SensorList()
    {
        lock (_sensors.Sensors)
        {
            return _sensors.Sensors.ToList();
        }
    }

    // Every registered sensor is a node, even before it has any links.
    private void SyncNodes()
    {
        foreach (var sensor in SensorList()) _graph.AddNode(sensor.MacAddress.ToUpperInvariant());
    }

    private static string EdgeKey(string a, string b) =>
        string.Compare(a, b, StringComparison.OrdinalIgnoreCase) < 0
            ? $"{a.ToUpperInvariant()}|{b.ToUpperInvariant()}"
            : $"{b.ToUpperInvariant()}|{a.ToUpperInvariant()}";

    private static string Normalise(string id) =>
        id.Trim().Equals(MeshGraph.Gateway, StringComparison.OrdinalIgnoreCase) ? MeshGraph.Gateway : id.Trim().ToUpperInvariant();

    // ---------- The whole network ----------

    public MeshSnapshotDto Snapshot(string algorithm)
    {
        lock (_sync)
        {
            SyncNodes();
            var sensorByMac = SensorList().ToDictionary(s => s.MacAddress, StringComparer.OrdinalIgnoreCase);
            var levels = _graph.Bfs(MeshGraph.Gateway);
            var mst = _graph.Mst(algorithm, MeshGraph.Gateway);
            var mstKeys = mst.Edges.Select(e => EdgeKey(e.A, e.B)).ToHashSet();
            var cutVertices = _graph.ArticulationPoints();

            var nodes = new List<MeshNodeDto>();
            foreach (var id in _graph.Nodes)
            {
                var isGateway = id.Equals(MeshGraph.Gateway, StringComparison.OrdinalIgnoreCase);
                sensorByMac.TryGetValue(id, out var sensor);

                var status = !_graph.IsOnline(id) ? "offline" : levels.ContainsKey(id) ? "online" : "unreachable";
                nodes.Add(new MeshNodeDto(
                    id, isGateway ? "Gateway" : id, sensor?.Location, sensor?.Category, status,
                    levels.TryGetValue(id, out var hops) ? hops : null, cutVertices.Contains(id), isGateway));
            }

            var links = _graph.Links()
                .Select(e => new MeshLinkDto(e.A, e.B, e.Cost, _graph.IsOnline(e.A) && _graph.IsOnline(e.B), mstKeys.Contains(EdgeKey(e.A, e.B))))
                .ToList();

            // Only links inside the gateway's network count towards the cost the spanning tree is compared with.
            var networkCost = _graph.Links().Where(e => levels.ContainsKey(e.A) && levels.ContainsKey(e.B)).Sum(e => e.Cost);
            var saving = networkCost > 0 ? Math.Round(100 * (networkCost - mst.TotalCost) / networkCost, 1) : 0;

            var subnets = _graph.Components()
                .Select(c => new SubnetDto(c.Count, c.Contains(MeshGraph.Gateway, StringComparer.OrdinalIgnoreCase), c))
                .ToList();

            var summary = new MeshSummaryDto(
                nodes.Count(n => n.Status == "online"), nodes.Count(n => n.Status == "offline"),
                nodes.Count(n => n.Status == "unreachable"), subnets,
                cutVertices.OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToList(), networkCost, mst.TotalCost, saving);

            return new MeshSnapshotDto(nodes, links,
                new MstDto(mst.Algorithm, mst.TotalCost, mst.Edges.Select(e => new MeshEdgeDto(e.A, e.B, e.Cost)).ToList()),
                summary);
        }
    }

    // ---------- One node's route ----------

    public MeshRouteDto? Route(string rawId, string algorithm)
    {
        lock (_sync)
        {
            SyncNodes();
            var id = Normalise(rawId);
            if (!_graph.HasNode(id)) return null;

            var levels = _graph.Bfs(MeshGraph.Gateway);
            var status = !_graph.IsOnline(id) ? "offline" : levels.ContainsKey(id) ? "online" : "unreachable";

            var mst = _graph.Mst(algorithm, MeshGraph.Gateway);
            var mstRoute = ToDto(MeshGraph.TreePath(mst.Edges, id, MeshGraph.Gateway));
            var shortest = ToDto(_graph.ShortestPath(id, MeshGraph.Gateway));

            // What the route was designed to be, with every node switched on.
            var design = _graph.CloneAllOnline();
            var designMst = design.Mst(algorithm, MeshGraph.Gateway);
            var baseline = ToDto(MeshGraph.TreePath(designMst.Edges, id, MeshGraph.Gateway));
            var downOnBaseline = baseline is null
                ? new List<string>()
                : baseline.Path.Where(n => !n.Equals(id, StringComparison.OrdinalIgnoreCase) && !_graph.IsOnline(n)).ToList();
            var rerouted = status == "online" && baseline is not null && mstRoute is not null
                           && !baseline.Path.SequenceEqual(mstRoute.Path, StringComparer.OrdinalIgnoreCase);

            // Where could it hop next? Each online neighbour's cheapest way to the gateway WITHOUT passing back through this node.
            var nextHops = new List<NextHopDto>();
            if (_graph.IsOnline(id) && !id.Equals(MeshGraph.Gateway, StringComparison.OrdinalIgnoreCase))
            {
                foreach (var (neighbour, linkCost) in _graph.Neighbours(id).Where(n => _graph.IsOnline(n.Key)))
                {
                    var rest = neighbour.Equals(MeshGraph.Gateway, StringComparison.OrdinalIgnoreCase)
                        ? 0
                        : WithOffline(id, () => _graph.ShortestPath(neighbour, MeshGraph.Gateway)?.Cost);
                    if (rest is not null) nextHops.Add(new NextHopDto(neighbour, linkCost, rest.Value, linkCost + rest.Value));
                }
                nextHops = nextHops.OrderBy(h => h.Total).ThenBy(h => h.Node, StringComparer.OrdinalIgnoreCase).ToList();
            }

            // A node cut off from the gateway: which offline node, if restored, would reconnect it?
            var hints = new List<RecoveryHintDto>();
            if (status == "unreachable")
            {
                foreach (var down in _graph.Nodes.Where(n => !_graph.IsOnline(n)))
                {
                    _graph.SetOnline(down, true);
                    var cost = _graph.ShortestPath(id, MeshGraph.Gateway)?.Cost;
                    _graph.SetOnline(down, false);
                    if (cost is not null) hints.Add(new RecoveryHintDto(down, cost.Value));
                }
                hints = hints.OrderBy(h => h.CostIfRestored).ToList();
            }

            var message = Describe(id, status, mstRoute, shortest, baseline, downOnBaseline, rerouted, hints);
            return new MeshRouteDto(id, status, levels.TryGetValue(id, out var hops) ? hops : null, mstRoute, shortest,
                baseline, rerouted, downOnBaseline, nextHops, hints, message);
        }
    }

    private static string Describe(string id, string status, RouteDto? mst, RouteDto? shortest, RouteDto? baseline,
        List<string> down, bool rerouted, List<RecoveryHintDto> hints)
    {
        if (id.Equals(MeshGraph.Gateway, StringComparison.OrdinalIgnoreCase)) return "This is the gateway, the root every route ends at.";
        if (status == "offline") return $"{id} is offline, so nothing can route through it. Bring it back online to restore its route.";

        if (status == "unreachable")
        {
            return hints.Count > 0
                ? $"{id} is cut off from the gateway. Restoring {hints[0].Node} would reconnect it at a cost of {hints[0].CostIfRestored:0.#}."
                : $"{id} has no online path to the gateway and no single offline node would reconnect it. It may have no links yet.";
        }

        if (rerouted && mst is not null && baseline is not null)
        {
            return $"Rerouted around {string.Join(", ", down)}: the designed route {string.Join(" > ", baseline.Path)} (cost {baseline.Cost:0.#}) " +
                   $"now runs {string.Join(" > ", mst.Path)} (cost {mst.Cost:0.#}).";
        }

        if (mst is not null && shortest is not null)
        {
            var note = Math.Abs(mst.Cost - shortest.Cost) < 1e-9
                ? "Here the tree route is also the cheapest possible path."
                : $"A direct cheapest path would cost {shortest.Cost:0.#}; the tree accepts that because it minimises the cost of the whole network, not of one node.";
            return $"Route through the minimum spanning tree: {string.Join(" > ", mst.Path)} (cost {mst.Cost:0.#}). {note}";
        }
        return "No route information is available.";
    }

    private static RouteDto? ToDto(PathResult? path) =>
        path is null ? null : new RouteDto(path.Path, path.Cost, path.Path.Count - 1);

    // Runs `action` with a node temporarily switched off, then restores its previous state.
    private T WithOffline<T>(string id, Func<T> action)
    {
        var wasOnline = _graph.IsOnline(id);
        _graph.SetOnline(id, false);
        try { return action(); }
        finally { _graph.SetOnline(id, wasOnline); }
    }

    // ---------- Editing the network ----------

    public string? AddLink(string rawA, string rawB, double cost)
    {
        lock (_sync)
        {
            SyncNodes();
            var a = Normalise(rawA);
            var b = Normalise(rawB);
            if (!_graph.HasNode(a)) return $"{a} is not the gateway or a registered sensor.";
            if (!_graph.HasNode(b)) return $"{b} is not the gateway or a registered sensor.";

            try { _graph.SetLink(a, b, cost); }
            catch (ArgumentException ex) { return ex.Message; }
            return null;
        }
    }

    public string? RemoveLink(string rawA, string rawB)
    {
        lock (_sync)
        {
            return _graph.RemoveLink(Normalise(rawA), Normalise(rawB)) ? null : "There is no link between those nodes.";
        }
    }

    public string? SetStatus(string rawId, bool online)
    {
        lock (_sync)
        {
            SyncNodes();
            var id = Normalise(rawId);
            if (!_graph.HasNode(id)) return $"{id} is not part of the network.";
            if (id == MeshGraph.Gateway) return "The gateway cannot be taken offline.";

            _graph.SetOnline(id, online);
            return null;
        }
    }

    public void Reset()
    {
        lock (_sync)
        {
            _graph = new MeshGraph();
        }
    }

    // Builds the demo network: registers the demo sensors (if needed), links them, and fills the archive
    // with `readingsPerSensor` minutes of history per sensor so range queries have real volume to search.
    public SeedResult Seed(int readingsPerSensor)
    {
        readingsPerSensor = Math.Clamp(readingsPerSensor, 100, 20_000);

        lock (_sync)
        {
            _graph = new MeshGraph();
            var end = DateTime.UtcNow;

            for (var i = 0; i < MeshSeeder.Sensors.Length; i++)
            {
                var demo = MeshSeeder.Sensors[i];

                lock (_sensors.Sensors)
                {
                    if (!_sensors.Sensors.Any(s => s.MacAddress.Equals(demo.Mac, StringComparison.OrdinalIgnoreCase)))
                        _sensors.Sensors.Add(new SensorRecord { MacAddress = demo.Mac, Location = demo.Location, Category = demo.Category });
                }
                _zones.TryAddSensor(demo.Location, demo.Mac);

                _archive.Clear(demo.Mac);
                foreach (var reading in MeshSeeder.GenerateReadings(demo, i, readingsPerSensor, end))
                    _archive.Add(demo.Mac, reading.Timestamp, reading.Value, reading.Unit);

                _graph.AddNode(demo.Mac);
            }

            foreach (var (a, b, cost) in MeshSeeder.Links) _graph.SetLink(a, b, cost);

            return new SeedResult(MeshSeeder.Sensors.Length, MeshSeeder.Links.Length, readingsPerSensor,
                MeshSeeder.Sensors.Length * readingsPerSensor);
        }
    }
}
