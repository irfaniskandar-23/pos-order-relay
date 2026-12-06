# ADR-0026: Order plane: code structure, data access and schema changes

- **Status:** Accepted
- **Date:** 2026-12-06
- **Deciders:** Project owner

## Context

[ADR-0024 §2](../general/0024-monorepo-layout.md#2-one-project-per-app-split-only-for-a-reference) makes the order plane one project, `OrderPlane.Functions`, with its code in folders. This ADR decides how the code inside it is organized, how it reaches SQL, and how the relay database's schema is created and changed.

**Forces**
- **Each trigger is one use case:** the token endpoint and the webhook (HTTP), the processor (Service Bus), and later the sweep, the daily check (M2) and the admin endpoints (M4).
- **The SQL is exact, not CRUD.**
  - The webhook saves an order, its version and an outbox row in one transaction ([ADR-0003 §2](0003-order-plane.md#2-ingest-save-then-send)).
  - The processor claims a lease with a conditional `UPDATE`, and writes its result only while it still holds the lease ([ADR-0003 §6](0003-order-plane.md#6-processing-an-order)).
- **Some SQL has several callers.** Outbox rows are written and sent by the webhook, the processor, the sweep and the admin endpoints ([ADR-0003 §5](0003-order-plane.md#5-who-sends-outbox-rows)). An order's status has four writers.
- **Connection retries are mandatory**, because the free database pauses ([ADR-0003 §2](0003-order-plane.md#2-ingest-save-then-send), [ADR-0008](../general/0008-zero-cost-hosting.md)).
- **Each database wake counts** against the free tier's monthly allowance ([ADR-0008](../general/0008-zero-cost-hosting.md)), so a call that needs no data must not touch SQL.
- **The platform adapters stay as [ADR-0007](0007-platform-adapters.md) decides.**

## Decision

### 1. Function → service → repository, in folders

```
OrderPlane.Functions/
├── Tokens/       TokenFunction: no SQL (ADR-0022 §1)
├── Ingest/       WebhookFunction → IngestService
├── Processing/   ProcessorFunction → ProcessingService
├── Recovery/     M2: the sweep and the daily check
├── Admin/        M4: re-run, re-queue, store setup
├── Platforms/    IPlatformAdapter, and one folder per platform (ADR-0007)
├── Rules/        StatusTransitions, ResultClassifier, the breaker
├── Outbox/       OutboxService
└── Data/         RelayDbContext, the repositories, the migrations
```

| Piece | Does | Never |
|---|---|---|
| **Function** (`*Function`) | Reads the trigger's input, calls one service, and turns its result into the reply | Holds logic or SQL |
| **Service** (`*Service`) | Runs one use case's steps, in the order ADR-0003 lists them, and owns its transaction | Writes SQL |
| **Rules** | Pure code: which status moves are allowed ([ADR-0003 §8](0003-order-plane.md#8-order-statuses)), which status a POS answer leads to ([§7](0003-order-plane.md#7-classifying-results-did-the-pos-answer)), and the breaker's arithmetic | Touches I/O |
| **`OutboxService`** | Sends outbox rows to Service Bus and marks them submitted, for every service that writes them | — |
| **Repository** (`*Repository`) | All SQL, in methods named after what the use case does, such as `TryClaimAsync` or `SaveResultAsync` | Commits, or offers a generic `GetById` or `Update` |

- **One service per use case, not one `OrderService`.** Each service's constructor takes only what its use case uses.
- **One repository per group of tables that change together:** an order with its versions and results, the outbox, and a store's setup with its breaker.
- **A status move is decided in C# and guarded in SQL.** `StatusTransitions` says whether a move is allowed. The repository applies it with the expected status in its `WHERE`, because another writer may have moved the order first ([ADR-0003 §2](0003-order-plane.md#2-ingest-save-then-send), step 5).
- **Repositories sit behind interfaces**, so a service's branches can be tested with fakes (§4).
- **No mediator library.** Each function calls its service directly.

### 2. Data access with EF Core

- **The `DbContext` is the unit of work.** It's registered as scoped, and the isolated worker gives each function execution its own scope ([`FunctionContext.InstanceServices`](https://learn.microsoft.com/dotnet/api/microsoft.azure.functions.worker.functioncontext.instanceservices)). The repositories of one execution share it, so their changes commit together.
- **Retries are on**, through EF Core's retrying execution strategy. A transaction a service opens itself runs inside `Database.CreateExecutionStrategy().ExecuteAsync(...)`, so a transient failure replays the whole unit ([Learn](https://learn.microsoft.com/ef/core/miscellaneous/connection-resiliency#execution-strategies-and-transactions)).
  - A commit whose result is unknown is replayed too.
  - The replay is safe: ADR-0003 §3's unique indexes turn a second insert into "already stored" ([Learn: commit failure](https://learn.microsoft.com/ef/core/miscellaneous/connection-resiliency#transaction-commit-failure-and-the-idempotency-issue)).
- **Conditional updates use `ExecuteUpdateAsync`**, with the condition in its `Where`, and read its row count. These are the lease claim, the result write while holding the lease, and `RECEIVED` → `QUEUED` only if the order is still `RECEIVED`.
  - It runs at once and bypasses the change tracker, so a service never mixes it with tracked changes to the same row ([Learn](https://learn.microsoft.com/ef/core/saving/execute-insert-update-delete#change-tracking)).
- **A duplicate is a `DbUpdateException` whose `SqlException` number is 2627 or 2601**, and it means "already stored" ([ADR-0021](0021-order-plane-testing.md#data-model-tests)).

### 3. Schema changes: EF Core migrations, applied by the deploy

- **The EF Core model and its migrations are the one definition of the relay database.** That includes its `CHECK` constraints, the hash column and, from M3, the `ops` views the portal reads. The order plane owns them, because they live in its database.
- **Live:** the deploy workflow builds a migration bundle and runs it as the deployer identity, after Bicep and before the order plane ([ADR-0025 §4](../general/0025-ci-cd-and-deployment.md#4-deploy-only-what-changed)).
  - Learn recommends a bundle for automated deployment, run by an identity separate from the app's ([Learn](https://learn.microsoft.com/ef/core/managing-schemas/migrations/applying)).
  - A bundle applies only the migrations the database doesn't have yet. When there are none, it does nothing.
  - A failed migration stops the deploy before the new code goes out.
- **The order plane's own identity reads and writes rows, and can't change the schema.** A cold start never checks for migrations, so a call to `/oauth/token` or `/alive` never wakes the database.
- **On a laptop and in tests**, the database is a throwaway container:
  - the app applies its migrations when it starts, in Development only;
  - the integration tests' setup applies them.
- **A migration keeps the running code working.** The schema goes out about a minute before the code, so a column is added before any code uses it, and dropped only after the code has stopped using it.
- **A schema change is undone by a new migration**, in a revert pull request ([ADR-0025 §7](../general/0025-ci-cd-and-deployment.md#7-after-a-deploy-the-alive-check-when-something-breaks-revert)).
- **The migrations live in `Data/`, next to the `DbContext`.**

### 4. Tests

| What | How | Level ([ADR-0021](0021-order-plane-testing.md#test-levels)) |
|---|---|---|
| Rules | Plain unit tests | Unit |
| A service's branches: no store, breaker open, lease held, a 409 | Unit tests with fake repositories | Unit |
| Repositories: the conditional updates, duplicate keys, the data model's rules | Against SQL Server in Testcontainers | Integration |

## Options considered

### Option A: Function → service → repository, in folders (chosen)

| Dimension | Assessment |
|---|---|
| Complexity | Low: four kinds of class, and folders in one project |
| Cost | None |
| Scalability | A second platform adds a folder under `Platforms/` and one registration. No service or repository changes, because the repositories store raw payloads. |
| Team familiarity | High: the layered flow every .NET developer knows, plus EF Core |

**Pros:**
- A service reads like ADR-0003's steps, with no SQL in the way.
- SQL with several callers, such as the outbox and status writes, lives in one place.
- Services can be tested quickly with fakes, and the SQL is tested for real.

**Cons:**
- An interface for each repository.
- The layer rule (a function never reaches a repository) is kept by review and by `order-plane/CLAUDE.md`, not by the compiler.

### Option B: Vertical slices that own their SQL

Each trigger's folder holds its function, its handler and its own SQL, with no shared data layer.

| Dimension | Assessment |
|---|---|
| Complexity | Low |
| Cost | None |
| Scalability | A new use case is a new folder |
| Team familiarity | Medium |

**Pros:** each use case can be read in one folder, and no slice can break another.

**Cons:** the outbox and status SQL would be copied into four slices. The processor's handler would mix six data operations with its steps. Proposed first by the AI, and dropped when the owner pointed at the processor's data access.

### Option C: Clean Architecture layers as folders

`Domain/`, `Application/` and `Infrastructure/` folders, with the dependency rule kept by an architecture test.

| Dimension | Assessment |
|---|---|
| Complexity | Medium: ports for every outside system |
| Cost | None |
| Scalability | Good |
| Team familiarity | High |

**Pros:** a well-known shape, and the dependency rule can be tested.

**Cons:** it adds interfaces for Service Bus, Key Vault and the POS client, which are already SDK abstractions. The order plane has little domain logic beyond `Rules/`, so the layers would mostly forward calls. Option A keeps the part that pays off: the inversion at the database.

### Other alternatives

| Option | Why not |
|---|---|
| Clean Architecture as separate projects | [ADR-0024 §2](../general/0024-monorepo-layout.md#2-one-project-per-app-split-only-for-a-reference) allows a second project only when something outside the app must reference part of it |
| A generic repository (`IRepository<T>`) | It can't express the lease claim or the guarded result write, because a generic `Update(entity)` has no condition |
| Dapper or plain SqlClient | We would write the unit of work, the retries and the migrations ourselves. EF Core gives the `DbContext` as the unit of work, a retrying execution strategy, migrations and `ExecuteUpdateAsync`. |
| A mediator library | One service per trigger, called by one function: a mediator would add indirection with nothing to route |
| Migrations applied when the app starts | The app's identity would need rights to change the schema. Every cold start would read the migrations table, waking the database even for calls that never touch SQL. |
| A SQL database project (DACPAC) | Each table would be defined twice, in SQL and in the EF Core model, and kept in step by hand |
| A separate migrations project | Learn suggests one when the app project is platform-specific, such as Azure Functions ([Learn](https://learn.microsoft.com/ef/core/managing-schemas/migrations/projects)). It's needed only if the EF Core tools can't build the Functions project. ADR-0024 would allow it, since the bundle would then reference the `DbContext`. |

## Trade-off analysis

The order plane is a few use cases with exact SQL and a shared outbox. Option A keeps each use case's steps readable in its service, and keeps the SQL that several services need in one repository. It adds only an interface per repository. Option B's isolation would cost copied outbox SQL, and Option C's layers would wrap SDKs that are already abstractions. Applying migrations in the deploy keeps the app's identity unable to change the schema, and keeps cold starts away from SQL. It costs one deploy step.

## Consequences

- **Easier:**
  - a service reads like ADR-0003;
  - all SQL is in `Data/`;
  - a second platform touches only `Platforms/`;
  - the schema has one definition.
- **Harder:**
  - a migration must keep the code it replaces working for about a minute;
  - the deploy needs the deployer as a database user, and the runner let through the SQL firewall for that step only.
- **Revisit when:** a use case needs a query EF Core can't express well. It then gets raw SQL inside its repository (`FromSql`, `ExecuteSql`), and the layers don't change.

## Action items

1. [x] Write [`order-plane/CLAUDE.md`](../../../order-plane/CLAUDE.md) with these rules.
2. [ ] Build `Data/`: `RelayDbContext`, the repositories and the first migration (M1).
3. [ ] Add the migration step to the deploy workflow, with the deployer as a database user and the runner's IP let through for that step only. It comes with the free databases of [ADR-0008](../general/0008-zero-cost-hosting.md#action-items) (M1).
