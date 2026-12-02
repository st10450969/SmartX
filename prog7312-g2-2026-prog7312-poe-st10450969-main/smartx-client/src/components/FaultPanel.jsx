function shortTime(iso) {
  return new Date(iso).toLocaleTimeString();
}

// The whole life of a fault: raised, acknowledged by an operator, resolved when the device recovers.
export default function FaultPanel({ faults, onAcknowledge, onSelect }) {
  if (!faults || faults.error) return null;

  return (
    <div className="card">
      <h2 className="card-title">Fault Lifecycle</h2>

      <div className="mini-stats">
        <span><strong>{faults.raised}</strong> raised</span>
        <span><strong>{faults.resolved}</strong> resolved</span>
        <span title="Repeat alerts for a fault that is already being tracked"><strong>{faults.suppressedDuplicates}</strong> duplicates suppressed</span>
      </div>

      {faults.active.length === 0 ? (
        <p className="empty-state">No active faults.</p>
      ) : (
        <ul className="fault-list">
          {faults.active.map((f) => (
            <li key={f.mac}>
              <button className="fault-chip" onClick={() => onSelect(f.mac)} title="Show this device's history">{f.mac}</button>
              <span className="muted">{f.kind}</span>
              {f.acknowledged ? (
                <span className="tag">Acknowledged</span>
              ) : (
                <button className="btn btn-ghost btn-small" onClick={() => onAcknowledge(f.mac)}>Acknowledge</button>
              )}
            </li>
          ))}
        </ul>
      )}

      {faults.timeline.length > 0 && (
        <ul className="timeline">
          {faults.timeline.slice(0, 8).map((e) => (
            <li key={`${e.at}-${e.mac}-${e.event}`}>
              <span className="muted">{shortTime(e.at)}</span>
              <span className={`ev ev-${e.event}`}>{e.event}</span>
              <span>{e.mac.slice(-5)}</span>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
