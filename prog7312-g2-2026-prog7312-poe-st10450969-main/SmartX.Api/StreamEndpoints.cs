using SmartX.Api.Data;
using SmartX.Api.Models;

namespace SmartX.Api;

public static class StreamEndpoints
{
    public static IServiceCollection AddStreamServices(this IServiceCollection services)
    {
        services.AddSingleton<StreamPipeline>();
        services.AddSingleton<RecommendationEngine>();
        services.AddHostedService<StreamWorker>();
        return services;
    }

    public static WebApplication MapStreamEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/stream");

        // A device (or the simulator script) pushes a packet here.
        group.MapPost("/ingest", (TelemetryIngest packet, StreamPipeline pipeline) =>
        {
            if (!pipeline.IsRegistered(packet.Mac))
                return Results.BadRequest(new { error = "Device is not registered. Register the sensor first." });

            var lane = pipeline.Enqueue(packet);
            return Results.Accepted(value: new { lane });
        });

        group.MapGet("/status", (StreamPipeline pipeline) => Results.Ok(pipeline.Status()));

        // Search/filter by text, category or alert state.
        // Only deliberate searches (track=true) feed the suggestion engine; background polling does not.
        group.MapGet("/devices", (string? q, string? category, string? state, bool? track,
            StreamPipeline pipeline, RecommendationEngine engine) =>
        {
            var results = pipeline.Search(q, category, state);
            if (track == true)
            {
                foreach (var term in new[] { q, category, state }.Where(v => !string.IsNullOrWhiteSpace(v)))
                    engine.Record("search", term!);
            }
            return Results.Ok(results);
        });

        group.MapGet("/devices/{mac}/history", (string mac, int? limit, StreamPipeline pipeline) =>
            Results.Ok(pipeline.History(mac, limit ?? 50)));

        // ---------- Manual overrides: undo and redo ----------
        group.MapPost("/commands", (CommandRequest request, StreamPipeline pipeline, RecommendationEngine engine) =>
        {
            var action = (request.Action ?? "").Trim().ToUpperInvariant();
            if (action != "ON" && action != "OFF")
                return Results.BadRequest(new { error = "Action must be ON or OFF." });

            var record = pipeline.IssueCommand(request.Mac, action);
            if (record is null) return Results.NotFound(new { error = "Unknown device." });

            engine.Record("command", record.Mac, action);
            return Results.Ok(record);
        });

        group.MapPost("/commands/undo", (StreamPipeline pipeline) =>
        {
            var undone = pipeline.UndoLastCommand();
            return undone is null
                ? Results.NotFound(new { error = "Nothing to undo." })
                : Results.Ok(undone);
        });

        group.MapPost("/commands/redo", (StreamPipeline pipeline) =>
        {
            var redone = pipeline.RedoCommand();
            return redone is null
                ? Results.NotFound(new { error = "Nothing to redo." })
                : Results.Ok(redone);
        });

        group.MapGet("/commands", (StreamPipeline pipeline) => Results.Ok(pipeline.CommandHistory()));

        // ---------- Fault lifecycle ----------
        group.MapGet("/faults", (StreamPipeline pipeline) => Results.Ok(pipeline.FaultsOverview()));

        group.MapPost("/faults/{mac}/acknowledge", (string mac, StreamPipeline pipeline) =>
            pipeline.AcknowledgeFault(mac)
                ? Results.Ok(new { mac, acknowledged = true })
                : Results.NotFound(new { error = "That device has no unacknowledged fault." }));

        // ---------- Suggestions: see, act, give feedback ----------
        group.MapGet("/suggestions", (RecommendationEngine engine) => Results.Ok(engine.GetSuggestions()));

        // Carries out a command suggestion. It goes through the normal command path, so it can be undone.
        group.MapPost("/suggestions/apply", (ApplySuggestionRequest request, StreamPipeline pipeline, RecommendationEngine engine) =>
        {
            var action = (request.Action ?? "").Trim().ToUpperInvariant();
            if (action != "ON" && action != "OFF")
                return Results.BadRequest(new { error = "Only command suggestions (ON or OFF) can be applied." });

            var record = pipeline.IssueCommand(request.Target, action);
            if (record is null) return Results.NotFound(new { error = "Unknown device." });

            engine.Record("command", record.Mac, action);
            engine.Accept(request.Id);
            return Results.Ok(record);
        });

        group.MapPost("/suggestions/dismiss", (DismissSuggestionRequest request, RecommendationEngine engine) =>
        {
            engine.Dismiss(request.Id);
            return Results.Ok(new { dismissed = request.Id });
        });

        group.MapGet("/patterns", (RecommendationEngine engine) => Results.Ok(engine.Patterns()));

        return app;
    }
}
