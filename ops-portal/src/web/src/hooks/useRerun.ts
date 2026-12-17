import { useState } from "react";
import { api } from "@/api/client";
import type { components } from "@/api/schema";
import type { RerunDialogProps, RerunReason } from "@/components/RerunDialog";
import { useApi, type ApiCall } from "@/hooks/useApi";
import type { Filters } from "@/hooks/useFilters";
import { ordersQueryOf } from "@/hooks/useOrders";
import { detailOf, traceIdOf } from "@/lib/problems";

type OrderKeyDto = components["schemas"]["OrderKeyDto"];
type RerunSelectionDto = components["schemas"]["RerunSelectionDto"];
type RerunReportDto = components["schemas"]["RerunReportDto"];

/** One order from the panel, with its reason, or every order of the filter's one cause (PRD RUN-1, RUN-2). */
export type RerunAsk =
  | { kind: "one"; order: OrderKeyDto; reason: RerunReason | null }
  | { kind: "cause" };

/** A re-run from asking to the result; each call is sent once, when a button sets it (ADR-0028 §4). */
export function useRerun(filters: Filters, onDone: () => void) {
  const [ask, setAsk] = useState<RerunAsk>();
  const [selectionCall, setSelectionCall] =
    useState<ApiCall<RerunSelectionDto>>();
  const [rerunCall, setRerunCall] = useState<ApiCall<RerunReportDto>>();
  const selection = useApi(selectionCall);
  const report = useApi(rerunCall);

  function openOne(order: OrderKeyDto, reason: RerunReason | null) {
    setAsk({ kind: "one", order, reason });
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
  const sent = rerunCall !== undefined;
  const failed = sent && !report.loading && report.data === undefined;
  let results: RerunDialogProps["results"] = [];
  if (report.data !== undefined) {
    results = report.data.results;
  }

  const dialog: RerunDialogProps = {
    open: ask !== undefined,
    isCause: ask?.kind === "cause",
    loadingSelection: selection.loading,
    count,
    reason,
    refusal,
    sending: report.loading,
    queued: report.data?.queued,
    skipped: report.data?.skipped,
    results,
    failed,
    traceId: traceIdOf(report.problem),
    onConfirm: confirm,
    onClose: close,
  };

  return { dialog, openOne, openCause };
}
