import {
  Ban,
  CircleArrowDown,
  CircleCheck,
  CircleDashed,
  CircleDot,
  CircleExclamationPoint,
  CirclePause,
  CirclePlay,
  CircleX,
  type LucideIcon,
} from "lucide-react";
import { useState, type ReactNode } from "react";
import { Button } from "@/components/ui/button";
import {
  foldedVersion,
  journeyVersions,
  nextStep,
  type JourneyIcon,
  type JourneyOrder,
  type JourneyRow,
} from "@/lib/journey";
import { formatClock, formatDay, malaysianDate } from "@/lib/time";
import { cn } from "@/lib/utils";

const icons: Record<JourneyIcon, LucideIcon> = {
  received: CircleArrowDown,
  synced: CircleCheck,
  failed: CircleExclamationPoint,
  stopped: CircleX,
  rejected: Ban,
  hold: CirclePause,
  rerun: CirclePlay,
  queued: CircleDot,
  next: CircleDashed,
};

const iconColours: Record<JourneyIcon, string> = {
  received: "fill-input text-card",
  synced: "fill-status-synced-foreground text-card",
  failed: "fill-status-retrying-foreground text-card",
  stopped: "fill-status-stopped-foreground text-card",
  rejected: "fill-status-stopped-foreground text-card",
  hold: "fill-status-retrying-foreground text-card",
  rerun: "fill-primary text-card",
  queued: "fill-card text-input",
  next: "fill-card text-input",
};

const columns =
  "grid grid-cols-[5.5rem_1rem_minmax(0,1fr)_3.5rem] items-start gap-x-2.5";

type RailLine = "none" | "solid" | "dashed";

type JourneyEntry =
  | { kind: "row"; row: JourneyRow }
  | { kind: "heading"; label: string }
  | {
      kind: "folded";
      version: number;
      isOpen: boolean;
      summary: ReturnType<typeof foldedVersion>;
    };

function railClasses(line: RailLine, isHeading: boolean) {
  return cn(
    "relative self-stretch",
    line !== "none" &&
      "after:absolute after:-bottom-3.5 after:left-[7px] after:top-3 after:w-0.5 after:bg-border",
    line === "dashed" &&
      "after:border-input after:w-0 after:border-l-2 after:border-dashed after:bg-transparent",
    isHeading && "after:top-0",
  );
}

function timeCell(at: string | undefined, firstAt: string) {
  if (at === undefined) {
    return <span className="text-muted-foreground text-[13px]">—</span>;
  }
  let day: ReactNode = null;
  if (malaysianDate(at) !== malaysianDate(firstAt)) {
    day = <span className="text-muted-foreground block">{formatDay(at)}</span>;
  }
  return (
    <span className="text-muted-foreground text-[13px] whitespace-nowrap">
      {formatClock(at)}
      {day}
    </span>
  );
}

function iconCell(icon: JourneyIcon, line: RailLine) {
  const Icon = icons[icon];
  return (
    <span className={railClasses(line, false)}>
      <Icon
        aria-hidden="true"
        className={cn(
          "bg-card relative z-10 mt-0.5 size-4 rounded-full",
          iconColours[icon],
        )}
      />
    </span>
  );
}

function technicalBlock(row: JourneyRow) {
  const hasRawError = row.rawError !== undefined;
  if (row.technical.length === 0 && !hasRawError) {
    return null;
  }
  return (
    <div className="bg-background mt-1.5 flex flex-col gap-1 rounded-lg px-2.5 py-2 text-xs">
      <span className="flex flex-wrap gap-x-3">
        {row.technical.map((part) => (
          <span key={part}>{part}</span>
        ))}
      </span>
      {hasRawError && (
        <span className="font-mono break-words">{row.rawError}</span>
      )}
    </div>
  );
}

export type OrderJourneyProps = {
  order: JourneyOrder & { receivedAt: string };
  showTechnical: boolean;
  onViewVersion: (version: number) => void;
};

