import type { ReactNode } from "react";
import { OrderPanelBody } from "@/components/OrderPanelBody";
import type { TimelineEvent } from "@/components/OrderTimeline";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
} from "@/components/ui/sheet";
import { Skeleton } from "@/components/ui/skeleton";
import { platformName } from "@/lib/platforms";
import { statusWord } from "@/lib/statuses";

export type PanelOrder = {
  platform: string;
  platformOrderId: string;
  shortNumber: string | null;
  receivedAt: string;
  merchant: { merchantId: number; name: string | null } | null;
  store: { name: string | null; platformStoreId: string };
  status: string;
  isStuck: boolean;
  nextTryAt: string | null;
  posOrderId: number | null;
  tryCount: number;
  syncedVersion: number | null;
  reason: {
    title: string;
    explanation: string;
    whoFixes: string;
    rerun: string;
    action: string;
  } | null;
  isMasked: boolean;
  timeline: TimelineEvent[];
  reruns: PanelRerun[];
};

/** One re-run from the audit log; who did it is never shown (M4 design, The portal). */
export type PanelRerun = {
  at: string;
  outcome: string;
  rerunNumber: number | null;
  reason: string | null;
};

export type OrderPanelProps = {
  open: boolean;
  loading: boolean;
  order: PanelOrder | undefined;
  notFound: boolean;
  now: string | undefined;
  onRerun: ((order: PanelOrder) => void) | undefined;
  onClose: () => void;
  onTryAgain: () => void;
};

/** One order's story, over the right of the page; Escape or Back closes it (screens spec, Order panel). */
export function OrderPanel({
  open,
  loading,
  order,
  notFound,
  now,
  onRerun,
  onClose,
  onTryAgain,
}: OrderPanelProps) {
  let title: ReactNode = "Order";
  let description = "";
  let badge: ReactNode = null;
  let body: ReactNode = (
    <div className="flex flex-col gap-3 px-4">
      <Skeleton className="h-16 w-full" />
      <Skeleton className="h-40 w-full" />
    </div>
  );

  if (!loading && notFound) {
    title = "Order not found";
    description =
      "This order isn't in the relay. Check the link, or close the panel and search again.";
    body = null;
  }
  if (!loading && !notFound && order === undefined) {
    title = "We couldn't load this order";
    description = "Check your internet connection, then try again.";
    body = (
      <div className="px-4">
        <Button onClick={onTryAgain}>Try again</Button>
      </div>
    );
  }
  if (!loading && order !== undefined) {
    const word = statusWord(order.status, order.isStuck);
    let shortNumber = order.platformOrderId;
    if (order.shortNumber !== null) {
      shortNumber = order.shortNumber;
    }
    let bodyNow = order.receivedAt;
    if (now !== undefined) {
      bodyNow = now;
    }
    title = (
      <>
        {platformName(order.platform)}{" "}
        <span className="tabular-nums">{shortNumber}</span>
      </>
    );
    description = `Platform order ID ${order.platformOrderId}`;
    badge = <Badge variant={word.tone}>{word.word}</Badge>;
    body = (
      <OrderPanelBody
        key={`${order.platform}/${order.platformOrderId}`}
        order={order}
        now={bodyNow}
        onRerun={onRerun}
      />
    );
  }

  function changeOpen(isOpen: boolean) {
    if (!isOpen) {
      onClose();
    }
  }

  return (
    <Sheet open={open} onOpenChange={changeOpen}>
      <SheetContent
        side="right"
        className="gap-4 data-[side=right]:sm:max-w-[520px]"
      >
        <SheetHeader>
          <SheetTitle className="flex items-center gap-2">
            {title}
            {badge}
          </SheetTitle>
          <SheetDescription className="tabular-nums">
            {description}
          </SheetDescription>
        </SheetHeader>
        {body}
      </SheetContent>
    </Sheet>
  );
}
