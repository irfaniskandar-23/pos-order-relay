import { useId, type ReactNode } from "react";
import { ChevronLeft, ChevronRight } from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  Select,
  SelectContent,
  SelectGroup,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { defaultPageSize, pageSizes } from "@/lib/pageSizes";

export type OrdersPagerProps = {
  page: number;
  totalPages: number;
  totalCount: number;
  pageSize: number;
  onPage: (page: number) => void;
  onPageSize: (pageSize: number) => void;
};

/** "Page 2 of 4", rows per page and the buttons; hidden at 10 orders or fewer (screens spec, Table). */
export function OrdersPager({
  page,
  totalPages,
  totalCount,
  pageSize,
  onPage,
  onPageSize,
}: OrdersPagerProps) {
  const rowsLabelId = useId();
  if (totalCount <= defaultPageSize) {
    return null;
  }
  const isFirst = page <= 1;
  const isLast = page >= totalPages;

  const choices: ReactNode[] = [];
  for (const size of pageSizes) {
    choices.push(
      <SelectItem key={size} value={String(size)}>
        {size}
      </SelectItem>,
    );
  }

  return (
    <nav
      aria-label="Pages"
      className="flex flex-wrap items-center justify-between gap-4 border-t px-4 py-3 text-sm"
    >
      <span className="text-muted-foreground">
        Page {page} of {totalPages}, {totalCount.toLocaleString("en-MY")} orders
      </span>
      <div className="flex flex-wrap items-center gap-6">
        <div className="flex items-center gap-2">
          <span id={rowsLabelId} className="font-medium">
            Rows per page
          </span>
          <Select
            value={String(pageSize)}
            onValueChange={(value) => onPageSize(Number(value))}
          >
            <SelectTrigger
              size="sm"
              aria-labelledby={rowsLabelId}
              className="w-[70px]"
            >
              <SelectValue />
            </SelectTrigger>
            <SelectContent position="popper" side="top">
              <SelectGroup>{choices}</SelectGroup>
            </SelectContent>
          </Select>
        </div>
        <div className="flex gap-2">
          <Button
            variant="outline"
            size="sm"
            disabled={isFirst}
            onClick={() => onPage(page - 1)}
          >
            <ChevronLeft aria-hidden="true" />
            Previous
          </Button>
          <Button
            variant="outline"
            size="sm"
            disabled={isLast}
            onClick={() => onPage(page + 1)}
          >
            Next
            <ChevronRight aria-hidden="true" />
          </Button>
        </div>
      </div>
    </nav>
  );
}
