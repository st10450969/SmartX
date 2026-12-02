using SmartX.Api.Models;

namespace SmartX.Api.Data;

public class SensorStore
{
    public List<SensorRecord> Sensors { get; } = new();
}