using SmartX.Api.Data;

namespace SmartX.Api.Models;

public record TelemetryIngest(string Mac, double Value, string Unit);

public record CommandRequest(string Mac, string Action);

public record ApplySuggestionRequest(string Id, string Target, string? Action);

public record DismissSuggestionRequest(string Id);

public class QueuedPacket
{
    public string Mac { get; init; } = "";
    public double Value { get; init; }
    public string Unit { get; init; } = "";
    public DateTime ReceivedAt { get; init; } = DateTime.UtcNow;
    public DateTime EnqueuedAt { get; init; } = DateTime.UtcNow; // used to measure how long it waited in its lane
    public double Deviation { get; init; } // std devs from the device's rolling mean on arrival
}

public class DeviceState
{
    public string Mac { get; init; } = "";
    public string Location { get; set; } = "";
    public string Category { get; set; } = "";
    public double LastValue { get; set; }
    public string Unit { get; set; } = "";
    public double Deviation { get; set; }
    public int CriticalStreak { get; set; }  // consecutive critical readings, used to tell a spike from a new normal level
    public DateTime LastSeen { get; set; } = DateTime.MinValue;
    public string AlertState { get; set; } = "NoData"; // NoData | Normal | Critical | Disconnected
    public string RelayState { get; set; } = "OFF";
    public RingBuffer<double> Window { get; } = new(20);
}

public class CommandRecord
{
    public int Id { get; init; }
    public string Mac { get; init; } = "";
    public string Action { get; init; } = "";        // ON | OFF
    public string PreviousState { get; init; } = "";
    public DateTime IssuedAt { get; init; } = DateTime.UtcNow;
}

public class UserAction
{
    public string Kind { get; init; } = "";   // search | command
    public string Target { get; init; } = ""; // search term or MAC
    public string? Action { get; init; }      // ON | OFF for commands
    public DateTime At { get; init; } = DateTime.UtcNow;
}

public class Suggestion
{
    public string Id { get; init; } = "";
    public string Type { get; init; } = "";   // "Suggested Action" | "Automated Insight"
    public string Text { get; init; } = "";
    public string? Target { get; init; }
    public string? Action { get; init; }      // ON | OFF when the suggestion can be executed in one click
    public string Reason { get; init; } = ""; // which pattern produced it
    public double Confidence { get; init; }
}
