import { formatAgo, formatTime } from "@/lib/time";

export type LastOrderProps = {
  label: string;
  at: string | null;
  countedAt: string;
};

/** One "Last order …" value: its time and how long before the count it was. */
export function LastOrder({ label, at, countedAt }: LastOrderProps) {
  if (at === null) {
    return (
      <span>
        {label}: <span className="text-foreground">none yet</span>
      </span>
    );
  }
  return (
    <span>
      {label}:{" "}
      <span className="text-foreground">{formatTime(at, countedAt)}</span>,{" "}
      {formatAgo(at, countedAt)}
    </span>
  );
}