/** The order's journey, oldest first; earlier versions fold into one row (screens spec, Order panel). */
export function OrderJourney({
  order,
  showTechnical,
  onViewVersion,
}: OrderJourneyProps) {
  const [openVersions, setOpenVersions] = useState<number[]>([]);

  function toggleVersion(version: number) {
    if (openVersions.includes(version)) {
      setOpenVersions(openVersions.filter((open) => open !== version));
      return;
    }
    setOpenVersions([...openVersions, version]);
  }

  function isShown(row: JourneyRow) {
    return showTechnical || !row.isTechnicalOnly;
  }

  const versions = journeyVersions(order);
  const entries: JourneyEntry[] = [];
  for (const [index, version] of versions.entries()) {
    const isLatest = index === versions.length - 1;
    const isOpen = openVersions.includes(version.version);
    if (!isLatest) {
      const summary = foldedVersion(version);
      entries.push({
        kind: "folded",
        version: version.version,
        isOpen,
        summary,
      });
    }
    if (isLatest && versions.length > 1) {
      entries.push({
        kind: "heading",
        label: `Version ${version.version} (latest)`,
      });
    }
    const showRows = isLatest || isOpen;
    for (const row of version.rows) {
      if (showRows && isShown(row)) {
        entries.push({ kind: "row", row });
      }
    }
  }
  const next = nextStep(order);
  if (next !== undefined) {
    entries.push({ kind: "row", row: next });
  }

  const items: ReactNode[] = [];
  for (const [index, entry] of entries.entries()) {
    const following = entries.at(index + 1);
    let line: RailLine = "solid";
    if (following === undefined) {
      line = "none";
    }
    const followingIsNext =
      following !== undefined &&
      following.kind === "row" &&
      following.row.icon === "next";
    if (followingIsNext) {
      line = "dashed";
    }

    if (entry.kind === "heading") {
      items.push(
        <li key={entry.label} className={columns}>
          <span />
          <span className={railClasses(line, true)} />
          <span className="text-muted-foreground text-xs font-semibold">
            {entry.label}
          </span>
          <span />
        </li>,
      );
      continue;
    }

    if (entry.kind === "folded") {
      let toggle = `Show ${entry.summary.eventCount} events`;
      if (entry.isOpen) {
        toggle = "Hide events";
      }
      items.push(
        <li key={`version-${entry.version}`} className={columns}>
          {timeCell(entry.summary.at, order.receivedAt)}
          {iconCell(entry.summary.icon, line)}
          <span className="flex min-w-0 flex-col gap-0.5">
            <span className="font-medium">{entry.summary.what}</span>
            <Button
              variant="link"
              className="h-auto self-start p-0"
              aria-expanded={entry.isOpen}
              onClick={() => toggleVersion(entry.version)}
            >
              {toggle}
            </Button>
          </span>
          <span className="text-right tabular-nums">
            {entry.summary.duration}
          </span>
        </li>,
      );
      continue;
    }

    const row = entry.row;
    const isNext = row.icon === "next";
    const viewVersion = row.viewVersion;
    const canView = viewVersion !== undefined;
    let detail: ReactNode = null;
    if (row.detail !== undefined) {
      detail = <span className="text-muted-foreground">{row.detail}</span>;
    }
    let technical: ReactNode = null;
    if (showTechnical) {
      technical = technicalBlock(row);
    }
    items.push(
      <li key={row.key} className={columns}>
        {timeCell(row.at, order.receivedAt)}
        {iconCell(row.icon, line)}
        <span className="flex min-w-0 flex-col gap-0.5">
          <span
            className={cn(
              "font-medium",
              isNext && "text-muted-foreground font-normal",
            )}
          >
            {row.what}
          </span>
          {detail}
          {canView && (
            <Button
              variant="link"
              className="h-auto self-start p-0"
              onClick={() => onViewVersion(viewVersion)}
            >
              View order data
            </Button>
          )}
          {technical}
        </span>
        <span
          className={cn(
            "text-right tabular-nums",
            row.isSlow && "text-status-retrying-foreground font-medium",
          )}
        >
          {row.duration}
        </span>
      </li>,
    );
  }

  return (
    <div className="flex flex-col gap-3.5 tabular-nums">
      <div
        aria-hidden="true"
        className={cn(columns, "text-muted-foreground text-xs")}
      >
        <span>Time</span>
        <span />
        <span>Event</span>
        <span className="text-right">Duration</span>
      </div>
      <ol className="flex flex-col gap-3.5">{items}</ol>
    </div>
  );
}
