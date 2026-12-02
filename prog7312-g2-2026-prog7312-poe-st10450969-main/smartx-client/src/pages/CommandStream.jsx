import { useCallback, useEffect, useState } from "react";
import Layout from "../components/Layout";
import SuggestionsPanel from "../components/SuggestionsPanel";
import FaultPanel from "../components/FaultPanel";
import PatternsPanel from "../components/PatternsPanel";
import { useAppState } from "../AppStateContext";
import {
  getStreamStatus,
  searchDevices,
  getDeviceHistory,
  issueCommand,
  undoCommand,
  redoCommand,
  getCommands,
  getSuggestions,
  getFaults,
  getPatterns,
  acknowledgeFault,
  applySuggestion,
  dismissSuggestion,
  sendPacket,
} from "../api";

const STATES = ["Normal", "Critical", "Disconnected", "NoData"];
const CATEGORIES = ["Environmental", "Power Consumption", "Actuator"];

function ago(ts) {
  if (!ts || ts.startsWith("0001")) return "no data yet";
  const secs = Math.max(0, Math.round((Date.now() - new Date(ts).getTime()) / 1000));
  return `${secs}s ago`;
}

export default function CommandStream() {
  const { stream, setStream } = useAppState();
  const [status, setStatus] = useState(null);
  const [devices, setDevices] = useState([]);
  const [history, setHistory] = useState([]);
  const [commands, setCommands] = useState([]);
  const [suggestions, setSuggestions] = useState([]);
  const [faults, setFaults] = useState(null);
  const [patterns, setPatterns] = useState(null);
  const [message, setMessage] = useState("");
  const [error, setError] = useState("");
  const [testMac, setTestMac] = useState("");
  const [testValue, setTestValue] = useState("100");

  const refresh = useCallback(async () => {
    try {
      const [s, d, c, sg, f, p] = await Promise.all([
        getStreamStatus(),
        searchDevices({ q: stream.q, category: stream.category, state: stream.state }),
        getCommands(),
        getSuggestions(),
        getFaults(),
        getPatterns(),
      ]);
      setStatus(s);
      setDevices(d);
      setCommands(c);
      setSuggestions(sg);
      setFaults(f);
      setPatterns(p);
      setHistory(stream.selectedMac ? await getDeviceHistory(stream.selectedMac, 30) : []);
      setError("");
    } catch {
      setError("Could not reach the API. Is SmartX.Api running?");
    }
  }, [stream]);

  useEffect(() => {
    const first = setTimeout(refresh, 0);
    const id = setInterval(refresh, 2000);
    return () => {
      clearTimeout(first);
      clearInterval(id);
    };
  }, [refresh]);

  const selected = stream.selectedMac;
  const activeMac = testMac || (devices[0] ? devices[0].mac : "");

  function updateFilter(field, value) {
    setStream({ ...stream, [field]: value });
  }

  function selectDevice(mac) {
    setStream({ ...stream, selectedMac: mac });
  }

  async function handleTrackedSearch() {
    await searchDevices({ q: stream.q, category: stream.category, state: stream.state, track: true });
    setMessage("Search recorded. The suggestion engine learns from what you look for.");
    refresh();
  }

  async function openTarget(target) {
    let next = { ...stream, q: "", category: "", state: "" };
    if (STATES.includes(target)) next.state = target;
    else if (CATEGORIES.includes(target)) next.category = target;
    else next.q = target;
    setStream(next);
    await searchDevices({ q: next.q, category: next.category, state: next.state, track: true });
    setMessage(`Showing ${target}.`);
  }

  async function handleCommand(mac, action) {
    const res = await issueCommand(mac, action);
    setMessage(res.error ? res.error : `${action} sent to ${mac}.`);
    refresh();
  }

  async function handleUndo() {
    const res = await undoCommand();
    setMessage(res.error ? res.error : `Undid ${res.action} on ${res.mac}; restored ${res.previousState}.`);
    refresh();
  }

  async function handleRedo() {
    const res = await redoCommand();
    setMessage(res.error ? res.error : `Redid ${res.action} on ${res.mac}.`);
    refresh();
  }

  async function handleAcknowledge(mac) {
    const res = await acknowledgeFault(mac);
    setMessage(res.error ? res.error : `Fault on ${mac} acknowledged.`);
    refresh();
  }

  async function handleApply(suggestion) {
    const res = await applySuggestion({ id: suggestion.id, target: suggestion.target, action: suggestion.action });
    setMessage(res.error ? res.error : `Applied: ${res.mac} switched ${res.action}. You can undo it below.`);
    refresh();
  }

  async function handleDismiss(suggestion) {
    await dismissSuggestion(suggestion.id);
    setMessage("Suggestion dismissed. The engine will trust that pattern less.");
    refresh();
  }

  async function handleSend(kind) {
    if (!activeMac || testValue === "") return;
    const base = Number(testValue);
    const value = kind === "spike" ? base * 4 : base;
    const res = await sendPacket(activeMac, value, "units");
    setMessage(res.error ? res.error : `Packet sent (${res.lane} lane).`);
    refresh();
  }

  async function handleBurst() {
    if (!activeMac) return;
    const base = Number(testValue) || 100;
    for (let i = 0; i < 10; i++) {
      await sendPacket(activeMac, base + (Math.random() * 6 - 3), "units");
      await new Promise((r) => setTimeout(r, 120));
    }
    setMessage("Sent 10 normal packets. The device now has a baseline.");
    refresh();
  }

  const values = history.map((h) => h.value);
  const maxValue = Math.max(1, ...values.map((v) => Math.abs(v)));
  const lane = status ? status.latency : null;

  return (
    <Layout>
      <h1 className="page-title">Real-Time Command Stream</h1>
      <p className="page-subtitle">Live device states, manual overrides with undo and redo, and suggested actions.</p>

      {error && <p className="error-text">{error}</p>}
      {message && <p className="info-text">{message}</p>}

      <div className="status-strip">
        <div className="stat">
          <span className="stat-value">{status ? status.standardQueueDepth : "-"}</span>
          <span className="stat-label">Standard queue</span>
        </div>
        <div className="stat">
          <span className="stat-value">{status ? status.criticalQueueDepth : "-"}</span>
          <span className="stat-label">Critical queue</span>
        </div>
        <div className="stat">
          <span className="stat-value">{status ? status.deviceCount : "-"}</span>
          <span className="stat-label">Devices</span>
        </div>
        <div className="stat">
          <span className="stat-value">{status ? status.activeFaults.length : "-"}</span>
          <span className="stat-label">Active faults</span>
        </div>
        <div className="stat" title="Average time a packet waited in the critical lane before being processed">
          <span className="stat-value">{lane ? `${lane.critical.averageWaitMs} ms` : "-"}</span>
          <span className="stat-label">Critical lane wait ({lane ? lane.critical.processed : 0} packets)</span>
        </div>
        <div className="stat" title="Average time a packet waited in the standard lane before being processed">
          <span className="stat-value">{lane ? `${lane.standard.averageWaitMs} ms` : "-"}</span>
          <span className="stat-label">Standard lane wait ({lane ? lane.standard.processed : 0} packets)</span>
        </div>
      </div>

      <div className="stream-grid">
        <div>
          <div className="card">
            <h2 className="card-title">Devices</h2>
            <div className="filters">
              <input placeholder="Search MAC or location" value={stream.q} onChange={(e) => updateFilter("q", e.target.value)} />
              <select value={stream.category} onChange={(e) => updateFilter("category", e.target.value)}>
                <option value="">All categories</option>
                {CATEGORIES.map((c) => <option key={c} value={c}>{c}</option>)}
              </select>
              <select value={stream.state} onChange={(e) => updateFilter("state", e.target.value)}>
                <option value="">All states</option>
                {STATES.map((s) => <option key={s} value={s}>{s}</option>)}
              </select>
              <button className="btn btn-primary" onClick={handleTrackedSearch}>Search</button>
            </div>

            {devices.length === 0 ? (
              <p className="empty-state">No devices match. Register sensors on the ingestion page first.</p>
            ) : (
              <div className="table-scroll">
                <table className="sensor-table">
                  <thead>
                    <tr>
                      <th>Device</th>
                      <th>State</th>
                      <th>Last reading</th>
                      <th>Relay</th>
                      <th>Actions</th>
                    </tr>
                  </thead>
                  <tbody>
                    {devices.map((d) => (
                      <tr key={d.mac} className={d.mac === selected ? "row-selected" : ""}>
                        <td>
                          {d.mac}
                          <div className="muted">{d.location} · {d.category}</div>
                        </td>
                        <td><span className={`state-badge state-${d.alertState}`}>{d.alertState}</span></td>
                        <td>
                          {d.lastValue.toFixed(1)} {d.unit}
                          <div className="muted">{ago(d.lastSeen)}</div>
                        </td>
                        <td>{d.relayState}</td>
                        <td>
                          <button className="btn btn-ghost btn-small" onClick={() => handleCommand(d.mac, "ON")}>ON</button>{" "}
                          <button className="btn btn-ghost btn-small" onClick={() => handleCommand(d.mac, "OFF")}>OFF</button>{" "}
                          <button className="btn btn-ghost btn-small" onClick={() => selectDevice(d.mac)}>History</button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </div>

          {selected && (
            <div className="card">
              <h2 className="card-title">History: {selected}</h2>
              {values.length === 0 ? (
                <p className="empty-state">No readings yet for this device.</p>
              ) : (
                <>
                  <div className="history-bars">
                    {history.map((h, i) => (
                      <div
                        key={i}
                        className="history-bar"
                        title={`${new Date(h.timestamp).toLocaleTimeString()}: ${h.value.toFixed(1)}`}
                        style={{ height: `${Math.max(4, (Math.abs(h.value) / maxValue) * 60)}px` }}
                      />
                    ))}
                  </div>
                  <p className="muted">
                    Newest {values.length} readings, oldest to newest, served from the AVL archive. Min {Math.min(...values).toFixed(1)}, max {Math.max(...values).toFixed(1)}.
                  </p>
                </>
              )}
            </div>
          )}
        </div>

        <div>
          <SuggestionsPanel suggestions={suggestions} onOpen={openTarget} onApply={handleApply} onDismiss={handleDismiss} />

          <FaultPanel faults={faults} onAcknowledge={handleAcknowledge} onSelect={selectDevice} />

          <div className="card">
            <h2 className="card-title">Command History</h2>
            {commands.length === 0 ? (
              <p className="empty-state">No manual commands yet.</p>
            ) : (
              <ul className="command-list">
                {commands.map((c) => (
                  <li key={c.id}>
                    <span>{c.action} → {c.mac}</span>
                    <span className="muted">was {c.previousState}</span>
                  </li>
                ))}
              </ul>
            )}
            <div className="test-row">
              <button className="btn btn-primary" onClick={handleUndo} disabled={commands.length === 0}>
                Undo last command
              </button>
              <button className="btn btn-ghost" onClick={handleRedo} disabled={!status || status.redoDepth === 0}>
                Redo
              </button>
            </div>
          </div>

          <div className="card">
            <h2 className="card-title">Simulate a Device</h2>
            <p className="muted">Sends packets to the API like a real device would. Send a burst first to build a baseline, then a spike.</p>
            <div className="test-row">
              <select value={activeMac} onChange={(e) => setTestMac(e.target.value)}>
                {devices.map((d) => <option key={d.mac} value={d.mac}>{d.mac}</option>)}
              </select>
              <input type="number" value={testValue} onChange={(e) => setTestValue(e.target.value)} style={{ width: "80px" }} />
            </div>
            <div className="test-row">
              <button className="btn btn-ghost btn-small" onClick={handleBurst}>Send 10 normal</button>
              <button className="btn btn-ghost btn-small" onClick={() => handleSend("normal")}>Send 1 normal</button>
              <button className="btn btn-ghost btn-small" onClick={() => handleSend("spike")}>Send spike (x4)</button>
            </div>
          </div>

          <PatternsPanel patterns={patterns} />
        </div>
      </div>
    </Layout>
  );
}
