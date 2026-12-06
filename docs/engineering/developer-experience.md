# Developer experience

## Principle

Every developer and every test run gets its own disposable copy of the queue and the database. Real Azure is only for the deployed environment. The reasoning is in [ADR-0009](../adr/general/0009-local-development.md).

## Environments

| Environment | Queue | Database | Who can reach it |
|---|---|---|---|
| Laptop | Service Bus emulator (Docker) | SQL Server (Docker) | Only that machine. Thrown away after use. |
| CI (GitHub Actions) | Emulator, started by the tests | SQL Server, started by the tests | Only that CI run |
| Live (Azure) | Service Bus | Azure SQL | Only the deployed apps, using managed identity (tiers: [tech stack](../architecture/architecture.md#3-tech-stack)) |

There's no shared "dev" queue. Laptops hold no credentials for the live queue or database, so local traffic can't reach them. The owner reaches the live admin endpoints (re-run, health check) with an Entra token from `az login` ([ADR-0022 §4](../adr/order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready)).

## Test layers

What each layer covers is decided per app: the order plane in [ADR-0021](../adr/order-plane/0021-order-plane-testing.md), and the ops portal before M3 ([Q10](../open-questions.md)).

| Layer | What it checks | Needs a queue? | Tools |
|---|---|---|---|
| Unit | Payload mapping, failure classification, status transitions | No | xUnit |
| Integration | The data model's rules ([ADR-0021](../adr/order-plane/0021-order-plane-testing.md)); real broker behaviour: lock, retry, dead-letter after N deliveries, replay, a duplicate producing one order | Yes, a throwaway one | Testcontainers: Service Bus emulator + SQL Server |
| Scenario (end to end) | S1–S10 against the running system ([acceptance scenarios](../product/prd.md#8-acceptance-scenarios)) | Yes | Aspire + Grab simulator |
| Component | The ops page's React components | No | A JavaScript test runner, chosen before M3 ([Q10](../open-questions.md)) |

Most logic is plain code with no I/O, so most tests need no containers and run in milliseconds.

## Running locally

Prerequisites:

- The .NET 10 SDK.
- Docker Desktop on the WSL 2 engine. SQL Server needs at least 2 GB of memory ([Learn: SQL Server in Docker](https://learn.microsoft.com/sql/linux/install-upgrade/quickstart-install-docker#prerequisites)). WSL 2 gives Docker half the laptop's memory by default ([Learn: WSL settings](https://learn.microsoft.com/windows/wsl/wsl-config#main-wsl-settings)). Docker Desktop's other engine (`docker-vmm`) gave it less than 2 GB on the owner's laptop.
- Azure Functions Core Tools.
- A trusted .NET development certificate, because the apps serve HTTPS and the scenario test checks their health over it. `dotnet dev-certs https --check --trust` says whether you have one, and `dotnet dev-certs https --trust` creates and trusts it ([Learn: dotnet dev-certs](https://learn.microsoft.com/dotnet/core/tools/dotnet-dev-certs)).
- The Aspire CLI is optional, only for typing `aspire run`. The build doesn't need it installed: it fetches the CLI version that matches the Aspire packages ([aspire.dev: `AspireCliInvocationMode`](https://aspire.dev/get-started/aspire-sdk/)).

Working with Claude Code: the repository switches on the microsoft-docs plugin in `.claude/settings.json` ([CLAUDE.md rule 7](../../CLAUDE.md#rules)), but each clone still has to install it once: `claude plugin install microsoft-docs@claude-plugins-official --scope project`. If Claude Code doesn't know that marketplace yet, run `claude plugin marketplace add anthropics/claude-plugins-official` first.

A single `aspire run` starts SQL Server, the Service Bus emulator with the `orders` queue, Azurite (Storage), the Function App, the mock POS and the ops app. It also opens the Aspire dashboard, which shows logs and traces. The Grab simulator isn't started with them: it sends orders when you run it ([ADR-0021](../adr/order-plane/0021-order-plane-testing.md#stand-ins-for-grab-and-the-pos)).

The emulator keeps its own data in the same SQL Server as the apps, so only one SQL Server runs. The first run downloads about 3 GB of container images. After that, everything starts in about a minute and a half, and the containers use a little over 1 GB of memory, almost all of it SQL Server (measured on the owner's laptop, 2026-12-05).

With Docker Desktop running, from the repository root:

- `aspire run` starts everything and prints the dashboard's address. Without the CLI, `dotnet run --project aspire/AppHost` does the same. Ctrl+C stops it and removes the containers.
- `dotnet test --project aspire/ScenarioTests` runs the scenario test, which starts and stops its own copy.
- `dotnet test --project order-plane/tests/OrderPlane.IntegrationTests` runs the order plane's integration tests against their own SQL Server container (about 40 seconds).

A run that is killed instead of stopped can leave its containers behind. Remove them in Docker Desktop's Containers tab.

### Changing the relay database

The schema is EF Core's model in `order-plane/src/OrderPlane.Functions/Data/` plus its migrations ([ADR-0026 §3](../adr/order-plane/0026-order-plane-code-structure.md#3-schema-changes-ef-core-migrations-applied-by-the-deploy)). [data-model.md](../architecture/data-model.md) explains each choice, so a change updates it too. From the repository root:

1. `dotnet tool restore`, once per clone, installs `dotnet ef` at the version in `dotnet-tools.json`.
2. Change the entity and its table definition in `Data/`.
3. `dotnet ef migrations add <WhatChanged> --project order-plane/src/OrderPlane.Functions --output-dir Data/Migrations` writes the migration, then `dotnet format PosOrderRelay.slnx` makes it pass the build's style rules.
4. `dotnet ef migrations script --project order-plane/src/OrderPlane.Functions` prints the SQL. Read it before committing: it's what runs against the live database.

## Emulator limits

For queues, locks and dead-lettering, the emulator behaves like Service Bus. It has no managed identity (it uses a fixed local connection string), no metrics or alerts, and a maximum message time-to-live of 1 hour. Alerting and identity are checked in the live environment only.

## Continuous integration

On every pull request, CI runs the build and every test in containers on GitHub's Linux runners. A docs-only pull request runs only the link check. On merge to `main`, CI builds and tests `main` again, then deploys only the apps that changed. `main` is protected, so every change arrives through a pull request, and the one required check is `all-checks-passed`. The decisions behind this are in [ADR-0025](../adr/general/0025-ci-cd-and-deployment.md).

The checks are in [`.github/workflows/pull-request.yml`](../../.github/workflows/pull-request.yml). They take about 3 minutes. Almost all of that is the scenario test's job, which installs Core Tools and starts the whole system on a fresh machine. The test itself takes under 2 minutes (two runs on 2026-12-05: the job took 2 min 38 s and 2 min 24 s).
