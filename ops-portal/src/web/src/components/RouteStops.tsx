export type RouteStopsProps = {
  animated: boolean;
};

/** The route's line and its three stops: delivery app, Order Relay and restaurant POS. */
export function RouteStops({ animated }: RouteStopsProps) {
  let pulseClass = "opacity-0";
  let tickClass = "opacity-100";
  let busyClass = "opacity-0";
  if (animated) {
    pulseClass = "route-relay-pulse";
    tickClass = "route-pos-tick";
    busyClass = "route-pos-busy";
  }

  return (
    <g>
      <line
        x1="70"
        y1="110"
        x2="410"
        y2="110"
        strokeDasharray="4 6"
        className="stroke-input"
        strokeWidth="2"
      />
      <rect
        x="57"
        y="88"
        width="26"
        height="44"
        rx="5"
        className="fill-card stroke-input"
        strokeWidth="2"
      />
      <rect
        x="61"
        y="94"
        width="18"
        height="28"
        rx="1"
        className="fill-border"
      />
      <circle
        cx="240"
        cy="110"
        r="30"
        className={`fill-none stroke-ring ${pulseClass}`}
        strokeWidth="2"
      />
      <circle
        cx="240"
        cy="110"
        r="22"
        className="fill-card stroke-input"
        strokeWidth="2"
      />
      <circle cx="232" cy="103" r="3" className="fill-foreground" />
      <circle cx="248" cy="103" r="3" className="fill-foreground" />
      <circle cx="240" cy="118" r="3" className="fill-foreground" />
      <path
        d="M232 103 L240 118 L248 103"
        className="fill-none stroke-foreground"
        strokeWidth="1.5"
      />
      <rect
        x="390"
        y="96"
        width="40"
        height="32"
        rx="3"
        className="fill-card stroke-input"
        strokeWidth="2"
      />
      <rect
        x="396"
        y="101"
        width="28"
        height="10"
        rx="1"
        className="fill-border"
      />
      <g className={tickClass}>
        <circle cx="430" cy="94" r="9" className="fill-status-synced" />
        <path
          d="M425 94 L429 98 L435 90"
          className="fill-none stroke-status-synced-foreground"
          strokeWidth="2"
        />
      </g>
      <text
        x="70"
        y="150"
        textAnchor="middle"
        className="fill-muted-foreground text-[11px]"
      >
        Delivery app
      </text>
      <text
        x="240"
        y="150"
        textAnchor="middle"
        className="fill-muted-foreground text-[11px]"
      >
        Order Relay
      </text>
      <text
        x="410"
        y="150"
        textAnchor="middle"
        className="fill-muted-foreground text-[11px]"
      >
        Restaurant POS
      </text>
      <text
        x="410"
        y="166"
        textAnchor="middle"
        className={`fill-status-retrying text-[11px] font-semibold ${busyClass}`}
      >
        POS busy
      </text>
    </g>
  );
}
