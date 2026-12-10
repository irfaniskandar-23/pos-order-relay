# POS Order Relay

Get delivery-platform orders into a restaurant POS reliably, and give support a clear view of every order. Built on Azure Functions, Azure Service Bus, Azure SQL and an ASP.NET Core + React ops portal.

> **Status: M2 done, M3 next.** M0 set up the local run and CI/CD. M1 built the orders flow: the token endpoint, the webhook, the outbox, the processor, the Grab adapter and the mock POS, proven end to end by scenarios S1, S3 and S4 in CI. M2 added recovery: retries, the circuit breaker, the sweep, alerts and the daily check, proven by S2, S5 and S7's check. M3 builds the ops portal ([release plan](docs/product/prd.md#10-release-plan)).

## The problem in one paragraph

Restaurants take orders from delivery platforms such as GrabFood. The platform sends each order to a webhook and expects a reply within seconds, while creating the order in the POS is slower and sometimes fails. A queue between the two is the standard fix. On its own, though, it still lets orders get lost, duplicated or stuck without anyone noticing. Support then can't see why, merchants reconcile by hand, and every question lands on one engineer. The full problem is in the [PRD](docs/product/prd.md#2-problem-statement).

## What Phase 1 builds

1. **The order plane:** a fault-tolerant message-queue integration on .NET. It has a transactional outbox, idempotent processing, a per-store circuit breaker, failure classification, alerting and tracing ([ADR-0003](docs/adr/order-plane/0003-order-plane.md)).
2. **The ops portal:** one page where support sees every order, why it failed and what to do next. An engineer can re-run failed orders there, with one confirmed and audited action ([ADR-0014](docs/adr/ops-portal/0014-ops-portal.md)).

An AI support assistant comes in Phase 2.

The project also demonstrates an **AI-driven development lifecycle**: AI proposes, and a human decides and reads every line. The decisions are recorded, including those where the human overruled the AI ([inception log](docs/process/inception-log.md)).

## Documentation

Start with the [documentation map](docs/README.md). The [architecture](docs/architecture/architecture.md) has a big-picture diagram for each product.

## Disclaimer

GrabFood is simulated from its public Partner API documentation (v1.1.3). This project isn't affiliated with Grab, and the POS is a mock.
