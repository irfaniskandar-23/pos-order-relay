import type { ReactNode } from "react";
import { CopyButton } from "@/components/CopyButton";
import { OrderPanelBody } from "@/components/OrderPanelBody";
import { Button } from "@/components/ui/button";
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
} from "@/components/ui/sheet";
import { Skeleton } from "@/components/ui/skeleton";
import type { PanelRerun, TimelineEvent } from "@/lib/journey";
import { platformLogo, platformName } from "@/lib/platforms";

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
    code: string;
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
  let description: ReactNode = <SheetDescription />;
  let body: ReactNode = (
    <div className="flex flex-col gap-3 px-4">
      <Skeleton className="h-16 w-full" />
      <Skeleton className="h-40 w-full" />
    </div>
  );

  if (!loading && notFound) {
    title = "Order not found";
    description = (
      <SheetDescription>
        This order isn't in the relay. Check the link, or close the panel and
        search again.
      </SheetDescription>
    );
    body = null;
  }
  if (!loading && !notFound && order === undefined) {
    title = "We couldn't load this order";
    description = (
      <SheetDescription>
        Check your internet connection, then try again.
      </SheetDescription>
    );
    body = (
      <div className="px-4">
        <Button onClick={onTryAgain}>Try again</Button>
      </div>
    );
  }
  if (!loading && order !== undefined) {
    let shortNumber = order.platformOrderId;
    if (order.shortNumber !== null) {
      shortNumber = order.shortNumber;
    }
    let bodyNow = order.receivedAt;
    if (now !== undefined) {
      bodyNow = now;
    }
    const name = platformName(order.platform);
    const logo = platformLogo(order.platform);
    let platform: ReactNode = name;
    if (logo !== undefined) {
      platform = <img src={logo} alt={name} className="h-7 w-auto" />;
    }
    title = (
      <>
        {platform}{" "}
        <span className="text-lg font-semibold tabular-nums">
          {shortNumber}
        </span>
      </>
    );
    description = (
      <div className="flex flex-col gap-0.5 pt-1.5">
        <span aria-hidden="true" className="text-muted-foreground text-xs">
          Platform order ID
        </span>
        <div className="flex items-center gap-1">
          <SheetDescription>
            <span className="sr-only">Platform order ID </span>
            <span className="text-foreground font-medium tabular-nums">
              {order.platformOrderId}
            </span>
          </SheetDescription>
          <CopyButton
            key={order.platformOrderId}
            label="Copy"
            text={order.platformOrderId}
            size="xs"
            variant="ghost"
          />
        </div>
      </div>
    );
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
          <SheetTitle className="flex items-center gap-2">{title}</SheetTitle>
          {description}
        </SheetHeader>
        {body}
      </SheetContent>
    </Sheet>
  );
}
