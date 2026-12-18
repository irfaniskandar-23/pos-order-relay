import type { ReactNode } from "react";
import { periodTitle, type Period } from "@/lib/period";

export type PageTitleProps = {
  period: Period;
  date: string | undefined;
  countedAt: string | undefined;
  children: ReactNode;
};

/** "Orders" with the merchant picker, the period's name on the right, and the hint (redesign spec, decision 8). */
export function PageTitle({
  period,
  date,
  countedAt,
  children,
}: PageTitleProps) {
  return (
    <div className="flex flex-col gap-2">
      <div className="flex flex-wrap items-center justify-between gap-x-6 gap-y-2">
        <div className="flex min-w-0 flex-wrap items-center gap-3">
          <h1 className="text-2xl font-semibold">Orders</h1>
          {children}
        </div>
        <p className="text-muted-foreground text-lg">
          {periodTitle(period, date, countedAt)}
        </p>
      </div>
      <p className="text-muted-foreground text-sm">
        Pick a card or a store to list those orders below.
      </p>
    </div>
  );
}
