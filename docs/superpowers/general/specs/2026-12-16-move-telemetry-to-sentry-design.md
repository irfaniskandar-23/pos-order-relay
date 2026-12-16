# Move telemetry to Sentry: design

- **Group:** general
- **Milestone:** M3. Replaces the exporter chosen in [error tracing](2026-12-16-error-tracing-design.md).
- **Builds on:** [ADR-0009](../../../adr/general/0009-local-development.md#decision) decision 3 (telemetry), [ADR-0008](../../../adr/general/0008-zero-cost-hosting.md#decision) (cost), [ADR-0003 §10](../../../adr/order-plane/0003-order-plane.md#10-alerts) (alerts)
- **Plan:** none. The owner asked for the move end to end on one branch, one commit per task.

## Why

Application Insights received every trace, but finding one order's journey in its portal was slow and confusing. A local trial with the ops portal showed Sentry giving the same trace, plus the exception and the log lines, on one linked page.

## What changes

- **Both apps send to Sentry**, one project each: `order-plane` and `ops-portal-api`. OpenTelemetry still makes every span; only the destination changes.
- **`ServiceDefaults`** swaps the Azure Monitor exporter for Sentry's OTLP exporter and Sentry's SDK, switched on by `Sentry:Dsn`. Sentry's own calls aren't traced.
- **The Functions host** sends its request spans and logs to the same project, through OTLP settings that Bicep builds from the DSN.
- **Bicep** drops Application Insights, its workspace and the function-failure alert. It takes each DSN as a parameter from a GitHub repository variable: `SENTRY_DSN_ORDER_PLANE` and `SENTRY_DSN_OPS_PORTAL`.
- **Function failures alert through Sentry:** each project's default rule e-mails the owner on a high-priority Issue.

## What's lost

- OpenTelemetry metrics, such as the runtime's. Azure's platform metrics and the free metric alerts stay.
- The exception recorded on a span. The span keeps its error status; the exception arrives as an Issue from the log line.

## Done when

- After the deploy, one order's trace in Sentry shows the webhook, the processor runs and the POS calls, from both the host and the worker.
- The owner confirms, then Application Insights, its workspace and its alert are deleted from Azure. A Bicep deploy is incremental, so removing them from Bicep doesn't delete them.
