import {
  Ban,
  CircleCheck,
  CircleExclamationPoint,
  CircleX,
  ClockExclamationPoint,
  RotateCw,
  Send,
  Settings,
  type LucideIcon,
} from "lucide-react";

/** Each status colour, also the name of its Badge variant (redesign spec, Colours). */
export type Tone = "sending" | "retrying" | "synced" | "stopped" | "stuck";

export type StatusWord = {
  word: string;
  tone: Tone;
  icon: LucideIcon;
  meaning: string;
};

/** The page's status words, one per meaning (screens spec, Statuses). */
export const statusWords = {
  sending: {
    word: "Sending",
    tone: "sending",
    icon: Send,
    meaning: "Delivery to the POS is in progress.",
  },
  retrying: {
    word: "Retrying",
    tone: "retrying",
    icon: RotateCw,
    meaning: "An attempt failed. An automatic retry is scheduled.",
  },
  synced: {
    word: "Synced",
    tone: "synced",
    icon: CircleCheck,
    meaning: "The POS order matches the latest order version.",
  },
  failed: {
    word: "Failed",
    tone: "stopped",
    icon: CircleX,
    meaning: "Automatic attempts ended without syncing. Action required.",
  },
  rejected: {
    word: "Rejected",
    tone: "stopped",
    icon: Ban,
    meaning:
      "Refused by the POS or by order validation. Retrying will not help.",
  },
  setupRequired: {
    word: "Setup required",
    tone: "stopped",
    icon: Settings,
    meaning: "The store must be set up before the order can be sent.",
  },
  stuck: {
    word: "Stuck",
    tone: "stuck",
    icon: ClockExclamationPoint,
    meaning: "A scheduled attempt is overdue.",
  },
} satisfies Record<string, StatusWord>;

/** Tailwind needs whole class names in the source, so each tone names its dot here. */
export const toneDot: Record<Tone, string> = {
  sending: "bg-status-sending-foreground",
  retrying: "bg-status-retrying-foreground",
  synced: "bg-status-synced-foreground",
  stopped: "bg-status-stopped-foreground",
  stuck: "bg-status-stuck",
};

/** The status tile's fill and icon colour, as on the Badge (screens spec, Statuses). */
export const toneFill: Record<Tone, string> = {
  sending: "bg-status-sending text-status-sending-foreground",
  retrying: "bg-status-retrying text-status-retrying-foreground",
  synced: "bg-status-synced text-status-synced-foreground",
  stopped: "bg-status-stopped text-status-stopped-foreground",
  stuck: "bg-status-stuck text-status-stuck-foreground",
};

export const toneText: Record<Tone, string> = {
  sending: "text-status-sending-foreground",
  retrying: "text-status-retrying-foreground",
  synced: "text-status-synced-foreground",
  stopped: "text-status-stopped-foreground",
  stuck: "text-status-stopped-foreground",
};

/** One word per order, the same on cards, rows, filters and the panel (screens spec, Statuses). */
export function statusWord(status: string, isStuck: boolean): StatusWord {
  if (isStuck) {
    return statusWords.stuck;
  }
  if (status === "RECEIVED" || status === "QUEUED") {
    return statusWords.sending;
  }
  if (status === "RETRY_SCHEDULED") {
    return statusWords.retrying;
  }
  if (status === "COMPLETED") {
    return statusWords.synced;
  }
  if (status === "FAILED") {
    return statusWords.failed;
  }
  if (status === "REJECTED") {
    return statusWords.rejected;
  }
  if (status === "REQUIRE_SETUP") {
    return statusWords.setupRequired;
  }
  return {
    word: status,
    tone: "stopped",
    icon: CircleExclamationPoint,
    meaning: "",
  };
}

/** The status filter's choices, in the spec's order; each value is one `GET /api/orders` status. */
export const statusChoices = [
  { value: "processing", label: statusWords.sending.word },
  { value: "retrying", label: statusWords.retrying.word },
  { value: "inPos", label: statusWords.synced.word },
  { value: "needsAttention", label: "Needs attention" },
  { value: "FAILED", label: statusWords.failed.word },
  { value: "REJECTED", label: statusWords.rejected.word },
  { value: "REQUIRE_SETUP", label: statusWords.setupRequired.word },
  { value: "stuck", label: statusWords.stuck.word },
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
