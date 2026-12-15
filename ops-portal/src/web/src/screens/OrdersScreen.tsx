import type { ReactNode } from "react";
import { FiltersBar, type FilterMerchant } from "@/components/FiltersBar";
import { Header } from "@/components/Header";
import {
  MerchantPicker,
  type PickerMerchant,
} from "@/components/MerchantPicker";
import { OrderCards } from "@/components/OrderCards";
import { PageTitle } from "@/components/PageTitle";
import { StatusStrip } from "@/components/StatusStrip";
import { StoreChips, type ChipMerchant } from "@/components/StoreChips";
import { useOrdersPage } from "@/hooks/useOrdersPage";

export type OrdersScreenProps = {
  userId: string;
  name: string | null;
  role: string;
};

/** The orders page (screens spec, The orders page). */
export function OrdersScreen({ userId, name, role }: OrdersScreenProps) {
  const page = useOrdersPage();
  const filters = page.filters.filters;

  let strip: ReactNode = null;
  let countedAt: string | undefined = undefined;
  if (page.status.data !== undefined) {
    countedAt = page.status.data.countedAt;
    strip = (
      <StatusStrip
        countedAt={page.status.data.countedAt}
        lastOrderReceivedAt={page.status.data.lastOrderReceivedAt}
        lastOrderProcessedAt={page.status.data.lastOrderProcessedAt}
        storesWithPosDown={page.status.data.storesWithPosDown}
        onRefresh={page.refresh}
      />
    );
  }

  let merchants: (PickerMerchant & ChipMerchant & FilterMerchant)[] = [];
  if (page.merchants.data !== undefined) {
    merchants = page.merchants.data.merchants;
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

  return (
    <div className="min-h-screen">
      <Header userId={userId} name={name} role={role} />
      {strip}
      <main className="flex flex-col gap-6 p-6">
        <div className="flex flex-wrap items-end justify-between gap-4">
          <PageTitle
            period={filters.period}
            date={filters.date}
            countedAt={countedAt}
          />
          <MerchantPicker
            merchants={merchants}
            selected={filters.merchant}
            onPick={page.filters.pickMerchant}
          />
        </div>
        <OrderCards
          counts={cards}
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
          orderId={filters.orderId}
          onPeriod={page.filters.setPeriod}
          onDate={page.filters.setDate}
          onPlatform={page.filters.setPlatform}
          onStore={page.filters.setStore}
          onStatus={page.filters.setStatus}
          onSearch={page.filters.search}
          onClear={page.filters.clearFilters}
        />
      </main>
    </div>
  );
}
