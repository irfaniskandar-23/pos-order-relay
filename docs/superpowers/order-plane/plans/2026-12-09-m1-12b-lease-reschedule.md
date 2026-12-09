# M1.12b a held lease reschedules through the outbox: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** a message that finds another run's lease writes one outbox row with its own processing type, scheduled for just after that lease, sends it, and is completed ([ADR-0003 §6](../../../adr/order-plane/0003-order-plane.md#6-processing-an-order), step 1).

**Architecture:** the function reads the message's type into `ProcessingRequest`. The claim returns the held lease's order ID and expiry. `ProcessingService` adds the row through `IOutboxRepository` in one transaction, sends through `IOutboxSender`, and completes the message only if every unsent row went out. No schema change.

**Tech Stack:** .NET 10 isolated Azure Functions, EF Core 10, xUnit, Aspire scenario tests.

**Spec:** [2026-12-09-m1-12b-lease-reschedule-design.md](../specs/2026-12-09-m1-12b-lease-reschedule-design.md)

## Global Constraints

- Code style: block bodies, no ternary, one step per line, `///` only and under 20 words, PascalCase constants ([.claude/rules](../../../../.claude/rules/code-style.md)).
- `Core/` never uses EF or Service Bus types; SQL lives in `Adapters/Sql/` ([order-plane CLAUDE.md](../../../../order-plane/CLAUDE.md)).
- The row keeps the message's processing type and identifiers; `ScheduledAt` = the holder's `LeaseExpiresAt` + **1 second**.
- A reschedule writes no `ProcessingResults` row and uses no attempt. The order's status changes only through the sender's existing `RECEIVED` → `QUEUED` rule, which is true once the row is in Service Bus.
- The message is completed only when every unsent row of the order went out; otherwise it's left for its lock.
- A body with a missing or unknown `processingType` is dead-lettered as `UnreadableMessage`.
- No new package, no migration, no change to the mock POS.

## Review Focus

