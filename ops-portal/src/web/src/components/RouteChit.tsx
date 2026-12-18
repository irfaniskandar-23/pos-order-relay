import type { ReactNode } from "react";

const tornPaper =
  "M-32 -15 H32 V11 L28 15 L24 11 L20 15 L16 11 L12 15 L8 11 L4 15 L0 11 L-4 15 L-8 11 L-12 15 L-16 11 L-20 15 L-24 11 L-28 15 L-32 11 Z";

export type RouteChitProps = {
  className: string;
  transform: string | undefined;
  children: ReactNode;
};

/** One order chit on the route: a white receipt with a torn edge, holding its status word. */
export function RouteChit({ className, transform, children }: RouteChitProps) {
  return (
    <g className={className} transform={transform}>
      <path d={tornPaper} className="fill-foreground" />
      <line
        x1="-24"
        y1="-8"
        x2="10"
        y2="-8"
        className="stroke-muted-foreground"
      />
      {children}
    </g>
  );
}
