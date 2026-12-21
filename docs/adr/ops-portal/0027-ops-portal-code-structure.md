# ADR-0027: Ops portal: code structure, data access, access checks and errors

- **Status:** Accepted
- **Date:** 2026-12-12. Revised 2026-12-12: how the API is tested (§7), and error bodies carry the trace ID (§4); the pattern folders and laptop sign-in (§1, §3); the DTO fields point to the API contract (§6). Revised 2026-12-13: the catalog lookup reads `shared/ErrorCatalog`. Revised 2026-12-14: middleware sets the signed-in user once per request (§1); the API's OpenAPI document (§6). Revised 2026-12-15: the React page's tests come after its code (§7). Revised 2026-12-16: every response carries the `Trace-Id` header (§4). Revised 2026-12-17: M4's client, audit repository, ops migrations and CSRF check (§1–§3).
- **Deciders:** Project owner

## Context

[ADR-0024 §2](../general/0024-monorepo-layout.md#2-one-project-per-app-split-only-for-a-reference) makes the ops portal's API one project, `OpsPortal.Api`, with its code in folders. This ADR decides how the code inside it is organized, how it reads SQL, where the sign-in check runs and how errors reach the browser. It answers Q11.

**Forces**
- **The portal only reads.** It reads the relay database through the `ops` views and function, with `SELECT` on `ops` only ([ADR-0014 §3](0014-ops-portal.md#3-reads-come-straight-from-the-relay-databases-ops-views)). The order plane owns those objects and creates them with its migrations ([ADR-0026 §3](../order-plane/0026-order-plane-code-structure.md#3-schema-changes-ef-core-migrations-applied-by-the-deploy)).
- **A few reads, each for one part of the page:** the order list with its cards, one order's panel, the store list and the system strip ([PRD §7.2](../../product/prd.md#72-ops-portal-page)). One page load must wake the database at most once ([ADR-0014 §2](0014-ops-portal.md#2-one-page-loaded-on-demand)).
- **Between the request and the SQL sits real logic:** masking that depends on the role and fails closed ([ADR-0014 §5](0014-ops-portal.md#5-masking-on-the-server-with-an-allow-list-per-platform)), the error catalog's words ([PRD §7.5](../../product/prd.md#75-error-catalog)), one "now" for a page's cards and rows, the latest day with orders when a period is empty, and an order's next step ([PRD OPS-3 to OPS-5](../../product/prd.md#72-ops-portal-page)).
- **Few outside systems:** the relay database now, then the ops database and the order plane's re-run endpoint in M4 ([ADR-0014 §4](0014-ops-portal.md#4-re-runs-go-through-the-order-planes-admin-endpoint)). The order plane has seven, which is why it puts a port in front of each ([ADR-0026 §1](../order-plane/0026-order-plane-code-structure.md#1-ports-and-adapters-in-one-project)).
- **The API is locked by default** ([ADR-0023 §1](0023-ops-portal-security.md#1-people--ops-portal-sign-in-bff-and-csrf)), and the free database sleeps, so reads need retries ([ADR-0008](../general/0008-zero-cost-hosting.md)).
- **The frontend stays thin** ([ADR-0014 §1](0014-ops-portal.md#1-a-separate-app-on-the-free-app-service-f1-plan)), so the API returns what the screen shows, already counted and masked.

## Decision

### 1. Controller → service → repository, in five folders

```mermaid
flowchart LR
    MW["Middleware<br/>who is this, which role"] --> CT["Controllers<br/>HTTP in, HTTP out"]
    CT --> SV["Services<br/>one per part of the page"]
    SV --> RE["Repositories<br/>all SQL"]
    RE --> DB[("Relay DB<br/>ops views")]
```

```
OpsPortal.Api/
├── Program.cs     the wiring and the order of the request pipeline (§3, §5)
├── Middleware/    runs before a controller: the identity handler, the signed-in user and the CSRF check
├── Controllers/   the /api routes, one controller per part of the page, such as OrdersController
├── Services/      one service per part of the page, such as OrderListService, with its interface;
│                  plus the masker and the catalog lookup, which services call
├── Repositories/  the repositories with their interfaces, and the DbContext they share
├── Clients/       the order plane's admin door: the client, its settings and the local stand-in for Entra (M4)
└── Models/        the DTOs sent to the React page, one folder per part of the page
```

- **Folders are named after what they hold**, so `Repositories/` says the pattern. **The five pattern folders appear with their first file; any other folder appears when it has a second.** A settings class lives next to the code that reads it, and `Program.cs` registers everything itself until it grows.

| Piece | Does | Never |
|---|---|---|
| **Identity handler** (`Middleware/`) | Turns the identity headers into the signed-in person, with their role (§3) | Reads data |
| **Controller** (`*Controller`) | Reads the request, calls one service through its interface, and returns its result | Holds logic, or touches SQL |
| **Service** (`*Service`) | Runs one read's steps: ask the repository, mask what this role mustn't see, add the catalog's words, and build the reply | Reads headers, or writes SQL |
| **Masker** | Pure code: walks a payload and masks every field not on the platform's safe list, using `shared/SafeFields` | Touches I/O |
| **Catalog lookup** | A reason code's title, explanation, who can fix it and whether a re-run helps. It reads `shared/ErrorCatalog` ([ADR-0024 §3](../general/0024-monorepo-layout.md#3-code-two-projects-need-goes-into-a-small-project-of-its-own)). | Touches SQL |
| **Repository** (`*Repository`) | All SQL, in methods named after what the page asks, such as `GetOrderListAsync` | Writes, except the audit log's inserts ([ADR-0014 §6](0014-ops-portal.md#6-audit-log-in-its-own-free-database)), or offers a generic `GetById` |

- **Controllers hold no logic**, like the order plane's functions. The steps live in a service, where they can be read and tested in one place.
- **Controllers depend on service interfaces, and services on repository interfaces**, such as `IOrderListService` and `IOpsReadRepository`. Each layer can then be tested with a fake of the one below it. The interface sits next to its class.
- **The masker and the catalog lookup have no interface.** They're pure, so they're always tested as themselves, like the order plane's rules.
- **A service gets the signed-in person as a plain value** (who, and which role), never the headers. Middleware reads it once per request into a scoped `SignedInUser`, which controllers and services ask for in their constructor, so no method passes it along. Masking depends on the role, so the service decides what the person sees.
- **The relay has one read repository.** `RelayRepository` reads its `ops` objects. The portal's own database has `AuditRepository` for re-run audits and `AssistantHistoryRepository` for saved chat history.
- **Controllers, not minimal APIs.** Learn recommends minimal APIs for new projects, and lists controllers for teams familiar with the MVC pattern ([Learn](https://learn.microsoft.com/aspnet/core/fundamentals/apis#choosing-between-approaches)). The owner chose controllers for that familiarity. The routes sit under `/api`.

### 2. Data access: EF Core over the `ops` objects

- **Each `ops` view is a keyless entity type, mapped with `ToView`.** EF Core treats it as read-only and never creates it in a migration ([Learn](https://learn.microsoft.com/ef/core/modeling/keyless-entity-types#mapping-to-database-objects)).
- **`ops.OrderList` is mapped with `HasDbFunction`,** so the list's filters, sorting and paging are LINQ on top of the function, and run in SQL ([Learn](https://learn.microsoft.com/ef/core/querying/user-defined-function-mapping#mapping-a-queryable-function-to-a-table-valued-function)).
- **The portal has no migrations for the relay database.** The order plane owns the `ops` objects, and the portal's identity can only `SELECT` them. A column the portal needs is added by an order plane migration first.
- **The `ops` objects are built in the same branch as the portal code that first reads them,** because a migration and the code that first uses it are one reviewable outcome.
- **Retries are on**, through EF Core's retrying execution strategy, because the free database may be asleep ([Learn](https://learn.microsoft.com/ef/core/miscellaneous/connection-resiliency)).
- **The order list returns the cards and the first page of rows from one service call,** so one page load wakes the database at most once ([ADR-0014 §2](0014-ops-portal.md#2-one-page-loaded-on-demand)).
- **The ops database is the portal's own:** `OpsDbContext` and its migrations in `Repositories/Migrations/` create the audit log and Assistant history. The deploy applies them like the relay's ([ADR-0026 §3](../order-plane/0026-order-plane-code-structure.md#3-schema-changes-ef-core-migrations-applied-by-the-deploy)).

### 3. Access: the identity headers become the signed-in person

- **An authentication handler reads `X-MS-CLIENT-PRINCIPAL`** and turns it into the signed-in person, with their provider ID and role ([ADR-0023 §2](0023-ops-portal-security.md#2-roles-in-the-portal)). It's registered as the app's one authentication scheme, so `UseAuthentication` runs it on every request ([Learn](https://learn.microsoft.com/aspnet/core/security/authentication/#authentication-concepts)).
- **No identity headers means an anonymous request, not an error.** The handler returns "no result", and the landing page stays public.
- **Every `/api` route requires a signed-in person,** set once for all of `/api` rather than on each controller, so a forgotten attribute can't leave a route open. An anonymous request gets `401`, so the API stays locked until sign-in is switched on ([ADR-0023 §1](0023-ops-portal-security.md#1-people--ops-portal-sign-in-bff-and-csrf)).
- **A route that needs a role says so**, such as `[Authorize(Roles = "Admin")]` for re-runs in M4. A signed-in person without the role gets `403`.
- **`UseAuthentication` runs before `UseAuthorization`**, because authorization reads the person that authentication built.
- **On a laptop, a pretend person from `appsettings.Development.json` signs in** ([ADR-0023 §1](0023-ops-portal-security.md#1-people--ops-portal-sign-in-bff-and-csrf)).
- **The CSRF middleware** ([ADR-0023 §1](0023-ops-portal-security.md#1-people--ops-portal-sign-in-bff-and-csrf), layer 3) refuses a POST, PUT, PATCH or DELETE on `/api` whose `Sec-Fetch-Site` isn't `same-origin`.

### 4. Errors: Problem Details, never a stack trace

- **`AddProblemDetails` and the built-in exception handler** turn any unhandled exception into a `500` in the standard Problem Details shape ([Learn](https://learn.microsoft.com/aspnet/core/fundamentals/error-handling-api)). The browser never gets a stack trace.
- **The response carries no exception text outside Development.** The trace ID that ties a failure to its logs is already on every request ([ADR-0009](../general/0009-local-development.md)). ASP.NET Core's Problem Details already returns it as `traceId` in every error body, so support staff can quote it. Every response, successful or not, also carries it in the `Trace-Id` header ([ADR-0009](../general/0009-local-development.md#decision) decision 3).

### 5. Wiring: dependency injection

| Lifetime | Pieces | Why |
|---|---|---|
| Per request (scoped) | The `DbContext`, repositories and services, each registered by its interface | A `DbContext` isn't thread-safe, and the connection pool already shares the real connections ([Learn](https://learn.microsoft.com/ef/core/performance/advanced-performance-topics#connection-pooling-considerations)) |
| Whole app (singleton) | The masker and the catalog lookup | They hold no per-request state, and the safe lists and the catalog are loaded once |

- **No piece creates the pieces it uses.** It asks for them in its constructor, and `Program.cs` is the only place that names the real classes.
- **How each piece is tested is in §7.**

### 6. The contract with the React page

- **Every response body is a DTO in `Models/`**, named with `Dto` ([code style](../../../.claude/rules/code-style.md)).
- **The fields of each DTO are set in the [API contract](../../superpowers/ops-portal/specs/2026-12-12-ops-portal-api-contract-design.md).**
- **The API describes itself in an OpenAPI document**, made by ASP.NET Core's built-in `Microsoft.AspNetCore.OpenApi` ([Learn](https://learn.microsoft.com/aspnet/core/fundamentals/openapi/overview)):
  - **It's written to a file at build time**, `OpsPortal.Api.json` next to the project, and committed ([Learn](https://learn.microsoft.com/aspnet/core/fundamentals/openapi/aspnetcore-openapi#generate-openapi-documents-at-build-time)). The React app generates its TypeScript types from that file, so a frontend developer needs no running server, and a contract change shows in the pull request's diff.
  - **The pull request build fails if the committed file is out of date.**
  - **The app serves it at `/openapi/v1.json` in Development only**, as Learn's template does ([Learn](https://learn.microsoft.com/aspnet/core/fundamentals/openapi/overview)). Any Microsoft account can sign in as a reviewer, so the live site doesn't publish the API's structure.

### 7. Tests

- **Unit tests** cover each service, with hand-written fakes of the repositories below it, and the masker and catalog lookup as themselves.
- **API tests, in `OpsPortal.ApiTests`, start the real app in memory** with `WebApplicationFactory` and send it HTTP requests through the real pipeline: our identity handler, the `/api` lock, `[Authorize]` and Problem Details ([Learn](https://learn.microsoft.com/aspnet/core/test/integration-tests)). They need no database and no Docker, so they run with the build.
- **The API tests run the app as Production.** `WebApplicationFactory` uses Development unless told otherwise, which would show exception details and use the laptop's sign-in stand-in instead of the identity headers.
- **Our identity handler is never swapped out in a test.** Learn's pattern replaces the handler with a test one, which suits an app using a well-tested built-in handler. Ours is our own security code, so the tests send it real identity headers.
- **Database tests, against SQL Server in Testcontainers, come with the `ops` objects**, like the order plane's data model tests ([ADR-0021](../order-plane/0021-order-plane-testing.md#data-model-tests)).
- **The React page's tests come after its code** ([ADR-0028 §8](0028-ops-portal-react-page.md#8-no-react-tests-in-this-iteration)). The runner is [Q10](../../open-questions.md).

## Options considered

### Option A: Controller → service → repository, with interfaces (chosen)

| Dimension | Assessment |
|---|---|
| Complexity | Low: five folders, and an interface for each service and repository |
| Cost | None |
| Scalability | A new part of the page is one controller, one service and repository methods. M4 adds one repository and one client. |
| Team familiarity | High: MVC controllers and a familiar data layer |

**Pros:**
- A service reads like the page's steps: query, mask, explain.
- All SQL is in one folder, against the `ops` objects only.
- Masking and role decisions sit in one place, before anything leaves the server.
- Each layer can be tested with a fake of the layer below.

**Cons:**
- Shaped differently from the order plane, so a reader learns two layouts.
- An interface per service and repository, each with one implementation.

### Option B: Copy the order plane's ports and adapters

`Core/`, `Ports/` and `Adapters/`, as [ADR-0026](../order-plane/0026-order-plane-code-structure.md) does.

| Dimension | Assessment |
|---|---|
| Complexity | Medium: a port for each outside system |
| Cost | None |
| Scalability | Good |
| Team familiarity | High |

**Pros:** one shape across the repository.

**Cons:** the order plane needed ports because seven outside systems and shared write SQL sat behind its use cases. The portal reads one database, so the extra zones would mostly pass calls through.

### Option C: Controller → repository, no services

| Dimension | Assessment |
|---|---|
| Complexity | Lowest |
| Cost | None |
| Scalability | Poor: every new rule lands in a controller |
| Team familiarity | High |

**Pros:** the fewest files.

**Cons:** masking by role, the catalog's words and the next-step text would sit in the controllers, or in the repositories. Testing the masking rule would then need HTTP plumbing or a database.

### Other alternatives

| Option | Why not |
|---|---|
| Minimal APIs | Learn's recommendation for new projects, and fewer files. The owner chose controllers for familiarity, and the portal has few routes, so either works. |
| More folders (`Config/`, `Extensions/`, `Masking/`, `Catalog/`) | Each would start with one file or none. A folder appears when it has a second file. |
| Feature folders (`Orders/` holding its controller, service and SQL) | `ops.OrderList` serves the list, the cards and, in M4, the bulk re-run's selection, and masking serves every part. Shared pieces would sit outside every feature anyway. |
| Dapper or plain SqlClient | Read-only SQL would fit, but the retries would be written by hand. EF Core gives retries, keyless view mapping and composable table-valued functions, and the order plane already uses it. |
| A generic repository (`IRepository<T>`) | It hides which questions the page asks, and the portal never updates |
| A raw middleware for the lock, instead of an authentication handler | It would work, but `401`, `403` and role checks would be written by hand. A handler gets them from ASP.NET Core's authorization. |
| Loading every order into the browser and filtering there | The relay database keeps every order ([data model](../../architecture/data-model.md)), so the download grows each day, and the free plan stops the app for the day when it uses up its CPU or bandwidth quota ([Learn](https://learn.microsoft.com/azure/app-service/web-sites-monitor#quotas)). It would also move counting and filtering into TypeScript, against [ADR-0014 §1](0014-ops-portal.md#1-a-separate-app-on-the-free-app-service-f1-plan). |

## Trade-off analysis

The portal reads one database and holds a small amount of logic that must be right: roles, masking and the catalog. Option A keeps that logic in services, out of the controllers and the SQL, and puts each layer behind an interface so it can be tested alone. It skips the ports the order plane needs for its seven outside systems. Option B's sameness would cost pass-through layers, and Option C's few files would put the rules in the front doors.

## Consequences

- **Easier:**
  - a service reads like the page's steps;
  - all SQL is in `Repositories/`, against the `ops` objects only;
  - the lock and the roles are one handler and a few attributes.
- **Harder:**
  - two layouts in one repository, each fitted to its app;
  - a change to an `ops` object needs an order plane migration before the portal can use it.
- **Revisit when:** the portal starts writing more than the audit log, or gains outside systems beyond M4's two.

## Action items

1. [x] Write `ops-portal/CLAUDE.md` with these rules, in the first code pull request of M3.
2. [x] Build the error handling and the API test project, in the portal's skeleton pull request.
3. [x] Build the identity handler, in the pull request after it.
4. [ ] Create the `ops` objects and the portal's database user, in the same branch as the first read ([ADR-0026 §3](../order-plane/0026-order-plane-code-structure.md#3-schema-changes-ef-core-migrations-applied-by-the-deploy)).
