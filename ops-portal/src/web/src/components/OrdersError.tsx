import type { ReactNode } from "react";
import { ServerCrash, Unplug } from "lucide-react";
import { CopyButton } from "@/components/CopyButton";
import { Button } from "@/components/ui/button";

export type OrdersErrorProps = {
  timedOut: boolean;
  traceId: string | undefined;
  onTryAgain: () => void;
};

/** The orders didn't load: a timeout, or a server error with its reference (screens spec, Errors). */
export function OrdersError({
  timedOut,
  traceId,
  onTryAgain,
}: OrdersErrorProps) {
  let icon: ReactNode = <ServerCrash className="size-10" aria-hidden="true" />;
  let title = "Something went wrong on our side";
  let text =
    "The orders couldn't be loaded. Try again. If it keeps happening, send engineering the reference below.";
  let reference: ReactNode = null;
  if (traceId !== undefined) {
    reference = (
      <div className="flex items-center gap-2 text-sm">
        <span className="text-muted-foreground">Reference</span>
        <span className="bg-muted tabular-nums rounded px-2 py-1">
          {traceId}
        </span>
        <CopyButton label="Copy" text={traceId} />
      </div>
    );
  }
  if (timedOut) {
    icon = <Unplug className="size-10" aria-hidden="true" />;
    title = "We couldn't load the orders";
    text =
      "The system didn't answer within 2 minutes. Check your internet connection, then try again. If it keeps happening, tell engineering.";
    reference = null;
  }

  return (
    <div
      role="alert"
      className="bg-card flex flex-col items-start gap-3 rounded-xl border p-8"
    >
      <span className="text-muted-foreground">{icon}</span>
      <h2 className="font-semibold">{title}</h2>
      <p className="text-muted-foreground max-w-prose text-sm">{text}</p>
      {reference}
      <Button onClick={onTryAgain}>Try again</Button>
    </div>
  );
}
