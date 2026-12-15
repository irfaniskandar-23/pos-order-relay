import { useFilters } from "@/hooks/useFilters";
import { useMerchants } from "@/hooks/useMerchants";
import { useOrderPanel } from "@/hooks/useOrderPanel";
import { useOrders } from "@/hooks/useOrders";
import { useSlowLoad } from "@/hooks/useSlowLoad";
import { useSystemStatus } from "@/hooks/useSystemStatus";

/** Everything the orders page loads, and Refresh, the only way to load it again (screens spec, Status strip). */
export function useOrdersPage() {
  const status = useSystemStatus();
  const merchants = useMerchants();
  const filters = useFilters();
  const orders = useOrders(filters.filters);
  const panel = useOrderPanel(filters.filters.order);
  const wakingUp = useSlowLoad(orders.loading);

  function refresh() {
    status.refresh();
    orders.refresh();
    filters.forgetCountedAt();
  }

  return { status, merchants, filters, orders, panel, wakingUp, refresh };
}
