# CLAUDE.md: order plane

Rules for code in `order-plane/`. The reasons are in [ADR-0026](../docs/adr/order-plane/0026-order-plane-code-structure.md). The root [CLAUDE.md](../CLAUDE.md) still applies.

## Architecture: ports and adapters

```mermaid
flowchart LR
    subgraph FD["The front doors: Functions/, Access/, Models/"]
        AC["Access checks"]
        FN["Functions<br/>one per trigger"]
    end
    subgraph CO["Core/: what the order plane does"]
        SV["Services<br/>one per use case"]
        OB["Outbox sender"]
        RU["Rules"]
        PT["Ports<br/>the interfaces the core needs"]
    end
    subgraph AD["Adapters/: the outside world"]
        SQ["Sql"]
        QU["Queues"]
        PO["Pos"]
        KV["KeyVault"]
        PL["Platforms"]
    end
    AC --> FN --> SV
    SV --> OB
    SV --> RU
    SV --> PT
    OB --> PT
    AD -. implements .-> PT
```

## Rules

1. **Dependencies point inward.** `Core/` never uses an Azure SDK, EF Core or `HttpClient` type. `Functions/` and `Adapters/` use `Core/`, never the other way round.
2. **`Functions/` holds only Azure Functions.** Access checks live in `Access/`, and the DTOs that cross the wire in `Models/`.
3. **A function holds no logic.** It reads its trigger, calls one service, and turns the result into the reply.
4. **One service per use case.** It runs the steps in the order [ADR-0003](../docs/adr/order-plane/0003-order-plane.md) lists them, and owns the transaction.
5. **A port speaks the core's words**, never the outside system's. Swapping an outside system changes an adapter, never `Core/`.
6. **Services never see a token.** The access checks run before the function.
7. **SQL lives only in `Adapters/Sql/`.** Repository methods are named after what the use case does, never a generic repository. A repository never commits.
8. **A status move is decided in `Rules/` and guarded in SQL**, by the expected status in the update's condition.
9. **Platform knowledge stays in `Adapters/Platforms/`** ([ADR-0007](../docs/adr/order-plane/0007-platform-adapters.md)). Nothing else reads a platform's payload.
10. **`Program.cs` is the only place that names the real classes**, and a whole-app piece never holds a per-execution one. The helpers it calls to register things live in `Extensions/`, and worker middleware lives in `Middleware/`.
11. **Tests follow the zones:** `Core/` gets unit tests with fakes, `Adapters/` get integration tests against real containers, and everything together gets scenario tests.
12. **A schema change is a new migration** that keeps the running code working: add first, drop later.
