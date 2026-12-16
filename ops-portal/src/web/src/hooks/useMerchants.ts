import { api } from "@/api/client";
import type { components } from "@/api/schema";
import { useApi } from "@/hooks/useApi";

type MerchantsDto = components["schemas"]["MerchantsDto"];

function readMerchants(signal: AbortSignal) {
  return api.GET("/api/merchants", { signal });
}

/** Every merchant and store, loaded once; the picker searches it in the browser (API contract). */
export function useMerchants() {
  return useApi<MerchantsDto>(readMerchants);
}
