import { OrderCard } from "@/components/OrderCard";
import { Separator } from "@/components/ui/separator";

export type CardCounts = {
  received: number;
  processing: number;
  retrying: number;
  inPos: number;
  needsAttention: number;
  stuck: number;
};

export type OrderCardsProps = {
  counts: CardCounts | undefined;
  loading: boolean;
  status: string[];
  onPick: (status: string[]) => void;
};

function isOnly(status: string[], value: string) {
  return status.length === 1 && status[0] === value;
}

/** The five cards in journey order; they count the scope, never the status filter (screens spec, Cards). */
export function OrderCards({
  counts,
  loading,
  status,
  onPick,
}: OrderCardsProps) {
  let stuckNote: string | undefined = undefined;
  if (counts !== undefined && counts.stuck > 0) {
    stuckNote = `${counts.stuck} stuck`;
  }
  const alarm = counts !== undefined && counts.needsAttention > 0;

  return (
    <section
      aria-label="Order counts"
      className="flex flex-wrap items-stretch gap-3"
    >
      <OrderCard
        title="All orders"
        loading={loading}
        count={counts?.received}
        description={undefined}
        tone={undefined}
        note={undefined}
        selected={status.length === 0}
        alarm={false}
        onPick={() => onPick([])}
      />
      <Separator orientation="vertical" className="h-auto" />
      <OrderCard
        title="Sending"
        loading={loading}
        count={counts?.processing}
        description="On its way to the POS."
        tone="sending"
        note={undefined}
        selected={isOnly(status, "processing")}
        alarm={false}
        onPick={() => onPick(["processing"])}
      />
      <OrderCard
        title="Retrying"
        loading={loading}
        count={counts?.retrying}
        description="Sending failed. Trying again by itself."
        tone="retrying"
        note={undefined}
        selected={isOnly(status, "retrying")}
        alarm={false}
        onPick={() => onPick(["retrying"])}
      />
      <OrderCard
        title="In POS"
        loading={loading}
        count={counts?.inPos}
        description="Saved in the POS."
        tone="inPos"
        note={undefined}
        selected={isOnly(status, "inPos")}
        alarm={false}
        onPick={() => onPick(["inPos"])}
      />
      <OrderCard
        title="Needs attention"
        loading={loading}
        count={counts?.needsAttention}
        description="Stopped. A person needs to check it."
        tone="stopped"
        note={stuckNote}
        selected={isOnly(status, "needsAttention")}
        alarm={alarm}
        onPick={() => onPick(["needsAttention"])}
      />
    </section>
  );
}
