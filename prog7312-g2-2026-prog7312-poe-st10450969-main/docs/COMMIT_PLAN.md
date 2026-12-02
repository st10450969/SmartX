# Commit plan (35 commits)

Apply the files in this order. Every step builds on its own (the app also runs after each step), so you can test as you
go. For each commit: copy the listed file(s) from the zip into your repository, run the check, then commit with the message.

| # | File(s) | Commit message | Check |
|---|---|---|---|
| 1 | `SmartX.Api/Data/Structures/BinaryHeap.cs` | Add generic array-backed binary min-heap with heap sort | `dotnet build` |
| 2 | `.../Structures/DisjointSet.cs` | Add union-find with path compression and union by rank | `dotnet build` |
| 3 | `.../Structures/BinarySearchTree.cs` | Add iterative unbalanced BST with pruned range queries for comparison | `dotnet build` |
| 4 | `.../Structures/AvlTree.cs` | Add self-balancing AVL tree with range queries, latest-n and an invariant check | `dotnet build` |
| 5 | `SmartX.Api/Data/TelemetryArchive.cs` | Add per-sensor AVL telemetry archive with range queries, tree comparison and benchmark | `dotnet build` |
| 6 | `SmartX.Api/Data/FaultTracker.cs` | Add fault lifecycle tracker using sets and an ordered timeline | `dotnet build` |
| 7 | `SmartX.Api/Data/MeshGraph.cs` | Add weighted mesh graph with BFS, DFS critical nodes, Dijkstra, Prim and Kruskal | `dotnet build` |
| 8 | `SmartX.Api/Models/MeshModels.cs` | Add mesh and route response models | `dotnet build` |
| 9 | `SmartX.Api/Data/MeshSeeder.cs` | Add deterministic demo mesh and mock telemetry generator | `dotnet build` |
| 10 | `SmartX.Api/Data/MeshService.cs` | Add mesh service with snapshots, routes, failover analysis and link editing | `dotnet build` |
| 11 | `SmartX.Api/TopologyEndpoints.cs` | Add mesh and archive endpoints | `dotnet build` |
| 12 | `SmartX.Api/Models/StreamModels.cs` | Extend stream models for latency tracking, suggestion ids and apply/dismiss requests | `dotnet build` |
| 13 | `SmartX.Api/Program.cs` | Register topology services and map mesh and archive endpoints | `dotnet run`, open `/swagger`, call `POST /api/mesh/seed` then `GET /api/mesh` |
| 14 | `SmartX.Api/Data/TelemetryIngestor.cs` | Feed every accepted reading into the AVL archive | log a reading, then `GET /api/archive/{mac}/summary` shows count 1 |
| 15 | `StreamPipeline.cs`, `RecommendationEngine.cs`, `StreamWorker.cs` (all in `SmartX.Api/Data/`) | Upgrade stream pipeline with instant critical lane, fault lifecycle, redo, baseline hygiene and executable suggestions | `dotnet build`; run |
| 16 | `SmartX.Api/StreamEndpoints.cs` | Add fault, redo, suggestion apply/dismiss and pattern endpoints | `GET /api/stream/faults` returns JSON |
| 17 | `smartx-client/src/api.js` | Add mesh, archive, fault and suggestion calls to the API client | `npm run lint` |
| 18 | `smartx-client/src/AppStateContext.jsx` | Keep topology selection and time range in shared app state | `npm run lint` |
| 19 | `src/topologyLayout.js`, `src/timeUtils.js` | Add ring layout from BFS hop counts and time helpers | `npm run lint` |
| 20 | `src/components/TopologyMap.jsx` | Add SVG mesh map with spanning-tree, failed and route links | `npm run lint` |
| 21 | `src/components/RoutePanel.jsx` | Add route panel with per-hop costs, comparison and next-hop options | `npm run lint` |
| 22 | `src/components/ArchivePanel.jsx` | Add archive panel for time-range queries and AVL versus BST comparison | `npm run lint` |
| 23 | `src/Part3.css` | Add styles for topology, route, archive and fault panels | `npm run build` |
| 24 | `src/pages/NetworkTopology.jsx` | Add Network Topology page with failure simulation and node tracking | `npm run lint` |
| 25 | `Header.jsx`, `LandingMenu.jsx`, `App.jsx` | Enable the third pillar in the menu, header and routes | `npm run dev`: the topology page opens (checklist C) |
| 26 | `SuggestionsPanel.jsx`, `FaultPanel.jsx`, `PatternsPanel.jsx` | Add fault lifecycle and learned-pattern panels and make suggestions actionable | `npm run lint` |
| 27 | `src/pages/CommandStream.jsx` | Show lane latency, fault acknowledgement, redo and suggestion apply/dismiss | checklist D |
| 28 | `tests/Harness/` | Add C# harness checking structures and algorithms against brute-force references | `dotnet run --project tests/Harness` |
| 29 | `tests/http/` | Add HTTP integration tests for mesh, archive, faults and suggestions | the three scripts |
| 30 | `smartx-client/vitest.config.js`, `src/test-setup.js`, `src/part3.test.jsx`, `src/stream.test.jsx` | Add component tests for the topology page and command stream | `npx vitest run` |
| 31 | `docs/UPDATES_FROM_FEEDBACK.md` | Add log of updates made in response to Part 1 and Part 2 feedback | n/a |
| 32 | `docs/TECHNOLOGY_RECOMMENDATIONS.md` | Add technology recommendations and scaling path | n/a |
| 33 | `docs/PROJECT_REPORT_NOTES.md` | Add notes and evidence for the project completion report | n/a |
| 34 | `docs/TESTING_CHECKLIST.md`, `docs/COMMIT_PLAN.md` | Add testing checklist and commit plan | n/a |
| 35 | `README.md` | Rewrite README for Part 3 with data structure explanations, measured scaling and references | check it renders on GitHub |

If a step fails, do not skip it: fix it and commit the fix with its own message ("Fix ..."). That is normal history and it counts.
