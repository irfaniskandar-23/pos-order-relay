# ADR-0009: Local development: a throwaway copy of everything, run by Aspire

- **Status:** Accepted
- **Date:** 2026-10-30. Revised 2026-12-03: how the order plane is tested moved to [ADR-0021](../order-plane/0021-order-plane-testing.md). Revised 2026-12-16: how telemetry reaches Sentry, and the `Trace-Id` header (decision 3). Revised 2026-12-17: the Functions host sends nothing to Sentry, and plumbing calls and logs are left out (decision 3).
- **Deciders:** Project owner

## Context

Without a local copy of the queue, developers test against shared cloud queues, sometimes production ones, and local traffic leaks into real queues ([P6](../../product/prd.md#p6)).

**Constraints**
- One developer on Windows.
- CI on GitHub-hosted runners.
- $0 for the test infrastructure.

## Decision

1. **Every developer and every test run gets its own disposable copy of the queue and the database.** Real Azure is used only for the deployed environment.
2. **Aspire runs the whole system locally** with one command and a dashboard. It's used **only locally, never to deploy**. Deployment uses Bicep ([ADR-0001](0001-platform-and-runtime.md)).
3. **Telemetry is set up once, with OpenTelemetry, in `shared/ServiceDefaults`.** It shows in the Aspire dashboard locally and in [Sentry](https://sentry.io) in Azure, one Sentry project per app. Sentry replaced Application Insights, whose portal made finding one order's trace slow.
   - **ServiceDefaults decides what is measured; each environment only decides where it goes.** When `Sentry:Dsn` is set (Azure), spans go to Sentry through its OTLP exporter, and errors, warnings and logs through Sentry's SDK, linked by trace ID ([Sentry](https://docs.sentry.io/platforms/dotnet/guides/aspnetcore/tracing/instrumentation/opentelemetry-otlp/)). Otherwise the OTLP exporter is used when `OTEL_EXPORTER_OTLP_ENDPOINT` is set (Aspire).
   - **The DSN wins when both are set**, because Sentry's exporter can't run beside `UseOtlpExporter`: startup fails.
   - **OpenTelemetry stays the only source of spans.** Sentry's SDK makes none of its own (`UseOtlp()`). Plumbing isn't traced: Sentry's own uploads, managed identity token fetches, and the Functions worker settling a Service Bus message through its host (`/Settlement/` on 127.0.0.1). Information logs from `Azure.Core`, `Azure.Messaging.ServiceBus`, `System.Net.Http.HttpClient` and `Microsoft.AspNetCore` are kept to warnings and errors, because spans already record those steps.
   - **What Sentry doesn't keep:** OpenTelemetry metrics ([Sentry](https://docs.sentry.io/concepts/otlp/)), and the exceptions recorded on spans ([Sentry](https://docs.sentry.io/concepts/otlp/direct/traces/)). A span keeps its error status and `error.type`; the full exception arrives as an Issue from the log line that reported it.
   - **Each DSN is a Bicep parameter**, from a GitHub repository variable, because Bicep writes every app setting on each deploy. It needs no secret or Key Vault: a DSN only lets its holder send data to that project. It stays out of the public repo, so no one else fills the free quota ([Sentry](https://docs.sentry.io/concepts/key-terms/dsn-explainer/)).
   - **The Functions host sends nothing to Sentry**, so its startup, scale-in (`/admin/host/drain`) and listener noise stays out. The worker calls `UseFunctionsWorkerDefaults()` for a span per function run, which carries the reply's `http.response.status_code` ([Learn](https://learn.microsoft.com/azure/azure-functions/opentelemetry-howto#enable-opentelemetry-in-your-app)). It makes no ASP.NET Core request span: that span starts a trace of its own, cut off from the function's.
   - **Each app is named by `OTEL_SERVICE_NAME`**, which names it on its spans in Sentry: `order-plane` and `ops-portal-api`.
   - **Every HTTP response carries a `Trace-Id` header** with the 32-character trace ID, which Sentry searches by, so a caller or support staff can quote it. W3C's `traceresponse` header is only a draft ([W3C Trace Context Level 2](https://www.w3.org/TR/trace-context-2/#traceresponse-header)).

Each app decides how it's tested on top of this: the order plane in [ADR-0021](../order-plane/0021-order-plane-testing.md), and the ops portal in [ADR-0027 §7](../ops-portal/0027-ops-portal-code-structure.md#7-tests). How to run it all, and the emulators' limits, are in [developer-experience.md](../../engineering/developer-experience.md).

## Options considered

### Option A: Containers per developer and per test run (chosen)

| Dimension | Assessment |
|---|---|
| Complexity | Medium: Docker, Testcontainers and Aspire |
| Cost | $0 |
| Scalability | Each run is isolated, so parallel runs can't collide |
| Team familiarity | Medium: Aspire is newer to the developer |

**Pros:**
- Real broker behaviour.
- No leaks into cloud queues.
- The same tests run on the laptop and in CI.

**Cons:**
- Docker Desktop is required.
- The emulator has no managed identity, metrics or alerts.

### Option B: A shared cloud "dev" queue

| Dimension | Assessment |
|---|---|
| Complexity | Low |
| Cost | Costs money |
| Scalability | Developers and runs collide |
| Team familiarity | High |

**Pros:**
- No Docker needed.

**Cons:**
- It is exactly problem [P6](../../product/prd.md#p6): shared and leaky.

### Other alternatives

| Option | Why not |
|---|---|
| Aspire for deployment as well | Aspire deploys Functions as containers (to Container Apps or a Premium V3 App Service plan), which conflicts with Flex Consumption and costs money |
| In-memory fakes instead of the emulator | They can't prove broker behaviour. Compared in [ADR-0021](../order-plane/0021-order-plane-testing.md#option-b-in-memory-fakes-instead-of-the-emulator). |

## Trade-off analysis

Option B is exactly the problem [P6](../../product/prd.md#p6) describes: shared and leaky. Option A costs a Docker dependency and some start-up time per run. In return every developer and every run is isolated, and the same setup runs on the laptop and in CI.

## Consequences

- **Easier:** the same tests run on every pull request in CI as on the laptop.
- **Harder:**
  - Docker Desktop (WSL2 backend) is required on development machines.
  - Identity and alerting can only be verified in Azure.
- **Revisit when:** the repository ([ADR-0024](0024-monorepo-layout.md)) and the CI pipeline ([ADR-0025](0025-ci-cd-and-deployment.md)) are set up ([scenario tests measured on GitHub's runners](../../engineering/developer-experience.md#continuous-integration)).

## Action items

1. [x] Create the Aspire AppHost: SQL Server, the Service Bus emulator, Azurite, the Function App, the mock POS and the ops app. The Grab simulator isn't started with them, because it only sends orders when asked ([ADR-0021](../order-plane/0021-order-plane-testing.md#stand-ins-for-grab-and-the-pos)).
