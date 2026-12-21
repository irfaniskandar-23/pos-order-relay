# Architecture

This document describes **what the system is**: its parts, how they connect, and where each one runs. The reasons behind each choice are in the [ADRs](../adr/README.md), grouped into general decisions, the order plane and the ops portal. What gets built in which phase is in the [PRD](../product/prd.md).

## 1. Scope and drivers

The system is **two products**:
- **The order plane** (one Azure Function App) gets delivery-platform orders into the POS, exactly once, and recovers from failures by itself.
- **The ops portal** (one App Service app) lets people see every order, understand failures, and re-run failed orders.

They share three things, listed in [how the two products talk](#how-the-two-products-talk): read-only views in the relay database, one admin endpoint, and each platform's list of fields that are safe to show. Phase 1 covers both. The ops portal adds the AI support assistant in Phase 2 ([PRD Phase 2 scope](../product/prd.md#phase-2-scope-the-ai-support-assistant)). It reads live orders through the portal's existing services ([ADR-0030](../adr/ops-portal/0030-assistant-live-order-data.md)).

| Driver | Target | Shapes |
|---|---|---|
| No lost orders | Every order received is in the POS, or visible with a reason | Transactional outbox, statuses, Stuck ([ADR-0003](../adr/order-plane/0003-order-plane.md)) |
| Grab's contract | Reply within 10 seconds; a 2xx means "we have it" | Save first, send after; the POS call is asynchronous |
| Cost | About $0 a month, live all the time | Free tiers, no polling, a wake budget of about 200 database wakes a month ([ADR-0008](../adr/general/0008-zero-cost-hosting.md)) |
| Isolation | Stopping or breaking the portal never affects ingestion | Two apps, a read-only views contract ([ADR-0014](../adr/ops-portal/0014-ops-portal.md)) |
| Privacy | Reviewers never see personal data | Server-side masking with a fail-closed allow-list |
| Scale | Demo scale: a few thousand orders a day at most, a handful of portal users | One queue, one Function App, free-tier SQL |

## 2. System context

Who uses the system, and what it talks to.

```mermaid
flowchart TB
    GRAB["GrabFood<br/>(simulated in Phase 1)"]
    SUP["Support agent ·<br/>Reviewer"]
    ENG["Integration engineer<br/>(admin)"]

    subgraph SYS ["POS Order Relay"]
        OP["Order plane<br/>receive · queue · deliver · recover"]
        PORTAL["Ops portal<br/>see · explain · re-run"]
    end

    POS["POS<br/>(mock in Phase 1)"]
    IDP["Microsoft Entra ID<br/>(sign-in)"]
    MAIL["Operator e-mail<br/>(alerts)"]

    GRAB -- "orders (webhook, OAuth token)" --> OP
    OP -- "create or update order (API key)" --> POS
    SUP -- "browse orders" --> PORTAL
    ENG -- "re-run failed orders" --> PORTAL
    PORTAL -- "read views · admin re-run" --> OP
    PORTAL -- "sign-in" --> IDP
    OP -- "metric alerts" --> MAIL
```

### How the two products talk

The order plane works without the ops portal, and the portal never writes order data. Between them there are three contracts and nothing else:

| What | From → to | Contract | Decided in |
|---|---|---|---|
| Reading orders | Ops app → relay database | `SELECT` on the read-only `ops` views only, with the ops app's managed identity | [ADR-0014 §3](../adr/ops-portal/0014-ops-portal.md#3-reads-come-straight-from-the-relay-databases-ops-views), [data model](data-model.md#portal-reads-the-ops-schema) |
| Re-running orders | Ops app → order plane's admin endpoint | An Entra token with the `Orders.Admin` role, and the request and response records in `shared/AdminApi`. The order plane stores no people; who clicked is in the ops audit log. | [ADR-0022 §4](../adr/order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready), [ADR-0014 §4](../adr/ops-portal/0014-ops-portal.md#4-re-runs-go-through-the-order-planes-admin-endpoint) |
| Safe fields for masking | `shared/SafeFields` → ops app's masker | One list per platform of the payload fields that are safe to show. The masker masks everything else. A pull request that changes a platform's adapter checks its list too. | [ADR-0024](../adr/general/0024-monorepo-layout.md#3-code-two-projects-need-goes-into-a-small-project-of-its-own), [ADR-0007](../adr/order-plane/0007-platform-adapters.md), [ADR-0014 §5](../adr/ops-portal/0014-ops-portal.md#5-masking-on-the-server-with-an-allow-list-per-platform) |

The code both apps use sits in `shared/`, and neither app references the other's projects ([ADR-0024](../adr/general/0024-monorepo-layout.md)). The order plane owns the `ops` views, and creates and changes them in its EF Core migrations, like its tables ([ADR-0026 §3](../adr/order-plane/0026-order-plane-code-structure.md#3-schema-changes-ef-core-migrations-applied-by-the-deploy)).

## 3. Tech stack

The one list of what the system uses. Versions and tiers change here, in place. Exact package versions live in the code (`global.json`, `Directory.Packages.props`, Bicep) once it exists.

| Concern | Choice | Version / tier | Why |
|---|---|---|---|
| Language and runtime | C# on .NET | .NET 10 (LTS), for every app | [ADR-0001](../adr/general/0001-platform-and-runtime.md) |
| Order plane compute | Azure Functions, isolated worker model | Functions runtime 4.x, Flex Consumption, no always-ready instances | [ADR-0001](../adr/general/0001-platform-and-runtime.md), [ADR-0008](../adr/general/0008-zero-cost-hosting.md) |
| Queue | Azure Service Bus: `orders` queue + dead-letter queue | Basic, with a `CanNotDelete` lock on the namespace | [ADR-0001](../adr/general/0001-platform-and-runtime.md), [ADR-0003](../adr/order-plane/0003-order-plane.md) |
| Sweep requests | Azure Queue Storage (`sweep-requests`) | The storage account Functions already uses | [ADR-0003 §5](../adr/order-plane/0003-order-plane.md#5-who-sends-outbox-rows) |
| Databases | Azure SQL Database: **relay**, **ops** (audit log) | Free tier, each set to pause when its monthly allowance runs out | [ADR-0001](../adr/general/0001-platform-and-runtime.md), [ADR-0008](../adr/general/0008-zero-cost-hosting.md) |
| Ops portal | ASP.NET Core API (BFF) + React and TypeScript | .NET 10, this project's free App Service F1 plan | [ADR-0014](../adr/ops-portal/0014-ops-portal.md) |
| Mock POS | ASP.NET Core minimal API | .NET 10, this project's free App Service F1 plan | [ADR-0001](../adr/general/0001-platform-and-runtime.md) |
| Secrets and signing keys | Azure Key Vault | Standard, no automated rotation | [ADR-0010](../adr/general/0010-security-boundaries.md), [ADR-0008](../adr/general/0008-zero-cost-hosting.md#keeping-key-vault-at-cents) |
| Identity | Managed identity, Microsoft Entra ID, App Service sign-in (Microsoft accounts) | Entra free tier | [ADR-0010](../adr/general/0010-security-boundaries.md), [ADR-0022](../adr/order-plane/0022-order-plane-security.md), [ADR-0023](../adr/ops-portal/0023-ops-portal-security.md) |
| Telemetry | OpenTelemetry, exported to Sentry (Azure) and the Aspire dashboard (local) | Free Azure metric alerts and Sentry Issue alerts; $1 budget alert | [ADR-0009](../adr/general/0009-local-development.md), [ADR-0008](../adr/general/0008-zero-cost-hosting.md) |
| Local development and tests | Aspire (local only), Docker: SQL Server, Service Bus emulator, Azurite; Testcontainers; xUnit | — | [ADR-0009](../adr/general/0009-local-development.md), [ADR-0021](../adr/order-plane/0021-order-plane-testing.md) |
| Infrastructure and delivery | Bicep; GitHub Actions signing in to Azure with OIDC | On every merge to `main`, test again, then deploy only what changed | [ADR-0001](../adr/general/0001-platform-and-runtime.md), [ADR-0025](../adr/general/0025-ci-cd-and-deployment.md) |
| Region | Azure Southeast Asia | — | [ADR-0001](../adr/general/0001-platform-and-runtime.md) |

## 4. Order plane

### 4.1 Big picture

```mermaid
flowchart LR
    G["Grab<br/>(simulator)"]

    subgraph FA ["Order plane: Function App"]
        TE["Token endpoint<br/>(HTTP)"]
        WH["Webhook<br/>(HTTP)"]
        SW["Outbox sweep<br/>(Storage-queue trigger,<br/>daily timer)"]
        PR["Processor<br/>(Service Bus trigger)"]
        AD["Admin endpoints<br/>(HTTP, Orders.Admin)"]
        DC["Daily check<br/>(timer)"]
    end

    SQL[("Relay DB<br/>Orders · OrderVersions · OutboxMessages · ProcessingResults<br/>PosCustomers · PosStores · PlatformStores · PosStoreBreakers<br/>+ ops read objects")]
    SB[["Service Bus<br/>orders + dead-letter queue"]]
    SQ[["Queue Storage<br/>sweep-requests"]]
    KV["Key Vault<br/>signing key · client hashes · POS keys"]
    POS["Mock POS<br/>(orders in memory)"]
    MON["Azure metric alerts"]
    SEN["Sentry<br/>traces · logs · Issues"]

    G -- "1. client credentials" --> TE
    TE -- "sign" --> KV
    G -- "2. order (Bearer)" --> WH
    WH -- "3. order + version + outbox row<br/>(one transaction)" --> SQL
    WH -- "4. send order key" --> SB
    WH -. "send failed: sweep request" .-> SQ
    SQ -. "after 1 minute" .-> SW
    SW -- "send unsubmitted rows" --> SB
    SB -- "5. deliver" --> PR
    PR -- "6. lease, store, breaker, attempt" --> SQL
    PR -- "7. POS key" --> KV
    PR -- "8. create or update (Idempotency-Key)" --> POS
    PR -- "retry or health check (scheduled)" --> SB
    AD -- "re-run · re-queue · setup" --> SQL
    DC -- "Stuck / failure rate" --> MON
    FA -. "OpenTelemetry" .-> SEN
```

### 4.2 Components

The order plane's components below are one Function App, built as ports and adapters. How its code is organized is in [ADR-0026](../adr/order-plane/0026-order-plane-code-structure.md#1-ports-and-adapters-in-one-project).

| Component | Runs as | Responsibility | Detail |
|---|---|---|---|
| **Token endpoint** | HTTP function | Issues 1-hour tokens to Grab with OAuth client credentials, in Grab's JSON dialect. Never touches SQL. | [ADR-0022 §1](../adr/order-plane/0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect) |
| **Webhook** | HTTP function | Checks the token, reads the envelope (order ID, store ID, edit flag and, if present, the short order number), and saves the order, its version and an outbox row in one transaction. Sends the message, and replies 2xx once the order is saved. | [ADR-0003 §2–3](../adr/order-plane/0003-order-plane.md#2-ingest-save-then-send) |
| **Outbox sweep** | Storage-queue trigger, daily timer, and called after each processor run | Sends outbox rows still unsubmitted. The daily run also tries one parked order per store. | [ADR-0003 §5](../adr/order-plane/0003-order-plane.md#5-who-sends-outbox-rows) |
| **Processor** | Service Bus trigger | Claims the order's lease, finds the store, checks its breaker, maps the payload, and creates or updates the POS order. Classifies the result, and writes the result row, the status and any follow-up message. | [ADR-0003 §6–7](../adr/order-plane/0003-order-plane.md#6-processing-an-order) |
| **Circuit breaker** | One `PosStoreBreakers` row per POS store | Opens after repeated "POS down" results. While it's open, the store's orders wait without using attempts, and a health check checks the POS. | [ADR-0003 §9](../adr/order-plane/0003-order-plane.md#9-automatic-recovery) |
| **Admin endpoints** | HTTP functions, `Orders.Admin` role | Re-run a list of `FAILED` or `REJECTED` orders. Re-queue dead-lettered orders. Save store setup. `/health/ready` wakes the database before a demo. | [ADR-0014 §4](../adr/ops-portal/0014-ops-portal.md#4-re-runs-go-through-the-order-planes-admin-endpoint), [ADR-0022 §4](../adr/order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready) |
| **Daily check** | Timer, after the daily sweep | Counts Stuck orders and the failure rate per store for the previous day, and alerts over the threshold. Stores nothing. | [PRD ORD-6](../product/prd.md#71-order-plane) |
| **Platform adapter** | Code inside the Function App | Everything Grab-specific: the envelope and the mapping. Grab's safe fields for the masker are in `shared/SafeFields`. | [ADR-0007](../adr/order-plane/0007-platform-adapters.md) |
| **Relay DB** | Azure SQL | The source of truth: eight tables, and the `ops` read objects for the portal | [ADR-0003 §11](../adr/order-plane/0003-order-plane.md#11-data-model), [data model](data-model.md#order-plane-relay-database) |
| **Mock POS** | App Service (F1) | Creates, updates and looks up orders by external ID, kept in memory. Returns 409 for a duplicate; answers new creates and updates at random with success, an error or a timeout, and item codes force the outcome. Ignores `Idempotency-Key`, playing a POS without key support ([ADR-0021](../adr/order-plane/0021-order-plane-testing.md)). Has failure-mode switches for the demo. Shares the POS API's records with the processor through `shared/PosApi`. | [PRD DEMO-2](../product/prd.md#76-demo-data-and-failure-modes) |

### 4.3 Flows

Each flow has one diagram, in the ADR that decides it:

| Flow | Diagram |
|---|---|
| An order comes in (save, send, reply) | [ADR-0003 §2](../adr/order-plane/0003-order-plane.md#2-ingest-save-then-send) |
| An order is processed (lease, store, breaker, POS) | [ADR-0003 §6](../adr/order-plane/0003-order-plane.md#6-processing-an-order) |
| Order status lifecycle | [ADR-0003 §8](../adr/order-plane/0003-order-plane.md#8-order-statuses) |
| Tables and how they relate (ERD) | [Data model](data-model.md#diagram) |
| Grab gets a token and sends an order | [ADR-0022, Flow C](../adr/order-plane/0022-order-plane-security.md#flow-c-the-grab-simulator-sends-an-order) |

## 5. Ops portal

### 5.1 Big picture

```mermaid
flowchart LR
    U["People in a browser<br/>reviewer · support · admin"]

    subgraph OPS ["Ops app: App Service F1"]
        EA["App Service sign-in<br/>Microsoft"]
        UI["React page<br/>filters · cards · table · order panel"]
        API["Ops API (BFF)<br/>roles · masker · bulk re-run · audit"]
    end

    subgraph OP ["Order plane"]
        ADM["Admin endpoint<br/>re-run"]
    end

    REL[("Relay DB<br/>ops schema (read-only)")]
    ODB[("Ops DB<br/>AuditEntries")]

    U -- "1. sign in, then session cookie" --> EA
    EA --> UI
    UI -- "2. same-origin API calls" --> API
    API -- "3. SELECT on ops.* only" --> REL
    API -- "4. Entra token, Orders.Admin" --> ADM
    ADM -- "outbox row, QUEUED" --> REL
    API -- "5. one audit entry per order" --> ODB
```

### 5.2 Components

| Component | Responsibility | Detail |
|---|---|---|
| **App Service sign-in** | Signs people in with a Microsoft account, and keeps an HttpOnly session cookie. The browser never holds a token. | [ADR-0023 §1](../adr/ops-portal/0023-ops-portal-security.md#1-people--ops-portal-sign-in-bff-and-csrf) |
| **React frontend** | The Orders page shows filters, summary cards, the order table and the order panel. Phase 2 adds the Assistant page. The frontend shows what the API returns and holds no business logic. | [PRD §7.2](../product/prd.md#72-ops-portal-page), [ADR-0014 §2](../adr/ops-portal/0014-ops-portal.md#2-one-page-loaded-on-demand) |
| **Ops API (BFF)** | Checks the role from app settings, queries the `ops` views, masks personal data, fixes bulk re-run sets, calls the admin endpoint, and writes the audit log | [ADR-0014](../adr/ops-portal/0014-ops-portal.md) |
| **`ops` views** | Read-only views in the relay database, shaped for the page: the order list with Stuck worked out, one order's timeline, and counts per store and merchant | [ADR-0014 §3](../adr/ops-portal/0014-ops-portal.md#3-reads-come-straight-from-the-relay-databases-ops-views) |
| **Ops DB** | Data the portal owns. In Phase 1 that's only the audit log. | [ADR-0014 §6](../adr/ops-portal/0014-ops-portal.md#6-audit-log-in-its-own-free-database) |

### 5.3 Flows

| Flow | Diagram |
|---|---|
| Sign in | [ADR-0023, Flow A](../adr/ops-portal/0023-ops-portal-security.md#flow-a-you-sign-in-to-the-portal-with-a-microsoft-account) |
| Load the page | [ADR-0014 §2](../adr/ops-portal/0014-ops-portal.md#2-one-page-loaded-on-demand) |
| Bulk re-run, confirmed and audited | [ADR-0014 §4](../adr/ops-portal/0014-ops-portal.md#4-re-runs-go-through-the-order-planes-admin-endpoint) |
| Admin re-run, end to end through identity | [ADR-0022, Flow B](../adr/order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready) |

## 6. Deployment

Everything runs in one Azure subscription, in Southeast Asia, deployed by Bicep from GitHub Actions. How the pipeline tests and deploys is in [ADR-0025](../adr/general/0025-ci-cd-and-deployment.md).

```mermaid
flowchart TB
    GH["GitHub Actions<br/>(OIDC, no secrets)"]

    subgraph RG ["Resource group"]
        subgraph FLEX ["Flex Consumption"]
            FAPP["Function App<br/>order plane"]
        end
        subgraph F1 ["App Service plan F1"]
            OAPP["Ops app"]
            PAPP["Mock POS"]
        end
        ST["Storage account<br/>deployment package · sweep-requests queue"]
        SBN["Service Bus namespace (Basic)<br/>orders queue · CanNotDelete lock"]
        subgraph SQLS ["Azure SQL server"]
            D1[("relay (free)")]
            D3[("ops (free)")]
        end
        KVT["Key Vault (Standard)"]
    end

    SEN["Sentry (outside Azure)<br/>one project per app"]

    ENTRA["Microsoft Entra ID<br/>app registrations · Orders.Admin role"]

    GH -- "Bicep + deploy" --> RG
    FAPP --> ST
    FAPP --> SBN
    FAPP --> D1
    FAPP --> KVT
    OAPP --> D1
    OAPP --> D3
    OAPP -- "admin API" --> FAPP
    PAPP --> D2
    FAPP -.-> SEN
    OAPP -.-> SEN
    OAPP -. "sign-in" .-> ENTRA
```

Every arrow between our own resources uses **managed identity**. The mock POS's key and Grab's client secret hashes live in Key Vault ([ADR-0010](../adr/general/0010-security-boundaries.md#the-doors)).

## 7. Reliability

| What fails | What happens | Who notices | Decided in |
|---|---|---|---|
| The POS is down | The store's breaker opens. Orders wait without using attempts, and drain when a health check succeeds. | `ScheduledMessages` alert | [ADR-0003 §9](../adr/order-plane/0003-order-plane.md#9-automatic-recovery) |
| The POS rejects one order's data | `REJECTED` on the first attempt, with a catalog reason | Portal, daily check | [ADR-0003 §7](../adr/order-plane/0003-order-plane.md#7-classifying-results-did-the-pos-answer) |
| A store isn't set up | `REQUIRE_SETUP`, released automatically once it's fixed | Portal, daily check | [ADR-0003 §9](../adr/order-plane/0003-order-plane.md#9-automatic-recovery) |
| Service Bus is down at ingest | The order is saved and gets a 2xx. The sweep sends it later. | Function-failure alert, Stuck | [ADR-0003 §5](../adr/order-plane/0003-order-plane.md#5-who-sends-outbox-rows) |
| SQL is asleep | The first request waits about a minute. Grab's retry plus the unique indexes keep it to one order. | — | [ADR-0008](../adr/general/0008-zero-cost-hosting.md) |
| SQL or Key Vault is unreachable mid-processing | Service Bus redelivers, and the message is dead-lettered after the maximum delivery count | `DeadletteredMessages` alert | [ADR-0003 §7](../adr/order-plane/0003-order-plane.md#7-classifying-results-did-the-pos-answer) |
| A processor crashes mid-call | The lease expires, Service Bus redelivers, and the idempotency key plus 409 prevent a second POS order | Stuck, if it persists | [ADR-0003 §6](../adr/order-plane/0003-order-plane.md#6-processing-an-order) |
| The ops portal is down | Nothing happens to orders | — | [ADR-0014](../adr/ops-portal/0014-ops-portal.md) |
| The wake budget runs low | Free-amount alert e-mail. Reviewer access can be switched off. | Metric alert | [ADR-0008](../adr/general/0008-zero-cost-hosting.md) |

## 8. Observability

- **Tracing.** Every function and the ops API use OpenTelemetry and export to Sentry, one project per app ([ADR-0009](../adr/general/0009-local-development.md#decision) decision 3). Locally, the same telemetry appears in the Aspire dashboard.
  - **One order is one trace.** Grab sends no `traceparent`, so the webhook's run starts the trace. An outbox row carries its trace context, and so does the Service Bus message, so the processor's run, its scheduled retries and a message the sweep sends later all join the original trace.
  - **Each span that works on an order carries its key** as the `order.key` tag, for example `grab:123-CYNKLPCVRN5`, so a support question about one order leads to its trace. Each POS attempt also stores its trace ID in `ProcessingResults` ([data model](data-model.md#dboprocessingresults)).
- **Logging platform calls**, following Grab's troubleshooting guide ("partners should log all API calls… at the very least… the X-Request-ID or X-Grabkit-Grab-RequestId values in the response headers", [GrabFood API v1.1.3](https://developer.grab.com/docs/grabfood/api/v1-1-3#tag/troubleshooting)).
  - **Incoming webhooks:** log the request headers, except `Authorization`, which holds our token.
  - **Calls we make to Grab's APIs**, which start after Phase 1 with accepting and rejecting orders: log `X-Request-ID` and `X-Grabkit-Grab-RequestId` from every response.
  - **The incoming order's body is logged, at Information**, so a payload that won't deserialize can be read in Sentry next to its warning. It's the one exception to keeping customer personal data out of logs, and it sends that data to Sentry's US servers. Every other body is never logged; a saved order's exact body is in `OrderVersions.RawPayload` ([data model](data-model.md#dboorderversions)).
- **Free metric alerts** watch scheduled messages staying high for more than 5 minutes, any dead-lettered message, and each database's free amount remaining. Function failures, including failed sweeps and a failed daily check, alert as Sentry Issues ([ADR-0003 §10](../adr/order-plane/0003-order-plane.md#10-alerts)). Log-search alerts aren't used, because they aren't free ([ADR-0008](../adr/general/0008-zero-cost-hosting.md)).
- **Spending.** An Azure budget alert fires at $1.

## 9. What to revisit as the system grows

| Trigger | Change |
|---|---|
| Real traffic, or reviewer traffic near the wake budget | Always-on SQL Basic (about $4.90 a month), then a polling outbox relay with a bounded delay |
| Cold starts break Grab's 10 seconds in the live demo | An always-ready Functions instance, not used for now ([ADR-0008](../adr/general/0008-zero-cost-hosting.md#consequences)) |
| A second delivery platform | A new adapter. Check `PlatformStores` and `PosStoreBreakers` for one store on two platforms. |
| Cancellations, or accepting and rejecting orders | A cancellation becomes another stored version ([ADR-0003](../adr/order-plane/0003-order-plane.md#consequences)) |
| Support staff join | Entra app roles instead of `AdminUserIds`, and company-only sign-in ([ADR-0023 §2](../adr/ops-portal/0023-ops-portal-security.md#2-roles-in-the-portal)) |
| Phase 2: the AI assistant | Designed after Phase 1. It reuses the `ops` views and the masker. |

Running everything locally is covered in [developer-experience.md](../engineering/developer-experience.md).
