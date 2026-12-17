import { RotateCcw } from "lucide-react";
import { Button } from "@/components/ui/button";

export type RerunAllBarProps = {
  count: number;
  onRerun: () => void;
};

/** Shown to admins when the filter is one re-runnable status and one reason (PRD RUN-2). */
export function RerunAllBar({ count, onRerun }: RerunAllBarProps) {
  return (
    <div className="flex items-center justify-between gap-4 rounded-md border px-4 py-3 text-sm">
      <span>
        These orders all have the same reason. This re-runs every one of them,
        on every page.
      </span>
      <Button variant="outline" onClick={onRerun}>
        <RotateCcw />
        Re-run all {count} matching
      </Button>
    </div>
  );
}
