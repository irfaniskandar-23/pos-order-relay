import { Moon, Sun } from "lucide-react";
import { Button } from "@/components/ui/button";

export type ModeButtonProps = {
  showing: string | undefined;
  onPick: (mode: string) => void;
};

/** The moon button: one click switches between light and dark (dark mode spec, decision 1). */
export function ModeButton({ showing, onPick }: ModeButtonProps) {
  let nextMode = "dark";
  let label = "Switch to dark mode";
  let icon = <Moon aria-hidden="true" />;
  if (showing === "dark") {
    nextMode = "light";
    label = "Switch to light mode";
    icon = <Sun aria-hidden="true" />;
  }

  return (
    <Button
      variant="outline"
      size="icon-lg"
      className="rounded-full"
      aria-label={label}
      onClick={() => onPick(nextMode)}
    >
      {icon}
    </Button>
  );
}
