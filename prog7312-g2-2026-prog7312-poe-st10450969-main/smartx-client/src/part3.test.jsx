import { render, screen, waitFor, within, cleanup } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

vi.mock("./api", () => ({
  getMesh: vi.fn(), getRoute: vi.fn(), seedMesh: vi.fn(), resetMesh: vi.fn(), setNodeStatus: vi.fn(),
  queryArchive: vi.fn(), compareTrees: vi.fn(),
  login: vi.fn(), logout: vi.fn(), isLoggedIn: () => true,
}));

import * as api from "./api";
import { AuthProvider } from "./AuthContext";
import { AppStateProvider } from "./AppStateContext";
import NetworkTopology from "./pages/NetworkTopology";
import TopologyMap from "./components/TopologyMap";
import RoutePanel from "./components/RoutePanel";
import ArchivePanel from "./components/ArchivePanel";
import Header from "./components/Header";
import LandingMenu from "./pages/LandingMenu";
import { layoutNodes, edgeKey, shortLabel } from "./topologyLayout";
import { hoursAgo, localInputToIso, toLocalInput } from "./timeUtils";

const P = "AA:BB:CC:00:10:";
const node = (id, status = "online", hops = 1, extra = {}) => ({ id, label: id, location: "Plant/Zone 1", category: "Environmental", status, hops, isCutVertex: false, isGateway: false, ...extra });
const gateway = node("GATEWAY", "online", 0, { label: "Gateway", isGateway: true, location: null, category: null });
const mesh = (overrides = {}) => ({
  nodes: [gateway, node(P + "01", "online", 1), node(P + "02", "online", 2), node(P + "0B", "online", 3, { isCutVertex: true }), node(P + "0C", "online", 4)],
  links: [
    { a: "GATEWAY", b: P + "01", cost: 2, active: true, inMst: true },
    { a: P + "01", b: P + "02", cost: 1, active: true, inMst: true },
    { a: P + "02", b: P + "0B", cost: 5, active: true, inMst: true },
    { a: P + "0B", b: P + "0C", cost: 1, active: true, inMst: true },
    { a: "GATEWAY", b: P + "02", cost: 9, active: true, inMst: false },
  ],
  mst: { algorithm: "Prim", totalCost: 9, edges: [] },
  summary: { online: 5, offline: 0, unreachable: 0, subnets: [{ size: 5, hasGateway: true, members: ["GATEWAY"] }], cutVertices: [P + "0B"], networkCost: 18, mstCost: 9, savingPercent: 50 },
  ...overrides,
});
const route = (overrides = {}) => ({
  id: P + "0C", status: "online", hops: 4,
  mstRoute: { path: [P + "0C", P + "0B", P + "02", P + "01", "GATEWAY"], cost: 9, hops: 4 },
  shortestRoute: { path: [P + "0C", P + "0B", P + "02", "GATEWAY"], cost: 16, hops: 3 },
  baselineRoute: { path: [P + "0C", P + "0B", P + "02", P + "01", "GATEWAY"], cost: 9, hops: 4 },
  rerouted: false, downOnBaselineRoute: [],
  nextHops: [{ node: P + "0B", linkCost: 1, costToGateway: 8, total: 9 }], recoveryHints: [],
  message: "Route through the minimum spanning tree: A > B (cost 9).", ...overrides,
});

function renderPage(ui = <NetworkTopology />) {
  const user = userEvent.setup();
  const view = render(<MemoryRouter><AuthProvider><AppStateProvider>{ui}</AppStateProvider></AuthProvider></MemoryRouter>);
  return { user, ...view };
}

beforeEach(() => {
  vi.clearAllMocks();
  api.getMesh.mockResolvedValue(mesh());
  api.getRoute.mockResolvedValue(route());
  api.seedMesh.mockResolvedValue({ sensors: 12, links: 20, readingsPerSensor: 1440, totalReadings: 17280 });
  api.setNodeStatus.mockResolvedValue({ id: "x", online: false });
  api.resetMesh.mockResolvedValue({ reset: true });
  api.queryArchive.mockResolvedValue({ totalInRange: 120, returned: 2, treeSize: 1440, treeHeight: 11, nodesVisited: 130, stats: { count: 120, min: 18.5, max: 26.2, average: 22.1 }, records: [{ timestamp: "2026-11-12T10:00:00Z", value: 20, unit: "°C" }, { timestamp: "2026-11-12T10:01:00Z", value: 21, unit: "°C" }] });
  api.compareTrees.mockResolvedValue({ readings: 1440, avlHeight: 11, bstHeight: 1440, avlVisited: 148, bstVisited: 1440, linearVisited: 1440, sameResults: true });
});
afterEach(cleanup);

