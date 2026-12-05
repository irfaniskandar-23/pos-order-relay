# M0.1 Solution skeleton: design

- **Group:** general
- **Builds on:** [ADR-0001](../../../adr/general/0001-platform-and-runtime.md) (.NET 10, Functions on the isolated worker), [ADR-0024](../../../adr/general/0024-monorepo-layout.md) (folders and reference rules), [ADR-0025 §1](../../../adr/general/0025-ci-cd-and-deployment.md#1-what-every-pull-request-checks) (what every pull request checks)
- **Plan:** [M0.1 solution skeleton](../plans/2026-12-04-m0-1-solution-skeleton.md)

## Why

M0 lays a foundation that is empty but real ([PRD §10](../../../product/prd.md#10-release-plan)). M0.1 is its first step: one solution that every later step builds on, with ADR-0024's reference rules enforced before there is any code to break them.

## Goals

- `dotnet build` on the root solution is green, with every app from ADR-0024 as an empty project.
- A script fails when a project references one that [ADR-0024 §4](../../../adr/general/0024-monorepo-layout.md#4-a-reference-check-in-ci) doesn't allow.
- The SDK, the .NET version, the shared build settings and the package versions each have one home.
- The build fails when a project sets its own .NET version.

## Not in M0.1

| Item | Where it goes | Why |
|---|---|---|
| Test projects | Each arrives with its first test: M0.2 for the scenario tests, M1 for the order plane, after [Q10](../../../open-questions.md) for the portal | An empty test project fails `dotnet test` (see the decisions) |
| `shared/ServiceDefaults`, `aspire/` | M0.2 | Aspire's pieces; nothing calls them until the local run |
| The React page (`ops-portal/src/web`) | Later | Not needed for an empty deploy |
| The CI workflow | M0.3 | It runs the commands M0.1 adds |

## Decisions the ADRs leave open

Exact package versions are not decided here. They are the latest stable releases when the plan runs, and they live only in `Directory.Packages.props` and `global.json`.

| Decision | Choice | Why | Source |
|---|---|---|---|
| SDK | `global.json` selects .NET 10, any later feature band or patch, never 11 (`rollForward: latestFeature`) | The laptop and GitHub's runners build with the same SDK | [Learn: global.json](https://learn.microsoft.com/dotnet/core/tools/global-json) |
| Shared settings | `Directory.Build.props` sets the .NET version once (`DotNetVersion`, `net10.0`), plus nullable, implicit usings and `TreatWarningsAsErrors`, for every project | Written once. Warnings fail the build while there are none (the owner's call). It covers compiler warnings; build-tool warnings such as AZFW0108 still only warn. | A trial build, 2026-12-04 |
| One .NET version | `Directory.Build.targets` fails the build when a `.csproj` sets its own `TargetFramework` or `TargetFrameworks` | `Directory.Build.props` is read before the `.csproj`, so a project could quietly override it. `global.json` already stops a newer version (error NETSDK1045), but an older one such as `net8.0` builds without a word. The Function App's generated inner project inherits the version and passes. | [Learn: customize the build by folder](https://learn.microsoft.com/visualstudio/msbuild/customize-by-directory#directorybuildprops-and-directorybuildtargets), a trial build, 2026-12-05 |
| Package versions | Central package management: package versions only in `Directory.Packages.props`; the Functions project SDK's version only in `global.json` | One home per version, so projects can't drift apart | [Learn: central package management](https://learn.microsoft.com/nuget/consume-packages/central-package-management) |
| Solution | One `PosOrderRelay.slnx` at the root, with solution folders named after the top-level folders, plus a "Solution Items" folder showing the root build files | ADR-0024 asks for one root solution. `.slnx` is what the .NET 10 SDK creates, and Visual Studio 2026 opens it. Without "Solution Items", Solution Explorer hides the files that set every project's versions and settings (the owner's call). | A trial build, 2026-12-04; [Learn: solution folders and files](https://learn.microsoft.com/visualstudio/extensibility/internals/solution-dot-slnx-file#solution-folders-and-files) |
| Function App | The `Azure.Functions.Sdk` project SDK, an explicit `Microsoft.Azure.Functions.Worker` reference, and `FunctionsApplication.CreateBuilder` in `Program.cs` | Current guidance: the project SDK replaces the old `Microsoft.Azure.Functions.Worker.Sdk` package, and Aspire (M0.2) needs the `CreateBuilder` form | [Learn: project and package references](https://learn.microsoft.com/azure/azure-functions/dotnet-isolated-process-guide#project-and-package-references), [Learn: Functions with Aspire](https://learn.microsoft.com/azure/azure-functions/aspire-integration#solution-structure) |
| Restoring the solution | `Directory.Solution.targets` holds Microsoft's fix for warning AZFW0108, copied as-is | Restoring a solution skips the Function App's own after-restore step, which prepares the Functions extensions, so every clean build warned. Microsoft advises fixing it, not hiding it. | [Learn: AZFW0108](https://learn.microsoft.com/azure/azure-functions/errors-diagnostics/msbuild-sdk-rules/azfw0108), a build, 2026-12-05 |
| `local.settings.json` | Ignored by git | It can hold secrets | [Learn: develop Functions in Visual Studio](https://learn.microsoft.com/azure/azure-functions/functions-develop-vs#create-an-azure-functions-project) |
| Portal API and mock POS | The ASP.NET Core Empty template (`web`) | The Web API template's sample code and setup would decide [Q11](../../../open-questions.md) early. ADR-0024 calls the mock POS a minimal API. | — |
| Reference check | Python, standard library only, in `.github/scripts/` next to the link check, tested with `unittest` | The same kind of job as the link check, and it runs on GitHub's runners with nothing to install | — |
| A folder with no rule | Fails the check | A new folder can't slip past ADR-0024 §4 | [ADR-0024 §4](../../../adr/general/0024-monorepo-layout.md#4-a-reference-check-in-ci) |
| Empty test projects | None | One fails `dotnet test` with exit code 8, "zero tests ran" | [Learn: test platform exit codes](https://learn.microsoft.com/dotnet/core/testing/microsoft-testing-platform-troubleshooting#exit-codes), a trial build |

## Notes for later steps

- **M0.2, the first test project:** xUnit v3 runs only on the Microsoft Testing Platform under the .NET 10 SDK. `global.json` needs `"test": { "runner": "Microsoft.Testing.Platform" }`, and the `xunit.v3` package alone is enough ([Learn: choose a test runner](https://learn.microsoft.com/dotnet/core/tools/dotnet-test#choose-a-test-runner); a trial build).
- **M0.3, CI:** restoring and building the solution is enough, because `Directory.Solution.targets` prepares the Functions extensions. Install the SDK that `global.json` names, not a version written in the workflow.
- **M0.4, Bicep:** the runtime version Bicep gives the Function App and the App Service apps must be the same .NET version. The build check can't see Bicep.

## Left to the builder

- The exact package versions: the latest stable releases when the plan runs.
- The wording of the check's messages, beyond what the plan's tests pin down.
