import type { ReactNode } from "react";
import { Header } from "@/components/Header";
import {
  MerchantPicker,
  type PickerMerchant,
} from "@/components/MerchantPicker";
import { PageTitle } from "@/components/PageTitle";
import { StatusStrip } from "@/components/StatusStrip";
import { useFilters } from "@/hooks/useFilters";
import { useMerchants } from "@/hooks/useMerchants";
import { useSystemStatus } from "@/hooks/useSystemStatus";

export type OrdersScreenProps = {
  userId: string;
  name: string | null;
  role: string;
};

/** The orders page. Its cards, table and order panel come in the next steps. */
export function OrdersScreen({ userId, name, role }: OrdersScreenProps) {
  const status = useSystemStatus();
  const merchants = useMerchants();
  const { filters, pickMerchant } = useFilters();

  let merchantList: PickerMerchant[] = [];
  if (merchants.data !== undefined) {
    merchantList = merchants.data.merchants;
  }
  let countedAt: string | undefined = undefined;
  if (status.data !== undefined) {
    countedAt = status.data.countedAt;
  }

  let strip: ReactNode = null;
  if (status.data !== undefined) {
    strip = (
      <StatusStrip
        countedAt={status.data.countedAt}
        lastOrderReceivedAt={status.data.lastOrderReceivedAt}
        lastOrderProcessedAt={status.data.lastOrderProcessedAt}
        storesWithPosDown={status.data.storesWithPosDown}
        onRefresh={status.refresh}
      />
    );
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
            merchants={merchantList}
            selected={filters.merchant}
            onPick={pickMerchant}
          />
        </div>
      </main>
    </div>
  );
}
