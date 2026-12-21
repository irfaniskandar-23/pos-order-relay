# ADR-0014: Ops portal: a separate app reading the relay database's views

- **Status:** Accepted
- **Date:** 2026-11-29. Revised 2026-11-30: template, flow diagrams and the audit-log shape added, and per-merchant counts became per-store counts. Revised 2026-12-03: sign-in moved to ADR-0023, and the safe-field lists to `shared/SafeFields`. Revised 2026-12-05: the F1 plan is this project's own ([ADR-0008](../general/0008-zero-cost-hosting.md#decision)). Revised 2026-12-08: two databases, not three, since the mock POS has none. Revised 2026-12-12: "as of" became "Counted at". Revised 2026-12-15: only admins see raw data, the server builds the evidence pack (§5), and the page's one animation package (§1). Revised 2026-12-16: the evidence pack is dropped; copying the payload is the only copy (§5). Revised 2026-12-17: the re-run endpoint is `/ops/orders/rerun` ([ADR-0022 §4](../order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready)). Revised 2026-12-20: Phase 2 adds the Assistant page (§2).
- **Deciders:** Project owner

## Context

Support needs to see every order, why it failed and what to do next. Engineers need to re-run failed orders without scripts ([PRD §7.2–7.3](../../product/prd.md#72-ops-portal-page)).

| Force | What it means for the design |
|---|---|
| **$0 a month** ([ADR-0008](../general/0008-zero-cost-hosting.md)). The free relay database sleeps after 15 minutes, and its roughly 200 wakes a month are shared with order ingestion. | Nothing may poll. One page load should wake the database at most once. |
| **Ingestion must not depend on the portal** ([PRD guardrails](../../product/prd.md#5-non-goals-and-guardrails)) | The portal can't run inside the order plane or write order state |
| **Sign-in, roles and the call to the order plane** are already decided: sign-in and roles in [ADR-0023](0023-ops-portal-security.md), and the call to the order plane in [ADR-0022 §4](../order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready) | The portal is a backend-for-frontend (BFF) behind App Service sign-in |
| **Reviewers must never see personal data** ([PRD OPS-8](../../product/prd.md#72-ops-portal-page)) | Masking happens on the server |
| **Demo project.** The owner is the main user, and reviewers browse a read-only demo. | A one-minute wake after a quiet period is acceptable |

## Decision

```mermaid
flowchart LR
    B["Browser<br/>(React)"] -- "session cookie,<br/>same-origin" --> API["Ops API (BFF)<br/>roles · masker · audit"]
    API -- "SELECT on ops.* only" --> V[("Relay DB<br/>ops views")]
    API -- "Entra token,<br/>Orders.Admin" --> ADM["Order plane<br/>admin endpoint"]
    API -- "audit entries" --> ODB[("Ops DB<br/>audit log")]
```

### 1. A separate app on the free App Service F1 plan

- One **ASP.NET Core** app holds the API (a backend for frontend, or BFF) and serves the **React + TypeScript** frontend from the same origin.
- It's **separate from the order plane's Function App**, so a portal deploy or crash can't touch ingestion. The F1 plan already hosts the mock POS, and it allows up to 10 apps.
- **The frontend stays thin.** Filtering, counting, masking and role checks all happen on the server. React only shows what the API returns.
- **One animation package, for the server-error picture only:** `@lottiefiles/dotlottie-react`. The animation file ships inside the app and is never fetched from another site, and React shows a still picture when the person has asked for reduced motion ([screens](../../superpowers/ops-portal/specs/2026-12-15-orders-page-screens-design.md#errors)). Whether the player downloads its engine from a CDN is checked before it's used ([V8](../../open-questions.md#to-verify-during-the-build)).

### 2. One page, loaded on demand

- **Phase 1 has one Orders page**, with a table, filters, summary cards and a side panel for one order ([PRD OPS-1 to OPS-5](../../product/prd.md#72-ops-portal-page)).
- **One request returns the cards and the first page of rows**, so loading the page wakes the database at most once.
- **Pagination happens on the server.** Every count, including "Re-run all N matching", is worked out on the server, never from the rows in the browser.
- **Nothing refreshes by itself.** Every view shows "Counted at HH:MM" and a Refresh button. Filters live in the URL, so a view can be bookmarked and shared.

```mermaid
sequenceDiagram
    autonumber
    actor U as Person (browser)
    participant EA as App Service sign-in
    participant API as Ops API (BFF)
    participant V as Relay DB (ops views)
    U->>EA: GET /api/orders?status=FAILED&time=today (cookie)
    EA->>API: Forward with identity headers
    API->>API: Role from app settings (no database call)
    API->>V: One query: summary cards + first page of rows
    Note over V: If the database was asleep, this query wakes it (about a minute)
    V-->>API: Cards, rows, total count
    API->>API: Mask payload fields for roles other than Admin
    API-->>U: JSON, "Counted at 13:05"
```

**Phase 2 adds the Assistant page to the same app.** Its entry points are defined in the [PRD Phase 2 scope](../../product/prd.md#phase-2-scope-the-ai-support-assistant), and its order reads follow [ADR-0030](0030-assistant-live-order-data.md).

### 3. Reads come straight from the relay database's `ops` views

- The relay database gets an **`ops` schema of read-only objects** shaped for the page: the order list, one order's timeline and payloads, the store list and the system strip. Their definitions are in the [data model](../../architecture/data-model.md#portal-reads-the-ops-schema).
- The ops app's managed identity gets `SELECT` on the `ops` schema only. It can't read the order tables directly, and it can't write them.
- **Stuck is worked out in the order list**, from timestamps, when the query runs ([ADR-0003 §8](../order-plane/0003-order-plane.md#8-order-statuses)). The order list is an inline table-valued function rather than a view, so the portal and the daily check pass the same configured margins.
- **Orders are grouped by the merchant saved on the order.** The processor saves the POS store and customer on each order ([ADR-0003 §11](../order-plane/0003-order-plane.md#11-data-model)). An order not processed yet falls back to its store's current setup in `PlatformStores`, and an order with neither is shown as **Not set up**, under the platform's store ID ([PRD OPS-2](../../product/prd.md#72-ops-portal-page)).
- **This is an accepted risk.** Reviewer visits share the relay database's wake budget with ingestion. If they used it up, the database would pause until the 1st and orders would be refused. With sign-in required, that's unlikely for a demo. The guards are ones that already exist:
  - nothing polls;
  - the free-amount-remaining alert e-mails the owner ([ADR-0008](../general/0008-zero-cost-hosting.md));
  - the `AllowPublicReviewers` setting shuts reviewers out with one change ([ADR-0023 §2](0023-ops-portal-security.md#2-roles-in-the-portal)).

### 4. Re-runs go through the order plane's admin endpoint

- **The ops app never changes an order itself.** It calls the order plane's re-run endpoint with its managed-identity token and the `Orders.Admin` role ([ADR-0022 §4](../order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready)).
- **The endpoint takes a list of order keys**, with a configurable cap on the batch size. For each order it re-checks the status:
  - If the order is still `FAILED` or `REJECTED`, it writes an outbox row and sets `QUEUED` ([ADR-0003 §9](../order-plane/0003-order-plane.md#9-automatic-recovery)), and returns the new re-run number.
  - Otherwise it skips the order and says why.
- **A bulk re-run fixes the order IDs before the confirmation.** The ops API runs the filter, keeps the exact IDs and shows the count in the confirmation. Confirming sends those IDs, not the filter. So what the admin confirmed is exactly what runs, even if more orders match a minute later.
- **Bulk re-run is offered only for one re-runnable status plus one cause.** That way, `REJECTED` "fix first" orders aren't swept into a re-run of a POS outage.
- **The reply says "queued" or "skipped", not the final result.** Re-runs are asynchronous (outbox, then queue, then processor), so where the orders ended up shows on the next Refresh.

```mermaid
sequenceDiagram
    autonumber
    actor A as Admin
    participant API as Ops API (BFF)
    participant V as Relay DB (ops views)
    participant OP as Order plane admin endpoint
    participant ODB as Ops DB (audit log)
    A->>API: "Re-run all matching" (status FAILED, cause POS_ERROR)
    API->>V: Run the filter, keep the exact order IDs
    API-->>A: Confirm: 5 orders, cause POS_ERROR, "re-run helps"
    A->>API: Confirm (POST, same-origin)
    API->>OP: POST /ops/orders/rerun [5 order keys] (Entra token)
    OP->>OP: Per order: still FAILED? outbox row + QUEUED, else skip
    OP-->>API: 4 queued (re-run numbers), 1 skipped (already COMPLETED)
    API->>ODB: One audit entry per order, even if the call failed
    API-->>A: "4 queued, 1 skipped"
```

### 5. Masking on the server, with an allow-list per platform

- **Each platform has a list of the payload fields that are safe to show,** in `shared/SafeFields` ([ADR-0024](../general/0024-monorepo-layout.md#3-code-two-projects-need-goes-into-a-small-project-of-its-own)): IDs, items, quantities, prices and times. The masker walks the JSON and replaces every other value with `[masked: N chars]`. The structure is kept, so a masked payload still parses.
- **It fails closed.** A field the platform adds later stays masked until someone adds it to the list in a reviewed change. A test feeds in an unknown field and checks that it comes out masked.
- **The length is kept** because it can explain a failure, such as a note longer than the POS accepts.
- **Who sees what:**
  - only admins see raw data. Reviewers, support and any role added later get masked data, so a new role fails closed too;
  - copying the payload gives whatever the person can see;
- **The POS's error text is masked like payload text.** `ProcessingResults.ErrorDetail` can echo customer data, and it has no known structure, so everyone but admins gets it whole as `[masked: N chars]`. The status code and the reason code stay readable.
- **The browser never receives what it isn't allowed to show.** Masking in React would leave the raw data readable in the browser's developer tools.

### 6. Audit log in its own free database

- Every re-run writes **one audit entry per order** to an **ops database**: a separate Azure SQL free-tier database, the subscription's second after the relay. The mock POS has none ([ADR-0021](../order-plane/0021-order-plane-testing.md)).
- The entry is written even when the call to the order plane fails. It's the only record of who acted, because the order plane stores no people ([ADR-0022 §4](../order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready)).
- The order panel reads the audit entries only for orders with a re-run count above zero, so viewing orders rarely wakes this database.
- The table, `AuditEntries`, is defined in the [data model](../../architecture/data-model.md#dboauditentries). One confirmed action shares one batch ID across its entries, and the portal's identity can only insert and read, so entries can't be changed.

Phase 2 also stores completed Assistant turns in `ops`. Each conversation belongs to the signed-in user. The portal loads saved chats on the Assistant page and opens a transcript on request. Chat reads and writes use the same free database allowance as the audit log. See the [chat history data model](../../architecture/data-model.md#assistant-chat-history).

## Options considered

### Option A: A separate app reading the relay database's views directly (chosen)

| Dimension | Assessment |
|---|---|
| Complexity | Low: one app and one data path |
| Cost | $0: the free F1 plan, plus a third free database for the audit log |
| Scalability | Demo scale. Reviewer traffic shares the relay database's wake budget. |
| Team familiarity | High for ASP.NET Core. Medium for React and TypeScript. |

**Pros:**
- Isolated from ingestion.
- Always-current data.
- The least code.

**Cons:**
- Reviewer visits can wake the relay database (an accepted risk).

### Option B: Put the portal inside the order plane's Function App

| Dimension | Assessment |
|---|---|
| Complexity | Low |
| Cost | $0 |
| Scalability | Shares compute with ingestion |
| Team familiarity | High |

**Pros:**
- One deployment.

**Cons:**
- A portal change or crash could take ingestion down with it.

### Option C: Reviewers read a snapshot copied into a separate database

| Dimension | Assessment |
|---|---|
| Complexity | High: a copy job, a refresh rule and stale data |
| Cost | $0 |
| Scalability | Removes the wake risk completely |
| Team familiarity | Medium |

**Pros:**
- Reviewers can never touch ingestion's wake budget.

**Cons:**
- Too much machinery for a demo whose main user is the owner.

### Option D: Static Web Apps Free

| Dimension | Assessment |
|---|---|
| Complexity | Medium |
| Cost | Free only without our own backend. Linking one needs the paid Standard plan. |
| Scalability | Good |
| Team familiarity | Medium |

**Pros:**
- Global static hosting.

**Cons:**
- Its built-in functions have no managed identity.

### Other alternatives

| Option | Why not |
|---|---|
| Three pages: store health, a store's day, one order | Health, reconciliation and triage show the same orders counted the same way. One page with filters and cards does all three with less frontend code. |
| Pages that refresh themselves | Each poll keeps the free database awake and uses up its allowance |
| Automatic cut-off: an alert calls a webhook that pauses reviewer access | A new endpoint and a switch that survives restarts, for a risk the manual switch already covers |
| Cosmos DB free tier for reviewer reads | Never sleeps, but reviewer queries would run on a different engine from admin's SQL, so every filter and count would be written twice |
| Azure SQL Dynamic Data Masking | Masks whole columns, and the payload is one JSON column. The database also sees one identity (the ops app) for every person. |
| A deny-list of personal fields | Fails open: a field the platform adds later leaks until someone notices |
| Run the filter again when the admin confirms a bulk re-run | The count could change between confirmation and action, which isn't acceptable for an audited action |
| Re-run from the portal straight into the order tables | Two apps writing order state. The order plane alone owns its tables and its outbox. |
| Blazor Server | Needs a WebSocket per user, and F1 allows only 5 |

## Trade-off analysis

Option A keeps the portal small and current, at the cost of one accepted risk: reviewer traffic shares the relay database's wake budget. Option C removes that risk but adds a copy pipeline and stale data, which would be over-engineering for the traffic a demo gets. Option B saves a deployment but breaks the rule that the portal can never hurt ingestion.

## Consequences

- **Easier:**
  - One app and one data path keep the portal small enough to read line by line.
  - The portal can be stopped, redeployed or broken without affecting orders (scenario [S10](../../product/prd.md#s10)).
- **Harder:**
  - The order plane gains a batch re-run endpoint and an `ops` schema of read objects. Both are part of its contract with the portal, so changing them needs a change on both sides.
  - The subscription runs two free-tier databases: relay and ops.
- **Revisit when:** reviewer traffic grows. The reviewer snapshot (Option C) is then the next step.

## Action items

1. [x] Define the `ops` read objects with the schema, in the [data model](../../architecture/data-model.md#portal-reads-the-ops-schema).
2. [ ] Build the masker with the fail-closed test before any page shows a payload.
3. [x] Build the batch re-run endpoint in the order plane, with the per-order result contract above.
4. [x] Create the ops database and the `AuditEntries` table.
