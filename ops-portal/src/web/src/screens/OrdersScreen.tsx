import type { ReactNode } from "react";
import { Header } from "@/components/Header";
import { StatusStrip } from "@/components/StatusStrip";
import { useSystemStatus } from "@/hooks/useSystemStatus";

export type OrdersScreenProps = {
  userId: string;
  name: string | null;
  role: string;
};

/** The orders page. Its cards, table and order panel come in the next steps. */
export function OrdersScreen({ userId, name, role }: OrdersScreenProps) {
  const status = useSystemStatus();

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
      <main className="p-6">
        <h1 className="text-2xl font-semibold">Orders</h1>
      </main>
    </div>
  );
}
