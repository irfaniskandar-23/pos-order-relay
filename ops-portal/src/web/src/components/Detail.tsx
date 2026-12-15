import type { ReactNode } from "react";

export type DetailProps = {
  label: string;
  children: ReactNode;
};

/** One label and value in the order panel's details. */
export function Detail({ label, children }: DetailProps) {
  return (
    <div className="grid grid-cols-[9rem_1fr] gap-2 text-sm">
      <dt className="text-muted-foreground">{label}</dt>
      <dd>{children}</dd>
    </div>
  );
}
