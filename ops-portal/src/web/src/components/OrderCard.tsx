import type { ReactNode } from "react";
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
  onPick: () => void;
};

/** One card: a count, what it means for a person, and a press that filters the table (screens spec, Cards). */
export function OrderCard({
  title,
  count,
  loading,
  description,
  tone,
  note,
  selected,
  onPick,
}: OrderCardProps) {
  let countText: ReactNode = "–";
  if (count !== undefined) {
    countText = count.toLocaleString("en-MY");
  }
  if (loading) {
    countText = <Skeleton className="my-1 h-7 w-16" />;
  }
  let variant: "outline" | "secondary" = "outline";
  if (selected) {
    variant = "secondary";
  }
  let dot: ReactNode = null;
  if (tone !== undefined) {
    dot = <span className={cn("size-2 rounded-full", toneDot[tone])} />;
  }
  const hasNote = note !== undefined;
  const hasDescription = description !== undefined;

  return (
    <Button
      variant={variant}
      aria-pressed={selected}
      onClick={onPick}
      className={cn(
        "h-auto min-w-40 flex-1 flex-col items-start gap-1 p-4 text-left whitespace-normal",
        selected && "ring-ring ring-2",
      )}
    >
      <span className="flex items-center gap-2 text-sm font-medium">
        {dot}
        {title}
      </span>
      <span className="text-3xl font-semibold tabular-nums">{countText}</span>
      {hasDescription && (
        <span className="text-muted-foreground text-xs font-normal">
          {description}
        </span>
      )}
      {hasNote && (
        <span className="text-status-stopped-foreground text-xs font-medium">
          {note}
        </span>
      )}
    </Button>
  );
}
