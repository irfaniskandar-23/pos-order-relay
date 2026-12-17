import type { ReactNode } from "react";
import { CopyButton } from "@/components/CopyButton";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import type { TimelineEvent } from "@/lib/journey";
import { formatTime } from "@/lib/time";

export type OrderDataProps = {
  events: TimelineEvent[];
  version: number | undefined;
  syncedVersion: number | null;
  isMasked: boolean;
  now: string;
  onVersion: (version: number) => void;
};

/** Each version the platform sent, newest first, as JSON to read and copy (screens spec, Order panel). */
export function OrderData({
  events,
  version,
  syncedVersion,
  isMasked,
  now,
  onVersion,
}: OrderDataProps) {
  const received = events.filter(
    (event) => event.type === "received" && typeof event.version === "number",
  );
  if (received.length === 0) {
    return (
      <p className="text-muted-foreground text-sm">
        No order data was kept for this order.
      </p>
    );
  }

  const newestFirst = [...received].reverse();
  const latest = newestFirst[0];
  const latestVersion = Number(latest.version);
  let shownVersion = latestVersion;
  if (version !== undefined) {
    shownVersion = version;
  }
  let shown = latest;
  const picked = received.find((event) => event.version === shownVersion);
  if (picked !== undefined) {
    shown = picked;
  }
  const json = JSON.stringify(shown.payload, null, 2);

  const choices: ReactNode[] = [];
  for (const event of newestFirst) {
    const number = Number(event.version);
    const parts = [`${number} of ${latestVersion}`];
    if (number === latestVersion) {
      parts.push("latest");
    }
    if (number === syncedVersion) {
      parts.push("synced");
    }
    parts.push(formatTime(event.at, now));
    const label = parts.join(", ");
    choices.push(
      <SelectItem key={number} value={String(number)}>
        {label}
      </SelectItem>,
    );
  }

  return (
    <div className="flex flex-col gap-3">
      <div className="flex items-center justify-between gap-2">
        <Select
          value={String(shownVersion)}
          onValueChange={(value) => onVersion(Number(value))}
        >
          <SelectTrigger aria-label="Version" className="w-64">
            <SelectValue />
          </SelectTrigger>
          <SelectContent position="popper">{choices}</SelectContent>
        </Select>
        <CopyButton key={shownVersion} label="Copy" text={json} />
      </div>
      {isMasked && (
        <p className="text-muted-foreground text-sm">
          Customer details are hidden for your role. Admins see them in full.
        </p>
      )}
      <pre className="bg-muted max-h-[50vh] overflow-auto rounded p-3 text-xs">
        {json}
      </pre>
    </div>
  );
}
