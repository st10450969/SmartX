# Testing checklist

Work top to bottom. Stop at the first failure and fix it before moving on; each item says what a pass looks like.

## A. Before applying anything
- [ ] `git status` is clean (everything committed), so you can always go back.
- [ ] You know your API port (`Now listening on` line) matches `BASE_URL` in `smartx-client/src/api.js` (5279).

## B. Build and automated checks (after all code commits)
- [ ] `cd SmartX.Api && dotnet build` shows **0 errors**.
- [ ] `dotnet run --project tests/Harness` ends with **`39 passed, 0 failed`**.
- [ ] `cd smartx-client && npm install && npm run lint && npm run build` has no errors.
- [ ] (Optional) install vitest, then `npx vitest run` shows **39 passed**.
- [ ] Start the API, then run `python tests/http/test_mesh_and_archive.py` ends with `FAILURES: 0`. **Restart the API before each of the next two scripts**, then `test_stream_upgrades.py` and `test_suggestion_engine.py` each end with `FAILURES: 0`.

## C. Network Topology page (manual)
Restart the API, start the client, log in as `admin` / `admin123`, open **Network Topology**.
- [ ] It says "No mesh links yet". Click **Build demo network**: a message reports 12 sensors, 20 links, 17,280 readings.
- [ ] The map shows 13 nodes on rings with the gateway in the centre; the summary shows **13 online, 0 offline, 0 cut off, 1 subnet, 1 critical node**, and the spanning tree saves about **61%** (25 vs 64).
- [ ] Click the node ending `10:0C`. Its route is drawn in blue, the Routing panel lists 10 steps with costs and a total of **20**, and the comparison shows **17** as the cheapest possible path.
- [ ] Switch the algorithm to **Kruskal**: the total saving figure is unchanged.
- [ ] Select `10:03`, click **Simulate failure**. Select `10:04`: the panel says it was **rerouted** and the cost goes from 6 to 8. Click **Bring online** on `10:03`; the reroute message disappears.
- [ ] Select `10:0B`, **Simulate failure**. `10:0C` turns orange and shows **Cut off**, two subnets are listed, and its route panel says restoring `10:0B` would reconnect it. **Bring online** restores everything.
- [ ] Type `aa:bb:cc:00:10:05` into **Track a node by MAC** and press Enter: that node is selected. Type a MAC that does not exist: "…is not part of the network".
- [ ] Select a sensor, click **Last 6 hours**, then **Query**: about 360 readings in the window, "Tree nodes visited" a few hundred of 1440, and a chart. Choose a 2-hour window by hand: about 120 readings, about 130 nodes visited.
- [ ] Click **Compare AVL tree with a plain BST**: AVL height about 11, plain BST **1440**.
- [ ] Leave the page (open Command Stream) and come back: the selected node and time range are still there.

## D. Command Stream upgrades (manual)
Register two sensors on the ingestion page (or use two demo sensors). On **Command Stream**, call them A and B.
The order matters: learned suggestions are shown for a device **while it is faulted**, and actions only count within two minutes of its alert.
- [ ] Select device A, **Send 10 normal**, then **Send spike (x4)**: the message says *critical lane*, A turns Critical, and **Fault Lifecycle** shows the fault as raised.
- [ ] The critical lane wait shows well under 1 ms and the standard lane over 100 ms.
- [ ] Click **Acknowledge**: the fault shows "Acknowledged" (it is still active).
- [ ] **While A is still faulted**, click **ON** on device B twice, then type B's MAC in the search box and click **Search**. The Suggested Actions panel now shows "…you went on to check B (3 of 3 times)" and "…you switched B ON (2 of 2 commands)" with an **Apply** button.
- [ ] Click **Undo last command** twice (B returns to OFF; undo is not counted as a pattern), then **Redo** once (B is ON again) and **Undo** once more.
- [ ] **Send 1 normal** to A: the fault disappears and the timeline reads Resolved, Acknowledged, Raised (newest first).
- [ ] **Send spike (x4)** to A again: the "switched B ON" suggestion appears **immediately**, before you do anything. Click **Apply**: B switches ON; **Undo last command** reverses it.
- [ ] **Dismiss** one of the suggestions three times: it disappears.
- [ ] The "What the engine has learned" panel lists the learned patterns.

## E. Part 1 regression (manual)
- [ ] Register a sensor with a `.log` file and document type Log: one request, success message says the file is stored encrypted.
- [ ] Rename a text file to `.png` and try again: "Not registered…" and no sensor appears.
- [ ] `SmartX.Api/uploads` contains only unreadable `.bin` files; the file link in the table downloads the original.
- [ ] Log readings 100, 130, 90: ▲ +30, ▼ -40. Six readings near 100, then 900: the narration panel shows **Spike**.

## F. Docker (only if you will demonstrate it)
- [ ] Docker Desktop is running. `docker compose up --build` completes and both URLs load. Build the demo network and click a node.

## G. Submission
- [ ] At least 25 commits with clear messages (see `docs/COMMIT_PLAN.md`); `README.md` renders correctly on GitHub.
- [ ] `docs/UPDATES_FROM_FEEDBACK.md` is in the repository and the PDF report is ready.
- [ ] The video shows each pillar working and one failure being handled.
