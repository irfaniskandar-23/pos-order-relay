# POS Order Relay

**Delivery-platform orders into the restaurant POS. None lost, and support can see why.**

![An order moving through POS Order Relay: saved first, then published, delivered once, and retried when the POS is down](docs/images/architecture.svg)

## Proven live

On Azure, the [outage script](docs/engineering/demo.md#the-outage-script) took the POS down in the middle of a rush:

| Orders sent | In the POS, exactly once | Kept out, with a reason | Lost |
|---|---|---|---|
| 22 (27 webhooks, with resends and late edits) | 18 of 18 | 4 | **0** |

## What's inside

- **Order plane** (Azure Functions, Service Bus, Azure SQL): transactional outbox, idempotent delivery, retries with backoff, a circuit breaker per store, alerts ([ADR-0003](docs/adr/order-plane/0003-order-plane.md)).
- **Operations portal** (ASP.NET Core, React): every order, why it failed and the next step, an audited admin re-run, sign-in with roles and masking ([ADR-0014](docs/adr/ops-portal/0014-ops-portal.md)).
- **Tested end to end:** scenario tests run the whole system on Aspire against real SQL Server, and CI/CD deploys it with Bicep.
- **Built with AI, decided by a human:** every decision is recorded, including where the human overruled the AI ([inception log](docs/process/inception-log.md)).
- **Next, Phase 2:** an AI support assistant that answers "what happened to order X?" from live data ([PRD](docs/product/prd.md#10-release-plan)).

## Run it

```
aspire run
```

Needs .NET 10, Docker Desktop and Azure Functions Core Tools ([developer guide](docs/engineering/developer-experience.md#running-locally)).

[Documentation map](docs/README.md) · [Architecture](docs/architecture/architecture.md) · [Decisions](docs/adr/README.md)

GrabFood is simulated from its public Partner API documentation (v1.1.3), and the POS is a mock. This project isn't affiliated with Grab.
