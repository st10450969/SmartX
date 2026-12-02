function Rows({ title, rows }) {
  if (!rows || rows.length === 0) return null;

  return (
    <>
      <h3 className="sub-title">{title}</h3>
      <ul className="plain-list">
        {rows.map((r, i) => (
          <li key={`${r.from}-${r.to}-${i}`}>
            <span>{r.from}</span> → <strong>{r.to}</strong> <span className="muted">×{r.count}</span>
          </li>
        ))}
      </ul>
    </>
  );
}

// Shows what the suggestion engine has actually learned, so its advice is never a black box.
export default function PatternsPanel({ patterns }) {
  if (!patterns || patterns.error) return null;

  const empty = !patterns.afterAlerts.length && !patterns.nextSteps.length && !patterns.sequences.length && !patterns.alertsTogether.length;

  return (
    <div className="card">
      <h2 className="card-title">What the engine has learned</h2>
      <p className="muted">{patterns.actionsRecorded} actions and {patterns.alertsSeen} alerts observed. Older habits fade with a 10-minute half-life.</p>
      {empty ? (
        <p className="empty-state">Nothing yet. Patterns appear as you respond to alerts.</p>
      ) : (
        <>
          <Rows title="After a device alerts, you did" rows={patterns.afterAlerts} />
          <Rows title="Your usual next step" rows={patterns.nextSteps} />
          <Rows title="Two-step sequences" rows={patterns.sequences} />
          <Rows title="Devices that alert together" rows={patterns.alertsTogether} />
        </>
      )}
    </div>
  );
}
