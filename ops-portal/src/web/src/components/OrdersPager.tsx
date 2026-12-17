import { ChevronLeft, ChevronRight } from "lucide-react";
import { Button } from "@/components/ui/button";

export type OrdersPagerProps = {
  page: number;
  totalPages: number;
  totalCount: number;
  onPage: (page: number) => void;
};

/** "Page 2 of 4" and the buttons either side; hidden when everything fits on one page. */
export function OrdersPager({
  page,
  totalPages,
  totalCount,
  onPage,
}: OrdersPagerProps) {
  if (totalPages <= 1) {
    return null;
  }
  const isFirst = page <= 1;
  const isLast = page >= totalPages;

  return (
    <nav
      aria-label="Pages"
      className="flex items-center justify-between gap-4 border-t px-4 py-3 text-sm"
    >
      <span className="text-muted-foreground">
        Page {page} of {totalPages}, {totalCount.toLocaleString("en-MY")} orders
      </span>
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
    </nav>
  );
}
