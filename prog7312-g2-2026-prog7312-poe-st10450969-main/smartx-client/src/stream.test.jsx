import { render, screen, waitFor, within, cleanup } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

vi.mock("./api", () => ({
  getStreamStatus: vi.fn(), searchDevices: vi.fn(), getDeviceHistory: vi.fn(), issueCommand: vi.fn(), undoCommand: vi.fn(),
  redoCommand: vi.fn(), getCommands: vi.fn(), getSuggestions: vi.fn(), getFaults: vi.fn(), getPatterns: vi.fn(),
  acknowledgeFault: vi.fn(), applySuggestion: vi.fn(), dismissSuggestion: vi.fn(), sendPacket: vi.fn(),
  login: vi.fn(), logout: vi.fn(), isLoggedIn: () => true,
}));

import * as api from "./api";
import { AuthProvider } from "./AuthContext";
import { AppStateProvider } from "./AppStateContext";
import CommandStream from "./pages/CommandStream";
import SuggestionsPanel from "./components/SuggestionsPanel";
import FaultPanel from "./components/FaultPanel";
import PatternsPanel from "./components/PatternsPanel";

const A = "AA:BB:CC:00:20:01", B = "AA:BB:CC:00:20:02";
const status = (over = {}) => ({
  standardQueueDepth: 0, criticalQueueDepth: 0, deviceCount: 2, activeFaults: [A], acknowledgedFaults: [], duplicatesSuppressed: 7, faultsRaised: 1, faultsResolved: 0,
  latency: { critical: { processed: 26, averageWaitMs: 0.3, maxWaitMs: 1.5 }, standard: { processed: 81, averageWaitMs: 115.1, maxWaitMs: 242.9 } }, undoDepth: 2, redoDepth: 1, ...over,
});
const device = (mac, alertState = "Normal", over = {}) => ({ mac, location: "Plant/Zone 1", category: "Actuator", lastValue: 100, unit: "u", lastSeen: new Date().toISOString(), alertState, relayState: "OFF", ...over });
const faults = (over = {}) => ({
  active: [{ mac: A, kind: "Critical", raisedAt: "2026-11-12T10:00:00Z", acknowledged: false }], suppressedDuplicates: 7, raised: 1, resolved: 0,
  timeline: [{ at: "2026-11-12T10:00:00Z", mac: A, event: "Raised", detail: "x" }], ...over,
});
const cmdSuggestion = { id: `cmd|${A}|${B}|ON`, type: "Suggested Action", text: `When ${A} alerted before, you switched ${B} ON (2 of 2 commands).`, target: B, action: "ON", reason: "what you did after this device's earlier alerts", confidence: 1 };
const checkSuggestion = { id: `check|${A}|${B}`, type: "Suggested Action", text: `When ${A} alerted before, you went on to check ${B} (3 of 3 times).`, target: B, action: null, reason: "what you did after this device's earlier alerts", confidence: 0.9 };
const insight = { id: `insight|${A}|Critical`, type: "Automated Insight", text: `${A} last read 400.0 u, far outside its normal range.`, target: A, action: null, reason: "The device is in a fault state right now.", confidence: 1 };

function renderStream() {
  const user = userEvent.setup();
  render(<MemoryRouter><AuthProvider><AppStateProvider><CommandStream /></AppStateProvider></AuthProvider></MemoryRouter>);
  return user;
}

beforeEach(() => {
  vi.clearAllMocks();
  api.getStreamStatus.mockResolvedValue(status());
  api.searchDevices.mockResolvedValue([device(A, "Critical"), device(B)]);
  api.getCommands.mockResolvedValue([{ id: 2, action: "ON", mac: B, previousState: "OFF" }, { id: 1, action: "OFF", mac: A, previousState: "ON" }]);
  api.getSuggestions.mockResolvedValue([insight, cmdSuggestion, checkSuggestion]);
  api.getFaults.mockResolvedValue(faults());
  api.getPatterns.mockResolvedValue({ actionsRecorded: 7, alertsSeen: 3, afterAlerts: [{ from: A, to: `ON on ${B}`, count: 2, strength: 1.9 }], nextSteps: [], sequences: [], alertsTogether: [{ from: A, to: B, count: 2, strength: 1.8 }] });
  api.getDeviceHistory.mockResolvedValue([]);
  api.acknowledgeFault.mockResolvedValue({ mac: A, acknowledged: true });
  api.applySuggestion.mockResolvedValue({ id: 3, mac: B, action: "ON", previousState: "OFF" });
  api.dismissSuggestion.mockResolvedValue({ dismissed: "x" });
  api.redoCommand.mockResolvedValue({ id: 2, mac: B, action: "ON", previousState: "OFF" });
  api.undoCommand.mockResolvedValue({ id: 2, mac: B, action: "ON", previousState: "OFF" });
  api.issueCommand.mockResolvedValue({ id: 5, mac: B, action: "ON", previousState: "OFF" });
  api.searchDevices.mockClear();
});
afterEach(cleanup);

