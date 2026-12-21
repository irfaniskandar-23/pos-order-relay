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

What each layer covers is decided per app: the order plane in [ADR-0021](../adr/order-plane/0021-order-plane-testing.md), and the ops portal in [ADR-0027 §7](../adr/ops-portal/0027-ops-portal-code-structure.md#7-tests).

| Layer | What it checks | Needs a queue? | Tools |
|---|---|---|---|
| Unit | Payload mapping, failure classification, status transitions | No | xUnit |
| API (ops portal) | The portal's API run in memory: errors, and from the next step sign-in and roles | No | xUnit + `WebApplicationFactory` |
| Integration | Real broker behaviour: lock, retry, dead-letter after N deliveries, replay, a duplicate producing one order | Yes, a throwaway one | Testcontainers: Service Bus emulator + SQL Server |
| Scenario (end to end) | S1–S10 against the running system ([acceptance scenarios](../product/prd.md#8-acceptance-scenarios)) | Yes | Aspire + Grab simulator |
| Component | The ops page's React components | No | A JavaScript test runner, chosen when the React app is created ([Q10](../open-questions.md)) |

Most logic is plain code with no I/O, so most tests need no containers and run in milliseconds.

## Running locally

Prerequisites:

- The .NET 10 SDK.
- Docker Desktop on the WSL 2 engine. SQL Server needs at least 2 GB of memory ([Learn: SQL Server in Docker](https://learn.microsoft.com/sql/linux/install-upgrade/quickstart-install-docker#prerequisites)). WSL 2 gives Docker half the laptop's memory by default ([Learn: WSL settings](https://learn.microsoft.com/windows/wsl/wsl-config#main-wsl-settings)). Docker Desktop's other engine (`docker-vmm`) gave it less than 2 GB on the owner's laptop.
- Azure Functions Core Tools.
- A trusted .NET development certificate, because the apps serve HTTPS and the scenario test checks their health over it. `dotnet dev-certs https --check --trust` says whether you have one, and `dotnet dev-certs https --trust` creates and trusts it ([Learn: dotnet dev-certs](https://learn.microsoft.com/dotnet/core/tools/dotnet-dev-certs)).
- The Aspire CLI is optional, only for typing `aspire run`. The build doesn't need it installed: it fetches the CLI version that matches the Aspire packages ([aspire.dev: `AspireCliInvocationMode`](https://aspire.dev/get-started/aspire-sdk/)).

Working with Claude Code: the repository switches on the microsoft-docs plugin in `.claude/settings.json` ([CLAUDE.md rule 7](../../CLAUDE.md#rules)), but each clone still has to install it once: `claude plugin install microsoft-docs@claude-plugins-official --scope project`. If Claude Code doesn't know that marketplace yet, run `claude plugin marketplace add anthropics/claude-plugins-official` first.

A single `aspire run` starts SQL Server, the Service Bus emulator with the `orders` queue, Azurite (Storage), the Function App, the mock POS and the ops app. It also opens the Aspire dashboard, which shows logs and traces. The Grab simulator isn't started with them: it sends orders when you run it ([ADR-0021](../adr/order-plane/0021-order-plane-testing.md#stand-ins-for-grab-and-the-pos)), usually through `simulators/demo.ps1` ([running the demo](demo.md#running-the-demo)).

The emulator keeps its own data in the same SQL Server as the apps, so only one SQL Server runs. The first run downloads about 3 GB of container images. After that, everything starts in about a minute and a half, and the containers use a little over 1 GB of memory, almost all of it SQL Server (measured on the owner's laptop, 2026-12-05).

With Docker Desktop running, from the repository root:

- `aspire run` starts everything and prints the dashboard's address. Without the CLI, `dotnet run --project aspire/AppHost` does the same. Ctrl+C stops it and removes the containers.
- `dotnet test --project aspire/ScenarioTests` runs the scenario test, which starts and stops its own copy.
- The order plane always listens on `http://localhost:7071`, set by `commandLineArgs` in its `Properties/launchSettings.json`, so Postman keeps one address between runs.

A run that is killed instead of stopped can leave its containers behind. Remove them in Docker Desktop's Containers tab.

### Signing in to the ops portal on a laptop

App Service's sign-in exists only in Azure, so on a laptop a pretend person signs in ([ADR-0023 §1](../adr/ops-portal/0023-ops-portal-security.md#1-people--ops-portal-sign-in-bff-and-csrf)). Set `DevSignIn:UserId` in `ops-portal/src/OpsPortal.Api/appsettings.Development.json`, save, and refresh. No restart is needed.

| `DevSignIn:UserId` | You are |
|---|---|
| `dev-admin` (in `Access:AdminUserIds`) | Admin |
| Any other value, such as `dev-reviewer` | Reviewer |
| Empty | Signed out: `/api` answers `401` |

`GET /api/me` shows who you are.

### Connecting Gemini to the local demo

The Assistant is disabled by default. Use a Gemini project configured for the free tier and run the portal with the synthetic demo data. [`appsettings.Development.json`](../../ops-portal/src/OpsPortal.Api/appsettings.Development.json) sets the default model to `gemini-3.5-flash-lite`. The first command prompts for the demo key and saves it in [ASP.NET Core user secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets). Replace the remaining placeholders with positive daily limits.

```powershell
$portalProject = 'ops-portal/src/OpsPortal.Api'
@{ 'Gemini:ApiKey' = (Read-Host 'Demo Gemini API key' -MaskInput) } | ConvertTo-Json -Compress | dotnet user-secrets set --project $portalProject
dotnet user-secrets set 'Gemini:ReviewerDailyLimit' '<reviewer-limit>' --project $portalProject
dotnet user-secrets set 'Gemini:AdminDailyLimit' '<admin-limit>' --project $portalProject
dotnet user-secrets set 'Gemini:DemoEnabled' 'true' --project $portalProject
```

### Connecting Gemini to the Azure demo

1. On the owner's laptop, sign in with `az login` and run `./infra/secrets.ps1 -Action GeminiKey`. Paste the free-tier Gemini API key at the masked prompt. The script stores it as `OpsPortal--GeminiApiKey` in the existing Key Vault.
2. Set the GitHub Actions repository variable `OPS_PORTAL_GEMINI_ENABLED` to `true` before the Bicep preview and deploy. The [template](../../infra/main.bicep) sets the model and the [approved daily allowances](../adr/ops-portal/0029-assistant-ai-provider.md#2-the-free-quota-is-the-cost-cap). App Service resolves the key from Key Vault with the portal's managed identity. [Microsoft Learn](https://learn.microsoft.com/azure/app-service/app-service-key-vault-references)
3. Merge the infrastructure PR through the normal [deploy workflow](../adr/general/0025-ci-cd-and-deployment.md#4-deploy-only-what-changed). After deployment, sign in to the portal, ask one demo question and reopen its saved chat. For a later change to the variable alone, run the Deploy workflow manually to apply it.

Restart the local stack and open **Assistant** in the portal. Use **Store setup** to check that a reply links to the relevant guide section. Use **Error catalog** to check an exact reason code. The public GrabFood documentation lookup remains behind [V10](../open-questions.md#to-verify-during-the-build).

### The order plane on its own

To step through the order plane in a debugger without Docker, run it alone. It reads its settings from `order-plane/src/OrderPlane.Functions/local.settings.json`, which git ignores, so create it once:

```json
{
  "IsEncrypted": false,
  "Values": {
    "FUNCTIONS_WORKER_RUNTIME": "dotnet-isolated",
    "Tokens__Issuer": "http://localhost:7071",
    "Tokens__Audience": "order-plane-webhooks",
    "OAuthClients__0b219ddd3d04424eb670e24ec1388cad__Platform": "grab",
    "OAuthClients__0b219ddd3d04424eb670e24ec1388cad__SecretHash": "c1660a0e38566c0c2a6c9e1e9e4183fa2e9da99ab2c586a4ee47e2049fc049a8",
    "OAuthClients__0b219ddd3d04424eb670e24ec1388cad__AllowedScopes": "food.partner_api"
  }
}
```

The hash is SHA-256 of the local-only secret `local-only-not-a-real-secret-123`, the same client the AppHost passes under Aspire ([ADR-0022 §1](../adr/order-plane/0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect)). Don't add `AZURE_FUNCTIONS_ENVIRONMENT`: Core Tools sets it to `Development` itself, and a second copy stops the host.

Then `dotnet run` from `order-plane/src/OrderPlane.Functions` starts the host on `http://localhost:7071`. To get a token, in Postman or any HTTP client, send `POST http://localhost:7071/oauth/token` with this JSON body:

```json
{
  "client_id": "0b219ddd3d04424eb670e24ec1388cad",
  "client_secret": "local-only-not-a-real-secret-123",
  "grant_type": "client_credentials",
  "scope": "food.partner_api"
}
```

The reply holds `access_token`, `token_type` `Bearer` and `expires_in` 3600. The signing key is made in memory when the host starts, so a token stops verifying after a restart.

## Emulator limits

For queues, locks and dead-lettering, the emulator behaves like Service Bus. It has no managed identity (it uses a fixed local connection string), no metrics or alerts, and a maximum message time-to-live of 1 hour. Alerting and identity are checked in the live environment only.

## Continuous integration

On every pull request, CI runs the build and every test in containers on GitHub's Linux runners. A docs-only pull request runs only the link check. On merge to `main`, CI builds and tests `main` again, then deploys only the apps that changed. `main` is protected, so every change arrives through a pull request, and the one required check is `all-checks-passed`. The decisions behind this are in [ADR-0025](../adr/general/0025-ci-cd-and-deployment.md).

The checks are in [`.github/workflows/pull-request.yml`](../../.github/workflows/pull-request.yml). They take about 3 minutes. Almost all of that is the scenario test's job, which installs Core Tools and starts the whole system on a fresh machine. The test itself takes under 2 minutes (two runs on 2026-12-05: the job took 2 min 38 s and 2 min 24 s).
