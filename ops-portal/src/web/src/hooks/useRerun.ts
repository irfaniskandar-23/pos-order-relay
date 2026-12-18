import { useEffect, useEffectEvent, useState } from "react";
import { toast } from "sonner";
import { api } from "@/api/client";
import type { components } from "@/api/schema";
import type { RerunDialogProps, RerunReason } from "@/components/RerunDialog";
import { useApi, type ApiCall } from "@/hooks/useApi";
import type { Filters } from "@/hooks/useFilters";
import { ordersQueryOf } from "@/hooks/useOrders";
import { useSlowLoad } from "@/hooks/useSlowLoad";
import { detailOf, traceIdOf } from "@/lib/problems";

type OrderKeyDto = components["schemas"]["OrderKeyDto"];
type RerunSelectionDto = components["schemas"]["RerunSelectionDto"];
type RerunReportDto = components["schemas"]["RerunReportDto"];

/** One order from the panel, with its reason, or every order of the filter's one cause (PRD RUN-1, RUN-2). */
export type RerunAsk =
  | { kind: "one"; order: OrderKeyDto; reason: RerunReason | null }
  | { kind: "cause" };

function toastTheReport(report: RerunReportDto, isCause: boolean) {
  if (isCause) {
    const counts = `${report.queued} queued, ${report.skipped} skipped`;
    if (report.queued === 0) {
      toast.info(counts);
      return;
    }
    toast.success(counts, {
      description: "They reach the POS in a few seconds.",
    });
    return;
  }
  const one = report.results[0];
  if (one === undefined) {
    return;
  }
  if (one.outcome === "QUEUED") {
    toast.success(`Queued as re-run ${one.rerunNumber}`, {
      description: "It reaches the POS in a few seconds.",
    });
    return;
  }
  toast.info("Not re-run", { description: one.reason });
}

/** A re-run from asking to the result; each call is sent once, when a button sets it (ADR-0028 §4). */
export function useRerun(filters: Filters, onDone: () => void) {
  const [ask, setAsk] = useState<RerunAsk>();
  const [selectionCall, setSelectionCall] =
    useState<ApiCall<RerunSelectionDto>>();
  const [rerunCall, setRerunCall] = useState<ApiCall<RerunReportDto>>();
  const selection = useApi(selectionCall);
  const report = useApi(rerunCall);
  const slow = useSlowLoad(report.loading);
  const answer = report.data;

  const tellTheResult = useEffectEvent(function tellTheResult(
    sent: RerunReportDto,
  ) {
    toastTheReport(sent, ask?.kind === "cause");
    onDone();
  });

  useEffect(
    function whenTheAnswerComes() {
      if (answer === undefined) {
        return;
      }
      tellTheResult(answer);
    },
    [answer],
  );

  function openOne(order: OrderKeyDto, reason: RerunReason | null) {
    setAsk({ kind: "one", order, reason });
    setSelectionCall(undefined);
    setRerunCall(undefined);
  }

  function openCause() {
    const query = ordersQueryOf(filters);
    function readSelection(signal: AbortSignal) {
      return api.GET("/api/orders/rerun-selection", {
        params: { query },
        signal,
      });
    }
    setAsk({ kind: "cause" });
    setSelectionCall(() => readSelection);
    setRerunCall(undefined);
  }

  function confirm() {
    let orders: OrderKeyDto[] = [];
    if (ask?.kind === "one") {
      orders = [ask.order];
    }
    if (ask?.kind === "cause" && selection.data !== undefined) {
      orders = selection.data.orders;
    }
    function sendRerun(signal: AbortSignal) {
      return api.POST("/api/orders/rerun", { body: { orders }, signal });
    }
    setRerunCall(() => sendRerun);
  }

  function close() {
    const wasSent = rerunCall !== undefined;
    setAsk(undefined);
    setSelectionCall(undefined);
    setRerunCall(undefined);
    if (wasSent) {
      onDone();
    }
  }

  let count = 0;
  let reason: RerunReason | null = null;
  if (ask?.kind === "one") {
    count = 1;
    reason = ask.reason;
  }
  if (ask?.kind === "cause" && selection.data !== undefined) {
    count = selection.data.count;
    reason = selection.data.cause;
  }
  let refusal: string | undefined = undefined;
  if (selection.status === 400) {
    refusal = detailOf(selection.problem);
  }
  const answered = answer !== undefined;
  const sent = rerunCall !== undefined;
  const failed = sent && !report.loading && !answered;
  const sendingOrClosing = report.loading || answered;

  const dialog: RerunDialogProps = {
    open: ask !== undefined && !answered,
    isCause: ask?.kind === "cause",
    loadingSelection: selection.loading,
    count,
    reason,
    refusal,
    sending: sendingOrClosing,
    slow,
    failed,
    traceId: traceIdOf(report.problem),
    onConfirm: confirm,
    onClose: close,
  };

  return { dialog, openOne, openCause };
}
