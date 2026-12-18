# M4: re-run failed orders, with an audit log

- **Milestone:** [M4 Re-run](../../../product/prd.md#phase-1-milestones), exit scenario [S8](../../../product/prd.md#s8).
- **Requirements:** [ORD-5](../../../product/prd.md#71-order-plane), [RUN-1 to RUN-4](../../../product/prd.md#73-re-run).
- **Decided in:** [ADR-0014 §4, §6](../../../adr/ops-portal/0014-ops-portal.md#4-re-runs-go-through-the-order-planes-admin-endpoint), [ADR-0022 §4](../../../adr/order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready), [ADR-0023 §1](../../../adr/ops-portal/0023-ops-portal-security.md#1-people--ops-portal-sign-in-bff-and-csrf), [ADR-0003 §9](../../../adr/order-plane/0003-order-plane.md#9-automatic-recovery), the [data model](../../../architecture/data-model.md#dboauditentries).
- **The owner delegated every open call in this spec** ("follow the ADRs and apply what you recommend"). Each one is marked *Decided*.

## Goal

An admin re-runs one failed order, or every order of one cause, from the ops page. Each order reaches the POS once more, and the ops database records who did it, even when the call fails.

## What gets built

### 1. The contract: `shared/AdminApi`

The request and response records the [architecture](../../../architecture/architecture.md#how-the-two-products-talk) puts in `shared/AdminApi`:

```text
POST /ops/orders/rerun
RerunRequestDto  { orders: [ { platform, platformOrderId } ] }
RerunResponseDto { results: [ { platform, platformOrderId, outcome, rerunNumber?, reason? } ] }
outcome: "QUEUED" (rerunNumber set) or "SKIPPED" (reason set)
```

- **The JSON names are pinned on the records** with `JsonPropertyName`. The portal writes with the web's camelCase defaults, and the function reads with the plain serializer, which is case-sensitive.
- **An order is named by its two parts,** never the joined key, because nothing may split a key on `:` ([data model, Identity](../../../architecture/data-model.md#dboorders)).
- *Decided:* **the batch limit is 100 orders,** the constant `AdminRoutes.RerunBatchLimit` in `shared/AdminApi`, so both apps hold the same number. A longer list gets `400`. A day of demo traffic fits in one batch.

### 2. The order plane: the admin door and the re-run

**The door (`AdminTokenCheck`, a worker middleware on `admin/` functions only)**, as [ADR-0022 §4](../../../adr/order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready) lists:

| Check | If it fails |
|---|---|
| A Bearer token, RS256, signed by a key in our tenant's v2.0 metadata (`https://login.microsoftonline.com/{tenant}/v2.0/.well-known/openid-configuration`), not expired | 401 |
| `iss` is `https://login.microsoftonline.com/{tenant}/v2.0`; `aud` is the admin API's client ID | 401 |
| `roles` includes `Orders.Admin` | 403 |

- *Decided:* **the admin API asks for v2.0 tokens** (`requestedAccessTokenVersion: 2`), so there's one issuer and one audience to check ([access tokens, validate the issuer](https://learn.microsoft.com/entra/identity-platform/access-tokens#validate-tokens), [claims validation](https://learn.microsoft.com/entra/identity-platform/claims-validation)).
- **The keys come from Entra's metadata,** fetched and cached by `ConfigurationManager<OpenIdConnectConfiguration>`, which refreshes them when Entra rotates.
- **Not configured fails closed.** With no `AdminApi:TenantId` or `AdminApi:Audience`, every admin call gets 401.
- **The caller's object ID (`oid`) is logged**, never stored ([ADR-0022 §4](../../../adr/order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready)).
- **Running locally** there is no Entra. *Decided:* in the Development environment only, `AdminApi:LocalSigningKey` (a shared HS256 key from the AppHost) replaces the metadata, with the issuer `local-admin`. Outside Development the setting is ignored, the same rule as the local Grab signing key ([ADR-0022 §1](../../../adr/order-plane/0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect)).

**The re-run (`RerunService`, `ops/orders/rerun`)**, one transaction per order:

```sql
UPDATE dbo.Orders
SET Status = 'QUEUED', ReasonCode = NULL, AttemptCount = 0, NextTryAt = NULL,
    StatusChangedAt = @now, RerunCount = RerunCount + 1
OUTPUT inserted.Id, inserted.RerunCount, inserted.PlatformShortOrderNumber
WHERE Platform = @platform AND PlatformOrderId = @id AND Status IN ('FAILED','REJECTED')
```

- One row back: an outbox row of type `RERUN` in the same transaction, then the send after the commit ([ADR-0003 §5](../../../adr/order-plane/0003-order-plane.md#5-who-sends-outbox-rows)). The reply says `QUEUED` with the new `RerunCount`.
- No row: the order is read again to say why it was skipped: `No order has this ID.` or `The order is COMPLETED, not FAILED or REJECTED.`
- **RUN-4 holds by construction:** Stuck orders are `RECEIVED`, `QUEUED` or `RETRY_SCHEDULED`, and `REQUIRE_SETUP` isn't in the list, so neither can match.
- **The POS sees a new request,** because `RerunCount` is part of the idempotency key (`…:v1:r1`).
- The same order twice in one list is re-run once.

### 3. The ops database

- **Bicep adds the `ops` database**, a second free-tier database on the same server ([ADR-0014 §6](../../../adr/ops-portal/0014-ops-portal.md#6-audit-log-in-its-own-free-database)).
- **The portal owns its schema:** `OpsDbContext` and its EF Core migration create `dbo.AuditEntries` exactly as the [data model](../../../architecture/data-model.md#dboauditentries) writes it ([ADR-0027](../../../adr/ops-portal/0027-ops-portal-code-structure.md)).
- **The deploy applies it like the relay's:** a migration bundle, then `ops-users.sql` creates the portal's user and grants only `SELECT, INSERT`.
- Locally, the AppHost already makes an `ops` database; the portal migrates it at startup in Development, as the order plane does for relay.

### 4. The ops portal API

| Route | Who | What |
|---|---|---|
| `GET /api/orders/rerun-selection` | Admin | Takes the page's filters. Needs exactly one status of `FAILED` or `REJECTED` and exactly one cause, else 400. Returns the count, the cause's catalog words and the exact orders (RUN-2). More than the limit is 400: "narrow the period". |
| `POST /api/orders/rerun` | Admin | Takes `{ orders }`: one order from the panel, or the selection's list. Calls the order plane, writes one audit entry per order with one `BatchId`, returns `{ batchId, queued, skipped, results }`. The routes live in `RerunsController`, so the list's controller never needs the ops database. |

- **The confirmed list is what runs.** The selection fixes the orders; the confirm sends them back, never the filter ([ADR-0014 §4](../../../adr/ops-portal/0014-ops-portal.md#4-re-runs-go-through-the-order-planes-admin-endpoint)).
- **CSRF layer 3:** a middleware refuses a POST, PUT, PATCH or DELETE on `/api` whose `Sec-Fetch-Site` isn't `same-origin` (403) ([ADR-0023 §1](../../../adr/ops-portal/0023-ops-portal-security.md#1-people--ops-portal-sign-in-bff-and-csrf)).
- **The token:** `ManagedIdentityCredential` with the portal's own identity, for `api://{admin API client ID}/.default`. Locally, a token signed with the AppHost's shared key.
- **When the call fails** (no answer, or not 2xx), every order gets an audit entry `FAILED` with the reason, and the reply is 502 Problem Details: "The re-run didn't reach the order plane." The reason tells support to check the order before trying again, because a timeout may have queued it.
- **When the audit write fails** after the order plane answered, the reply still reports the results, and the error goes to Sentry. *Decided:* the orders have already moved, so a 500 would make the admin re-run them again.
- **Audit in the order panel:** `OrderPanelDto` gains `reruns`, each `{ at, outcome, rerunNumber, reason }`, read only when `RerunCount > 0` ([data model](../../../architecture/data-model.md#dboauditentries)). Nobody's ID is shown: the panel says "Re-run by an admin".
- The Postman collection gets both routes.

### 5. The React page

- **The order panel:** admins see **Re-run** on a `FAILED` or `REJECTED` order. The confirmation shows the reason; for a "fix first" reason it shows the catalog's action and says a re-run repeats the failure until the cause is fixed (RUN-1).
- **The table:** when the filter is one re-runnable status plus one cause, admins see **Re-run all N matching**. It asks the server for the selection, confirms with the count, the cause and whether a re-run helps, then sends that list (RUN-2).
- **While it sends,** the dialog keeps the question and the reason. The confirm button shows a spinner and "Re-running", and Cancel becomes Close, because a sent re-run can't be taken back; closing only stops waiting. After 3 seconds one line says "Waking up after a quiet period. This can take up to 90 seconds. The result shows here.", because the audit log's database may be waking ([screens spec, Waking up](../../ops-portal/specs/2026-12-15-orders-page-screens-design.md#waking-up)).
- **When the portal answers,** the order plane has queued the orders and the audit entries are written. The dialog closes, the page refreshes, and a toast at the top of the page says what happened: "Queued as re-run 2" with "It reaches the POS in a few seconds.", or "4 queued, 1 skipped" with "They reach the POS in a few seconds.". When nothing was queued, a plain toast says "Not re-run" with the skip reason, or "0 queued, 3 skipped". A toast means queued, never synced: the POS's answer shows later in the order's journey.
- **When it doesn't answer** (a 502, or nothing in 2 minutes), no toast: the dialog stays open with what to check and the reference, until the admin closes it.
- Reviewers see neither button.

### 6. The Entra setup

`infra/secrets.ps1 -Action AdminApi`, run once by the owner after the first deploy (it creates an identity, so the owner runs it):
1. Creates the app registration `order-plane-admin-api`, its identifier URI `api://{appId}`, v2.0 tokens, the app role `Orders.Admin` (users and applications), and a `user_impersonation` scope with the Azure CLI pre-authorized, so `az account get-access-token --scope api://{appId}/.default` works.
2. Creates its service principal, and assigns `Orders.Admin` to the portal's managed identity and to the signed-in owner ([assign an app role to a managed identity](https://learn.microsoft.com/entra/identity/managed-identities-azure-resources/assign-app-role-managed-identity-powershell)).
3. Prints the client ID to save as the GitHub variable `ADMIN_API_CLIENT_ID`. Bicep then sets `AdminApi__TenantId` and `AdminApi__Audience` on the order plane, and `OrderPlane__BaseUrl` and `OrderPlane__AdminApiClientId` on the portal.

*Decided:* it joins `secrets.ps1` beside the sign-in registration, not `bootstrap.ps1`, because it needs the portal's identity, which only exists after the first deploy. [ADR-0022 action item 3](../../../adr/order-plane/0022-order-plane-security.md#action-items) and [ADR-0025](../../../adr/general/0025-ci-cd-and-deployment.md) are edited to say so.

## Tests

- **Order plane, unit:** the door's rows (no token, bad signature, wrong issuer, wrong audience, expired, no role → 401/403; good → through); `RerunService` (queued, skipped with each reason, duplicates once, over the limit refused).
- **Order plane, integration (Testcontainers SQL):** the guarded `UPDATE` re-runs `FAILED` and `REJECTED` only, increments `RerunCount`, and writes the `RERUN` outbox row in one transaction.
- **Portal, API tests:** reviewer gets 403 on both routes; a cross-site POST gets 403; the selection's 400s; the confirm writes one audit entry per order with one batch ID, also when the order plane fails; the panel shows re-runs.
- **S8, scenario test:** three orders fail on one cause, the admin selection finds exactly them, the confirm queues three, each reaches the POS once, and three audit entries share one batch ID. It runs under Aspire; CI's scenario job stays paused (`SCENARIO_TESTS_PAUSED`), so it runs locally until that's lifted.

## Not in M4

- The other admin endpoints (dead-letter re-queue, store setup, `/health/ready`). The PRD's M4 is the re-run only; they stay where [architecture](../../../architecture/architecture.md) lists them.
- Ticking single orders for a bulk re-run ([PRD §10, future](../../../product/prd.md#future-considerations-p2)).
