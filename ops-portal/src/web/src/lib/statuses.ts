/** The four colours, each meaning one status and nothing else (screens spec, Rules for the whole page). */
export type Tone = "sending" | "retrying" | "inPos" | "attention";

export type StatusWord = {
  word: string;
  tone: Tone;
};

/** Tailwind needs whole class names in the source, so each tone names its dot here. */
export const toneDot: Record<Tone, string> = {
  sending: "bg-blue-500",
  retrying: "bg-amber-500",
  inPos: "bg-green-600",
  attention: "bg-red-600",
};

export const toneText: Record<Tone, string> = {
  sending: "text-blue-700",
  retrying: "text-amber-700",
  inPos: "text-green-700",
  attention: "text-red-700",
};

/** One word per order, the same on cards, rows, filters and the panel (screens spec, Table). */
export function statusWord(status: string, isStuck: boolean): StatusWord {
  if (isStuck) {
    return { word: "Stuck", tone: "attention" };
  }
  if (status === "RECEIVED" || status === "QUEUED") {
    return { word: "Sending", tone: "sending" };
  }
  if (status === "RETRY_SCHEDULED") {
    return { word: "Retrying", tone: "retrying" };
  }
  if (status === "COMPLETED") {
    return { word: "In POS", tone: "inPos" };
  }
  if (status === "FAILED") {
    return { word: "Failed", tone: "attention" };
  }
  if (status === "REJECTED") {
    return { word: "Rejected", tone: "attention" };
  }
  if (status === "REQUIRE_SETUP") {
    return { word: "Waiting for setup", tone: "attention" };
  }
  return { word: status, tone: "attention" };
}

/** The status filter's choices, in the spec's order; each value is one `GET /api/orders` status. */
export const statusChoices = [
  { value: "processing", label: "Sending" },
  { value: "retrying", label: "Retrying" },
  { value: "inPos", label: "In POS" },
  { value: "needsAttention", label: "Needs attention" },
  { value: "FAILED", label: "Failed" },
  { value: "REJECTED", label: "Rejected" },
  { value: "REQUIRE_SETUP", label: "Waiting for setup" },
  { value: "stuck", label: "Stuck" },
];

const reasonStatuses = [
  "needsAttention",
  "FAILED",
  "REJECTED",
  "REQUIRE_SETUP",
  "stuck",
  "retrying",
];

/** The reason filter only makes sense for Needs attention or Retrying (screens spec, Filters). */
export function allowsReason(status: string[]) {
  if (status.length === 0) {
    return false;
  }
  return status.every((value) => reasonStatuses.includes(value));
}
