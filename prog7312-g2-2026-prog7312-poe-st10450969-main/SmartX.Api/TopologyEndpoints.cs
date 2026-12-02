using System.Globalization;
using SmartX.Api.Data;
using SmartX.Api.Models;

namespace SmartX.Api;

public static class TopologyEndpoints
{
    public static IServiceCollection AddTopologyServices(this IServiceCollection services)
    {
        services.AddSingleton<TelemetryArchive>();
        services.AddSingleton<MeshService>();
        return services;
    }

    private static string Algorithm(string? requested) =>
        string.Equals(requested, "kruskal", StringComparison.OrdinalIgnoreCase) ? "kruskal" : "prim";

    // Accepts ISO 8601 text such as 2026-11-12T14:00:00Z. Anything without a zone is read as UTC.
    private static bool TryParseInstant(string? text, out DateTime value) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out value);

    public static WebApplication MapTopologyEndpoints(this WebApplication app)
    {
        // ---------- The mesh: graph, routes, spanning tree, failures ----------
        var mesh = app.MapGroup("/api/mesh");

        // The whole network: nodes with status and hop count, links (marking spanning-tree links), and a summary.
        mesh.MapGet("", (string? algorithm, MeshService service) => Results.Ok(service.Snapshot(Algorithm(algorithm))));

        // How a packet from one node reaches the gateway, and what happens when nodes on that route fail.
        mesh.MapGet("/route/{id}", (string id, string? algorithm, MeshService service) =>
        {
            var route = service.Route(id, Algorithm(algorithm));
            return route is null ? Results.NotFound(new { error = $"{id} is not part of the network." }) : Results.Ok(route);
        });

        mesh.MapPost("/links", (LinkRequest request, MeshService service) =>
        {
            var error = service.AddLink(request.A ?? "", request.B ?? "", request.Cost);
            return error is null ? Results.Ok(new { linked = true }) : Results.BadRequest(new { error });
        });

        mesh.MapDelete("/links", (string a, string b, MeshService service) =>
        {
            var error = service.RemoveLink(a, b);
            return error is null ? Results.Ok(new { removed = true }) : Results.NotFound(new { error });
        });

        // Simulates a node failing (online = false) or recovering (online = true).
        mesh.MapPost("/nodes/{id}/status", (string id, StatusRequest request, MeshService service) =>
        {
            var error = service.SetStatus(id, request.Online);
            return error is null ? Results.Ok(new { id, online = request.Online }) : Results.BadRequest(new { error });
        });

        // Builds the demo network and a day of mock telemetry per sensor.
        mesh.MapPost("/seed", (int? readings, MeshService service) => Results.Ok(service.Seed(readings ?? 1440)));

        mesh.MapPost("/reset", (MeshService service) =>
        {
            service.Reset();
            return Results.Ok(new { reset = true });
        });

        // ---------- The archive: AVL-tree history ----------
        var archive = app.MapGroup("/api/archive");

        // Scaling evidence: AVL range query vs a linear scan (and a plain BST for small sizes).
        archive.MapGet("/benchmark", (string? sizes) =>
        {
            var requested = (sizes ?? "1000,10000,100000")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => int.TryParse(s, out var n) ? n : -1)
                .ToList();

            if (requested.Count == 0 || requested.Count > 4 || requested.Any(n => n < 100 || n > 200_000))
                return Results.BadRequest(new { error = "Give up to 4 sizes between 100 and 200000, e.g. sizes=1000,10000,100000." });

            return Results.Ok(TelemetryArchive.Benchmark(requested));
        });

        // Readings between two instants. Omit from/to to cover the whole history.
        archive.MapGet("/{mac}", (string mac, string? from, string? to, int? limit, TelemetryArchive store) =>
        {
            var summary = store.Summary(mac);
            if (summary.Count == 0)
                return Results.Ok(store.Query(mac, DateTime.UtcNow, DateTime.UtcNow, limit ?? 500));

            DateTime start = summary.First!.Value, end = summary.Last!.Value;
            if (!string.IsNullOrWhiteSpace(from) && !TryParseInstant(from, out start))
                return Results.BadRequest(new { error = "from must be a date and time such as 2026-11-12T14:00:00Z." });
            if (!string.IsNullOrWhiteSpace(to) && !TryParseInstant(to, out end))
                return Results.BadRequest(new { error = "to must be a date and time such as 2026-11-12T16:00:00Z." });
            if (start > end)
                return Results.BadRequest(new { error = "from must not be later than to." });

            return Results.Ok(store.Query(mac, start, end, limit ?? 500));
        });

        archive.MapGet("/{mac}/summary", (string mac, TelemetryArchive store) => Results.Ok(store.Summary(mac)));

        // The same readings in an AVL tree and in a plain BST: heights and nodes visited for the newest tenth.
        archive.MapGet("/{mac}/compare", (string mac, TelemetryArchive store) =>
        {
            var comparison = store.Compare(mac);
            return comparison is null
                ? Results.NotFound(new { error = "Not enough readings to compare yet (at least 10 are needed)." })
                : Results.Ok(comparison);
        });

        return app;
    }
}
