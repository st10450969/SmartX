import { useState } from "react";
import { compareTrees, queryArchive } from "../api";
import { hoursAgo, localInputToIso, toLocalInput } from "../timeUtils";

function Sparkline({ values }) {
  if (values.length < 2) return null;

  const min = Math.min(...values);
  const max = Math.max(...values);
  const span = max - min || 1;
  const points = values
    .map((v, i) => `${((i / (values.length - 1)) * 300).toFixed(1)},${(58 - ((v - min) / span) * 52).toFixed(1)}`)
    .join(" ");

  return (
    <svg viewBox="0 0 300 62" className="sparkline" role="img" aria-label="Readings in the selected window">
      <polyline points={points} fill="none" strokeWidth="1.6" />
    </svg>
  );
}

function fmt(n) {
  return n === null || n === undefined ? "-" : Number(n).toFixed(2).replace(/\.?0+$/, "");
}

// Asks the AVL-tree archive for one sensor's readings between two moments, and shows how little of the
// tree the search had to touch. Mounted with key={mac}, so it starts fresh for each sensor.
export default function ArchivePanel({ mac, range, onRangeChange }) {
  const [result, setResult] = useState(null);
  const [comparison, setComparison] = useState(null);
  const [error, setError] = useState("");
  const [loading, setLoading] = useState(false);

  async function runQuery(from, to) {
    const fromIso = localInputToIso(from);
    const toIso = localInputToIso(to);
    if (!fromIso || !toIso) {
      setError("Choose both a start and an end time.");
      return;
    }

    setLoading(true);
    try {
      const data = await queryArchive(mac, { from: fromIso, to: toIso, limit: 400 });
      if (data.error) {
        setError(data.error);
        setResult(null);
      } else {
        setError("");
        setResult(data);
      }
    } catch {
      setError("Could not reach the API. Is SmartX.Api running?");
    } finally {
      setLoading(false);
    }
  }

  function preset(hours) {
    const now = new Date();
    const next = { from: toLocalInput(hoursAgo(hours, now)), to: toLocalInput(now) };
    onRangeChange(next);
    runQuery(next.from, next.to);
  }

  async function runComparison() {
    try {
      const data = await compareTrees(mac);
      setComparison(data.error ? { error: data.error } : data);
    } catch {
      setComparison({ error: "Could not reach the API. Is SmartX.Api running?" });
    }
  }

  const values = result ? result.records.map((r) => r.value) : [];
  const unit = result && result.records.length > 0 ? result.records[0].unit : "";

  return (
    <div>
      <div className="filters">
        <label className="inline-field">From
          <input type="datetime-local" value={range.from} onChange={(e) => onRangeChange({ ...range, from: e.target.value })} />
        </label>
        <label className="inline-field">To
          <input type="datetime-local" value={range.to} onChange={(e) => onRangeChange({ ...range, to: e.target.value })} />
        </label>
        <button className="btn btn-primary" onClick={() => runQuery(range.from, range.to)} disabled={loading}>Query</button>
        <button className="btn btn-ghost btn-small" onClick={() => preset(1)}>Last hour</button>
        <button className="btn btn-ghost btn-small" onClick={() => preset(6)}>Last 6 hours</button>
        <button className="btn btn-ghost btn-small" onClick={() => preset(24)}>Last 24 hours</button>
      </div>

      {error && <p className="error-text">{error}</p>}

      {result && (
        <>
          <div className="status-strip">
            <div className="stat"><span className="stat-value">{result.totalInRange}</span><span className="stat-label">Readings in window</span></div>
            <div className="stat"><span className="stat-value">{fmt(result.stats.min)} to {fmt(result.stats.max)}</span><span className="stat-label">Range {unit}</span></div>
            <div className="stat"><span className="stat-value">{fmt(result.stats.average)}</span><span className="stat-label">Average {unit}</span></div>
            <div className="stat"><span className="stat-value">{result.nodesVisited} of {result.treeSize}</span><span className="stat-label">Tree nodes visited (height {result.treeHeight})</span></div>
          </div>

          <Sparkline values={values} />

          {result.totalInRange === 0 ? (
            <p className="empty-state">No readings in that window.</p>
          ) : (
            <div className="table-scroll archive-table">
              <table className="sensor-table">
                <thead>
                  <tr><th>Time</th><th>Value</th></tr>
                </thead>
                <tbody>
                  {result.records.slice(-12).reverse().map((r) => (
                    <tr key={r.timestamp}>
                      <td>{new Date(r.timestamp).toLocaleString()}</td>
                      <td>{fmt(r.value)} {r.unit}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
              <p className="muted">
                Newest 12 of {result.returned} returned ({result.totalInRange} matched; long windows are thinned evenly).
              </p>
            </div>
          )}
        </>
      )}

      <div className="compare-box">
        <button className="btn btn-ghost btn-small" onClick={runComparison}>Compare AVL tree with a plain BST</button>
        {comparison && comparison.error && <span className="muted"> {comparison.error}</span>}
        {comparison && !comparison.error && (
          <div className="table-scroll">
            <table className="sensor-table">
              <thead>
                <tr><th>Structure</th><th>Height</th><th>Nodes visited for the newest 10%</th></tr>
              </thead>
              <tbody>
                <tr><td>AVL tree (used)</td><td>{comparison.avlHeight}</td><td>{comparison.avlVisited}</td></tr>
                <tr><td>Plain BST</td><td>{comparison.bstHeight}</td><td>{comparison.bstVisited}</td></tr>
                <tr><td>Linear scan</td><td>-</td><td>{comparison.linearVisited}</td></tr>
              </tbody>
            </table>
            <p className="muted">
              {comparison.readings} readings arriving in time order. A plain BST degenerates into a chain (height {comparison.bstHeight}); the AVL tree rebalances and stays at height {comparison.avlHeight}.
              {comparison.sameResults ? " Both return identical readings." : ""}
            </p>
          </div>
        )}
      </div>
    </div>
  );
}
