using System.Diagnostics;
using SmartX.Api.Data.Structures;

namespace SmartX.Api.Data;

public record TelemetryRecord(DateTime Timestamp, double Value, string Unit);
public record ArchiveStats(int Count, double? Min, double? Max, double? Average);
public record ArchiveSummary(string Mac, int Count, int Height, DateTime? First, DateTime? Last);

public record ArchiveQueryResult(
    string Mac, DateTime From, DateTime To, int TotalInRange, int Returned,
    int TreeSize, int TreeHeight, int NodesVisited, ArchiveStats Stats, List<TelemetryRecord> Records);

public record TreeComparison(
    string Mac, int Readings, int AvlHeight, int BstHeight, int WindowSize,
    int AvlVisited, int BstVisited, int LinearVisited, bool SameResults);

public record BenchmarkRow(
    int Size, int AvlHeight, int? BstHeight, int WindowSize, int AvlVisited, int? BstVisited,
    int LinearVisited, double AvlMicroseconds, double LinearMicroseconds);

// Long-term telemetry history. Every sensor gets its own AVL tree keyed by timestamp, so "give me the
// readings between 14:00 and 16:00" walks the tree to the two boundaries instead of scanning every reading.
public class TelemetryArchive
{
    private const int ComparisonCap = 10_000;

    private readonly Dictionary<string, AvlTree<DateTime, TelemetryRecord>> _trees = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _sync = new();

    private static DateTime ToUtc(DateTime t) =>
        t.Kind == DateTimeKind.Local ? t.ToUniversalTime() : DateTime.SpecifyKind(t, DateTimeKind.Utc);

    public void Add(string mac, DateTime timestamp, double value, string unit)
    {
        var ts = ToUtc(timestamp);
        lock (_sync)
        {
            if (!_trees.TryGetValue(mac, out var tree))
            {
                tree = new AvlTree<DateTime, TelemetryRecord>();
                _trees[mac] = tree;
            }

            // Two readings can share a timestamp; nudge by one tick so every key stays unique.
            while (!tree.TryInsert(ts, new TelemetryRecord(ts, value, unit))) ts = ts.AddTicks(1);
        }
    }

    public void Clear(string mac)
    {
        lock (_sync)
        {
            _trees.Remove(mac);
        }
    }

    public int Count(string mac)
    {
        lock (_sync)
        {
            return _trees.TryGetValue(mac, out var tree) ? tree.Count : 0;
        }
    }

    public int TotalRecords()
    {
        lock (_sync)
        {
            return _trees.Values.Sum(t => t.Count);
        }
    }

    public ArchiveSummary Summary(string mac)
    {
        lock (_sync)
        {
            if (!_trees.TryGetValue(mac, out var tree) || tree.Count == 0)
                return new ArchiveSummary(mac, 0, 0, null, null);

            tree.TryGetFirst(out var first, out _);
            tree.TryGetLast(out var last, out _);
            return new ArchiveSummary(mac, tree.Count, tree.Height, first, last);
        }
    }

    // The newest `count` readings, oldest first. Walks only the right edge of the tree: O(log n + count).
    public List<TelemetryRecord> Latest(string mac, int count)
    {
        lock (_sync)
        {
            if (!_trees.TryGetValue(mac, out var tree)) return new List<TelemetryRecord>();
            return tree.Latest(Math.Max(0, count)).Items.Select(kv => kv.Value).ToList();
        }
    }

    // Readings between two instants. Statistics cover every match; the returned list is thinned evenly
    // to at most `limit` points so a day of data does not become a huge response.
    public ArchiveQueryResult Query(string mac, DateTime from, DateTime to, int limit)
    {
        from = ToUtc(from);
        to = ToUtc(to);
        limit = Math.Clamp(limit, 1, 5000);

        lock (_sync)
        {
            if (!_trees.TryGetValue(mac, out var tree) || tree.Count == 0)
                return new ArchiveQueryResult(mac, from, to, 0, 0, 0, 0, 0, new ArchiveStats(0, null, null, null), new List<TelemetryRecord>());

            var range = tree.RangeQuery(from, to);
            var all = range.Items.Select(kv => kv.Value).ToList();

            var stats = all.Count == 0
                ? new ArchiveStats(0, null, null, null)
                : new ArchiveStats(all.Count, all.Min(r => r.Value), all.Max(r => r.Value), all.Average(r => r.Value));

            return new ArchiveQueryResult(mac, from, to, all.Count, Math.Min(all.Count, limit),
                tree.Count, tree.Height, range.NodesVisited, stats, Thin(all, limit));
        }
    }

