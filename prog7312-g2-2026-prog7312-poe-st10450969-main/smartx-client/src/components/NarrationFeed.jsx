import { useEffect, useState } from "react";
import { getNarrations } from "../api";

const STATES = {
  spike: { label: "Spike", color: "#f87171", meaning: "far outside its recent range" },
  returnToRange: { label: "Returning", color: "#facc15", meaning: "back to normal after a spike" },
  withinRange: { label: "Normal", color: "#22c55e", meaning: "reporting as expected" },
  silence: { label: "Silent", color: "#94a3b8", meaning: "has stopped reporting" },
};

export default function NarrationFeed() {
  const [entries, setEntries] = useState([]);
  const [loadError, setLoadError] = useState("");

  useEffect(() => {
    load();
    const interval = setInterval(load, 5000);
    return () => clearInterval(interval);
  }, []);

  function load() {
    getNarrations()
      .then((data) => {
        setEntries(Array.isArray(data) ? data : []);
        setLoadError("");
      })
      .catch(() => setLoadError("Could not reach the API. Is SmartX.Api running?"));
  }

  const counts = entries.reduce((totals, { narration }) => {
    totals[narration.state] = (totals[narration.state] ?? 0) + 1;
    return totals;
  }, {});

  return (
    <div className="card">
      <div className="narration-card-head">
        <h2 className="card-title">Anomaly Narration</h2>
        <button className="btn btn-ghost" onClick={load}>Refresh</button>
      </div>

      <p className="strategy-note">
        Each sensor is described in a sentence first. The small chart underneath is only the supporting evidence,
        and a silent sensor, which a chart cannot show, is explained by comparing it with its neighbours in the same zone.
      </p>

      <div className="legend">
        {Object.entries(STATES).map(([key, state]) => (
          <span key={key} className="legend-item" title={state.meaning}>
            <span className="legend-dot" style={{ background: state.color }} />
            {state.label} <strong>{counts[key] ?? 0}</strong>
          </span>
        ))}
      </div>

      {loadError && <p className="error-text">{loadError}</p>}

      {entries.length === 0 ? (
        <p className="empty-state">No sensors registered yet. Narration appears here once data starts flowing.</p>
      ) : (
        <div className="narration-list">
          {entries.map(({ sensor, narration }) => {
            const style = STATES[narration.state] || STATES.withinRange;
            const readings = narration.recentReadings || [];
            const max = Math.max(1, ...readings.map((v) => Math.abs(v)));
            return (
              <div key={sensor.macAddress} className="narration-item">
                <div className="narration-header">
                  <span className="narration-badge" style={{ background: style.color }}>{style.label}</span>
                  <span className="narration-mac">{sensor.macAddress}</span>
                </div>
                <p className="narration-text">{narration.narration}</p>
                {readings.length > 0 && (
                  <div className="mini-chart" title="Recent readings (supporting evidence)">
                    {readings.map((v, i) => (
                      <div
                        key={i}
                        className="mini-bar"
                        style={{ height: `${Math.max(4, (Math.abs(v) / max) * 32)}px` }}
                      />
                    ))}
                  </div>
                )}
              </div>
            );
          })}
        </div>
      )}
    </div>
  );
}