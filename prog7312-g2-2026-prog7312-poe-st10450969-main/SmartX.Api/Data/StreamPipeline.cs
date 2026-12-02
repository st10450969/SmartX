using SmartX.Api.Models;

namespace SmartX.Api.Data;

public class StreamPipeline
{
    private const double CriticalDeviation = 3.0;
    private const double WatchDeviation = 2.0;
    private const int MinSamplesForBaseline = 5;
    private const int RegimeChangeStreak = 10; // this many critical readings in a row = the device has a new normal level
    private static readonly TimeSpan SilenceThreshold = TimeSpan.FromSeconds(15);

    // How long packets waited in their lane before being processed.
    private sealed class LaneStats
    {
        public int Processed;
        public double TotalMs;
        public double MaxMs;

        public void Add(double ms)
        {
            Processed++;
            TotalMs += ms;
            if (ms > MaxMs) MaxMs = ms;
        }

        public object Describe() => new
        {
            processed = Processed,
            averageWaitMs = Processed == 0 ? 0 : Math.Round(TotalMs / Processed, 1),
            maxWaitMs = Math.Round(MaxMs, 1),
        };
    }

    private readonly object _sync = new();
    private readonly SensorStore _sensors;
    private readonly TelemetryArchive _archive;
    private readonly FaultTracker _faults = new();

    // Wakes the background worker the moment a critical packet arrives, so it never waits for the next timer tick.
    private readonly SemaphoreSlim _criticalSignal = new(0);

    // Standard FIFO stream, plus a priority lane that critical alerts jump into
    private readonly Queue<QueuedPacket> _standardQueue = new();
    private readonly PriorityQueue<QueuedPacket, double> _criticalQueue = new();
    private readonly LaneStats _standardStats = new();
    private readonly LaneStats _criticalStats = new();

    // O(1) lookup of live devices by MAC address
    private readonly Dictionary<string, DeviceState> _devices = new(StringComparer.OrdinalIgnoreCase);

    // Manual overrides: the stack is the undo history, the redo stack holds what was undone
    private readonly Stack<CommandRecord> _commands = new();
    private readonly Stack<CommandRecord> _redo = new();
    private int _nextCommandId = 1;

    // Raised (outside the lock) whenever a device enters a fault: mac, time, kind.
    public event Action<string, DateTime, string>? AlertRaised;

    public StreamPipeline(SensorStore sensors, TelemetryArchive archive)
    {
        _sensors = sensors;
        _archive = archive;
    }

    public bool IsRegistered(string mac) =>
        _sensors.Sensors.ToList().Any(s => s.MacAddress.Equals(mac, StringComparison.OrdinalIgnoreCase));

    // Waits until a critical packet arrives or the timeout passes, whichever comes first.
    public Task<bool> WaitForWorkAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        _criticalSignal.WaitAsync(timeout, cancellationToken);

    // ---------- Ingestion ----------

    // Returns the lane the packet was routed to: "critical" or "standard".
    public string Enqueue(TelemetryIngest ingest)
    {
        lock (_sync)
        {
            var device = GetOrCreateDevice(ingest.Mac);
            var deviation = Deviation(device, ingest.Value);
            var packet = new QueuedPacket
            {
                Mac = ingest.Mac,
                Value = ingest.Value,
                Unit = ingest.Unit,
                Deviation = deviation,
            };

            if (Math.Abs(deviation) >= CriticalDeviation)
            {
                // PriorityQueue dequeues the LOWEST priority value first, so negate the deviation:
                // the most extreme spike is processed first.
                _criticalQueue.Enqueue(packet, -Math.Abs(deviation));
                if (_criticalSignal.CurrentCount == 0) _criticalSignal.Release();
                return "critical";
            }

            _standardQueue.Enqueue(packet);
            return "standard";
        }
    }

    // Called by the background worker: critical lane first, then a batch of standard packets.
    public int Drain(int maxStandard = 50)
    {
        var raised = new List<(string Mac, DateTime At, string Kind)>();
        int processed;

        lock (_sync)
        {
            processed = 0;

            while (_criticalQueue.TryDequeue(out var critical, out _))
            {
                Apply(critical, isCritical: true, raised);
                processed++;
            }

            for (var i = 0; i < maxStandard && _standardQueue.Count > 0; i++)
            {
                Apply(_standardQueue.Dequeue(), isCritical: false, raised);
                processed++;
            }

            SweepForSilence(raised);
        }

        // Listeners (the suggestion engine) are told after the lock is released, so they can never deadlock with it.
        foreach (var alert in raised) AlertRaised?.Invoke(alert.Mac, alert.At, alert.Kind);
        return processed;
    }

