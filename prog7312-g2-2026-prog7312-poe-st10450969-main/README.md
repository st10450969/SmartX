# SmartX IoT Mesh Ecosystem

SmartX is a simulated IoT telemetry gateway for a mesh of ESP32-style sensors. Devices (simulated, as the brief permits) send readings over HTTP. The gateway validates them, stores each sensor's history in a self-balancing tree, queues and prioritises incoming packets, tracks every fault from raised to resolved, learns from operators, and models the wireless mesh as a graph so it can trace routes, pick power-efficient paths and react to failed nodes.

| Pillar | What it does |
|---|---|
| **1. Sensor Data Ingestion** | Validated registration with an optional encrypted file, generic telemetry packets, overloaded operators, a recursive zone hierarchy, plain-language anomaly narration |
| **2. Real-Time Command Stream** | FIFO queue plus an instant priority lane, undo and redo stacks, dictionary lookups, a fault lifecycle built on sets, and a suggestion engine that learns and can act |
| **3. Network Topology & Mesh Routing** | The mesh as a weighted graph: breadth-first reachability, depth-first critical nodes, minimum spanning tree (Prim and Kruskal), shortest paths, failover, and an AVL-tree telemetry archive searchable by time range |

## Architecture

| Project | Technology | Responsibility |
|---|---|---|
| `SmartX.Api` | ASP.NET Core Minimal API (Microsoft, n.d.h) | State, validation, encryption, queues, graph algorithms, archive, suggestions |
| `smartx-client` | React (React, n.d.) built with Vite (Vite, n.d.) | Login, ingestion page, command stream, topology map |
| `docker-compose.yml` | Docker Compose (Docker Inc., n.d.) | Runs the API and client together |
| `tests/` | C# console harness, Python scripts | Checks the structures and algorithms against brute-force references and exercises the live API |

```
Device / simulator ──HTTP──▶ POST /api/stream/ingest
                               ├─ spike (≥ 3 st. dev.) ─▶ PriorityQueue ─ wakes the worker instantly ─┐
                               └─ otherwise            ─▶ Queue (FIFO)  ─ drained every 250 ms ───────┤
                                                                                                        ▼
                      device state (Dictionary) · fault lifecycle (HashSet) · AVL archive (per sensor, keyed by time)
                                                                                                        │
React client ◀── polls ── /api/stream/*  /api/mesh  /api/archive/*  ◀──────────────────────────────────┘

Mesh: registered sensors + GATEWAY = vertices, radio links = weighted edges
      BFS (hops, subnets) · DFS (critical nodes) · Dijkstra · Prim / Kruskal (spanning tree) · tree routes · failover
```

The background worker is a `BackgroundService` registered with `AddHostedService` (Microsoft, n.d.a). Requests from the React dev server are allowed by a named CORS policy (Microsoft, n.d.d). Swagger UI comes from the Swashbuckle package, which is added manually because it is no longer included by default from .NET 9 onwards (Microsoft, n.d.f).

### Project structure

```
SmartX.Api/
  Program.cs                   Part 1 endpoints, validation helpers, wiring
  StreamEndpoints.cs           Part 2 endpoints (stream, faults, suggestions)
  TopologyEndpoints.cs         Part 3 endpoints (mesh, archive)
  Models/                      SensorRecord, TelemetryPacket<T>, SensorReading, stream and mesh models
  Data/
    Structures/                BinaryHeap, DisjointSet, BinarySearchTree, AvlTree   (written from scratch)
    MeshGraph.cs               graph + BFS, DFS, Dijkstra, Prim, Kruskal, tree routes
    MeshService.cs             snapshots, routes, failover, link editing
    MeshSeeder.cs              deterministic demo network and mock telemetry
    TelemetryArchive.cs        one AVL tree per sensor; range queries; tree comparison; benchmark
    StreamPipeline.cs          queues, stacks, dictionaries, latency metrics
    FaultTracker.cs            fault lifecycle on sets
    RecommendationEngine.cs    pattern learning and one-click suggestions
    ZoneTree.cs, ZoneValidator.cs, RingBuffer.cs, UploadVault.cs, AnomalyNarrator.cs, ...
smartx-client/src/
  pages/                       Login, LandingMenu, SensorIngestion, CommandStream, NetworkTopology
  components/                  TopologyMap, RoutePanel, ArchivePanel, FaultPanel, PatternsPanel, SuggestionsPanel, ...
  topologyLayout.js            ring layout from BFS hop counts
  api.js                       every call to the API
tests/                         Harness (C#), http (Python)
docs/                          feedback ledger, technology recommendations, report notes, checklists
```

