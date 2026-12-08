# M1.7 The webhook saves the order: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [x]`) syntax for tracking.

**Goal:** `POST /webhooks/{platform}/orders` checks Grab's token, reads the envelope, and saves the order, its version and an outbox row in one transaction.

**Architecture:** ADR-0026's ports and adapters: `WebhookFunction` → `IngestService` → ports implemented by `Adapters/Platforms` and `Adapters/Sql`. `GrabTokenMiddleware` guards the function.

**Tech stack:** .NET 10 isolated worker, EF Core 10 (SQL Server), xUnit v3, Testcontainers, Aspire testing.

**Spec:** [M1.7 webhook save: design](../specs/2026-12-08-m1-7-webhook-save-design.md). Read it, and the data model's `Orders`, `OrderVersions` and `OutboxMessages`, first.

## Global constraints

- Code style and comments per `.claude/rules/`: block bodies, no ternary, one step per line, `///` only and under 20 words.
- `Core/` names no EF Core, Azure or HTTP type.
- Times written in an `UPDATE` use the database's clock: `DateTimeOffset.UtcNow` inside `ExecuteUpdateAsync`, which EF Core sends as `SYSUTCDATETIME()`.
- `dotnet build PosOrderRelay.slnx` passes with no warnings before every commit.

## Review focus

1. A duplicate edit must leave the order's status untouched: the rollback covers the `UPDATE`.
2. The raw body must reach SQL byte for byte: no re-serialization; non-ASCII text survives.
3. A retry of the whole transaction after a dropped connection must not double-insert: the change tracker is cleared per attempt.
4. `TraceParent` must never exceed `char(55)`.
5. The token check must run only for the webhook, never for `/oauth/token` or `/alive`.

---

### Task 1: Docs

- [x] Commit the spec and this plan. Tick [ADR-0026](../../../adr/order-plane/0026-order-plane-code-structure.md#action-items) action item 3, done in M1.6. Run the link check.

### Task 2: Envelope reading

**Files:** `Core/Ports/IPlatformAdapter.cs`, `Core/Ports/IPlatformAdapters.cs`, `Core/Ingest/InboundEnvelope.cs`, `Core/Ingest/EnvelopeReading.cs`, `Adapters/Platforms/Grab/GrabAdapter.cs`, `Adapters/Platforms/KeyedPlatformAdapters.cs`, `simulators/GrabOrders/GrabOrderSamples.cs`; test `UnitTests/Platforms/GrabAdapterTests.cs`.

- [x] Write the tests: a sample order reads its four fields; an edit sample reads `IsEdit`; each unreadable row of the spec's envelope table; an over-long or missing short number reads as empty.
- [x] Run them and watch them fail; implement; run them green; commit `feat(order-plane): read a Grab order's envelope (M1.7)`.

### Task 3: The service

**Files:** `Core/Ingest/IngestService.cs`, `IngestOutcome.cs`, `OrderAlreadyStoredException.cs`, `PayloadAlreadyStoredException.cs`; `Core/Ports/IOrderRepository.cs`, `IOutboxRepository.cs`, `IUnitOfWork.cs`; `Core/Outbox/OrderMessage.cs`; test `UnitTests/Ingest/IngestServiceTests.cs` with hand-written fakes.

- [x] Tests, one per row of the spec's save table, plus unknown platform and unreadable body. Watch them fail, implement, go green, commit `feat(order-plane): save an order with its version and outbox row (M1.7)`.

### Task 4: The SQL adapters

**Files:** `Adapters/Sql/OrderRepository.cs`, `OutboxRepository.cs`, `RelayUnitOfWork.cs`, `DuplicateKeys.cs`; `Models/Queues/OrderMessageDto.cs`; test `IntegrationTests/IngestRepositoryTests.cs`.

- [x] Tests from the spec's integration row. Watch them fail, implement, go green, commit `feat(order-plane): store orders, versions and outbox rows in SQL (M1.7)`.

### Task 5: The door

**Files:** `Functions/Ingest/WebhookFunction.cs`, `Middleware/GrabTokenMiddleware.cs`, `Extensions/IngestExtensions.cs`, `Extensions/MiddlewareExtensions.cs`, `Extensions/HttpRequestExtensions.cs`, `Program.cs`; test `aspire/ScenarioTests/WebhookTests.cs`.

- [x] Scenario tests from the spec's scenario row. Watch them fail, implement, go green with the whole scenario suite, commit `feat(order-plane): accept Grab orders at the webhook (M1.7)`.
