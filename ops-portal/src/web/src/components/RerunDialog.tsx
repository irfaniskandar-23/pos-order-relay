import type { ReactNode } from "react";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Skeleton } from "@/components/ui/skeleton";

export type RerunReason = {
  title: string;
  rerun: string;
  action: string;
};

export type RerunResult = {
  outcome: string;
  rerunNumber: number | null;
  reason: string | null;
};

export type RerunDialogProps = {
  open: boolean;
  isCause: boolean;
  loadingSelection: boolean;
  count: number;
  reason: RerunReason | null;
  refusal: string | undefined;
  sending: boolean;
  queued: number | undefined;
  skipped: number | undefined;
  results: RerunResult[];
  failed: boolean;
  traceId: string | undefined;
  onConfirm: () => void;
  onClose: () => void;
};

function adviceFor(reason: RerunReason | null, isCause: boolean) {
  let goesAgain = "The order goes to the POS once more.";
  if (isCause) {
    goesAgain = "Each order goes to the POS once more.";
  }
  if (reason === null) {
    return goesAgain;
  }
  if (reason.rerun === "fixFirst") {
    return `A re-run repeats this failure until the cause is fixed. ${reason.action}`;
  }
  if (reason.rerun === "escalate") {
    return "A re-run is unlikely to help. Engineering should look at this first.";
  }
  return `A re-run should help. ${goesAgain}`;
}

function oneResultWords(result: RerunResult) {
  if (result.outcome === "QUEUED") {
    return `Queued as re-run ${result.rerunNumber}. It reaches the POS in a few seconds.`;
  }
  return `Not re-run: ${result.reason}`;
}

/** Confirms a re-run, then says what it did (PRD RUN-1, RUN-2; M4 design, The page). */
export function RerunDialog({
  open,
  isCause,
  loadingSelection,
  count,
  reason,
  refusal,
  sending,
  queued,
  skipped,
  results,
  failed,
  traceId,
  onConfirm,
  onClose,
}: RerunDialogProps) {
  let title = "Re-run this order?";
  let confirmWord = "Re-run";
  if (isCause) {
    title = `Re-run all ${count} matching orders?`;
    confirmWord = `Re-run ${count} orders`;
  }

  let body: ReactNode = (
    <div className="flex flex-col gap-2 text-sm">
      {reason !== null && <p className="font-medium">{reason.title}</p>}
      <p>{adviceFor(reason, isCause)}</p>
    </div>
  );
  let canConfirm = true;
  let closeWord = "Cancel";

  if (loadingSelection) {
    body = <Skeleton className="h-16 w-full" />;
    canConfirm = false;
  }
  if (refusal !== undefined) {
    title = "These orders can't be re-run together";
    body = <p className="text-sm">{refusal}</p>;
    canConfirm = false;
  }
  if (isCause && !loadingSelection && refusal === undefined && count === 0) {
    title = "No orders to re-run";
    body = (
      <p className="text-sm">
        None of these orders can be re-run any more. Refresh the page.
      </p>
    );
    canConfirm = false;
  }
  if (sending) {
    body = <Skeleton className="h-16 w-full" />;
    canConfirm = false;
  }
  if (queued !== undefined && skipped !== undefined) {
    title = "Re-run sent";
    let summary = `${queued} queued, ${skipped} skipped.`;
    const one = results[0];
    if (!isCause && one !== undefined) {
      summary = oneResultWords(one);
    }
    body = <p className="text-sm">{summary}</p>;
    canConfirm = false;
    closeWord = "Close";
  }
  if (failed) {
    title = "The re-run didn't reach the order plane";
    body = (
      <div className="flex flex-col gap-2 text-sm">
        <p>Check the orders before trying again: some may have been queued.</p>
        {traceId !== undefined && (
          <p className="text-muted-foreground font-mono text-xs">
            Reference {traceId}
          </p>
        )}
      </div>
    );
    canConfirm = false;
    closeWord = "Close";
  }

  function changeOpen(isOpen: boolean) {
    if (!isOpen) {
      onClose();
    }
  }

  return (
    <Dialog open={open} onOpenChange={changeOpen}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{title}</DialogTitle>
          <DialogDescription className="sr-only">
            A re-run sends each order to the POS once more.
          </DialogDescription>
        </DialogHeader>
        {body}
        <DialogFooter>
          <Button variant="outline" onClick={onClose}>
            {closeWord}
          </Button>
          {canConfirm && <Button onClick={onConfirm}>{confirmWord}</Button>}
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
