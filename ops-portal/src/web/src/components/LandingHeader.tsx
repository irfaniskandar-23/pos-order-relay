import { Waypoints } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { appVersion } from "@/lib/version";

/** The landing band's own top row: mark, name, "Ops" and version (screens spec, Landing page). */
export function LandingHeader() {
  const version = appVersion();

  return (
    <header className="flex items-center justify-between gap-4 border-b px-6 py-3">
      <div className="flex items-center gap-2">
        <span className="bg-foreground text-background flex size-7 items-center justify-center rounded-lg">
          <Waypoints className="size-4" aria-hidden="true" />
        </span>
        <span className="font-semibold">Order Relay</span>
        <Badge variant="outline">Ops</Badge>
      </div>
      <span className="text-muted-foreground text-sm">{version}</span>
    </header>
  );
}
