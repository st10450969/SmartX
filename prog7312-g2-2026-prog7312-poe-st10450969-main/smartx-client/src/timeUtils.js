// <input type="datetime-local"> works in local time without a zone: "2026-11-12T14:00".
export function toLocalInput(date) {
  return new Date(date.getTime() - date.getTimezoneOffset() * 60000).toISOString().slice(0, 16);
}

// Local input text -> the ISO 8601 UTC string the API expects.
export function localInputToIso(text) {
  const date = new Date(text);
  return Number.isNaN(date.getTime()) ? "" : date.toISOString();
}

export function hoursAgo(hours, now = new Date()) {
  return new Date(now.getTime() - hours * 3600 * 1000);
}
