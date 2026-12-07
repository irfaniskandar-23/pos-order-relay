# M1.6 A Relay schema in C#: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The eight relay tables exist exactly as [data-model.md](../../../architecture/data-model.md#order-plane-relay-database) defines them. They are built by one EF Core migration, applied in Development and in tests.

**Architecture:** `RelayDbContext`, one row class and one `IEntityTypeConfiguration` per table, and the migration all live in `Adapters/Sql/`. Code enums live in `Core/`, stored as their `varchar` codes by one converter. Aspire hands the order plane the `relay` database, and the app migrates it at start-up in Development only.

**Tech Stack:** .NET 10, EF Core 10.0.15 (SQL Server), `Aspire.Microsoft.EntityFrameworkCore.SqlServer` 17.0.1, Testcontainers.MsSql 4.17.0, xUnit v3.

**Spec:** [M1.6 Relay database: design](../specs/2026-12-08-m1-6-relay-database-design.md), pull request A. Read it and [data-model.md](../../../architecture/data-model.md) lines 133–736 first. **The data model's `CREATE TABLE` and `CREATE INDEX` blocks are the specification for every column. Copy names, types and SQL from there, never from this plan's summaries.**

**Branch:** `feat/m1-6-relay-schema`, from `main`.

## Global Constraints

