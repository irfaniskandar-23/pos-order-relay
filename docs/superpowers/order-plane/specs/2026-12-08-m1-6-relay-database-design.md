# M1.6 Relay database: design

- **Group:** order-plane
- **Builds on:** [data model](../../../architecture/data-model.md) (the source of truth for every table), [ADR-0026 §2–3](../../../adr/order-plane/0026-order-plane-code-structure.md#2-data-access-with-ef-core), [ADR-0021](../../../adr/order-plane/0021-order-plane-testing.md#data-model-tests), [ADR-0008](../../../adr/general/0008-zero-cost-hosting.md), [ADR-0025 §4](../../../adr/general/0025-ci-cd-and-deployment.md#4-deploy-only-what-changed)
- **Plans:** one per pull request, written after this design is approved

## Why

The webhook (next) saves orders, so the `relay` database must exist first, both on a laptop and live. All eight relay tables are built at once: they're fully designed, and one first migration is easier to review than eight small ones.

## Goals

- **The data model's eight `dbo` tables exist exactly as written:** `PosCustomers`, `PosStores`, `PlatformStores`, `PosStoreBreakers`, `Orders`, `OrderVersions`, `OutboxMessages`, `ProcessingResults`. Every column type, `NULL`, default, key, `CHECK`, collation, constraint name and index in [data-model.md](../../../architecture/data-model.md#order-plane-relay-database) is reproduced, including the computed `PayloadHash` and `OrderVersions`' out-of-row payloads.
- **The EF Core model and its migrations are the one definition** ([ADR-0026 §3](../../../adr/order-plane/0026-order-plane-code-structure.md#3-schema-changes-ef-core-migrations-applied-by-the-deploy)). No SQL script and no Bicep holds a table.
- **On a laptop**, `aspire run` gives the order plane a `relay` database with the tables already in it.
- **Live**, a deploy creates the server and database, applies migrations as the deployer, and lets the order plane's identity read and write rows only.

## Not in M1.6

| Item | Why, and where it's picked up |
|---|---|
| The `ops` schema and its read objects (`ops.OrderList`, `ops.OrderTimeline`, …) | M3, with the portal ([ADR-0026 §3](../../../adr/order-plane/0026-order-plane-code-structure.md#3-schema-changes-ef-core-migrations-applied-by-the-deploy)). So are `CREATE SCHEMA ops` and the two `GRANT SELECT ON SCHEMA::ops` lines. |
| The `app-ops-portal` user, and the `ops` and `mockpos` databases | With the ops portal and the mock POS, which own them |
| Repositories and their methods | With the webhook and the processor, which define what each method does ([ADR-0026 §1](../../../adr/order-plane/0026-order-plane-code-structure.md#1-ports-and-adapters-in-one-project)) |
| The data model tests that need a repository: `UpdatedAt` moves, `PosOrderId` set once, status moves, errors 2627 and 2601 as "already stored" | With the repository each one guards ([ADR-0021](../../../adr/order-plane/0021-order-plane-testing.md#data-model-tests)) |
| `/health/ready` touching the database | With the admin endpoints ([ADR-0022 §4](../../../adr/order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready)) |

## Approaches

| | Approach | Trade-off |
|---|---|---|
| **Chosen** | **Two pull requests: A, the tables in C# (local only); then B, Azure** | Each PR is read in one sitting. A is proven against a real SQL Server in containers before anything costs a wake on Azure. |
| | One pull request for both | Too big to read at once: EF configuration for eight tables, plus Bicep, the workflow and permissions |
| | Azure first, then the tables | The deploy step would have no migrations to run, so it can't be proven |
| | A DACPAC (SQL database project) for the schema | Rejected in ADR-0026 §3: each table would be defined twice, in SQL and in the EF model |

## Pull request A: the tables in C#

### Code

All in `order-plane/src/OrderPlane.Functions/Adapters/Sql/` ([ADR-0026](../../../adr/order-plane/0026-order-plane-code-structure.md#1-ports-and-adapters-in-one-project)):

- **`RelayDbContext`**, with one `DbSet` per table.
- **One row class per table**, named after one row (`Order`, `OrderVersion`, …), with properties named exactly like the columns, and **one `IEntityTypeConfiguration` per table** holding its types, keys, checks and indexes. A configuration reads next to its table in the data model.
- **The first migration**, generated from the model. Only what EF Core can't express goes in as `migrationBuilder.Sql(...)`: today that's `sp_tableoption` for out-of-row payloads.
- **`OrderStatus` and `ProcessingType` enums** in `Core/`, mapped to their `varchar(20)` codes by one converter in `Adapters/Sql/` (`RETRY_SCHEDULED` ↔ `RetryScheduled`), as the data model's [where rules live](../../../architecture/data-model.md#where-rules-live) says. `PosCall` and `ResultStatus` use the same pattern.

| Data model feature | EF Core mapping (the plan checks each against Learn) |
|---|---|
| `UNIQUE` constraint, also a foreign key's target (`PosCustomerId`, `PosStoreId`, `(OrderId, Version)`) | Alternate key, named `UQ_…` |
| Filtered unique index `UQ_Orders_PosOrderId_PosCustomerId` | Unique index with `HasFilter` |
| `CHECK` constraints | `HasCheckConstraint`, with the data model's names and SQL |
| `DF_…` defaults | `HasDefaultValueSql`, with the constraint named |
| `IDENTITY(1000,1)` on `OutboxMessages` | Identity seed 1000 |
| `RawPayload`'s UTF-8 collation | Column collation |
| `PayloadHash` | Stored computed column |
| Included columns on `IX_Orders_CreatedAt` and others | `IncludeProperties` |

### Wiring

- **Aspire:** the order plane references the `relay` database that `AppHost.cs` already declares, and waits for it.
- **The app:** `RelayDbContext` is registered per function execution ([ADR-0026 §5](../../../adr/order-plane/0026-order-plane-code-structure.md#5-wiring-dependency-injection)), with EF Core's retrying execution strategy on ([§2](../../../adr/order-plane/0026-order-plane-code-structure.md#2-data-access-with-ef-core)). The helper that registers it lives in `Extensions/`.
- **Development only:** the app applies its migrations at start-up. Live never does, so a cold start never wakes the database (§3).

### Tests

A new `order-plane/tests/OrderPlane.IntegrationTests` project, against SQL Server in Testcontainers, built by the same migrations as live:

| Test | Guards |
|---|---|
| The migrations apply to an empty database | The first migration runs |
| The model has no changes missing from a migration | Nobody edits a configuration and forgets the migration. Runs locally, so the build catches it before CI. |
| Matching columns have one type and one collation in every table | [ADR-0021](../../../adr/order-plane/0021-order-plane-testing.md#data-model-tests), [keys](../../../architecture/data-model.md#keys-and-relationships) |
| Every enum value is accepted by its `CHECK` | ADR-0021 |
| A payload with Chinese characters, saved through EF, hashes to the SHA-256 of its UTF-8 bytes | ADR-0021 and the [DBA notes](../../../architecture/data-model.md#dba-notes): `nvarchar` parameter, no `?` |
| Every constraint and index name in the data model exists in the database | The names the data model chose, read from `sys.objects` and `sys.indexes` |

Plus one scenario test: under Aspire, the order plane starts and the `relay` database has the eight tables.

## Pull request B: Azure

### ADR first (rule 1)

ADR-0026 §3 says who runs migrations, but not who creates the app's database user. Add to §3, with the date line:

- **A deploy step after the bundle creates the order plane's user and grants**, as the deployer, from the data model's `relay` script (the `dbo` lines only until M3). It's written to run again safely (`IF NOT EXISTS`), so every deploy applies it. Grants are part of the database's definition, so a changed grant reaches live the same way a migration does.

### The order plane's identity and its database user

The deployer is a service principal. When a service principal runs `CREATE USER … FROM EXTERNAL PROVIDER`, the SQL server's own identity must hold Entra's tenant-wide Directory Readers role ([CREATE USER, Arguments](https://learn.microsoft.com/sql/t-sql/statements/create-user-transact-sql#arguments)). Bicep and the deployer can't grant that role. So:

- **The order plane gets a user-assigned identity**, created in Bicep, in place of its system-assigned one. Its storage, Key Vault and SQL connections name that identity's client ID.
- **The user is created without a directory lookup:** `CREATE USER [func-order-plane] WITH SID = <client ID>, TYPE = E` ([CREATE USER, example K](https://learn.microsoft.com/sql/t-sql/statements/create-user-transact-sql#examples)). The data model's user name stays as written, and its script changes to this form first.

### Bicep (`infra/main.bicep`)

- **A logical SQL server**, Entra-only sign-in, with the deployer identity as its Entra admin.
- **The `relay` database** on the free tier, set to pause until next month when the free amount runs out ([ADR-0008 action item 1](../../../adr/general/0008-zero-cost-hosting.md#action-items)).
- **The free-amount-remaining alert** on the database ([ADR-0008 action item 2](../../../adr/general/0008-zero-cost-hosting.md#action-items)).
- **Firewall:** "Allow Azure services" so the Function App can connect without a network of its own. The runner's IP is let in only for the migration step and removed afterwards, even if the step fails ([ADR-0026 action item 3](../../../adr/order-plane/0026-order-plane-code-structure.md#action-items)).
- **The Function App's `relay` connection string**, signing in with its managed identity. No password exists anywhere.
- Bicep creates an empty database and nothing inside it.

### Deploy workflow

When `order-plane/` changes, in this order: Bicep → build the migration bundle → let the runner's IP in → run the bundle as the deployer → run the user-and-grants script → remove the runner's IP → deploy the order plane → the `/alive` check ([ADR-0025 §4](../../../adr/general/0025-ci-cd-and-deployment.md#4-deploy-only-what-changed)). A failed migration stops the deploy before the code goes out.

### Proof

After the merge and deploy, from the owner's laptop as the admin: the eight tables exist; the order plane's user can `SELECT`, `INSERT` and `UPDATE`, and gets error 229 on `UPDATE dbo.OrderVersions`.

## Decisions made in this design (the owner may change them)

- Row classes are named after one row (`Order`), not suffixed (`OrderRow`). If `Core/` later needs its own `Order`, the row class is renamed then.
- `OrderStatus` and `ProcessingType` live in `Core/`, because `Rules/` decides status moves with them. The folder is named in the plan, and ADR-0026's layout updated if it's new.
- The user-and-grants script runs on every deploy, rather than once by hand.
- "Allow Azure services" on the SQL firewall, rather than a private network, at demo scale ([ADR-0008](../../../adr/general/0008-zero-cost-hosting.md)).
- The order plane uses a user-assigned identity, and its database user is created `WITH SID`. A system-assigned identity would need the tenant-wide Directory Readers role, or Graph read access for the deployer.

## Left to the builder

- Whether EF Core 10 names default constraints directly, or the migration needs the names set another way. Checked against Learn in the plan.
- How the migration bundle is built from a Functions project (a design-time `DbContext` factory if the tools need one).
- How the deploy workflow runs the grants script as the deployer (`sqlcmd` with an Entra token, or similar), checked against Learn.
- The exact Aspire calls, checked against aspire.dev.
