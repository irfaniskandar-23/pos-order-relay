import { useCallback } from "react";
import { api } from "@/api/client";
import type { components, paths } from "@/api/schema";
import { useApi } from "@/hooks/useApi";
import type { Filters } from "@/hooks/useFilters";

type OrdersDto = components["schemas"]["OrdersDto"];

type OrdersQuery = NonNullable<
  paths["/api/orders"]["get"]["parameters"]["query"]
>;

/** The list call's query: every filter but the open order, so opening a panel never reloads the list (ADR-0028 §5). */
export function ordersQueryOf(filters: Filters): OrdersQuery {
  const query: OrdersQuery = {
    Merchant: filters.merchant,
    Store: filters.store,
    Platform: filters.platform,
    PlatformStoreId: filters.platformStoreId,
    Status: filters.status,
    Cause: filters.cause,
    OrderId: filters.orderId,
    Page: filters.page,
    PageSize: filters.pageSize,
    CountedAt: filters.countedAt,
  };
  if (filters.date === undefined) {
    query.Period = filters.period;
  }
  if (filters.date !== undefined) {
    query.Date = filters.date;
  }
  return query;
}

/** The cards and one page of the table, sent again only when a filter changes or on Refresh. */
export function useOrders(filters: Filters) {
  const key = JSON.stringify(ordersQueryOf(filters));

  const readOrders = useCallback(
    function readOrders(signal: AbortSignal) {
      const query: OrdersQuery = JSON.parse(key);
      return api.GET("/api/orders", { params: { query }, signal });
    },
    [key],
  );

  return useApi<OrdersDto>(readOrders);
}
