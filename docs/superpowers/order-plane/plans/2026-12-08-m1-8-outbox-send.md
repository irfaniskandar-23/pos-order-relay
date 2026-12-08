# M1.8 Outbox send Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [x]`) syntax for tracking.

**Goal:** After its commit, the webhook sends its order's unsent outbox rows to the `orders` queue, marks them submitted and moves the order to `QUEUED`.

**Architecture:** `IngestService` → `IOutboxSender` (`OutboxSender` in `Core/Outbox/`) → `IOutboxRepository`, `IOrderRepository`, `IUnitOfWork` and the new `IOrderQueue` port, implemented by `ServiceBusOrderQueue` in `Adapters/Queues/` ([ADR-0026](../../../adr/order-plane/0026-order-plane-code-structure.md)).

**Tech Stack:** Azure.Messaging.ServiceBus through Aspire.Azure.Messaging.ServiceBus, EF Core `ExecuteUpdateAsync`, Testcontainers.ServiceBus, Bicep.

**Spec:** [M1.8 design](../specs/2026-12-08-m1-8-outbox-send-design.md)

## Global Constraints

1. `Core/` never names a Service Bus, EF Core or `HttpClient` type.
2. Conditional updates use `ExecuteUpdateAsync` with the condition in `Where`; times from `DateTimeOffset.UtcNow` (sent as `SYSUTCDATETIME()`).
3. Nothing after the commit changes the webhook's reply; only `OperationCanceledException` from a cancelled request escapes the sender.
4. `MessageId` = outbox `Id` as text; content type `application/json`.
5. Retry settings are configuration under `ServiceBus:Send`: `TryTimeout` 3 s, `MaxRetries` 1, `Delay` 0.5 s, `MaxDelay` 1 s.
6. `LastSendError` is cut to 1,000 characters.
7. Code style: `.claude/rules/` (block bodies, no ternary, one step per line, `///` under 20 words).

## Review Focus

1. Two calls sending the same row at once: both send, one marks it; the order still ends `QUEUED`.
2. The send succeeds but marking it fails (database dropped): the reply is still 200, the row stays unsent.
3. An edit of a `QUEUED` order goes back to `RECEIVED` and must move to `QUEUED` again after its own send.
4. An order already `COMPLETED` or `RETRY_SCHEDULED` when a stale row is sent: "queued" must not touch it.
5. The scenario test reading the shared `orders` queue must find its own message among others' (`LocalRunTests` too).

---

### Task 1: Ports, `OutboxSender`, and `IngestService` sends after the commit

**Files:**
- Create: `Core/Ports/IOrderQueue.cs`, `Core/Ports/IOutboxSender.cs`, `Core/Outbox/PendingMessage.cs`, `Core/Outbox/OutboxSender.cs`
- Modify: `Core/Ports/IOutboxRepository.cs`, `Core/Ports/IOrderRepository.cs`, `Core/Ingest/IngestService.cs`
- Test: `order-plane/tests/OrderPlane.UnitTests/Outbox/OutboxSenderTests.cs`, existing `IngestServiceTests`

**Interfaces:**
- Produces:
  - `sealed record PendingMessage(long Id, long OrderId, string Body, DateTimeOffset ScheduledAt)`
  - `IOrderQueue.SendAsync(PendingMessage message, CancellationToken ct): Task` (sends at `ScheduledAt` if future)
  - `IOutboxRepository.FindUnsentAsync(string platform, string platformOrderId, CancellationToken ct): Task<IReadOnlyList<PendingMessage>>` (oldest first)
  - `IOutboxRepository.MarkSubmittedAsync(long outboxId, CancellationToken ct): Task`
  - `IOutboxRepository.RecordSendFailureAsync(long outboxId, string error, CancellationToken ct): Task`
  - `IOrderRepository.MarkQueuedAsync(long orderId, CancellationToken ct): Task`
  - `IOutboxSender.SendUnsentAsync(string platform, string platformOrderId, CancellationToken ct): Task`

