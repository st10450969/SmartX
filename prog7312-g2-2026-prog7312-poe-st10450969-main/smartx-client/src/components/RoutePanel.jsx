import { edgeKey, shortLabel } from "../topologyLayout";

function costText(value) {
  return value === undefined || value === null ? "-" : Number(value).toFixed(1).replace(/\.0$/, "");
}

export default function RoutePanel({ route, links }) {
  if (!route) {
    return (
      <p className="empty-state">
        Select a node on the map, or track one by MAC address, to see how its packets reach the gateway.
      </p>
    );
  }

  const linkCost = new Map(links.map((l) => [edgeKey(l.a, l.b), l.cost]));
  const path = route.mstRoute ? route.mstRoute.path : [];
  const hops = path.slice(0, -1).map((from, i) => ({
    from,
    to: path[i + 1],
    cost: linkCost.get(edgeKey(from, path[i + 1])),
  }));

  return (
    <div>
      <div className="route-head">
        <strong>{route.id === "GATEWAY" ? "Gateway" : shortLabel(route.id)}</strong>
        <span className={`state-badge node-badge-${route.status}`}>{route.status}</span>
        {route.hops !== null && route.hops !== undefined && <span className="muted">{route.hops} hop{route.hops === 1 ? "" : "s"} from the gateway</span>}
      </div>

      <p className={`route-message ${route.rerouted ? "route-rerouted" : ""}`}>{route.message}</p>

      {hops.length > 0 && (
        <div className="table-scroll">
          <table className="sensor-table">
            <thead>
              <tr><th>Step</th><th>From</th><th>To</th><th>Link cost</th></tr>
            </thead>
            <tbody>
              {hops.map((h, i) => (
                <tr key={`${h.from}-${h.to}`}>
                  <td>{i + 1}</td>
                  <td>{shortLabel(h.from)}</td>
                  <td>{shortLabel(h.to)}</td>
                  <td>{costText(h.cost)}</td>
                </tr>
              ))}
              <tr className="row-total">
                <td colSpan="3">Total through the spanning tree</td>
                <td>{costText(route.mstRoute.cost)}</td>
              </tr>
            </tbody>
          </table>
        </div>
      )}

      {route.mstRoute && (
        <div className="status-strip route-compare">
          <div className="stat"><span className="stat-value">{costText(route.mstRoute.cost)}</span><span className="stat-label">Spanning-tree route</span></div>
          <div className="stat"><span className="stat-value">{costText(route.shortestRoute?.cost)}</span><span className="stat-label">Cheapest possible path</span></div>
          <div className="stat"><span className="stat-value">{costText(route.baselineRoute?.cost)}</span><span className="stat-label">Designed route (all nodes up)</span></div>
        </div>
      )}

      {route.nextHops.length > 0 && (
        <>
          <h3 className="sub-title">Where it can hop next</h3>
          <div className="table-scroll">
            <table className="sensor-table">
              <thead>
                <tr><th>Next hop</th><th>Link</th><th>From there to the gateway</th><th>Total</th></tr>
              </thead>
              <tbody>
                {route.nextHops.map((h) => (
                  <tr key={h.node}>
                    <td>{h.node === "GATEWAY" ? "Gateway" : shortLabel(h.node)}</td>
                    <td>{costText(h.linkCost)}</td>
                    <td>{costText(h.costToGateway)}</td>
                    <td>{costText(h.total)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}

      {route.recoveryHints.length > 0 && (
        <p className="route-message">
          Restoring {route.recoveryHints.map((h) => `${shortLabel(h.node)} (route cost ${costText(h.costIfRestored)})`).join(" or ")} would reconnect this node.
        </p>
      )}
    </div>
  );
}
