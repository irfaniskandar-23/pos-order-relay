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

/** An icon coloured by its stroke, so a highlighted list row, which recolours text, leaves it alone. */
export const toneStroke: Record<Tone, string> = {
  sending: "stroke-status-sending-foreground",
  retrying: "stroke-status-retrying-foreground",
  synced: "stroke-status-synced-foreground",
  stopped: "stroke-status-stopped-foreground",
  stuck: "stroke-status-stopped-foreground",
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

export type StatusChoice = {
  value: string;
  label: string;
  icon: LucideIcon;
  tone: Tone;
};

function choiceOf(value: string, word: StatusWord): StatusChoice {
  return { value, label: word.word, icon: word.icon, tone: word.tone };
}

const needsAttention: StatusWord = {
  word: "Needs attention",
  tone: "stopped",
  icon: CircleExclamationPoint,
  meaning: "Stopped. Action required.",
};

/** The status filter's choices in the spec's order, each with its pill's icon; each value is one `GET /api/orders` status. */
export const statusChoices = [
  choiceOf("processing", statusWords.sending),
  choiceOf("retrying", statusWords.retrying),
  choiceOf("inPos", statusWords.synced),
  choiceOf("needsAttention", needsAttention),
  choiceOf("FAILED", statusWords.failed),
  choiceOf("REJECTED", statusWords.rejected),
  choiceOf("REQUIRE_SETUP", statusWords.setupRequired),
  choiceOf("stuck", statusWords.stuck),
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

/** A reason with the Status filter values it can appear under (API contract, `GET /api/reasons`). */
export type ReasonStatuses = {
  code: string;
  statuses: string[];
};

function explainsAny(reason: ReasonStatuses, status: string[]) {
  return status.some((value) => reason.statuses.includes(value));
}

/** The reasons that can explain one of the picked statuses (screens spec, Filters). */
export function reasonsFor<T extends ReasonStatuses>(
  status: string[],
  reasons: T[],
) {
  return reasons.filter((reason) => explainsAny(reason, status));
}

/** A picked reason stays while it can explain the picked status; until the reasons load, it stays. */
export function keepsCause(
  cause: string[],
  status: string[],
  reasons: ReasonStatuses[],
) {
  for (const code of cause) {
    const reason = reasons.find((each) => each.code === code);
    if (reason !== undefined && !explainsAny(reason, status)) {
      return false;
    }
  }
  return true;
}
