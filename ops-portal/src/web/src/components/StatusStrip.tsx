import { RefreshCw } from "lucide-react";
import { LastOrder } from "@/components/LastOrder";
import { Button } from "@/components/ui/button";
import { formatTime } from "@/lib/time";

export type StatusStripProps = {
  countedAt: string;
  lastOrderReceivedAt: string | null;
  lastOrderProcessedAt: string | null;
  storesWithPosDown: number;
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

/** The strip under the header that everyone sees (screens spec, Status strip). */
export function StatusStrip({
  countedAt,
  lastOrderReceivedAt,
  lastOrderProcessedAt,
  storesWithPosDown,
  onRefresh,
}: StatusStripProps) {
  return (
    <section
      aria-label="System status"
      className="text-muted-foreground flex flex-wrap items-center gap-x-6 gap-y-2 border-b px-6 py-2 text-sm"
    >
      <LastOrder
        label="Last order received"
        at={lastOrderReceivedAt}
        countedAt={countedAt}
      />
      <LastOrder
        label="Last order processed"
        at={lastOrderProcessedAt}
        countedAt={countedAt}
      />
      <span className="text-foreground font-medium">
        {posHealth(storesWithPosDown)}
      </span>
      <span className="ml-auto">
        Counted at {formatTime(countedAt, countedAt)}
      </span>
      <Button variant="outline" size="sm" onClick={onRefresh}>
        <RefreshCw aria-hidden="true" />
        Refresh
      </Button>
    </section>
  );
}
