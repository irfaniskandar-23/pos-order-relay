/** Each status colour, also the name of its Badge variant (redesign spec, Colours). */
export type Tone = "sending" | "retrying" | "inPos" | "stopped" | "stuck";

export type StatusWord = {
  word: string;
  tone: Tone;
};

/** Tailwind needs whole class names in the source, so each tone names its dot here. */
export const toneDot: Record<Tone, string> = {
  sending: "bg-status-sending-foreground",
  retrying: "bg-status-retrying-foreground",
  inPos: "bg-status-in-pos-foreground",
  stopped: "bg-status-stopped-foreground",
  stuck: "bg-status-stuck",
};

export const toneText: Record<Tone, string> = {
  sending: "text-status-sending-foreground",
  retrying: "text-status-retrying-foreground",
  inPos: "text-status-in-pos-foreground",
  stopped: "text-status-stopped-foreground",
  stuck: "text-status-stopped-foreground",
};

/** One word per order, the same on cards, rows, filters and the panel (screens spec, Table). */
export function statusWord(status: string, isStuck: boolean): StatusWord {
  if (isStuck) {
    return { word: "Stuck", tone: "stuck" };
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
    return { word: "Failed", tone: "stopped" };
  }
  if (status === "REJECTED") {
    return { word: "Rejected", tone: "stopped" };
  }
  if (status === "REQUIRE_SETUP") {
    return { word: "Waiting for setup", tone: "stopped" };
  }
  return { word: status, tone: "stopped" };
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