    private void Apply(QueuedPacket packet, bool isCritical, List<(string Mac, DateTime At, string Kind)> raised)
    {
        (isCritical ? _criticalStats : _standardStats).Add((DateTime.UtcNow - packet.EnqueuedAt).TotalMilliseconds);

        var device = GetOrCreateDevice(packet.Mac);

        // Critical readings stay OUT of the baseline, so a fault cannot make itself look normal. If the device keeps
        // reporting the new level for RegimeChangeStreak readings in a row, it is accepted as the new normal.
        device.CriticalStreak = isCritical ? device.CriticalStreak + 1 : 0;
        if (!isCritical || device.CriticalStreak >= RegimeChangeStreak) device.Window.Add(packet.Value);

        device.LastValue = packet.Value;
        device.Unit = packet.Unit;
        device.Deviation = packet.Deviation;
        device.LastSeen = packet.ReceivedAt;

        // The AVL archive keeps the full history; "latest N" and time-range queries are served from it.
        _archive.Add(packet.Mac, packet.ReceivedAt, packet.Value, packet.Unit);

        if (isCritical)
        {
            var wasCritical = device.AlertState == "Critical";
            device.AlertState = "Critical";

            // Raise returns Duplicate when the fault is already tracked, so a flood of critical packets is ONE fault.
            _faults.Raise(packet.Mac, "Critical", $"{packet.Value:F1} {packet.Unit}, {Math.Abs(packet.Deviation):F1} standard deviations from normal.");
            if (!wasCritical) raised.Add((packet.Mac, packet.ReceivedAt, "Critical"));
        }
        else
        {
            device.AlertState = "Normal";
            _faults.Resolve(packet.Mac); // a normal reading closes the fault
        }
    }

    private void SweepForSilence(List<(string Mac, DateTime At, string Kind)> raised)
    {
        var now = DateTime.UtcNow;
        foreach (var device in _devices.Values)
        {
            if (device.LastSeen == DateTime.MinValue) continue;
            if (now - device.LastSeen <= SilenceThreshold || device.AlertState == "Disconnected") continue;

            device.AlertState = "Disconnected";
            var outcome = _faults.Raise(device.Mac, "Disconnected", $"No packet for {(now - device.LastSeen).TotalSeconds:F0} seconds.");
            if (outcome == FaultOutcome.New) raised.Add((device.Mac, now, "Disconnected"));
        }
    }

    private static double Deviation(DeviceState device, double value)
    {
        if (device.Window.Count < MinSamplesForBaseline) return 0;
        var mean = device.Window.Average();
        var variance = device.Window.Sum(v => Math.Pow(v - mean, 2)) / device.Window.Count;
        // Floor the spread at 1% of the mean so a perfectly flat signal can still register a jump.
        var std = Math.Max(Math.Sqrt(variance), Math.Abs(mean) * 0.01 + 0.0001);
        return (value - mean) / std;
    }

    private DeviceState GetOrCreateDevice(string mac)
    {
        if (!_devices.TryGetValue(mac, out var device))
        {
            var registered = _sensors.Sensors.ToList()
                .FirstOrDefault(s => s.MacAddress.Equals(mac, StringComparison.OrdinalIgnoreCase));
            device = new DeviceState
            {
                Mac = mac,
                Location = registered?.Location ?? "Unregistered",
                Category = registered?.Category ?? "Unknown",
            };
            _devices[mac] = device;
        }
        return device;
    }

    // Makes sure every sensor registered in Part 1 appears as a device, even before its first packet.
    private void SyncRegistered()
    {
        foreach (var sensor in _sensors.Sensors.ToList())
            GetOrCreateDevice(sensor.MacAddress);
    }

    // ---------- Queries ----------

    public object Status()
    {
        lock (_sync)
        {
            SyncRegistered();
            return new
            {
                standardQueueDepth = _standardQueue.Count,
                criticalQueueDepth = _criticalQueue.Count,
                deviceCount = _devices.Count,
                activeFaults = _faults.ActiveMacs(),
                acknowledgedFaults = _faults.AcknowledgedMacs(),
                duplicatesSuppressed = _faults.DuplicatesSuppressed,
                faultsRaised = _faults.Raised,
                faultsResolved = _faults.Resolved,
                latency = new { critical = _criticalStats.Describe(), standard = _standardStats.Describe() },
                undoDepth = _commands.Count,
                redoDepth = _redo.Count,
            };
        }
    }

