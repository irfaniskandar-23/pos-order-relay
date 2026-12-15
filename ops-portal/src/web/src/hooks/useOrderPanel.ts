import { useCallback } from "react";
import { api } from "@/api/client";
import type { components } from "@/api/schema";
import { useApi } from "@/hooks/useApi";

type OrderPanelDto = components["schemas"]["OrderPanelDto"];

/** The open order from the URL's `order=<platform>/<platformOrderId>`, fetched fresh each time it opens (ADR-0028 §4). */
export function useOrderPanel(order: string | undefined) {
  const readOrder = useCallback(
    function readOrder(signal: AbortSignal) {
      let key = "";
      if (order !== undefined) {
        key = order;
      }
      const [platform, ...rest] = key.split("/");
      const platformOrderId = rest.join("/");
      return api.GET("/api/orders/{platform}/{platformOrderId}", {
        params: { path: { platform, platformOrderId } },
        signal,
      });
    },
    [order],
  );

  let call: typeof readOrder | undefined = undefined;
  if (order !== undefined) {
    call = readOrder;
  }
  return useApi<OrderPanelDto>(call);
}
