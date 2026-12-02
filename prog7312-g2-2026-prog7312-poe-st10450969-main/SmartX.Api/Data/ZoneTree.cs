namespace SmartX.Api.Data;

public class ZoneNode
{
    public string Name { get; }
    public List<ZoneNode> Children { get; } = new();
    public List<string> SensorMacs { get; } = new();

    public ZoneNode(string name)
    {
        Name = name;
    }
}

// Custom n-ary tree of deployment zones, e.g. Facility A / Zone 1 / Sub-Zone B.
public class ZoneTree
{
    private const int MaxDepth = 10;
    private readonly object _sync = new();

    public ZoneNode Root { get; } = new ZoneNode("Root");

    private static string[] Split(string path) =>
        path.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    // "Facility A/Zone 1/Sub-Zone B" -> "Facility A/Zone 1"
    public static string ParentPath(string path)
    {
        var parts = Split(path);
        return parts.Length <= 1 ? "" : string.Join("/", parts.Take(parts.Length - 1));
    }

    public static int Depth(string path) => Split(path).Length;

    // Creates any missing zones along the path and attaches the MAC at the leaf.
    public bool TryAddSensor(string path, string mac)
    {
        var parts = Split(path);
        if (parts.Length == 0 || parts.Length > MaxDepth) return false;
        lock (_sync)
        {
            return AddRecursive(Root, parts, 0, mac);
        }
    }

    private static bool AddRecursive(ZoneNode node, string[] parts, int depth, string mac)
    {
        if (depth == parts.Length) // base case: reached the leaf zone
        {
            if (node.SensorMacs.Contains(mac, StringComparer.OrdinalIgnoreCase)) return false;
            node.SensorMacs.Add(mac);
            return true;
        }

        var child = node.Children.FirstOrDefault(c =>
            c.Name.Equals(parts[depth], StringComparison.OrdinalIgnoreCase));
        if (child is null)
        {
            child = new ZoneNode(parts[depth]);
            node.Children.Add(child);
        }
        return AddRecursive(child, parts, depth + 1, mac);
    }

    // Every sensor at or below the zone at this path.
    public List<string> GetSensorsUnder(string path)
    {
        lock (_sync)
        {
            var node = Root;
            foreach (var part in Split(path))
            {
                node = node.Children.FirstOrDefault(c =>
                    c.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
                if (node is null) return new List<string>();
            }
            var result = new List<string>();
            CollectRecursive(node, result);
            return result;
        }
    }

    private static void CollectRecursive(ZoneNode node, List<string> result)
    {
        result.AddRange(node.SensorMacs);
        foreach (var child in node.Children) CollectRecursive(child, result);
    }

    private static int CountRecursive(ZoneNode node) =>
        node.SensorMacs.Count + node.Children.Sum(c => CountRecursive(c));

    public int CountAll()
    {
        lock (_sync)
        {
            return CountRecursive(Root);
        }
    }

    // Nested view of the whole tree for the API.
    public object Describe()
    {
        lock (_sync)
        {
            return DescribeNode(Root);
        }
    }

    private static object DescribeNode(ZoneNode node) => new
    {
        name = node.Name,
        sensors = node.SensorMacs.ToList(),
        totalSensors = CountRecursive(node),
        children = node.Children.Select(DescribeNode).ToList(),
    };
}