// Places the mesh on concentric rings: the gateway in the middle, and every other node on the ring that
// matches its hop count (found by breadth-first search on the server). Offline or cut-off nodes, which have
// no hop count, go on an outer ring so they stay visible.
export function layoutNodes(nodes, width = 760, height = 560) {
  const cx = width / 2;
  const cy = height / 2;
  const byId = (a, b) => a.id.localeCompare(b.id);

  const placed = nodes.filter((n) => n.hops !== null && n.hops !== undefined);
  const stray = nodes.filter((n) => n.hops === null || n.hops === undefined).sort(byId);
  const maxHops = Math.max(0, ...placed.map((n) => n.hops));

  const rings = maxHops + (stray.length > 0 ? 1 : 0);
  const step = rings === 0 ? 0 : Math.min(120, (Math.min(width, height) / 2 - 45) / rings);

  const positions = {};
  const rowsByHops = {};
  placed.forEach((n) => (rowsByHops[n.hops] ??= []).push(n));

  Object.entries(rowsByHops).forEach(([hopsText, row]) => {
    const hops = Number(hopsText);
    row.sort(byId);
    row.forEach((n, i) => {
      if (hops === 0) {
        positions[n.id] = { x: cx, y: cy };
        return;
      }
      const angle = (2 * Math.PI * i) / row.length + hops * 0.55 - Math.PI / 2;
      positions[n.id] = { x: cx + hops * step * Math.cos(angle), y: cy + hops * step * Math.sin(angle) };
    });
  });

  stray.forEach((n, i) => {
    const angle = (2 * Math.PI * i) / stray.length - Math.PI / 2 + 0.3;
    const radius = (maxHops + 1) * step;
    positions[n.id] = { x: cx + radius * Math.cos(angle), y: cy + radius * Math.sin(angle) };
  });

  return positions;
}

export function shortLabel(id) {
  return id === "GATEWAY" ? "GW" : id.split(":").slice(-2).join(":");
}

// The same key for a link whichever way round its ends are written.
export function edgeKey(a, b) {
  return a < b ? `${a}|${b}` : `${b}|${a}`;
}