- Every table, column, type, `NULL`, default, key, `CHECK`, collation, constraint name and index matches data-model.md. If EF Core can't produce something, stop and report it; don't change the design.
- Every constraint and index is named exactly as in the data model: 92 names across the eight tables, and no others.
- **No index the data model doesn't list.** Remove EF Core's `ForeignKeyIndexConvention` in `ConfigureConventions`, and declare every index explicitly ([Learn: conventions](https://learn.microsoft.com/ef/core/modeling/bulk-configuration#removing-an-existing-convention)).
- A `UNIQUE` constraint in the data model is an alternate key (`HasAlternateKey(...).HasName("UQ_...")`), never a unique index, because error 2627 and error 2601 differ. The one filtered unique index, `UQ_Orders_PosOrderId_PosCustomerId`, is `HasIndex(...).IsUnique().HasFilter("[PosOrderId] IS NOT NULL")`.
- Text, time, `binary` and `char` columns get an explicit `HasColumnType`, such as `"varchar(20)"` or `"datetimeoffset(3)"`. Defaults use EF 10's named form, `HasDefaultValueSql(sql, "DF_...")` or `HasDefaultValue(value, "DF_...")` ([Learn](https://learn.microsoft.com/ef/core/modeling/generated-properties#default-value-constraint-name)).
- No navigation properties. Relationships are `HasOne<T>().WithMany().HasForeignKey(...).HasPrincipalKey(...)`, with `OnDelete(DeleteBehavior.NoAction)` and the `FK_...` name.
- `Core/` never references EF Core ([order-plane/CLAUDE.md](../../../../order-plane/CLAUDE.md) rule 1).
- Package versions go only in `Directory.Packages.props`.
- Code follows [code-style.md](../../../../.claude/rules/code-style.md) and [comments.md](../../../../.claude/rules/comments.md). Generated migration files are exempt (Task 3).
- `dotnet build PosOrderRelay.slnx` passes with no warnings before every commit. Docker must be running for the integration and scenario tests.

## Review Focus

1. **Live has no `relay` connection string until PR B.** Merging A deploys the order plane, which must still start, and `/alive` must answer `200`. Task 5 checks it.
2. **The F5 debug path without Aspire** (`local.settings.json`) has no `relay` connection string either. In Development the app must still start, skipping the migration. Task 5 checks it.
3. **EF Core's hidden extras:** an index per foreign key, a unique filter on every nullable column, an unnamed default. The exact name-set test in Task 3 catches each of them.
4. **`PayloadHash` must be `NOT NULL` and part of `UQ_OrderVersions_OrderId_PayloadHash`.** EF Core may refuse a computed column in an alternate key, or may leave out `NOT NULL`. Task 4 has a test for both, and the fallback.
5. **`RawPayload` keeps non-Latin characters**, so it's sent as `nvarchar` into a UTF-8 `varchar` column ([DBA notes](../../../architecture/data-model.md#dba-notes)). Task 4 has the Chinese-payload test.

---

### Task 1: Record the layout in ADR-0026

**Files:**
- Modify: `docs/adr/order-plane/0026-order-plane-code-structure.md`. Change the `Sql/` line of the §1 layout to: `RelayDbContext; Tables/, one row class and its configuration per table; Migrations/`. Append to the date line: `Revised 2026-12-08: the Sql/ folder's layout.`
- Add: the spec and this plan.

- [ ] **Step 1:** Make the edits.
- [ ] **Step 2:** Run `python .github/scripts/check_links.py .` Expected: `all links and anchors resolve`.
- [ ] **Step 3: Commit.**

```bash
git add docs/adr/order-plane/0026-order-plane-code-structure.md docs/superpowers/order-plane/specs/2026-12-08-m1-6-relay-database-design.md docs/superpowers/order-plane/plans/2026-12-08-m1-6a-relay-schema.md
git commit -m "docs(order-plane): design the relay database (M1.6)"
```

### Task 2: Code enums and their converter

**Files:**
- Modify: `Directory.Packages.props`. Add a `Database` item group with `Microsoft.EntityFrameworkCore.SqlServer` 10.0.15, `Microsoft.EntityFrameworkCore.Design` 10.0.15, `Aspire.Microsoft.EntityFrameworkCore.SqlServer` 17.0.1, `Microsoft.Data.SqlClient` 6.1.7 and `Testcontainers.MsSql` 4.17.0.
- Modify: `order-plane/src/OrderPlane.Functions/OrderPlane.Functions.csproj`. Reference `Aspire.Microsoft.EntityFrameworkCore.SqlServer` and `Microsoft.EntityFrameworkCore.Design` (`PrivateAssets="all"`).
- Create: `order-plane/src/OrderPlane.Functions/Core/Rules/OrderStatus.cs`, `Core/Outbox/ProcessingType.cs`, `Core/Processing/PosCall.cs`
- Create: `order-plane/src/OrderPlane.Functions/Adapters/Sql/CodeConverter.cs`
- Test: `order-plane/tests/OrderPlane.UnitTests/Sql/CodeConverterTests.cs`

**Interfaces:**
- Produces: `public enum OrderStatus { Received, Queued, RetryScheduled, Completed, Rejected, RequireSetup, Failed }` ([ADR-0003 §8](../../../adr/order-plane/0003-order-plane.md#8-order-statuses)).
- Produces: `public enum ProcessingType { NewOrder, Edit, Retry, Rerun, SetupRelease, Requeue, HealthCheck }`.
- Produces: `public enum PosCall { NotCalled, Answered, NoAnswer }`.
- Produces: `internal sealed class CodeConverter<TEnum> : ValueConverter<TEnum, string> where TEnum : struct, Enum`, with `public static string ToCode(TEnum value)` and `public static TEnum FromCode(string code)`. `RetryScheduled` becomes `RETRY_SCHEDULED` and back.

- [ ] **Step 1: Write the failing tests** in `CodeConverterTests`:

```csharp
[Theory]
[InlineData(OrderStatus.RetryScheduled, "RETRY_SCHEDULED")]
[InlineData(OrderStatus.Received, "RECEIVED")]
[InlineData(ProcessingType.HealthCheck, "HEALTH_CHECK")]
[InlineData(PosCall.NoAnswer, "NO_ANSWER")]
public void A_value_becomes_its_code_and_back<TEnum>(TEnum value, string code) where TEnum : struct, Enum
{
    Assert.Equal(code, CodeConverter<TEnum>.ToCode(value));
    Assert.Equal(value, CodeConverter<TEnum>.FromCode(code));
}

[Fact]
public void An_unknown_code_throws()
{
    Assert.Throws<ArgumentException>(() => CodeConverter<OrderStatus>.FromCode("COMPLETE"));
}
```

The unit tests project needs `InternalsVisibleTo` for `OrderPlane.UnitTests`, if the Functions project doesn't grant it already.

- [ ] **Step 2:** Run `dotnet test --project order-plane/tests/OrderPlane.UnitTests`. Expected: build FAILS, because the types don't exist.
- [ ] **Step 3: Implement** the three enums and `CodeConverter<TEnum>`. `ToCode` puts `_` before every capital letter except the first, then upper-cases. `FromCode` drops the `_`s and parses with `Enum.Parse<TEnum>(..., ignoreCase: true)`, throwing `ArgumentException` for an unknown code. The constructor passes `value => ToCode(value)` and `code => FromCode(code)` to the base constructor. Each enum gets a one-line `<summary>` that links its ADR section.
- [ ] **Step 4:** Run the unit tests. Expected: all PASS.
- [ ] **Step 5: Commit.** `feat(order-plane): store code enums as their codes (M1.6)`

### Task 3: The setup tables, the context and the first migration

**Files:**
- Create: `order-plane/src/OrderPlane.Functions/Adapters/Sql/RelayDbContext.cs`
- Create: `order-plane/src/OrderPlane.Functions/Adapters/Sql/RelayDesignTimeFactory.cs`
- Create: `Adapters/Sql/Tables/` → `PosCustomer.cs`, `PosCustomerConfiguration.cs`, `PosStore.cs`, `PosStoreConfiguration.cs`, `PlatformStore.cs`, `PlatformStoreConfiguration.cs`, `PosStoreBreaker.cs`, `PosStoreBreakerConfiguration.cs`
- Create: `Adapters/Sql/Migrations/` (generated)
- Create: `.config/dotnet-tools.json`, with the local tool `dotnet-ef` 10.0.15
- Modify: `.editorconfig`. Add a section `[order-plane/src/OrderPlane.Functions/Adapters/Sql/Migrations/*.cs]` with `generated_code = true`, so the build's style rules skip generated code.
- Create: `order-plane/tests/OrderPlane.IntegrationTests/OrderPlane.IntegrationTests.csproj` (`OutputType` `Exe`, references `xunit.v3`, `Testcontainers.MsSql` and the Functions project), and add it to `PosOrderRelay.slnx`. Its old `bin/` and `obj/` folders hold no source and can be deleted first.
- Create: `order-plane/tests/OrderPlane.IntegrationTests/RelayDatabase.cs`, `SchemaNamesTests.cs`, `MatchingColumnsTests.cs`
- Test: `order-plane/tests/OrderPlane.UnitTests/Sql/MigrationsTests.cs`

**Interfaces:**
- Consumes: `CodeConverter<TEnum>` (Task 2).
- Produces: `public sealed class RelayDbContext(DbContextOptions<RelayDbContext> options) : DbContext(options)`, with one `DbSet` per table named like the table (`PosCustomers`, …). `OnModelCreating` calls `HasDefaultSchema("dbo")` and `ApplyConfigurationsFromAssembly`. `ConfigureConventions` removes `ForeignKeyIndexConvention`.
- Produces: `internal sealed class RelayDesignTimeFactory : IDesignTimeDbContextFactory<RelayDbContext>`, using `UseSqlServer("Server=design-time-only")`. Its `<summary>`: the EF tools build the model without starting the Functions host. It never connects.
- Produces: `public sealed class RelayDatabase : IAsyncLifetime`, the assembly fixture (`[assembly: AssemblyFixture(typeof(RelayDatabase))]`). It starts `mcr.microsoft.com/mssql/server:2022-latest`, applies the migrations with `MigrateAsync`, and exposes `string ConnectionString` and `RelayDbContext CreateContext()`.
- Row classes: one property per column, named and typed as in the data model (`long` for `bigint`, `short` for `smallint`, `Guid`, `DateTimeOffset`, `bool`, nullable where the column is). Each has a one-line `<summary>` naming what one row is.

- [ ] **Step 1: Write the failing tests.**

`SchemaNamesTests`: a theory, one row per table, holding **every** `PK_`, `UQ_`, `FK_`, `CK_`, `DF_` and `IX_` name that data-model.md gives that table. Task 3 adds the four setup tables, and Task 4 the four order tables (92 names in all).

```csharp
[Theory]
[InlineData("PosCustomers", new[] { "PK_PosCustomers", "UQ_PosCustomers_PosCustomerId", "DF_PosCustomers_CreatedAt", "DF_PosCustomers_UpdatedAt", "CK_PosCustomers_CreatedAt_Utc", "CK_PosCustomers_UpdatedAt_Utc" })]
// …PosStores, PlatformStores (with IX_PlatformStores_PosStoreId), PosStoreBreakers
public async Task A_table_has_exactly_the_data_models_names(string table, string[] names)
```

It reads the names from SQL and asserts **set equality**, so a missing name and an extra name both fail:

```sql
SELECT name FROM sys.objects WHERE parent_object_id = OBJECT_ID('dbo.' + @table) AND type IN ('PK','UQ','F','C','D')
UNION
SELECT name FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.' + @table) AND name IS NOT NULL
```

`MatchingColumnsTests`: a theory, one row per line of the data model's [matching-columns table](../../../architecture/data-model.md#keys-and-relationships) that lies inside `relay`. It asserts each listed `Table.Column` has the same type name, `max_length` and `collation_name` (from `sys.columns` joined to `sys.types`). Task 3 adds `PosCustomerId` (`PosCustomers`, `PosStores`) and `PosStoreId` (`PosStores`, `PlatformStores`, `PosStoreBreakers`). Task 4 extends them, and adds the rest.

`MigrationsTests` (unit):

```csharp
[Fact]
public void The_model_has_no_changes_missing_from_a_migration()
{
    using RelayDbContext context = new RelayDesignTimeFactory().CreateDbContext([]);

    Assert.False(context.Database.HasPendingModelChanges());
}
```

- [ ] **Step 2:** Run `dotnet build PosOrderRelay.slnx`. Expected: FAILS, because `RelayDbContext` doesn't exist.
- [ ] **Step 3: Implement** the context, the factory and the four setup tables from data-model.md lines 255–392. Notes:
  - `PosStores.PosCustomerId` points to the alternate key `PosCustomers.PosCustomerId` (`HasPrincipalKey`). The same goes for `PosStoreId` on `PlatformStores` and `PosStoreBreakers`.
  - `CK_PosStoreBreakers_IsOpen` is copied with its SQL exactly as written.
- [ ] **Step 4: Generate the migration.** Run `dotnet tool restore`, then `dotnet ef migrations add InitialRelaySchema --project order-plane/src/OrderPlane.Functions --output-dir Adapters/Sql/Migrations`.
- [ ] **Step 5: Compare the migration with the data model.** Check every column in the generated `CreateTable` calls against the data model's `CREATE TABLE`. Fix the configuration, not the migration, and regenerate with `dotnet ef migrations remove` then `add`.
- [ ] **Step 6:** Run `dotnet build PosOrderRelay.slnx`, then both test projects. Expected: all PASS.
- [ ] **Step 7: Commit.** `feat(order-plane): build the relay setup tables (M1.6)`

### Task 4: The order tables

**Files:**
- Create: `Adapters/Sql/Tables/` → `Order.cs`, `OrderConfiguration.cs`, `OrderVersion.cs`, `OrderVersionConfiguration.cs`, `OutboxMessage.cs`, `OutboxMessageConfiguration.cs`, `ProcessingResult.cs`, `ProcessingResultConfiguration.cs`
- Modify: `Adapters/Sql/RelayDbContext.cs` (four `DbSet`s)
- Regenerate: `Adapters/Sql/Migrations/` (still one migration, `InitialRelaySchema`)
- Modify: `SchemaNamesTests.cs`, `MatchingColumnsTests.cs`
- Create: `order-plane/tests/OrderPlane.IntegrationTests/CodeChecksTests.cs`, `PayloadTests.cs`

**Interfaces:**
- Consumes: the context, factory and fixture (Task 3); `OrderStatus`, `ProcessingType`, `PosCall` (Task 2).
- `Order.Status` and `ProcessingResult.ResultStatus` are `OrderStatus`. `OutboxMessage.ProcessingType` is `ProcessingType`. `ProcessingResult.PosCall` is `PosCall`. Each is stored through `CodeConverter<>` as `varchar(20)`.
- `OrderVersion.PayloadHash` is `byte[]`, a stored computed column: `HasComputedColumnSql("CAST(HASHBYTES('SHA2_256', RawPayload) AS binary(32))", stored: true)`.

- [ ] **Step 1: Write the failing tests.**
  - Add the four order tables' rows to `SchemaNamesTests`, with their names from data-model.md lines 420–727. `Orders` includes its four `IX_` indexes and the filtered `UQ_Orders_PosOrderId_PosCustomerId`.
  - Complete `MatchingColumnsTests`: the order ID (`Orders.Id`, `OrderVersions.OrderId`, `OutboxMessages.OrderId`, `ProcessingResults.OrderId`), `Platform` and `PlatformStoreId` (`PlatformStores`, `Orders`), `PosStoreId` and `PosCustomerId` (add `Orders`), the version number, the order status, and the reason code.
  - `CodeChecksTests`: for each check, read `definition` from `sys.check_constraints`. Take every `'...'` literal with `Regex.Matches(definition, "'([A-Z_]+)'")`, and assert the set equals the enum's codes:

| Check | Expected codes |
|---|---|
| `CK_Orders_Status` | all of `OrderStatus` |
| `CK_OutboxMessages_ProcessingType` | all of `ProcessingType` |
| `CK_ProcessingResults_PosCall` | all of `PosCall` |
| `CK_ProcessingResults_ResultStatus` | `OrderStatus` except `Received` and `Queued` |

  - `PayloadTests.A_payload_keeps_its_bytes_and_its_hash`:
    - Through EF, save an `Order` (`Status = Received`, `Platform = "grab"`, `PlatformOrderId` unique per test run, `PlatformStoreId = "1-CYNGRUNGSBCCC"`).
    - Save its `OrderVersion` (`Version = 1`, `IsEdit = false`) with `RawPayload = """{"orderID":"…","merchantName":"新口味茶餐室"}"""`.
    - Reading it back in a new context, assert `RawPayload` is unchanged, and `PayloadHash` equals `SHA256.HashData(Encoding.UTF8.GetBytes(rawPayload))`.
  - `PayloadTests.The_hash_column_is_not_null`: `sys.columns.is_nullable` for `OrderVersions.PayloadHash` is `0`, and `sys.computed_columns.is_persisted` is `1`.
- [ ] **Step 2:** Run the integration tests. Expected: the new rows and tests FAIL, because the tables don't exist.
- [ ] **Step 3: Implement** the four configurations from data-model.md lines 396–727. Notes:
  - `OutboxMessages.Id` uses `UseIdentityColumn(1000, 1)`.
  - `RawPayload` is `HasColumnType("varchar(max)")` with `UseCollation("Latin1_General_100_CI_AS_SC_UTF8")`.
  - The included columns use `IncludeProperties`. The filtered indexes use `HasFilter` with the data model's `WHERE` text.
  - `FK_ProcessingResults_OrderVersions_OrderId_Version` points to the alternate key `UQ_OrderVersions_OrderId_Version`.
  - `Status` has no default: the data model says the webhook writes it.
- [ ] **Step 4: Regenerate the one migration:** `dotnet ef migrations remove`, then `add InitialRelaySchema`, with Task 3's arguments. Then add to the end of its `Up`: `migrationBuilder.Sql("EXEC sys.sp_tableoption 'dbo.OrderVersions', 'large value types out of row', 1;");`. Add it again after every regeneration.
- [ ] **Step 5: If the hash tests fail:**
  - If EF Core refuses the computed column in an alternate key, or the column comes out nullable, keep the model as it is. Then in the migration, after `CreateTable` for `OrderVersions`, drop and re-create the column and the constraint with `migrationBuilder.Sql`, using the data model's exact definition.
  - Rerun `The_model_has_no_changes_missing_from_a_migration`: the snapshot is unchanged, so it still passes.
  - Report which branch was needed.
- [ ] **Step 6: Compare the migration with the data model**, as in Task 3 Step 5.
- [ ] **Step 7:** Run the build, then both test projects. Expected: all PASS.
- [ ] **Step 8: Commit.** `feat(order-plane): build the relay order tables (M1.6)`

### Task 5: Wire it into the app and Aspire

**Files:**
- Create: `order-plane/src/OrderPlane.Functions/Extensions/RelayDatabaseExtensions.cs`
- Modify: `order-plane/src/OrderPlane.Functions/Program.cs`
- Modify: `aspire/AppHost/AppHost.cs`
- Modify: `aspire/ScenarioTests/ScenarioTests.csproj` (add `Microsoft.Data.SqlClient`)
- Create: `aspire/ScenarioTests/RelayDatabaseTests.cs`

**Interfaces:**
- Produces: `public static IHostApplicationBuilder AddRelayDatabase(this IHostApplicationBuilder builder)`. It calls `builder.AddSqlServerDbContext<RelayDbContext>("relay", settings => settings.DisableHealthChecks = true)`. A health check stays off until `/health/ready` decides what wakes the database ([ADR-0008](../../../adr/general/0008-zero-cost-hosting.md) rule 4). Confirm on aspire.dev that its retrying execution strategy is on by default ([ADR-0026 §2](../../../adr/order-plane/0026-order-plane-code-structure.md#2-data-access-with-ef-core)), and link the page in the PR. Summary: "The relay database, one context per function execution (ADR-0026 §2)."
- Produces: `public static async Task MigrateRelayDatabaseInDevelopmentAsync(this IHost host)`. It migrates only when the environment is Development **and** the `relay` connection string is set. Otherwise it does nothing. Summary: "Development only: live migrations run in the deploy (ADR-0026 §3)."
- `Program.cs` becomes: `…builder.AddOAuth(); builder.AddRelayDatabase(); IHost host = builder.Build(); await host.MigrateRelayDatabaseInDevelopmentAsync(); host.Run();`
- `AppHost.cs`: keep `sqlServer.AddDatabase("relay")` as `IResourceBuilder<SqlServerDatabaseResource> relay`, and add `.WithReference(relay).WaitFor(relay)` to the order plane.

- [ ] **Step 1: Write the failing scenario test** `RelayDatabaseTests(RunningSystem system).The_order_plane_starts_with_the_relay_tables`:
  - Get `await system.App.GetConnectionStringAsync("relay", ct)`.
  - Open a `SqlConnection`, and run `SELECT name FROM sys.tables WHERE schema_id = SCHEMA_ID('dbo') AND name <> '__EFMigrationsHistory'`.
  - Assert the set equals the eight table names.
- [ ] **Step 2:** Run `dotnet test --project aspire/ScenarioTests`. Expected: FAILS (the connection string is missing, or there are no tables).
- [ ] **Step 3: Implement** the two extensions and the `Program.cs` and `AppHost.cs` changes.
- [ ] **Step 4:** Run the build and all three test projects. Expected: all PASS, including the existing `LocalRunTests`, `TokenEndpointTests` and `RequestShapeTests`.
- [ ] **Step 5: Prove both runs without the relay connection string** (Review Focus 1 and 2):
  - Start the order plane alone with `func start` in `order-plane/src/OrderPlane.Functions` (the `local.settings.json` path), and call `GET http://localhost:7071/alive`. Expected: `200`, and no migration or SQL error in the log.
  - Then run with `AZURE_FUNCTIONS_ENVIRONMENT=Production`. Expected: `/alive` still answers `200`.
  - If `AddSqlServerDbContext` throws at start-up when the connection string is missing, register it only when the connection string is set, and report it.
- [ ] **Step 6: Run it the owner's way:** start the AppHost, and in the Aspire dashboard check that `order-plane` is healthy and its log shows the migration applied.
- [ ] **Step 7: Commit.** `feat(order-plane): give the order plane its relay database (M1.6)`