describe("layout", () => {
  it("puts the gateway in the middle and each node on the ring for its hop count", () => {
    const pos = layoutNodes(mesh().nodes, 760, 560);
    expect(pos.GATEWAY).toEqual({ x: 380, y: 280 });
    const dist = (id) => Math.hypot(pos[id].x - 380, pos[id].y - 280);
    expect(dist(P + "01")).toBeLessThan(dist(P + "02"));
    expect(dist(P + "02")).toBeLessThan(dist(P + "0B"));
    expect(dist(P + "0B")).toBeLessThan(dist(P + "0C"));
  });
  it("places offline and cut-off nodes on an outer ring and keeps every node inside the picture", () => {
    const nodes = [gateway, node("A", "online", 1), node("B", "offline", null), node("C", "unreachable", null), node("D", "online", 2)];
    const pos = layoutNodes(nodes, 760, 560);
    expect(Object.keys(pos).sort()).toEqual(["A", "B", "C", "D", "GATEWAY"]);
    const dist = (id) => Math.hypot(pos[id].x - 380, pos[id].y - 280);
    expect(dist("B")).toBeGreaterThan(dist("D"));
    for (const p of Object.values(pos)) { expect(p.x).toBeGreaterThan(0); expect(p.x).toBeLessThan(760); expect(p.y).toBeGreaterThan(0); expect(p.y).toBeLessThan(560); }
  });
  it("copes with a lone gateway and with 40 nodes on one ring without overlap", () => {
    expect(layoutNodes([gateway])).toEqual({ GATEWAY: { x: 380, y: 280 } });
    const many = [gateway, ...Array.from({ length: 40 }, (_, i) => node("N" + String(i).padStart(2, "0"), "online", 1))];
    const pos = layoutNodes(many);
    const pts = Object.values(pos); let min = Infinity;
    for (let i = 0; i < pts.length; i++) for (let j = i + 1; j < pts.length; j++) min = Math.min(min, Math.hypot(pts[i].x - pts[j].x, pts[i].y - pts[j].y));
    expect(min).toBeGreaterThan(18);
  });
  it("labels and edge keys", () => {
    expect(shortLabel("GATEWAY")).toBe("GW"); expect(shortLabel("AA:BB:CC:00:10:0C")).toBe("10:0C");
    expect(edgeKey("a", "b")).toBe(edgeKey("b", "a"));
  });
  it("time helpers round-trip local input and ISO", () => {
    const d = new Date(2026, 10, 12, 14, 30);
    expect(toLocalInput(d)).toBe("2026-11-12T14:30");
    expect(new Date(localInputToIso("2026-11-12T14:30")).getTime()).toBe(d.getTime());
    expect(localInputToIso("nonsense")).toBe("");
    expect(hoursAgo(2, new Date("2026-01-01T12:00:00Z")).toISOString()).toBe("2026-01-01T10:00:00.000Z");
  });
});

describe("TopologyMap", () => {
  it("draws every node and link and marks spanning-tree, down and route links", () => {
    const m = mesh({ links: [...mesh().links, { a: P + "01", b: P + "0C", cost: 4, active: false, inMst: false }] });
    const { container } = render(<TopologyMap mesh={m} selected="" onSelect={() => {}} routePath={[P + "0C", P + "0B"]} />);
    expect(screen.getAllByRole("button")).toHaveLength(5);
    expect(container.querySelectorAll("line.edge")).toHaveLength(6);
    expect(container.querySelectorAll("line.edge-mst")).toHaveLength(4);
    expect(container.querySelectorAll("line.edge-down")).toHaveLength(1);
    expect(container.querySelectorAll("line.edge-route")).toHaveLength(1);
    expect(container.querySelectorAll(".edge-cost")).toHaveLength(4); // only tree and route links carry a cost label
    expect(container.querySelectorAll(".cut-ring")).toHaveLength(1);
  });
  it("selects a node by click and by keyboard, and shows the selection ring", async () => {
    const onSelect = vi.fn(); const user = userEvent.setup();
    const { container, rerender } = render(<TopologyMap mesh={mesh()} selected="" onSelect={onSelect} />);
    await user.click(screen.getByRole("button", { name: /Sensor 10:01, online/ }));
    expect(onSelect).toHaveBeenCalledWith(P + "01");
    screen.getByRole("button", { name: /Gateway, online/ }).focus(); await user.keyboard("{Enter}");
    expect(onSelect).toHaveBeenLastCalledWith("GATEWAY");
    await user.keyboard(" "); expect(onSelect).toHaveBeenCalledTimes(3);
    expect(screen.getByRole("button", { name: /Sensor 10:0B, online, critical node/ })).toBeInTheDocument();
    expect(container.querySelectorAll(".selected-ring")).toHaveLength(0);
    rerender(<TopologyMap mesh={mesh()} selected={P + "02"} onSelect={onSelect} />);
    expect(container.querySelectorAll(".selected-ring")).toHaveLength(1);
    expect(screen.getByRole("button", { name: /Sensor 10:02/ })).toHaveAttribute("aria-pressed", "true");
  });
  it("shows failed and cut-off nodes with their own status", () => {
    const m = mesh({ nodes: [gateway, node(P + "01", "offline", null), node(P + "02", "unreachable", null)] });
    render(<TopologyMap mesh={m} selected="" onSelect={() => {}} />);
    expect(screen.getByRole("button", { name: /10:01, offline/ })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /10:02, unreachable/ })).toBeInTheDocument();
  });
});

