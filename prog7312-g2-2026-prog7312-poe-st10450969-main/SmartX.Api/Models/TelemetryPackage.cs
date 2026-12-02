namespace SmartX.Api.Models;

public class TelemetryPacket<T>
{
    public string SensorMac { get; set; } = "";
    public T Value { get; set; } = default!;
    public string Unit { get; set; } = "";
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;

    public override string ToString() => $"[{Timestamp:HH:mm:ss}] {SensorMac}: {Value} {Unit}".TrimEnd();
}