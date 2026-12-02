using SmartX.Api.Models;

namespace SmartX.Api.Data;

public record IngestResult(string Packet, string Total, string? Delta, bool? Increased, int HistoryCount);
public record IngestOutcome(IngestResult? Result, string? Error, bool NotFound);

// Single path every telemetry payload goes through, whatever its type.
public class TelemetryIngestor
{
    private const int MaxUnitLength = 12;

    private readonly SensorStore _sensors;
    private readonly TelemetryState _state;
    private readonly TelemetryHistoryStore _history;
    private readonly TelemetryArchive _archive;

    public TelemetryIngestor(SensorStore sensors, TelemetryState state, TelemetryHistoryStore history, TelemetryArchive archive)
    {
        _sensors = sensors;
        _state = state;
        _history = history;
        _archive = archive;
    }

    // T can be double, int or bool. The caller says how to read a T as a number, so the value
    // stays a plain value type end to end (no boxing).
    public IngestOutcome Ingest<T>(TelemetryPacket<T> packet, string? unit, Func<T, double> toNumber)
    {
        var number = toNumber(packet.Value);
        if (double.IsNaN(number) || double.IsInfinity(number))
            return new IngestOutcome(null, "Value must be a finite number.", false);

        unit = unit?.Trim() ?? "";
        if (unit.Length == 0 || unit.Length > MaxUnitLength)
            return new IngestOutcome(null, $"Unit is required (maximum {MaxUnitLength} characters).", false);

        SensorRecord? sensor;
        lock (_sensors.Sensors)
        {
            sensor = _sensors.Sensors.FirstOrDefault(s =>
                s.MacAddress.Equals(packet.SensorMac, StringComparison.OrdinalIgnoreCase));
        }
        if (sensor is null) return new IngestOutcome(null, "Sensor is not registered.", true);

        var mac = sensor.MacAddress;
        var reading = new SensorReading(number, unit);

        lock (_state.Sync)
        {
            var hasPrevious = _state.Latest.TryGetValue(mac, out var previous);
            if (hasPrevious && previous.Unit != unit)
                return new IngestOutcome(null, $"Unit mismatch: this sensor reports in {previous.Unit}, not {unit}.", false);

            var index = _state.GetOrAssignIndex(mac);
            if (!_state.Readings.TryGetValue(mac, out var window))
            {
                window = new RingBuffer<double>(TelemetryState.WindowSize);
                _state.Readings[mac] = window;
            }
            window.Add(number);
            _history.AddBatch(index, window.ToArray()); // jagged array row for this sensor
            _state.LastSeen[mac] = DateTime.UtcNow;

            // The long-term AVL archive receives every accepted reading too.
            _archive.Add(mac, DateTime.UtcNow, number, unit);

            // Overloaded + aggregates the readings, - gives the change, > says which way it moved.
            _state.Totals[mac] = _state.Totals.TryGetValue(mac, out var total) ? total + reading : reading;

            string? delta = null;
            bool? increased = null;
            if (hasPrevious)
            {
                var change = reading - previous;
                delta = (change.Value >= 0 ? "+" : "") + change;
                increased = reading > previous;
            }
            _state.Latest[mac] = reading;

            return new IngestOutcome(
                new IngestResult(packet.ToString(), _state.Totals[mac].ToString(), delta, increased, window.Count),
                null,
                false);
        }
    }
}