describe("RoutePanel", () => {
  it("prompts when nothing is selected", () => { render(<RoutePanel route={null} links={[]} />); expect(screen.getByText(/Select a node on the map/)).toBeInTheDocument(); });
  it("lists every hop with its link cost, the total, the three costs and the next-hop options", () => {
    render(<RoutePanel route={route()} links={mesh().links} />);
    const rows = screen.getAllByRole("row");
    expect(within(rows[1]).getAllByRole("cell").map((c) => c.textContent)).toEqual(["1", "10:0C", "10:0B", "1"]);
    expect(within(rows[4]).getAllByRole("cell").map((c) => c.textContent)).toEqual(["4", "10:01", "GW", "2"]);
    expect(screen.getByText("Total through the spanning tree").closest("tr")).toHaveTextContent("9");
    expect(screen.getByText("Spanning-tree route").previousSibling).toHaveTextContent("9");
    expect(screen.getByText("Cheapest possible path").previousSibling).toHaveTextContent("16");
    expect(screen.getByText("Where it can hop next")).toBeInTheDocument();
  });
  it("explains a reroute, and a cut-off node's recovery option", () => {
    const { container, rerender } = render(<RoutePanel route={route({ rerouted: true, message: "Rerouted around 10:03." })} links={mesh().links} />);
    expect(container.querySelector(".route-rerouted")).toHaveTextContent("Rerouted around");
    rerender(<RoutePanel route={route({ status: "unreachable", hops: null, mstRoute: null, shortestRoute: null, baselineRoute: null, nextHops: [], recoveryHints: [{ node: P + "0B", costIfRestored: 17 }], message: "cut off" })} links={mesh().links} />);
    expect(screen.getByText(/Restoring 10:0B \(route cost 17\) would reconnect this node/)).toBeInTheDocument();
    expect(screen.queryByRole("table")).toBeNull();
  });
});

