import { ChevronDown, LogOut } from "lucide-react";
import { Avatar, AvatarFallback } from "@/components/ui/avatar";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuGroup,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";

const signOutAddress = "/.auth/logout?post_logout_redirect_uri=/";

export type AccountMenuProps = {
  userId: string;
  name: string | null;
  role: string;
};

/** Two letters from the e-mail's first part, such as "NA" for name@example.com. */
function initialsOf(label: string) {
  const localPart = label.split("@")[0];
  const words = localPart.split(/[^A-Za-z]+/).filter((word) => word.length > 0);
  if (words.length >= 2) {
    return (words[0][0] + words[1][0]).toUpperCase();
  }
  return localPart.slice(0, 2).toUpperCase();
}

/** The account button, an outlined pill that opens the menu with Sign out (redesign spec, decision 7). */
export function AccountMenu({ userId, name, role }: AccountMenuProps) {
  let label = userId;
  if (name !== null) {
    label = name;
  }
  const initials = initialsOf(label);

  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button variant="outline" className="h-9 gap-2 rounded-full pr-3 pl-1">
          <Avatar className="size-7" aria-hidden="true">
            <AvatarFallback>{initials}</AvatarFallback>
          </Avatar>
          <span className="sr-only sm:not-sr-only">{label}</span>
          <Badge variant="outline">{role}</Badge>
          <ChevronDown data-icon="inline-end" aria-hidden="true" />
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" className="w-72">
        <DropdownMenuLabel className="flex flex-col gap-1">
          <span className="break-all">{label}</span>
          <span className="text-muted-foreground font-normal">{role}</span>
        </DropdownMenuLabel>
        <DropdownMenuSeparator />
        <DropdownMenuGroup>
          <DropdownMenuItem asChild>
            <a href={signOutAddress}>
              <LogOut aria-hidden="true" />
              Sign out
            </a>
          </DropdownMenuItem>
        </DropdownMenuGroup>
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
