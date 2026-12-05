# M0.2 Local run with Aspire: design

- **Group:** general
- **Builds on:** [ADR-0009](../../../adr/general/0009-local-development.md) (a throwaway copy of everything, run by Aspire), [ADR-0024](../../../adr/general/0024-monorepo-layout.md) (`aspire/`, `shared/ServiceDefaults`), [ADR-0021](../../../adr/order-plane/0021-order-plane-testing.md) (scenario tests), the [M0.1 skeleton](2026-12-05-m0-1-solution-skeleton-design.md)
- **Plan:** [M0.2 local run](../plans/2026-12-05-m0-2-local-run.md)

## Why

M0 is done when [P6](../../../product/prd.md#p6) is solved: local traffic can't leak into real queues ([PRD §10](../../../product/prd.md#10-release-plan)). M0.2 solves it on the laptop. One command starts a private copy of the whole system: the queue, the database, storage and the three apps. A test proves it works.

## Goals

- `aspire run` starts SQL Server, the Service Bus emulator with the `orders` queue, Azurite, the Function App, the ops portal and the mock POS, and opens the dashboard ([ADR-0009 action item 1](../../../adr/general/0009-local-development.md#action-items)).
- One scenario test starts the same system, waits until every part is up, and sends a message through the `orders` queue and gets it back.
- Nothing extra to install beyond [the prerequisites](../../../engineering/developer-experience.md#running-locally).

## Not in M0.2

| Item | Where it goes | Why |
|---|---|---|
| Running the scenario test in CI | M0.3 | The CI workflow arrives there, and [V5](../../../open-questions.md) measures it on GitHub's runners |
| Connections from the apps to the queue, the database and storage | M1, with the first code that uses each | Nothing reads them yet |
| The Function App's health check | With `/health/ready` ([ADR-0022 §4](../../../adr/order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready)) | It has no endpoints yet |
| The Grab simulator under Aspire | Never | It sends orders only when asked ([ADR-0021](../../../adr/order-plane/0021-order-plane-testing.md#stand-ins-for-grab-and-the-pos)) |
| Tables | M1 | The databases are created empty |

## Approaches

The owner picked one option in each of three choices.

| Choice | Options | Picked | Why |
|---|---|---|---|
| What the first test proves | **A.** The system starts. **B.** It starts, and a message goes through the `orders` queue. | B | Starting proves the wiring. The message proves the emulator really works, which is what P6 needs. |
| SQL Server for the emulator | **A.** The emulator keeps its data in the apps' SQL Server. **B.** Aspire's default: the emulator gets its own SQL Server. | A | Each SQL Server container takes about 1 GB of memory. One is enough. |
| Matching the Aspire CLI to the Aspire packages | **A.** The build fetches the matching CLI itself (`DnxPinned`). **B.** A tool manifest in the repository (`.config/dotnet-tools.json`) and `dotnet tool restore`. | A | Nothing to install, on laptops or in CI, and the CLI's version follows the packages' version, so it has no second home. |

## Decisions the ADRs leave open

Exact package versions are not decided here. They are the latest stable releases when the plan runs, and they live only in `Directory.Packages.props`.

| Decision | Choice | Why | Source |
|---|---|---|---|
| The AppHost project | `aspire/AppHost` uses the plain `Microsoft.NET.Sdk` with the `Aspire.Hosting.AppHost` and `Aspire.Hosting.Dotnet` packages, plus one hosting package per resource type | Aspire 17 made the `Aspire.AppHost.Sdk` project SDK obsolete (warning ASPIRE012, an error under `TreatWarningsAsErrors`) | [aspire.dev: Aspire SDK](https://aspire.dev/get-started/aspire-sdk/), a trial build, 2026-12-05 |
| The Aspire CLI | `AspireCliInvocationMode` is `DnxPinned` in the AppHost project | Aspire 17 needs the CLI to build an AppHost, because the CLI brings the dashboard (error ASPIRE013 without it). `DnxPinned` fetches the version paired with `Aspire.Hosting.AppHost`. A trial build with no CLI on the `PATH` passed. | [aspire.dev: Aspire SDK](https://aspire.dev/get-started/aspire-sdk/), a trial build, 2026-12-05 |
| Finding the AppHost | `aspire.config.json` at the root points to `aspire/AppHost/AppHost.csproj` | `aspire run` from the root finds it. The Aspire starter template writes the same file. | The `aspire-starter` template, 17.0 |
| How the AppHost names the apps | By project path, `AddAzureFunctionsProject(name, path)` and `AddDotnetProject(name, path)`, with no `ProjectReference` from the AppHost | Aspire 17's `AddDotnetProject` has only the path form, so one form serves all three. Aspire builds each app when it starts it: in a trial, a compile error in the mock POS stopped it from starting, so a run never uses an old build. | [Learn: Functions with Aspire](https://learn.microsoft.com/azure/azure-functions/aspire-integration#apphost-project), a trial run, 2026-12-05 |
| Resource names | `sql-server` (databases `relay` and `ops`), `service-bus` (queue `orders`), `order-plane`, `ops-portal`, `mock-pos` | Plain words that match the docs' names, shown in the dashboard. The database names are already decided. | [data-model.md](../../../architecture/data-model.md#databases) |
| Storage | No storage resource of our own: the Function App's default host storage is an Azurite container | `AddAzureFunctionsProject` creates it. Learn advises against a second storage emulator. | [Learn: Functions host storage](https://learn.microsoft.com/azure/azure-functions/aspire-integration#azure-functions-host-storage) |
| Function App settings | No `local.settings.json` | The AppHost supplies the settings the Functions host needs. The trial run started without one. | [Learn: Functions with Aspire](https://learn.microsoft.com/azure/azure-functions/aspire-integration#azure-functions-project), a trial run, 2026-12-05 |
| `shared/ServiceDefaults` | `Extensions.cs` copied from the Aspire 17 starter template (`aspire new aspire-starter`), except `AddStandardResilienceHandler()`; no `dotnet new` template for it alone is installed | Telemetry and health checks, set up once ([ADR-0024](../../../adr/general/0024-monorepo-layout.md#3-code-two-projects-need-goes-into-a-small-project-of-its-own)). The template's code is what Aspire's docs describe. Its default resilience handler would give every HTTP client retries and a circuit breaker, which the POS client must not have ([ADR-0003 §7](../../../adr/order-plane/0003-order-plane.md#7-classifying-results-did-the-pos-answer)). A client that needs them adds them itself. | [aspire.dev: service defaults](https://aspire.dev/get-started/csharp-service-defaults/), [Learn: HTTP resilience](https://learn.microsoft.com/dotnet/core/resilience/http-resilience) |
| Who uses ServiceDefaults | The Function App, the ops portal and the mock POS call `AddServiceDefaults()`. The two web apps also map the health endpoints, and the AppHost checks `/health`. | These are the apps Aspire starts. The Function App stays on `FunctionsApplication.CreateBuilder` and gets no HTTP setup until its first endpoint. | [Learn: Functions with Aspire](https://learn.microsoft.com/azure/azure-functions/aspire-integration#azure-functions-project) |
| Health endpoints outside Development | Not mapped (the template's default) | The live health check is `/health/ready`, behind Entra ([ADR-0022 §4](../../../adr/order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready)) | — |
| The scenario test project | `aspire/ScenarioTests`, xUnit v3 on the Microsoft Testing Platform, with `Aspire.Hosting.Testing` and `Azure.Messaging.ServiceBus` | ADR-0024 puts S1–S10 there. `global.json` selects the test runner ([M0.1 note](2026-12-05-m0-1-solution-skeleton-design.md#notes-for-later-steps)). | [Learn: choose a test runner](https://learn.microsoft.com/dotnet/core/tools/dotnet-test#choose-a-test-runner) |
| The first test | Waits until the web apps' health checks pass, the queue is healthy and the Function App is running, then sends "hello" to `orders` and receives it | The owner's choice B. The Function App has no health check yet, so "running" is the most it can show. | Trial runs, 2026-12-05: 83 to 99 seconds, including a Function App with no functions |
| A time limit on the test | 10 minutes | A first run downloads about 3 GB of images. Without a limit, a stuck container would hang CI. | — |
| Solution and reference check | The three new projects join `PosOrderRelay.slnx` under `/aspire/` and `/shared/`. The reference check needs no change. | ADR-0024 §4 already has rules for `aspire/` and `shared/` | [ADR-0024 §4](../../../adr/general/0024-monorepo-layout.md#4-a-reference-check-in-ci) |
| Docs in the code PR | [developer-experience.md](../../../engineering/developer-experience.md#running-locally) replaces "Exact commands will be added once the solution exists" with the commands to start the system and run the test. ADR-0009's action item 1 is ticked. `CLAUDE.md`'s Git section names the scenario test command next to the build and reference check commands. | The commands exist only once the code does. Until CI runs the test (M0.3), it's run before pushing. | — |

## Notes for later steps

- **M0.3, CI:** the scenario test needs a Linux runner. GitHub's Windows and macOS runners can't run Linux containers ([aspire.dev: testing in CI](https://aspire.dev/testing/testing-in-ci/)). `DnxPinned` has been tried only on a laptop that already had the CLI's dashboard files unpacked, so the first CI run is the real test of "nothing to install". Each run downloads about 3 GB of images. [V5](../../../open-questions.md) measures the time.
- **M1, the first trigger:** a trigger reads its connection by name. The AppHost passes it with `WithReference(resource, "name")` for Storage and Service Bus, or `WithEnvironment` for others ([Learn: trigger and binding connections](https://learn.microsoft.com/azure/azure-functions/aspire-integration#trigger-and-binding-connections)).
- **M1, the POS client:** ServiceDefaults gives HTTP clients no retries and no time limits, so `HttpClient`'s default of 100 seconds applies. The POS client sets its own per-call timeout ([ADR-0003 §7](../../../adr/order-plane/0003-order-plane.md#7-classifying-results-did-the-pos-answer)).

## Left to the builder

- The exact package versions: the latest stable releases when the plan runs.
- The AppHost's `launchSettings.json` and `appsettings.json`: as the starter template writes them.
