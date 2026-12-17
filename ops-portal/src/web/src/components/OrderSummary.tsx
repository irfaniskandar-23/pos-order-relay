import type { ReactNode } from "react";
import type { PanelOrder } from "@/components/OrderPanel";
import {
  latestAttempt,
  latestResult,
  latestVersion,
  receivedAt,
  sourceWord,
  type TimelineEvent,
} from "@/lib/journey";
import { statusWord, statusWords, toneFill, toneText } from "@/lib/statuses";
import {
  formatBetween,
  formatClock,
  formatDate,
  malaysianDate,
} from "@/lib/time";
import { cn } from "@/lib/utils";

type SummaryField = {
  label: string;
  value: string;
  date: string | undefined;
};

const empty = "—";

const movingStatuses = ["RECEIVED", "QUEUED", "RETRY_SCHEDULED"];

function syncedAt(events: TimelineEvent[]) {
  const synced = events.filter(
    (event) => event.type === "try" && event.resultStatus === "COMPLETED",
  );
  const last = synced.at(-1);
  if (last === undefined) {
    return undefined;
  }
  return last.at;
}

function attemptAt(events: TimelineEvent[]) {
  const attempt = latestAttempt(events);
  if (attempt === undefined) {
    return undefined;
  }
  return attempt.at;
}

function resultAt(events: TimelineEvent[]) {
  const result = latestResult(events);
  if (result === undefined) {
    return undefined;
  }
  return result.at;
}

function timeField(
  label: string,
  at: string | undefined,
  firstAt: string | undefined,
): SummaryField {
  if (at === undefined) {
    return { label, value: empty, date: undefined };
  }
  let date: string | undefined = undefined;
  const isFirst = firstAt === undefined;
  if (isFirst || malaysianDate(at) !== malaysianDate(firstAt)) {
    date = formatDate(at);
  }
  return { label, value: formatClock(at), date };
}

function durationField(from: string, to: string | undefined): SummaryField {
  if (to === undefined) {
    return { label: "Duration", value: empty, date: undefined };
  }
  return { label: "Duration", value: formatBetween(from, to), date: undefined };
}

function endField(order: PanelOrder) {
  if (order.status === "COMPLETED") {
    return { label: "Synced to POS", at: syncedAt(order.timeline) };
  }
  if (order.status === "FAILED") {
    return { label: "Stopped", at: resultAt(order.timeline) };
  }
  if (order.status === "REJECTED") {
    return { label: "Rejected", at: resultAt(order.timeline) };
  }
  return { label: "Synced to POS", at: undefined };
}

function summaryFields(order: PanelOrder, latest: number): SummaryField[] {
  let firstLabel = "Received";
  let firstAt = order.receivedAt;
  const latestAt = receivedAt(order.timeline, latest);
  if (latest > 1 && latestAt !== undefined) {
    firstLabel = `Version ${latest} received`;
    firstAt = latestAt;
  }
  const first = timeField(firstLabel, firstAt, undefined);
  let nextAt: string | undefined = undefined;
  if (order.nextTryAt !== null) {
    nextAt = order.nextTryAt;
  }
  const lastAttempt = timeField(
    "Last attempt",
    attemptAt(order.timeline),
    firstAt,
  );
  if (order.isStuck) {
    return [first, lastAttempt, timeField("Next attempt due", nextAt, firstAt)];
  }
  if (order.status === "RETRY_SCHEDULED") {
    return [first, lastAttempt, timeField("Next attempt", nextAt, firstAt)];
  }
  const end = endField(order);
  const second = timeField(end.label, end.at, firstAt);
  return [first, second, durationField(firstAt, end.at)];
}

function summaryLine(order: PanelOrder, latest: number) {
  if (order.isStuck) {
    return "The next attempt did not start on time.";
  }
  if (order.status === "COMPLETED" && latest > 1) {
    let synced = latest;
    if (order.syncedVersion !== null) {
      synced = order.syncedVersion;
    }
    return `Version ${synced} of ${latest} synced to the POS.`;
  }
  if (order.status === "COMPLETED") {
    return "Order synced to the POS.";
  }
  if (order.status === "RECEIVED" || order.status === "QUEUED") {
    return statusWords.sending.meaning;
  }
  return undefined;
}

