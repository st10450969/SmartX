import { useCallback, useEffect, useState } from "react";
import Layout from "../components/Layout";
import TopologyMap from "../components/TopologyMap";
import RoutePanel from "../components/RoutePanel";
import ArchivePanel from "../components/ArchivePanel";
import { useAppState } from "../AppStateContext";
import { getMesh, getRoute, resetMesh, seedMesh, setNodeStatus } from "../api";
import { shortLabel } from "../topologyLayout";

export default function NetworkTopology() {
  const { topology, setTopology } = useAppState();
  const [mesh, setMesh] = useState(null);
  const [route, setRoute] = useState(null);
  const [message, setMessage] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [trackText, setTrackText] = useState("");

  const refresh = useCallback(async () => {
    try {
      const snapshot = await getMesh(topology.algorithm);
      setMesh(snapshot);

      if (topology.selected) {
        const found = await getRoute(topology.selected, topology.algorithm);
        setRoute(found.error ? null : found);
      } else {
        setRoute(null);
      }
      setError("");
    } catch {
      setError("Could not reach the API. Is SmartX.Api running?");
    }
  }, [topology.algorithm, topology.selected]);

  useEffect(() => {
    const first = setTimeout(refresh, 0);
    const id = setInterval(refresh, 3000);
    return () => {
      clearTimeout(first);
      clearInterval(id);
    };
  }, [refresh]);

  function select(id) {
    setTopology({ ...topology, selected: id });
  }

  async function run(action, success) {
    setBusy(true);
    try {
      const result = await action();
      setMessage(result.error ? result.error : success(result));
      await refresh();
    } catch {
      setError("Could not reach the API. Is SmartX.Api running?");
    } finally {
      setBusy(false);
    }
  }

  const handleSeed = () =>
    run(() => seedMesh(1440), (r) => `Demo network built: ${r.sensors} sensors, ${r.links} links and ${r.totalReadings.toLocaleString()} readings loaded into the AVL archive.`);

  const handleReset = () => run(resetMesh, () => "Links cleared. Registered sensors and their readings are untouched.");

  function handleTrack(e) {
    e.preventDefault();
    const wanted = trackText.trim().toUpperCase();
    if (!wanted) return;

    const match = mesh && mesh.nodes.find((n) => n.id.toUpperCase() === wanted || (wanted === "GW" && n.isGateway));
    if (!match) {
      setMessage(`${wanted} is not part of the network.`);
      return;
    }
    setMessage("");
    select(match.id);
  }

  const selectedNode = mesh && topology.selected ? mesh.nodes.find((n) => n.id === topology.selected) : null;
  const summary = mesh ? mesh.summary : null;
  const hasLinks = mesh ? mesh.links.length > 0 : false;

  return (
    <Layout>
      <h1 className="page-title">Network Topology &amp; Mesh Routing</h1>
      <p className="page-subtitle">
        The ESP32 mesh as a graph: breadth-first search finds who is reachable, a minimum spanning tree picks the power-efficient routes, and an AVL tree keeps each sensor&apos;s history searchable by time.
      </p>

      {error && <p className="error-text">{error}</p>}
      {message && <p className="info-text">{message}</p>}

      {summary && (
        <div className="status-strip">
          <div className="stat"><span className="stat-value">{summary.online}</span><span className="stat-label">Nodes online</span></div>
          <div className="stat"><span className="stat-value">{summary.offline}</span><span className="stat-label">Offline</span></div>
          <div className="stat"><span className="stat-value">{summary.unreachable}</span><span className="stat-label">Cut off from gateway</span></div>
          <div className="stat"><span className="stat-value">{summary.subnets.length}</span><span className="stat-label">Subnets</span></div>
          <div className="stat"><span className="stat-value">{summary.cutVertices.length}</span><span className="stat-label">Critical nodes</span></div>
          <div className="stat" title="Cost of every active link versus the spanning tree alone">
            <span className="stat-value">{summary.savingPercent}%</span>
            <span className="stat-label">Saved by the spanning tree ({summary.mstCost} vs {summary.networkCost})</span>
          </div>
        </div>
      )}

      {mesh && !hasLinks ? (
        <div className="card">
          <h2 className="card-title">No mesh links yet</h2>
          <p className="muted">
            Build the demo network to see the topology: 12 sensors across two facilities, 20 radio links, and a day of readings per sensor. It also registers the demo sensors, so they appear on the other two pages.
          </p>
          <button className="btn btn-primary" onClick={handleSeed} disabled={busy}>{busy ? "Building…" : "Build demo network"}</button>
        </div>
      ) : (
        mesh && (
          <div className="topology-grid">
            <div className="card">
              <h2 className="card-title">Network map</h2>
              <TopologyMap mesh={mesh} selected={topology.selected} onSelect={select} routePath={route && route.mstRoute ? route.mstRoute.path : []} />
            </div>

            <div>
              <div className="card">
                <h2 className="card-title">Controls</h2>
                <label className="inline-field">Spanning-tree algorithm
                  <select value={topology.algorithm} onChange={(e) => setTopology({ ...topology, algorithm: e.target.value })}>
                    <option value="prim">Prim (binary heap)</option>
                    <option value="kruskal">Kruskal (union-find)</option>
                  </select>
                </label>

                <form className="track-form" onSubmit={handleTrack}>
                  <input
                    list="node-ids"
                    placeholder="Track a node by MAC, e.g. AA:BB:CC:00:10:0C"
                    aria-label="Track a node by MAC address"
                    value={trackText}
                    onChange={(e) => setTrackText(e.target.value)}
                  />
                  <datalist id="node-ids">
                    {mesh.nodes.map((n) => <option key={n.id} value={n.id} />)}
                  </datalist>
                  <button type="submit" className="btn btn-ghost btn-small">Track</button>
                </form>

                <div className="test-row">
                  <button className="btn btn-ghost btn-small" onClick={handleSeed} disabled={busy}>Rebuild demo network</button>
                  <button className="btn btn-ghost btn-small" onClick={handleReset} disabled={busy}>Clear links</button>
                </div>
              </div>

              <div className="card">
                <h2 className="card-title">Selected node</h2>
                {selectedNode ? (
                  <>
                    <p className="node-facts">
                      <strong>{selectedNode.isGateway ? "Gateway" : selectedNode.id}</strong>
                      <span className={`state-badge node-badge-${selectedNode.status}`}>{selectedNode.status}</span>
                    </p>
                    {selectedNode.location && <p className="muted">{selectedNode.location} · {selectedNode.category}</p>}
                    {selectedNode.isCutVertex && <p className="warn-text">Critical node: if it fails, part of the network is cut off.</p>}
                    {!selectedNode.isGateway && (
                      <div className="test-row">
                        {selectedNode.status === "offline" ? (
                          <button className="btn btn-primary btn-small" onClick={() => run(() => setNodeStatus(selectedNode.id, true), () => `${shortLabel(selectedNode.id)} is back online.`)} disabled={busy}>Bring online</button>
                        ) : (
                          <button className="btn btn-ghost btn-small" onClick={() => run(() => setNodeStatus(selectedNode.id, false), () => `${shortLabel(selectedNode.id)} taken offline. Watch the routes adapt.`)} disabled={busy}>Simulate failure</button>
                        )}
                      </div>
                    )}
                  </>
                ) : (
                  <p className="empty-state">Click a node on the map.</p>
                )}
              </div>

              <div className="card">
                <h2 className="card-title">Subnets</h2>
                <ul className="plain-list">
                  {summary.subnets.map((s, i) => (
                    <li key={s.members[0]}>
                      <strong>{s.hasGateway ? "Main network" : `Isolated group ${i}`}</strong>
                      <span className="muted"> {s.size} node{s.size === 1 ? "" : "s"}{!s.hasGateway ? `: ${s.members.map(shortLabel).join(", ")}` : ""}</span>
                    </li>
                  ))}
                </ul>
                {summary.cutVertices.length > 0 && (
                  <p className="muted">Critical nodes (found by depth-first search): {summary.cutVertices.map(shortLabel).join(", ")}</p>
                )}
              </div>
            </div>
          </div>
        )
      )}

      {mesh && hasLinks && (
        <>
          <div className="card">
            <h2 className="card-title">Routing path</h2>
            <RoutePanel route={route} links={mesh.links} />
          </div>

          <div className="card">
            <h2 className="card-title">Telemetry history (AVL tree)</h2>
            {selectedNode && !selectedNode.isGateway ? (
              <ArchivePanel
                key={selectedNode.id}
                mac={selectedNode.id}
                range={{ from: topology.from, to: topology.to }}
                onRangeChange={(next) => setTopology({ ...topology, from: next.from, to: next.to })}
              />
            ) : (
              <p className="empty-state">Select a sensor to search its stored readings by time range.</p>
            )}
          </div>
        </>
      )}
    </Layout>
  );
}
