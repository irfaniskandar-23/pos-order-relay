import type { ReactNode } from "react";
import { Waypoints } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { appVersion } from "@/lib/version";

export type HeaderProps = {
  modeButton: ReactNode;
  account: ReactNode;
  assistantActive?: boolean;
};

/** The page's top row: the portal's name, the clock's time zone, the version, the mode and the account (screens spec, Header). */
export function Header({
  modeButton,
  account,
  assistantActive = false,
}: HeaderProps) {
  const version = appVersion();

  return (
    <header className="ink bg-background text-foreground border-header-line flex flex-wrap items-center justify-between gap-x-4 gap-y-2 border-b px-4 py-3 sm:px-6">
      <div className="flex items-center gap-2">
        <span className="bg-foreground text-background flex size-7 items-center justify-center rounded-lg">
          <Waypoints className="size-4" aria-hidden="true" />
        </span>
        <span className="font-semibold">Order Relay</span>
        <Badge variant="outline">Ops</Badge>
      </div>
      <nav
        aria-label="Portal"
        className="order-last flex w-full gap-2 text-sm sm:order-none sm:mr-auto sm:w-auto"
      >
        <a
          href="/"
          aria-current={!assistantActive}
          className="rounded-md px-3 py-1.5 text-muted-foreground hover:text-foreground aria-[current=true]:bg-muted aria-[current=true]:text-foreground"
        >
          Orders
        </a>
        <a
          href="/?view=assistant"
          onClick={(event) => {
            if (assistantActive) event.preventDefault();
          }}
          aria-current={assistantActive}
          className="rounded-md px-3 py-1.5 text-muted-foreground hover:text-foreground aria-[current=true]:bg-muted aria-[current=true]:text-foreground"
        >
          Assistant
        </a>
      </nav>
      <div className="flex items-center gap-2 text-sm sm:gap-4">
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
