# ADR-0009: Local development: a throwaway copy of everything, run by Aspire

- **Status:** Accepted
- **Date:** 2026-10-30. Revised 2026-12-03: how the order plane is tested moved to [ADR-0021](../order-plane/0021-order-plane-testing.md). Revised 2026-12-16: how telemetry reaches Application Insights, and the `Trace-Id` header (decision 3).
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
3. **Telemetry is set up once, with OpenTelemetry, in `shared/ServiceDefaults`.** It shows in the Aspire dashboard locally and in Application Insights in Azure. Application Insights isn't also registered directly, because that fails at startup under Aspire.
   - **ServiceDefaults decides what is measured; each environment only decides where it goes.** The OTLP exporter is used when `OTEL_EXPORTER_OTLP_ENDPOINT` is set (Aspire), and the Azure Monitor exporter when `APPLICATIONINSIGHTS_CONNECTION_STRING` is set (Azure).
   - **The exporter, never the Azure Monitor distro.** The distro brings its own request and HTTP instrumentation, which ServiceDefaults already adds. In the Functions worker it would also report every request a second time, because the host already reports it ([Learn](https://learn.microsoft.com/azure/azure-functions/opentelemetry-howto#duplicate-request-telemetry)).
   - **The Functions worker adds no request spans of its own.** It turns off ServiceDefaults' ASP.NET Core request instrumentation and calls `UseFunctionsWorkerDefaults()`, so its spans join the host's trace ([Learn](https://learn.microsoft.com/azure/azure-functions/opentelemetry-howto#enable-opentelemetry-in-your-app)).
   - **Each app is named by `OTEL_SERVICE_NAME`**, which becomes its role name in Application Insights: `order-plane` and `ops-portal-api`.
   - **Every HTTP response carries a `Trace-Id` header** with the 32-character trace ID, which Application Insights calls `operation_Id`, so a caller or support staff can quote it. W3C's `traceresponse` header is only a draft ([W3C Trace Context Level 2](https://www.w3.org/TR/trace-context-2/#traceresponse-header)).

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
