import type { ReactNode } from "react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";

export type StoreNeedingAttention = {
  storeId: string;
  name: string;
  count: number;
};

export type ChipMerchant = {
  merchantId: number;
  stores: { storeId: string }[];
};

export type StoreChipsProps = {
  stores: StoreNeedingAttention[];
  merchants: ChipMerchant[];
  onPick: (merchant: string, store: string) => void;
};

function merchantOf(merchants: ChipMerchant[], storeId: string) {
  for (const merchant of merchants) {
    const hasStore = merchant.stores.some((store) => store.storeId === storeId);
    if (hasStore) {
      return String(merchant.merchantId);
    }
  }
  return undefined;
}

/** Stores needing attention; picking one shows its stopped orders (screens spec, Cards). */
export function StoreChips({ stores, merchants, onPick }: StoreChipsProps) {
  if (stores.length === 0) {
    return null;
  }

  const chips: ReactNode[] = [];
  for (const store of stores) {
    const merchant = merchantOf(merchants, store.storeId);
    let pick: (() => void) | undefined = undefined;
    if (merchant !== undefined) {
      pick = () => onPick(merchant, store.storeId);
    }
    chips.push(
      <Button
        key={store.storeId}
        variant="outline"
        size="sm"
        disabled={pick === undefined}
        onClick={pick}
      >
        {store.name}
        <Badge variant="stopped">{store.count}</Badge>
      </Button>,
    );
  }

  return (
    <div className="flex flex-wrap items-center gap-2 text-sm">
      <span className="text-muted-foreground">
        Stores with the most orders needing attention
      </span>
      {chips}
    </div>
  );
}