    private static List<TelemetryRecord> Thin(List<TelemetryRecord> all, int limit)
    {
        if (all.Count <= limit) return all;

        var step = (double)all.Count / limit;
        var thinned = new List<TelemetryRecord>(limit);
        for (var i = 0; i < limit; i++) thinned.Add(all[(int)(i * step)]);
        thinned[^1] = all[^1]; // always keep the newest reading
        return thinned;
    }

    // Builds an AVL tree and a plain BST from the same (up to 10,000 newest) readings, asks both for the
    // most recent tenth of the time span, and compares height and nodes visited against a linear scan.
    public TreeComparison? Compare(string mac)
    {
        List<KeyValuePair<DateTime, TelemetryRecord>> recent;
        lock (_sync)
        {
            if (!_trees.TryGetValue(mac, out var source) || source.Count < 10) return null;
            recent = source.Latest(ComparisonCap).Items;
        }

        var avl = new AvlTree<DateTime, TelemetryRecord>();
        var bst = new BinarySearchTree<DateTime, TelemetryRecord>();
        foreach (var kv in recent) // chronological order: exactly how live telemetry arrives
        {
            avl.TryInsert(kv.Key, kv.Value);
            bst.TryInsert(kv.Key, kv.Value);
        }

        var from = recent[(int)(recent.Count * 0.9)].Key;
        var to = recent[^1].Key;
        var a = avl.RangeQuery(from, to);
        var b = bst.RangeQuery(from, to);
        var same = a.Items.Select(i => i.Key).SequenceEqual(b.Items.Select(i => i.Key));

        return new TreeComparison(mac, recent.Count, avl.Height, bst.Height(), a.Items.Count,
            a.NodesVisited, b.NodesVisited, recent.Count, same);
    }

    // Reproducible scaling evidence on synthetic data: for each size, an AVL range query over a 1% window
    // against a linear scan of a list. Visited counts are exact; timings depend on the machine.
    public static List<BenchmarkRow> Benchmark(IEnumerable<int> sizes)
    {
        var rows = new List<BenchmarkRow>();
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        foreach (var size in sizes)
        {
            var avl = new AvlTree<DateTime, TelemetryRecord>();
            var list = new List<TelemetryRecord>(size);
            for (var i = 0; i < size; i++)
            {
                var ts = start.AddSeconds(i);
                var record = new TelemetryRecord(ts, i, "u");
                avl.TryInsert(ts, record);
                list.Add(record);
            }

            var windowSize = Math.Max(1, size / 100);
            var from = start.AddSeconds(size / 2);
            var to = from.AddSeconds(windowSize - 1);

            var avlResult = avl.RangeQuery(from, to);
            var avlMicros = Time(() => avl.RangeQuery(from, to), 200);
            var linearMicros = Time(() => { var n = 0; foreach (var r in list) if (r.Timestamp >= from && r.Timestamp <= to) n++; return n; }, 20);

            int? bstHeight = null, bstVisited = null;
            if (size <= 20_000)
            {
                var bst = new BinarySearchTree<DateTime, TelemetryRecord>();
                foreach (var r in list) bst.TryInsert(r.Timestamp, r);
                bstHeight = bst.Height();
                bstVisited = bst.RangeQuery(from, to).NodesVisited;
            }

            rows.Add(new BenchmarkRow(size, avl.Height, bstHeight, windowSize, avlResult.NodesVisited, bstVisited,
                size, Math.Round(avlMicros, 1), Math.Round(linearMicros, 1)));
        }
        return rows;
    }

    private static double Time<T>(Func<T> action, int repeats)
    {
        action(); // warm up
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < repeats; i++) action();
        watch.Stop();
        return watch.Elapsed.TotalMilliseconds * 1000.0 / repeats;
    }
}
