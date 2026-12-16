import type { ReactNode } from "react";
import { RefreshCw } from "lucide-react";
import { LastOrder } from "@/components/LastOrder";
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

function posHealth(storesWithPosDown: number) {
  if (storesWithPosDown === 0) {
    return "POS online at every store";
  }
  if (storesWithPosDown === 1) {
    return "POS down at 1 store";
  }
  return `POS down at ${storesWithPosDown} stores`;
}

/** The strip under the header that everyone sees; grey bars while loading, "Not loaded" if it failed (screens spec). */
export function StatusStrip({ values, loading, onRefresh }: StatusStripProps) {
  let content: ReactNode = <span>Not loaded</span>;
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
    content = (
      <>
        <LastOrder
          label="Last order received"
          at={values.lastOrderReceivedAt}
          countedAt={values.countedAt}
        />
        <LastOrder
          label="Last order processed"
          at={values.lastOrderProcessedAt}
          countedAt={values.countedAt}
        />
        <span className="text-foreground font-medium">
          {posHealth(values.storesWithPosDown)}
        </span>
        <span className="ml-auto">
          Counted at {formatTime(values.countedAt, values.countedAt)}
        </span>
      </>
    );
  }

  return (
    <section
      aria-label="System status"
      aria-busy={loading}
      className="text-muted-foreground flex flex-wrap items-center gap-x-6 gap-y-2 border-b px-6 py-2 text-sm"
    >
      {content}
      <Button
        variant="outline"
        size="sm"
        onClick={onRefresh}
        className="ml-auto"
      >
        <RefreshCw aria-hidden="true" />
        Refresh
      </Button>
    </section>
  );
}
