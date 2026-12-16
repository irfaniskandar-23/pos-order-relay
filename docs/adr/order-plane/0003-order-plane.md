# ADR-0003: Order plane: transactional outbox, latest version wins, automatic recovery

- **Status:** Accepted
- **Date:** 2026-11-30. Revised 2026-12-08: the mock POS action item and its test case follow the mock POS as built ([ADR-0021](0021-order-plane-testing.md)); a POS 400 is `REJECTED` like 422 (§7). Revised 2026-12-10: the sweep leaves just-written rows to their writer (§5); the daily check alerts through a queue, and the function-failure alert waits for Application Insights (§10) ([M2](../../superpowers/order-plane/specs/2026-12-10-m2-recovery-design.md)). Revised 2026-12-11: the owner adds the namespace lock by hand (§9). Revised 2026-12-13: a call that never connects is `POS_UNREACHABLE`, and a 404 stays `POS_ERROR` (§7). Revised 2026-12-16: the function-failure alert uses Application Insights (§10).
- **Deciders:** Project owner
- **Merges:** the former ADR-0003 (message queue, 2026-10-30), ADR-0011 (latest version wins, 2026-11-19), ADR-0019 (statuses, retries and recovery, 2026-11-28) and ADR-0020 (duplicates and concurrency, 2026-11-28). Their rejected alternatives are kept below.

## Context

