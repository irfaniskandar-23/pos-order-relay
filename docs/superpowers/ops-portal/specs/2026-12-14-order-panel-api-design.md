# Order panel API

One order's story for the order panel ([PRD OPS-5](../../../product/prd.md#72-ops-portal-page)): who it is, why it stopped, and its timeline. The [API contract](2026-12-12-ops-portal-api-contract-design.md#general-rules)'s general rules apply.

## `GET /api/orders/{platform}/{platformOrderId}`

- **The address is two fields**, as the contract says: `platform` and `platformOrderId` together are unique ([data model](../../../architecture/data-model.md#dboorders)). The short number repeats, so it never names an order.
- **Not found is `404` Problem Details, in words a person reads:**
  - An unknown platform, checked first by its exact, case-sensitive code in `shared/Platforms`: `"title": "Platform name not found"`, `"detail": "'foodpanda' platform does not exist"`. The database isn't read.
  - An unknown order: `"title": "Order not found"`, `"detail": "No grab order has the ID 287038745-CVRQCUC2H57."`
  - An order ID without a platform matches no route, so it never reaches the call.
- The order's fields come from `ops.OrderList`, its events from `ops.OrderTimeline` ([data model](../../../architecture/data-model.md#portal-reads-the-ops-schema)). Two reads, one database wake.

```json
{
  "platform": "grab",
  "platformOrderId": "287038745-CVRQCUC2H57",
  "shortNumber": "GF-571",
  "receivedAt": "2026-12-12T04:58:10.120+00:00",
  "merchant": { "merchantId": 1042, "name": "Demo Merchant Sdn Bhd" },
  "store": { "name": "Demo Store KL", "platformStoreId": "1-CYNGRUNGSBCCC" },
  "status": "FAILED",
  "isStuck": false,
  "nextTryAt": null,
  "posOrderId": null,
  "tryCount": 3,
  "rerunCount": 0,
  "reason": {
    "code": "POS_ERROR",
    "title": "The POS returned an error",
    "explanation": "The POS was reached, but it failed to save this order.",
    "whoFixes": "engineering",
    "rerun": "rerunNow",
    "action": "Re-run the order once the POS is back. If it fails again, escalate to engineering."
  },
  "timeline": [
    { "at": "2026-12-12T04:58:10.120+00:00", "type": "received", "version": 1, "isEdit": false },
    { "at": "2026-12-12T04:58:11.004+00:00", "type": "queued", "processingType": "NEW_ORDER" },
    { "at": "2026-12-12T04:58:13.310+00:00", "type": "try", "version": 1, "tryNumber": 1, "httpStatus": 503, "durationMs": 2100, "resultStatus": "RETRY_SCHEDULED", "reasonCode": "POS_ERROR", "reasonTitle": "The POS returned an error" }
  ]
}
```

- **`merchant` is `null`, and `store.name` too, while the store isn't set up.** React shows "Not set up" and Grab's store ID.
- **`reason` is the order's catalog entry**, or `null` when the order has no reason. An unknown code gets the catalog's "Unclassified" entry ([PRD CAT-2](../../../product/prd.md#75-error-catalog)).
- **`nextTryAt` is set only while the order waits for its next try.**
- **`timeline` is oldest first.** An event leaves out the fields its `type` doesn't have:

| `type` | From | Fields beyond `at` and `type` |
|---|---|---|
| `received` | A version from the platform | `version`, `isEdit` |
| `queued` | An outbox message | `processingType` |
| `try` | A result where the POS was called | `version`, `tryNumber`, `httpStatus`, `durationMs`, `resultStatus`, `reasonCode`, `reasonTitle` |
| `stopped` | A result that stopped before calling the POS, such as a store not set up | `version`, `resultStatus`, `reasonCode`, `reasonTitle` |

- A `try` without `httpStatus` got no answer: a timeout, or no connection. A `try` without `tryNumber` didn't count as a try, such as `RATE_LIMITED`.
- Events at the same moment keep the order they happened in: received, then queued, then a result.

## Not in this call yet

- **The POS's raw error text and the payload** may hold customer data, so they come with masking ([ADR-0014 §5](../../../adr/ops-portal/0014-ops-portal.md#5-masking-on-the-server-with-an-allow-list-per-platform)).
- **Who re-ran the order** comes from the ops database's audit entries, with re-runs in M4.
