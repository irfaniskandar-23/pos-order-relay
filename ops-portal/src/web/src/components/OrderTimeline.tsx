import type { ReactNode } from "react";
import { Button } from "@/components/ui/button";
import { platformName } from "@/lib/platforms";
import { statusWord } from "@/lib/statuses";
import { formatTime } from "@/lib/time";

export type TimelineEvent = {
  at: string;
  type: string;
  version: number | null;
  isEdit: boolean | null;
  tryNumber: number | null;
  httpStatus: number | null;
  durationMs: number | null;
  resultStatus: string | null;
  reasonTitle: string | null;
  payload: unknown;
  rawError: string | null;
};

export type OrderTimelineProps = {
  platform: string;
  events: TimelineEvent[];
  nextTryAt: string | null;
  now: string;
  onViewVersion: (version: number) => void;
};

/** A field the API leaves out arrives as undefined, not null (order panel API). */
function isNumber(value: unknown): value is number {
  return typeof value === "number";
}

function hasText(value: unknown): value is string {
  return typeof value === "string" && value !== "";
}

function tryHeading(event: TimelineEvent) {
  let heading = "Sent to the POS, not counted as a try";
  if (isNumber(event.tryNumber)) {
    heading = `Try ${event.tryNumber}`;
  }
  if (isNumber(event.httpStatus)) {
    return `${heading}: the POS answered ${event.httpStatus}`;
  }
  return `${heading}: no answer from the POS`;
}

function eventHeading(event: TimelineEvent, platform: string) {
  if (event.type === "received" && event.isEdit === true) {
    return `Edited on ${platformName(platform)}`;
  }
  if (event.type === "received") {
    return `Received from ${platformName(platform)}`;
  }
  if (event.type === "queued") {
    return "Queued to send to the POS";
  }
  if (event.type === "try") {
    return tryHeading(event);
  }
  if (event.type === "stopped") {
    return "Stopped before sending to the POS";
  }
  return event.type;
}

function eventDetails(event: TimelineEvent) {
  const details: string[] = [];
  if (isNumber(event.version)) {
    details.push(`Version ${event.version}`);
  }
  if (hasText(event.resultStatus)) {
    details.push(statusWord(event.resultStatus, false).word);
  }
  if (hasText(event.reasonTitle)) {
    details.push(event.reasonTitle);
  }
  if (isNumber(event.durationMs)) {
    details.push(`${(event.durationMs / 1000).toFixed(1)} s`);
  }
  return details.join(". ");
}

/** Each step of the order with its time, oldest first (screens spec, Order panel). */
export function OrderTimeline({
  platform,
  events,
  nextTryAt,
  now,
  onViewVersion,
}: OrderTimelineProps) {
  const steps: ReactNode[] = [];
  for (const [index, event] of events.entries()) {
    const version = event.version;
    const canView =
      event.type === "received" &&
      isNumber(version) &&
      event.payload !== undefined;
    const rawError = event.rawError;
    const hasRawError = hasText(rawError);
    steps.push(
      <li
        key={`${event.at}-${index}`}
        className="flex flex-col gap-1 border-l-2 pb-4 pl-4"
      >
        <span className="text-muted-foreground text-xs tabular-nums">
          {formatTime(event.at, now)}
        </span>
        <span className="font-medium">{eventHeading(event, platform)}</span>
        <span className="text-muted-foreground text-sm">
          {eventDetails(event)}
        </span>
        {hasRawError && (
          <pre className="bg-muted overflow-x-auto rounded p-2 text-xs whitespace-pre-wrap">
            {rawError}
          </pre>
        )}
        {canView && (
          <Button
            variant="link"
            className="h-auto self-start p-0"
            onClick={() => onViewVersion(version)}
          >
            View order data
          </Button>
        )}
      </li>,
    );
  }

  let waiting: ReactNode = null;
  if (nextTryAt !== null) {
    waiting = (
      <li className="border-status-retrying-foreground text-status-retrying-foreground border-l-2 pl-4 text-sm">
        Next try at {formatTime(nextTryAt, now)}
      </li>
    );
  }

  return (
    <ol className="flex flex-col">
      {steps}
      {waiting}
    </ol>
  );
}
