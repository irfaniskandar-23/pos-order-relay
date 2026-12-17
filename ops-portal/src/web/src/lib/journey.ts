/** One step of an order's timeline from the order panel API (order panel API spec). */
export type TimelineEvent = {
  at: string;
  type: string;
  version: number | null;
  isEdit: boolean | null;
  processingType: string | null;
  tryNumber: number | null;
  httpStatus: number | null;
  durationMs: number | null;
  resultStatus: string | null;
  reasonCode: string | null;
  reasonTitle: string | null;
  payload: unknown;
  rawError: string | null;
};

/** A field the API leaves out arrives as undefined, not null (order panel API spec). */
export function isNumber(value: unknown): value is number {
  return typeof value === "number";
}

export function hasText(value: unknown): value is string {
  return typeof value === "string" && value !== "";
}

/** An attempt, or a stop before the POS was called: each is one `ProcessingResults` row. */
export function isResult(event: TimelineEvent) {
  return event.type === "try" || event.type === "stopped";
}

/** The highest version the platform sent, or 1 when no version was kept. */
export function latestVersion(events: TimelineEvent[]) {
  let latest = 1;
  for (const event of events) {
    if (isNumber(event.version) && event.version > latest) {
      latest = event.version;
    }
  }
  return latest;
}

/** When the platform sent this version, if it was kept. */
export function receivedAt(events: TimelineEvent[], version: number) {
  const received = events.find(
    (event) => event.type === "received" && event.version === version,
  );
  if (received === undefined) {
    return undefined;
  }
  return received.at;
}

/** The newest result; the API sends the timeline oldest first. */
export function latestResult(events: TimelineEvent[]) {
  const results = events.filter(isResult);
  return results.at(-1);
}

/** The newest attempt that reached the POS call, answered or not. */
export function latestAttempt(events: TimelineEvent[]) {
  const attempts = events.filter((event) => event.type === "try");
  return attempts.at(-1);
}

/** Who gave the result's reason, from its `PosCall` (screens spec, Order panel). */
export function sourceWord(result: TimelineEvent) {
  if (result.type === "stopped") {
    return "Order relay (POS not called)";
  }
  if (isNumber(result.httpStatus)) {
    return "POS";
  }
  return "POS (no answer)";
}
