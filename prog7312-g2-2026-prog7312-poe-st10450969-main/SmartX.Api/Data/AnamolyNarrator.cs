using SmartX.Api.Models;

namespace SmartX.Api.Data;

public static class AnomalyNarrator
{
    private static readonly TimeSpan SilenceThreshold = TimeSpan.FromSeconds(15);
    private const double SpikeThresholdStdDevs = 3.0;
    private const int MinBaselineReadings = 5;

    public class NarrationResult
    {
        public string State { get; set; } = "withinRange";
        public string Narration { get; set; } = "";
        public double Mean { get; set; }
        public double StdDev { get; set; }
        public double LastValue { get; set; }
        public double DeviationInStdDevs { get; set; }
        public List<double> RecentReadings { get; set; } = new();
    }

    // The caller must hold state.Sync.
    public static NarrationResult Narrate(SensorRecord sensor, ZoneTree zones, TelemetryState state)
    {
        var mac = sensor.MacAddress;
        var lastSeen = state.LastSeen.TryGetValue(mac, out var seen) ? seen : DateTime.MinValue;
        var elapsed = DateTime.UtcNow - lastSeen;

        // ---- Silence: the state a chart cannot show ----
        if (lastSeen == DateTime.MinValue || elapsed > SilenceThreshold)
        {
            var (peers, scope) = FindPeers(sensor, zones);

            var activePeers = peers.Count(p =>
                state.LastSeen.TryGetValue(p, out var peerSeen) && (DateTime.UtcNow - peerSeen) <= SilenceThreshold);

            var zoneNote = peers.Count == 0
                ? "No other sensors are registered in this zone to compare against."
                : activePeers > 0
                    ? $"{activePeers} of {peers.Count} other {(peers.Count == 1 ? "sensor" : "sensors")} in the same {scope} {(activePeers == 1 ? "is" : "are")} still reporting, suggesting a device-level fault."
                    : peers.Count == 1
                        ? $"The one other sensor in the same {scope} has not reported recently either, suggesting a {scope}-level or network fault."
                        : $"None of the {peers.Count} other sensors in the same {scope} have reported recently either, suggesting a {scope}-level or network fault.";

            var lastSeenText = lastSeen == DateTime.MinValue
                ? "has not sent a reading yet"
                : $"has missed its expected publish window, last seen {lastSeen:HH:mm:ss} UTC ({elapsed.TotalSeconds:F0} seconds ago)";

            state.LastAnomalyState[mac] = "silence";
            return new NarrationResult
            {
                State = "silence",
                Narration = $"{mac} at {sensor.Location} {lastSeenText}. {zoneNote}",
            };
        }

        // ---- Numeric states: within range, spike, return to range ----
        state.Readings.TryGetValue(mac, out var window);

        // The newest reading is judged against the ones BEFORE it. Counting it in its own baseline
        // would pull the mean towards it and hide spikes.
        if (window is null || window.Count - 1 < MinBaselineReadings)
        {
            var have = window?.Count ?? 0;
            state.LastAnomalyState[mac] = "withinRange";
            return new NarrationResult
            {
                State = "withinRange",
                Narration = $"{mac} is reporting; building a baseline ({have} of {MinBaselineReadings + 1} readings).",
                LastValue = window is null || window.Count == 0 ? 0 : window.Latest,
                RecentReadings = window?.ToList() ?? new List<double>(),
            };
        }

        var baseline = window.Take(window.Count - 1).ToList();
        var mean = baseline.Average();
        var variance = baseline.Sum(v => Math.Pow(v - mean, 2)) / baseline.Count;
        // Floor the spread at 1% of the mean so a perfectly steady sensor can still show a jump.
        var stdDev = Math.Max(Math.Sqrt(variance), Math.Abs(mean) * 0.01 + 0.0001);
        var last = window.Latest;
        var deviation = (last - mean) / stdDev;
        var previousState = state.LastAnomalyState.TryGetValue(mac, out var prev) ? prev : "withinRange";

        string resultState;
        string narration;

        if (Math.Abs(deviation) >= SpikeThresholdStdDevs)
        {
            resultState = "spike";
            var direction = deviation > 0 ? "above" : "below";
            narration = $"{mac} at {sensor.Location} read {last:F1} at {lastSeen:HH:mm:ss} UTC, {Math.Abs(deviation):F1} standard deviations {direction} its recent mean of {mean:F1}.";
        }
        else if (previousState == "spike")
        {
            resultState = "returnToRange";
            narration = $"{mac} has returned to its normal range; latest reading {last:F1} is within {Math.Abs(deviation):F1} standard deviations of its mean of {mean:F1}.";
        }
        else
        {
            resultState = "withinRange";
            narration = $"{mac} is reporting normally; latest reading {last:F1}, mean {mean:F1}.";
        }

        state.LastAnomalyState[mac] = resultState;
        return new NarrationResult
        {
            State = resultState,
            Narration = narration,
            Mean = mean,
            StdDev = stdDev,
            LastValue = last,
            DeviationInStdDevs = deviation,
            RecentReadings = window.TakeLast(10).ToList(),
        };
    }

    // Peers come from the zone tree: first the sensors in the same sub-zone, then the parent zone.
    private static (List<string> Peers, string Scope) FindPeers(SensorRecord sensor, ZoneTree zones)
    {
        var mac = sensor.MacAddress;

        var peers = zones.GetSensorsUnder(sensor.Location)
            .Where(m => !m.Equals(mac, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var ownScope = ZoneTree.Depth(sensor.Location) > 1 ? "sub-zone" : "zone";
        if (peers.Count > 0) return (peers, ownScope);

        var parent = ZoneTree.ParentPath(sensor.Location);
        if (parent.Length == 0) return (peers, ownScope);

        peers = zones.GetSensorsUnder(parent)
            .Where(m => !m.Equals(mac, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return (peers, "parent zone");
    }
}