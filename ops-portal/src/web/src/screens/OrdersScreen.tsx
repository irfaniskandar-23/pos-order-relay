import type { ReactNode } from "react";
import { useTheme } from "next-themes";
import { AccountMenu } from "@/components/AccountMenu";
import {
  FiltersBar,
  type FilterMerchant,
  type FilterReason,
} from "@/components/FiltersBar";
import { Header } from "@/components/Header";
import { ModeButton } from "@/components/ModeButton";
import {
  MerchantPicker,
  type PickerMerchant,
} from "@/components/MerchantPicker";
import { OrderCards } from "@/components/OrderCards";
import { OrderPanel } from "@/components/OrderPanel";
import { OrdersEmpty } from "@/components/OrdersEmpty";
import { OrdersError } from "@/components/OrdersError";
import { OrdersPager } from "@/components/OrdersPager";
import { OrdersTable } from "@/components/OrdersTable";
import type { PanelOrder } from "@/components/OrderPanel";
import { PageTitle } from "@/components/PageTitle";
import { RerunAllBar } from "@/components/RerunAllBar";
import { RerunDialog } from "@/components/RerunDialog";
import { StatusStrip } from "@/components/StatusStrip";
import { StoreChips, type ChipMerchant } from "@/components/StoreChips";
import { WakingUpNote } from "@/components/WakingUpNote";
import { Toaster } from "@/components/ui/sonner";
import { useOrdersPage } from "@/hooks/useOrdersPage";
import { traceIdOf } from "@/lib/problems";

export type OrdersScreenProps = {
  userId: string;
  name: string | null;
  role: string;
};

/** The orders page (screens spec, The orders page). */
export function OrdersScreen({ userId, name, role }: OrdersScreenProps) {
  const page = useOrdersPage();
  const { resolvedTheme, setTheme } = useTheme();
  const filters = page.filters.filters;

  let countedAt: string | undefined = undefined;
  if (page.status.data !== undefined) {
    countedAt = page.status.data.countedAt;
  }

  let merchants: (PickerMerchant & ChipMerchant & FilterMerchant)[] = [];
  if (page.merchants.data !== undefined) {
    merchants = page.merchants.data.merchants;
  }

  let reasons: FilterReason[] = [];
  if (page.reasons.data !== undefined) {
    reasons = page.reasons.data.reasons;
  }

  const cards = page.orders.data?.cards;
  let storesNeedingAttention: {
    storeId: string;
    name: string;
    count: number;
  }[] = [];
  if (cards !== undefined) {
    storesNeedingAttention = cards.storesNeedingAttention;
  }

  let list: ReactNode = (
    <OrdersError
      timedOut={page.orders.timedOut}
      traceId={traceIdOf(page.orders.problem)}
      onTryAgain={page.orders.refresh}
    />
  );
  if (page.orders.loading) {
    list = (
      <OrdersTable
        rows={[]}
        loading
        updating={false}
        countedAt=""
        openOrder={undefined}
        totalCount={undefined}
        search={filters.orderId}
        showMerchant={filters.merchant === undefined}
        pager={null}
        onOpen={page.filters.openOrder}
      />
    );
  }
  const orders = page.orders.data;
  if (orders !== undefined && orders.orders.items.length === 0) {
    list = (
      <OrdersEmpty
        orderId={filters.orderId}
        latestDayWithOrders={orders.latestDayWithOrders}
        onClearSearch={() => page.filters.search(undefined)}
        onShowDay={page.filters.setDate}
        onClearFilters={page.filters.clearFilters}
      />
    );
  }
  if (orders !== undefined && orders.orders.items.length > 0) {
    const listCountedAt = orders.countedAt;
    const pager = (
      <OrdersPager
        page={orders.orders.page}
        totalPages={orders.orders.totalPages}
        totalCount={orders.orders.totalCount}
        pageSize={filters.pageSize}
        onPage={(next) => page.filters.goToPage(next, listCountedAt)}
        onPageSize={(size) => page.filters.setPageSize(size, listCountedAt)}
      />
    );
    list = (
      <OrdersTable
        rows={orders.orders.items}
        loading={false}
        updating={page.orders.updating}
        countedAt={listCountedAt}
        openOrder={filters.order}
        totalCount={orders.orders.totalCount}
        search={filters.orderId}
        showMerchant={filters.merchant === undefined}
        pager={pager}
        onOpen={page.filters.openOrder}
      />
    );
  }

  const isAdmin = role === "Admin";
  const oneRerunnableStatus =
    filters.status.length === 1 &&
    (filters.status[0] === "FAILED" || filters.status[0] === "REJECTED");
  const oneCause = filters.cause.length === 1;
  let matching = 0;
  if (orders !== undefined) {
    matching = orders.orders.totalCount;
  }
  const showRerunAll =
    isAdmin && oneRerunnableStatus && oneCause && matching > 0;

  let rerunOrder: ((order: PanelOrder) => void) | undefined = undefined;
  if (isAdmin) {
    rerunOrder = function rerunOrder(order: PanelOrder) {
      const key = {
        platform: order.platform,
        platformOrderId: order.platformOrderId,
      };
      page.rerun.openOne(key, order.reason);
    };
  }

  let now = countedAt;
  if (orders !== undefined) {
    now = orders.countedAt;
  }
  const panelOpen = filters.order !== undefined;

  return (
    <div className="min-h-screen">
      <Header
        modeButton={<ModeButton showing={resolvedTheme} onPick={setTheme} />}
        account={<AccountMenu userId={userId} name={name} role={role} />}
      />
      <main className="flex flex-col gap-6 p-6">
        <StatusStrip
          values={page.status.data}
          loading={page.status.loading}
          onRefresh={page.refresh}
        />
        {page.wakingUp && <WakingUpNote />}
        <PageTitle
          period={filters.period}
          date={filters.date}
          countedAt={countedAt}
        >
          <MerchantPicker
            merchants={merchants}
            selected={filters.merchant}
            onPick={page.filters.pickMerchant}
          />
        </PageTitle>
        <OrderCards
          counts={cards}
          loading={page.orders.loading}
          status={filters.status}
          onPick={page.filters.pickCard}
        />
        <StoreChips
          stores={storesNeedingAttention}
          merchants={merchants}
          onPick={page.filters.pickStore}
        />
        <FiltersBar
          period={filters.period}
          date={filters.date}
          countedAt={countedAt}
          merchant={filters.merchant}
          merchants={merchants}
          store={filters.store}
          platform={filters.platform}
          status={filters.status}
          reasons={reasons}
          cause={filters.cause}
          orderId={filters.orderId}
          onPeriod={page.filters.setPeriod}
          onDate={page.filters.setDate}
          onPlatform={page.filters.setPlatform}
          onStore={page.filters.setStore}
          onStatus={page.filters.setStatus}
          onCause={page.filters.setCause}
          onSearch={page.filters.search}
          onClear={page.filters.clearFilters}
        />
        {showRerunAll && (
          <RerunAllBar count={matching} onRerun={page.rerun.openCause} />
        )}
        {list}
      </main>
      <OrderPanel
        open={panelOpen}
        loading={page.panel.loading}
        order={page.panel.data}
        notFound={page.panel.status === 404}
        now={now}
        onRerun={rerunOrder}
        onClose={page.filters.closeOrder}
        onTryAgain={page.panel.refresh}
      />
      <RerunDialog {...page.rerun.dialog} />
      <Toaster position="top-center" />
    </div>
  );
}
