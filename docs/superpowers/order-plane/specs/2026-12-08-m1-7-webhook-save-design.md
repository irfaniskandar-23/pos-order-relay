# M1.7 The webhook saves the order: design

- **Group:** order-plane
- **Builds on:** [ADR-0003 §2–4](../../../adr/order-plane/0003-order-plane.md#2-ingest-save-then-send), [ADR-0007](../../../adr/order-plane/0007-platform-adapters.md), [ADR-0022 §1 and §7](../../../adr/order-plane/0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect), [ADR-0026](../../../adr/order-plane/0026-order-plane-code-structure.md), the [data model](../../../architecture/data-model.md#order-tables), [M1.3](2026-12-07-m1-3-grab-token-check-design.md), [M1.6](2026-12-08-m1-6-relay-database-design.md)
- **Plan:** [M1.7 webhook save](../plans/2026-12-08-m1-7-webhook-save.md)

## Why

Grab's order is safe only once we've saved it. Until our 2xx, Grab's copy is the only copy ([ADR-0003 §2](../../../adr/order-plane/0003-order-plane.md#2-ingest-save-then-send)). This step builds the webhook up to the commit: the order, its raw payload and its outbox row, in one transaction. The send to the queue comes next.

## Goals

- **`POST /webhooks/{platform}/orders`** checks Grab's token, reads only the envelope, and saves the order, its version and an outbox row in one transaction. It replies 200 once that commits.
- **Every row of [ADR-0003 §3](../../../adr/order-plane/0003-order-plane.md#3-duplicate-deliveries)'s table behaves as written**: a new order, a resend, an edit, a repeated or older edit, an edit before its original. The unique indexes decide what's a duplicate, never a lookup.
- **The first real sign-in by the order plane's identity** to the live database, which proves M1.6's connection string.

## Not in M1.7

| Item | Why, and where it's picked up |
|---|---|
| Sending the outbox row to Service Bus, and `RECEIVED` → `QUEUED` (ADR-0003 §2 steps 5–6) | The `orders` queue isn't on Azure yet. M1.8 builds the queues adapter and the `OutboxSender`. Until then, rows wait unsent, and orders stay `RECEIVED`. A send can be late, never lost. |
| Sending an unsent row when a duplicate arrives (ADR-0003 §3) | Needs the sender: M1.8 |
| The sweep and its request | M2 Recovery |
| `StandardOrder` and `ToStandardOrder` ([ADR-0007](../../../adr/order-plane/0007-platform-adapters.md)) | The processor maps orders: M1.10 |
| A fake second adapter (ADR-0007 action item 3) | With the mapping, where it proves the most |
| Grab's retry policy ([V1](../../../open-questions.md)) | Already an open question; nothing here depends on it |

## Approaches

| | Approach | Trade-off |
|---|---|---|
| **Chosen** | **The ADR's shape: function → `IngestService` → ports for the adapter registry, repositories and transaction** | One port per outside system. The service reads like ADR-0003's steps and is tested with fakes. |
| | The function calls the `DbContext` directly | Breaks ADR-0026 §1: SQL outside `Adapters/Sql/`, logic in a function |
| | Save first, then send, in one PR | Needs Service Bus in Bicep, the queues adapter and the sender too: too much to read in one sitting |

## The design

### The door

- **Route `webhooks/{platform}/orders`, POST, anonymous** at the Functions level ([ADR-0022 §1](../../../adr/order-plane/0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect): App Service Authentication stays off; our code checks the token).
- **The Grab token check runs as worker middleware on the webhook function only**, before the request shape check, so a caller with no valid token learns nothing else. It uses M1.3's `GrabTokenCheck`.
  - A refusal is `401` or `403` with a `WWW-Authenticate` header ([RFC 6750 §3](https://www.rfc-editor.org/rfc/rfc6750#section-3)): `Bearer`; `Bearer error="invalid_token"`; or `Bearer error="insufficient_scope", scope="food.partner_api"`. The body is problem details, like every other refusal.
- **An unknown platform in the route gets `404`.** The adapter registry is keyed by platform code ([ADR-0007](../../../adr/order-plane/0007-platform-adapters.md)), and only `grab` exists. A second platform's token check comes with its adapter.
- **The body is read as UTF-8 text exactly as sent**, never parsed and re-serialized. Bytes that aren't valid UTF-8 get `400`, because they can't be valid JSON.

### Reading the envelope (Grab adapter)

`GrabAdapter.ReadEnvelope` reads only `orderID`, `merchantID`, `shortOrderNumber` and `featureFlags.isMexEditOrder` ([GrabFood API v1.1.3](https://developer.grab.com/docs/grabfood/api/v1-1-3), Submit order webhook).

| Body | Result |
|---|---|
| Not JSON, or not an object | Unreadable: `400` |
| `orderID` or `merchantID` missing, not a string, empty, longer than 64 characters, or not ASCII | Unreadable: `400`. The columns are `varchar(64)` for ASCII IDs ([data model](../../../architecture/data-model.md#data-types)). A value that can't be stored must not become a `500` that Grab retries forever. |
| `shortOrderNumber` missing, not a string, empty, longer than 32 characters, or not ASCII | Stored as `NULL`. It's only for people, and must never block an order ([data model](../../../architecture/data-model.md#dboorders)). |
| `featureFlags.isMexEditOrder` missing or not `true` | Not an edit |

The reason is logged; the body never is, because it holds customer data.

### Saving (IngestService and the SQL adapters)

Each save runs in **one transaction inside EF Core's execution strategy** ([ADR-0026 §2](../../../adr/order-plane/0026-order-plane-code-structure.md#2-data-access-with-ef-core)), so a dropped connection while the database wakes replays the whole unit.

| What arrives | Steps | Reply |
|---|---|---|
| Not an edit | Insert the order (`RECEIVED`) and version 1, then an outbox row `NEW_ORDER` | 200 |
| Not an edit, and the order exists | The order insert fails on `UQ_Orders_PlatformOrderId_Platform`: nothing is saved | 200 |
| An edit, and the order exists | Move it back to `RECEIVED` from any status: reason and next try cleared, attempts reset to 0, `StatusChangedAt` from the database's clock. Then insert version `MAX + 1` with `IsEdit = 1`, and an outbox row `EDIT`. | 200 |
| An edit with content already stored (repeat, or an older edit) | The version insert fails on `UQ_OrderVersions_OrderId_PayloadHash`: the whole transaction rolls back, so the status isn't touched | 200 |
| An edit, and the order doesn't exist yet | Saved as a new order: version 1 with `IsEdit = 1`, and an outbox row `NEW_ORDER` | 200 |
| An edit whose original is saved by another call at the same moment | The order insert fails on the unique key. The service runs the edit once more, and the second run finds the order. | 200 |
| The save fails for any other reason | Nothing is saved | 500 |

- **The edit's `UPDATE` comes first and locks the order's row**, so two edits take turns and `MAX(Version) + 1` is safe; `UQ_OrderVersions_OrderId_Version` is the backstop ([data model](../../../architecture/data-model.md#dboorderversions)).
- **The outbox body** is `{"platform","platformOrderId","platformShortOrderNumber","processingType"}` ([ADR-0003 §4](../../../adr/order-plane/0003-order-plane.md#4-messages-carry-identifiers-never-contents)). `TraceParent` is the current W3C trace ID, when there is one.
- **A body over 256 KB is saved, with a warning logged** ([ADR-0003](../../../adr/order-plane/0003-order-plane.md#consequences)).

### Code (ADR-0026 §1)

| Zone | Pieces |
|---|---|
| `Functions/Ingest/` | `WebhookFunction`: reads the route and body, calls the service, turns the outcome into 200, 400 or 404 |
| `Middleware/` | `GrabTokenMiddleware` |
| `Core/Ingest/` | `IngestService`, `InboundEnvelope`, `EnvelopeReading`, `IngestOutcome`, and the two "already stored" exceptions the repositories throw |
| `Core/Ports/` | `IPlatformAdapter`, `IPlatformAdapters` (the registry), `IOrderRepository`, `IOutboxRepository`, `IUnitOfWork` (the service's transaction, in the core's words) |
| `Core/Outbox/` | `OrderMessage` |
| `Adapters/Platforms/` | `Grab/GrabAdapter`, and `KeyedPlatformAdapters`, which finds an adapter among the keyed singletons |
| `Adapters/Sql/` | `OrderRepository`, `OutboxRepository`, `RelayUnitOfWork` |
| `Models/Queues/` | `OrderMessageDto`, the outbox body's shape |
| `simulators/GrabOrders/` | Grab-shaped sample orders for the tests ([ADR-0026 §4](../../../adr/order-plane/0026-order-plane-code-structure.md#4-tests)) |

### Tests ([ADR-0026 §4](../../../adr/order-plane/0026-order-plane-code-structure.md#4-tests))

| Level | What |
|---|---|
| Unit | The Grab adapter, one case per row of the envelope table. `IngestService`'s branches with fakes: each row of the save table. |
| Integration | The repositories against SQL Server: a new order and its defaults; a duplicate order; an edit from `RETRY_SCHEDULED` clears its fields; version numbering; a duplicate payload rolls the whole edit back; the outbox body passes its `CHECK`. |
| Scenario | Under Aspire, with a real token: a new order is saved once, a resend changes nothing, an edit adds version 2; no token gets 401 with `WWW-Authenticate`; an unreadable body gets 400; an unknown platform gets 404. |

## Decisions made in this design (the owner may change them)

- **An order first created by an edit gets a `NEW_ORDER` message.** The order is new to us, and the processor syncs every type except `HEALTH_CHECK` the same way. `IsEdit = 1` on version 1 still tells support the original came later.
- **IDs that don't fit their columns are unreadable (400)**, rather than a 500 Grab would retry forever.
- **The token check runs before the request shape check** on the webhook.
- **The reply to a saved order is 200 with no body.** Grab asks only for a 2xx.

## Left to the builder

- Fakes or hand-written stubs for the unit tests: hand-written, as the existing tests use none.