## Prerequisites

- .NET 10 SDK, Node.js 18+ and npm
- Docker Desktop (optional)
- Python 3 (only for `tests/http`)

## Run locally

```bash
# terminal 1: the API
cd SmartX.Api
dotnet restore
dotnet run            # listens on http://localhost:5279 ; Swagger at /swagger (Development only)

# terminal 2: the client
cd smartx-client
npm install
npm run dev           # http://localhost:5173
```

## Run with Docker

Start Docker Desktop, wait until it has finished starting, then from the repository root:
```bash
docker compose up --build
```
Client `http://localhost:5173`, API `http://localhost:5279`. Swagger is Development-only, so it is not served inside the container. Uploaded files, their encryption keys and all in-memory data live inside the container, so rebuilding clears them together.

**Login:** `admin` / `admin123` (a single hard-coded demo user).

## Using the application

1. **Network Topology**: click **Build demo network** the first time. It registers 12 demo sensors, links them with 20 radio links and loads 1,440 readings (one per minute for 24 hours) per sensor into the archive.
2. Click any node on the map. Its route to the gateway is drawn in blue and explained underneath. **Simulate failure** switches the node off, and routes, subnets and the spanning tree recompute. **Bring online** reverses it.
3. Pick a sensor, choose a time window (or **Last hour / 6 hours / 24 hours**) and click **Query** to search its history. The panel shows how many tree nodes were visited, and **Compare AVL tree with a plain BST** shows why a self-balancing tree is used.
4. **Sensor Ingestion** registers sensors (MAC, location path, category, optional encrypted file in the same request), logs readings and shows the narration panel. **Command Stream** shows the live queues, devices, faults, undo/redo and suggestions. Both pages work with the demo sensors as well as ones you register yourself.

## Part 3 in depth: how each structure earns its place

### Why these structures

| Need on the Network Topology page | Structure | Cost | Where |
|---|---|---|---|
| "All readings between 14:00 and 16:00" over a long history | **AVL tree** keyed by timestamp | O(log n + k) | `AvlTree.cs`, `TelemetryArchive.cs` |
| The same query, to show why balance matters | Plain **binary search tree** | O(n) on sorted input | `BinarySearchTree.cs` |
| "Cheapest edge leaving the tree" and "next closest node" | **Binary min-heap** | O(log n) push/pop | `BinaryHeap.cs` |
| "Are these two nodes already connected?" | **Disjoint set** (union-find) | near O(1) | `DisjointSet.cs` |
| Model radio links, with failures | **Weighted graph**, adjacency lists | O(V + E) memory | `MeshGraph.cs` |
| Who is reachable, how many hops, which subnets | **Breadth-first search** | O(V + E) | `MeshGraph.Bfs` |
| Which node's failure splits the network | **Depth-first search** (low-link) | O(V + E) | `MeshGraph.ArticulationPoints` |
| Cheapest route for one node | **Dijkstra** on the heap | O((V + E) log V) | `MeshGraph.ShortestPath` |
| Cheapest network that connects every node | **Prim** (heap) and **Kruskal** (union-find) | O(E log V) | `PrimMst`, `KruskalMst` |

Algorithms follow Cormen et al. (2022); everything is written from scratch in this repository.

### The AVL tree and the telemetry archive

Timestamps arrive in increasing order, which is the worst case for an ordinary binary search tree: every insert goes to the right and the tree becomes a linked list. After each insert the AVL tree checks every node on the path and rebalances with rotations, so its height stays near log₂ n.

```csharp
private static Node Rebalance(Node node)
{
    UpdateHeight(node);
    var balance = BalanceOf(node);            // height(left) - height(right)

    if (balance > 1)                          // left side too tall
    {
        if (BalanceOf(node.Left) < 0) node.Left = RotateLeft(node.Left!);   // left-right case
        return RotateRight(node);
    }
    if (balance < -1)                         // right side too tall
    {
        if (BalanceOf(node.Right) > 0) node.Right = RotateRight(node.Right!); // right-left case
        return RotateLeft(node);
    }
    return node;
}
```

