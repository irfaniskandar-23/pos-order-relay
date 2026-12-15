import { useFilters } from "@/hooks/useFilters";
import { useMerchants } from "@/hooks/useMerchants";
import { useOrders } from "@/hooks/useOrders";
import { useSystemStatus } from "@/hooks/useSystemStatus";

/** Everything the orders page loads, and Refresh, the only way to load it again (screens spec, Status strip). */
export function useOrdersPage() {
  const status = useSystemStatus();
  const merchants = useMerchants();
  const filters = useFilters();
  const orders = useOrders(filters.filters);

  function refresh() {
    status.refresh();
    orders.refresh();
    filters.forgetCountedAt();
  }

  return { status, merchants, filters, orders, refresh };
}
