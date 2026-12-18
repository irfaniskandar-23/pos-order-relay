import { platformName } from "@/lib/platforms";
import { formatBetween, formatDuration } from "@/lib/time";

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

/** One re-run from the audit log; who did it is never shown (M4 design, The portal). */
export type PanelRerun = {
  at: string;
  outcome: string;
  rerunNumber: number | null;
  reason: string | null;
};

export type JourneyIcon =
  | "received"
  | "synced"
  | "failed"
  | "stopped"
  | "rejected"
  | "hold"
  | "rerun"
  | "queued"
  | "next";

/** One row of the journey: Time, Event and Duration (screens spec, Order panel). */
export type JourneyRow = {
  key: string;
  at: string | undefined;
  icon: JourneyIcon;
  what: string;
  detail: string | undefined;
  duration: string | undefined;
  isSlow: boolean;
  technical: string[];
  rawError: string | undefined;
  viewVersion: number | undefined;
  isTechnicalOnly: boolean;
};

export type JourneyVersion = {
  version: number;
  rows: JourneyRow[];
};

export type JourneyOrder = {
  platform: string;
  status: string;
  isStuck: boolean;
  nextTryAt: string | null;
  posOrderId: number | null;
  tryCount: number;
  timeline: TimelineEvent[];
  reruns: PanelRerun[];
};

function step(
  key: string,
  at: string | undefined,
  icon: JourneyIcon,
  what: string,
): JourneyRow {
  return {
    key,
    at,
    icon,
    what,
    detail: undefined,
    duration: undefined,
    isSlow: false,
    technical: [],
    rawError: undefined,
    viewVersion: undefined,
    isTechnicalOnly: false,
  };
}

function reasonSentence(event: TimelineEvent) {
  if (hasText(event.reasonTitle)) {
    return `${event.reasonTitle}.`;
  }
  return undefined;
}

function rawErrorOf(event: TimelineEvent) {
  if (hasText(event.rawError)) {
    return event.rawError;
  }
  return undefined;
}

function receivedRow(event: TimelineEvent, platform: string, key: string) {
  const isUpdate =
    event.isEdit === true || (isNumber(event.version) && event.version > 1);
  let what = `Received from ${platformName(platform)}`;
  if (isUpdate) {
    what = `Update received from ${platformName(platform)}`;
  }
  const row = step(key, event.at, "received", what);
  const hasData = event.payload !== undefined && event.payload !== null;
  if (isNumber(event.version) && hasData) {
    row.viewVersion = event.version;
  }
  return row;
}

function queuedRow(event: TimelineEvent, key: string) {
  const row = step(key, event.at, "queued", "Message queued");
  if (hasText(event.processingType)) {
    row.technical = [event.processingType];
  }
  row.isTechnicalOnly = true;
  return row;
}

function posNumberLine(posOrderId: number | null, version: number | null) {
  if (posOrderId === null) {
    return undefined;
  }
  if (isNumber(version) && version > 1) {
    return `POS order number ${posOrderId} updated`;
  }
  return `POS order number ${posOrderId}`;
}

function versionOf(event: TimelineEvent) {
  if (isNumber(event.version)) {
    return event.version;
  }
  return 1;
}

function hasNextAttempt(order: JourneyOrder) {
  if (order.status === "RETRY_SCHEDULED") {
    return true;
  }
  return order.isStuck && order.nextTryAt !== null;
}

function isNumbered(event: TimelineEvent, order: JourneyOrder) {
  const version = versionOf(event);
  const attempts = order.timeline.filter(
    (other) =>
      other.type === "try" &&
      isNumber(other.tryNumber) &&
      versionOf(other) === version,
  );
  let count = attempts.length;
  const isLatest = version === latestVersion(order.timeline);
  if (isLatest && hasNextAttempt(order)) {
    count += 1;
  }
  return count > 1;
}

function attemptRows(event: TimelineEvent, order: JourneyOrder, key: string) {
  let outcome = "failed";
  let alone = "Delivery to the POS failed";
  let icon: JourneyIcon = "failed";
  let detail = reasonSentence(event);
  if (event.resultStatus === "COMPLETED") {
    outcome = "synced";
    alone = "Synced to the POS";
    icon = "synced";
    detail = posNumberLine(order.posOrderId, event.version);
  }
  if (event.resultStatus === "REJECTED") {
    outcome = "rejected";
    alone = "Rejected by the POS";
    icon = "rejected";
  }
  let what = "Sent to the POS, not counted as an attempt";
  if (isNumber(event.tryNumber)) {
    what = alone;
  }
  if (isNumber(event.tryNumber) && isNumbered(event, order)) {
    what = `Attempt ${event.tryNumber} ${outcome}`;
  }
  const row = step(key, event.at, icon, what);
  row.detail = detail;
  row.isSlow = event.reasonCode === "TIMEOUT";
  row.rawError = rawErrorOf(event);
  let http = "No answer from the POS";
  if (isNumber(event.httpStatus)) {
    http = `HTTP ${event.httpStatus}`;
  }
  row.technical = [http];
  if (isNumber(event.durationMs)) {
    row.duration = formatDuration(event.durationMs);
    row.technical.push(`${event.durationMs} ms`);
  }
  if (event.resultStatus !== "FAILED") {
    return [row];
  }
  const stopped = step(
    `${key}-stopped`,
    event.at,
    "stopped",
    "Automatic retries stopped",
  );
  if (isNumber(event.tryNumber) && event.tryNumber === 1) {
    stopped.detail = "1 attempt made.";
  }
  if (isNumber(event.tryNumber) && event.tryNumber > 1) {
    stopped.detail = `${event.tryNumber} attempts made.`;
  }
  return [row, stopped];
}

