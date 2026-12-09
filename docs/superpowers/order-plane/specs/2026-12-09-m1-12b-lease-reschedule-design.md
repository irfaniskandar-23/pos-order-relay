# M1.12b: a held lease reschedules through the outbox

**Milestone:** [M1 Orders flow](../../../product/prd.md#phase-1-milestones). The second PR of M1.12, after [M1.12a](2026-12-09-m1-12a-pos-409-edits-design.md). **Approved by the owner, 2026-12-09,** as one sensible way, since [ADR-0003 §6](../../../adr/order-plane/0003-order-plane.md#6-processing-an-order), step 1, already decides it. **Chosen by the owner:** the reschedule keeps the message's processing type.

## Why

Two messages for one order can arrive together, typically an order and its edit. The lease makes them take turns ([ADR-0003 §6](../../../adr/order-plane/0003-order-plane.md#6-processing-an-order), "Only one processor works on an order at a time"). Today the processor that finds another's lease leaves its message alone, and Service Bus redelivers it when the message lock runs out ([M1.11a](2026-12-08-m1-11a-processor-design.md)). That has two costs:

- **It's slower than it needs to be.** The edit waits for the 1-minute message lock, not the 45-second lease.
- **It uses up a delivery for something that isn't a failure.** Service Bus's delivery count is kept for *our* failures, and too many dead-letter the message ([ADR-0003 §7](../../../adr/order-plane/0003-order-plane.md#7-classifying-results-did-the-pos-answer)). A busy order isn't one.

ADR-0003 §6 step 1 says what to do instead: reschedule the order, through the outbox, for after that lease.

## Goals

- A message that finds another run's lease writes one outbox row, scheduled for just after that lease, and its message is completed.
- The order's status, attempts and results don't change. Nothing was tried.
- Proven end to end: an edit sent while version 1's POS call is still running is rescheduled, then syncs version 2.

## Not in M1.12b

| Topic | Where it goes |
|---|---|
| The outbox sweep, which would send a row whose send failed | M2 ([PRD](../../../product/prd.md#phase-1-milestones), M2 Recovery). Until then, see "When the send fails" below. |
| Retries, the breaker's reschedule, `FAILED` | M2 |
| How the portal's timeline shows a rescheduled message | The ops portal's milestones. It reads the outbox rows, which this PR writes with the usual columns. |

## Approaches

| Approach | Trade-off | Chosen? |
|---|---|---|
| **An outbox row with a future `ScheduledAt`, sent as a Service Bus scheduled message** ([ADR-0003 §5 and §6](../../../adr/order-plane/0003-order-plane.md#5-who-sends-outbox-rows)) | Reuses the outbox and its sender, which already schedule a future row. | **Yes** |
| Send a scheduled message straight to Service Bus | Skips the outbox, so a crash between the send and the completion loses nothing but also records nothing. ADR-0003 §5 says every message goes through the outbox. | No |
| Leave the message for its lock (today) | Nothing to build, but slower, and it spends the delivery count meant for failures | No |

**Which processing type the row carries** (owner's choice):

| Option | Trade-off | Chosen? |
|---|---|---|
| **Keep the message's type**: a waiting edit is sent again as `EDIT`, a new order as `NEW_ORDER` | The reason it was sent stays true. No migration; one data-model sentence changes. | **Yes** |
| `RETRY` | No change at all, but support would read "retry" on an order that never failed, mixed up with M2's POS retries | No |
| A new type, such as `LEASE_WAIT` | The clearest label, but a migration, edits to ADR-0003 §4 and the data model, and the original reason is lost | No |

## Design

### What happens when the lease is held

1. **The processor knows the message's type.** It reads `processingType` from the body, as it already reads the platform and the order ID. A body whose type is missing or unknown is unreadable and is dead-lettered, like a body without an order ID. *(Builder's call: every message since [M1.8](2026-12-08-m1-8-outbox-send-design.md) carries the type, so only a malformed message lacks it.)*
2. **The claim says whose lease it is.** When the claim finds the order due but leased, it returns the order's ID and the holder's `LeaseExpiresAt`.
3. **One transaction adds one outbox row** for the order:
   - the message's own processing type, with the same identifiers in the body;
   - `ScheduledAt` = the holder's `LeaseExpiresAt` **plus 1 second**. *(Builder's call: the claim needs the lease strictly past, and the margin absorbs the gap between our clock and Service Bus's.)*
   - Nothing else changes: no status change, no attempt, no `ProcessingResults` row. The [data model](../../../architecture/data-model.md#dboprocessingresults) already says a processor that finds another's lease writes no row.
4. **The shared outbox sender sends the order's unsent rows.** The new row goes out as a Service Bus scheduled message, because its time is in the future.
5. **The message is completed** only if the send succeeded.

When the rescheduled message arrives, it's an ordinary message: it claims the order if it's due and free, does nothing if it isn't due or is already completed, and is rescheduled again if a lease is still held.

### When the send fails

Completing the message is the point of no return. Before M2's sweep, an outbox row whose send failed is only sent by a later run for the same order. So:

- **If any of the order's rows wasn't sent, the message is left for its lock**, as today. Service Bus redelivers it, and that run sends the waiting row along with its own.
- The outbox sender therefore reports whether every row went out. The webhook doesn't need the answer and ignores it.
- A row sent late or twice is harmless: the claim and the "not due" rule make a duplicate message do nothing ([data model](../../../architecture/data-model.md#dbooutboxmessages)).

### Where the code goes

- **`ProcessorFunction`** reads the type into `ProcessingRequest` ([ADR-0026](../../../adr/order-plane/0026-order-plane-code-structure.md): the function reads its trigger and calls one service).
- **`ProcessingRepository`**'s claim returns the order ID and the holder's lease with `LeaseHeld`.
- **`ProcessingService`** writes the row in a transaction, through the existing `IOutboxRepository`, and asks `IOutboxSender` to send it. Its `Settlement` decides between completing the message and leaving it.
- **`IOutboxRepository.AddAsync`** takes the scheduled time. The webhook passes none, so its rows keep "now".
- **No schema change.** `OutboxMessages.ScheduledAt` and its check already exist.

### Docs

- The [data model](../../../architecture/data-model.md#dbooutboxmessages)'s `ScheduledAt` rule changes from "a future time for `RETRY` and `HEALTH_CHECK`" to also name a row waiting for another run's lease.
- [ADR-0003](../../../adr/order-plane/0003-order-plane.md) needs no change: §6 step 1 already says this.

## Tests

- **Unit tests** (`ProcessingService` with fakes):
  - A held lease adds one row with the message's type and `ScheduledAt` = lease + 1 s, writes no result, and completes the message.
  - A held lease whose send fails leaves the message for its lock.
  - The edit's type survives: an `EDIT` message is rescheduled as `EDIT`.
- **`ProcessorFunction` tests:** a body without a type, or with an unknown one, is dead-lettered.
- **Integration tests** (real SQL): the claim of a leased order returns its ID and the holder's lease; the row stores its type, body and future `ScheduledAt`.
- **Scenario test** against the mock POS, through Aspire: an order whose item forces the mock POS's timeout (`ZZTMO1`), and its edit sent while that first run is still waiting. The edit's message is rescheduled: an `EDIT` row with a future `ScheduledAt`. The order then ends `COMPLETED` at version 2, through M1.12a's 409 path, with the POS holding the edit.
- **Live proof after merge:** an order and its edit sent back to back to the demo store, then the order `COMPLETED` at version 2 with no dead letters. The blaster can't force the mock POS's timeout, so the race is only likely, not certain: a rescheduled `EDIT` row is shown if it happened, and the scenario test is the proof that it works.

## Left to the builder

- The names of the new claim fields and of the sender's answer.
- Whether the scenario test shortens the lease and the POS timeout through configuration to run faster. The lease must still outlast a run's three POS calls.