function summaryNotes(order: PanelOrder, latest: number) {
  const notes: string[] = [];
  const synced = order.syncedVersion;
  const posIsBehind = synced !== null && synced < latest;
  const isMoving = movingStatuses.includes(order.status) && !order.isStuck;
  if (posIsBehind && isMoving) {
    notes.push(
      `Version ${synced} remains in the POS until version ${latest} is synced.`,
    );
  }
  if (posIsBehind && !isMoving) {
    notes.push(
      `Version ${latest} not synced. Version ${synced} remains in the POS.`,
    );
  }
  const timedOut =
    order.status === "FAILED" &&
    order.reason !== null &&
    order.reason.code === "TIMEOUT";
  if (timedOut) {
    notes.push("Delivery unconfirmed. The POS may have saved the order.");
  }
  return notes;
}

function reasonRows(order: PanelOrder) {
  if (order.reason === null) {
    return null;
  }
  const result = latestResult(order.timeline);
  let source: ReactNode = null;
  if (result !== undefined) {
    source = (
      <>
        <dt className="text-muted-foreground">Source</dt>
        <dd>{sourceWord(result)}</dd>
      </>
    );
  }
  return (
    <dl className="grid grid-cols-[4rem_minmax(0,1fr)] gap-x-2 gap-y-0.5">
      <dt className="text-muted-foreground">Reason</dt>
      <dd>{order.reason.title}</dd>
      {source}
    </dl>
  );
}

export type OrderSummaryProps = {
  order: PanelOrder;
};

/** The order's status, why, and its key times, first in the panel (screens spec, Order panel). */
export function OrderSummary({ order }: OrderSummaryProps) {
  const word = statusWord(order.status, order.isStuck);
  const StatusIcon = word.icon;
  const latest = latestVersion(order.timeline);
  const line = summaryLine(order, latest);
  const hasLine = line !== undefined;

  const notes: ReactNode[] = [];
  for (const note of summaryNotes(order, latest)) {
    notes.push(
      <p key={note} className="font-semibold">
        {note}
      </p>,
    );
  }

  const fields: ReactNode[] = [];
  for (const field of summaryFields(order, latest)) {
    const isEmpty = field.value === empty;
    let date: ReactNode = null;
    if (field.date !== undefined) {
      date = (
        <span className="text-muted-foreground text-xs">{field.date}</span>
      );
    }
    fields.push(
      <div key={field.label} className="flex min-w-0 flex-col gap-0.5">
        <dt className="text-muted-foreground text-xs">{field.label}</dt>
        <dd className="flex flex-col gap-0.5">
          <span
            className={cn(
              "text-lg font-semibold tabular-nums",
              isEmpty && "text-muted-foreground",
            )}
          >
            {field.value}
          </span>
          {date}
        </dd>
      </div>,
    );
  }

  return (
    <section
      aria-label="Status"
      className="bg-background flex flex-col gap-3.5 rounded-xl p-4"
    >
      <div className="flex items-start gap-3">
        <div
          className={cn(
            "flex size-9 shrink-0 items-center justify-center rounded-[10px]",
            toneFill[word.tone],
          )}
        >
          <StatusIcon className="size-[18px]" aria-hidden="true" />
        </div>
        <div className="flex min-w-0 flex-col gap-0.5">
          <h3 className={cn("text-base font-semibold", toneText[word.tone])}>
            {word.word}
          </h3>
          {hasLine && <p>{line}</p>}
          {reasonRows(order)}
          {notes}
        </div>
      </div>
      <dl className="border-input/25 grid grid-cols-3 gap-3 border-t pt-3">
        {fields}
      </dl>
    </section>
  );
}