1. **An older unsent row of the same order** (say the webhook's send failed): the sender tries it too, and a failure of either leaves the message for its lock. Pinned in Task 3.
2. **A holder's lease already past** when the reason is read (the holder finished between the claim and the read): the row is still written with lease + 1 s, and the sender sends it at once because its time has passed. No special case, no crash. Pinned in Task 4.
3. **A rescheduled message that meets a lease again** is simply rescheduled again, each time for after the current lease, never in a tight loop. Pinned in Task 4 (the time comes from the claim, not from "now").
4. **The edit must not be lost** in the race: version 1's run ends with a newer version present, leaves the status alone, and the rescheduled `EDIT` syncs version 2. Pinned in Task 5.
5. **An existing message type** (`NEW_ORDER`, `EDIT`) must round-trip exactly through the body, because `CK_OutboxMessages_Body` requires the body's type to equal the column. Pinned in Task 2.

---

### Task 1: The function reads the message's type

**Files:**
- Modify: `order-plane/src/OrderPlane.Functions/Core/Processing/ProcessingRequest.cs`
- Modify: `order-plane/src/OrderPlane.Functions/Functions/Processing/ProcessorFunction.cs`
- Modify: `order-plane/tests/OrderPlane.IntegrationTests/ProcessingRepositoryTests.cs` and `order-plane/tests/OrderPlane.UnitTests/Processing/ProcessingServiceTests.cs` (constructor calls only)
- Create: `order-plane/tests/OrderPlane.UnitTests/Processing/ProcessorFunctionReadTests.cs`

**Interfaces:**
- Produces: `ProcessingRequest(string Platform, string PlatformOrderId, string? PlatformShortOrderNumber, ProcessingType ProcessingType)`; `public static ProcessingRequest? ProcessorFunction.Read(BinaryData body)`.

- [ ] **Step 1: Write the failing tests** in `ProcessorFunctionReadTests`:
  - `An_edit_message_is_read_with_its_type`: body `{"platform":"grab","platformOrderId":"123-CYNKLPCVRN5","platformShortOrderNumber":"GF-123","processingType":"EDIT"}` → `new ProcessingRequest("grab", "123-CYNKLPCVRN5", "GF-123", ProcessingType.Edit)`.
  - `A_message_without_a_type_is_unreadable`: the same body without `processingType` → `null`.
  - `A_message_with_an_unknown_type_is_unreadable`: `"processingType":"LATER"` → `null`.
- [ ] **Step 2: Run** `dotnet test order-plane/tests/OrderPlane.UnitTests -- --filter-class "*ProcessorFunctionReadTests"`. Expected: build error (no public `Read(BinaryData)`, no 4-parameter request).
- [ ] **Step 3: Implement.** Add the two parameters to `ProcessingRequest`. Make `Read` public static over `BinaryData`, parse the type with `CodeConverter<ProcessingType>.FromCode`, and treat its `ArgumentException` or a missing type as unreadable. `Run` passes `message.Body`. Fix the existing `new ProcessingRequest(...)` calls in the tests with `null, ProcessingType.NewOrder`.
- [ ] **Step 4: Run** the unit and integration test projects. Expected: all pass.
- [ ] **Step 5: Commit** `feat(order-plane): read the message's processing type (M1.12b)`.

### Task 2: The claim names the held lease; an outbox row can be scheduled

**Files:**
- Modify: `order-plane/src/OrderPlane.Functions/Core/Processing/Claim.cs`
- Modify: `order-plane/src/OrderPlane.Functions/Adapters/Sql/ProcessingRepository.cs` (`WhyNotClaimedAsync`)
- Modify: `order-plane/src/OrderPlane.Functions/Core/Ports/IOutboxRepository.cs`, `Adapters/Sql/OutboxRepository.cs`, `Core/Ingest/IngestService.cs` (passes `null`)
- Modify: `order-plane/tests/OrderPlane.UnitTests/Ingest/IngestFakes.cs` (`FakeOutboxRepository` keeps the time)
- Test: `order-plane/tests/OrderPlane.IntegrationTests/ProcessingRepositoryTests.cs`, `OutboxSendRepositoryTests.cs`

**Interfaces:**
- Produces: `Claim(ClaimedOrder? Order, ClaimState State, HeldLease? Held)` with `record HeldLease(long OrderId, DateTimeOffset ExpiresAt)`, set only for `LeaseHeld`. `IOutboxRepository.AddAsync(long orderId, OrderMessage message, DateTimeOffset? scheduledAt, CancellationToken)`: `null` keeps the column's default, "now".

- [ ] **Step 1: Write the failing tests:**
  - `A_leased_order_names_its_lease` (ProcessingRepositoryTests): claim an order, claim it again at `now + 1 s` → `State == LeaseHeld`, `Held.OrderId` = the order's ID, `Held.ExpiresAt` = the first claim's `leaseUntil`.
  - `A_scheduled_row_keeps_its_time_and_type` (OutboxSendRepositoryTests): `AddAsync` with an `EDIT` message and `scheduledAt = now + 46 s` → the row's `ScheduledAt` equals it, `ProcessingType = EDIT`, and the body's `processingType` is `EDIT`.
- [ ] **Step 2: Run** `dotnet test order-plane/tests/OrderPlane.IntegrationTests`. Expected: build error.
- [ ] **Step 3: Implement.** `WhyNotClaimedAsync` also selects `Id` and `LeaseExpiresAt`. `AddAsync` sets `ScheduledAt` only when given. Existing `new Claim(...)` calls pass `null`.
- [ ] **Step 4: Run** both test projects. Expected: all pass.
- [ ] **Step 5: Commit** `feat(order-plane): name the held lease and schedule an outbox row (M1.12b)`.

### Task 3: The sender says whether everything went out

**Files:**
- Modify: `order-plane/src/OrderPlane.Functions/Core/Ports/IOutboxSender.cs`, `Core/Outbox/OutboxSender.cs`
- Modify: `order-plane/tests/OrderPlane.UnitTests/Ingest/IngestFakes.cs` (`FakeOutboxSender` returns `AllSent`, default `true`)
- Test: `order-plane/tests/OrderPlane.UnitTests/Outbox/OutboxSenderTests.cs`

**Interfaces:**
- Produces: `Task<bool> IOutboxSender.SendUnsentAsync(string platform, string platformOrderId, CancellationToken)`: `true` when every unsent row was sent and marked (also when there were none). It still never throws for a failed send. `IngestService` ignores the answer.

- [ ] **Step 1: Write the failing tests:** `Every_row_sent_answers_true` (two rows, both sent); `A_failed_send_answers_false`; `A_failed_mark_answers_false`; `Nothing_to_send_answers_true`; `An_older_row_that_fails_answers_false` (two rows, the queue fails, so neither is sent).
- [ ] **Step 2: Run** `dotnet test order-plane/tests/OrderPlane.UnitTests -- --filter-class "*OutboxSenderTests"`. Expected: build error.
- [ ] **Step 3: Implement** the `bool` through `SendEachAsync`; a caught exception answers `false`.
- [ ] **Step 4: Run** the unit tests. Expected: all pass.
- [ ] **Step 5: Commit** `feat(order-plane): the outbox sender reports whether every row went out (M1.12b)`.

### Task 4: The processor reschedules a held lease

**Files:**
- Modify: `order-plane/src/OrderPlane.Functions/Core/Processing/ProcessingService.cs` (constructor gains `IOutboxRepository outbox, IOutboxSender sender`)
- Modify: `order-plane/tests/OrderPlane.UnitTests/Processing/ProcessingServiceTests.cs`
- Modify: `docs/architecture/data-model.md` (the `ScheduledAt` rule)

**Interfaces:**
- Consumes: Task 1's request, Task 2's `HeldLease` and `AddAsync`, Task 3's `bool`.
- Produces: `private const` `RescheduleMargin` = 1 second.

- [ ] **Step 1: Write the failing tests** (the claim is `new Claim(null, ClaimState.LeaseHeld, new HeldLease(7, _now + 30 s))`, the request an `EDIT`):
  - `A_held_lease_reschedules_the_message`: one outbox row for order 7 with `ProcessingType.Edit`, the request's identifiers, and `ScheduledAt = _now + 31 s`; one transaction; no result write; no POS call; the sender called for the order; `Settlement.Complete`.
  - `A_held_lease_whose_send_fails_is_left_for_the_lock`: `FakeOutboxSender.AllSent = false` → the row is still written, `Settlement.LeaveForLock`.
  - `A_lease_already_past_is_still_rescheduled_after_it`: `HeldLease(7, _now - 5 s)` → `ScheduledAt = _now - 4 s`, `Settlement.Complete`.
- [ ] **Step 2: Run** `dotnet test order-plane/tests/OrderPlane.UnitTests -- --filter-class "*ProcessingServiceTests"`. Expected: build error, then FAIL until Step 3.
- [ ] **Step 3: Implement** a private `RescheduleAsync(ProcessingRequest, HeldLease, CancellationToken)` returning `Settlement`: add the row inside `unitOfWork.RunInTransactionAsync`, then `sender.SendUnsentAsync`, then `Complete` or `LeaveForLock`. Log at information level with the scheduled time. Change the data model's `ScheduledAt` line to "a future time for `RETRY` and `HEALTH_CHECK`, and for a row waiting for another run's lease", linking [ADR-0003 §6](../../../adr/order-plane/0003-order-plane.md#6-processing-an-order).
- [ ] **Step 4: Run** the unit tests and `python .github/scripts/check_links.py .`. Expected: all pass.
- [ ] **Step 5: Commit** `feat(order-plane): reschedule a held lease through the outbox (M1.12b)`.

### Task 5: Scenario test: the edit that meets a held lease

**Files:**
- Modify: `aspire/AppHost/LocalPosExtensions.cs` (`Processor__Lease` = `00:00:12`, beside the existing 3-second `Processor__PosCallTimeout`: still above three 3-second calls)
- Modify: `aspire/ScenarioTests/ProcessorTests.cs`

- [ ] **Step 1: Write the test** `An_edit_that_meets_a_held_lease_waits_its_turn`:
  - send a new order with the `ZZTMO1` item; wait until its `LeaseExpiresAt` is set (a new helper polling `dbo.Orders`);
  - send the edit with `GrabOrderSamples.Tea(2)` while that run waits on the POS;
  - wait until the order is `COMPLETED`;
  - assert `SyncedVersion = 2`, result reason `ALREADY_IN_POS`, the POS holds one `Tea ×2` line, and the order has two `EDIT` outbox rows, one of them with `ScheduledAt` at least 5 s after its `CreatedAt`.
- [ ] **Step 2: Run** the processor scenario tests (VS's Core Tools first on `PATH`, `MSBUILDDISABLENODEREUSE=1`). Expected: the new test passes, the other processor scenarios still pass.
- [ ] **Step 3: Run** `dotnet test PosOrderRelay.slnx`. Expected: all pass.
- [ ] **Step 4: Commit** `test(order-plane): prove an edit waits out a held lease (M1.12b)`.

### Task 6: Review, PR, live proof

- [ ] **Step 1:** Fresh Opus reviewer on the whole branch, with this plan's Review Focus; fix Critical/Important findings test-first.
- [ ] **Step 2:** link check, `dotnet build PosOrderRelay.slnx`, push, PR from the template; wait for green checks. Never merge.
- [ ] **Step 3 (after the owner merges):** live proof: send an order and its edit back to back to `1-CYNGRUNGSBCCC` (scratch blaster, `-Count 2 -ResendPercent 0 -EditPercent 100 -DelayMs 0`). Azure SQL shows `COMPLETED` at `SyncedVersion = 2`, no dead letters, and a rescheduled `EDIT` row if the race happened.