    public List<object> Search(string? text, string? category, string? state)
    {
        lock (_sync)
        {
            SyncRegistered();
            return _devices.Values
                .Where(d => string.IsNullOrWhiteSpace(category) ||
                            d.Category.Equals(category, StringComparison.OrdinalIgnoreCase))
                .Where(d => string.IsNullOrWhiteSpace(state) ||
                            d.AlertState.Equals(state, StringComparison.OrdinalIgnoreCase))
                .Where(d => string.IsNullOrWhiteSpace(text) ||
                            d.Mac.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                            d.Location.Contains(text, StringComparison.OrdinalIgnoreCase))
                .OrderBy(d => d.Mac)
                .Select(d => (object)new
                {
                    mac = d.Mac,
                    location = d.Location,
                    category = d.Category,
                    lastValue = d.LastValue,
                    unit = d.Unit,
                    lastSeen = d.LastSeen,
                    alertState = d.AlertState,
                    relayState = d.RelayState,
                })
                .ToList();
        }
    }

    // The newest `limit` readings for the timeline, read from the AVL archive in O(log n + limit).
    public List<object> History(string mac, int limit) =>
        _archive.Latest(mac, Math.Clamp(limit, 1, 500))
            .Select(r => (object)new { timestamp = r.Timestamp, value = r.Value })
            .ToList();

    public List<(string Mac, string Location, string State, double LastValue, string Unit)> ProblemDevices()
    {
        lock (_sync)
        {
            return _devices.Values
                .Where(d => d.AlertState is "Critical" or "Disconnected")
                .OrderBy(d => d.AlertState == "Critical" ? 0 : 1)
                .Select(d => (Mac: d.Mac, Location: d.Location, State: d.AlertState,
                              LastValue: d.LastValue, Unit: d.Unit))
                .ToList();
        }
    }

    // Devices drifting towards a fault: still normal, but already 2+ standard deviations from their own baseline.
    public List<(string Mac, string Location, double LastValue, string Unit, double Deviation)> WatchDevices()
    {
        lock (_sync)
        {
            return _devices.Values
                .Where(d => d.AlertState == "Normal" && Math.Abs(d.Deviation) >= WatchDeviation && Math.Abs(d.Deviation) < CriticalDeviation)
                .OrderByDescending(d => Math.Abs(d.Deviation))
                .Select(d => (Mac: d.Mac, Location: d.Location, LastValue: d.LastValue, Unit: d.Unit, Deviation: d.Deviation))
                .ToList();
        }
    }

    // ---------- Fault lifecycle ----------

    public bool AcknowledgeFault(string mac) => _faults.Acknowledge(mac);

    public object FaultsOverview() => new
    {
        active = _faults.Details(),
        suppressedDuplicates = _faults.DuplicatesSuppressed,
        raised = _faults.Raised,
        resolved = _faults.Resolved,
        timeline = _faults.Timeline(30).Select(e => new { at = e.At, mac = e.Mac, @event = e.Event, detail = e.Detail }).ToList(),
    };

    // ---------- Manual overrides ----------

    public CommandRecord? IssueCommand(string mac, string action)
    {
        lock (_sync)
        {
            SyncRegistered();
            if (!_devices.TryGetValue(mac, out var device)) return null;

            var record = new CommandRecord
            {
                Id = _nextCommandId++,
                Mac = device.Mac,
                Action = action,
                PreviousState = device.RelayState,
            };
            device.RelayState = action;
            _commands.Push(record);
            _redo.Clear(); // a new command ends the redo history, as in any editor
            return record;
        }
    }

    public CommandRecord? UndoLastCommand()
    {
        lock (_sync)
        {
            if (!_commands.TryPop(out var last)) return null;
            if (_devices.TryGetValue(last.Mac, out var device)) device.RelayState = last.PreviousState;
            _redo.Push(last);
            return last;
        }
    }

    public CommandRecord? RedoCommand()
    {
        lock (_sync)
        {
            if (!_redo.TryPop(out var command)) return null;
            if (_devices.TryGetValue(command.Mac, out var device)) device.RelayState = command.Action;
            _commands.Push(command);
            return command;
        }
    }

    // Stack enumerates top-first, so the newest command comes first.
    public List<CommandRecord> CommandHistory()
    {
        lock (_sync)
        {
            return _commands.ToList();
        }
    }
}
