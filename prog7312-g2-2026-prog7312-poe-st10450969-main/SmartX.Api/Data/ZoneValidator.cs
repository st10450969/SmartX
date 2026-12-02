namespace SmartX.Api.Data;

public class DeploymentZone
{
    public string Name { get; set; } = "";
    public DeploymentZone? Parent { get; set; }
}

public static class ZoneValidator
{
    public static bool IsValidZonePath(DeploymentZone? zone, int depth = 0)
    {
        if (depth > 10) return false;
        if (zone == null) return true;
        if (string.IsNullOrWhiteSpace(zone.Name)) return false;

        return IsValidZonePath(zone.Parent, depth + 1);
    }
}