import { Avatar, AvatarFallback } from "@/components/ui/avatar";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  DropdownMenu,
  DropdownMenuContent,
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

function roleMeaning(role: string) {
  if (role === "Admin") {
    return "Admin: sees personal data in full";
  }
  return "Reviewer: read only, personal data hidden";
}

/** The account button and its menu (screens spec, Header). */
export function AccountMenu({ userId, name, role }: AccountMenuProps) {
  let label = userId;
  if (name !== null) {
    label = name;
  }
  const initials = initialsOf(label);

  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button variant="ghost" className="h-9 gap-2 px-2">
          <Avatar className="size-7">
            <AvatarFallback>{initials}</AvatarFallback>
          </Avatar>
          <span className="hidden sm:inline">{label}</span>
          <Badge variant="secondary">{role}</Badge>
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" className="w-72">
        <DropdownMenuLabel className="flex flex-col gap-1">
          <span className="truncate">{label}</span>
          <span className="text-muted-foreground font-normal">
            {roleMeaning(role)}
          </span>
        </DropdownMenuLabel>
        <DropdownMenuSeparator />
        <DropdownMenuItem asChild>
          <a href={signOutAddress}>Sign out</a>
        </DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
