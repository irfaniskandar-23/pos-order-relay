# M0.5 Deploy from main: design

- **Group:** general
- **Builds on:** [ADR-0025](../../../adr/general/0025-ci-cd-and-deployment.md) (§3 test `main` again, §4 deploy what changed, §7 the alive check, §8 versions), [M0.4](2026-12-05-m0-4-azure-foundation-design.md) (the resource group, the Bicep and the deployer)
- **Plan:** none. Like M0.4, the owner handed this step to the AI end to end, so the work is one pull request, and this page records what it built and the calls it made.

## Why

M0 ends with the empty apps deployed from `main` ([PRD §10](../../../product/prd.md#10-release-plan)). M0.4 made somewhere to deploy to and an identity to deploy with. This step adds the workflow that deploys, and the `/alive` answer it checks.

## What it builds

- **[`deploy.yml`](../../../../.github/workflows/deploy.yml)**, run on every push to `main` and by the "deploy everything" button. It has three jobs:
  - `what-changed` applies the map in [ADR-0025 §4](../../../adr/general/0025-ci-cd-and-deployment.md#4-deploy-only-what-changed);
  - `build-and-test` runs the pull request's build, checks and scenario test again on `main`, then publishes the three apps;
  - `deploy` runs Bicep, then the mock POS, the order plane and the portal, each followed by its alive check.
- **[`what_changed.py`](../../../../.github/scripts/what_changed.py)**, the map as a tested script, as agreed in M0.3. Both workflows use it, so they can't disagree about what a change touches. Its tests caught a gap: a `.md` file inside an app's folder would have deployed that app.
- **[`check_alive.sh`](../../../../.github/scripts/check_alive.sh)**, which waits until an app's `/alive` answers with the commit just deployed.
- **`/alive` in every environment**, answering `{"status":"Healthy","version":"1.0.0+<commit>"}`:
  - the web apps get it from [`ServiceDefaults`](../../../../shared/ServiceDefaults/Extensions.cs);
  - the order plane answers it with [a function of its own](../../../../order-plane/src/OrderPlane.Functions/Alive.cs);
  - `/health` stays development-only.
- **The scenario test checks each app's `/alive`**: every app must answer with the same build as the test.
- **[`prepare-scenario-tests`](../../../../.github/actions/prepare-scenario-tests/action.yml)**, the runner set-up both workflows use, so the two copies can't drift apart.

## Not in M0.5

| What | When |
|---|---|
| `/health/ready`, which wakes the database | With the database, [ADR-0022 §4](../../../adr/order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready) |
| The portal header showing the version | M3, [PRD OPS-1](../../../product/prd.md#72-ops-portal-page) |
| Git tags, GitHub Releases, release notes | P2, [PRD §10](../../../product/prd.md#future-considerations-p2) |

## Calls the AI made, open to challenge

1. **Q13, decided at its smallest: the commit identifies each build.** The .NET SDK already adds it to every app's version, so nothing is built for it. Recorded in [ADR-0025 §8](../../../adr/general/0025-ci-cd-and-deployment.md#8-each-build-is-identified-by-its-commit).
2. **The order plane uses ASP.NET Core integration for HTTP**, the model Microsoft's guide recommends. It keeps the other, built-in model only for older apps ([Microsoft Learn](https://learn.microsoft.com/azure/azure-functions/dotnet-isolated-process-guide#http-trigger)). M1's webhook uses the same.
3. **The order plane drops Functions' `/api` route prefix**, so `/alive` has the same path on all three apps, as ADR-0025 §7 says. M1's webhook routes start at the root too. The host keeps `/admin` and `/runtime` for itself, so no route may start with either ([Microsoft Learn](https://learn.microsoft.com/azure/azure-functions/functions-bindings-http-webhook-trigger#customize-the-http-endpoint)).
4. **One Release build is tested, then published with `--no-build`**, so the files deployed are the ones the tests ran ([ADR-0025 §3](../../../adr/general/0025-ci-cd-and-deployment.md#3-one-environment-the-live-demo)). On the laptop, the scenario test passed on the Release build in 1½ minutes.
5. **The build files at the root deploy everything, as `infra/` does.** The ADR's map didn't mention them, yet `Directory.Build.props` holds the .NET version the Bicep reads. The row was added to [ADR-0025 §4](../../../adr/general/0025-ci-cd-and-deployment.md#4-deploy-only-what-changed) first.
6. **Changes are counted since the last deploy that succeeded.** GitHub keeps only the newest run waiting behind a deploy, and a failed deploy would otherwise leave its change behind until someone pressed the button.
7. **The alive check waits for the new commit, for up to 5 minutes.** A free F1 app restarts after a deploy, and until it does, the old build may still answer.
8. **The artifact keeps hidden files.** `upload-artifact` leaves them out by default, and the Functions host needs the order plane's `.azurefunctions` folder.
9. **No GitHub environment on the deploy job.** The deployer's trust names the `main` branch ([M0.4](2026-12-05-m0-4-azure-foundation-design.md), call 6), and an environment would change what GitHub's proof says, so Azure would refuse it.
