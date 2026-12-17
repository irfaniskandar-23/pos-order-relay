import { CircleExclamationPoint, RotateCcw } from "lucide-react";
import type { ReactNode } from "react";
import type { PanelOrder } from "@/components/OrderPanel";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { whoFixesWord } from "@/lib/catalogWords";
import { hasText, isNumber, latestResult } from "@/lib/journey";

const stoppedStatuses = ["FAILED", "REJECTED", "REQUIRE_SETUP"];

function needsAction(order: PanelOrder) {
  if (order.isStuck || stoppedStatuses.includes(order.status)) {
    return true;
  }
  const mustFixFirst =
    order.reason !== null && order.reason.rerun === "fixFirst";
  return order.status === "RETRY_SCHEDULED" && mustFixFirst;
}

/** Admins re-run FAILED or REJECTED orders; never a Stuck one (PRD RUN-1, RUN-4). */
function canRerun(order: PanelOrder) {
  if (order.isStuck) {
    return false;
  }
  return order.status === "FAILED" || order.status === "REJECTED";
}

function actionWords(order: PanelOrder) {
  if (order.isStuck || order.reason === null) {
    return {
      explanation: "The order stopped moving. Its next step is overdue.",
      action: "Escalate to engineering.",
      team: "Engineering",
    };
  }
  return {
    explanation: order.reason.explanation,
    action: order.reason.action,
    team: whoFixesWord(order.reason.whoFixes),
  };
}

function errorDetail(order: PanelOrder) {
  const result = latestResult(order.timeline);
  if (result === undefined || !hasText(result.rawError)) {
    return null;
  }
  let label = "Detail";
  if (isNumber(result.httpStatus)) {
    label = "Message from the POS";
  }
  return (
    <div className="border-status-stopped-border bg-card flex flex-col gap-0.5 rounded-lg border px-2.5 py-2">
      <span className="text-muted-foreground text-xs">{label}</span>
      <span className="font-medium break-words">{result.rawError}</span>
    </div>
  );
}

export type OrderActionProps = {
  order: PanelOrder;
  onRerun: ((order: PanelOrder) => void) | undefined;
};

/** What happened, what to do and who does it, only when a person must act (screens spec, Order panel). */
export function OrderAction({ order, onRerun }: OrderActionProps) {
  if (!needsAction(order)) {
    return null;
  }
  const words = actionWords(order);

  let rerunButton: ReactNode = null;
  if (onRerun !== undefined && canRerun(order)) {
    let variant: "default" | "outline" = "outline";
    if (order.reason !== null && order.reason.rerun === "rerunNow") {
      variant = "default";
    }
    rerunButton = (
      <Button variant={variant} onClick={() => onRerun(order)}>
        <RotateCcw data-icon="inline-start" />
        Re-run order
      </Button>
    );
  }

  return (
    <Alert variant="stopped" className="gap-y-2 p-4">
      <CircleExclamationPoint />
      <AlertTitle>{words.explanation}</AlertTitle>
      <AlertDescription className="flex flex-col gap-3">
        {errorDetail(order)}
        <div className="flex flex-col gap-0.5">
          <span className="text-muted-foreground text-xs">
            Recommended action
          </span>
          <p>{words.action}</p>
        </div>
        <div className="border-status-stopped-border flex min-h-9 items-center justify-between gap-3 border-t pt-3">
          <p>
            <span className="text-muted-foreground">Responsible team </span>
            <span className="font-medium">{words.team}</span>
          </p>
          {rerunButton}
        </div>
      </AlertDescription>
    </Alert>
  );
}
