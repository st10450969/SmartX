namespace SmartX.Api.Data;

// Mock network and telemetry used to demonstrate the structures under load, as the brief allows.
// Everything is deterministic, so the demo network is the same every time.
public static class MeshSeeder
{
    public record DemoSensor(string Mac, string Location, string Category);

    public static readonly DemoSensor[] Sensors =
    {
        new("AA:BB:CC:00:10:01", "Facility A/Zone 1/Sub-Zone A", "Environmental"),
        new("AA:BB:CC:00:10:02", "Facility A/Zone 1/Sub-Zone A", "Environmental"),
        new("AA:BB:CC:00:10:03", "Facility A/Zone 1/Sub-Zone B", "Power Consumption"),
        new("AA:BB:CC:00:10:04", "Facility A/Zone 1/Sub-Zone B", "Actuator"),
        new("AA:BB:CC:00:10:05", "Facility A/Zone 2/Sub-Zone A", "Environmental"),
        new("AA:BB:CC:00:10:06", "Facility A/Zone 2/Sub-Zone A", "Power Consumption"),
        new("AA:BB:CC:00:10:07", "Facility A/Zone 2/Sub-Zone B", "Actuator"),
        new("AA:BB:CC:00:10:08", "Facility B/Zone 1/Sub-Zone A", "Environmental"),
        new("AA:BB:CC:00:10:09", "Facility B/Zone 1/Sub-Zone A", "Environmental"),
        new("AA:BB:CC:00:10:0A", "Facility B/Zone 1/Sub-Zone B", "Power Consumption"),
        new("AA:BB:CC:00:10:0B", "Facility B/Zone 2/Sub-Zone A", "Actuator"),
        new("AA:BB:CC:00:10:0C", "Facility B/Zone 2/Sub-Zone A", "Environmental"),
    };

    private const string P = "AA:BB:CC:00:10:";

    // A link's cost is its relative power draw (1 = very cheap, 9 = a weak, power-hungry link).
    // There are plenty of loops, so the minimum spanning tree drops the expensive redundant links, and the
    // single link to sensor 0C makes 0B a point of failure.
    public static readonly (string A, string B, double Cost)[] Links =
    {
        (MeshGraph.Gateway, P + "01", 2), (MeshGraph.Gateway, P + "03", 4), (MeshGraph.Gateway, P + "05", 6),
        (P + "01", P + "02", 1), (P + "01", P + "03", 3), (P + "02", P + "03", 2), (P + "02", P + "04", 5),
        (P + "03", P + "04", 1), (P + "03", P + "06", 4), (P + "04", P + "07", 3),
        (P + "05", P + "06", 2), (P + "05", P + "08", 7), (P + "06", P + "07", 3), (P + "06", P + "09", 5),
        (P + "07", P + "0A", 4), (P + "08", P + "09", 1), (P + "08", P + "0B", 3), (P + "09", P + "0A", 2),
        (P + "0A", P + "0B", 5), (P + "0B", P + "0C", 1),
    };

    // One reading per minute ending at `end`: a daily rhythm, a little noise, and a periodic spike.
    public static IEnumerable<TelemetryRecord> GenerateReadings(DemoSensor sensor, int index, int count, DateTime end)
    {
        var rng = new Random(9000 + index);
        var state = 0.0;

        for (var i = 0; i < count; i++)
        {
            var at = end.AddMinutes(-(count - 1 - i));
            var minuteOfDay = at.Hour * 60 + at.Minute;
            var daily = Math.Sin(2 * Math.PI * minuteOfDay / 1440.0);
            var noise = rng.NextDouble() - 0.5;

            double value;
            string unit;
            switch (sensor.Category)
            {
                case "Environmental":
                    unit = "°C";
                    value = 22 + 4 * daily + noise * 0.8 + (i % 360 == 359 ? 9 : 0);
                    break;
                case "Power Consumption":
                    unit = "W";
                    value = (1200 + 300 * daily + noise * 80) * (i % 420 == 419 ? 2 : 1);
                    break;
                default:
                    unit = "state";
                    if (rng.NextDouble() < 0.01) state = 1 - state;
                    value = state;
                    break;
            }
            yield return new TelemetryRecord(at, Math.Round(value, 2), unit);
        }
    }
}