describe("ArchivePanel", () => {
  const range = { from: "2026-11-12T08:00", to: "2026-11-12T10:00" };
  it("queries with the chosen window as UTC ISO strings and shows stats and how few nodes the tree visited", async () => {
    const { user } = renderPage(<ArchivePanel mac={P + "01"} range={range} onRangeChange={() => {}} />);
    await user.click(screen.getByRole("button", { name: "Query" }));
    await waitFor(() => expect(api.queryArchive).toHaveBeenCalled());
    const [mac, opts] = api.queryArchive.mock.calls[0];
    expect(mac).toBe(P + "01");
    expect(opts.from).toBe(new Date("2026-11-12T08:00").toISOString()); expect(opts.to).toBe(new Date("2026-11-12T10:00").toISOString()); expect(opts.limit).toBe(400);
    expect(await screen.findByText("130 of 1440")).toBeInTheDocument();
    expect(screen.getByText(/Tree nodes visited \(height 11\)/)).toBeInTheDocument();
    expect(screen.getByText("120")).toBeInTheDocument(); expect(screen.getByText("22.1")).toBeInTheDocument(); expect(screen.getByText("18.5 to 26.2")).toBeInTheDocument();
    expect(screen.getAllByRole("row")).toHaveLength(3);
  });
  it("edits the range through the callback and refuses an empty window", async () => {
    const onRangeChange = vi.fn();
    const { user } = renderPage(<ArchivePanel mac="M" range={{ from: "", to: "" }} onRangeChange={onRangeChange} />);
    await user.click(screen.getByRole("button", { name: "Query" }));
    expect(screen.getByText("Choose both a start and an end time.")).toBeInTheDocument();
    expect(api.queryArchive).not.toHaveBeenCalled();
    await user.type(screen.getByLabelText("From"), "2026-11-12T08:00");
    expect(onRangeChange).toHaveBeenCalled();
  });
  it("presets set the window and query straight away", async () => {
    const onRangeChange = vi.fn();
    const { user } = renderPage(<ArchivePanel mac="M" range={{ from: "", to: "" }} onRangeChange={onRangeChange} />);
    await user.click(screen.getByRole("button", { name: "Last 6 hours" }));
    await waitFor(() => expect(api.queryArchive).toHaveBeenCalled());
    const { from, to } = onRangeChange.mock.calls[0][0];
    const spanHours = (new Date(to) - new Date(from)) / 3600000;
    expect(Math.round(spanHours)).toBe(6);
    const sent = api.queryArchive.mock.calls[0][1];
    expect(Math.round((new Date(sent.to) - new Date(sent.from)) / 3600000)).toBe(6);
  });
  it("shows an empty window, API errors and an unreachable API", async () => {
    api.queryArchive.mockResolvedValueOnce({ totalInRange: 0, returned: 0, treeSize: 1440, treeHeight: 11, nodesVisited: 22, stats: { count: 0, min: null, max: null, average: null }, records: [] });
    const { user } = renderPage(<ArchivePanel mac="M" range={range} onRangeChange={() => {}} />);
    await user.click(screen.getByRole("button", { name: "Query" }));
    expect(await screen.findByText("No readings in that window.")).toBeInTheDocument();
    api.queryArchive.mockResolvedValueOnce({ error: "from must not be later than to." });
    await user.click(screen.getByRole("button", { name: "Query" }));
    expect(await screen.findByText("from must not be later than to.")).toBeInTheDocument();
    api.queryArchive.mockRejectedValueOnce(new Error("down"));
    await user.click(screen.getByRole("button", { name: "Query" }));
    expect(await screen.findByText(/Could not reach the API/)).toBeInTheDocument();
  });
  it("compares the AVL tree with a plain BST", async () => {
    const { user } = renderPage(<ArchivePanel mac="M" range={range} onRangeChange={() => {}} />);
    await user.click(screen.getByRole("button", { name: /Compare AVL tree/ }));
    const row = (await screen.findByText("Plain BST")).closest("tr");
    expect(within(row).getAllByRole("cell").map((c) => c.textContent)).toEqual(["Plain BST", "1440", "1440"]);
    expect(screen.getByText("AVL tree (used)").closest("tr")).toHaveTextContent("11148");
    expect(screen.getByText(/degenerates into a chain \(height 1440\)/)).toBeInTheDocument();
    api.compareTrees.mockResolvedValueOnce({ error: "Not enough readings to compare yet (at least 10 are needed)." });
    await user.click(screen.getByRole("button", { name: /Compare AVL tree/ }));
    expect(await screen.findByText(/Not enough readings/)).toBeInTheDocument();
  });
});

