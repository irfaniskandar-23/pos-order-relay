import { useCallback, useState } from "react";
import { api } from "@/api/client";
import type { components, paths } from "@/api/schema";
import { useApi, type ApiState } from "@/hooks/useApi";
import type { Filters } from "@/hooks/useFilters";

type OrdersDto = components["schemas"]["OrdersDto"];

/** The list's state, plus whether a change is loading behind the cards and rows on screen. */
export type OrdersState = ApiState<OrdersDto> & {
  updating: boolean;
};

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

/** The cards and one page of the table; while a change loads, the last ones stay on screen (ADR-0028 §4). */
export function useOrders(filters: Filters): OrdersState {
  const key = JSON.stringify(ordersQueryOf(filters));

  const readOrders = useCallback(
    function readOrders(signal: AbortSignal) {
      const query: OrdersQuery = JSON.parse(key);
      return api.GET("/api/orders", { params: { query }, signal });
    },
    [key],
  );

  const orders = useApi<OrdersDto>(readOrders);

  const [lastShown, setLastShown] = useState<OrdersDto>();
  if (orders.data !== undefined && orders.data !== lastShown) {
    setLastShown(orders.data);
  }

  const loadingBehind = orders.loading && lastShown !== undefined;
  if (loadingBehind) {
    return { ...orders, loading: false, data: lastShown, updating: true };
  }
  return { ...orders, updating: false };
}