describe("Command Stream upgrades", () => {
  it("shows both lanes' average wait so the priority lane's speed is visible", async () => {
    renderStream();
    expect(await screen.findByText("0.3 ms")).toBeInTheDocument();
    expect(screen.getByText("115.1 ms")).toBeInTheDocument();
    expect(screen.getByText("Critical lane wait (26 packets)")).toBeInTheDocument();
    expect(screen.getByText("Standard lane wait (81 packets)")).toBeInTheDocument();
  });

  it("shows the fault lifecycle and lets the operator acknowledge a fault", async () => {
    const user = renderStream();
    expect(await screen.findByTitle("Repeat alerts for a fault that is already being tracked")).toHaveTextContent("7 duplicates suppressed");
    const card = screen.getByText("Fault Lifecycle").closest(".card");
    await user.click(within(card).getByRole("button", { name: "Acknowledge" }));
    await waitFor(() => expect(api.acknowledgeFault).toHaveBeenCalledWith(A));
    expect(await screen.findByText(`Fault on ${A} acknowledged.`)).toBeInTheDocument();
  });

  it("an acknowledged fault shows a tag instead of a button, and the timeline lists each step", () => {
    render(<FaultPanel faults={faults({ active: [{ mac: A, kind: "Critical", raisedAt: "x", acknowledged: true }], timeline: [{ at: "2026-11-12T10:02:00Z", mac: A, event: "Resolved", detail: "" }, { at: "2026-11-12T10:01:00Z", mac: A, event: "Acknowledged", detail: "" }, { at: "2026-11-12T10:00:00Z", mac: A, event: "Raised", detail: "" }] })} onAcknowledge={() => {}} onSelect={() => {}} />);
    expect(screen.getByText("Acknowledged", { selector: ".tag" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Acknowledge" })).toBeNull();
    expect(screen.getAllByRole("listitem").map((li) => li.textContent).filter((t) => /Resolved|Acknowledged|Raised/.test(t)).length).toBeGreaterThanOrEqual(3);
  });

  it("says when there are no active faults, and clicking a fault selects its device history", async () => {
    const onSelect = vi.fn(); const user = userEvent.setup();
    const { rerender } = render(<FaultPanel faults={faults({ active: [], timeline: [] })} onAcknowledge={() => {}} onSelect={onSelect} />);
    expect(screen.getByText("No active faults.")).toBeInTheDocument();
    rerender(<FaultPanel faults={faults()} onAcknowledge={() => {}} onSelect={onSelect} />);
    await user.click(screen.getByRole("button", { name: A }));
    expect(onSelect).toHaveBeenCalledWith(A);
    rerender(<FaultPanel faults={{ error: "x" }} onAcknowledge={() => {}} onSelect={onSelect} />);
    expect(screen.queryByText("Fault Lifecycle")).toBeNull();
  });

  it("applies a command suggestion in one click with its id, target and action", async () => {
    const user = renderStream();
    await user.click(await screen.findByRole("button", { name: /Apply: switch 20:02 ON/ }));
    await waitFor(() => expect(api.applySuggestion).toHaveBeenCalledWith({ id: cmdSuggestion.id, target: B, action: "ON" }));
    expect(await screen.findByText(new RegExp(`Applied: ${B} switched ON`))).toBeInTheDocument();
    expect(screen.getByText(/You can undo it below/)).toBeInTheDocument();
  });

  it("dismisses a suggestion and tells the operator what that does", async () => {
    const user = renderStream();
    const card = (await screen.findByText(/went on to check/)).closest(".suggestion");
    await user.click(within(card).getByRole("button", { name: "Dismiss" }));
    await waitFor(() => expect(api.dismissSuggestion).toHaveBeenCalledWith(checkSuggestion.id));
    expect(await screen.findByText(/trust that pattern less/)).toBeInTheDocument();
  });

  it("opening a suggestion's device searches for it and records the search", async () => {
    const user = renderStream();
    const card = (await screen.findByText(/went on to check/)).closest(".suggestion");
    await user.click(within(card).getByRole("button", { name: `Open ${B}` }));
    await waitFor(() => expect(api.searchDevices).toHaveBeenCalledWith({ q: B, category: "", state: "", track: true }));
  });

  it("insights are not dismissable and have no Apply button; each suggestion shows its basis", () => {
    render(<SuggestionsPanel suggestions={[insight, cmdSuggestion]} onOpen={() => {}} onApply={() => {}} onDismiss={() => {}} />);
    const insightCard = screen.getByText(/far outside its normal range/).closest(".suggestion");
    expect(within(insightCard).queryByRole("button", { name: "Dismiss" })).toBeNull();
    expect(within(insightCard).queryByRole("button", { name: /Apply/ })).toBeNull();
    expect(screen.getByText(/Based on: The device is in a fault state right now/)).toBeInTheDocument();
    expect(screen.getAllByText(/100% confidence/)).toHaveLength(2);
  });

  it("redo is only enabled when something was undone, and redoes through the API", async () => {
    const user = renderStream();
    const redo = await screen.findByRole("button", { name: "Redo" });
    await waitFor(() => expect(redo).toBeEnabled());
    await user.click(redo);
    await waitFor(() => expect(api.redoCommand).toHaveBeenCalled());
    expect(await screen.findByText(`Redid ON on ${B}.`)).toBeInTheDocument();
    cleanup();
    api.getStreamStatus.mockResolvedValue(status({ redoDepth: 0 }));
    renderStream();
    await screen.findByText("Critical lane wait (26 packets)");
    expect(screen.getByRole("button", { name: "Redo" })).toBeDisabled();
  });

  it("undo still works and reports what it restored", async () => {
    const user = renderStream();
    await user.click(await screen.findByRole("button", { name: "Undo last command" }));
    expect(await screen.findByText(`Undid ON on ${B}; restored OFF.`)).toBeInTheDocument();
  });

  it("shows what the engine has learned", async () => {
    renderStream();
    expect(await screen.findByText("What the engine has learned")).toBeInTheDocument();
    expect(screen.getByText(/7 actions and 3 alerts observed/)).toBeInTheDocument();
    expect(screen.getByText("After a device alerts, you did")).toBeInTheDocument();
    expect(screen.getByText("Devices that alert together")).toBeInTheDocument();
  });

  it("PatternsPanel handles an empty engine and an API error", () => {
    const { rerender } = render(<PatternsPanel patterns={{ actionsRecorded: 0, alertsSeen: 0, afterAlerts: [], nextSteps: [], sequences: [], alertsTogether: [] }} />);
    expect(screen.getByText(/Nothing yet/)).toBeInTheDocument();
    rerender(<PatternsPanel patterns={{ error: "x" }} />);
    expect(screen.queryByText("What the engine has learned")).toBeNull();
  });

  it("the existing controls still send packets and issue commands", async () => {
    api.sendPacket.mockResolvedValue({ lane: "critical" });
    const user = renderStream();
    await user.click(await screen.findByRole("button", { name: "Send spike (x4)" }));
    await waitFor(() => expect(api.sendPacket).toHaveBeenCalledWith(A, 400, "units"));
    expect(await screen.findByText("Packet sent (critical lane).")).toBeInTheDocument();
    const row = (await screen.findAllByText(B))[0].closest("tr");
    await user.click(within(row).getByRole("button", { name: "ON" }));
    await waitFor(() => expect(api.issueCommand).toHaveBeenCalledWith(B, "ON"));
  });

  it("explains an unreachable API", async () => {
    api.getStreamStatus.mockRejectedValue(new Error("down"));
    renderStream();
    expect(await screen.findByText(/Could not reach the API/)).toBeInTheDocument();
  });
});
