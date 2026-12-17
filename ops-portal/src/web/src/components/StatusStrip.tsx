import type { ReactNode } from "react";
import { ArrowRight, RefreshCw } from "lucide-react";
import { LastOrder } from "@/components/LastOrder";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { formatTime } from "@/lib/time";

export type StripValues = {
  countedAt: string;
  lastOrderReceivedAt: string | null;
  lastOrderProcessedAt: string | null;
  storesWithPosDown: number;
};

export type StatusStripProps = {
  values: StripValues | undefined;
  loading: boolean;
  onRefresh: () => void;
};

function posDownText(storesWithPosDown: number) {
  if (storesWithPosDown === 1) {
    return "POS down at 1 store right now";
  }
  return `POS down at ${storesWithPosDown} stores right now`;
}

/** The strip everyone sees, read in the order an order travels; grey bars while loading, "Not loaded" if it failed (screens spec). */
export function StatusStrip({ values, loading, onRefresh }: StatusStripProps) {
  let content: ReactNode = <span>Not loaded</span>;
  let countedAt: ReactNode = null;
  if (loading) {
    content = (
      <>
        <Skeleton className="h-4 w-56" />
        <Skeleton className="h-4 w-56" />
        <Skeleton className="h-4 w-40" />
      </>
    );
  }
  if (!loading && values !== undefined) {
    let posHealth: ReactNode = <span>No POS down right now</span>;
    if (values.storesWithPosDown > 0) {
      posHealth = (
        <Badge variant="retrying">
          {posDownText(values.storesWithPosDown)}
        </Badge>
      );
    }
    content = (
      <>
        <LastOrder
          label="Last order received"
          at={values.lastOrderReceivedAt}
          countedAt={values.countedAt}
        />
        <ArrowRight className="size-4" aria-hidden="true" />
        <LastOrder
          label="Last order processed"
          at={values.lastOrderProcessedAt}
          countedAt={values.countedAt}
        />
        <ArrowRight className="size-4" aria-hidden="true" />
        {posHealth}
      </>
    );
    countedAt = (
      <span>Counted at {formatTime(values.countedAt, values.countedAt)}</span>
    );
  }

  return (
    <section
      aria-label="System status"
      aria-busy={loading}
      className="bg-card text-muted-foreground flex flex-wrap items-center gap-x-3 gap-y-2 rounded-xl border px-4 py-3 text-sm"
    >
      {content}
      <div className="ml-auto flex items-center gap-3">
        {countedAt}
        <Button variant="outline" size="sm" onClick={onRefresh}>
          <RefreshCw aria-hidden="true" />
          Refresh
        </Button>
      </div>
    </section>
  );
}
