const BASE_URL = "http://localhost:5279/api";

function authHeaders() {
  const token = localStorage.getItem("smartx_token");
  return token ? { Authorization: `Bearer ${token}` } : {};
}

async function parse(res) {
  return res.json().catch(() => ({}));
}

// Every call below resolves to the data, or to { error } when the API refuses the request.
async function get(path) {
  const res = await fetch(`${BASE_URL}${path}`, { headers: authHeaders() });
  return parse(res);
}

async function post(path, body) {
  const res = await fetch(`${BASE_URL}${path}`, {
    method: "POST",
    headers: { "Content-Type": "application/json", ...authHeaders() },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  return parse(res);
}

export async function login(username, password) {
  const res = await fetch(`${BASE_URL}/login`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ username, password }),
  });
  if (!res.ok) throw new Error("Invalid credentials");
  const data = await res.json();
  localStorage.setItem("smartx_token", data.token);
  return data;
}

export function logout() {
  localStorage.removeItem("smartx_token");
}

export function isLoggedIn() {
  return !!localStorage.getItem("smartx_token");
}

// ---------- Part 1: sensors, files, readings, narration ----------

export async function getSensors() {
  const res = await fetch(`${BASE_URL}/sensors`, { headers: authHeaders() });
  return res.json();
}

export async function getZones() {
  const res = await fetch(`${BASE_URL}/zones`, { headers: authHeaders() });
  return res.json();
}

// Registers a sensor and its optional file in ONE request. The server checks everything before it
// stores anything, so a rejected file means the sensor is not registered either.
// Resolves to the new sensor, or { error }.
export async function registerSensorWithFile({ macAddress, location, category, docType, file }) {
  const formData = new FormData();
  formData.append("macAddress", macAddress);
  formData.append("location", location);
  formData.append("category", category);
  if (docType) formData.append("docType", docType);
  if (file) formData.append("file", file);

  const res = await fetch(`${BASE_URL}/sensors/register`, {
    method: "POST",
    headers: authHeaders(),
    body: formData,
  });
  const data = await parse(res);
  return res.ok ? data : { error: data.error || "Failed to register sensor." };
}

// Replaces the file on a sensor that is already registered. Resolves to the sensor, or { error }.
export async function uploadAttachment(mac, file, docType) {
  const formData = new FormData();
  formData.append("file", file);
  if (docType) formData.append("docType", docType);

  const res = await fetch(`${BASE_URL}/sensors/${mac}/attachment`, {
    method: "POST",
    headers: authHeaders(),
    body: formData,
  });
  const data = await parse(res);
  return res.ok ? data : { error: data.error || "The file could not be uploaded." };
}

export function getAttachmentUrl(mac) {
  return `${BASE_URL}/sensors/${mac}/attachment`;
}

// Resolves to { packet, total, delta, increased, historyCount }, or { error } if rejected.
export async function logReading(mac, value, unit) {
  const res = await fetch(`${BASE_URL}/sensors/${mac}/reading`, {
    method: "POST",
    headers: { "Content-Type": "application/json", ...authHeaders() },
    body: JSON.stringify({ value: Number(value), unit }),
  });
  const data = await parse(res);
  return res.ok ? data : { error: data.error || "The reading was rejected." };
}

export async function getNarrations() {
  const res = await fetch(`${BASE_URL}/narrations`, { headers: authHeaders() });
  return res.json();
}

// ---------- Part 2: real-time command stream ----------

export const getStreamStatus = () => get("/stream/status");
export const getCommands = () => get("/stream/commands");
export const getSuggestions = () => get("/stream/suggestions");
export const getFaults = () => get("/stream/faults");
export const getPatterns = () => get("/stream/patterns");

export async function searchDevices({ q = "", category = "", state = "", track = false } = {}) {
  const params = new URLSearchParams();
  if (q) params.set("q", q);
  if (category) params.set("category", category);
  if (state) params.set("state", state);
  if (track) params.set("track", "true");
  return get(`/stream/devices?${params.toString()}`);
}

export const getDeviceHistory = (mac, limit = 30) =>
  get(`/stream/devices/${encodeURIComponent(mac)}/history?limit=${limit}`);

export const sendPacket = (mac, value, unit) => post("/stream/ingest", { mac, value: Number(value), unit });
export const issueCommand = (mac, action) => post("/stream/commands", { mac, action });
export const undoCommand = () => post("/stream/commands/undo");
export const redoCommand = () => post("/stream/commands/redo");
export const acknowledgeFault = (mac) => post(`/stream/faults/${encodeURIComponent(mac)}/acknowledge`);
export const applySuggestion = ({ id, target, action }) => post("/stream/suggestions/apply", { id, target, action });
export const dismissSuggestion = (id) => post("/stream/suggestions/dismiss", { id });

// ---------- Part 3: mesh topology and the AVL telemetry archive ----------

export const getMesh = (algorithm = "prim") => get(`/mesh?algorithm=${algorithm}`);
export const getRoute = (id, algorithm = "prim") => get(`/mesh/route/${encodeURIComponent(id)}?algorithm=${algorithm}`);
export const seedMesh = (readings = 1440) => post(`/mesh/seed?readings=${readings}`);
export const resetMesh = () => post("/mesh/reset");
export const setNodeStatus = (id, online) => post(`/mesh/nodes/${encodeURIComponent(id)}/status`, { online });
export const addLink = (a, b, cost) => post("/mesh/links", { a, b, cost: Number(cost) });

export async function removeLink(a, b) {
  const res = await fetch(`${BASE_URL}/mesh/links?a=${encodeURIComponent(a)}&b=${encodeURIComponent(b)}`, {
    method: "DELETE",
    headers: authHeaders(),
  });
  return parse(res);
}

// from / to are ISO 8601 strings. Omit both for the whole history.
export function queryArchive(mac, { from, to, limit = 400 } = {}) {
  const params = new URLSearchParams();
  if (from) params.set("from", from);
  if (to) params.set("to", to);
  params.set("limit", String(limit));
  return get(`/archive/${encodeURIComponent(mac)}?${params.toString()}`);
}

export const compareTrees = (mac) => get(`/archive/${encodeURIComponent(mac)}/compare`);
export const getBenchmark = (sizes = "1000,10000,100000") => get(`/archive/benchmark?sizes=${sizes}`);
