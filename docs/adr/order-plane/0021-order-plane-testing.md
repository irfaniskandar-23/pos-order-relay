# ADR-0021: Order plane: local tooling and testing

- **Status:** Accepted
- **Date:** 2026-12-02. Revised 2026-12-03: became the order plane's testing ADR, taking in the testing parts of [ADR-0009](../general/0009-local-development.md) and the Grab simulator. Revised 2026-12-06: the parked test ideas were accepted as the data model tests, and services gained unit tests with fakes ([ADR-0026](0026-order-plane-code-structure.md)). Revised 2026-12-08: the mock POS keeps its orders in memory and answers at random. Revised 2026-12-10: the switch key, and Azurite in the integration tests (M2). Revised 2026-12-17: the demo day is written straight to the database by `simulators/DemoData` (M5). Revised 2026-12-19: the Grab simulator's commands and tally, its run against Azure, and no tests of its own (M5). Revised 2026-12-28: the simulator also sends the daily orders.
- **Deciders:** Project owner

## Context

[ADR-0009](../general/0009-local-development.md) gives every developer and every test run a throwaway copy of the whole system. This ADR decides how the order plane is tested on top of that, and what stands in for its two outside parties, Grab and the POS.

Some behaviour only shows up with a real broker: locks, retries, dead-lettering after N deliveries, and re-runs. The acceptance scenarios S1 to S10 are defined in [PRD §8](../../product/prd.md#8-acceptance-scenarios), and the order plane's scenario tests are listed in [ADR-0003's action items](0003-order-plane.md#action-items).

## Decision

### Test levels

1. **Unit tests** cover the rules (failure classification, status changes), the platform adapters' mapping and the access checks, with no queue. They also cover each service's branches, with fakes in place of every piece that touches the outside world ([ADR-0026 §4](0026-order-plane-code-structure.md#4-tests)).
2. **Integration tests use Testcontainers** to start the Service Bus emulator, SQL Server and the Queue Storage emulator (Azurite, for sweep requests) in Docker for each run, both locally and in CI.
3. **Scenario tests** run the acceptance scenarios against the whole system started by Aspire, sending orders built by `simulators/GrabOrders`, the builder the Grab simulator uses.

The commands, and the emulators' limits, are in [developer-experience.md](../../engineering/developer-experience.md#test-layers).

### Stand-ins for Grab and the POS

- **The Grab simulator is a small console tool in `simulators/`** ([ADR-0024](../general/0024-monorepo-layout.md)), with no UI. It's never deployed.
  - It gets a token the way Grab does ([ADR-0022 §5](0022-order-plane-security.md#5-the-simulators-secret)), builds Grab-shaped orders, and sends them to the webhook, one scenario per command, in any order: a burst, a resend, an edit followed by an older edit, an invalid order, or orders the POS always fails.
  - It also turns the mock POS's outage switch on and off, wakes the database through `/health/ready`, and tallies the orders it sent at the mock POS ([SM-2](../../product/prd.md#9-success-metrics)).
  - Orders use the seeded demo stores' IDs and menu items, so they don't all end up `REQUIRE_SETUP` or `REJECTED`. Only the customers, quantities and times vary.
  - The tests use the same order builder, `simulators/GrabOrders`, so Grab's payload shape exists in one place.
  - It runs when asked, and `aspire run` doesn't start it. The demo script, `simulators/demo.ps1`, tells the story and calls the simulator, against the local stack or Azure ([demo](../../engineering/demo.md#the-outage-script)). For Azure it reads the addresses and secrets with the presenter's `az login`, so nothing about Azure is committed.
  - A `.http` file next to it sends a single request by hand.
  - Its `daily` command sends the live system's [daily orders](../../superpowers/general/specs/2026-12-28-daily-orders-design.md) from a scheduled workflow. The day's mix of orders has unit tests, because no one watches those runs.
  - It has no automated tests of its own: the scenarios it sends are the acceptance scenarios, already tested. A local run of `demo.ps1` proves it.
- **The demo day is written straight to the relay database by `simulators/DemoData`**, a console tool that's never deployed ([M5 design](../../superpowers/general/specs/2026-12-17-m5-demo-day-design.md)).
  - A day sent through the webhook would all be received "now", and Retrying and Stuck orders would move on within seconds. Written as rows, a day runs from morning to evening and every status stays on the page.
  - The rows are what the order plane itself writes: versions, outbox messages and one result per POS try. Payloads come from `simulators/GrabOrders`.
  - The owner regenerates it with a manual workflow live ([ADR-0025 §4](../general/0025-ci-cd-and-deployment.md#4-deploy-only-what-changed)), and with Start in the Aspire dashboard locally.
- **The mock POS is an ASP.NET Core minimal API that keeps its orders in memory** ([architecture §4.2](../../architecture/architecture.md#42-components), [M1.9 design](../../superpowers/order-plane/specs/2026-12-08-m1-9-mock-pos-design.md)). The project shows the order plane's handling, so the POS is only a mock: random but honest.
  - **Random:** a new create or an update succeeds, fails with 500, or times out, by weighted odds. A timeout saves the order first, as a real POS can. Item codes force the outcome, so a test never passes by luck.
  - **Honest:** a create of an order it already has is always 409, the order plane's main guard against a second POS order ([ADR-0003 §6](0003-order-plane.md#6-processing-an-order)).
  - It ignores `Idempotency-Key`, so it plays a POS without key support: the hardest one the order plane must handle.
  - Its failure-mode switches let the tests and the demo cause each failure on purpose ([PRD DEMO-2](../../product/prd.md#76-demo-data-and-failure-modes), [M2](../../superpowers/order-plane/specs/2026-12-10-m2-recovery-design.md#the-failure-mode-switches)). They can be scoped to one POS customer, so a scenario test's switch never breaks another test.
  - **The switches are protected by a switch key**, separate from the POS keys, sent in an `X-Switch-Key` header. Live, it's a Key Vault secret that App Service reads, like the POS keys. With no key set, the switches don't exist. A POS key can't flip a switch, and Entra sign-in would be more than a stand-in needs.
  - **Rejected: its own database.** A second app's worth of tables for a stand-in. In memory, F1's sleep makes it forget its orders, which a mock accepts.

### Data model tests

These integration tests run against SQL Server in Testcontainers, and guard the [data model](../../architecture/data-model.md)'s rules. They were parked during its review and accepted on 2026-12-06.

| Test | What it guards | Raised at |
|---|---|---|
| **Matching columns have one type and one collation in every table.** A query on `sys.columns` fails the build if, for example, `OrderId` or `PosStoreId` differs between tables. | Joins never need a hidden conversion (`CONVERT_IMPLICIT`), which can stop an index being used | [Keys and relationships](../../architecture/data-model.md#keys-and-relationships) |
| **Every value of a C# enum is accepted by its `CHECK`**, for `Orders.Status` and `OutboxMessages.ProcessingType` | The enum and the database's list can't drift apart | [`Orders`](../../architecture/data-model.md#dboorders), [`OutboxMessages`](../../architecture/data-model.md#dbooutboxmessages) |
| **Each update of a setup row moves `UpdatedAt`** | No `UPDATE` forgets the column, since there's no trigger | [Times and row timestamps](../../architecture/data-model.md#times-and-row-timestamps) |
| **`Orders.PosOrderId` is set once and never changed** | An edit updates the same POS order; a `CHECK` can't compare with the previous value | [`Orders`](../../architecture/data-model.md#dboorders) |
| **One test per allowed status move, and tests that other moves are refused** | The state machine in [ADR-0003 §8](0003-order-plane.md#8-order-statuses) | [`Orders`](../../architecture/data-model.md#dboorders) |
| **Duplicate handling treats both error 2627 and error 2601 as "already stored"** | A `UNIQUE` constraint raises 2627, and a unique index raises 2601 | [`PlatformStores`](../../architecture/data-model.md#dboplatformstores) |
| **The webhook stores the body untouched**: `HASHBYTES('SHA2_256', RawPayload)` equals the hash of the bytes sent, for a payload with Chinese characters | No parsing or re-serializing before the save, and no `varchar` parameter turning characters into `?` ([DBA notes](../../architecture/data-model.md#dba-notes)) | [`OrderVersions`](../../architecture/data-model.md#dboorderversions) |
| **The check constraints refuse impossible states**: a reason, next try, synced version or POS order ID that contradicts the status; a result whose columns don't fit its `PosCall`; an open breaker with no health-check time | The rules tying columns to a status or state | [`Orders`](../../architecture/data-model.md#dboorders), [`ProcessingResults`](../../architecture/data-model.md#dboprocessingresults), [`PosStoreBreakers`](../../architecture/data-model.md#dboposstorebreakers) |

## Options considered

### Option A: A real broker in a container for each run (chosen)

| Dimension | Assessment |
|---|---|
| Complexity | Medium: Docker and Testcontainers |
| Cost | $0 |
| Scalability | Each run is isolated, so parallel runs can't collide |
| Team familiarity | Medium |

**Pros:**
- Real broker behaviour: locks, delivery counts and dead-lettering.
- The same tests run on the laptop and in CI.

**Cons:**
- Docker Desktop is required.
- The emulator has no managed identity, metrics or alerts.

### Option B: In-memory fakes instead of the emulator

| Dimension | Assessment |
|---|---|
| Complexity | Low |
| Cost | $0 |
| Scalability | Fast |
| Team familiarity | High |

**Pros:**
- Millisecond tests.

**Cons:**
- Can't prove broker behaviour: locks, delivery counts and dead-lettering.

### Other alternatives

| Option | Why not |
|---|---|
| Sending orders by hand (Postman or a `.http` file) | Fine for one order, but it can't send a burst, and automated tests can't click buttons. A `.http` file is still kept for one-off requests. |
| A PowerShell script that builds the orders' JSON | The tests are C# and need the same orders, so Grab's payload shape would exist twice and drift apart |
| A simulator with its own UI | A third app to build and keep working. The ops page and the Aspire dashboard already show what happened. |
| Starting the simulator with `aspire run` | It sends orders only when asked, so it would have nothing to do while running |

## Trade-off analysis

Option A costs a Docker dependency and some start-up time per integration run. In return it gives the one thing fakes can't: proof that broker behaviour (locks, delivery counts, dead-lettering) works as the order plane assumes. Most logic is still plain code covered by fast unit tests. One C# simulator keeps Grab's order shape in one place for the tests, the demo and manual runs.

## Consequences

- **Easier:** the tests and the demo send the same orders, and the same tests run on the laptop and in CI.
- **Harder:** identity and alerting can only be verified in Azure.
- **Revisit when:** the CI pipeline is set up and the scenario tests' duration on GitHub-hosted runners is known ([measured](../../engineering/developer-experience.md#continuous-integration)).

## Action items

1. [ ] Create a Testcontainers fixture shared by the integration tests.
2. [x] Build the Grab simulator and `simulators/GrabOrders`, the order builder it shares with the tests (M5).
3. [x] Measure the scenario tests' duration and reliability on GitHub-hosted runners: about 2½ minutes for the job, green twice ([measured](../../engineering/developer-experience.md#continuous-integration)).
4. [x] Decide how the mock POS's failure-mode switches are protected: a switch key (M2).
5. [x] Accept, change or drop each parked idea before M1: all accepted, as the [data model tests](#data-model-tests).
6. [ ] Write the data model tests with the first migration ([ADR-0026](0026-order-plane-code-structure.md#action-items)).