- [x] Write `OutboxSenderTests` (hand-written fakes): `Each_unsent_row_is_sent_then_marked_and_its_order_queued`; `A_failed_send_is_recorded_and_stops_the_rest` (second row never sent; no throw); `A_failure_while_marking_doesnt_throw`; `A_cancelled_request_stops`.
- [x] Add `IngestServiceTests`: `A_saved_order_sends_its_unsent_rows`, `An_order_already_stored_sends_its_unsent_rows`, `An_unreadable_order_sends_nothing`.
- [x] Run unit tests: expect FAIL (types missing).
- [x] Implement. Marking runs `MarkSubmittedAsync` then `MarkQueuedAsync` in one `RunInTransactionAsync`.
- [x] Run unit tests: expect PASS. Commit `feat(order-plane): send the outbox rows after the commit (M1.8)`.

### Task 2: SQL for the outbox and the order

**Files:** Modify `Adapters/Sql/OutboxRepository.cs`, `Adapters/Sql/OrderRepository.cs`. Test: `order-plane/tests/OrderPlane.IntegrationTests/OutboxSendRepositoryTests.cs`.

- [x] Tests: `Unsent_rows_come_oldest_first_and_skip_submitted_ones`; `Submitted_changes_only_an_unsent_row` (`SubmittedAt` set once, kept on a second call); `Queued_moves_only_a_received_order` (a `RETRY_SCHEDULED` order is untouched; `StatusChangedAt` moves); `A_send_failure_counts_up_and_cuts_the_error` (1,200-character error → 1,000).
- [x] Run: FAIL. Implement with `ExecuteUpdateAsync`. Run: PASS. Commit `feat(order-plane): mark outbox rows submitted and orders queued (M1.8)`.

### Task 3: The queue adapter and its wiring

**Files:** Create `Adapters/Queues/ServiceBusOrderQueue.cs`, `Config/ServiceBusSendOptions.cs`, `Extensions/OrderQueueExtensions.cs` (`AddOrderQueue()`). Modify `Extensions/IngestExtensions.cs` (register `IOutboxSender`), `Program.cs`, `aspire/AppHost/AppHost.cs` (`.WithReference(serviceBus).WaitFor(serviceBus)` on order-plane). Test: `order-plane/tests/OrderPlane.IntegrationTests/OrderQueueTests.cs` with Testcontainers.ServiceBus and a config declaring queue `orders`.

- [x] Tests: `A_message_goes_out_with_its_row_id_and_body`; `A_future_message_is_scheduled_for_its_time` (peek shows `ScheduledEnqueueTime`).
- [x] Run: FAIL. Implement: `ServiceBusSender` created once for `orders`; `ScheduleMessageAsync` when `ScheduledAt > now`. `AddOrderQueue` calls `AddAzureServiceBusClient("servicebus", …)` with `ManagedIdentityCredential` when `Identity:ClientId` is set, and the retry options from `ServiceBus:Send`.
- [x] Run: PASS. Commit `feat(order-plane): send order messages to Service Bus (M1.8)`.

### Task 4: Azure, and the whole journey

**Files:** Modify `infra/main.bicep`; `aspire/ScenarioTests/WebhookTests.cs`, `LocalRunTests.cs`.

- [x] Scenario tests: `A_new_order_is_queued_and_its_message_sent` (status `QUEUED`, `SubmittedAt` set, a message with `MessageId` = row Id on `orders`); `A_resend_sends_no_second_message`. Make `LocalRunTests` look for its own message by `MessageId`.
- [x] Bicep: namespace `posrelay-{uniqueCode}` Basic, `disableLocalAuth: true`, queue `orders`, Data Sender (`69a216fc-b8fb-44d8-bc22-1f3c2cd27a39`) on the queue for `orderPlaneIdentity`, app setting `ConnectionStrings__servicebus` = the namespace's host name. Update the file's opening comment. `dotnet build` builds Bicep.
- [x] Run the scenario suite (output to a file). PASS, in the PR's `scenario-tests` check. Commit `feat(infra): the orders queue on Service Bus Basic (M1.8)`.
