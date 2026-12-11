# M1.8 The webhook sends its message: design

- **Group:** order-plane
- **Builds on:** [ADR-0003 §2–5](../../../adr/order-plane/0003-order-plane.md#2-ingest-save-then-send), [ADR-0026](../../../adr/order-plane/0026-order-plane-code-structure.md), [ADR-0008](../../../adr/general/0008-zero-cost-hosting.md), the [data model](../../../architecture/data-model.md#dbooutboxmessages), [M1.7](2026-12-08-m1-7-webhook-save-design.md)
- **Plan:** [M1.8 outbox send](../plans/2026-12-08-m1-8-outbox-send.md)

## Why

Since M1.7, every order waits in `RECEIVED` with an unsent outbox row. This step sends that row to the `orders` queue straight after the commit, marks it submitted, and moves the order to `QUEUED` ([ADR-0003 §2](../../../adr/order-plane/0003-order-plane.md#2-ingest-save-then-send), steps 5–7). The processor that reads the queue comes later; after this step the messages wait on the queue.

## Goals

- **After its commit, the webhook sends its order's unsent rows**, one message per row, then marks each one submitted and moves the order `RECEIVED` → `QUEUED`, only if it's still `RECEIVED`.
- **A resend of an order we already have sends that order's unsent rows** ([ADR-0003 §3](../../../adr/order-plane/0003-order-plane.md#3-duplicate-deliveries)), so a send that failed earlier gets another chance with Grab's retry.
- **A failed send never changes the reply.** The order is saved, so the webhook still replies 200; the row stays unsent with its failure count and last error.
- **The `orders` queue exists on Azure**, Service Bus Basic, and only the order plane's identity can send to it.

## Not in M1.8

| Item | Why, and where it's picked up |
|---|---|
| The sweep, its `sweep-requests` queue and the request a failed send posts (ADR-0003 §2 step 6, §5) | M2 Recovery, as [M1.7](2026-12-08-m1-7-webhook-save-design.md#not-in-m17) set out. Until then an unsent row waits for the next resend of its order. |
| Receiving from the queue (the processor) | Its own step. Messages wait on the queue meanwhile. |
| The queue's delivery count, lock duration and the alerts on `ScheduledMessages` and `DeadletteredMessages` ([ADR-0003 §10](../../../adr/order-plane/0003-order-plane.md#10-alerts)) | They describe receiving, so they come with the processor. Service Bus defaults until then. |
| The `CanNotDelete` lock on the namespace ([ADR-0003 §9](../../../adr/order-plane/0003-order-plane.md#9-automatic-recovery)) | The deployer can't create locks: that needs `Microsoft.Authorization/locks/*`, which only Owner and User Access Administrator have ([Learn](https://learn.microsoft.com/azure/azure-resource-manager/management/lock-resources#who-can-create-or-delete-locks)). The owner later added it by hand ([ADR-0003 §9](../../../adr/order-plane/0003-order-plane.md#9-automatic-recovery)). |
| Joining the send to the webhook's trace | `TraceParent` is empty until the worker's spans are wired ([Q17](../../../open-questions.md#to-decide)) |

## Approaches

| | Approach | Trade-off |
|---|---|---|
| **Chosen** | **The ADR's shape: `IngestService` calls an `OutboxSender` after its commit; the sender reads the order's unsent rows, sends each through a queues port, and writes the result through the repositories** | One more SQL read per call. One path serves a new order, an edit and a resend. |
| | Pass the new row's Id from the transaction to the sender | No extra read, but the execution strategy may replay the transaction, so the Id must be captured from the last attempt; and a resend has no row of its own, so it would need the read anyway |
| | Send inside the transaction, before the commit | Rejected by ADR-0003 (Other alternatives, "Send from a SQL trigger"): a send can happen and then roll back |

## The design

### After the commit (`IngestService`)

| Outcome of the save | Then |
|---|---|
| Saved (a new order, an edit, or an edit saved as the first version) | Send the order's unsent rows |
| Already stored (a resend, or a repeated or older edit) | Send the order's unsent rows. Usually there are none, and nothing is sent. |
| Unknown platform, unreadable | Nothing: no order was found or saved |

The reply follows only from the save, exactly as in M1.7 (200, 400, 404, or 500 if the commit failed).

### Sending (`OutboxSender`, in `Core/Outbox/`)

For each unsent row of the order, oldest first:

1. **Send** the row's body to the `orders` queue, with `MessageId` = the row's `Id` as text ([data model](../../../architecture/data-model.md#dbooutboxmessages)), content type `application/json`. If `ScheduledAt` is still in the future, it's sent as a scheduled message for that time; otherwise it goes now.
2. **If the send succeeds**, in one transaction: set `SubmittedAt` where it's still empty, and move the order `RECEIVED` → `QUEUED` where it's still `RECEIVED`. Both are conditional updates ([ADR-0026 §2](../../../adr/order-plane/0026-order-plane-code-structure.md#2-data-access-with-ef-core)), with times from the database's clock.
3. **If the send fails**, record it: `SendFailureCount + 1`, and `LastSendError` set to the error message, cut to 1,000 characters. Log a warning. Stop sending this order's other rows, since the queue just failed.
4. **Nothing the sender does reaches the reply.** Any failure after the commit is logged, and the webhook still replies 200. A cancelled request is the one exception: it stops, like any cancelled work.

- **Two calls may send the same row at once** (an order and its resend). Both messages go out with the same `MessageId`. The second `SubmittedAt` update finds nothing to change. A copy on the queue is harmless: ADR-0003 §3 lists queue duplicates among the copies the processor already absorbs.
- **The message carries no trace of its own.** The SDK stamps the current trace when there is one ([data model](../../../architecture/data-model.md#dbooutboxmessages), `TraceParent`).

### The send must fit in Grab's 10 seconds

ADR-0003 §2 step 5 caps the SDK's retries "so the reply still fits in 10 seconds". The SDK's defaults (3 retries, 60-second tries) don't ([Learn](https://learn.microsoft.com/azure/service-bus-messaging/service-bus-timeouts-retries#configure-retry-options)). The order plane uses, as configuration (`ServiceBus:Send:*`):

| Setting | Value | Why |
|---|---|---|
| `TryTimeout` | 3 seconds | A healthy send takes milliseconds |
| `MaxRetries` | 1 | One retry covers a blip; a longer outage is the sweep's job |
| `Delay` / `MaxDelay` | 0.5 / 1 second | |

Worst case: about 3 + 0.5 + 3 = 6.5 seconds after the commit. The save itself can be slow when the database wakes; that case already relies on Grab's retry ([ADR-0003 §2](../../../adr/order-plane/0003-order-plane.md#2-ingest-save-then-send)).

### Code (ADR-0026 §1)

| Zone | Pieces |
|---|---|
| `Core/Ports/` | `IOrderQueue` ("send this order message, now or at a time"), `IOutboxSender`. `IOutboxRepository` gains the unsent rows of an order, "submitted" and "send failed". `IOrderRepository` gains "queued if still received". |
| `Core/Outbox/` | `OutboxSender`, `PendingMessage` (a row to send: Id, order Id, body, scheduled time) |
| `Core/Ingest/` | `IngestService` calls `IOutboxSender` after its commit |
| `Adapters/Queues/` | `ServiceBusOrderQueue`: one `ServiceBusSender` for `orders`, made once |
| `Adapters/Sql/` | The new repository methods |
| `Extensions/` | `AddOrderQueue()`: the Service Bus client through Aspire's integration ([aspire.dev](https://aspire.dev/integrations/cloud/azure/azure-service-bus/azure-service-bus-connect/)), signed in with the app's user-assigned identity, with the retry settings above |

Lifetimes follow [ADR-0026 §5](../../../adr/order-plane/0026-order-plane-code-structure.md#5-wiring-dependency-injection): the queue adapter and its client are whole-app; the sender is per execution.

### Azure (`infra/main.bicep`)

- **A Service Bus namespace, Basic tier**, with the queue `orders` ([ADR-0008](../../../adr/general/0008-zero-cost-hosting.md): no monthly fee, cents per million operations). Local (SAS key) sign-in is turned off, as for storage ([ADR-0010](../../../adr/general/0010-security-boundaries.md)).
- **The order plane's identity gets Azure Service Bus Data Sender on the `orders` queue only**, the narrowest scope ([Learn](https://learn.microsoft.com/azure/service-bus-messaging/service-bus-managed-service-identity#assign-a-service-bus-role-to-the-managed-identity)). The processor's receive role comes with the processor.
- **App setting `ConnectionStrings__servicebus`** is the namespace's host name, `{namespace}.servicebus.windows.net`. With no key in it, Aspire's client signs in with the app's identity ([package readme](https://www.nuget.org/packages/Aspire.Azure.Messaging.ServiceBus#readme-body-tab)). The connection is named `servicebus`, with no hyphen, because a Linux app setting's name takes only letters, digits and `_` ([Learn](https://learn.microsoft.com/troubleshoot/azure/app-service/faqs-app-service-linux-new#other-questions)).
- **`Microsoft.ServiceBus` joins the providers `infra/bootstrap.ps1` registers.** The deployer sees only the resource group, so it can't register one; the owner runs it once before the first deploy.
- Locally, Aspire's emulator already has the `orders` queue; the AppHost passes its connection string to the order plane.

### Tests ([ADR-0026 §4](../../../adr/order-plane/0026-order-plane-code-structure.md#4-tests))

| Level | What |
|---|---|
| Unit | `OutboxSender` with fakes: each row sent, then marked; a failed send records the failure, stops, and doesn't throw; a failure while marking doesn't throw; a future `ScheduledAt` is sent for that time. `IngestService`: sends after "saved" and after "already stored", never after "unreadable". |
| Integration (SQL Server) | The unsent rows of an order, oldest first; "submitted" changes only an unsent row; "queued" moves only a `RECEIVED` order; "send failed" counts up and cuts the error to 1,000 characters. |
| Integration (Service Bus emulator) | The queue adapter sends a message with the row's `MessageId`, body and content type, and a scheduled one for its time. |
| Scenario | A new order ends `QUEUED` with its row submitted, and its message is on the queue. A resend doesn't send a second message. |

## Decisions made in this design (the owner may change them)

- **The send's retry settings** above, inside ADR-0003's "fits in 10 seconds".
- **A failed send stops the order's other rows**, since they'd fail the same way.
- **Data Sender is scoped to the queue**, not the namespace.

## Left to the builder

- How the fakes are written: by hand, as in M1.7.
