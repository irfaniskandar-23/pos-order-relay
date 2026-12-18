import { useState } from "react";
import { Copy } from "lucide-react";
import { Button } from "@/components/ui/button";

export type CopyButtonProps = {
  label: string;
  text: string;
  size?: "sm" | "xs";
};

/** Copies text and answers in place: "Copied", or "Couldn't copy" if the browser refuses (screens spec). */
export function CopyButton({ label, text, size = "sm" }: CopyButtonProps) {
  const [answer, setAnswer] = useState<string | undefined>(undefined);

  async function copy() {
    try {
      await navigator.clipboard.writeText(text);
      setAnswer("Copied");
    } catch {
      setAnswer("Couldn't copy");
    }
  }

  let shown = label;
  if (answer !== undefined) {
    shown = answer;
  }

  return (
    <Button
      variant="outline"
      size={size}
      onClick={() => void copy()}
      aria-live="polite"
    >
      <Copy aria-hidden="true" />
      {shown}
    </Button>
  );
}
