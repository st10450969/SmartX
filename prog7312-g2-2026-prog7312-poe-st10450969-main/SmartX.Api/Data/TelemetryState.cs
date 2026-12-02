using SmartX.Api.Models;

namespace SmartX.Api.Data;

public class TelemetryState
{
    public const int WindowSize = 50;

    // Held by anything that reads or writes the dictionaries below.
    public object Sync { get; } = new();

    public Dictionary<string, int> SensorIndexes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, RingBuffer<double>> Readings { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, SensorReading> Totals { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, SensorReading> Latest { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, DateTime> LastSeen { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> LastAnomalyState { get; } = new(StringComparer.OrdinalIgnoreCase);

    private int _nextIndex;

    public int GetOrAssignIndex(string mac)
    {
        if (!SensorIndexes.TryGetValue(mac, out var index))
        {
            index = _nextIndex++;
            SensorIndexes[mac] = index;
        }
        return index;
    }
}