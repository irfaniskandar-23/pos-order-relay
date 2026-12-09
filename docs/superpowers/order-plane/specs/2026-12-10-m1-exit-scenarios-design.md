# M1 exit: S1, S3 and S4 proven in CI

**Milestone:** [M1 Orders flow](../../../product/prd.md#phase-1-milestones), whose exit criteria are [S1](../../../product/prd.md#s1), [S3](../../../product/prd.md#s3) and [S4](../../../product/prd.md#s4) passing in CI. **Approved by the owner, 2026-12-10,** as one sensible way. **Chosen by the owner:** this PR holds the tests only. [V1 and V4](../../../open-questions.md#to-verify-during-the-build) follow in a second, docs-only PR.

## Why

CI already runs every scenario test on every pull request ([pull-request.yml](../../../../.github/workflows/pull-request.yml)). But the tests don't yet prove every clause of the three scenarios:

| Scenario | Already proven | Missing |
|---|---|---|
| S1 happy path | The order reaches the POS and ends `COMPLETED` | The reply arrives **within 10 seconds**, and **exactly one** POS order is made |
| S3 duplicate webhook | Ingest: a resend adds no version and sends no second message | End to end: after the resend, one result and one POS order |
| S4 edit | The edit updates the same POS order; an order and its edit at once ([M1.12b](2026-12-09-m1-12b-lease-reschedule-design.md)) | **The same edit again**, and **a late retry of an older edit**: the POS keeps the newest |

The design already handles all of it. The `OrderVersions (OrderId, PayloadHash)` unique index turns a repeated edit into "already stored" ([ADR-0003 §3](../../../adr/order-plane/0003-order-plane.md#3-duplicate-deliveries)). So this PR adds tests, not product code.

## Goals

- One scenario test per missing clause, named in plain words, with its S-id in the `///` line.
- The tests run in the existing `scenario-tests` CI job, with no change to the workflow.

## Not in this PR

| Topic | Where it goes |
|---|---|
| [V1](../../../open-questions.md#to-verify-during-the-build): Grab's webhook retry policy | The second M1 exit PR (docs only) |
| [V4](../../../open-questions.md#to-verify-during-the-build): Flex Consumption instance size, from latency measured in Azure | The second M1 exit PR. A local Aspire run can't show Azure's cold starts. |
| Product code | Only if a test finds a bug |

## Approaches

| Approach | Trade-off | Chosen? |
|---|---|---|
| **New tests in the Aspire scenario suite** | It already starts the whole system and already runs in CI | **Yes** |
| A separate test project or CI job for the acceptance scenarios | More setup, and it proves nothing the suite can't | No |
| Integration tests against SQL only | Fast, but S1, S3 and S4 are about what the POS ends up holding | No |

## Design

### Where the tests live

- **A new file, `aspire/ScenarioTests/AcceptanceTests.cs`**, holds the four tests below.
- *(Builder's call)* The helpers both files need move out of `ProcessorTests` into one shared class, `OrderFlow`:
  - sending a webhook;
  - waiting for the order's result;
  - reading the order's row counts;
  - finding the order in the mock POS.

  `ProcessorTests`' tests don't change.

### How a test knows a duplicate did nothing

The webhook saves before it replies ([ADR-0003 §2](../../../adr/order-plane/0003-order-plane.md#2-ingest-save-then-send)), and the outbox is the only way into the processor. So once the duplicate's 2xx has arrived, the test can check the order straight away. If there's no new version and no new outbox row, the processor has nothing to run. The test never sleeps waiting for nothing to happen.

### The tests

Each test uses its own store ([TestStores](../../../../aspire/ScenarioTests/TestStores.cs)) and a new order ID.

1. **S1: the reply comes within 10 seconds, and the order reaches the POS once.**
   - Time the webhook call alone, after the token is fetched.
   - Assert a 2xx in under 10 s.
   - Once the order is `COMPLETED`, assert exactly one `ProcessingResults` row (the POS answered 201), and that the POS holds the order under that number.
2. **S3: a resent order makes no second POS order.**
   - Send the order and wait for `COMPLETED`, then send the same bytes again and get a 2xx.
   - Assert 1 version, 1 outbox row and 1 result.
   - The POS still holds the same order number.
3. **S4: the same edit sent twice is synced once.**
   - Send the order, then edit A (2 teas), and wait for `COMPLETED` at version 2. Then send A again.
   - Assert 2 versions, 2 outbox rows and 2 results.
   - The POS holds A.
4. **S4: a late retry of an older edit doesn't roll the POS back.**
   - Send the order, then edit A (2 teas), and wait for version 2. Then send edit B (3 teas) and wait for version 3. Then send A again.
   - Assert 3 versions, 3 outbox rows and 3 results, with `SyncedVersion` 3.
   - The POS holds B.

### Docs

Tick these items under [ADR-0003 action item 3](../../../adr/order-plane/0003-order-plane.md#action-items):
- "the same edit delivered twice";
- "a late retry of an older edit";
- "an order and its edit processed at once", which [M1.12b](2026-12-09-m1-12b-lease-reschedule-design.md) proved.

## Left to the builder

- The exact SQL for the counts.
- How `OrderFlow` is shaped, as long as both test files read clearly.
