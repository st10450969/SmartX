export default function SuggestionsPanel({ suggestions, onOpen, onApply, onDismiss }) {
  return (
    <div className="card">
      <h2 className="card-title">Suggested Actions</h2>
      {suggestions.length === 0 ? (
        <p className="empty-state">
          Nothing to suggest yet. Insights appear when a device faults or drifts, and actions appear as the console learns what you do.
        </p>
      ) : (
        suggestions.map((s) => (
          <div key={s.id} className="suggestion">
            <div className="suggestion-head">
              <span className={`suggestion-type ${s.type === "Automated Insight" ? "type-insight" : "type-action"}`}>
                {s.type}
              </span>
              <span className="confidence">{Math.round(s.confidence * 100)}% confidence</span>
            </div>
            <p className="suggestion-text">{s.text}</p>
            {s.reason && <p className="muted">Based on: {s.reason}</p>}
            <div className="suggestion-actions">
              {s.action && (
                <button className="btn btn-primary btn-small" onClick={() => onApply(s)}>
                  Apply: switch {s.target.slice(-5)} {s.action}
                </button>
              )}
              {s.target && (
                <button className="btn btn-ghost btn-small" onClick={() => onOpen(s.target)}>
                  Open {s.target}
                </button>
              )}
              {s.type === "Suggested Action" && (
                <button className="btn btn-ghost btn-small" onClick={() => onDismiss(s)}>Dismiss</button>
              )}
            </div>
          </div>
        ))
      )}
    </div>
  );
}
