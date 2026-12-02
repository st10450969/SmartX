import { edgeKey, layoutNodes, shortLabel } from "../topologyLayout";

const WIDTH = 760;
const HEIGHT = 560;

// Draws the mesh as an SVG: green links are the minimum spanning tree (the routes packets actually take),
// grey links are redundant paths kept in reserve, dashed red links have a failed node at one end, and the
// blue path is the selected node's route to the gateway.
export default function TopologyMap({ mesh, selected, onSelect, routePath = [] }) {
  const positions = layoutNodes(mesh.nodes, WIDTH, HEIGHT);

  const routeEdges = new Set();
  for (let i = 0; i + 1 < routePath.length; i++) routeEdges.add(edgeKey(routePath[i], routePath[i + 1]));

  return (
    <div className="map-wrap">
      <svg viewBox={`0 0 ${WIDTH} ${HEIGHT}`} className="topology-svg" role="group" aria-label="Mesh network map">
        {mesh.links.map((link) => {
          const a = positions[link.a];
          const b = positions[link.b];
          if (!a || !b) return null;

          const onRoute = routeEdges.has(edgeKey(link.a, link.b));
          const classes = ["edge"];
          if (link.inMst && link.active) classes.push("edge-mst");
          if (!link.active) classes.push("edge-down");
          if (onRoute) classes.push("edge-route");

          return (
            <g key={edgeKey(link.a, link.b)}>
              <line className={classes.join(" ")} x1={a.x} y1={a.y} x2={b.x} y2={b.y} />
              {(onRoute || (link.inMst && link.active)) && (
                <text className="edge-cost" x={(a.x + b.x) / 2} y={(a.y + b.y) / 2 - 4} textAnchor="middle">
                  {link.cost}
                </text>
              )}
            </g>
          );
        })}

        {mesh.nodes.map((node) => {
          const pos = positions[node.id];
          if (!pos) return null;

          const classes = ["node", `node-${node.isGateway ? "gateway" : node.status}`];
          if (node.id === selected) classes.push("node-selected");

          return (
            <g
              key={node.id}
              className={classes.join(" ")}
              transform={`translate(${pos.x}, ${pos.y})`}
              role="button"
              tabIndex={0}
              aria-label={`${node.isGateway ? "Gateway" : `Sensor ${shortLabel(node.id)}`}, ${node.status}${node.isCutVertex ? ", critical node" : ""}`}
              aria-pressed={node.id === selected}
              onClick={() => onSelect(node.id)}
              onKeyDown={(e) => {
                if (e.key === "Enter" || e.key === " ") {
                  e.preventDefault();
                  onSelect(node.id);
                }
              }}
            >
              {node.id === selected && <circle className="selected-ring" r="25" />}
              {node.isCutVertex && <circle className="cut-ring" r="21" />}
              {node.isGateway ? <rect className="node-shape" x="-16" y="-16" width="32" height="32" rx="6" /> : <circle className="node-shape" r="16" />}
              <text className="node-label" y="4" textAnchor="middle">{node.isGateway ? "GW" : shortLabel(node.id).split(":")[1]}</text>
              <text className="node-sub" y="36" textAnchor="middle">{node.isGateway ? "" : shortLabel(node.id)}</text>
            </g>
          );
        })}
      </svg>

      <ul className="map-legend" aria-label="Map legend">
        <li><span className="swatch swatch-online" /> Online</li>
        <li><span className="swatch swatch-offline" /> Offline</li>
        <li><span className="swatch swatch-unreachable" /> Cut off</li>
        <li><span className="swatch swatch-cut" /> Critical node</li>
        <li><span className="line-swatch line-mst" /> Spanning tree</li>
        <li><span className="line-swatch line-spare" /> Spare link</li>
        <li><span className="line-swatch line-route" /> Selected route</li>
      </ul>
    </div>
  );
}