A range query skips every subtree that cannot hold a match, so it walks only the two boundary paths plus the matches themselves:

```csharp
private static void CollectRange(Node? node, TKey from, TKey to, List<KeyValuePair<TKey, TValue>> items, ref int visited)
{
    if (node is null) return;
    visited++;
    if (node.Key.CompareTo(from) > 0) CollectRange(node.Left, from, to, items, ref visited);   // left keys are smaller
    if (node.Key.CompareTo(from) >= 0 && node.Key.CompareTo(to) <= 0)
        items.Add(new KeyValuePair<TKey, TValue>(node.Key, node.Value));
    if (node.Key.CompareTo(to) < 0) CollectRange(node.Right, from, to, items, ref visited);    // right keys are larger
}
```

**Measured scaling.** Timestamps inserted in arrival order, then a window covering 1% of the readings. "Visited" counts are exact and machine-independent (the live endpoint `GET /api/archive/benchmark` reproduces them and adds timings for your machine).

| Readings | AVL height | Plain BST height | Window | AVL nodes visited | Plain BST nodes visited | Linear scan |
|---|---|---|---|---|---|---|
| 1,000 | 10 | 1,000 | 10 | 17 | 510 | 1,000 |
| 10,000 | 14 | 10,000 | 100 | 108 | 5,100 | 10,000 |
| 100,000 | 17 | 100,000 | 1,000 | 1,012 | *(not built: height equals n)* | 100,000 |

Ten times more data adds only about 3 to 4 levels to the AVL tree, and the visited count stays close to *window size + 2 × height*. The plain BST is as bad as scanning the list. The unbalanced tree is written iteratively on purpose: a 100,000-node chain cannot overflow the stack, and the tests build exactly that.

On the demo data (1,440 readings per sensor) a two-hour window returns 120 readings after visiting about 130 of the 1,440 tree nodes; on the same readings the AVL tree has height 11 while a plain BST has height 1,440.

**Design details.**
- One tree per sensor, so a query never touches other sensors' data.
- Two readings can share a timestamp; the archive nudges the key by one tick, so every key is unique and nothing is lost.
- Every accepted reading from Part 1 (`/api/sensors/{mac}/reading`, `/api/telemetry*`) and every processed Part 2 packet is added to the archive.
- Part 2's device history now reads `Latest(n)` from the archive: it walks only the right edge of the tree, O(log n + k) for the k readings returned. The earlier `SortedDictionary` could not return "the newest n" without enumerating everything. `SortedDictionary` now orders the fault timeline instead (below).

### The binary heap

```csharp
private void SiftUp(int index)
{
    while (index > 0)
    {
        var parent = (index - 1) / 2;
        if (_comparer.Compare(_items[index], _items[parent]) >= 0) break;
        Swap(index, parent);
        index = parent;
    }
}
```

It is a generic array-backed min-heap (children of `i` live at `2i+1` and `2i+2`), with `HeapSort` as a by-product. The built-in `PriorityQueue` (Microsoft, n.d.k) still runs the Part 2 critical lane; the mesh algorithms use the hand-written heap because they must carry `(cost, from, to)` tuples and break ties deterministically by node name, which makes every tree and path reproducible.

### The mesh as a graph

Vertices are `GATEWAY` and every registered sensor; an undirected edge is a radio link whose cost is its relative power draw (the design follows the mesh and ESP-NOW protocols the brief points to: Espressif Systems, n.d.a; n.d.b). Adjacency lists keep memory proportional to the number of links. Every algorithm ignores offline nodes, so the same code answers both "how is the network designed?" and "how does it look right now?".

**Breadth-first search** visits nodes in order of distance, so the first time a node is reached is by its fewest-hop route. It gives each node's hop count (the ring on the map), the set of reachable nodes, and the *subnets* (groups that can still talk to each other).

```csharp
while (queue.Count > 0)
{
    var current = queue.Dequeue();
    foreach (var (next, _) in _adjacency[current])
    {
        if (!IsOnline(next) || levels.ContainsKey(next)) continue;
        levels[next] = levels[current] + 1;
        queue.Enqueue(next);
    }
}
```

