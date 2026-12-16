import type { ReactNode } from "react";
import {
  Table,
  TableBody,
  TableCaption,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";
import { Skeleton } from "@/components/ui/skeleton";
import { platformName } from "@/lib/platforms";
import { statusWord, toneDot, toneText } from "@/lib/statuses";
import { formatTime } from "@/lib/time";
import { cn } from "@/lib/utils";

export type OrderRow = {
  platform: string;
  platformOrderId: string;
  shortNumber: string | null;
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
  countedAt: string;
  openOrder: string | undefined;
  onOpen: (platform: string, platformOrderId: string) => void;
};

/** One page of orders, newest first. A row opens its panel; the order no. is its button for the keyboard (screens spec, Table). */
export function OrdersTable({
  rows,
  loading,
  countedAt,
  openOrder,
  onOpen,
}: OrdersTableProps) {
  const lines: ReactNode[] = [];
  for (const row of rows) {
    const key = `${row.platform}/${row.platformOrderId}`;
    const word = statusWord(row.status, row.isStuck);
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
    let rowState: string | undefined = undefined;
    if (key === openOrder) {
      rowState = "selected";
    }

    lines.push(
      <TableRow
        key={key}
        data-state={rowState}
        className="cursor-pointer"
        onClick={() => onOpen(row.platform, row.platformOrderId)}
      >
        <TableCell>
          <span
            className={cn(
              "flex items-center gap-2 font-medium",
              toneText[word.tone],
            )}
          >
            <span className={cn("size-2 rounded-full", toneDot[word.tone])} />
            {word.word}
          </span>
        </TableCell>
        <TableCell>{platformName(row.platform)}</TableCell>
        <TableCell>
          <button
            type="button"
            className="font-semibold hover:underline focus-visible:underline"
          >
            {shortNumber}
          </button>
        </TableCell>
        <TableCell className="font-mono text-xs">
          {row.platformOrderId}
        </TableCell>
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
          <TableCell colSpan={7}>
            <Skeleton className="h-5 w-full" />
          </TableCell>
        </TableRow>,
      );
    }
  }

  return (
    <Table aria-busy={loading}>
      <TableCaption
        className="mt-0 mb-2 text-left"
        style={{ captionSide: "top" }}
      >
        Newest first. Select an order to view its details.
      </TableCaption>
      <TableHeader>
        <TableRow>
          <TableHead>Status</TableHead>
          <TableHead>Platform</TableHead>
          <TableHead>Order no.</TableHead>
          <TableHead>Platform order ID</TableHead>
          <TableHead>Store</TableHead>
          <TableHead>Received at</TableHead>
          <TableHead>Reason</TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>{lines}</TableBody>
    </Table>
  );
}
