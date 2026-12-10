# ADR-0001: Platform and runtime: Azure, Functions on the isolated worker model, Service Bus, Azure SQL

- **Status:** Accepted
- **Date:** 2026-10-30. Revised 2026-11-29: merged with the former ADR-0002 (runtime stack), and the .NET version decided. Revised 2026-12-05: an outdated reason removed from the .NET 11 row, and decision 3 says how the build enforces one .NET version, including in Azure. Revised 2026-12-10: the cold-start trigger links ADR-0008, since V4 was dropped.
- **Deciders:** Project owner

The stack itself, with current versions and tiers, is listed once in the [tech stack](../../architecture/architecture.md#3-tech-stack). This ADR records why it looks that way.

## Context

The order plane needs:
- an HTTP endpoint that answers GrabFood within 10 seconds;
- a durable queue with peek-lock, a maximum delivery count and a dead-letter queue;
- a relational source of truth.

It has to run live for about $0 a month ([ADR-0008](0008-zero-cost-hosting.md)). The project exists to demonstrate Azure Functions, Azure Service Bus and SQL Server on .NET, built by one .NET backend developer.

## Decision

1. **Cloud:** Azure, region Southeast Asia.
2. **Order plane:** Azure Functions on the **.NET isolated worker model**, Functions runtime 4.x. **One Function App** holds the HTTP, Service Bus, Storage-queue and timer triggers.
3. **.NET:** the **current LTS release**, today .NET 10, for every app (the order plane, the mock POS and the ops portal). Moving to the next LTS is a planned upgrade. The build enforces one version: `global.json` picks the SDK, `Directory.Build.props` sets the version once, `Directory.Build.targets` fails any project that sets its own, and the Bicep reads the same setting for the apps in Azure ([M0.1 spec](../../superpowers/general/specs/2026-12-05-m0-1-solution-skeleton-design.md#decisions-the-adrs-leave-open)).
4. **Queue:** Azure Service Bus, with one `orders` queue and its dead-letter queue. A Storage queue carries only sweep requests ([ADR-0003 §5](../order-plane/0003-order-plane.md#5-who-sends-outbox-rows)).
5. **Database:** Azure SQL Database (the SQL Server engine).
6. **Mock POS:** an ASP.NET Core minimal API. The ops portal's stack is decided in [ADR-0014](../ops-portal/0014-ops-portal.md).
7. **Infrastructure and delivery:** Bicep, and GitHub Actions signing in to Azure with OIDC, so no deployment secrets are stored. How the pipeline tests and deploys is in [ADR-0025](0025-ci-cd-and-deployment.md).

## Options considered

### Option A: Azure Functions + Service Bus + Azure SQL (chosen)

| Dimension | Assessment |
|---|---|
| Complexity | Medium: three managed services, all first-class in .NET |
| Cost | About $0 on free tiers. Service Bus Basic costs cents. |
| Scalability | Functions and Service Bus scale far beyond demo needs |
| Team familiarity | High: the developer's own stack |

**Pros:**
- Real broker semantics (lock, delivery count, dead-letter queue).
- Managed identity everywhere.
- Free tiers for compute and SQL.

**Cons:**
- Tied to Azure.
- Functions scale to zero, so the first request after a quiet period has a cold start.

### Option B: Render

Evaluated on 2026-10-30 against Render's own documentation.

| Dimension | Assessment |
|---|---|
| Complexity | High: no managed queue, so a job library on top of Key Value would be needed |
| Cost | About $13–31 a month for a setup that works (background workers have no free tier, about $7) |
| Scalability | Adequate |
| Team familiarity | Low: .NET runs only through Docker |

**Pros:**
- Simple hosting for web apps.

**Cons:**
- No broker semantics. Free Key Value is held in memory only.
- No SQL Server: the free Postgres database expires after 30 days.
- No managed identity.

### Option C: A separate ASP.NET Core API plus a worker for the order path

| Dimension | Assessment |
|---|---|
| Complexity | Medium |
| Cost | Needs always-on hosting. F1 can't run background workers reliably, and a paid tier costs money. |
| Scalability | Good |
| Team familiarity | High |

**Pros:**
- Familiar hosting model.
- No cold start once it's warm.

**Cons:**
- Always-on hosting breaks the $0 budget.

### Other alternatives

| Option | Why not |
|---|---|
| AWS or GCP | Not evaluated, because the project's purpose is the Azure stack |
| The Functions in-process model | Support ended on 10 November 2026, and Flex Consumption doesn't run it |
| .NET 11 | Same end of support as .NET 10 (November 2028), but newly released. .NET 10 has the more mature tooling (Aspire, Testcontainers, App Service images). |
| Separate Function Apps for the webhook and the processor | More resources to deploy and secure, with no benefit at this scale |
| Azure Storage Queues as the main queue | No peek-lock with a maximum delivery count and dead-letter queue in the broker, and messages are limited to 64 KB |
| RabbitMQ or NATS JetStream | Must be self-hosted, which costs money and adds operations work |
| Kafka or Event Hubs | A log for streaming, not a work queue ([ADR-0003 §1](../order-plane/0003-order-plane.md#1-scope-one-queue-one-consumer)) |

## Trade-off analysis

Option A is the only one that gives broker semantics, a SQL Server source of truth and managed identity at about $0. Vendor lock-in is the price, and that's acceptable, because demonstrating this stack is the point. Option C trades the cold start for a monthly bill. Option B costs more and still lacks a real queue.

## Consequences

- **Easier:**
  - Managed identity, Key Vault, Azure Monitor and the free tiers ([ADR-0008](0008-zero-cost-hosting.md)) are all available.
  - Every trigger shares one deployment and one identity.
- **Harder:**
  - Cold starts, because Functions scale to zero ([ADR-0008](0008-zero-cost-hosting.md)).
  - Development needs Functions Core Tools and Docker ([ADR-0009](0009-local-development.md)).
- **Revisit when:** the next .NET LTS ships, or if Flex Consumption's cold starts break Grab's 10-second window in the live demo ([ADR-0008](0008-zero-cost-hosting.md#consequences)).

## Action items

1. [ ] Pin the SDK in `global.json` and the package versions in `Directory.Packages.props` when the solution is created.
2. [ ] Write Bicep for the Function App, Service Bus, Storage, SQL, Key Vault and App Service, and deploy it from GitHub Actions with OIDC.

Sources: [Functions supported languages and .NET versions](https://learn.microsoft.com/azure/azure-functions/supported-languages), [Flex Consumption supported stacks](https://learn.microsoft.com/azure/azure-functions/flex-consumption-plan#supported-language-stack-versions), [isolated worker guide](https://learn.microsoft.com/azure/azure-functions/dotnet-isolated-process-guide#supported-versions).