**Depth-first search** finds the *critical nodes* (articulation points): nodes whose failure splits the network. It records when each node was discovered and the earliest node reachable from its subtree (`low`). A child whose subtree cannot climb above its parent means removing the parent cuts that subtree off.

```csharp
if (parent is not null && low[next] >= discovered[node]) found.Add(node);   // the subtree cannot reach above `node`
...
if (parent is null && children > 1) found.Add(node);                         // a root needs two or more subtrees
```

**Minimum spanning tree.** The tree is the cheapest set of links that still connects every node, and it is the network the packets actually use. *Prim* grows one tree from the gateway, always adding the cheapest link that leaves it, with the heap holding the candidates:

```csharp
while (heap.TryPop(out var edge))
{
    if (inTree.Contains(edge.To)) continue;          // would close a loop
    inTree.Add(edge.To);
    edges.Add(new MeshEdge(edge.From, edge.To, edge.Cost));
    foreach (var (next, cost) in _adjacency[edge.To])
        if (IsOnline(next) && !inTree.Contains(next)) heap.Push((cost, edge.To, next));
}
```

*Kruskal* sorts the links cheapest first (with the same heap) and keeps a link only if the union-find says it joins two separate pieces. The page lets you switch between them; both always give the same total cost, and the tests check this against brute force.

**Tree route versus cheapest path.** A packet from a node follows the tree to the gateway. The tree minimises the cost of the whole network, not of any one node, so a single node's tree route can cost more than its own cheapest path. The Routing panel shows both numbers, and says so when they differ. On the demo network, sensor `10:0C` costs 20 through the tree against 17 by the cheapest path, while the tree uses 25 of the 64 total link cost (about 61% saved).

