# Updates made in response to feedback (Parts 1 and 2)

This file lists what was changed after each marked submission, where the change lives, and how it was checked.
Marks are shown so the link between a comment and a change is clear.

## Part 1 feedback (83/100)

| Marker comment (area, mark) | What changed | Where | How it was checked |
|---|---|---|---|
| Ingestion: deeper validation (9/10) | MAC format, required location, valid zone path, allowed category and duplicate MACs (case-insensitive) are checked on the server; the client mirrors them and formats the MAC as you type. Readings need a finite number and a unit, and a sensor keeps the unit of its first reading | `Program.cs` (`PrepareRecord`), `TelemetryIngestor.cs`, `validation.js` | HTTP tests; component tests for each message |
| Generics and operator overloading should sit inside the telemetry workflow (8/10) | Every payload type (float, int, bool) goes through one generic `Ingest<T>`. `SensorReading` gained `-` and the comparison operators: `+` totals readings, `-` gives the change since the last reading, `>` gives its direction, and mixed units are refused | `TelemetryIngestor.cs`, `SensorReading.cs` | HTTP tests for all three packet types, delta, direction and unit mismatch |
| Arrays and recursion need a student-built data structure (6/10); collections (4/5) | `RingBuffer<T>` (custom) is the reading window; `ZoneTree` (custom, recursive) holds the zone hierarchy and finds a silent sensor's neighbours; the jagged history array now grows with the number of sensors. Part 3 adds a custom heap, union-find, BST and AVL tree | `RingBuffer.cs`, `ZoneTree.cs`, `TelemetryHistoryStore.cs`, `Structures/` | Harness tests against brute-force references |
| Media: classify, upload, download with validation and encryption (7/10) | Document types, allowed extensions, a 5 MB limit and a file-signature check. Files are encrypted at rest and decrypted on download. Registration and file travel in **one** request, so a rejected file registers nothing | `UploadVault.cs`, `Program.cs`, `api.js` | Tests that a rejected file leaves no sensor and no file; that plaintext is not on disk; and that 10 parallel registrations of one MAC leave exactly one sensor and no orphan file |
| Engagement: clearer link to the researched strategy (8/10) | The narration panel states the strategy, shows live counts for each of the four states, and explains a silent sensor by comparing it with its neighbours found through the zone tree | `NarrationFeed.jsx`, `AnomalyNarrator.cs` | Component tests; HTTP tests of device-level versus sub-zone-level faults |
| README: configuration, edge cases, troubleshooting (4/5) | Configuration table, troubleshooting list, testing steps and a limitations section | `README.md` | Re-read against the code |
| Research document: more depth and in-text citations | **Not changed.** I decided to keep the research document as submitted | none | n/a |

### Bugs found and fixed while making the changes above

- **Narration missed spikes.** The newest reading was counted inside its own baseline, so with fewer than about 11 readings a spike could not reach 3 standard deviations. It is now compared with the readings before it.
- **The jagged history array overwrote sensors** beyond the tenth. It now grows.
- **Shared state was unguarded** while the dashboard polled during writes. Locks were added to the stores and the zone tree.

## Part 2 feedback (88/100)

| Criterion (score) | Marker comment | What changed | Where | How it was checked |
|---|---|---|---|---|
| Main menu and state (30/30) | none | The third pillar is now enabled; page state (selected node, time range, filters) lives above the router, so it survives navigation | `AppStateContext.jsx`, `LandingMenu.jsx`, `Header.jsx`, `App.jsx` | Component test that the selection survives leaving and returning |
| Stacks and queues (13/15) | Top band: priority queues "without latency", stack "flawlessly" | The critical lane **wakes the worker the instant a packet arrives** instead of waiting for the 250 ms timer, and the dashboard shows each lane's average and maximum wait. Undo is paired with **redo** | `StreamPipeline.cs`, `StreamWorker.cs`, `CommandStream.jsx` | HTTP test: critical average wait under 1 ms versus over 100 ms for the standard lane; undo and redo sequences |
| Dictionaries (13/15) | Top band: timelines "load instantly via highly optimised sorted structures" | Device history is served from the AVL archive in O(log n + k); long-range queries are available through the same tree | `TelemetryArchive.cs`, `AvlTree.cs`, `StreamPipeline.cs` | Harness: 100,000 sorted inserts keep height 17; `Latest(30)` visits 42 nodes |
| Sets (8/10) | "Active-state deduplication and its complete lifecycle are not developed enough" | `FaultTracker`: raised, acknowledged, resolved, with duplicate suppression, a duplicates counter and an ordered timeline. The dashboard has an Acknowledge button and a lifecycle panel | `FaultTracker.cs`, `FaultPanel.jsx` | HTTP tests: 8 critical packets create 1 fault and 7 suppressed duplicates; timeline order Resolved, Acknowledged, Raised |
| Suggestion engine (24/30) | "Pattern analysis and end-to-end recommendation execution could be developed further" | Four pattern types with time decay (follow-ups, two-step sequences, alert correlation, early warning); suggestions carry their reason and can be **applied in one click** through the normal, undoable command path; accepting and dismissing feed back into confidence; a panel shows what has been learned | `RecommendationEngine.cs`, `SuggestionsPanel.jsx`, `PatternsPanel.jsx`, `StreamEndpoints.cs` | HTTP tests: incident 1 teaches, incident 2 suggests immediately, applying works and is undoable, confidence rises on accept, three dismissals hide a suggestion |
| GitHub (0) | none | Commit history continues with small, described commits | repository | n/a |

### Bugs found and fixed while making the changes above

- **A fault could hide itself.** A spike was added to the device's own baseline, so the next identical reading looked normal and the fault silently closed. Critical readings are now kept out of the baseline; a level held for 10 readings in a row is accepted as a new normal.
- **The suggestion engine missed early alerts.** It was created the first time someone asked for suggestions, so alerts before that were never learned from. It is now created at startup.
- **Correlation counts were inflated.** A device that alerted three times in a minute counted three times. Each device now counts once per event.
- **Atomic registration race.** The duplicate check and the add were separate steps; they now happen together under one lock, and a file saved for a request that lost the race is deleted.
