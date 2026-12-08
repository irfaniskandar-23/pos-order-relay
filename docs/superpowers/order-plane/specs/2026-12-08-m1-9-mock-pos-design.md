# M1.9: the mock POS

**Milestone:** [M1 Orders flow](../../../product/prd.md#phase-1-milestones). **Approach chosen by the owner:** 2026-12-08, random but honest.

## Why

The project shows the **order plane's** handling: the outbox, retries, the lease and the statuses ([ADR-0003](../../../adr/order-plane/0003-order-plane.md)). The POS only has to give it something to handle. The owner's words: the mock POS "is supposed to be a mock", so it answers with **random outcomes**, not a second app's worth of logic.

It must still be **honest** in two places, because the order plane's guarantees rest on them:
- **409 means "I already have this order".** It's the order plane's main guard against a second POS order ([ADR-0003 §6](../../../adr/order-plane/0003-order-plane.md#6-processing-an-order)), and how [S3](../../../product/prd.md#s3) is proven. A random 409 would send the processor looking up an order that doesn't exist.
- **Tests choose their outcome.** A scenario test can't pass by luck.

## Goals

- `simulators/MockPos` creates, updates and looks up orders, with random outcomes for creates and updates.
- `shared/PosApi` holds the POS API's records, which the processor will use too ([ADR-0024](../../../adr/general/0024-monorepo-layout.md)).
- In Azure, the mock POS reads its POS key from Key Vault.

## Not in M1.9

| Topic | Where it goes |
|---|---|
| A menu check: an unknown item gets 422, and the order becomes `REJECTED` | M2, with the failure-mode switches ([PRD DEMO-2](../../../product/prd.md#76-demo-data-and-failure-modes)) |
| Failure-mode switches, and how they're protected ([Q5](../../../open-questions.md#to-decide)) | M2 |
| Mapping a Grab order to the POS request | M1.10 |
| The processor, which calls the mock POS | M1.11 onwards |

## Approaches

| Approach | Trade-off | Chosen? |
|---|---|---|
| **Random but honest:** random 201, 500 or timeout for creates and updates; orders kept in memory, so a repeat create gets a true 409; tests force their outcome | Little code, shows retries live, and the tests stay predictable. A sleeping F1 app forgets its orders (see below). | **Yes** |
| Fully random, 409 included | The least code, but a random 409 tests a case no real POS produces, and S3 can't be proven | No |
| A database of orders, menus and stored idempotency answers (the earlier design) | Behaves like a real POS, but it's a second app to build and run, for a stand-in | No |

## Design

### The POS API (`shared/PosApi`)

Every request carries the customer's POS key in **`X-Api-Key`** ([ADR-0022 §3](../../../adr/order-plane/0022-order-plane-security.md#3-processor--pos-the-poss-contract)). `Idempotency-Key` is accepted and ignored, so the mock plays a POS without key support. That's the hardest POS the order plane must handle, because the key is "only a second layer" ([ADR-0003 §6](../../../adr/order-plane/0003-order-plane.md#6-processing-an-order)). It also means a timeout's retry goes through 409 → look-up → update. The processor still sends the key.

| Call | Answers |
|---|---|
| `POST /orders`, body: the external order ID, the store and the lines | 201 with the POS order ID · 409 with the existing POS order ID · 500 with an error · a timeout · 401 |
| `GET /orders/{externalOrderId}` | 200 with the order · 404 · 401 |
| `PUT /orders/{posOrderId}`, body as for `POST` | 200 · 500 · a timeout · 401 |

A line is an item code, a quantity and a unit price. The records end in `Dto`, because they cross the wire ([code style](../../../../.claude/rules/code-style.md)). More fields come with the Grab mapping if it needs them.

### Outcomes

- **A create of an order it already has always gets 409**, with no dice, for the same customer and external order ID.
- **A new create, or any update, rolls the dice**, weighted by configuration (`MockPos:Odds:Success`, `Error`, `Timeout`):
  - **Success:** the order is saved; 201, or 200 for an update.
  - **Error:** nothing is saved; 500 with `{"error": "..."}`.
  - **Timeout:** the order **is saved**, then the reply waits `MockPos:TimeoutDelay` before it's sent. This is the real case ADR-0003 plans for: the POS created the order, the caller gave up, and its retry gets 409.
- **The item code forces the outcome.** An order with a line `mock-pos-error` always errors, and `mock-pos-timeout` always times out. A test, or the demo, picks the outcome by what's on the order.
- **Odds by place.** Locally and in the tests (the AppHost): 100% success and a 2-second timeout, so only forced outcomes fail. In Azure: 80% success, 10% error, 10% timeout, with a 30-second timeout.

### Memory, and F1's sleep

- Orders live in memory, by customer and external order ID.
- **A POS order ID is a random number** from 100,000 upwards, never a counter. A counter would restart after a sleep and repeat numbers the relay already stores, which are unique per customer ([data model](../../../architecture/data-model.md#dboorders)).
- **F1 unloads an idle app** ([ADR-0008](../../../adr/general/0008-zero-cost-hosting.md)), so the mock forgets its orders. Two rules keep that harmless:
  - **An update of a POS order it doesn't know is accepted.** The mock saves it as given. An edit after a quiet spell then still works.
  - After a sleep, a create of an order made before the sleep gets 201, not 409. The relay keeps the POS order ID it already has, so it never sends that create again for the same order. This is accepted for a mock.

### Keys

- The valid keys are configuration under `PosKeys` (`PosKeys:1042` = the key), the same names the processor reads ([ADR-0022 §3](../../../adr/order-plane/0022-order-plane-security.md#3-processor--pos-the-poss-contract)). The key that matches says which customer is calling. No match gets 401.
- **Locally**, the AppHost sets `PosKeys:1042` on both the mock POS and, later, the order plane.
- **In Azure**, `PosKeys__1042` is a Key Vault reference ([Learn](https://learn.microsoft.com/azure/app-service/app-service-key-vault-references)). The mock POS gets a system-assigned identity with **Key Vault Secrets User** on the vault. `infra/secrets.ps1 -Action PosKey -PosCustomerId 1042` creates the key once; **the owner runs it before the merge.**
- Customer 1042 is the data model's own example. The demo's merchants come in M5.

## Tests

Scenario tests (`aspire/ScenarioTests/MockPosTests.cs`) call the running mock POS directly:
- A new order gets 201, and the same order again gets 409 with the same POS order ID.
- A look-up finds a created order; an unknown one gets 404.
- An update gets 200, including for a POS order the mock doesn't know.
- A wrong or missing key gets 401.
- `mock-pos-error` gets 500 and saves nothing; `mock-pos-timeout` answers late, and the order is saved.

The mock is a stand-in, so it has no unit tests of its own ([ADR-0021](../../../adr/order-plane/0021-order-plane-testing.md)).

## Doc changes

The earlier decision was "its own database". These change first, in this PR ([CLAUDE.md](../../../../CLAUDE.md) rule 1):
- [ADR-0021](../../../adr/order-plane/0021-order-plane-testing.md): the mock POS bullet.
- [ADR-0008](../../../adr/general/0008-zero-cost-hosting.md): two databases, not three; and the sleeping mock POS forgets its orders.
- [architecture.md](../../../architecture/architecture.md): the databases row, the diagrams and the mock POS component.
- [data-model.md](../../../architecture/data-model.md): the `mockpos` database row goes.

## Left to the builder

The records' exact names; the error texts; how the dice pick a weighted outcome.
