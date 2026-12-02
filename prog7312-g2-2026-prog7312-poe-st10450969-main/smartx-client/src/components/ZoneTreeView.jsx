// Renders the zone hierarchy from /api/zones. ZoneNode calls itself for every child zone.
function ZoneNode({ node }) {
  return (
    <li>
      <div className="zone-row">
        <span className="zone-name">{node.name}</span>
        <span className="zone-count" title="Sensors in this zone and below">{node.totalSensors}</span>
      </div>

      {node.sensors.length > 0 && (
        <div className="zone-sensors">
          {node.sensors.map((mac) => (
            <span key={mac} className="tag">{mac}</span>
          ))}
        </div>
      )}

      {node.children.length > 0 && (
        <ul className="zone-list">
          {node.children.map((child) => (
            <ZoneNode key={child.name} node={child} />
          ))}
        </ul>
      )}
    </li>
  );
}

export default function ZoneTreeView({ zones }) {
  const roots = zones?.children ?? [];

  if (roots.length === 0) {
    return <p className="empty-state">No zones yet. They appear as you register sensors.</p>;
  }

  return (
    <ul className="zone-list zone-root">
      {roots.map((node) => (
        <ZoneNode key={node.name} node={node} />
      ))}
    </ul>
  );
}