The order plane gets delivery-platform orders into the POS. A webhook receives each order, a queue separates it from the slower POS call, and a processor creates or updates the order in the POS. It has to remove the failure modes in the [PRD](../../product/prd.md#2-problem-statement):
- outages that pile up into a dead-letter queue ([P1](../../product/prd.md#p1));
- bad data wasting retries ([P2](../../product/prd.md#p2));
- silent stalls ([P3](../../product/prd.md#p3));
- no answer to "what happened to order X?" ([P4](../../product/prd.md#p4));
- duplicate orders ([P5](../../product/prd.md#p5)).

| Force | What it means for the design |
|---|---|
| **Grab's contract.** Grab expects a reply within 10 seconds. A 2xx makes the order our responsibility; anything else makes Grab retry. | Saving must not wait for the queue or the POS. A 2xx must mean "we have it". |
| **Grab reuses `orderID` for edits** (`featureFlags.isMexEditOrder = true`) and retries deliveries | `orderID` alone can't tell an edit from a duplicate |
| **The free Azure SQL tier sleeps** after 15 minutes and allows about 200 wakes a month ([ADR-0008](../general/0008-zero-cost-hosting.md)) | Nothing may poll SQL. The first request after a pause takes about a minute. |
| **Service Bus Basic** has scheduled messages and a dead-letter queue, but no sessions, transactions or duplicate detection | Ordering and deduplication are solved in SQL, not in the broker |
| **Flex Consumption** runs several instances and scales to zero | No in-memory state lasts between requests or is shared between instances |
| **Demo scale, one developer** | Prefer the simplest mechanism that is correct |

## Decision

### 1. Scope: one queue, one consumer

The order plane has one producer (the webhook), one Service Bus queue (`orders`) and one consumer (the processor), all doing one job. There is no event-driven fan-out, no event sourcing and no streaming. The hard problems (outages, duplicates, invalid data, re-runs, alerting) all live on this single path.

### 2. Ingest: save, then send

The webhook replies 2xx **exactly when the order is saved**. Saving to SQL and sending to Service Bus are writes to two systems that can't share a transaction. This is the **dual-write problem**. A **transactional outbox** solves it: the order and a row describing the message to send commit in **one SQL transaction**. A send can then be late, but never lost.

1. **Check the token** ([ADR-0022 §1](0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect)). A bad token gets 401 or 403.
2. **Read only the envelope**: `orderID`, Grab's store ID (`merchantID`), the edit flag and, if present, the short order number people see (`shortOrderNumber`), through the platform adapter ([ADR-0007](0007-platform-adapters.md)). An unreadable body (not JSON, or no `orderID` or `merchantID`) gets **400**. The reason is logged, but not the body, which holds customer data.
3. **Keep the raw body exactly as received.** It's never parsed and re-serialized before it's stored. SQL computes its SHA-256 hash from the stored bytes, as a computed column ([data model](../../architecture/data-model.md#dboorderversions)), so the webhook has no hashing code.
4. **Run one SQL transaction** that inserts the order (status `RECEIVED`), its version with the raw payload, and an outbox row. Duplicates are caught here (§3).
5. **Send the outbox row's message** to Service Bus. The SDK retries briefly, capped so the reply still fits in 10 seconds. If the send succeeds, mark the row submitted and move the order from `RECEIVED` to `QUEUED`, but only if it's still `RECEIVED`.
6. **If the send fails**, leave the row unsubmitted and post a sweep request (§5).
7. **Reply 2xx** once step 4 has committed, whether or not step 5 succeeded. Reply **5xx only if step 4 failed**. In that case we don't have the order, and Grab's retry saves it.

```mermaid
sequenceDiagram
    autonumber
    participant G as Grab
    participant W as Webhook
    participant DB as Relay DB
    participant Q as Service Bus (orders)
    participant S as Storage queue (sweep-requests)
    G->>W: POST /webhooks/grab/orders (Bearer token)
    W->>W: Check token, read envelope, keep raw body as received
    W->>DB: BEGIN, insert order (RECEIVED), version, outbox row, COMMIT
    alt Send succeeds
        W->>Q: Send { platform, platformOrderId, processingType }
        W->>DB: Outbox row submitted, RECEIVED to QUEUED
    else Send fails
        W->>S: Sweep request, hidden for 1 minute
    end
    W-->>G: 200 OK
    Note over G,W: 5xx only if the COMMIT failed. 400 if the body can't be read.
```

**Store raw, interpret later.** The webhook doesn't map the order and doesn't look up the store. Until the 2xx, Grab's copy is the only copy, so the webhook does as little as possible. Mapping and the store lookup happen in the processor (§6), after the order is safe. A mapping bug then makes an order `REJECTED`, which a re-run recovers, rather than losing it.

**When the database is asleep,** the save may miss Grab's 10 seconds. There are two possible outcomes, and both end with one order:
- The save fails: we reply 5xx and Grab retries.
- The save commits late: Grab has already given up waiting, so it retries, and that retry gets 2xx as a duplicate (§3).

Connection retries are mandatory.

### 3. Duplicate deliveries

A copy of an order can come from Grab's retry, from the sweep sending a message again, from Service Bus redelivering it, or from a re-run. **Unique indexes decide what's a duplicate, never a lookup.** With "check, then insert", two copies arriving together both pass the check. Under read committed snapshot, the check can't even see the other request's uncommitted insert.

| Unique index | What it stops |
|---|---|
| `Orders (PlatformOrderId, Platform)` | A second copy of a new order |
| `OrderVersions (OrderId, PayloadHash)` | A second copy of an edit, and a late retry of an older edit |

A duplicate-key error means "already stored": the webhook replies 2xx and saves nothing. If that order's outbox row is still unsubmitted, the webhook sends it now.

| What arrives | What happens | Reply |
|---|---|---|
| A new order | The order, version 1 and an outbox row are saved, with status `RECEIVED` | 2xx |
| The same new order again | The order insert fails on the unique index | 2xx |
| An edit (flag set, new content) | A new version and an outbox row are saved. The order goes back to `RECEIVED` from any status, and its attempt count resets. | 2xx |
| The same edit again, or a late retry of an older edit | The version insert fails on the hash index, so the newer version stays the latest | 2xx |
| A resend of an order we have, without the edit flag | Ignored | 2xx |
| An edit whose original hasn't arrived yet | Saved as the first version. The original's later retry is then a resend, and it's ignored. | 2xx |
| The save fails | Nothing is saved | 5xx |

The hash covers the raw bytes. If two copies differ by one byte, such as a timestamp, both are stored. That costs one extra version and a POS update that changes nothing, never a second order.

### 4. Messages carry identifiers, never contents

A queue message carries the order's identifiers and why it was sent, and nothing else:

```json
{
  "platform": "grab",
  "platformOrderId": "123-CYNKLPCVRN5",
  "platformShortOrderNumber": "GF-123",
  "processingType": "RETRY"
}
```

- **`platform` and `platformOrderId` find the order** through its unique key. They're separate fields, like the `Orders` columns, so nothing has to split a combined value.
- **`platformShortOrderNumber` is only for people** reading the queue. The processor never uses it to find the order, because it repeats across stores and days. It can be empty.
- **`processingType`** is one of `NEW_ORDER`, `EDIT`, `RETRY`, `RERUN`, `SETUP_RELEASE`, `REQUEUE` or `HEALTH_CHECK`.
  - Every type except `HEALTH_CHECK` means "this order changed, sync it".
  - `HEALTH_CHECK` looks up an existing order, to test whether a POS store is back (§9).
- **No contents**, so no items and no customer details. Service Bus messages aren't masked, and an edit can replace the contents before the message is processed. The processor loads the **latest stored version** and sends that to the POS (§6).

Service Bus Basic doesn't keep messages in order, and with this rule it doesn't need to. However many messages exist for an order, and in whatever order they're processed, the POS ends up with the latest version.

### 5. Who sends outbox rows

Every message goes through the outbox: first sends, edits, retries, re-runs, setup releases, dead-letter re-queues and breaker health checks. Each row is written in the same transaction as the status change that needs it.

**The writer sends its own row** straight after its commit:
- the webhook sends new orders and edits;
- the processor sends retries and health checks;
- the admin endpoints send re-runs, releases and re-queues.

Almost every row is submitted within milliseconds.

**The Outbox sweep sends whatever is left**, meaning rows whose `SubmittedAt` is still empty. It runs at three times:
- **About a minute after a failed send.** The failed sender posts a **sweep request** on the `sweep-requests` queue in **Azure Queue Storage**, inside the storage account Functions already uses. The request is an empty message, hidden for one minute by its visibility timeout. When it becomes visible, it triggers the sweep.
- **At the end of each processor run**, while the database is already awake.
- **Once a day, on a timer**, as the backstop if a sweep request is lost.

**No timer polls SQL.** A polling relay would keep the free database awake.

**The sweep leaves a just-written row to its writer.** It sends only rows older than a few seconds (configuration), so it doesn't race the writer's own send. A double send would be harmless, but it would put two messages on the queue for nothing.

**When the sweep itself fails** because Service Bus is still down, it throws. The Functions runtime then retries the same request (host.json `visibilityTimeout` of about 1 minute, `maxDequeueCount` of 5), and after that moves it to `sweep-requests-poison`. Every failure fires the function-failure alert (§10). Rows that are still unsubmitted wait for the next processor run or the daily sweep, and show as Stuck in the portal meanwhile.

**A retry is submitted now but delivered later.** Its `ScheduledAt` is in the future, but its row is submitted at once as a Service Bus **scheduled message**, and Service Bus holds it until it's due. The outbox never waits for time to pass.

### 6. Processing an order

```mermaid
sequenceDiagram
    autonumber
    participant Q as Service Bus (orders)
    participant P as Processor
    participant DB as Relay DB
    participant KV as Key Vault
    participant POS as POS
    Q->>P: Deliver { platform, platformOrderId, processingType } (peek-lock)
    P->>DB: Claim the lease if free and due, load the latest version
    P->>DB: PlatformStores by (platform, store ID), PosStoreBreakers by POS store
    alt Store not set up
        P->>DB: REQUIRE_SETUP, clear the lease
    else Breaker open
        P->>DB: RETRY_SCHEDULED for after the next health check, outbox row, clear the lease
    else Ready
        P->>P: Map the raw payload (platform adapter)
        P->>KV: Get PosKeys--{PosCustomerId} (cached)
        P->>POS: Create or update the order, with an Idempotency-Key
        POS-->>P: Result
        P->>DB: One transaction: result row, status, breaker, outbox rows, clear the lease
    end
    P->>Q: Send the new outbox rows, complete the message
```

1. **Claim the order.** One `UPDATE` sets the order's lease (`LeaseExpiresAt`) if the lease is free or expired **and** the order is due. An order is due if it's `RECEIVED` or `QUEUED`, or `RETRY_SCHEDULED` with `NextTryAt` reached. `RECEIVED` is included because a message can arrive before the webhook has marked its order `QUEUED`.
   - **Another processor holds the lease:** reschedule the order, through the outbox, for after that lease.
   - **Not due, or already `COMPLETED` at its latest version:** complete the message and do nothing. A duplicate message does nothing.
2. **Find the store.** `PlatformStores`, looked up by platform and Grab's store ID, gives the POS store and the POS customer. If there's no row, the order becomes `REQUIRE_SETUP`.
   - It's looked up again on every attempt, so a setup change applies to the next one.
   - Once found, the result write saves the POS store and customer on the order (§11). A past order then stays with the customer it was processed for, even if its store moves later.
3. **Check the store's circuit breaker** (§9). If it's open, the order becomes `RETRY_SCHEDULED` for after the next health check. No attempt is used and the POS isn't called.
4. **Map** the latest version's raw payload to a standard order (`StandardOrder`, our one shape for every platform), through the platform adapter. A mapping error makes the order `REJECTED`.
5. **Get the POS key** `PosKeys--{PosCustomerId}` from Key Vault (cached). If it isn't found, the order becomes `REQUIRE_SETUP`.
6. **Call the POS.** Create the order, or update it if its POS order ID is already known. If a create gets **409** (the POS already has this order), look up the existing POS order and update it with the latest version (see below). The `Idempotency-Key` header is built from the order key, the version and the re-run count, for example `grab:123-CYNKLPCVRN5:v2:r0`.
   - Every retry of the same version sends the same key.
   - An edit or a re-run gets a new key. A re-run sends the same stored payload, but the POS may have saved its answer under the old key and would replay it. After a fix in our mapping code, the body sent can also differ, and many idempotency stores refuse a reused key with a different body.
   - **The update after a 409 sends the run's key plus `:update`**, as in `grab:123-CYNKLPCVRN5:v2:r0:update`, because it's a different request from the create. The lookup between them is a read and sends no key. A run repeated after a crash sends the same two keys, so the POS replays its saved answers.
7. **Write the result in one transaction**: the `ProcessingResults` row, the order's new status, the breaker, any outbox rows, and clearing the lease. The write applies only while the lease is still this processor's. If a newer version arrived during the call, the write records the result and the breaker effect but leaves the status alone, because the edit's own message will sync the newer version.
8. **Send** the new outbox rows, **complete** the Service Bus message, then run the sweep.

**Only one processor works on an order at a time.**
- **Why a lease is needed:** each Service Bus message has its own lock. Two messages for one order, such as an order and its edit, could otherwise call the POS at the same time. Whichever call landed last would win, and that could be the older version.
- **How it works:** the lease is a time stored on the order row. Messages for the same order take turns, and different orders never wait for each other.
- **How long it lasts:** longer than everything one run can do between its claim and its result write, which after a 409 includes a lookup and an update as well as the create. And shorter than the Service Bus message lock. So when Service Bus redelivers after a crash, the crashed processor's lease has already expired.
- **No watcher:** nothing monitors the lease. It's read only when a message for that order arrives.

**The POS itself is the main guard against a second POS order.**
- The POS rejects a duplicate external order ID with 409.
- **A 409 proves the order exists, not which version the POS holds.** So the processor looks up the existing POS order, updates it with the latest version, and marks the order `COMPLETED` only once the update succeeds.
  - Without that update, the POS could keep an older version: the POS saves v1 but replies 500 before confirming, then an edit arrives, and the create of v2 gets 409.
  - When the 409 is only a retry of the same version, the update sends the same content and changes nothing.
- The idempotency key is only a second layer, because not every POS supports one, and keys usually expire after about a day.

### 7. Classifying results: did the POS answer?

Two counters keep our own failures apart from the POS's failures:
- **Service Bus's delivery count** covers *our* failures: an exception before any POS response, such as SQL or Key Vault being unreachable, a crash or a lost lock. Service Bus redelivers the message. After the maximum delivery count, the message is dead-lettered and an alert fires. The order's attempts aren't touched.
- **The order's attempt count** covers the *POS's* tries at the order. It counts every POS answer about the order, success included, so "completed on try 3" reads as 3. It doesn't count a busy POS (429), a setup problem (401/403), or a run that didn't call the POS. The order becomes `FAILED` when a failed try brings the count to the limit.

| Result | Status | Uses an attempt? | Breaker |
|---|---|---|---|
| 2xx | `COMPLETED` | Yes | Resets |
| 409 | Look up the existing POS order and update it with the latest version. `COMPLETED` once the update succeeds; otherwise the update's own result applies. | Yes, once for the whole run | Resets |
| 5xx, timeout, no connection | `RETRY_SCHEDULED` (`POS_ERROR`, `TIMEOUT`, `POS_UNREACHABLE`); `FAILED` once attempts run out | Yes | Counts towards opening |
| 429 | `RETRY_SCHEDULED` at `Retry-After` plus jitter (`RATE_LIMITED`) | No | Not counted |
| 401/403, store not mapped, POS key missing | `REQUIRE_SETUP` | No | Not counted |
| 400 or 422 | `REJECTED` on the first attempt (`POS_REJECTED`) | Yes | Not counted |
| Mapping error, so no call was made | `REJECTED` | No | — |
| Breaker open, so no call was made | `RETRY_SCHEDULED` (`POS_UNAVAILABLE`), for after the next health check plus jitter | No | — |
| Exception before any POS response | Unchanged. Service Bus redelivers. | No | Not counted |

- **No connection is `POS_UNREACHABLE`, apart from `POS_ERROR`.** The address wasn't found, the connection was refused, or the secure handshake failed ([`HttpRequestError`](https://learn.microsoft.com/dotnet/api/system.net.http.httprequesterror)). The POS never saw the order, and the cause is often our own setting, so support needs a different answer. A reply that breaks after connecting stays `POS_ERROR`.
- **A timeout uses an attempt**, because the POS may have created the order anyway. The retry then gets a 409, updates the existing POS order with the latest version, and completes.
- **A 404 stays `POS_ERROR`.** On a create or update it means our POS address is wrong, which the deploy's live check shows at once, and the catalog lists it as a likely cause. A 404 on a lookup after a 409 means the order isn't there, and is handled as such.
- **A 400 is treated like 422.** The POS refused the order as malformed or invalid, so retrying can't help ([S5](../../product/prd.md#s5)).
- **A 429 uses no attempt.** The POS is healthy but busy, and throttling while a backlog drains mustn't wear down valid orders.
- **"POS key missing"** means Key Vault answered "not found". Key Vault being unreachable is our failure, not a missing key.
- **Retries use exponential backoff with jitter, over minutes rather than hours.** The breaker absorbs outages, so the attempts only need to cover the odd failure while the POS is otherwise healthy, and a genuinely broken order reaches an engineer quickly. Each retry is a scheduled message written through the outbox, never an abandoned message.
- **One POS call per processor run**, plus one follow-up update after a 409. The POS's HTTP client has a per-call timeout and nothing else: no in-process retry and no circuit breaker. For example, it doesn't use `AddStandardResilienceHandler()`, which adds both by default ([HTTP resilience](https://learn.microsoft.com/dotnet/core/resilience/http-resilience)).
  - Retries happen only as scheduled messages, so every try gets its own `ProcessingResults` row with its own response.
  - The breaker lives only in SQL, shared by every instance.
  - Retrying in two places would multiply calls and hide failures.

### 8. Order statuses

A status changes only when **a person would act differently**. *Why* something happened goes in a separate reason field, holding an error-catalog code. So one status, such as `RETRY_SCHEDULED`, can carry "POS unavailable", "timeout" or "rate-limited".

| Status | Meaning | Who acts next | Final? |
|---|---|---|---|
| `RECEIVED` | A new order or an edit is stored, and its message isn't confirmed on the queue yet | The webhook's send, or the sweep | No |
| `QUEUED` | Its message is on its way to the processor | Processor | No |
| `RETRY_SCHEDULED` | The next try is set for `NextTryAt`, and the reason says why | System | No |
| `COMPLETED` | The POS has the latest version | Nobody | Yes, until an edit arrives |
| `REJECTED` | The order's data is invalid (400 or 422, mapping error, unmapped item), so retrying can't help | An engineer fixes the cause, then re-runs it | Waits for a person |
| `REQUIRE_SETUP` | The store's setup is incomplete: not mapped, POS key missing, or the POS rejects our key | Support finishes the setup, then the system releases the order | Waits for setup |
| `FAILED` | The attempts ran out while the POS was otherwise answering | An engineer investigates, then re-runs it | Waits for a person |

```mermaid
stateDiagram-v2
    state result <<choice>>
    [*] --> RECEIVED: webhook saves the order
    RECEIVED --> QUEUED: send confirmed
    RECEIVED --> result: message arrived first
    QUEUED --> result: processor call
    RETRY_SCHEDULED --> result: next-try time
    result --> COMPLETED: 2xx or 409
    result --> RETRY_SCHEDULED: POS error, timeout, 429 or breaker open
    result --> REJECTED: invalid data
    result --> REQUIRE_SETUP: store setup incomplete
    result --> FAILED: attempts used up
    REJECTED --> QUEUED: re-run after a fix
    FAILED --> QUEUED: re-run
    REQUIRE_SETUP --> QUEUED: setup fixed
    COMPLETED --> RECEIVED: edit arrives
```

The diamond is the processor's result write, not a status. An edit moves an order back to `RECEIVED` from any status, but only the `COMPLETED` case is drawn.

- **Stuck is derived, never stored**, because a component that has stalled can't report itself.
  - An order is Stuck when its next step is overdue: it has been `RECEIVED` or `QUEUED` for longer than a margin, or it's `RETRY_SCHEDULED` past `NextTryAt` plus a margin.
  - Both margins are longer than the lease, so an order whose processor crashed shows as Stuck under its existing status.
  - A simpler rule such as "older than the retry window" doesn't work, because a valid order may correctly wait for hours behind an open breaker.
- **An edit re-queues the order from any status**, and resets its attempt count.
- **A re-run or a setup release sets `QUEUED` in the same transaction as its outbox row**, and resets the attempt count. Setting it straight away, rather than after the send, lets the processor claim the order even if the message arrives before the sender has marked the row as submitted.
- **`FAILED` orders live in SQL, not in the dead-letter queue.** The dead-letter queue holds only our own infrastructure failures.

### 9. Automatic recovery

**POS outage: a circuit breaker per POS store**

- **Opening.** The breaker opens after repeated "POS down" results (5xx, timeout, connection refused) for one store. Opening it writes a **health check** outbox row, which carries the key of the order whose failure opened the breaker.
- **While it's open,** the processor doesn't call that store's POS. It reschedules each order for after the next health check, with jitter, and uses no attempt.
- **The health check** looks up its order in the POS.
  - Any answer other than a 5xx or a timeout means the POS is up, and the breaker closes.
  - Otherwise the next health check is scheduled, with backoff.
  - Health checks don't sync their order, so they write no `ProcessingResults` row. The breaker row and the trace record them.
- **After it closes,** waiting orders wake at their own spread-out times. The processor's concurrency limit (`maxConcurrentCalls`) caps the load on the POS while the backlog drains.
- **The breaker belongs to the POS store, not the platform store.** A store selling on Grab and foodpanda has one POS, so it has one breaker.

**Store setup: `REQUIRE_SETUP` orders are released automatically**

- **When setup is saved through the admin API** (a platform store link or a POS key), the same transaction releases the parked orders that the setup fixes: it writes their outbox rows and sets them to `QUEUED`.
- **When any order for the store reaches `COMPLETED`,** the store's other parked orders are released. This covers fixes made outside our API, such as a key rotated directly in Key Vault.
- **The daily sweep** tries one parked order per store. If that order completes, the rule above releases the rest.

**Our own failures**

- Dead-lettered messages fire an alert. One admin command re-queues those orders through the outbox and removes their dead-letter messages.
- A `CanNotDelete` lock on the Service Bus namespace guards against deleting the queue. The owner added it by hand, because only Owner and User Access Administrator can create locks and the deployer is neither ([Learn](https://learn.microsoft.com/azure/azure-resource-manager/management/lock-resources#who-can-create-or-delete-locks)).
- If the queue is lost anyway, SQL still has every order. The portal and the daily check show them as Stuck, and the same admin command sends them again.

**Re-run**

- Re-run is an admin command for `REJECTED` and `FAILED` orders, and it's never automatic ([PRD §7.3](../../product/prd.md#73-re-run)).
- It takes a list of order keys, re-checks each order's status, and re-runs it from the stored raw payload.
- It increments the re-run count, so the POS call gets a new idempotency key ([ADR-0014 §4](../ops-portal/0014-ops-portal.md#4-re-runs-go-through-the-order-planes-admin-endpoint)).

### 10. Alerts

All alerts are free metric alerts.

| Signal | What it means |
|---|---|
| `ScheduledMessages` stays high for more than 5 minutes | Orders are waiting on retries or on a POS that's down. Active messages stay low during an outage, because the waiting orders are scheduled. |
| `DeadletteredMessages` is above 0 | Our side is failing |
| `ActiveMessages` on the `daily-check-alerts` queue is above 0 | The daily check found Stuck orders or a high failure rate |
| Function failures | Includes failed sweeps and a failed daily check, so orders stuck in `RECEIVED` raise an alert within minutes. Flex Consumption has no platform metric for failed executions ([Learn](https://learn.microsoft.com/azure/azure-functions/monitor-functions#analyze-monitoring-data)), so this alert watches Application Insights' standard `requests/failed` metric for the role `order-plane` ([Learn](https://learn.microsoft.com/azure/azure-monitor/app/metrics-overview#failed-requests-requestsfailed)). For HTTP functions it also counts 4xx answers other than 401. |

There's no real-time alert for each `FAILED` or `REQUIRE_SETUP` order. The portal lists them, and the daily check alerts on Stuck orders and on high failure rates ([PRD ORD-6](../../product/prd.md#71-order-plane)).

**How the daily check alerts at $0.** It sends one message with its counts to the `daily-check-alerts` Service Bus queue, and a metric alert fires on that queue's active messages. The message expires after 12 hours, which clears the alert. A custom metric would need Application Insights, and a direct e-mail would need a paid e-mail service ([M2](../../superpowers/order-plane/specs/2026-12-10-m2-recovery-design.md#approaches)).

### 11. Data model

The relay database has eight tables, in two groups. Each one exists because its rows count something different. Their columns, types, keys and indexes, the diagram, and the portal's read objects are in the [data model](../../architecture/data-model.md).

| Table | One row per | Do rows change? | Why it's a separate table |
|---|---|---|---|
| `PosCustomers` | POS customer (merchant) | Changed by the admin | Its name and number, kept once. The number names its POS key in Key Vault. |
| `PosStores` | POS store | Changed by the admin | Its owner and name, kept once, however many platforms it sells on |
| `PlatformStores` | Store on one platform | Changed by the admin | How an order finds its POS store (§6 step 2) |
| `PosStoreBreakers` | POS store | Yes, by the processor | The breaker (§9). Runtime state, kept apart from setup. |
| `Orders` | Order | Yes. It's the only order table whose rows change. | The current state: status, lease, next try, and the POS store and customer it was processed for |
| `OrderVersions` | Payload the platform sent | Never | Catches duplicates and late edits, gives "latest version wins", and keeps the raw payload for re-runs |
| `OutboxMessages` | Message to send | Only its send fields | The transactional outbox (§5). It also feeds the order panel's queued, retry and re-run entries. |
| `ProcessingResults` | Processor run that reached a result | Never | The order panel's timeline and the evidence pack ([PRD OPS-5, OPS-6](../../product/prd.md#72-ops-portal-page)), including results reached without calling the POS |

**Rules for the data model**

- **Insert-only is enforced by permissions.** The order plane's identity has no `DELETE` anywhere and is denied `UPDATE` on `OrderVersions` and `ProcessingResults`, so a stray update fails instead of rewriting history. Duplicate detection and the evidence pack both depend on stored rows never changing.
- **No table stores people.** Who re-ran an order lives only in the ops database's audit entries ([ADR-0022 §4](0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready)).
- **The portal reads these tables only through the read-only `ops` schema** ([ADR-0014 §3](../ops-portal/0014-ops-portal.md#3-reads-come-straight-from-the-relay-databases-ops-views)).
- **Every number is configuration**: the backoff, the attempt limit, the breaker threshold, the health-check interval, the lease, the maximum delivery count and the Stuck margins. Tests and the demo can then compress hours into seconds.

## Options considered

The central choice was how an order gets from the webhook to the POS without being lost.

### Option A: Save with an outbox row, send after the commit, sweep on demand (chosen)

| Dimension | Assessment |
|---|---|
| Complexity | Medium: an outbox table, a sweep function and a Storage queue |
| Cost | $0. Nothing polls, so the database sleeps when idle. |
| Scalability | Enough for demo scale. Sends happen in parallel, one per writer. |
| Team familiarity | High: SQL transactions and the Service Bus SDK |

**Pros:**
- No order is lost.
- A 2xx tells Grab the truth.
- The database can sleep.
- Almost every message is sent within milliseconds.

**Cons:**
- If a sweep request is lost, an unsent row waits for the next processor run or the daily sweep. It shows as Stuck meanwhile.

### Option B: Classic outbox, where a relay polls the table

| Dimension | Assessment |
|---|---|
| Complexity | Low to medium |
| Cost | Breaks $0. Polling keeps the free database awake and uses up its allowance within days. Always-on SQL costs about $4.90 a month. |
| Scalability | Good |
| Team familiarity | High |

**Pros:**
- The textbook form.
- Every unsent row goes out within one polling interval.

**Cons:**
- Costs money.
- Every message waits for the next poll.

### Option C: Send to the queue first, reply, and let the processor save to SQL

| Dimension | Assessment |
|---|---|
| Complexity | Low |
| Cost | $0, and SQL sleeps more |
| Scalability | Good |
| Team familiarity | High |

**Pros:**
- The webhook never touches SQL.

**Cons:**
- There's no source of truth from the first moment.
- A lost message is a lost order.
- Re-runs depend on the dead-letter queue ([P1](../../product/prd.md#p1)).

### Option D: Save and send, and reply 5xx when the send fails (the original design)

| Dimension | Assessment |
|---|---|
| Complexity | Low |
| Cost | $0 |
| Scalability | Good |
| Team familiarity | High |

**Pros:**
- The simplest option.

**Cons:**
- It tells Grab we don't have an order that we do have. Grab may give up, the merchant may then enter the order by hand, and the kitchen cooks it twice.
- A deleted queue or a bug in the send would fail every order.

### Other alternatives

| Area | Option | Why not |
|---|---|---|
| Scope | Event-driven fan-out with topics and subscriptions | Widens the project, while the hard queue problems all live on the single path anyway. Fan-out stays possible later. |
| Scope | Event sourcing, CQRS | Not a fit for the problem |
| Scope | Streaming (Kafka, Event Hubs) | A log, not a work queue |
| Ingest | Reply first, save afterwards | An order is lost if anything fails after the reply |
| Ingest | Drop `RECEIVED` and write `QUEUED` at commit | Hides orders that never reached the queue |
| Ingest | Map the whole payload in the webhook | A mapping bug would turn good orders away before they're saved |
| Sending | Send from a SQL trigger (`sp_invoke_external_rest_endpoint`) | Runs inside the transaction. It can send and then roll back, it holds the order's locks during a network call, and a failed call fails the insert. |
| Sweep | Retry the send in a loop inside the webhook | Grab's 10 seconds run out, and the function stops when it replies |
| Sweep | A Service Bus scheduled message as the retry signal | Service Bus is what just failed |
| Sweep | A background delay inside the function | Flex Consumption can stop the instance |
| Sweep | Post a new, longer-delayed request when the sweep fails | The queue trigger already retries the same request, so both together multiply the copies |
| Duplicates | Look up the hash before inserting | Two copies can both pass the check |
| Duplicates | Hash the payload after parsing it into one fixed format | Needs the whole payload parsed in the webhook. A missed duplicate costs only one harmless update. |
| Duplicates | An in-memory cache of recent orders | Each instance has its own memory and the app scales to zero. Filled before the commit, it can drop Grab's retry after a failed commit. |
| Duplicates | Redis | Not free, and SQL is already the shared state |
| Duplicates | Service Bus duplicate detection | Standard tier only (about $9.81 a month), and it would drop legitimate edits, which reuse `orderID` |
| Ordering | Service Bus sessions keyed by `orderID` | Standard tier only, which breaks the $0 budget |
| Ordering | Version numbers in each message, discarding older ones | Still needs the full payload in every message, plus a check in two places |
| Concurrency | A `PROCESSING` status | Lasts one POS call, no person acts on it, and it repeats what the lease already says |
| Concurrency | No lease, relying on Service Bus redelivery | Doesn't stop two different messages for one order running at once |
| Concurrency | Hold a SQL row lock during the POS call | Keeps a transaction open across a network call, so an edit's write could block beyond Grab's 10 seconds |
| Concurrency | An idempotency key built from the order and version only | A re-run after a mapping fix would reuse the key with a different body |
| Retries | Service Bus's own retries (abandon until the maximum delivery count) | Wastes attempts on invalid data, mixes good and bad orders in the dead-letter queue ([P2](../../product/prd.md#p2)), can't pause during an outage, and dead-letters before SQL records why |
| Retries | One retry schedule lasting hours, with no breaker | Valid orders still fail after a long outage, and broken orders take hours to show up |
| Retries | Retry forever | A permanent fault mistaken for a temporary one would loop quietly |
| Statuses | A separate `WAITING_FOR_POS` status | Nobody acts differently than for `RETRY_SCHEDULED` |
| Recovery | Re-run `REJECTED` and `FAILED` orders automatically | Can loop on a permanent failure. A re-run is a person's decision. |
| Recovery | Export the dead-letter queue and re-run with scripts | Manual and error-prone ([P1](../../product/prd.md#p1)). Re-runs work from the raw payload in SQL instead. |
| Recovery | Release parked orders with a midnight timer | Orders would wait up to 24 hours |
| Recovery | An Event Grid trigger on Key Vault changes | Already covered by "any completed order releases its store's parked orders" |
| Recovery | A `HalfOpen` breaker state | The health check is a single message, so "open, next health check at X" already covers it |
| Data model | Only an outbox table, which the portal reads | One row per message, not per order. The order appears several times, and no row holds its status. |
| Data model | Outbox as a "send pending" column on `Orders` | Clearing the column races with a new edit setting it again, and the send history for the order panel would need another table |
| Data model | Only the latest payload, on `Orders` | A late retry of an older edit would overwrite a newer one |
| Data model | Only the platform's store ID on `Orders`, with the POS customer looked up whenever the portal reads | A store moved to another POS customer would take its past orders with it |
| Data model | The `json` type for the raw payload | Not raw: it drops whitespace, silently drops duplicate keys and can round numbers |
| Data model | The raw payload in Blob Storage, with a pointer in SQL (the Claim Check pattern) | A second system breaks the one-transaction save, adds a dependency inside Grab's 10 seconds, lets evidence be overwritten, widens access to customer data and drifts from SQL backups. Payloads are small, and lists never read them. |
| Data model | Processing results read from Application Insights | The portal would need a second data source, and logs can be sampled or expire |
| Data model | Breaker columns on `PlatformStores` | One POS store on two platforms would get two breakers |
| Database | Azure Database for PostgreSQL, for `SKIP LOCKED` polling | Free for 12 months only, then about $23 a month. Evaluated and reverted on 2026-11-28. |

## Trade-off analysis

Option A accepts a little machinery (an outbox table, a Storage queue, a sweep function) to get two properties that no other option gives together: a 2xx that tells Grab the truth, and a database that can sleep.
- **Option B** buys a bounded send delay with money.
- **Option C** buys a sleeping database with a window in which an order can be lost.
- **Option D** is the simplest, but it lies to Grab.

The same trade-off runs through the rest of this record. Correctness lives in **SQL constraints and conditional updates**: unique indexes, a lease, and "only while still `RECEIVED`". It doesn't live in broker features that Basic lacks, or in code that checks first and acts afterwards. The only price is a delay in a rare case (a lost sweep request), and that order stays visible as Stuck while it waits.

## Consequences

**Easier**

- No order is lost, and Grab is told the truth: a 2xx means we have the order.
- A POS outage of any length clears by itself. Engineers see only orders that fail while the POS is healthy, plus our own infrastructure failures.
- Orders for a store that is still being set up wait without failing, and flow within seconds of the fix.
- Service Bus Basic is enough, with no sessions, duplicate detection or transactions, so the queue costs cents a month.
- The order in which messages arrive doesn't matter.

**Harder**

- The processor has more moving parts: the lease, the breaker and the version check after each call. Scenario tests cover each one (S2–S4, setup release, our own failures).
- The processor always reads SQL before calling the POS. That's acceptable, because it wakes the database to record the result anyway.
- A lost sweep request delays an unsent order until the next processor run or the daily sweep.

**Revisit when**

- **Cancellations arrive** (a later phase): a cancellation becomes another stored version, so ordering needs no new mechanism.
- **A second platform goes live:** check how `PlatformStores` and `PosStoreBreakers` behave for one store sold on two platforms.
- **Traffic, or a paid database tier, makes polling affordable:** a polling relay would give a bounded send delay.
- **Payloads regularly pass about 1 MB, or the database's storage gets tight:** move large payloads to Blob Storage, possibly only those above a size limit. Payload sizes differ by order and platform, so the webhook logs a warning for any body over about 256 KB.

## Action items

1. [x] Write the schema from §11: exact types, indexes and the `ops` read objects, in the [data model](../../architecture/data-model.md).
2. [ ] Set the numbers: retry schedule, attempt limit, breaker threshold, health-check interval, lease and Stuck margins ([Q7](../../open-questions.md)).
3. [ ] Add scenario tests for:
   - the same edit delivered twice (done, M1 exit);
   - a late retry of an older edit (done, M1 exit);
   - an order and its edit processed at once (done, M1.12b);
   - a failed send recovered by the sweep;
   - setup release;
   - a create the POS saved without confirming (the mock POS's timeout), then an edit: the 409 path must leave the POS holding the edit (done, M1.12a).
4. [x] Build the mock POS with 409 for duplicate external IDs, a lookup by external order ID, an update endpoint, and random outcomes where a timeout saves the order first (M1.9). It has no idempotency-key store: it plays a POS without key support ([ADR-0021](0021-order-plane-testing.md)). Its failure-mode switches come with M2.
5. [x] Verify Grab's webhook retry policy: 4 attempts, about 50 seconds in all ([GrabFood FAQ](https://developer.grab.com/docs/grabfood/api/v1-1-3/#section/Order/What-is-the-retry-mechanism-if-the-Submit-Order-and-Push-Order-State-webhook-API-request-fails); what it means for S1: [PRD §8](../../product/prd.md#8-acceptance-scenarios)).