function notCalledRow(event: TimelineEvent, key: string) {
  let icon: JourneyIcon = "stopped";
  let what = "Stopped before sending to the POS";
  if (event.resultStatus === "REJECTED") {
    icon = "rejected";
    what = "Rejected by order validation";
  }
  const isHeld =
    event.resultStatus === "REQUIRE_SETUP" ||
    event.resultStatus === "RETRY_SCHEDULED";
  if (isHeld) {
    icon = "hold";
    what = "On hold";
  }
  const row = step(key, event.at, icon, what);
  let detail = "No attempt made.";
  const reason = reasonSentence(event);
  if (reason !== undefined) {
    detail = `${reason} No attempt made.`;
  }
  row.detail = detail;
  row.technical = ["POS not called"];
  row.rawError = rawErrorOf(event);
  return row;
}

function rerunRow(rerun: PanelRerun, key: string) {
  if (rerun.outcome === "QUEUED") {
    const row = step(key, rerun.at, "rerun", "Re-run requested by an admin");
    if (rerun.rerunNumber !== null) {
      row.detail = `Re-run ${rerun.rerunNumber}.`;
    }
    return row;
  }
  if (rerun.outcome === "SKIPPED") {
    const row = step(key, rerun.at, "rerun", "Re-run not done");
    if (rerun.reason !== null) {
      row.detail = rerun.reason;
    }
    return row;
  }
  return step(key, rerun.at, "rerun", "Re-run did not reach the order plane");
}

function rowsOf(event: TimelineEvent, order: JourneyOrder, key: string) {
  if (event.type === "received") {
    return [receivedRow(event, order.platform, key)];
  }
  if (event.type === "queued") {
    return [queuedRow(event, key)];
  }
  if (event.type === "try") {
    return attemptRows(event, order, key);
  }
  if (event.type === "stopped") {
    return [notCalledRow(event, key)];
  }
  return [step(key, event.at, "queued", event.type)];
}

function nextAt(order: JourneyOrder) {
  if (order.nextTryAt === null) {
    return undefined;
  }
  return order.nextTryAt;
}

/** What happens next, while the order is still moving or waiting (screens spec, Order panel). */
export function nextStep(order: JourneyOrder) {
  const nextAttempt = order.tryCount + 1;
  const at = nextAt(order);
  if (order.isStuck && at !== undefined) {
    return step("next", at, "next", `Attempt ${nextAttempt} overdue`);
  }
  if (order.isStuck) {
    const row = step("next", undefined, "next", "Sending to the POS");
    row.detail = "This step is overdue.";
    return row;
  }
  if (order.status === "RETRY_SCHEDULED") {
    return step("next", at, "next", `Attempt ${nextAttempt} scheduled`);
  }
  if (order.status === "RECEIVED" || order.status === "QUEUED") {
    return step("next", undefined, "next", "Sending to the POS");
  }
  if (order.status === "REQUIRE_SETUP") {
    return step("next", undefined, "next", "Sends automatically after setup");
  }
  return undefined;
}

function timeOf(at: string) {
  return new Date(at).getTime();
}

/** The journey oldest first, one group per order version; re-runs join at their time. */
export function journeyVersions(order: JourneyOrder) {
  const reruns = [...order.reruns];
  reruns.sort((a, b) => timeOf(a.at) - timeOf(b.at));
  let current: JourneyVersion = { version: 1, rows: [] };
  const versions = [current];
  let rerunIndex = 0;
  for (const [index, event] of order.timeline.entries()) {
    while (
      rerunIndex < reruns.length &&
      timeOf(reruns[rerunIndex].at) < timeOf(event.at)
    ) {
      current.rows.push(rerunRow(reruns[rerunIndex], `rerun-${rerunIndex}`));
      rerunIndex += 1;
    }
    const startsVersion =
      event.type === "received" &&
      isNumber(event.version) &&
      event.version > current.version;
    if (startsVersion) {
      current = { version: Number(event.version), rows: [] };
      versions.push(current);
    }
    current.rows.push(...rowsOf(event, order, `event-${index}`));
  }
  while (rerunIndex < reruns.length) {
    current.rows.push(rerunRow(reruns[rerunIndex], `rerun-${rerunIndex}`));
    rerunIndex += 1;
  }
  return versions.filter((version) => version.rows.length > 0);
}

/** An earlier version folded into one row: how it ended, when, and how long it took. */
export function foldedVersion(version: JourneyVersion) {
  const rows = version.rows.filter((row) => !row.isTechnicalOnly);
  let outcome = "not synced";
  let icon: JourneyIcon = "failed";
  if (rows.some((row) => row.icon === "rejected")) {
    outcome = "rejected";
    icon = "rejected";
  }
  if (rows.some((row) => row.icon === "synced")) {
    outcome = "synced";
    icon = "synced";
  }
  let name = `Version ${version.version} (update)`;
  if (version.version === 1) {
    name = "Version 1 (original order)";
  }
  const times = rows.map((row) => row.at).filter(hasText);
  const first = times.at(0);
  const last = times.at(-1);
  let duration: string | undefined = undefined;
  if (first !== undefined && last !== undefined && times.length > 1) {
    duration = formatBetween(first, last);
  }
  return {
    what: `${name} ${outcome}`,
    icon,
    at: last,
    duration,
    eventCount: rows.length,
  };
}
