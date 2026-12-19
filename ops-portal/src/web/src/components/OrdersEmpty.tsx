import { Button } from "@/components/ui/button";
import { periodTitle, shortDayName } from "@/lib/period";

export type OrdersEmptyProps = {
  orderId: string | undefined;
  latestDayWithOrders: string | null;
  onClearSearch: () => void;
  onShowDay: (date: string) => void;
  onClearFilters: () => void;
};

/** An empty table always offers the next step (screens spec, Table, empty states). */
export function OrdersEmpty({
  orderId,
  latestDayWithOrders,
  onClearSearch,
  onShowDay,
  onClearFilters,
}: OrdersEmptyProps) {
  let title = "No orders match these filters";
  let text = "Try another card or store, or clear the filters.";
  let action = "Clear filters";
  let onAction = onClearFilters;

  if (latestDayWithOrders !== null) {
    const day = latestDayWithOrders;
    title = "No orders in this period";
    text = `The latest orders are from ${periodTitle("today", day, undefined)}.`;
    action = `Show ${shortDayName(day)}`;
    onAction = () => onShowDay(day);
  }
  if (orderId !== undefined) {
    title = `No order matches "${orderId}"`;
    text =
      "An order no. such as GF-720 repeats every day, so it is searched in the chosen store and period only. Platform order IDs and POS order numbers are searched on every day.";
    action = "Clear search";
    onAction = onClearSearch;
  }

  return (
    <div className="bg-card flex flex-col items-start gap-3 rounded-xl border p-8">
      <h2 className="font-semibold">{title}</h2>
      <p className="text-muted-foreground max-w-prose text-sm">{text}</p>
      <Button variant="outline" onClick={onAction}>
        {action}
      </Button>
    </div>
  );
}