describe("NetworkTopology page", () => {
  it("offers to build the demo network when there are no links, and builds it", async () => {
    api.getMesh.mockResolvedValue(mesh({ links: [], nodes: [gateway], summary: { ...mesh().summary, subnets: [], cutVertices: [] } }));
    const { user } = renderPage();
    await user.click(await screen.findByRole("button", { name: "Build demo network" }));
    await waitFor(() => expect(api.seedMesh).toHaveBeenCalledWith(1440));
    expect(await screen.findByText(/12 sensors, 20 links and 17\D?280 readings/)).toBeInTheDocument();
  });
  it("shows the summary figures, the map and the subnets", async () => {
    renderPage();
    expect(await screen.findByLabelText("Mesh network map")).toBeInTheDocument();
    expect(screen.getByText("50%")).toBeInTheDocument();
    expect(screen.getByText(/Saved by the spanning tree \(9 vs 18\)/)).toBeInTheDocument();
    expect(screen.getByText("Main network")).toBeInTheDocument();
    expect(screen.getByText(/Critical nodes \(found by depth-first search\): 10:0B/)).toBeInTheDocument();
    expect(api.getMesh).toHaveBeenCalledWith("prim");
  });
  it("selecting a node loads its route, shows its history search, and lets you simulate and undo a failure", async () => {
    const { user } = renderPage();
    await user.click(await screen.findByRole("button", { name: /Sensor 10:0C/ }));
    await waitFor(() => expect(api.getRoute).toHaveBeenCalledWith(P + "0C", "prim"));
    expect(await screen.findByText(/Route through the minimum spanning tree/)).toBeInTheDocument();
    expect(await screen.findByRole("button", { name: "Query" })).toBeInTheDocument();
    // after the failure the API reports 0C as offline, so the page should offer to bring it back
    api.getMesh.mockResolvedValue(mesh({ nodes: [gateway, node(P + "01"), node(P + "02", "online", 2), node(P + "0B", "online", 3), node(P + "0C", "offline", null)] }));
    await user.click(screen.getByRole("button", { name: "Simulate failure" }));
    await waitFor(() => expect(api.setNodeStatus).toHaveBeenCalledWith(P + "0C", false));
    expect(await screen.findByText(/taken offline/)).toBeInTheDocument();
    await user.click(await screen.findByRole("button", { name: "Bring online" }));
    await waitFor(() => expect(api.setNodeStatus).toHaveBeenCalledWith(P + "0C", true));
  });
  it("tracks a node by typed MAC, and says when it is not in the network", async () => {
    const { user } = renderPage();
    const box = await screen.findByLabelText("Track a node by MAC address");
    await user.type(box, "aa:bb:cc:00:10:0b{Enter}");
    await waitFor(() => expect(api.getRoute).toHaveBeenCalledWith(P + "0B", "prim"));
    await user.clear(box); await user.type(box, "AA:BB:CC:99:99:99{Enter}");
    expect(await screen.findByText("AA:BB:CC:99:99:99 is not part of the network.")).toBeInTheDocument();
    await user.clear(box); await user.type(box, "gw{Enter}");
    await waitFor(() => expect(api.getRoute).toHaveBeenCalledWith("GATEWAY", "prim"));
  });
  it("switching to Kruskal reloads the network and routes with that algorithm", async () => {
    const { user } = renderPage();
    await user.selectOptions(await screen.findByLabelText("Spanning-tree algorithm"), "kruskal");
    await waitFor(() => expect(api.getMesh).toHaveBeenCalledWith("kruskal"));
  });
  it("keeps the selected node when you navigate away and come back", async () => {
    const user = userEvent.setup();
    function Harness({ show }) { return show ? <NetworkTopology /> : <p>elsewhere</p>; }
    const tree = (show) => <MemoryRouter><AuthProvider><AppStateProvider><Harness show={show} /></AppStateProvider></AuthProvider></MemoryRouter>;
    const { rerender } = render(tree(true));
    await user.click(await screen.findByRole("button", { name: /Sensor 10:02/ }));
    await waitFor(() => expect(api.getRoute).toHaveBeenCalledWith(P + "02", "prim"));
    rerender(tree(false)); expect(screen.getByText("elsewhere")).toBeInTheDocument();
    rerender(tree(true)); // same provider instance: the page state is still there
    await waitFor(() => expect(api.getRoute).toHaveBeenLastCalledWith(P + "02", "prim"));
    expect(await screen.findByRole("button", { name: /Sensor 10:02.*/ })).toHaveAttribute("aria-pressed", "true");
  });
  it("explains an unreachable API", async () => {
    api.getMesh.mockRejectedValue(new Error("down"));
    renderPage();
    expect(await screen.findByText(/Could not reach the API/)).toBeInTheDocument();
  });
});

describe("navigation", () => {
  it("the header links to all three modules plus the dashboard", () => {
    renderPage(<Header />);
    const links = screen.getAllByRole("link").map((l) => [l.textContent, l.getAttribute("href")]);
    expect(links).toEqual(expect.arrayContaining([["Dashboard", "/"], ["Sensor Ingestion", "/ingestion"], ["Command Stream", "/stream"], ["Network Topology", "/topology"]]));
  });
  it("the dashboard has all three pillars enabled", () => {
    renderPage(<LandingMenu />);
    expect(screen.getAllByRole("link", { name: /Sensor Data Ingestion|Real-Time Command|Network Topology/ }).filter((l) => ["/ingestion", "/stream", "/topology"].includes(l.getAttribute("href")))).toHaveLength(4);
    expect(document.querySelectorAll(".pillar.disabled")).toHaveLength(0);
  });
});
