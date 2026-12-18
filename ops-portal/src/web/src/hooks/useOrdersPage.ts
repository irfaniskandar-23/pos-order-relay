import { useFilters } from "@/hooks/useFilters";
import { useMerchants } from "@/hooks/useMerchants";
import { useOrderPanel } from "@/hooks/useOrderPanel";
import { useOrders } from "@/hooks/useOrders";
import { useReasons } from "@/hooks/useReasons";
import { useRerun } from "@/hooks/useRerun";
import { useSlowLoad } from "@/hooks/useSlowLoad";
import { useSystemStatus } from "@/hooks/useSystemStatus";
import type { ReasonStatuses } from "@/lib/statuses";

/** Everything the orders page loads, and Refresh, the only way to load it again (screens spec, Status strip). */
export function useOrdersPage() {
  const status = useSystemStatus();
  const merchants = useMerchants();
  const reasons = useReasons();
  let reasonList: ReasonStatuses[] = [];
  if (reasons.data !== undefined) {
    reasonList = reasons.data.reasons;
  }
  const filters = useFilters(reasonList);
  const orders = useOrders(filters.filters);
  const panel = useOrderPanel(filters.filters.order);
  const ordersWaiting = orders.loading || orders.updating;
  const wakingUp = useSlowLoad(ordersWaiting);

  function refresh() {
    status.refresh();
    orders.refresh();
    filters.forgetCountedAt();
  }

  function refreshAfterRerun() {
    refresh();
    panel.refresh();
  }

  const rerun = useRerun(filters.filters, refreshAfterRerun);

  return {
    status,
    merchants,
    reasons,
    filters,
    orders,
    panel,
    wakingUp,
    refresh,
    rerun,
  };
}
