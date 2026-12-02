namespace SmartX.Api.Data;

public record FaultEvent(DateTime At, string Mac, string Event, string Detail);

public enum FaultOutcome { New, Changed, Duplicate }

// The complete life of a fault, using sets so a device can never be listed twice:
//   Raised -> (Acknowledged by an operator) -> Resolved when the device reports normally again.
// A flood of critical packets from one device creates ONE fault; the rest are counted as suppressed duplicates.
public class FaultTracker
{
    private const int MaxTimeline = 200;

    private readonly object _sync = new();
    private readonly HashSet<string> _active = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _acknowledged = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _kind = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _raisedAt = new(StringComparer.OrdinalIgnoreCase);

    // Every lifecycle event, kept in time order (newest at the end).
    private readonly SortedDictionary<DateTime, FaultEvent> _timeline = new();

    public int Raised { get; private set; }
    public int Resolved { get; private set; }
    public int DuplicatesSuppressed { get; private set; }

    public FaultOutcome Raise(string mac, string kind, string detail)
    {
        lock (_sync)
        {
            if (_active.Contains(mac))
            {
                if (_kind[mac] == kind)
                {
                    DuplicatesSuppressed++; // same fault, already tracked
                    return FaultOutcome.Duplicate;
                }

                var previous = _kind[mac];
                _kind[mac] = kind;
                Log(mac, "Changed", $"{previous} to {kind}. {detail}");
                return FaultOutcome.Changed;
            }

            _active.Add(mac);
            _kind[mac] = kind;
            _raisedAt[mac] = DateTime.UtcNow;
            Raised++;
            Log(mac, "Raised", $"{kind}. {detail}");
            return FaultOutcome.New;
        }
    }

    public bool Acknowledge(string mac)
    {
        lock (_sync)
        {
            if (!_active.Contains(mac) || !_acknowledged.Add(mac)) return false;
            Log(mac, "Acknowledged", "An operator has taken ownership of this fault.");
            return true;
        }
    }

    public bool Resolve(string mac)
    {
        lock (_sync)
        {
            if (!_active.Remove(mac)) return false;

            var lasted = DateTime.UtcNow - _raisedAt[mac];
            _acknowledged.Remove(mac);
            _kind.Remove(mac);
            _raisedAt.Remove(mac);
            Resolved++;
            Log(mac, "Resolved", $"Reporting normally again after {lasted.TotalSeconds:F0} s.");
            return true;
        }
    }

    public bool IsActive(string mac)
    {
        lock (_sync)
        {
            return _active.Contains(mac);
        }
    }

    public List<string> ActiveMacs()
    {
        lock (_sync)
        {
            return _active.OrderBy(m => m, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    public List<string> AcknowledgedMacs()
    {
        lock (_sync)
        {
            return _acknowledged.OrderBy(m => m, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    public List<object> Details()
    {
        lock (_sync)
        {
            return _active.OrderBy(m => m, StringComparer.OrdinalIgnoreCase)
                .Select(m => (object)new
                {
                    mac = m,
                    kind = _kind[m],
                    raisedAt = _raisedAt[m],
                    acknowledged = _acknowledged.Contains(m),
                })
                .ToList();
        }
    }

    // Newest first.
    public List<FaultEvent> Timeline(int count)
    {
        lock (_sync)
        {
            return _timeline.Values.Reverse().Take(Math.Max(0, count)).ToList();
        }
    }

    private void Log(string mac, string eventName, string detail)
    {
        var at = DateTime.UtcNow;
        while (_timeline.ContainsKey(at)) at = at.AddTicks(1);
        _timeline[at] = new FaultEvent(at, mac, eventName, detail);

        while (_timeline.Count > MaxTimeline) _timeline.Remove(_timeline.Keys.First());
    }
}