**Failure and failover.** *Simulate failure* marks a node offline. The route is recomputed over online nodes only, compared with the designed route (computed on a copy of the graph with every node on), and described: with sensor `10:03` down, sensor `10:04` is rerouted from cost 6 (`04 > 03 > 02 > 01 > GW`) to cost 8 (`04 > 02 > 01 > GW`). The panel also lists next-hop options (each online neighbour's cheapest route that does not pass back through the failed node). If a node is cut off completely, it says which offline node would reconnect it: with `10:0B` down, `10:0C` is isolated, a second subnet appears, and restoring `10:0B` reconnects it at cost 17.

### The demo network

13 nodes (gateway + 12 sensors in `Facility A/Zone 1..2` and `Facility B/Zone 1..2`), 20 links with costs 1 to 7, plenty of loops so redundant links exist for the tree to drop, and one deliberate weak spot: sensor `10:0C` has a single link, to `10:0B`, which makes `10:0B` the one critical node. It is built by `MeshSeeder`, so it is identical every time.

## Part 2 upgrades (from the Part 2 marking feedback)

| Feedback | What changed |
|---|---|
| Priority queues should ingest critical alerts "without latency" | The critical lane now **wakes the worker the instant a packet arrives** (`SemaphoreSlim`), instead of waiting for the 250 ms timer. The dashboard shows each lane's average and maximum wait. In test runs critical packets waited about 0.3 to 0.6 ms (maximum under 3 ms) against about 115 to 155 ms for the standard lane, which waits for the next tick |
| Stacks should "function flawlessly" | Undo is paired with **redo**: undone commands move to a second stack, and issuing a new command clears it, as in any editor |
| "Timelines load instantly via highly optimised sorted structures" | History is served from the AVL archive (above) |
| Sets: "active-state deduplication and its complete lifecycle" | `FaultTracker` below |
| Suggestion engine: "pattern analysis and end-to-end execution" | `RecommendationEngine` below |

**Fault lifecycle on sets.** A fault is *raised*, optionally *acknowledged* by an operator, and *resolved* when the device reports normally again. `HashSet<string>` holds the active and acknowledged faults, so a device can never appear twice; a flood of critical packets creates one fault and the rest are counted as suppressed duplicates. A `SortedDictionary<DateTime, FaultEvent>` keeps every step in time order for the timeline.

```csharp
if (_active.Contains(mac))
{
    if (_kind[mac] == kind) { DuplicatesSuppressed++; return FaultOutcome.Duplicate; }   // same fault, already tracked
    _kind[mac] = kind;                                                                   // e.g. Critical -> Disconnected
    Log(mac, "Changed", ...);
    return FaultOutcome.Changed;
}
_active.Add(mac);  Raised++;  Log(mac, "Raised", ...);  return FaultOutcome.New;
```

**A fault cannot hide itself.** Critical readings are kept out of a device's baseline. Otherwise one spike would drag the mean and spread towards itself, the next identical reading would look normal, and the fault would silently close. If a device holds the new level for 10 readings in a row, it is accepted as a genuine level change and the fault clears.

**Suggestion engine.** Four kinds of pattern are tracked, each as a count that fades with a 10-minute half-life, so recent behaviour outweighs old habits:

| Pattern | Example output |
|---|---|
| Follow-ups: what you did within two minutes of a device alerting | "When 20:01 alerted before, you went on to check 20:02 (3 of 3 times)" |
| First- and second-order sequences: what you do after one action, or two in a row | "After ON on 20:02, you went on to check 20:03" |
| Alert correlation: devices that alert within a minute of each other | "20:03 has alerted within a minute of 20:01 2 times before. Check it now." |
| Early warning: a reading 2 to 3 standard deviations out, before any fault | "…2.5 standard deviations from its recent mean. It is approaching its limit." |

When you clearly prefer an action (60% or more of your commands to a device after an alert), the suggestion is **executable**: "switched 20:02 ON (2 of 2 commands)" gets an **Apply** button that goes through the normal command path, so it appears in the command history and can be undone. **Accepting** a suggestion strengthens its pattern; **dismissing** it weakens it, and it disappears after three dismissals. The "What the engine has learned" panel shows the underlying tables. The engine is created at startup, so it learns from alerts that happen before anyone first opens the page.

## Security and validation

| Concern | What the code does |
|---|---|
| Registration | MAC format, required location, valid zone path (checked recursively), allowed category, no duplicate MAC (case-insensitive). The client mirrors these checks for instant feedback |
| All-or-nothing registration | `POST /api/sensors/register` takes the details and the file in one multipart request and validates everything before storing anything. Form-bound endpoints normally expect an antiforgery token (Microsoft, n.d.j); these two disable that check because the client is a separate-origin single-page app without cookie sessions |
| File validation | Allowed types only, at most 5 MB, a document type, and a signature check so a renamed file cannot pass as a PNG, JPEG or PDF, following Microsoft's warnings about uploads (Microsoft, n.d.l) |
| Encryption at rest | Data Protection `Protect` / `Unprotect` (Microsoft, n.d.g); keys in `SmartX.Api/keys/` (Microsoft, n.d.c); files stored under random names. `keys/` and `uploads/` are git-ignored |
| Telemetry | Finite numbers only, a unit is required and is fixed by a sensor's first reading |
| Mesh editing | Links need two known nodes and a positive finite cost; the gateway cannot be taken offline |
| Concurrency | Shared state is guarded by locks; the pipeline notifies listeners only after releasing its own lock, so the suggestion engine cannot deadlock with it |

## API reference

| Method | Route | Purpose |
|---|---|---|
| POST | `/api/login` | Log in |
| POST | `/api/sensors/register` | Register a sensor with an optional file (one multipart request) |
| POST / GET | `/api/sensors` | Register (JSON) / list sensors |
| GET | `/api/zones` | Zone hierarchy |
| POST / GET | `/api/sensors/{mac}/attachment` | Replace / download (decrypted) a sensor's file |
| POST | `/api/telemetry`, `/api/telemetry/int`, `/api/telemetry/bool` | Typed packets (generic `TelemetryPacket<T>`) |
| POST | `/api/sensors/{mac}/reading` | Log a reading; returns total, change and direction |
| GET | `/api/narrations`, `/api/sensors/{mac}/narration` | Plain-language narration |
| GET | `/api/mesh?algorithm=prim\|kruskal` | Whole network: nodes (status, hops, critical), links (spanning tree flagged), summary |
| GET | `/api/mesh/route/{id}` | A node's tree route, cheapest path, designed route, next hops, recovery hints |
| POST / DELETE | `/api/mesh/links` | Add / remove a link |
| POST | `/api/mesh/nodes/{id}/status` | Simulate a failure or recovery |
| POST | `/api/mesh/seed`, `/api/mesh/reset` | Build the demo network / clear links |
| GET | `/api/archive/{mac}?from&to&limit` | Readings in a time window, with stats and nodes visited |
| GET | `/api/archive/{mac}/summary`, `/api/archive/{mac}/compare` | Size, height, first/last; AVL vs plain BST |
| GET | `/api/archive/benchmark?sizes=` | Scaling evidence on synthetic data |
| POST | `/api/stream/ingest` | Device packet (400 if the MAC is not registered) |
| GET | `/api/stream/status` | Queue depths, faults, duplicates suppressed, lane latency, undo/redo depth |
| GET | `/api/stream/devices`, `/api/stream/devices/{mac}/history` | Search; newest readings from the archive |
| POST / GET | `/api/stream/commands`, `/commands/undo`, `/commands/redo` | Manual overrides with undo and redo |
| GET / POST | `/api/stream/faults`, `/api/stream/faults/{mac}/acknowledge` | Fault lifecycle |
| GET / POST | `/api/stream/suggestions`, `/suggestions/apply`, `/suggestions/dismiss`, `/api/stream/patterns` | Suggestions, one-click execution, feedback, learned patterns |

## Data structures and language features across the project

| Feature | Where | Why |
|---|---|---|
| `AvlTree<TKey,TValue>`, `BinarySearchTree<TKey,TValue>` (custom) | `Structures/`, `TelemetryArchive` | Time-range queries over long histories |
| `BinaryHeap<T>`, `DisjointSet` (custom) | `Structures/`, `MeshGraph` | Prim, Dijkstra, Kruskal |
| Graph with BFS, DFS, Dijkstra, Prim, Kruskal (custom) | `MeshGraph` | Routing, reachability, failure analysis |
| `Queue<T>`, `PriorityQueue<TElement,TPriority>`, `Stack<T>` | `StreamPipeline` | FIFO intake, critical lane, undo and redo (Microsoft, n.d.b; n.d.k) |
| `Dictionary<TKey,TValue>` | `StreamPipeline`, `RecommendationEngine`, `TelemetryState` | Device lookup by MAC; pattern tables; per-sensor state |
| `HashSet<T>`, `SortedDictionary<TKey,TValue>` | `FaultTracker` | Unique active faults; time-ordered lifecycle timeline |
| `RingBuffer<T>` (custom) | `TelemetryState`, `StreamPipeline` | Fixed-size rolling baseline windows |
| `ZoneTree` (custom, recursive) | `ZoneTree.cs` | Zone hierarchy; finds a silent sensor's neighbours |
| Jagged array `double[][]` | `TelemetryHistoryStore` | One row of readings per sensor |
| Generic `TelemetryPacket<T>` / `Ingest<T>` | `TelemetryIngestor` | One path for float, int and bool payloads (Microsoft, n.d.e) |
| Operator overloading on `SensorReading` | `SensorReading.cs` | `+` totals, `-` change, `>` direction (Microsoft, n.d.i) |
| Recursion | `ZoneValidator`, `ZoneTree`, `AvlTree`, `ZoneTreeView.jsx`, DFS | Hierarchies and trees |

## Configuration

| Setting | Location | Default |
|---|---|---|
| API address used by the client | `smartx-client/src/api.js` (`BASE_URL`) | `http://localhost:5279/api` |
| Allowed client origin | `SmartX.Api/Program.cs` | `http://localhost:5173` |
| Demo history size | `POST /api/mesh/seed?readings=` | 1,440 per sensor (100 to 20,000) |
| Critical threshold / minimum baseline | `StreamPipeline.cs` | 3 standard deviations / 5 readings |
| Early-warning band | `StreamPipeline.cs` (`WatchDeviation`) | 2 to 3 standard deviations |
| New-normal streak | `StreamPipeline.cs` (`RegimeChangeStreak`) | 10 consecutive critical readings |
| Silence threshold | `StreamPipeline.cs`, `AnomalyNarrator.cs` | 15 seconds |
| Worker timer (critical packets bypass it) | `StreamWorker.cs` | 250 ms |
| Suggestion windows and decay | `RecommendationEngine.cs` | 120 s follow-up, 60 s correlation, 10 min half-life |
| File size and types | `UploadVault.cs`, `validation.js` | 5 MB; `.cfg .conf .csv .jpeg .jpg .json .log .pdf .png .txt` |

## Testing

```bash
dotnet run --project tests/Harness              # 39 checks: heap, union-find, AVL, BST, BFS, DFS, Dijkstra, Prim, Kruskal
python tests/http/test_mesh_and_archive.py      # 50 checks against the running API (restart the API first)
python tests/http/test_stream_upgrades.py       # 29 checks
python tests/http/test_suggestion_engine.py     # 16 checks
cd smartx-client && npm run lint && npm run build
```

The harness compares every structure with a brute-force reference on random data: 20,000 integers through the heap, 30,000 random push/pop operations, 100,000 sorted AVL inserts with the balance rule re-checked, and 300 random graphs (some nodes offline) where BFS is compared with Floyd-Warshall, Dijkstra with Floyd-Warshall, Prim and Kruskal with each other and with a subset search, and articulation points with "remove the node and recount". The 39 frontend component tests (`part3.test.jsx`, `stream.test.jsx`) need `npm i -D vitest jsdom @testing-library/react @testing-library/user-event @testing-library/jest-dom` and a `"test": "vitest run"` script. A step-by-step manual checklist is in `docs/TESTING_CHECKLIST.md`.

## Troubleshooting

- **"Could not reach the API"**: start `SmartX.Api` first and confirm the port matches `BASE_URL` in `api.js`. CORS needs the client on `http://localhost:5173`.
- **The topology page says "No mesh links yet"**: click **Build demo network**, or add links through the API.
- **A node shows "Cut off"**: every route to the gateway passes through an offline node. The route panel names the node whose restoration would reconnect it.
- **"Not registered: …"** on the ingestion page: the file or a field was refused, and nothing was saved. Fix it and submit again.
- **"Unit mismatch"**: a sensor keeps the unit of its first reading.
- **Download returns HTTP 410**: the keys in `SmartX.Api/keys/` are missing, so the file cannot be decrypted.
- **A stream spike shows as `standard`**: the device needs at least 5 earlier readings.
- **A high level stops raising alerts after 10 readings**: by design, it has been accepted as the new normal.
- **No suggestions**: insights appear on faults, and learned actions only after you respond to alerts (commands and tracked **Search** clicks within two minutes of an alert).
- **Everything disappeared**: data is in memory; restarting the API clears it, while uploaded files and keys stay on disk.
- **`docker compose up` pipe error**: Docker Desktop is not running yet.
- **PowerShell refuses `simulate-device.ps1`**: use `-ExecutionPolicy Bypass`.

## Research basis

Anomaly narration (Part 1) follows research on writing summaries from large time-series data sets (Yu et al., 2007). The routing design follows the structure of Espressif's mesh and ESP-NOW stacks, in which nodes forward through neighbours towards a root (Espressif Systems, n.d.a; n.d.b). The graph and tree algorithms are those described by Cormen et al. (2022).

## Known limitations and planned improvements

- **In-memory state.** Sensors, readings, the archive, the mesh and the engine's learning reset when the API restarts. See `docs/TECHNOLOGY_RECOMMENDATIONS.md` for a persistent time-series store.
- **Authentication is client-side only.** The API issues a token but its endpoints do not check it. The antiforgery exemption on the two form endpoints should be revisited at the same time.
- **Keys are stored beside the data.** The key ring is unencrypted in `keys/`; Microsoft advises restricting access and offers `ProtectKeysWith*` options (Microsoft, n.d.c).
- **The mesh is simulated.** Link costs are fixed demo values; a real deployment would derive them from signal strength reports.
- **Mesh algorithms recurse.** The DFS used for critical nodes is recursive, which is fine for hundreds of nodes but would need an iterative version for very large meshes.
- **Narration uses a rolling mean and standard deviation.** After a very large spike its window keeps an inflated spread; a median-based baseline would avoid this. (The Part 2 pipeline avoids it by keeping critical readings out of the baseline.)
- **Suggestions credit every recently alerting device.** When several devices fault at once, one operator action is attributed to all of them, which spreads confidence thinner.
- **Polling, not push.** The dashboard polls every 2 to 3 seconds; SignalR would remove that.
- **Single allowed origin and simulated devices.**

## References

Cormen, T.H., Leiserson, C.E., Rivest, R.L. and Stein, C. 2022. Introduction to algorithms. 4th ed. Cambridge, MA: MIT Press.

Docker Inc. n.d. Docker Compose overview. [Online]. Available at: https://docs.docker.com/compose/ [Accessed 19 October 2026].

Espressif Systems. n.d.a. ESP-NOW. [Online]. Available at: https://docs.espressif.com/projects/esp-idf/en/stable/esp32/api-reference/network/esp_now.html [Accessed 12 November 2026].

Espressif Systems. n.d.b. ESP-WIFI-MESH programming guide. [Online]. Available at: https://docs.espressif.com/projects/esp-idf/en/stable/esp32/api-reference/network/esp-wifi-mesh.html [Accessed 12 November 2026].

Microsoft. n.d.a. Background tasks with hosted services in ASP.NET Core. [Online]. Available at: https://learn.microsoft.com/aspnet/core/fundamentals/host/hosted-services?view=aspnetcore-10.0 [Accessed 19 October 2026].

Microsoft. n.d.b. Commonly used collection types. [Online]. Available at: https://learn.microsoft.com/en-us/dotnet/standard/collections/commonly-used-collection-types [Accessed 19 October 2026].

Microsoft. n.d.c. Configure ASP.NET Core Data Protection. [Online]. Available at: https://learn.microsoft.com/aspnet/core/security/data-protection/configuration/overview [Accessed 19 October 2026].

Microsoft. n.d.d. Enable Cross-Origin Requests (CORS) in ASP.NET Core. [Online]. Available at: https://learn.microsoft.com/aspnet/core/security/cors [Accessed 19 October 2026].

Microsoft. n.d.e. Generic classes and methods. [Online]. Available at: https://learn.microsoft.com/dotnet/csharp/generics [Accessed 19 October 2026].

Microsoft. n.d.f. Get started with Swashbuckle and ASP.NET Core. [Online]. Available at: https://learn.microsoft.com/aspnet/core/tutorials/getting-started-with-swashbuckle [Accessed 19 October 2026].

Microsoft. n.d.g. Get started with the Data Protection APIs in ASP.NET Core. [Online]. Available at: https://learn.microsoft.com/aspnet/core/security/data-protection/using-data-protection [Accessed 19 October 2026].

Microsoft. n.d.h. Minimal APIs overview. [Online]. Available at: https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis/overview [Accessed 19 October 2026].

Microsoft. n.d.i. Operator overloading - predefined unary, arithmetic, equality, and comparison operators. [Online]. Available at: https://learn.microsoft.com/dotnet/csharp/language-reference/operators/operator-overloading [Accessed 19 October 2026].

Microsoft. n.d.j. Parameter Binding in Minimal API apps. [Online]. Available at: https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis/parameter-binding [Accessed 19 October 2026].

Microsoft. n.d.k. PriorityQueue<TElement,TPriority> Class. [Online]. Available at: https://learn.microsoft.com/dotnet/api/system.collections.generic.priorityqueue-2 [Accessed 19 October 2026].

Microsoft. n.d.l. Upload files in ASP.NET Core. [Online]. Available at: https://learn.microsoft.com/aspnet/core/mvc/models/file-uploads [Accessed 19 October 2026].

React. n.d. Quick Start. [Online]. Available at: https://react.dev/learn [Accessed 19 October 2026].

Vite. n.d. Getting Started. [Online]. Available at: https://vite.dev/guide/ [Accessed 19 October 2026].

Yu, J., Reiter, E., Hunter, J. and Mellish, C. 2007. Choosing the content of textual summaries of large time-series data sets. Natural Language Engineering, 13(1), pp. 25–49. [Online]. Available at: https://www.cambridge.org/core/journals/natural-language-engineering/article/choosing-the-content-of-textual-summaries-of-large-timeseries-data-sets/1CF3302E6EC30C2A344320811FA1223D [Accessed 19 October 2026].
