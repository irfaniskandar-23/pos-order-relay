import { api } from "@/api/client";
import type { components } from "@/api/schema";
import { useApi } from "@/hooks/useApi";

type SystemStatusDto = components["schemas"]["SystemStatusDto"];

function readSystemStatus(signal: AbortSignal) {
  return api.GET("/api/system-status", { signal });
}

/** The status strip: last orders, POS health and when it was counted. */
export function useSystemStatus() {
  return useApi<SystemStatusDto>(readSystemStatus);
}
