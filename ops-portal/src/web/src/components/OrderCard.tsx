import type { ReactNode } from "react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { toneDot, type Tone } from "@/lib/statuses";
import { cn } from "@/lib/utils";

export type OrderCardProps = {
  title: string;
  count: number | undefined;
  loading: boolean;
  description: string | undefined;
  tone: Tone | undefined;
  note: string | undefined;
  selected: boolean;
  alarm: boolean;
  onPick: () => void;
};

/** One card: a count, its meaning, and a press that filters the table (screens spec, Cards; dark mode spec, decision 4). */
export function OrderCard({
  title,
  count,
  loading,
  description,
  tone,
  note,
  selected,
  alarm,
  onPick,
}: OrderCardProps) {
  let countText: ReactNode = "–";
  if (count !== undefined) {
    countText = count.toLocaleString("en-MY");
  }
  if (loading) {
    countText = <Skeleton className="my-1 h-7 w-16" />;
  }
  let look = "bg-card hover:bg-muted border-border border p-4";
  if (alarm) {
    look =
      "bg-status-stopped hover:bg-status-stopped border-status-stopped-border border p-4";
  }
  if (selected) {
    look = "bg-selection hover:bg-selection border-primary border-2 p-[15px]";
  }
  if (selected && alarm) {
    look =
      "bg-status-stopped hover:bg-status-stopped border-primary border-2 p-[15px]";
  }
  let countClass = "text-3xl font-semibold tabular-nums";
  if (alarm) {
    countClass = cn(countClass, "text-status-stopped-foreground");
  }
  let dot: ReactNode = null;
  if (tone !== undefined) {
    dot = <span className={cn("size-2 rounded-full", toneDot[tone])} />;
  }
  const hasNote = note !== undefined;
  const hasDescription = description !== undefined;

  return (
    <Button
      variant="secondary"
      aria-pressed={selected}
      onClick={onPick}
      className={cn(
        "h-auto min-w-40 flex-1 flex-col items-start justify-start gap-1 rounded-xl text-left whitespace-normal",
        look,
      )}
    >
      <span className="flex items-center gap-2 text-sm font-medium">
        {dot}
        {title}
      </span>
      <span className={countClass}>{countText}</span>
      {hasDescription && (
        <span className="text-muted-foreground text-xs font-normal">
          {description}
        </span>
      )}
      {hasNote && <Badge variant="stuck">{note}</Badge>}
    </Button>
  );
}
