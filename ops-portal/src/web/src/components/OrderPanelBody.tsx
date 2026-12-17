import { useId, useState, type ReactNode } from "react";
import { Detail } from "@/components/Detail";
import { OrderAction } from "@/components/OrderAction";
import { OrderData } from "@/components/OrderData";
import type { PanelOrder, PanelRerun } from "@/components/OrderPanel";
import { OrderSummary } from "@/components/OrderSummary";
import { OrderTimeline } from "@/components/OrderTimeline";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { platformName } from "@/lib/platforms";
import { formatTime } from "@/lib/time";

const empty = "—";

function rerunLine(rerun: PanelRerun, now: string) {
  const at = formatTime(rerun.at, now);
  if (rerun.outcome === "QUEUED") {
    return `${at}: re-run ${rerun.rerunNumber} by an admin`;
  }
  if (rerun.outcome === "SKIPPED") {
    return `${at}: an admin asked for a re-run, not done: ${rerun.reason}`;
  }
  return `${at}: an admin's re-run didn't reach the order plane`;
}

function merchantWords(order: PanelOrder) {
  if (order.merchant === null) {
    return empty;
  }
  if (order.merchant.name === null) {
    return `${order.merchant.merchantId}`;
  }
  return `${order.merchant.merchantId} – ${order.merchant.name}`;
}

function storeDetail(order: PanelOrder) {
  if (order.store.name !== null) {
    return <Detail label="Store">{order.store.name}</Detail>;
  }
  const label = `${platformName(order.platform)} store ID`;
  return (
    <Detail label={label}>
      <span className="tabular-nums">{order.store.platformStoreId}</span>
    </Detail>
  );
}

export type OrderPanelBodyProps = {
  order: PanelOrder;
  now: string;
  onRerun: ((order: PanelOrder) => void) | undefined;
};

/** The open order: its status, what to do, its journey and data, then its details (screens spec, Order panel). */
export function OrderPanelBody({ order, now, onRerun }: OrderPanelBodyProps) {
  const [tab, setTab] = useState("timeline");
  const [version, setVersion] = useState<number | undefined>(undefined);
  const detailsId = useId();

  function viewVersion(picked: number) {
    setVersion(picked);
    setTab("data");
  }

  let shortNumber = order.platformOrderId;
  if (order.shortNumber !== null) {
    shortNumber = order.shortNumber;
  }
  let posOrder = empty;
  if (order.posOrderId !== null) {
    posOrder = `${order.posOrderId}`;
  }

  let rerunDetail: ReactNode = null;
  if (order.reruns.length > 0) {
    rerunDetail = (
      <Detail label="Re-runs">
        {order.reruns.map((rerun) => (
          <span key={rerun.at} className="block">
            {rerunLine(rerun, now)}
          </span>
        ))}
      </Detail>
    );
  }

  return (
    <div className="flex flex-col gap-5 overflow-y-auto px-4 pb-6">
      <span className="sr-only">Order {shortNumber}</span>
      <OrderSummary order={order} />
      <OrderAction order={order} onRerun={onRerun} />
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
      <section
        aria-labelledby={detailsId}
        className="flex flex-col gap-2.5 border-t pt-4"
      >
        <h3 id={detailsId} className="font-semibold">
          Details
        </h3>
        <dl className="flex flex-col gap-2">
          <Detail label="Merchant">{merchantWords(order)}</Detail>
          {storeDetail(order)}
          <Detail label="POS order number">
            <span className="tabular-nums">{posOrder}</span>
          </Detail>
          {rerunDetail}
        </dl>
      </section>
    </div>
  );
}
