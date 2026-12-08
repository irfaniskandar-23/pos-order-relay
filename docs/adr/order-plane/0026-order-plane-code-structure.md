# ADR-0026: Order plane: code structure, data access and schema changes

- **Status:** Accepted
- **Date:** 2026-12-06. Revised 2026-12-07: `Extensions/` and `Middleware/` ([M1.1](../../superpowers/order-plane/specs/2026-12-07-m1-1-order-plane-skeleton-design.md)). Revised again 2026-12-07: `Access/` and `Models/` beside `Functions/`, which holds only Azure Functions; every settings class in `Config/`, and no token signer port, since `JsonWebTokenHandler` signs the token ([ADR-0022 §1](0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect)); a caller's invalid JSON body is a 400 from the exception handler, not a 500. Revised 2026-12-08: the `Sql/` folder's layout ([M1.6](../../superpowers/order-plane/specs/2026-12-08-m1-6-relay-database-design.md)). Revised again 2026-12-08: the deploy creates the order plane's database user ([M1.6 B](../../superpowers/order-plane/specs/2026-12-08-m1-6-relay-database-design.md#the-order-planes-identity-and-its-database-user)); the processor settles its own message ([M1.11a](../../superpowers/order-plane/specs/2026-12-08-m1-11a-processor-design.md)).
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

### 1. Ports and adapters, in one project

