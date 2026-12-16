import { api } from "@/api/client";
import type { components } from "@/api/schema";
import { useApi } from "@/hooks/useApi";

type MeDto = components["schemas"]["MeDto"];

function readMe(signal: AbortSignal) {
  return api.GET("/api/me", { signal });
}

/** Who is signed in. It reads app settings only, so it never wakes the database (ADR-0023 §2). */
export function useMe() {
  return useApi<MeDto>(readMe);
}
