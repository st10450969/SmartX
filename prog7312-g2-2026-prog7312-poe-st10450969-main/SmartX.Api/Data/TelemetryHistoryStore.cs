namespace SmartX.Api.Data;

public class TelemetryHistoryStore
{
    private readonly object _sync = new();

    // Jagged array: one row per sensor, each row its own length. It grows as more sensors register.
    private double[][] _batches = new double[8][];

    public void AddBatch(int sensorIndex, double[] readings)
    {
        if (sensorIndex < 0) throw new ArgumentOutOfRangeException(nameof(sensorIndex));
        lock (_sync)
        {
            if (sensorIndex >= _batches.Length)
                Array.Resize(ref _batches, Math.Max(sensorIndex + 1, _batches.Length * 2));
            _batches[sensorIndex] = readings;
        }
    }

    public double[]? GetBatch(int sensorIndex)
    {
        lock (_sync)
        {
            return sensorIndex >= 0 && sensorIndex < _batches.Length ? _batches[sensorIndex] : null;
        }
    }
}