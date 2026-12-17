import { RouteChit } from "@/components/RouteChit";
import { RouteStops } from "@/components/RouteStops";

const word = "text-[10px] font-semibold";

/** Orders travelling from the delivery app, through the relay, into the POS (screens spec, Landing page). */
export function OrderRoute() {
  return (
    <div className="w-full max-w-xl">
      <p className="sr-only">
        Each order travels from the delivery app through Order Relay into the
        restaurant&apos;s POS. If the POS is busy, the relay tries again until
        the order gets through.
      </p>
      <svg
        viewBox="0 0 480 200"
        aria-hidden="true"
        className="w-full motion-reduce:hidden"
      >
        <RouteStops animated />
        <RouteChit className="route-a-move" transform={undefined}>
          <text
            y="5"
            textAnchor="middle"
            className={`fill-input ${word} route-a-received`}
          >
            Received
          </text>
          <text
            y="5"
            textAnchor="middle"
            className={`fill-status-sending-foreground ${word} route-a-sending`}
          >
            Sending
          </text>
          <text
            y="5"
            textAnchor="middle"
            className={`fill-status-synced-foreground ${word} route-a-in-pos`}
          >
            Synced
          </text>
        </RouteChit>
        <RouteChit className="route-b-move" transform={undefined}>
          <rect
            x="-35"
            y="-18"
            width="70"
            height="36"
            rx="4"
            className="fill-status-retrying stroke-status-retrying-foreground route-b-retrying"
            strokeWidth="2"
          />
          <text
            y="5"
            textAnchor="middle"
            className={`fill-input ${word} route-b-received`}
          >
            Received
          </text>
          <text
            y="5"
            textAnchor="middle"
            className={`fill-status-sending-foreground ${word} route-b-sending`}
          >
            Sending
          </text>
          <text
            y="5"
            textAnchor="middle"
            className={`fill-status-retrying-foreground ${word} route-b-retrying`}
          >
            Retrying
          </text>
          <text
            y="5"
            textAnchor="middle"
            className={`fill-status-synced-foreground ${word} route-b-in-pos`}
          >
            Synced
          </text>
        </RouteChit>
      </svg>
      <svg
        viewBox="0 0 480 200"
        aria-hidden="true"
        className="hidden w-full motion-reduce:block"
      >
        <RouteStops animated={false} />
        <RouteChit className="" transform="translate(70 55)">
          <text y="5" textAnchor="middle" className={`fill-input ${word}`}>
            Received
          </text>
        </RouteChit>
        <RouteChit className="" transform="translate(155 55)">
          <text
            y="5"
            textAnchor="middle"
            className={`fill-status-sending-foreground ${word}`}
          >
            Sending
          </text>
        </RouteChit>
        <RouteChit className="" transform="translate(240 182)">
          <rect
            x="-35"
            y="-18"
            width="70"
            height="36"
            rx="4"
            className="fill-status-retrying stroke-status-retrying-foreground"
            strokeWidth="2"
          />
          <text
            y="5"
            textAnchor="middle"
            className={`fill-status-retrying-foreground ${word}`}
          >
            Retrying
          </text>
        </RouteChit>
        <RouteChit className="" transform="translate(410 55)">
          <text
            y="5"
            textAnchor="middle"
            className={`fill-status-synced-foreground ${word}`}
          >
            Synced
          </text>
        </RouteChit>
      </svg>
    </div>
  );
}
