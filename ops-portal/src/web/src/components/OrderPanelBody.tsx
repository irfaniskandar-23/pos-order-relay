import { useId, useState } from "react";
import { Detail } from "@/components/Detail";
import { MessageCircle } from "lucide-react";
import { Button } from "@/components/ui/button";
import { OrderAction } from "@/components/OrderAction";
import { OrderData } from "@/components/OrderData";
import { OrderJourney } from "@/components/OrderJourney";
import type { PanelOrder } from "@/components/OrderPanel";
import { OrderSummary } from "@/components/OrderSummary";
import { Switch } from "@/components/ui/switch";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { platformName } from "@/lib/platforms";

const empty = "—";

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
  const [tab, setTab] = useState("journey");
  const [version, setVersion] = useState<number | undefined>(undefined);
  const [showTechnical, setShowTechnical] = useState(false);
  const detailsId = useId();
  const technicalId = useId();
  const assistantParams = new URLSearchParams({
    view: "assistant",
    order: `${order.platform}/${order.platformOrderId}`,
    storeName: order.store.name ?? order.store.platformStoreId,
  });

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

  return (
    <div className="flex flex-col gap-5 overflow-y-auto px-4 pb-6">
      <span className="sr-only">Order {shortNumber}</span>
      <OrderSummary order={order} />
      <OrderAction order={order} onRerun={onRerun} />
      <Button asChild variant="outline">
        <a href={`/?${assistantParams}`}>
          <MessageCircle />
          Ask the assistant about this
        </a>
      </Button>
      <Tabs value={tab} onValueChange={setTab}>
        <div className="flex items-center justify-between gap-3">
          <TabsList>
            <TabsTrigger value="journey">Journey</TabsTrigger>
            <TabsTrigger value="data">Order data</TabsTrigger>
          </TabsList>
          <label
            htmlFor={technicalId}
            className="flex items-center gap-2 font-medium"
          >
            <Switch
              id={technicalId}
              checked={showTechnical}
              onCheckedChange={setShowTechnical}
            />
            Technical details
          </label>
        </div>
        <TabsContent value="journey" className="pt-3">
          <OrderJourney
            order={order}
            showTechnical={showTechnical}
            onViewVersion={viewVersion}
          />
        </TabsContent>
        <TabsContent value="data" className="pt-3">
          <OrderData
            events={order.timeline}
            version={version}
            syncedVersion={order.syncedVersion}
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
        </dl>
      </section>
    </div>
  );
}
