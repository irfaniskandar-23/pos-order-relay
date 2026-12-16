import { Waypoints } from "lucide-react";
import { appVersion } from "@/lib/version";

/** The landing band's own top row: mark, name, "Ops" and version (screens spec, Landing page). */
export function LandingHeader() {
  const version = appVersion();

  return (
    <header className="flex items-center justify-between gap-4 border-b border-white/10 px-6 py-3">
      <div className="flex items-center gap-2">
        <Waypoints className="size-5" aria-hidden="true" />
        <span className="font-semibold">Order Relay</span>
        <span className="rounded-md border border-white/25 px-2 py-0.5 text-xs">
          Ops
        </span>
      </div>
      <span className="text-sm text-slate-400">{version}</span>
    </header>
  );
}
