# M1.11a: the processor, first call to the POS

**Milestone:** [M1 Orders flow](../../../product/prd.md#phase-1-milestones). **Chosen by the owner, 2026-12-08:** the happy path now, a POS 400 treated like 422, edits and 409 in M1.12, retries in M2; a POS failure is recorded and parked; tests set up their own stores; two PRs, local first (this one), then Azure (M1.11b).

## Why

[S1](../../../product/prd.md#s1) says a valid order creates exactly one POS order. The webhook already saves the order and puts a message on the queue (M1.7, M1.8). This step builds the processor that takes the message, follows [ADR-0003 §6](../../../adr/order-plane/0003-order-plane.md#6-processing-an-order) and ends with the order `COMPLETED` in our database and in the mock POS.

## Goals

- A queue-triggered function runs ADR-0003 §6 for a new order: claim, store, map, key, create, one result write, complete the message.
- Every run that reaches a result writes one `ProcessingResults` row, and the order's status follows [ADR-0003 §7](../../../adr/order-plane/0003-order-plane.md#7-classifying-results-did-the-pos-answer).
- A scenario test proves S1 locally and in CI.

## Not in M1.11a

| Topic | Where it goes |
|---|---|
| A 409: look up and update; edits; a newer version during the call; a lease held by another run | M1.12 |
| Retries actually happening (scheduled messages, backoff, `FAILED`), 429, the breaker, the sweep | M2 |
| The Function's queue role and settings in Azure, `PosKeys` from Key Vault, the demo store script, a live order | M1.11b |
| Final values of the lease, the POS timeout and the first retry time ([Q7](../../../open-questions.md#to-decide)) | M2 |

## Approaches

| Approach | Trade-off | Chosen? |
|---|---|---|
| **Two PRs: the processor with local proof, then Azure** | Each reads in one sitting; the code is reviewed apart from the infra | **Yes** |
| One PR with the Azure wiring, like M1.8 | One deploy proves it live, but the biggest PR so far | No |
| Let Service Bus redeliver on a POS failure | Retries for free, but blurs ADR-0003 §7's two counters | No: record and park instead |

## Design

### One run

1. **Read the message** `{ platform, platformOrderId, processingType }`. The function settles the message itself, last (ADR-0003 §6, step 8), so the trigger's automatic completion is off. A body it can't read is dead-lettered at once with its reason: redelivering it can't help. *(Builder's call.)*
2. **Claim the order**: one `UPDATE` sets `LeaseExpiresAt` when the lease is free or expired and the order is due (`RECEIVED`, `QUEUED`, or `RETRY_SCHEDULED` with `NextTryAt` reached), and reads the stored lease back with `OUTPUT`.
   - **Not due** (for example already `COMPLETED`): complete the message, write nothing.
   - **Lease held by another run**: leave the message unsettled, so Service Bus delivers it again when its lock runs out (60 s, longer than the 45 s lease). Abandoning would bring it back at once and loop until it's dead-lettered ([Learn](https://learn.microsoft.com/dotnet/api/azure.messaging.servicebus.servicebusreceiver.abandonmessageasync)). M1.12 replaces this with the rescheduled message ADR-0003 asks for. *(Builder's call; until M1.12 only a duplicate message meets a held lease.)*
3. **Load the latest version's raw payload.**
4. **Find the store**: `PlatformStores` by platform and store ID, joined to `PosStores` for the POS customer. No row: `REQUIRE_SETUP`, `STORE_NOT_SET_UP`. From here on, every result write saves `PosStoreId` and `PosCustomerId` on the order (ADR-0003 §6, step 2), so M2's setup release can find orders by customer.
5. **Map** with M1.10's adapter. A refusal: `REJECTED`, `MAPPING_FAILED`, with the reason in `ErrorDetail`. No POS call.
6. **Get the POS key** through a port, from configuration `PosKeys:{PosCustomerId}`: the AppHost's locally, Key Vault's configuration provider in Azure (M1.11b adds the `PosKeys` prefix). Missing: `REQUIRE_SETUP`, `POS_KEY_MISSING`. A key saved later is seen after the provider's 30-minute reload. *(Builder's call; the adapter lives in `Adapters/KeyVault`, as [ADR-0026](../../../adr/order-plane/0026-order-plane-code-structure.md) places the POS key store.)*
7. **Create the order in the POS** with `X-Api-Key` and `Idempotency-Key` `{platform}:{platformOrderId}:v{version}:r{rerunCount}`.
8. **Write the result in one transaction**, only while the lease is still ours (`LeaseExpiresAt = @mine`) and the status is still one the run started from: the `ProcessingResults` row, the order's status, and clearing the lease.
   - **A newer version arrived during the call** (an edit): record the result row, save `PosOrderId` and the store, clear the lease, but leave the status: the edit's own message syncs it (ADR-0003 §6, step 7).
   - **The lease is no longer ours** (it ran out, or the write is a replay of a commit that already landed): write nothing, log a warning, complete the message. Another run owns the order. *(Builder's call.)*
9. **Complete the message.**

The breaker check (ADR-0003 §6, step 3) comes with M2; no store has a breaker row until then.

### How each answer ends

| POS answer | Order | `ReasonCode` | Attempt used? |
|---|---|---|---|
| 2xx | `COMPLETED`; saves `PosOrderId`, `SyncedVersion` | — | Yes |
| 5xx | `RETRY_SCHEDULED` | `POS_ERROR` | Yes |
| No answer in time | `RETRY_SCHEDULED` | `TIMEOUT` | Yes |
| Connection refused or another HTTP failure without an answer | `RETRY_SCHEDULED` | `POS_ERROR` | Yes |
| 429 | `RETRY_SCHEDULED` at `Retry-After`, or the first retry time without one | `RATE_LIMITED` | No |
| 401 or 403 | `REQUIRE_SETUP` | `POS_KEY_REFUSED` | No |
| 400 or 422 | `REJECTED` | `POS_REJECTED` | Yes |
| 409 | `RETRY_SCHEDULED`, until M1.12 builds the lookup | `POS_ERROR` | Yes |
| Any other answer | `RETRY_SCHEDULED` | `POS_ERROR` | Yes |
| An exception before an answer (SQL, a bug) | Unchanged; Service Bus redelivers | — | No |

- An attempt adds 1 to `AttemptCount`, and the result row's `AttemptNumber` is the new count; a run without a counted attempt leaves `AttemptNumber` empty. The POS's error body goes into `ErrorDetail`, cut to length. `FAILED` (attempts run out) comes with M2's attempt limit.

- **`RETRY_SCHEDULED` is parked, not retried yet.** `NextTryAt` is set to now plus the first retry time, as the data model requires. M2 sends the retry; the order waits, visible, until then.
- New reason codes join the app-code list ([data model](../../../architecture/data-model.md#where-rules-live)): `STORE_NOT_SET_UP`, `POS_KEY_MISSING`, `POS_KEY_REFUSED`, `MAPPING_FAILED`, `POS_REJECTED`. The error catalog that explains them comes in M3.

### Numbers (configuration; provisional until [Q7](../../../open-questions.md#to-decide))

| Setting | Value | Why |
|---|---|---|
| POS call timeout | 10 s | Under the Azure mock POS's 30 s delay, so timeouts really happen |
| Lease | 45 s | Longer than three POS calls (M1.12's create, lookup, update), shorter than the queue's 60 s message lock |
| First retry time | 1 minute | Only sets `NextTryAt` until M2 |

Locally the AppHost sets a 3 s POS timeout and the mock POS's timeout delay to 5 s, so the forced-timeout test stays short. The AppHost also sets the `orders` queue's lock to 60 s and its maximum delivery count to 10 explicitly, instead of relying on the emulator's defaults; M1.11b sets the same in Bicep.

### Where the code goes ([ADR-0026](../../../adr/order-plane/0026-order-plane-code-structure.md))

- `Functions/Processing/ProcessorFunction`: the Service Bus trigger on `orders`, connection `servicebus`; it calls one service and settles the message: completes it, dead-letters it, or leaves it for the lock.
- `Core/Processing/ProcessingService`: the steps above. `Core/Rules/` decides the status from the answer.
- Ports in the core's words: the claim and result write (SQL), the store lookup, the POS key, and the POS (`IPos.CreateAsync(...)` returns an answer: a status code, a POS order ID, or no answer).
- `Adapters/Sql`: the repository methods; `Adapters/Pos`: the `HttpClient` POS client, with one timeout and no retry handler (ADR-0003 §7), and M1.10's mapper.
- The AppHost gives the order plane the mock POS's address and `PosKeys__1042`, as M1.9 prepared. The trigger uses the `servicebus` connection the AppHost already provides; the plan confirms the setting names against Aspire's Functions docs.
- **In Azure the processor stays switched off** (`AzureWebJobs.ProcessorFunction.Disabled`) until M1.11b gives it the queue role, its connection settings and the POS keys. Merging this PR changes nothing live. *(Builder's call.)*

## Tests

- **Unit**: the rules for every row of the answer table; the service with fakes for no store, a mapping refusal, a missing key, and a lease held.
- **Integration** (SQL Server container): the claim takes a due order once and refuses a held lease; the result write does nothing when the lease isn't ours.
- **Scenario** (the running system): a store set up by the test, a Grab order through the webhook, then the mock POS has it and the order is `COMPLETED`; `ZZERR1` ends `RETRY_SCHEDULED` with `POS_ERROR`; `ZZTMO1` ends `RETRY_SCHEDULED` with `TIMEOUT`; an unknown store ends `REQUIRE_SETUP`; an order with add-ons ends `REJECTED`.
  - **Each test uses its own Grab store ID**, mapped to its own POS store; customer 1042 is added once if missing. `GrabOrderSamples` takes the store ID and the items as parameters. *(Builder's call.)*
  - **Existing tests change with the queue now being read**: the webhook tests check the outbox row was sent instead of peeking the queue, and stop expecting `QUEUED`; the local-run test expects its unreadable message in the dead-letter queue.

## Doc changes

- [Q7](../../../open-questions.md#to-decide): adds the POS call timeout and the first retry time to the list of numbers.
- [data-model.md](../../../architecture/data-model.md): the new reason codes, as examples where the reason codes are described.
- [ADR-0003 §7](../../../adr/order-plane/0003-order-plane.md#7-classifying-results-did-the-pos-answer): 400 joins 422 as `REJECTED` (owner, 2026-12-08): the POS refused the order as malformed or invalid, so retrying can't help ([S5](../../../product/prd.md#s5)).
- [ADR-0026](../../../adr/order-plane/0026-order-plane-code-structure.md): the processor settles its own message (complete, dead-letter, or leave for the lock), instead of the runtime's completion when the function returns.

## Left to the builder

The exact port and method names; how the scenario test inserts its store; the log messages.
