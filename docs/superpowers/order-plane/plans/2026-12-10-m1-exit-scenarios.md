# M1 exit, S1, S3 and S4 proven in CI: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** scenario tests prove every clause of [S1](../../../product/prd.md#s1), [S3](../../../product/prd.md#s3) and [S4](../../../product/prd.md#s4) in the existing CI job.

**Architecture:** the shared helpers move from `ProcessorTests` into an `OrderFlow` class. A new `AcceptanceTests` file holds one test per missing clause. A duplicate's effect is checked right after its 2xx, by counting the order's rows. No product code.

**Tech Stack:** xUnit v3, Aspire testing, Microsoft.Data.SqlClient.

**Spec:** [2026-12-10-m1-exit-scenarios-design.md](../specs/2026-12-10-m1-exit-scenarios-design.md)

## Global Constraints

- Code style: block bodies, no ternary, one step per line, `///` only and under 20 words, PascalCase constants, `static readonly` fields start with `_` ([.claude/rules](../../../../.claude/rules/code-style.md)).
- S1's reply limit is **10 seconds**, timed around the webhook call alone, after the token is fetched.
- Each test uses its own store (`TestStores.AddAsync`) and a new order ID.
- No product code, no new package, no workflow change.
- Scenario runs need VS's Core Tools first on PATH, `MSBUILDDISABLENODEREUSE=1`, `dotnet build-server shutdown`, and Docker running. Never `-m:2`.

## Review Focus

1. **A duplicate that does get through:** if the hash index missed it, a new version and outbox row would appear at once, and the counts fail straight away. Pinned by the counts in Tasks 2 and 3.
2. **Waiting on an edit:** right after an edit's 2xx the order is `RECEIVED` again, so `WaitForResultAsync` waits for the new sync, not the old `COMPLETED`. Tasks 2 and 3 wait on `SyncedVersion` too, so a slow restart can't pass for a finished one.
3. **The reply-time check on a cold system:** the suite's first webhook may hit a cold order plane. The timer covers the webhook call only, and the system is already healthy before any test runs (`RunningSystem`).
4. **A test that can't fail:** these tests cover behaviour that already works, so each one is watched failing once with its key expected value flipped, then restored (Tasks 2 and 3).
5. **The refactor changes nothing:** `ProcessorTests` keeps every test and assertion. Only its helpers move (Task 1).

---

### Task 1: Move the shared helpers into `OrderFlow`

**Files:**
- Create: `aspire/ScenarioTests/OrderFlow.cs`
- Modify: `aspire/ScenarioTests/ProcessorTests.cs`

**Interfaces:**
- Produces `public sealed class OrderFlow(RunningSystem system)` with:
  - `Task<TimeSpan> SendAsync(string body)` asserts 200 and returns the time from send to reply. The token is fetched before the timer starts.
  - `Task<OrderResult> WaitForResultAsync(string orderId)`, as today.
  - `Task<OrderResult> WaitForVersionAsync(string orderId, short version)` polls until `COMPLETED` with `SyncedVersion == version`.
  - `Task WaitForLeaseAsync(string orderId)`, `Task<IReadOnlyList<OutboxRow>> ReadOutboxAsync(string orderId)` and `Task<PosOrderDto> FindInPosAsync(string orderId)`, as today.
  - `Task<OrderCounts> CountAsync(string orderId)`, where `OrderCounts(int Versions, int OutboxRows, int Results)`.
  - `static string NewOrderId()` and `static CancellationToken Ct`.
  - `OrderResult` and `OutboxRow` become public records in `OrderFlow.cs`.
- `ProcessorTests(RunningSystem system)` builds `OrderFlow flow = new(system)` in a field and calls it.

- [ ] **Step 1:** Move the helpers, queries and records. Add `WaitForVersionAsync` and `CountAsync` (one query of three `COUNT`s by `PlatformOrderId` and `Platform = 'grab'`).
- [ ] **Step 2:** Build. Run: `dotnet build PosOrderRelay.slnx`. Expected: 0 warnings, 0 errors.
- [ ] **Step 3:** Run `ProcessorTests`. Run: `dotnet test --project aspire/ScenarioTests --filter-class "*ProcessorTests"`. Expected: every test passes, the same count as before.
- [ ] **Step 4:** Commit: `test(scenarios): share the order flow helpers (M1 exit)`.

### Task 2: S1 and S3

**Files:**
- Create: `aspire/ScenarioTests/AcceptanceTests.cs`

**Interfaces:** consumes `OrderFlow` from Task 1.

- [ ] **Step 1:** Write the tests:
  - `The_reply_comes_within_10_seconds_and_the_order_reaches_the_pos_once` (S1): `elapsed < TimeSpan.FromSeconds(10)`; `COMPLETED`; `CountAsync` == (1, 1, 1); `PosStatusCode == 201`; `FindInPosAsync(orderId).PosOrderId == result.PosOrderId`.
  - `A_resent_order_makes_no_second_pos_order` (S3): send, wait `COMPLETED`, resend the same body; `CountAsync` == (1, 1, 1) right after the resend's 2xx; still `COMPLETED`; POS order number unchanged.
- [ ] **Step 2:** Watch each fail once. Flip the key expected value (S1: a limit of `TimeSpan.Zero`; S3: expect 2 results). Run: `dotnet test --project aspire/ScenarioTests --filter-class "*AcceptanceTests"`. Expected: both fail on the flipped assertion. Restore the values.
- [ ] **Step 3:** Run the same command. Expected: both pass.
- [ ] **Step 4:** Commit: `test(scenarios): prove S1's reply time and S3's resend end to end (M1 exit)`.

### Task 3: S4, the same edit and a late older edit; the ADR ticks

**Files:**
- Modify: `aspire/ScenarioTests/AcceptanceTests.cs`
- Modify: `docs/adr/order-plane/0003-order-plane.md` (action item 3)

- [ ] **Step 1:** Write the tests:
  - `The_same_edit_sent_twice_is_synced_once` (S4): the order with `Tea(1)`, then edit A `Tea(2)`, wait for version 2, send A again; `CountAsync` == (2, 2, 2); POS line quantity 2.
  - `A_late_retry_of_an_older_edit_leaves_the_newest_in_the_pos` (S4): the order, then A `Tea(2)`, wait v2, then B `Tea(3)`, wait v3, then A again; `CountAsync` == (3, 3, 3); `SyncedVersion == 3`; POS line quantity 3.
- [ ] **Step 2:** Watch each fail once with its quantity flipped (expect 1, and expect 2). Run the `AcceptanceTests` filter. Expected: both fail on the quantity. Restore.
- [ ] **Step 3:** Run the whole scenario suite. Run: `dotnet test --project aspire/ScenarioTests`. Expected: all pass.
- [ ] **Step 4:** In ADR-0003 action item 3, tick three items: "the same edit delivered twice", "a late retry of an older edit" and "an order and its edit processed at once". The list has one checkbox, so mark them with "(done)" and leave the box open while three items remain. Run `python .github/scripts/check_links.py .`. Expected: all links resolve.
- [ ] **Step 5:** Commit: `test(scenarios): prove S4's repeated and late edits (M1 exit)`.

### Task 4: Review, PR, CI

- [ ] **Step 1:** One fresh Opus reviewer on the whole branch, with this Review Focus.
- [ ] **Step 2:** Fix Important findings, each with a test that failed first.
- [ ] **Step 3:** `dotnet build`, push, and open the PR from the template. Expected: every check green, `scenario-tests` included.
