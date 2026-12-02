export const MAC_PATTERN = /^([0-9A-Fa-f]{2}:){5}[0-9A-Fa-f]{2}$/;
export const CATEGORIES = ["Environmental", "Power Consumption", "Actuator"];
export const DOCUMENT_TYPES = ["Configuration", "Photo", "Log", "Other"];
export const UNIT_FOR_CATEGORY = {
  Environmental: "°C",
  "Power Consumption": "W",
  Actuator: "state",
};

export const MAX_FILE_BYTES = 5 * 1024 * 1024;
export const ALLOWED_EXTENSIONS = [".cfg", ".conf", ".csv", ".jpeg", ".jpg", ".json", ".log", ".pdf", ".png", ".txt"];
const MAX_ZONE_DEPTH = 10;

// Keeps only hex digits and adds the colons as you type: aabbcc000001 -> AA:BB:CC:00:00:01
export function formatMac(input) {
  const hex = input.replace(/[^0-9a-fA-F]/g, "").toUpperCase().slice(0, 12);
  return hex.match(/.{1,2}/g)?.join(":") ?? "";
}

// Returns an object with one message per invalid field (empty when everything is fine).
export function validateRegistration({ mac, location }) {
  const errors = {};

  if (!MAC_PATTERN.test(mac)) {
    errors.mac = "Enter a MAC address like 00:1A:2B:3C:4D:5E.";
  }

  const parts = location.split("/").map((part) => part.trim());
  if (location.trim() === "") {
    errors.location = "Enter a location such as Facility A/Zone 1/Sub-Zone B.";
  } else if (parts.some((part) => part === "")) {
    errors.location = "Remove empty zone names (check for a doubled or trailing slash).";
  } else if (parts.length > MAX_ZONE_DEPTH) {
    errors.location = `Use at most ${MAX_ZONE_DEPTH} zone levels.`;
  }

  return errors;
}

// Returns an error message, or "" when the file is acceptable (or not chosen).
export function validateFile(file) {
  if (!file) return "";
  if (file.size === 0) return "That file is empty.";
  if (file.size > MAX_FILE_BYTES) return "Files must be 5 MB or smaller.";

  const dot = file.name.lastIndexOf(".");
  const extension = dot >= 0 ? file.name.slice(dot).toLowerCase() : "";
  if (!ALLOWED_EXTENSIONS.includes(extension)) {
    return `That file type is not allowed. Use one of: ${ALLOWED_EXTENSIONS.join(", ")}.`;
  }
  return "";
}

export function formatSize(bytes) {
  if (bytes === null || bytes === undefined) return "";
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}