# M1.6 B: the relay database on Azure. Implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A deploy creates the free-tier `relay` database, applies the migrations as the deployer, creates the order plane's user with the data model's grants, and the order plane connects with its own identity.

**Architecture:** Bicep creates an Entra-only SQL server (the `github-deployer` identity as its admin), the free `relay` database, its free-amount alert, and a user-assigned identity for the order plane. The deploy workflow lets the runner in, runs the EF migration bundle and two SQL scripts as the deployer, and lets the runner out. The order plane reads `ConnectionStrings:relay`, which names its identity's client ID.

**Tech Stack:** Bicep, GitHub Actions, EF Core 10 migration bundles, go-sqlcmd, Microsoft.Data.SqlClient 7 with `Microsoft.Data.SqlClient.Extensions.Azure` (already brought in by Aspire).

**Spec:** [M1.6 relay database design](../specs/2026-12-08-m1-6-relay-database-design.md), section "Pull request B: Azure"

## Global Constraints

- **The data model is the source of truth** for users and grants ([data-model.md, Databases](../../../architecture/data-model.md#databases)). Only the `dbo` lines are applied until M3. `CREATE SCHEMA ops`, the `ops` grants and `app-ops-portal` are left out.
- **The user name is `func-order-plane`**, created `WITH SID = <client ID>, TYPE = E`. Use the **client ID**, never the object ID ([CREATE USER, example K](https://learn.microsoft.com/sql/t-sql/statements/create-user-transact-sql#examples)).
- **No password or key anywhere.** Entra-only sign-in on the server, and managed identity for the app.
- **Free tier only** ([ADR-0008](../../../adr/general/0008-zero-cost-hosting.md)): `useFreeLimit: true` and `freeLimitExhaustionBehavior: 'AutoPause'`. The free tier's auto-pause delay is fixed at 15 minutes, so Bicep doesn't set one ([Learn](https://learn.microsoft.com/azure/azure-sql/database/free-tier#considerations-and-limitations)).
- **The live app never migrates** ([ADR-0026 §3](../../../adr/order-plane/0026-order-plane-code-structure.md#3-schema-changes-ef-core-migrations-applied-by-the-deploy)). The order plane's user gets `SELECT`, `INSERT`, `UPDATE` on `dbo` only.
- **The runner's IP is in the firewall only for the database steps**, and always removed afterwards ([ADR-0026 action item 3](../../../adr/order-plane/0026-order-plane-code-structure.md#action-items)).
- **Every Bicep resource, workflow command and connection-string keyword is checked against Learn** before it's written. Link the page in a Bicep comment or in the PR.
- **Code style and comments** follow `.claude/rules/`. Bicep and YAML comments say why, briefly, like the existing files.

## Review Focus

1. **A sleeping database:** the bundle's first connection fails with 40613 while the free database wakes (about a minute, [ADR-0008](../../../adr/general/0008-zero-cost-hosting.md)). The bundle must retry rather than fail the deploy. Task 2 adds retries to the design-time factory, which the bundle uses.
2. **The order plane's identity is recreated** (a rebuilt resource group): its client ID changes, and the existing `func-order-plane` user then points at nobody. The users script must drop and recreate the user when its SID differs (Task 3).
3. **Role assignment names:** the existing assignments' names are seeded with the Function App's ID. Reusing the same name for a different principal fails with `RoleAssignmentUpdateNotPermitted`, so the new names are seeded with the identity's ID (Task 4).
4. **The firewall rule left behind:** a failed bundle or script must still remove the runner's IP (`if: always()`, Task 5).
5. **The permission proof:** `CREATE USER … TYPE = E` can't run in the SQL Server container, so the grants are proven only live. The check script (Task 3) runs on every deploy, as the user, and fails the deploy if the user can `UPDATE dbo.OrderVersions`.

---

### Task 1: Record the decisions first (rule 1)

**Files:**
- Modify: `docs/architecture/data-model.md` (the `-- relay` script under [Databases](../../../architecture/data-model.md#databases))
- Modify: `docs/adr/order-plane/0026-order-plane-code-structure.md` (date line, layout's `Sql/` line, §3, action item 3)
- Modify: `docs/adr/general/0008-zero-cost-hosting.md` (action items 1 and 2)

- [ ] **Step 1: The data model's `CREATE USER` line.** In the `relay` script, replace `CREATE USER [func-order-plane] FROM EXTERNAL PROVIDER;` with `CREATE USER [func-order-plane] WITH SID = <client ID>, TYPE = E;`. Add a trailing comment: no directory lookup, so the deployer, a service principal, can run it ([example K](https://learn.microsoft.com/sql/t-sql/statements/create-user-transact-sql#examples)). Replace the sentence "The user names below are placeholders for the apps' identities" with: the names are fixed, and each user is tied to its app's identity by the identity's client ID. Leave the `app-ops-portal` lines alone: that's M3.
- [ ] **Step 2: ADR-0026 §3.** After the "Live:" bullet, add a bullet: after the bundle, the deploy runs `Adapters/Sql/relay-users.sql` as the deployer. It creates the order plane's user and its grants from the data model, and is safe to run again, so every deploy applies it. Then `relay-check.sql` proves the user can't update the insert-only tables. Link the spec.
- [ ] **Step 3: ADR-0026 layout and date.** Extend the `Sql/` line to add "relay-users.sql and relay-check.sql, run by the deploy". Append to the date line: "Revised 2026-12-08: the deploy creates the order plane's database user (M1.6)", with the spec link.
- [ ] **Step 4: Leave the action items unticked.** Task 6 ticks them once the live deploy has proven them.
- [ ] **Step 5: Link check.** Run `python .github/scripts/check_links.py .`. Expected: `all links and anchors resolve`.
- [ ] **Step 6: Commit** `docs(order-plane): record how the deploy creates the app's database user (M1.6)`, together with the spec change and this plan.

### Task 2: The app signs in with its user-assigned identity, and the bundle survives a sleeping database

**Files:**
- Modify: `order-plane/src/OrderPlane.Functions/Extensions/KeyVaultExtensions.cs`
- Modify: `order-plane/src/OrderPlane.Functions/Adapters/Sql/RelayDesignTimeFactory.cs`
- Test: `order-plane/tests/OrderPlane.UnitTests/KeyVault/KeyVaultSecretsTests.cs` (new)
- Test: `order-plane/tests/OrderPlane.UnitTests/Sql/DesignTimeFactoryTests.cs` (new)

**Interfaces:**
- Produces: the app setting **`Identity__ClientId`** (configuration key `Identity:ClientId`), which Task 4 sets in Bicep.

- [ ] **Step 1: Write the failing tests.**
  - `A_vault_without_an_identity_client_id_throws`: configuration with `KeyVault:Uri = https://example.vault.azure.net/` and no `Identity:ClientId`. `AddKeyVaultSecrets()` throws `InvalidOperationException`, and its message names `Identity:ClientId`.
  - `No_vault_needs_no_identity`: no `KeyVault:Uri`. `AddKeyVaultSecrets()` returns without throwing.
  - `The_bundle_retries_while_the_database_wakes`: `new RelayDesignTimeFactory().CreateDbContext([])`, then `context.Database.CreateExecutionStrategy()` is a `SqlServerRetryingExecutionStrategy`.
- [ ] **Step 2: Run them.** `dotnet test --project order-plane/tests/OrderPlane.UnitTests --filter "FullyQualifiedName~KeyVaultSecretsTests|FullyQualifiedName~DesignTimeFactoryTests"`. Expected: the throw test and the retry test FAIL. The no-vault test passes, and it guards the early return.
- [ ] **Step 3: Implement.**
  - `KeyVaultExtensions`: read `Identity:ClientId` (a `private const`). Throw if it's empty. Use `new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(clientId))`. Check the call on Learn (Azure.Identity 1.21).
  - `RelayDesignTimeFactory`: `UseSqlServer("Server=design-time-only", sql => sql.EnableRetryOnFailure())`. Update its `<summary>`: the bundle uses this factory, so it retries while a free database wakes (ADR-0008).
- [ ] **Step 4: Run all unit tests.** `dotnet test --project order-plane/tests/OrderPlane.UnitTests`. Expected: all pass (36 + 3).
- [ ] **Step 5: Commit** `feat(order-plane): sign in to Key Vault with the app's user-assigned identity (M1.6)`.

### Task 3: The users script and the check script

**Files:**
- Create: `order-plane/src/OrderPlane.Functions/Adapters/Sql/relay-users.sql`
- Create: `order-plane/src/OrderPlane.Functions/Adapters/Sql/relay-check.sql`
- Modify: `order-plane/src/OrderPlane.Functions/OrderPlane.Functions.csproj`, only if the build or publish picks up `.sql` files (it shouldn't: they aren't `None` items that get copied)

**Interfaces:**
- Produces: two sqlcmd scripts. `relay-users.sql` takes the sqlcmd variable `$(OrderPlaneClientId)` (a GUID string). `relay-check.sql` takes none. Both run in database `relay` as the server's Entra admin. Each must fail (sqlcmd `-b`) on any error.

- [ ] **Step 1: `relay-users.sql`.** In this order:
  1. Compute the SID: `CAST(CAST('$(OrderPlaneClientId)' AS uniqueidentifier) AS varbinary(16))`, the same mapping Learn's tutorial reads back with `CAST(CAST(sid AS varbinary(16)) AS uniqueidentifier)` ([Learn](https://learn.microsoft.com/azure/azure-sql/database/authentication-aad-service-principal-tutorial#create-a-user-with-a-service-principal)).
  2. If `func-order-plane` exists with a different SID, `DROP USER` (Review Focus 2).
  3. If it doesn't exist, create it with dynamic SQL, since `WITH SID` takes a constant: `N'CREATE USER [func-order-plane] WITH SID = ' + CONVERT(nvarchar(34), @sid, 1) + N', TYPE = E;'`.
  4. The data model's three `dbo` lines, verbatim: the `GRANT` on `SCHEMA::dbo` and the two `DENY UPDATE`. `GRANT` and `DENY` can be repeated safely.

  A header line in `--` comments says it's run by the deploy and links the data model. It's a SQL file, so comments.md's no-`//` rule doesn't apply.
- [ ] **Step 2: `relay-check.sql`.** As the admin:
  - `THROW` unless all 8 `dbo` tables exist. Name them, from the data model.
  - `EXECUTE AS USER = 'func-order-plane'`. Inside `BEGIN TRY`, run `SELECT TOP (0) * FROM dbo.Orders` (must work), then `UPDATE dbo.OrderVersions SET Version = Version WHERE 1 = 0`. The permission check fires even with no rows, and must fail with error 229. `REVERT` in every path. `THROW` if the update succeeded, or failed with any number other than 229.
- [ ] **Step 3: Check the syntax locally** against the SQL Server container that the integration tests use, running only what the container supports: the `relay-check.sql` table check, and `relay-users.sql`'s grant lines against a SQL-login user. Expected: no syntax errors. `TYPE = E` itself is proven only live (Review Focus 5).
- [ ] **Step 4: Build.** `dotnet build PosOrderRelay.slnx`. Expected: success, and no `.sql` file in `bin/`.
- [ ] **Step 5: Commit** `feat(order-plane): add the scripts that create and check the app's database user (M1.6)`.

### Task 4: Bicep, and the bootstrap's share

**Files:**
- Modify: `infra/main.bicep`
- Modify: `infra/bootstrap.ps1`

**Interfaces:**
- Consumes: `Identity__ClientId` (Task 2).
- Produces, for Task 5:
  - a SQL server named `posrelay-${uniqueCode}`, so the workflow finds it with `az sql server list` and a name prefix of `posrelay-`;
  - a database named `relay`;
  - the order plane's identity named `order-plane-identity`, whose client ID the workflow reads with `az identity show`.

- [ ] **Step 1: bootstrap.ps1.**
  - Add `'Microsoft.Sql'` and `'Microsoft.Insights'` to the provider list. Update step 1's text.
  - Add a step that creates the action group `pos-order-relay-alerts`, e-mailing `$AlertEmail` if it doesn't exist. This follows the budget's pattern: no address is stored in the repository. Use `az monitor action-group create`, checked on Learn.
  - Update the `.DESCRIPTION` list.
- [ ] **Step 2: The order plane's identity** in main.bicep:
  - A `Microsoft.ManagedIdentity/userAssignedIdentities` named `order-plane-identity`.
  - The site's `identity` becomes `UserAssigned` with that identity.
  - Deployment storage `authentication` becomes `{ type: 'UserAssignedIdentity', userAssignedIdentityResourceId: … }`.
  - App settings add `AzureWebJobsStorage__credential: 'managedidentity'`, `AzureWebJobsStorage__clientId` and `Identity__ClientId`, both set to the identity's client ID.
  - Both role assignments use `orderPlaneIdentity.properties.principalId`, with names seeded `guid(<scope>.id, orderPlaneIdentity.id, <role>)` (Review Focus 3).
  - Check the identity-based connection settings on Learn ([Functions identity-based connections](https://learn.microsoft.com/azure/azure-functions/functions-reference#configure-an-identity-based-connection)).
- [ ] **Step 3: The SQL server.**
  - `Microsoft.Sql/servers`, named `posrelay-${uniqueCode}`, with `minimalTlsVersion: '1.2'`.
  - `administrators`: `administratorType: 'ActiveDirectory'`, `azureADOnlyAuthentication: true`, `principalType: 'Application'`, `login: 'github-deployer'`, `tenantId: tenant().tenantId`.
  - `sid` is the deployer's client ID, read through `existing` on `Microsoft.ManagedIdentity/userAssignedIdentities` `github-deployer` (bootstrap creates it in this resource group). For an application, the admin's SID is its application (client) ID ([Learn: set the admin](https://learn.microsoft.com/azure/azure-sql/database/authentication-aad-configure#set-microsoft-entra-admin)).
  - A firewall rule `AllowAllWindowsAzureIps`, from `0.0.0.0` to `0.0.0.0` ("Allow Azure services", spec decision).
  - Use the newest non-preview API version on [Learn's template reference](https://learn.microsoft.com/azure/templates/microsoft.sql/servers).
- [ ] **Step 4: The `relay` database.**
  - SKU `GP_S_Gen5_2` (`tier: 'GeneralPurpose'`, `family: 'Gen5'`, `capacity: 2`).
  - `useFreeLimit: true` and `freeLimitExhaustionBehavior: 'AutoPause'` ([Learn: free tier](https://learn.microsoft.com/azure/azure-sql/database/free-tier#create-a-database)). No `autoPauseDelay`.
- [ ] **Step 5: The free-amount alert.**
  - A `Microsoft.Insights/metricAlerts` on the database.
  - Metric `free_amount_remaining`, aggregation `Minimum`, `LessThan` `10000`: 10% of the month, as Learn suggests ([Learn: track free usage](https://learn.microsoft.com/azure/azure-sql/database/free-tier#track-free-usage)).
  - `evaluationFrequency: 'PT1H'`, `windowSize: 'PT1H'` (the metric's grains start at 15 minutes).
  - The action is the `existing` action group `pos-order-relay-alerts`.
- [ ] **Step 6: The connection string.**
  - App setting `ConnectionStrings__relay`: `Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Database=relay;Authentication=Active Directory Managed Identity;User Id=${orderPlaneIdentity.properties.clientId};Encrypt=True;Connect Timeout=60`.
  - The longer timeout covers a wake. Check the keywords on [Learn: SqlClient authentication options](https://learn.microsoft.com/sql/connect/ado-net/connection-options#authentication-options).
- [ ] **Step 7: The header comment.** Drop "The databases … arrive later in M1". Say that the `ops` and `mockpos` databases arrive with their apps.
- [ ] **Step 8: Build.** `dotnet build PosOrderRelay.slnx` (Infra.csproj compiles the Bicep). Expected: success, with no Bicep warnings.
- [ ] **Step 9: Preview against live** as the owner: `az deployment group what-if --resource-group pos-order-relay --template-file infra/main.bicep`. Expected: creates the identity, server, firewall rule, database and alert. Modifies the order plane's site and settings. Creates 2 role assignments. Deletes nothing.

  This needs `bootstrap.ps1` re-run first, for the providers and the action group. **Ask the owner to run both:** they are the owner's commands, against live.
- [ ] **Step 10: Commit** `feat(infra): add the free relay database and the order plane's own identity (M1.6)`.

### Task 5: The deploy workflow

**Files:**
- Modify: `.github/workflows/deploy.yml`

**Interfaces:**
- Consumes: the names from Task 4, and the scripts from Task 3.

- [ ] **Step 1: Build the bundle in `build-and-test`,** after the publish step, so the tested build produces it:
  - `dotnet tool restore`.
  - `dotnet ef migrations bundle --project order-plane/src/OrderPlane.Functions --configuration Release --no-build --runtime linux-x64 --self-contained --output published/relay-bundle`.
  - Check the flags on [Learn: migration bundles](https://learn.microsoft.com/ef/core/managing-schemas/migrations/applying#bundles). If `--no-build` with `--runtime` forces a build, drop `--no-build` and record the ruling.
- [ ] **Step 2: The database steps in `deploy`,** all under `if: needs.what-changed.outputs.order_plane == 'true'`, between "Find the apps" and "Deploy the order plane":
  1. **Find the database:** the server's name and host, from `az sql server list` with the `posrelay-` prefix, and the identity's client ID, from `az identity show --name order-plane-identity`. Write them to `$GITHUB_ENV`.
  2. **Install sqlcmd:** go-sqlcmd from Microsoft's apt repository for `ubuntu/24.04` ([Learn](https://learn.microsoft.com/sql/tools/sqlcmd/sqlcmd-download-install#download-and-install-sqlcmd-go)).
  3. **Let the runner in** (`id: runner_in`): find the runner's public IP with `curl -fsS https://api.ipify.org`, save it as a step output, and run `az sql server firewall-rule create --name github-runner` with it.
  4. **Apply the migrations:** `chmod +x published/relay-bundle`, then run it with `--connection "Server=tcp:$SQL_HOST,1433;Database=relay;Authentication=Active Directory Default;Encrypt=True;Connect Timeout=60"`. Active Directory Default finds the Azure CLI sign-in from `azure/login`.
  5. **Create the app's user:** `sqlcmd -S "$SQL_HOST" -d relay --authentication-method ActiveDirectoryDefault -b -v OrderPlaneClientId="$ORDER_PLANE_CLIENT_ID" -i order-plane/src/OrderPlane.Functions/Adapters/Sql/relay-users.sql`. Confirm the flag names with `sqlcmd --help` in the step's first run.
  6. **Check the app's permissions:** the same command with `relay-check.sql` and no `-v`.
  7. **Let the runner out:** `if: always() && steps.runner_in.outputs.ip != ''`, then `az sql server firewall-rule delete --name github-runner` (Review Focus 4).
- [ ] **Step 3: Validate the YAML** by running `python -c "import yaml,sys; yaml.safe_load(open('.github/workflows/deploy.yml'))"`. Expected: no error. Read the step order against the spec's sequence: Bicep → bundle → IP in → bundle run → users → check → IP out → order plane → `/alive`.
- [ ] **Step 4: Commit** `ci: apply the relay migrations and grants before deploying the order plane (M1.6)`.

### Task 6: Prove it live (after the owner merges)

- [ ] **Step 1:** Before merge, the owner has re-run `bootstrap.ps1` (Task 4 Step 9). Say so in the PR body under the template's manual-steps section.
- [ ] **Step 2:** After merge, watch the deploy: `gh run watch`. Expected: every database step passes, "Check the app's permissions" passes, and the order plane's `/alive` check reports the merge commit.
- [ ] **Step 3:** Call the live token endpoint once. That proves the app reads Key Vault with its new identity, since it loads the OAuth clients from there.
- [ ] **Step 4:** In a follow-up docs PR, tick ADR-0026 action item 3 and ADR-0008 action items 1 and 2, then run the link check.
