# CLAUDE.md: order plane

Rules for code in `order-plane/`. The reasons are in [ADR-0026](../docs/adr/order-plane/0026-order-plane-code-structure.md). The root [CLAUDE.md](../CLAUDE.md) still applies.

1. **A function takes its trigger's input and returns the reply.** It calls one service, and holds no logic and no SQL.
2. **One service per use case** (`IngestService`, `ProcessingService`). It runs the steps in the order [ADR-0003](../docs/adr/order-plane/0003-order-plane.md) lists them, and owns the transaction.
3. **SQL lives only in `Data/`.** Repository methods are named after what the use case does, never `IRepository<T>`. A repository never commits.
4. **A transaction a service opens runs inside the execution strategy** (`Database.CreateExecutionStrategy().ExecuteAsync`), because retries are on.
5. **A status move goes through `Rules/StatusTransitions`**, and the repository's `UPDATE` checks the expected status in its `WHERE`.
6. **`Rules/` is pure code**, with no I/O, and gets plain unit tests.
7. **Platform knowledge stays in `Platforms/`** ([ADR-0007](../docs/adr/order-plane/0007-platform-adapters.md)). Nothing outside it parses a platform's payload.
8. **A schema change is a new migration**, and it keeps the code it replaces working: add first, drop later.
