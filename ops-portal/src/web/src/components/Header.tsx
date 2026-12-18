import type { ReactNode } from "react";
import { Waypoints } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { appVersion } from "@/lib/version";

export type HeaderProps = {
  modeButton: ReactNode;
  account: ReactNode;
};

/** The page's top row: the portal's name, the clock's time zone, the version, the mode and the account (screens spec, Header). */
export function Header({ modeButton, account }: HeaderProps) {
  const version = appVersion();

  return (
    <header className="ink bg-background text-foreground border-header-line flex items-center justify-between gap-4 border-b px-6 py-3">
      <div className="flex items-center gap-2">
        <span className="bg-foreground text-background flex size-7 items-center justify-center rounded-lg">
          <Waypoints className="size-4" aria-hidden="true" />
        </span>
        <span className="font-semibold">Order Relay</span>
        <Badge variant="outline">Ops</Badge>
      </div>
      <div className="flex items-center gap-4 text-sm">
        <span className="text-muted-foreground hidden md:inline">
          Malaysia time (UTC+8)
        </span>
        <span className="text-muted-foreground hidden md:inline">
          {version}
        </span>
        {modeButton}
        {account}
      </div>
    </header>
  );
}
