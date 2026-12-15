import { Waypoints } from "lucide-react";
import { AccountMenu } from "@/components/AccountMenu";
import { Badge } from "@/components/ui/badge";

export type HeaderProps = {
  userId: string;
  name: string | null;
  role: string;
};

/** The page's top row: the portal's name, the clock's time zone, the version and the account (screens spec, Header). */
export function Header({ userId, name, role }: HeaderProps) {
  let version = "Local build";
  const deployedCommit = import.meta.env.VITE_APP_VERSION;
  if (deployedCommit !== undefined) {
    version = `Version ${deployedCommit}`;
  }

  return (
    <header className="flex items-center justify-between gap-4 border-b px-6 py-3">
      <div className="flex items-center gap-2">
        <Waypoints className="size-5" aria-hidden="true" />
        <span className="font-semibold">Order Relay</span>
        <Badge variant="outline">Ops</Badge>
      </div>
      <div className="text-muted-foreground flex items-center gap-4 text-sm">
        <span className="hidden md:inline">Malaysia time (UTC+8)</span>
        <span className="hidden md:inline">{version}</span>
        <AccountMenu userId={userId} name={name} role={role} />
      </div>
    </header>
  );
}
