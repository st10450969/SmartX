# Technology recommendations and future scaling

Smart-X currently keeps everything in memory in one API process, polls from the browser, accepts HTTP posts from
simulated devices and trusts the client for login. Each recommendation below names the limitation it removes,
why it fits this .NET and React stack, the effort and the risk, and where it would plug in.

## Summary

| # | Recommendation | Limitation it removes | Effort | Impact | Order |
|---|---|---|---|---|---|
| 1 | JWT bearer authentication | API endpoints do not check the login token | Low | High (security) | First |
| 2 | TimescaleDB (PostgreSQL) for telemetry | All history is lost on restart | Medium | High (durability, scale) | Second |
| 3 | MQTT with MQTTnet | HTTP posts from every device | Medium | High (real devices) | Third |
| 4 | SignalR | The dashboard polls every 2 to 3 seconds | Medium | Medium (latency, load) | Fourth |
| 5 | GitHub Actions CI | Tests only run when someone remembers | Low | Medium (quality) | Alongside 1 |
| 6 | OpenTelemetry | Metrics exist only on our own dashboard | Low | Medium (operations) | Alongside 4 |

## 1. JWT bearer authentication

**Problem.** The API issues a token at login, but its endpoints do not check it; only the React route guard hides
pages. Anyone who can reach the API can call it.

**Recommendation.** Use ASP.NET Core's JWT bearer support in minimal APIs: register `AddAuthentication().AddJwtBearer()`
and put `RequireAuthorization()` on the endpoints (Microsoft, n.d.a). Microsoft documents `dotnet user-jwts` for creating
test tokens during development, which keeps the demo workflow simple. The React client already sends an `Authorization: Bearer`
header on every request, so no client change is needed beyond handling a 401.

**Fit and risk.** Native to the stack, small code change. Devices would need their own credentials (an API key or a
device token) rather than a user login, which should be designed before turning enforcement on. The two form endpoints
that currently disable antiforgery checks should be revisited at the same time.

## 2. TimescaleDB for telemetry history

**Problem.** Sensors, readings, the mesh and the learned patterns reset when the API restarts, and the in-memory archive
is limited by RAM.

**Recommendation.** Store readings in PostgreSQL with the TimescaleDB extension. It is packaged as a PostgreSQL extension
and keeps standard SQL while adding automatic time-based partitioning through hypertables (Timescale, n.d.). That matches
what the AVL archive does in memory, a time-keyed structure answering "readings between two instants", but with durability.
The AVL tree would remain useful as an in-process index or cache of the newest readings.

**Fit and risk.** Time-range queries are exactly the access pattern of the Network Topology page. The cost is operating a
database, which Docker Compose can add as one more service. Migrating the archive means replacing the `TelemetryArchive`
class behind its existing methods (`Add`, `Query`, `Latest`), so the rest of the API would not change.

## 3. MQTT with MQTTnet

**Problem.** Simulated devices push readings with HTTP posts. Real battery-powered sensors benefit from a lightweight
publish and subscribe protocol, and a gateway node bridging the mesh to the network would publish what it hears.

**Recommendation.** Run an MQTT broker and subscribe to device topics from the API using MQTTnet, a high-performance
.NET library that provides both an MQTT client and a broker and supports protocol versions up to 5 (MQTTnet, n.d.).
Messages arriving on a topic would be handed to the same `StreamPipeline.Enqueue` that the HTTP endpoint uses, so the
queues, priority lane and archive are unchanged. ESP-NOW, the link-layer protocol the mesh would use between
devices, is connectionless Wi-Fi defined by Espressif (Espressif Systems, n.d.), so a gateway node is still needed to bridge it
onto the network.

**Fit and risk.** Moves the ingest edge without touching the core. Needs broker configuration and TLS for production.

## 4. SignalR for push updates

**Problem.** Every open dashboard polls several endpoints every 2 to 3 seconds, whether or not anything changed.

**Recommendation.** ASP.NET Core SignalR lets server code push content to clients instantly, and Microsoft lists dashboards
and monitoring apps among its good candidates (Microsoft, n.d.b). The pipeline already raises an event when a device faults, so a hub
could broadcast faults, queue depth and route changes, and the React pages would update on messages instead of timers.

**Fit and risk.** Native to ASP.NET Core and removes most idle traffic. Needs a hub, a client library and a fallback to
polling if the connection drops. With several API instances, a shared message backplane is required.

## 5. GitHub Actions continuous integration

**Problem.** The C# harness, HTTP tests and component tests exist, but nothing runs them automatically.

**Recommendation.** Add a workflow that builds and tests the project on every push, using the documented setup-dotnet,
`dotnet build` and `dotnet test` pattern (GitHub, n.d.). The harness already returns a failing exit code when a check fails,
so `dotnet run --project tests/Harness` fits directly, and `npm run lint && npm run build` covers the client.

**Fit and risk.** Cheap and immediately protective: it would have caught every regression found manually during this project.

## 6. OpenTelemetry

**Problem.** Lane latency, fault counts and queue depths are visible only on our own page and are lost on restart.

**Recommendation.** Instrument the API with OpenTelemetry for .NET, which emits traces, metrics and logs and works with
minimal APIs (OpenTelemetry, n.d.). The lane-wait figures already measured in `StreamPipeline` would become exported metrics, and
a trace of one packet from ingest to archive would show where time goes.

**Fit and risk.** A few NuGet packages and a few lines in `Program.cs`. The exporter and backend (a collector and a dashboard) are
the real decision.

## Scaling path

1. **Move state out of process memory** (recommendations 1 to 2): the singletons that hold sensors, readings, the mesh and the engine's
   learning cannot be shared by two API instances, so durable storage comes before any horizontal scaling.
2. **Decouple ingest** (3): a broker absorbs bursts and lets several consumers share the work.
3. **Push instead of poll** (4): removes the per-browser polling load as the number of dashboards grows.
4. **Observe and automate** (5 to 6): CI guards correctness, telemetry shows where capacity runs out.

The algorithms themselves scale as measured: archive queries grow with the logarithm of history (height 17 at 100,000
readings), and Prim, Kruskal and Dijkstra are O(E log V) on the mesh.

## References

GitHub. n.d. Building and testing .NET. [Online]. Available at: https://docs.github.com/en/actions/tutorials/build-and-test-code/net [Accessed 12 November 2026].

Espressif Systems. n.d. ESP-NOW. [Online]. Available at: https://docs.espressif.com/projects/esp-idf/en/stable/esp32/api-reference/network/esp_now.html [Accessed 12 November 2026].

Microsoft. n.d.a. Authentication and authorization in minimal APIs. [Online]. Available at: https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis/security [Accessed 12 November 2026].

Microsoft. n.d.b. Overview of ASP.NET Core SignalR. [Online]. Available at: https://learn.microsoft.com/aspnet/core/signalr/introduction [Accessed 12 November 2026].

MQTTnet. n.d. MQTTnet: a high performance .NET library for MQTT based communication. [Online]. Available at: https://github.com/dotnet/MQTTnet [Accessed 12 November 2026].

OpenTelemetry. n.d. Getting started (.NET). [Online]. Available at: https://opentelemetry.io/docs/languages/dotnet/getting-started/ [Accessed 12 November 2026].

Timescale. n.d. TimescaleDB. [Online]. Available at: https://github.com/timescale/timescaledb [Accessed 12 November 2026].
