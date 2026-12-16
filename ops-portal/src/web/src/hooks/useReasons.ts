import { api } from "@/api/client";
import type { components } from "@/api/schema";
import { useApi } from "@/hooks/useApi";

type ReasonsDto = components["schemas"]["ReasonsDto"];

function readReasons(signal: AbortSignal) {
  return api.GET("/api/reasons", { signal });
}

/** Every reason in the error catalog, loaded once, for the reason filter (API contract). */
export function useReasons() {
  return useApi<ReasonsDto>(readReasons);
}
