namespace SmartX.Api.Models;

public record MeshNodeDto(string Id, string Label, string? Location, string? Category, string Status, int? Hops, bool IsCutVertex, bool IsGateway);
public record MeshLinkDto(string A, string B, double Cost, bool Active, bool InMst);
public record MeshEdgeDto(string A, string B, double Cost);
public record MstDto(string Algorithm, double TotalCost, List<MeshEdgeDto> Edges);
public record SubnetDto(int Size, bool HasGateway, List<string> Members);

public record MeshSummaryDto(
    int Online, int Offline, int Unreachable, List<SubnetDto> Subnets, List<string> CutVertices,
    double NetworkCost, double MstCost, double SavingPercent);

public record MeshSnapshotDto(List<MeshNodeDto> Nodes, List<MeshLinkDto> Links, MstDto Mst, MeshSummaryDto Summary);

public record RouteDto(List<string> Path, double Cost, int Hops);
public record NextHopDto(string Node, double LinkCost, double CostToGateway, double Total);
public record RecoveryHintDto(string Node, double CostIfRestored);

public record MeshRouteDto(
    string Id, string Status, int? Hops, RouteDto? MstRoute, RouteDto? ShortestRoute, RouteDto? BaselineRoute,
    bool Rerouted, List<string> DownOnBaselineRoute, List<NextHopDto> NextHops, List<RecoveryHintDto> RecoveryHints,
    string Message);

public record LinkRequest(string A, string B, double Cost);
public record StatusRequest(bool Online);
public record SeedResult(int Sensors, int Links, int ReadingsPerSensor, int TotalReadings);