The order plane is built as **ports and adapters** (hexagonal architecture, [Cockburn](https://alistair.cockburn.us/hexagonal-architecture/)). Learn counts it in the same family as Clean Architecture: the core owns the interfaces, and the outside world implements them ([Learn](https://learn.microsoft.com/dotnet/architecture/modern-web-apps-azure/common-web-application-architectures#clean-architecture)). It fits a relay: there are few business rules, but there are seven outside systems (Grab, Entra ID, SQL, Service Bus, Queue Storage, the POS and Key Vault). It applies [ADR-0007](0007-platform-adapters.md)'s idea, one port with an adapter per platform, to every one of them.

```mermaid
flowchart LR
    subgraph FD["Functions/: the front doors"]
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

```
OrderPlane.Functions/
├── Program.cs        the wiring: the only place that names the real classes (§5)
├── Config/           every settings class, bound from configuration, such as TokenOptions
├── Extensions/       helpers Program.cs calls to register things, such as AddValidatedOptions and AddOAuth,
│                     and ReadJsonBodyAsync, which reads a request body or throws InvalidJsonBodyException
├── Middleware/       worker middleware, such as the HTTP exception handler: InvalidJsonBodyException becomes
│                     a 400 (OAuth's invalid_request for the token function), any other exception a 500
├── Access/           the access checks, one per kind of caller (ADR-0022)
├── Models/           the DTOs that cross the wire, one folder per function group, such as Tokens/TokenRequestDto
├── Functions/        the front doors: only the Azure Functions, which turn an outside event into a call to the core
│   ├── Tokens/       TokenFunction
│   ├── Ingest/       WebhookFunction
│   ├── Processing/   ProcessorFunction
│   ├── Recovery/     M2: the sweep and the daily check
│   └── Admin/        M4: re-run, re-queue, store setup
├── Core/             what the order plane does; never uses an Azure, SQL or HTTP type
│   ├── Tokens/       TokenService (ADR-0022 §1)
│   ├── Ingest/       IngestService
│   ├── Processing/   ProcessingService
│   ├── Outbox/       OutboxSender
│   ├── Rules/        StatusTransitions, ResultClassifier, the breaker
│   └── Ports/        the interfaces the core needs, in its own words
└── Adapters/         the outside world: each one implements a port
    ├── Sql/          RelayDbContext; Tables/, one row class and its configuration per table;
    │                 Migrations/; the repositories; relay-users.sql and relay-check.sql, run by the deploy
    ├── Queues/       Service Bus and Queue Storage
    ├── Pos/          the POS client
    ├── KeyVault/     the POS key store (ADR-0022)
    └── Platforms/    one folder per platform, such as GrabAdapter (ADR-0007)
```

- **Dependencies point inward.** `Functions/`, `Access/`, `Models/` and `Adapters/` use `Core/`. `Core/` uses neither (only `Config/`'s plain settings classes, which every zone may read), and never names an Azure SDK, EF Core or `HttpClient` type. So `Core/` compiles, and is unit tested, with no outside system.
- **A port is written in the core's words, not the outside system's.** For example, "send this order message at 10:05", not "schedule a Service Bus message". Swapping the outside system changes an adapter, never `Core/`.
- **Receiving isn't an adapter's job.** A function receives the trigger. The processor settles its own message, last, with the runtime's automatic completion turned off ([Learn](https://learn.microsoft.com/azure/azure-functions/functions-bindings-service-bus-trigger#peeklock-behavior)):
  - it completes the message after the result write, or when the order needs no work;
  - it dead-letters a body it can't read, because redelivering it can't help;
  - it leaves a message whose order another run holds, so Service Bus delivers it again when the lock runs out. Abandoning would bring it straight back.
  - When it throws, Service Bus redelivers the message. `Adapters/Queues/` only sends.
- **The outbox sender sits in the core with the services.** It coordinates two ports: the outbox repository and the queues. Every service that writes outbox rows calls it after its commit, and the sweep calls it for the rows still unsent ([ADR-0003 §5](0003-order-plane.md#5-who-sends-outbox-rows)).

| Piece | Does | Never |
|---|---|---|
| **Access check** (`*Check`) | Checks the caller before the function runs, attached only to the functions that caller uses: Grab's token for the webhook, an Entra token with `Orders.Admin` for the admin endpoints and `/health/ready` ([ADR-0022](0022-order-plane-security.md)). It replies 401 or 403 itself. | Reads the order, or calls a service |
| **Function** (`*Function`) | Reads the trigger's input, calls one service, and turns its result into the reply | Holds logic or SQL |
| **Service** (`*Service`) | Runs one use case's steps, in the order ADR-0003 lists them, and owns its transaction | Writes SQL |
| **Rules** | Pure code: which status moves are allowed ([ADR-0003 §8](0003-order-plane.md#8-order-statuses)), which status a POS answer leads to ([§7](0003-order-plane.md#7-classifying-results-did-the-pos-answer)), and the breaker's arithmetic | Touches I/O |
| **Platform adapter** (`*Adapter`) | Translates one platform's payload: reads the envelope, and maps the order to our own shape ([ADR-0007](0007-platform-adapters.md)) | Touches I/O |
| **Outbox sender** (`OutboxSender`) | Sends a service's outbox rows after its commit and marks them submitted, sends every row still unsent for the sweep, and posts a sweep request when a send fails | Writes SQL itself, or uses the Service Bus SDK |
| **Queues adapter** | The only code that sends to the queues: an order message to Service Bus, now or scheduled, and a sweep request to Queue Storage | Touches SQL, or receives |
| **POS client and key store** | Calls the POS's API with a per-call timeout and nothing else ([ADR-0003 §7](0003-order-plane.md#7-classifying-results-did-the-pos-answer)), and reads a POS customer's key from Key Vault, cached ([ADR-0022 §3](0022-order-plane-security.md#3-processor--pos-the-poss-contract)) | Retries, or decides what an answer means |
| **Repository** (`*Repository`) | All SQL, in methods named after what the use case does, such as `TryClaimAsync` or `SaveResultAsync` | Commits, or offers a generic `GetById` or `Update` |

- **Services never see a token.** The access check has already run, so a service gets only the order. Which store an order is for isn't an access question: the processor looks it up ([ADR-0022 §2](0022-order-plane-security.md#2-which-store-is-this-for-authorization-in-the-processor)).
- **Issuing a token and checking one are separate pieces.** `TokenService` checks Grab's client secret, then has `JsonWebTokenHandler` write and sign the token with the signing key. The access check verifies each order's token with the public key, and never calls the token service. They share only facts: the issuer, the audience and the keys ([ADR-0022 §1](0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect)). The admin access check verifies Entra's tokens, which we never issue.
- **One service per use case, not one `OrderService`.** Each service's constructor takes only what its use case uses.
- **The token endpoint has a service too.** `TokenService` runs [ADR-0022 §1](0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect)'s checks on the client and the scope, then has `JsonWebTokenHandler` write and sign the token. It touches no SQL, so `TokenFunction` stays free of logic like every other function.
- **One repository per group of tables that change together:** an order with its versions and results, the outbox, and a store's setup with its breaker.
- **A status move is decided in C# and guarded in SQL.** `StatusTransitions` says whether a move is allowed. The repository applies it with the expected status in its `WHERE`, because another writer may have moved the order first ([ADR-0003 §2](0003-order-plane.md#2-ingest-save-then-send), step 5).
- **Every outside system sits behind a port in `Core/Ports/`:** the repositories, the queues, the POS client, the key store and the platform adapters ([ADR-0007](0007-platform-adapters.md)). The outbox sender gets an interface too, so the services that call it can be tested without it. A service's branches can then be tested with fakes (§4).
- **Rules get no interface.** They're pure and always tested as themselves, so services call them directly.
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
- **After the bundle, the deploy creates the order plane's database user**, as the deployer ([M1.6 B](../../superpowers/order-plane/specs/2026-12-08-m1-6-relay-database-design.md#the-order-planes-identity-and-its-database-user)).
  - `relay-users.sql` creates the user and its grants from the [data model](../../architecture/data-model.md#databases). It's safe to run again, so every deploy applies it, and a changed grant reaches live the same way a migration does.
  - `relay-check.sql` then signs in as that user and fails the deploy unless the insert-only tables refuse its `UPDATE`.
- **The order plane's own identity reads and writes rows, and can't change the schema.** A cold start never checks for migrations, so a call to `/oauth/token` or `/alive` never wakes the database.
- **On a laptop and in tests**, the database is a throwaway container:
  - the app applies its migrations when it starts, in Development only;
  - the integration tests' setup applies them.
- **A migration keeps the running code working.** The schema goes out about a minute before the code, so a column is added before any code uses it, and dropped only after the code has stopped using it.
- **A schema change is undone by a new migration**, in a revert pull request ([ADR-0025 §7](../general/0025-ci-cd-and-deployment.md#7-after-a-deploy-the-alive-check-when-something-breaks-revert)).
- **The migrations live in `Adapters/Sql/`, next to the `DbContext`.**

### 4. Tests

| What | How | Level ([ADR-0021](0021-order-plane-testing.md#test-levels)) |
|---|---|---|
| Rules | Plain unit tests: facts in, decision out. One case per row of [ADR-0003 §7](0003-order-plane.md#7-classifying-results-did-the-pos-answer), and one per allowed or refused status move | Unit |
| Platform adapters | A Grab-shaped order from `simulators/GrabOrders` in, our order shape out. A fake second adapter proves the pipeline needs no change ([ADR-0007](0007-platform-adapters.md)) | Unit |
| Access checks | Tokens built in the test: a good one passes; an expired one or the wrong issuer gets 401; the wrong platform, scope or role gets 403 | Unit |
| A service's branches, and the outbox sender: a wrong secret or scope, no store, breaker open, lease held, a 409, a failed send that requests a sweep | Fakes passed through the constructor (§5) | Unit |
| Repositories: the conditional updates, duplicate keys, the data model's rules | Against SQL Server in Testcontainers, built by the same migrations as live (§3) | Integration |
| The queues adapter: send, and scheduled send | Against the Service Bus emulator in Testcontainers | Integration |
| Functions, and the whole journey | No unit tests, because functions hold no logic. The scenario tests cover them | Scenario |
| The POS client | Against the mock POS, in the scenario tests | Scenario |
| The key store | Only once deployed: Key Vault has no local emulator, so runs on a laptop use stand-ins ([ADR-0022](0022-order-plane-security.md)) | Azure only |

### 5. Wiring: dependency injection

- **No piece creates the pieces it uses.** It asks for them in its constructor, and `Program.cs` is the only place that names the real classes. A constructor therefore lists everything its piece can touch.

| Lifetime | Pieces | Why |
|---|---|---|
| Per function execution (scoped) | The `DbContext`, repositories, services, the outbox sender | One execution's repositories share one `DbContext`, so their changes commit together (§2). A `DbContext` isn't thread-safe, and the connection pool already shares the real connections ([Learn](https://learn.microsoft.com/ef/core/performance/advanced-performance-topics#connection-pooling-considerations)). |
| Per use (transient) | The POS client | It's a typed HTTP client, which `AddHttpClient` registers as transient, so `IHttpClientFactory` can renew its connections ([Learn](https://learn.microsoft.com/dotnet/core/extensions/httpclient-factory#avoid-typed-clients-in-singleton-services)) |
| Whole app (singleton) | The queues adapter, the key store, the access checks, the signing key, the platform adapters (keyed by platform code, [ADR-0007](0007-platform-adapters.md)) | Service Bus clients are created once and shared ([Learn](https://learn.microsoft.com/azure/service-bus-messaging/service-bus-performance-improvements#reusing-factories-and-clients)). The key store and the access checks keep their keys cached, the signing key is loaded once, and the adapters hold no state. |
| Not registered | Rules | Pure code, called directly |

- **A whole-app piece never holds a per-execution piece**, or that piece would be shared by every execution ([Learn](https://learn.microsoft.com/dotnet/core/extensions/dependency-injection/service-lifetimes#scoped)). That's why the queues adapter has no database access, and the outbox sender, which needs both, lives per execution. The same goes for the POS client: Learn warns against holding a typed HTTP client in a singleton, so only the processing service holds it.

## Options considered

### Option A: Ports and adapters, in one project (chosen)

| Dimension | Assessment |
|---|---|
| Complexity | Low: three folders (`Functions/`, `Core/`, `Adapters/`) in one project |
| Cost | None |
| Scalability | A second platform adds a folder under `Adapters/Platforms/` and one registration. No service or repository changes, because the repositories store raw payloads. |
| Team familiarity | High: the shape of Clean Architecture that Learn describes, plus EF Core |

**Pros:**
- A service reads like ADR-0003's steps, with no SQL in the way.
- SQL with several callers, such as the outbox and status writes, lives in one place.
- Services can be tested quickly with fakes, and the SQL is tested for real.

**Cons:**
- A port for each outside system.
- The inward rule (`Core/` never names an outside type) is kept by review and by `order-plane/CLAUDE.md`, not by the compiler.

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

**Cons:** the order plane has little domain logic beyond `Rules/`, so `Domain/` would be nearly empty, and `Application/` would mostly forward to it. Option A keeps the same inward rule with one zone, `Core/`, in place of the two.

### Other alternatives

| Option | Why not |
|---|---|
| Plain layers (function → service → repository), with each interface next to its class | The services would depend on the data layer, so the core couldn't compile or be tested without it. The interfaces would have no clear owner. |
| Clean Architecture as separate projects | [ADR-0024 §2](../general/0024-monorepo-layout.md#2-one-project-per-app-split-only-for-a-reference) allows a second project only when something outside the app must reference part of it |
| A generic repository (`IRepository<T>`) | It can't express the lease claim or the guarded result write, because a generic `Update(entity)` has no condition |
| Dapper or plain SqlClient | We would write the unit of work, the retries and the migrations ourselves. EF Core gives the `DbContext` as the unit of work, a retrying execution strategy, migrations and `ExecuteUpdateAsync`. |
| A mediator library | One service per trigger, called by one function: a mediator would add indirection with nothing to route |
| Migrations applied when the app starts | The app's identity would need rights to change the schema. Every cold start would read the migrations table, waking the database even for calls that never touch SQL. |
| A SQL database project (DACPAC) | Each table would be defined twice, in SQL and in the EF Core model, and kept in step by hand |
| A separate migrations project | Learn suggests one when the app project is platform-specific, such as Azure Functions ([Learn](https://learn.microsoft.com/ef/core/managing-schemas/migrations/projects)). It's needed only if the EF Core tools can't build the Functions project. ADR-0024 would allow it, since the bundle would then reference the `DbContext`. |

## Trade-off analysis

The order plane is a few use cases with exact SQL and a shared outbox, between seven outside systems. Option A keeps each use case's steps readable in its service, keeps the SQL that several services need in one repository, and puts every outside system behind a port the core owns. It adds a port per outside system. Option B's isolation would cost copied outbox SQL, and Option C's extra layers would mostly forward calls. Applying migrations in the deploy keeps the app's identity unable to change the schema, and keeps cold starts away from SQL. It costs one deploy step.

## Consequences

- **Easier:**
  - a service reads like ADR-0003;
  - all SQL is in `Adapters/Sql/`;
  - a second platform touches only `Adapters/Platforms/`;
  - the schema has one definition.
- **Harder:**
  - a migration must keep the code it replaces working for about a minute;
  - the deploy needs the deployer as a database user, and the runner let through the SQL firewall for that step only.
- **Revisit when:** a use case needs a query EF Core can't express well. It then gets raw SQL inside its repository (`FromSql`, `ExecuteSql`), and the layers don't change.

## Action items

1. [x] Write [`order-plane/CLAUDE.md`](../../../order-plane/CLAUDE.md) with these rules.
2. [ ] Build `Adapters/Sql/`: `RelayDbContext`, the repositories and the first migration (M1).
3. [x] Add the migration step to the deploy workflow, with the deployer as a database user and the runner's IP let through for that step only. It comes with the free databases of [ADR-0008](../general/0008-zero-cost-hosting.md#action-items) (M1).
