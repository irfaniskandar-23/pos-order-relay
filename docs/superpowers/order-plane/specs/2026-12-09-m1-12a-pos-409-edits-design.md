# M1.12a: POS 409 and order edits

**Milestone:** [M1 Orders flow](../../../product/prd.md#phase-1-milestones). **Chosen by the owner, 2026-12-09:** M1.12 is two PRs. This one, M1.12a, makes the processor update the POS order on a 409 and for an edit. [M1.12b](#not-in-m112a) reschedules an order whose lease another run holds. The owner approved the design below as one sensible way, since [ADR-0003 §6 and §7](../../../adr/order-plane/0003-order-plane.md#6-processing-an-order) already decide it.

## Why

[S4](../../../product/prd.md#s4): a Grab edit (`isMexEditOrder = true`) must **update** the existing POS order, never create a second one, and the newest version must end up in the POS. The webhook already stores each edit as a new version and moves the order back to `RECEIVED` from any status ([M1.7](2026-12-08-m1-7-webhook-save-design.md)). But the processor only knows how to create, so an edit of a completed order gets a 409, which [M1.11a](2026-12-08-m1-11a-processor-design.md) parks as `RETRY_SCHEDULED`.

The same 409 closes a hole behind [S3](../../../product/prd.md#s3): a create the POS saved without answering in time comes back as a 409 on the next run. Without the update, the POS could keep an older version ([ADR-0003 §6](../../../adr/order-plane/0003-order-plane.md#6-processing-an-order), "A 409 proves the order exists, not which version the POS holds").

## Goals

- An order whose POS order ID is known is **updated**, never created again.
- A create that gets **409** looks up the POS order, updates it with the latest version, and completes only when the update succeeds.
- Proven end to end: an edit of a completed order leaves the POS holding the edit under the same POS order number, and a create the POS saved without confirming, followed by an edit, leaves the POS holding the edit.

## Not in M1.12a

| Topic | Where it goes |
|---|---|
| A held lease reschedules the order through the outbox ([ADR-0003 §6](../../../adr/order-plane/0003-order-plane.md#6-processing-an-order), step 2) | M1.12b. Until then the processor leaves the message for Service Bus to redeliver, as M1.11a does. |
| A newer version arriving during the POS call | Already built and tested in M1.11a (`A_newer_version_keeps_the_status`): the result is recorded, the status is left for the edit's message |
| Retrying parked orders, the breaker, `FAILED` | M2 |
| `ALREADY_IN_POS` in the error catalog | M3, with the catalog |

## Approaches

| Approach | Trade-off | Chosen? |
|---|---|---|
| **Look up the POS order by our external order ID, then update it** ([ADR-0003 §6](../../../adr/order-plane/0003-order-plane.md#6-processing-an-order)) | One extra call per 409, which is rare. Relies only on the POS's lookup, which every POS of this shape offers. | **Yes** |
| Read the POS order number from the 409's body | Saves the lookup, and the mock POS happens to send it. But the POS contract doesn't promise a body on 409, so the code would depend on the mock's kindness. | No |
| Treat 409 as success, no update | Simplest, but the POS may keep an older version: the very bug ADR-0003 names | No |

## Design

### Which call a run makes

The processor already loads the order's latest version. It now also loads the order's `PosOrderId`.

| The order | The run's calls | Idempotency keys |
|---|---|---|
| No `PosOrderId` (new order, or never synced) | `POST /orders` | `grab:{orderID}:v{n}:r{m}` |
| `PosOrderId` known (an edit, or a re-run, of a synced order) | `PUT /orders/{posOrderId}` with the latest version | `grab:{orderID}:v{n}:r{m}` |
| Create answered **409** | `GET /orders/{orderID}` (no key, a read), then `PUT /orders/{posOrderId}` with the latest version | create: `…:v{n}:r{m}`; update: `…:v{n}:r{m}:update` |

### How the answer is read

- **An update's answer goes through the same rules as a create's** ([ADR-0003 §7](../../../adr/order-plane/0003-order-plane.md#7-classifying-results-did-the-pos-answer)): 2xx with the POS order number is `COMPLETED`, 5xx or no answer is `RETRY_SCHEDULED`, and so on.
- **After a 409, the update decides.** `COMPLETED` only if the update succeeds; otherwise the update's own answer applies.
- **The lookup can fail too.** No answer, a 5xx, or a 404 (the POS said it had the order, then can't find it) is `RETRY_SCHEDULED` with `POS_ERROR`, or `TIMEOUT` if it timed out. A 4xx refusal on the lookup is `POS_ERROR` too, never `REJECTED`, because the 409 proved the POS holds the order; a 429 or a refused key keeps its usual reason. *(Builder's call: the next run tries the whole thing again, and the create's 409 sends it back down this path.)*
- **A 404 on an update by known number** (the POS lost the order) is `POS_ERROR` too. *(Builder's call: retrying is the safe default; M2's retries and `FAILED` bound it.)*
- **One attempt per run**, however many calls the run makes ([ADR-0003 §7](../../../adr/order-plane/0003-order-plane.md#7-classifying-results-did-the-pos-answer), "Yes, once for the whole run").
- **The POS order number is set once.** An update that answers with a different number than the order holds isn't taken as `COMPLETED`: it's `POS_ERROR`, and the error detail says which numbers disagreed. *(Builder's call: `PosOrderId` is "set once" in the [data model](../../../architecture/data-model.md#dboorders), so a POS that renumbers an order is wrong, not us.)*

### What the result row holds

One `ProcessingResults` row per run, as the [data model](../../../architecture/data-model.md#dboprocessingresults) says:

- **After a 409 that ends `COMPLETED`:** the update's status code (2xx), `ReasonCode = ALREADY_IN_POS`, and the run's **total** duration. The order's own `ReasonCode` stays empty, since a `COMPLETED` order has none.
- **After a 409 that doesn't complete:** the failing call's status code (or `NO_ANSWER`), its reason, and the total duration.
- **`IdempotencyKey`** holds the create's key. The update's key is that key plus `:update`, so the row still matches the POS's logs. *(Builder's call.)*
- Each separate call shows in the trace, through the HTTP client's existing instrumentation.

### Where the code goes

- **`IPos`** ([ADR-0026](../../../adr/order-plane/0026-order-plane-code-structure.md)) gets two methods in the core's words: find a POS order by our external order ID, and update a POS order by its number. `HttpPos` implements them against `GET /orders/{externalOrderId}` and `PUT /orders/{posOrderId}`.
- **`ProcessingService`** chooses create or update, and follows a 409 with the lookup and the update. The decision about each answer stays in `ResultRules`.
- **No schema change.** `ALREADY_IN_POS` is a new reason code in code only. The data model already names it, and `CK_ProcessingResults_ReasonCode` allows a reason on a `COMPLETED` row.
- **The mock POS needs nothing new.** It already has the lookup, the update and a true 409 ([M1.9](2026-12-08-m1-9-mock-pos-design.md)).

## Tests

- **Unit tests** (`ProcessingService` with fakes), one per branch: known number → update only; 409 → lookup → update → `COMPLETED` with `ALREADY_IN_POS`; 409 then update 5xx → `RETRY_SCHEDULED`; 409 then lookup 404 → `POS_ERROR`; an update answering a different number → `POS_ERROR`; one attempt used per run; the two idempotency keys.
- **`HttpPos` tests** for the lookup and the update: the paths, the headers (`X-Api-Key` on both, `Idempotency-Key` only on the update), and how a 404 or no answer is read.
- **Scenario tests** against the mock POS, through Aspire:
  - **An edit of a completed order** updates it: same POS order number, the POS holds the edit's lines, the order is `COMPLETED` with `SyncedVersion = 2`. This is [S4](../../../product/prd.md#s4).
  - **A create the POS saved without confirming, then an edit** (ADR-0003 action item 3): the first order uses the forced-timeout item, so the mock POS saves it and the create times out; the edit's run gets a 409, looks up, updates, and completes; the POS holds the edit.
- **Live proof after merge:** one order to the demo store, then an edit with the blaster, then the mock POS's `GET` shows the edit under the same number.

## Left to the builder

- The names of the new `IPos` methods and of the result for a lookup.
- How the run's total duration is summed across calls.
