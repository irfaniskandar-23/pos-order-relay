import { useState, type ReactNode } from "react";
import { Detail } from "@/components/Detail";
import { OrderData } from "@/components/OrderData";
import type { PanelOrder } from "@/components/OrderPanel";
import { OrderTimeline } from "@/components/OrderTimeline";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { rerunWord, whoFixesWord } from "@/lib/catalogWords";
import { statusWord, toneText } from "@/lib/statuses";
import { formatTime } from "@/lib/time";
import { cn } from "@/lib/utils";

function latestVersion(order: PanelOrder) {
  let latest = 0;
  for (const event of order.timeline) {
    if (typeof event.version === "number" && event.version > latest) {
      latest = event.version;
    }
  }
  return latest;
}

function whatToDo(order: PanelOrder) {
  if (order.isStuck) {
    return "This order stopped moving. Escalate to engineering.";
  }
  if (order.reason !== null) {
    return order.reason.action;
  }
  return undefined;
}

export type OrderPanelBodyProps = {
  order: PanelOrder;
  now: string;
};

/** The open order: what to do, its details, and its timeline and data tabs (screens spec, Order panel). */
export function OrderPanelBody({ order, now }: OrderPanelBodyProps) {
  const [tab, setTab] = useState("timeline");
  const [version, setVersion] = useState<number | undefined>(undefined);

  function viewVersion(picked: number) {
    setVersion(picked);
    setTab("data");
  }

  const word = statusWord(order.status, order.isStuck);
  let shortNumber = order.platformOrderId;
  if (order.shortNumber !== null) {
    shortNumber = order.shortNumber;
  }
  let store = `Not set up (store ID ${order.store.platformStoreId})`;
  if (order.store.name !== null) {
    store = order.store.name;
  }
  let merchant = "Not set up";
  if (order.merchant !== null) {
    merchant = `${order.merchant.merchantId}`;
    if (order.merchant.name !== null) {
      merchant = `${order.merchant.merchantId} – ${order.merchant.name}`;
    }
  }
  const action = whatToDo(order);
  const hasAction = action !== undefined;
  const reason = order.reason;
  let reasonDetails: ReactNode = null;
  if (reason !== null) {
    reasonDetails = (
      <>
        <Detail label="Reason">
          <span className="font-medium">{reason.title}</span>
          <span className="text-muted-foreground block">
            {reason.explanation}
          </span>
        </Detail>
        <Detail label="Who fixes it">{whoFixesWord(reason.whoFixes)}</Detail>
        <Detail label="Re-run">{rerunWord(reason.rerun)}</Detail>
      </>
    );
  }
  let posOrder = "Not in the POS yet";
  if (order.posOrderId !== null) {
    posOrder = String(order.posOrderId);
  }

  let versionDetail: ReactNode = null;
  const latest = latestVersion(order);
  if (latest > 1) {
    let inPos = "None yet";
    if (order.syncedVersion !== null) {
      inPos = `Version ${order.syncedVersion} of ${latest}`;
    }
    let onItsWay: ReactNode = null;
    const posIsBehind =
      order.syncedVersion === null || order.syncedVersion < latest;
    if (posIsBehind) {
      onItsWay = (
        <span className="block text-amber-700">
          Version {latest} is on its way
        </span>
      );
    }
    versionDetail = (
      <Detail label="In the POS">
        {inPos}
        {onItsWay}
      </Detail>
    );
  }

  return (
    <div className="flex flex-col gap-5 overflow-y-auto px-4 pb-6">
      {hasAction && (
        <Alert>
          <AlertTitle>What to do</AlertTitle>
          <AlertDescription>{action}</AlertDescription>
        </Alert>
      )}
      <dl className="flex flex-col gap-2">
        <Detail label="Merchant">{merchant}</Detail>
        <Detail label="Store">{store}</Detail>
        <Detail label="Received at">{formatTime(order.receivedAt, now)}</Detail>
        <Detail label="Status">
          <span className={cn("font-medium", toneText[word.tone])}>
            {word.word}
          </span>
        </Detail>
        {reasonDetails}
        <Detail label="Tries">{order.tryCount}</Detail>
        <Detail label="POS order no.">{posOrder}</Detail>
        {versionDetail}
      </dl>
      <span className="sr-only">Order {shortNumber}</span>
      <Tabs value={tab} onValueChange={setTab}>
        <TabsList>
          <TabsTrigger value="timeline">Timeline</TabsTrigger>
          <TabsTrigger value="data">Order data</TabsTrigger>
        </TabsList>
        <TabsContent value="timeline" className="pt-3">
          <OrderTimeline
            platform={order.platform}
            events={order.timeline}
            nextTryAt={order.nextTryAt}
            now={now}
            onViewVersion={viewVersion}
          />
        </TabsContent>
        <TabsContent value="data" className="pt-3">
          <OrderData
            events={order.timeline}
            version={version}
            isMasked={order.isMasked}
            now={now}
            onVersion={setVersion}
          />
        </TabsContent>
      </Tabs>
    </div>
  );
}
