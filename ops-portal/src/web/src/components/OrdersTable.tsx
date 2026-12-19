import { useId, type ReactNode } from "react";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";
import { Badge } from "@/components/ui/badge";
import { Skeleton } from "@/components/ui/skeleton";
import { platformName } from "@/lib/platforms";
import { statusWord } from "@/lib/statuses";
import { formatTime } from "@/lib/time";

export type OrderRow = {
  platform: string;
  platformOrderId: string;
  shortNumber: string | null;
  merchantName: string | null;
  storeName: string | null;
  platformStoreId: string;
  receivedAt: string;
  status: string;
  isStuck: boolean;
  reasonTitle: string | null;
};

export type OrdersTableProps = {
  rows: OrderRow[];
  loading: boolean;
  updating: boolean;
  countedAt: string;
  openOrder: string | undefined;
  totalCount: number | undefined;
  search: string | undefined;
  showMerchant: boolean;
  pager: ReactNode;
  onOpen: (platform: string, platformOrderId: string) => void;
};

function titleText(totalCount: number, search: string | undefined) {
  let title = `${totalCount.toLocaleString("en-MY")} orders`;
  if (totalCount === 1) {
    title = "1 order";
  }
  if (search !== undefined) {
    title = `${title} matching "${search}"`;
  }
  return title;
}

/** An order from a store that isn't set up has no merchant yet. */
function MerchantCell({ name }: { name: string | null }) {
  if (name === null) {
    return <TableCell className="text-muted-foreground">Not set up</TableCell>;
  }
  return <TableCell>{name}</TableCell>;
}

/** One page of orders in a titled panel, newest first. A row opens its panel; the order no. is its button for the keyboard (screens spec, Table). */
export function OrdersTable({
  rows,
  loading,
  updating,
  countedAt,
  openOrder,
  totalCount,
  search,
  showMerchant,
  pager,
  onOpen,
}: OrdersTableProps) {
  const titleId = useId();
  let columnCount = 7;
  let merchantHead: ReactNode = null;
  if (showMerchant) {
    columnCount = 8;
    merchantHead = <TableHead>Merchant</TableHead>;
  }
  const lines: ReactNode[] = [];
  for (const row of rows) {
    const key = `${row.platform}/${row.platformOrderId}`;
    const word = statusWord(row.status, row.isStuck);
    const StatusIcon = word.icon;
    let store = row.platformStoreId;
    if (row.storeName !== null) {
      store = row.storeName;
    }
    let shortNumber = row.platformOrderId;
    if (row.shortNumber !== null) {
      shortNumber = row.shortNumber;
    }
    let reason = "";
    if (row.reasonTitle !== null) {
      reason = row.reasonTitle;
    }
    let merchant: ReactNode = null;
    if (showMerchant) {
      merchant = <MerchantCell name={row.merchantName} />;
    }
    let rowState: string | undefined = undefined;
    if (key === openOrder) {
      rowState = "selected";
    }

    lines.push(
      <TableRow
        key={key}
        data-state={rowState}
        className="data-[state=selected]:bg-selection data-[state=selected]:hover:bg-selection cursor-pointer data-[state=selected]:[&>td:first-child]:shadow-[inset_3px_0_0_var(--primary)]"
        onClick={() => onOpen(row.platform, row.platformOrderId)}
      >
        <TableCell>
          <Badge variant={word.tone}>
            <StatusIcon data-icon="inline-start" />
            {word.word}
          </Badge>
        </TableCell>
        <TableCell>{platformName(row.platform)}</TableCell>
        <TableCell>
          <button
            type="button"
            className="tabular-nums font-semibold hover:underline focus-visible:underline"
          >
            {shortNumber}
          </button>
        </TableCell>
        <TableCell className="tabular-nums">{row.platformOrderId}</TableCell>
        {merchant}
        <TableCell>{store}</TableCell>
        <TableCell className="tabular-nums">
          {formatTime(row.receivedAt, countedAt)}
        </TableCell>
        <TableCell className="text-muted-foreground">{reason}</TableCell>
      </TableRow>,
    );
  }

  if (loading) {
    for (const line of [1, 2, 3, 4, 5]) {
      lines.push(
        <TableRow key={line}>
          <TableCell colSpan={columnCount}>
            <Skeleton className="h-5 w-full" />
          </TableCell>
        </TableRow>,
      );
    }
  }

  let heading: ReactNode = <Skeleton className="h-7 w-32" />;
  let labelledBy: string | undefined = undefined;
  if (totalCount !== undefined) {
    heading = (
      <h2 id={titleId} className="text-lg font-semibold">
        {titleText(totalCount, search)}
      </h2>
    );
    labelledBy = titleId;
  }

  return (
    <section
      aria-busy={updating}
      data-busy={updating}
      className="bg-card overflow-hidden rounded-xl border transition-opacity data-[busy=true]:opacity-60 data-[busy=true]:delay-300"
    >
      <div className="flex flex-wrap items-baseline gap-x-3 gap-y-1 px-4 py-3">
        {heading}
        <p className="text-muted-foreground text-sm">
          Newest first. Select an order to view its details.
        </p>
      </div>
      <Table
        aria-busy={loading}
        aria-labelledby={labelledBy}
        className="[&_td:first-child]:pl-4 [&_td:last-child]:pr-4 [&_th:first-child]:pl-4 [&_th:last-child]:pr-4"
      >
        <TableHeader className="bg-muted/50 [&_th]:text-muted-foreground">
          <TableRow className="hover:bg-transparent">
            <TableHead>Status</TableHead>
            <TableHead>Platform</TableHead>
            <TableHead>Order no.</TableHead>
            <TableHead>Platform order ID</TableHead>
            {merchantHead}
            <TableHead>Store</TableHead>
            <TableHead>Received at</TableHead>
            <TableHead>Reason</TableHead>
          </TableRow>
        </TableHeader>
        <TableBody>{lines}</TableBody>
      </Table>
      {pager}
    </section>
  );
}
