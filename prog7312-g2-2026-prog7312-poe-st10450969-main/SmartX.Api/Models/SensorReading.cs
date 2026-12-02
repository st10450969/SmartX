namespace SmartX.Api.Models;

public readonly struct SensorReading
{
    public double Value { get; }
    public string Unit { get; }

    public SensorReading(double value, string unit)
    {
        Value = value;
        Unit = unit;
    }

    // Aggregate two readings, e.g. Meter3 = Meter1 + Meter2
    public static SensorReading operator +(SensorReading a, SensorReading b)
    {
        RequireSameUnit(a, b);
        return new SensorReading(a.Value + b.Value, a.Unit);
    }

    // Delta between two readings, e.g. change = latest - previous
    public static SensorReading operator -(SensorReading a, SensorReading b)
    {
        RequireSameUnit(a, b);
        return new SensorReading(a.Value - b.Value, a.Unit);
    }

    public static bool operator >(SensorReading a, SensorReading b)
    {
        RequireSameUnit(a, b);
        return a.Value > b.Value;
    }

    public static bool operator <(SensorReading a, SensorReading b)
    {
        RequireSameUnit(a, b);
        return a.Value < b.Value;
    }

    public static bool operator >=(SensorReading a, SensorReading b) => !(a < b);
    public static bool operator <=(SensorReading a, SensorReading b) => !(a > b);

    private static void RequireSameUnit(SensorReading a, SensorReading b)
    {
        if (a.Unit != b.Unit)
            throw new InvalidOperationException($"Cannot combine readings in {a.Unit} and {b.Unit}.");
    }

    public override string ToString() => $"{Value:0.##} {Unit}";
}