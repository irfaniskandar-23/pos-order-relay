# Error tracing: design

- **Group:** general
- **Milestone:** M3. Closes Q17, which blocked M3, and Q19.
- **Builds on:** [ADR-0009](../../../adr/general/0009-local-development.md#decision) decision 3 (telemetry), [ADR-0008](../../../adr/general/0008-zero-cost-hosting.md#decision) (cost), [ADR-0003 §10](../../../adr/order-plane/0003-order-plane.md#10-alerts) (alerts), [architecture §8](../../../architecture/architecture.md#8-observability)
- **Plan:** none. The owner asked for the work end to end in one pull request, one commit per task.

## Why

A customer says orders take 15 to 20 seconds. Today the engineer can only guess, because nothing leaves the apps in Azure:
- `ServiceDefaults` measures requests, HTTP calls, SQL and Service Bus, but its only exporter is OTLP, used only when Aspire sets its address. In Azure the spans are made and dropped.
- `infra/` has no Application Insights.
- Nothing ties a support question about order `grab:ABC00789` to a trace.

**Done means:** an engineer opens Application Insights and finds a slow or failed order by its key, a request by the trace ID in its `Trace-Id` header, or a slow bucket in Performance. They then see the whole order as one timeline: the webhook run, the queue wait, the processor run and the POS call, with the ILogger lines in place. A function failure e-mails an alert.

## What it builds

**Azure ([`infra/main.bicep`](../../../../infra/main.bicep))**
- One Log Analytics workspace with a **daily cap of 0.16 GB**, and one workspace-based Application Insights resource, shared by both apps ([ADR-0008](../../../adr/general/0008-zero-cost-hosting.md#decision)).
- `APPLICATIONINSIGHTS_CONNECTION_STRING` and `OTEL_SERVICE_NAME` on the order plane (`order-plane`) and the ops portal (`ops-portal-api`). The mock POS gets neither: it's a stand-in.
- The **function-failure alert**: a metric alert on Application Insights' standard `requests/failed` metric, for the role `order-plane` ([Learn](https://learn.microsoft.com/azure/azure-monitor/app/metrics-overview#failed-requests-requestsfailed)).

**`shared/ServiceDefaults`**
- **The Azure Monitor exporter**, alongside OTLP, used when the connection string is set. The exporter only, never the distro ([ADR-0009](../../../adr/general/0009-local-development.md#decision) decision 3).
- **A switch to leave out ASP.NET Core request spans**, which the order plane uses because the Functions host already makes them.
- **`Trace-Id` on every response:** the 32-character trace ID, the value Application Insights calls `operation_Id`.
- **`order.key`**, the one tag name for an order's key, and a helper that puts it on the current span.

**Order plane**
- `UseFunctionsWorkerDefaults()`, so the worker's spans join the host's trace and the outbox row's `TraceParent` is filled.
- `order.key` on the span when the webhook saves an order and when the processor works on it.
- A failed call's span is marked as failed, with its exception, where the middleware turns the exception into a 500.
- The `Trace-Id` header, through worker middleware.

**Ops portal API**
- The `Trace-Id` header, and `order.key` on the order panel's span.

## Not in this work

| What | Where it's decided |
|---|---|
| Logging Grab's `X-Request-ID` and `X-Grabkit-Grab-RequestId` | [Architecture §8](../../../architecture/architecture.md#8-observability): with the first call to Grab's APIs, after Phase 1 |
| Showing the trace ID in the order panel | A follow-up, once real orders exist (M5) |
| Browser telemetry | A PRD future consideration |

## Approaches

| Approach | Trade-off | Chosen |
|---|---|---|
| **Exporter only, in both apps** | ServiceDefaults owns every sensor, so nothing is measured twice. No Live Metrics | ✅ |
| Distro in the portal API, exporter in the worker | Live Metrics, but the distro adds its own ASP.NET Core and HTTP sensors on top of ServiceDefaults' | |
| Distro in both | Microsoft warns that it reports each Functions request twice ([Learn](https://learn.microsoft.com/azure/azure-functions/opentelemetry-howto#duplicate-request-telemetry)) | |

## Calls made, open to challenge

1. **The header is `Trace-Id`**, not `X-Trace-Id`, because RFC 6648 retires the `X-` prefix. W3C's `traceresponse` is still a draft, and its value carries the span ID too. Support needs only the trace ID.
2. **The Problem Details body keeps ASP.NET Core's `traceId`**, the full W3C ID. The trace ID is its middle part, so either finds the trace.
3. **`order.key` sits on the worker's span, not the host's request row.** The worker can't change the host's span. Transaction search looks across every span type, so the key still finds the trace.
4. **The failure alert counts failed requests, not only exceptions.** For HTTP functions this includes 4xx answers other than 401, so a burst of bad requests also alerts. At demo scale that's a signal worth having. One time series, inside the free allowance.
5. **0.16 GB a day** spreads the 5 GB free amount over a 31-day month. Bicep has no decimal literal, so it's written `json('0.16')`.

## How it's proven

- `dotnet build` with 0 errors, and the existing tests.
- New tests: the `Trace-Id` header on a portal API response, success and error; the helper that sets `order.key`.
- Locally, under Aspire: one webhook order shows as one trace in the dashboard, with the processor's spans in it and `order.key` on them, and no request counted twice.
- **Only after deploy:** the same trace in Application Insights, the role names, and the alert.
