import { periodTitle, type Period } from "@/lib/period";

export type PageTitleProps = {
  period: Period;
  date: string | undefined;
  countedAt: string | undefined;
};

/** "Orders" and the period's name, such as "Today, Sunday 14 December 2026" (screens spec). */
export function PageTitle({ period, date, countedAt }: PageTitleProps) {
  return (
    <div className="flex flex-col gap-1">
      <div className="flex flex-wrap items-baseline gap-x-3">
        <h1 className="text-2xl font-semibold">Orders</h1>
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
