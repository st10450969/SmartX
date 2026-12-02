using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using SmartX.Api;
using SmartX.Api.Data;
using SmartX.Api.Models;

public partial class Program
{
    private static readonly Regex MacPattern = new(@"^([0-9A-Fa-f]{2}:){5}[0-9A-Fa-f]{2}$");
    private static readonly string[] Categories = { "Environmental", "Power Consumption", "Actuator" };
    private const string DuplicateMessage = "A sensor with this MAC address is already registered.";

    private static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen();

        builder.Services.AddSingleton<SensorStore>();
        builder.Services.AddSingleton<TelemetryHistoryStore>();
        builder.Services.AddSingleton<UserStore>();
        builder.Services.AddSingleton<TelemetryState>();
        builder.Services.AddSingleton<ZoneTree>();
        builder.Services.AddSingleton<TelemetryIngestor>();
        builder.Services.AddSingleton<UploadVault>();

        // Uploaded files are encrypted at rest. The keys live in ./keys, which must stay out of git.
        builder.Services.AddDataProtection()
            .SetApplicationName("SmartX")
            .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, "keys")));

        builder.Services.AddCors(options =>
        {
            options.AddPolicy("AllowReactApp", policy =>
                policy.WithOrigins("http://localhost:5173")
                      .AllowAnyHeader()
                      .AllowAnyMethod());
        });

        builder.Services.AddTopologyServices();
        builder.Services.AddStreamServices();
        var app = builder.Build();

        app.UseCors("AllowReactApp");

        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }

        // ---------- Login ----------
        app.MapPost("/api/login", (LoginRequest request, UserStore userStore) =>
        {
            var user = userStore.Users.FirstOrDefault(u =>
                u.Username == request.Username && u.Password == request.Password);

            if (user is null)
                return Results.Unauthorized();

            var token = Guid.NewGuid().ToString();
            userStore.ActiveTokens[token] = user.Username;

            return Results.Ok(new { token, username = user.Username });
        });

        // ---------- Sensors ----------
        // JSON registration (no file). Handy for Swagger and other API clients.
        app.MapPost("/api/sensors", (SensorRecord record, SensorStore store, ZoneTree zones) =>
        {
            var error = PrepareRecord(record);
            if (error is not null) return Results.BadRequest(new { error });

            if (!TryAdd(store, record))
                return Results.BadRequest(new { error = DuplicateMessage });

            zones.TryAddSensor(record.Location, record.MacAddress);
            return Results.Created($"/api/sensors/{record.MacAddress}", record);
        });

        // Registration and the optional file in ONE request. Everything is validated before anything
        // is stored, so a rejected file means the sensor is not registered either.
        app.MapPost("/api/sensors/register", async (
            [FromForm] string? macAddress, [FromForm] string? location, [FromForm] string? category,
            [FromForm] string? docType, IFormFile? file,
            SensorStore store, ZoneTree zones, UploadVault vault) =>
        {
            var record = new SensorRecord
            {
                MacAddress = macAddress ?? "",
                Location = location ?? "",
                Category = category ?? "",
            };

            var error = PrepareRecord(record);
            if (error is not null) return Results.BadRequest(new { error });

            if (file is not null)
            {
                var fileError = await vault.ValidateAsync(file, docType);
                if (fileError is not null) return Results.BadRequest(new { error = fileError });
            }

            if (FindSensor(store, record.MacAddress) is not null)
                return Results.BadRequest(new { error = DuplicateMessage });

            string? storedName = null;
            if (file is not null)
            {
                var saved = await vault.SaveAsync(file);
                storedName = saved.StoredName;
                record.AttachmentPath = saved.StoredName;
                record.AttachmentName = UploadVault.CleanName(file.FileName);
                record.AttachmentType = UploadVault.NormaliseType(docType);
                record.AttachmentSize = saved.Size;
            }

            if (!TryAdd(store, record))
            {
                vault.Delete(storedName); // another request registered this MAC first, so leave no orphan file
                return Results.BadRequest(new { error = DuplicateMessage });
            }

            zones.TryAddSensor(record.Location, record.MacAddress);
            return Results.Created($"/api/sensors/{record.MacAddress}", record);
        }).DisableAntiforgery();

        app.MapGet("/api/sensors", (SensorStore store) =>
        {
            lock (store.Sensors)
            {
                return Results.Ok(store.Sensors.ToList());
            }
        });

        // The zone hierarchy as a nested structure.
        app.MapGet("/api/zones", (ZoneTree zones) => Results.Ok(zones.Describe()));

        // ---------- Attachments: validate, classify, encrypt, download ----------
        app.MapPost("/api/sensors/{mac}/attachment", async (string mac, IFormFile file, [FromForm] string? docType,
            SensorStore store, UploadVault vault) =>
        {
            var sensor = FindSensor(store, mac);
            if (sensor is null) return Results.NotFound(new { error = "Sensor not found." });

            var error = await vault.ValidateAsync(file, docType);
            if (error is not null) return Results.BadRequest(new { error });

            var saved = await vault.SaveAsync(file);

            var previous = sensor.AttachmentPath; // a new upload replaces the old file
            sensor.AttachmentPath = saved.StoredName;
            sensor.AttachmentName = UploadVault.CleanName(file.FileName);
            sensor.AttachmentType = UploadVault.NormaliseType(docType);
            sensor.AttachmentSize = saved.Size;
            vault.Delete(previous);

            return Results.Ok(sensor);
        }).DisableAntiforgery();

        app.MapGet("/api/sensors/{mac}/attachment", async (string mac, SensorStore store, UploadVault vault) =>
        {
            var sensor = FindSensor(store, mac);
            if (sensor?.AttachmentPath is null) return Results.NotFound(new { error = "No attachment for this sensor." });

            try
            {
                var bytes = await vault.ReadAsync(sensor.AttachmentPath);
                if (bytes is null) return Results.NotFound(new { error = "The stored file is missing." });

                var name = sensor.AttachmentName ?? "attachment";
                return Results.File(bytes, UploadVault.ContentTypeFor(name), name);
            }
            catch (CryptographicException)
            {
                return Results.Problem("This file can no longer be decrypted because its key is unavailable.", statusCode: 410);
            }
        });

        // ---------- Telemetry: every payload type goes through the same generic ingestor ----------
        app.MapPost("/api/telemetry", (TelemetryPacket<double> packet, TelemetryIngestor ingestor) =>
            ToResult(ingestor.Ingest(packet, packet.Unit, v => v)));

        app.MapPost("/api/telemetry/int", (TelemetryPacket<int> packet, TelemetryIngestor ingestor) =>
            ToResult(ingestor.Ingest(packet, packet.Unit, v => v)));

        app.MapPost("/api/telemetry/bool", (TelemetryPacket<bool> packet, TelemetryIngestor ingestor) =>
            ToResult(ingestor.Ingest(packet, string.IsNullOrWhiteSpace(packet.Unit) ? "state" : packet.Unit, v => v ? 1 : 0)));

        app.MapPost("/api/sensors/{mac}/reading", (string mac, ReadingRequest request, TelemetryIngestor ingestor) =>
        {
            var packet = new TelemetryPacket<double> { SensorMac = mac, Value = request.Value, Unit = request.Unit };
            return ToResult(ingestor.Ingest(packet, request.Unit, v => v));
        });

        app.MapGet("/api/sensors/{mac}/history", (string mac, TelemetryState state, TelemetryHistoryStore history) =>
        {
            lock (state.Sync)
            {
                if (!state.SensorIndexes.TryGetValue(mac, out var index))
                    return Results.Ok(new { readings = Array.Empty<double>(), total = (string?)null });

                var batch = history.GetBatch(index) ?? Array.Empty<double>();
                var total = state.Totals.TryGetValue(mac, out var t) ? t.ToString() : null;
                return Results.Ok(new { readings = batch, total });
            }
        });

        // ---------- Anomaly narration ----------
        app.MapGet("/api/sensors/{mac}/narration", (string mac, SensorStore store, ZoneTree zones, TelemetryState state) =>
        {
            var sensor = FindSensor(store, mac);
            if (sensor is null) return Results.NotFound();

            lock (state.Sync)
            {
                return Results.Ok(AnomalyNarrator.Narrate(sensor, zones, state));
            }
        });

        app.MapGet("/api/narrations", (SensorStore store, ZoneTree zones, TelemetryState state) =>
        {
            List<SensorRecord> sensors;
            lock (store.Sensors)
            {
                sensors = store.Sensors.ToList();
            }

            lock (state.Sync)
            {
                var results = sensors
                    .Select(s => new { sensor = s, narration = AnomalyNarrator.Narrate(s, zones, state) })
                    .ToList();
                return Results.Ok(results);
            }
        });

        app.MapTopologyEndpoints();
        app.MapStreamEndpoints();
        app.Run();
    }

    // Cleans up and checks the registration fields shared by both registration endpoints.
    // Returns an error message, or null when the record is acceptable.
    private static string? PrepareRecord(SensorRecord record)
    {
        record.MacAddress = (record.MacAddress ?? "").Trim().ToUpperInvariant();
        record.Location = (record.Location ?? "").Trim();
        record.Category = (record.Category ?? "").Trim();

        if (!MacPattern.IsMatch(record.MacAddress))
            return "Invalid MAC address. Use the format 00:1A:2B:3C:4D:5E.";

        if (string.IsNullOrWhiteSpace(record.Location))
            return "Location is required.";

        if (!ZoneValidator.IsValidZonePath(BuildZoneChain(record.Location)))
            return "Invalid deployment zone path in Location.";

        var category = Categories.FirstOrDefault(c => c.Equals(record.Category, StringComparison.OrdinalIgnoreCase));
        if (category is null)
            return $"Category must be one of: {string.Join(", ", Categories)}.";
        record.Category = category;

        // Attachment details only ever come from the upload code, never from the client.
        record.AttachmentPath = null;
        record.AttachmentName = null;
        record.AttachmentType = null;
        record.AttachmentSize = null;
        return null;
    }

    // Adds the sensor unless that MAC is already registered. The check and the add happen together.
    private static bool TryAdd(SensorStore store, SensorRecord record)
    {
        lock (store.Sensors)
        {
            if (store.Sensors.Any(s => s.MacAddress.Equals(record.MacAddress, StringComparison.OrdinalIgnoreCase)))
                return false;

            store.Sensors.Add(record);
            return true;
        }
    }

    private static SensorRecord? FindSensor(SensorStore store, string mac)
    {
        lock (store.Sensors)
        {
            return store.Sensors.FirstOrDefault(s => s.MacAddress.Equals(mac, StringComparison.OrdinalIgnoreCase));
        }
    }

    private static IResult ToResult(IngestOutcome outcome)
    {
        if (outcome.NotFound) return Results.NotFound(new { error = outcome.Error });
        if (outcome.Error is not null) return Results.BadRequest(new { error = outcome.Error });
        return Results.Ok(outcome.Result);
    }

    private static DeploymentZone? BuildZoneChain(string location)
    {
        if (string.IsNullOrWhiteSpace(location)) return null;
        var parts = location.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        DeploymentZone? current = null;
        foreach (var part in parts)
        {
            current = new DeploymentZone { Name = part, Parent = current };
        }
        return current;
    }
}
