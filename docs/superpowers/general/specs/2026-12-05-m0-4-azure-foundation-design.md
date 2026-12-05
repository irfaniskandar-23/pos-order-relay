# M0.4 Azure foundation: design

- **Group:** general
- **Builds on:** [ADR-0008](../../../adr/general/0008-zero-cost-hosting.md) (free tiers), [ADR-0025](../../../adr/general/0025-ci-cd-and-deployment.md) (§1 checks, §5 preview, §6 robot identities), [architecture §6](../../../architecture/architecture.md#6-deployment)
- **Plan:** none. The owner handed this step to the AI to carry out end to end, so the work is one pull request, and this page records what it built and the calls it made.

## Why

M0 ends with empty apps deployed from `main` ([PRD §10](../../../product/prd.md#10-release-plan)). M0.5 writes the deploy workflow. Before that, Azure needs somewhere to deploy to, robot identities to deploy with, a Bicep file that says what exists, and a spending alert.

## What it builds

- **The resource group `pos-order-relay`** in Southeast Asia, and **a $1 monthly budget alert scoped to it**. The subscription's other budget belongs to another project and stays as it is.
- **[`infra/bootstrap.ps1`](../../../../infra/bootstrap.ps1)**, everything Bicep can't create for itself ([ADR-0025 §6](../../../adr/general/0025-ci-cd-and-deployment.md#6-signing-in-to-azure-two-robot-identities-no-secrets)). It can be run again safely.
- **[`infra/main.bicep`](../../../../infra/main.bicep)**, only what the empty apps need: a storage account, the order plane on Flex Consumption, and the ops portal and mock POS on one F1 plan.
- **`infra/Infra.csproj`**, which compiles the Bicep inside `dotnet build`, so the laptop catches a template error before CI does.
- **An `infra-preview` job** in the pull-request workflow: Bicep's what-if, run as the read-only previewer, for pull requests that change `infra/` ([ADR-0025 §5](../../../adr/general/0025-ci-cd-and-deployment.md#5-bicep-runs-only-when-infra-changes-and-is-previewed-on-the-pull-request)).

## Not in M0.4

| What | When |
|---|---|
| Deploying the Bicep and the apps | M0.5, by the deploy workflow, after [Q13](../../../open-questions.md) |
| The databases, the Service Bus queue, Key Vault, and the databases' free-amount alerts ([ADR-0008 action items](../../../adr/general/0008-zero-cost-hosting.md#action-items)) | M1, with the code that uses them |
| Application Insights and Log Analytics | With the code that sends them telemetry. `ServiceDefaults` sends none to Azure yet. |
| The admin API's Entra setup in the bootstrap script ([ADR-0022 action item 3](../../../adr/order-plane/0022-order-plane-security.md#action-items)) | M4, with the admin API |

## Calls the AI made, open to challenge

1. **Q4, decided: this project's own F1 plan.** F1's CPU and memory limits are per plan, so sharing another project's plan shares its limits, and Azure allows 10 free plans per region. Recorded in [ADR-0008](../../../adr/general/0008-zero-cost-hosting.md#decision).
2. **The budget lives in the bootstrap script, not in Bicep.** It must exist before any resource. Also, Azure accepts a start date only in the current month or later, so a Bicep file that runs again every few weeks would keep having to change it. The script creates it once and leaves it alone afterwards. Alerts go to the signed-in Azure account, so no e-mail address is stored in this public repository.
3. **The Bicep is checked by the build**, using Microsoft's [Bicep MSBuild packages](https://learn.microsoft.com/azure/azure-resource-manager/bicep/msbuild-bicep-file). This follows the rule that anything the laptop can check, it checks. `TreatWarningsAsErrors` covers only the C# compiler, so `Infra.csproj` sets `MSBuildTreatWarningsAsErrors` to make linter warnings fail too. A spike showed a linter warning passing without it.
4. **The Bicep reads the .NET version from `Directory.Build.props`**, its one home ([ADR-0001](../../../adr/general/0001-platform-and-runtime.md#decision) decision 3). What-if showed `10.0` reaching the Function App's runtime setting.
5. **The robot identities are user-assigned managed identities in the resource group**, the option Microsoft lists alongside app registrations. The deployer gets Contributor, plus Role Based Access Control Administrator limited by a condition from [Microsoft's examples](https://learn.microsoft.com/azure/role-based-access-control/delegate-role-assignments-examples): never the three roles that grant roles, and only to service principals. The previewer gets Reader plus a custom role with the one permission what-if needs: the first CI run showed that Reader alone can't preview, which ADR-0025 §5 had wrongly said it could.
6. **The trust uses GitHub's immutable subject**, `repo:<owner>@<id>/<repo>@<id>:…`. GitHub gives it to every repository created after 15 July 2026, this one included ([Microsoft Entra guide](https://learn.microsoft.com/entra/workload-id/workload-identities-github-immutable-subjects)). The script reads the prefix from GitHub instead of building it.
7. **The sign-in IDs are GitHub secrets, not variables.** They aren't passwords, but Microsoft's steps store them as secrets, and GitHub then hides them in the public logs, where what-if prints resource IDs.
8. **The order plane scales out to at most 10 instances.** Azure's default is 100. A low cap limits what a flood of requests could cost ([ADR-0008](../../../adr/general/0008-zero-cost-hosting.md)). Instance memory stays at Microsoft's default, 2,048 MB, until [V4](../../../open-questions.md) decides.
9. **Basic authentication is off on all three apps**, so no publish profile can deploy them ([ADR-0025 §6](../../../adr/general/0025-ci-cd-and-deployment.md#6-signing-in-to-azure-two-robot-identities-no-secrets)).
