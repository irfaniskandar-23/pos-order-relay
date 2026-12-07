# M1.4 Key Vault: design

- **Group:** order-plane
- **Builds on:** [ADR-0022 §1 and §5](../../../adr/order-plane/0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect) (secrets, prefixes, reload, rotation), [ADR-0008](../../../adr/general/0008-zero-cost-hosting.md#keeping-key-vault-at-cents) (Key Vault at cents), [ADR-0025](../../../adr/general/0025-ci-cd-and-deployment.md) (Bicep deploys from `main`), [M1.2](2026-12-07-m1-2-token-endpoint-design.md), [M1.3](2026-12-07-m1-3-grab-token-check-design.md)
- **Plan:** [M1.4 Key Vault](../plans/2026-12-07-m1-4-key-vault.md)

## Why

Deployed, the token endpoint answers `500`, because the live app has no signing key and no clients ([M1.2](2026-12-07-m1-2-token-endpoint-design.md#not-in-m12)). This step creates the vault, lets the order plane load its secrets from it, and scripts writing them.

## Goals

- The deploy creates a Standard-tier vault, gives the order plane read-only access to it, and sets `KeyVault__Uri`, `Tokens__Issuer` and `Tokens__Audience`.
- At startup the order plane loads only `OAuthClients--` and `Tokens--` secrets, with its system-assigned identity, and reloads them every 30 minutes.
- `infra/secrets.ps1` creates the signing key and clients, and rotates a client's secret.
- On a laptop nothing changes: with no `KeyVault:Uri`, no vault is read.

## Not in M1.4

| Item | Why |
|---|---|
| Rotating the signing key | Its mechanics are undecided: [open question Q18](../../../open-questions.md#to-decide) |
| POS keys (`PosKeys--`) | Read by the processor, with the POS client |
| The admin API's Entra setup | M4 ([ADR-0022 action item 3](../../../adr/order-plane/0022-order-plane-security.md#action-items)) |

## Design

**Bicep** (`infra/main.bicep`):
- `Microsoft.KeyVault/vaults`, named `posrelay-<code>`, Standard SKU, Azure roles only (`enableRbacAuthorization`) ([Learn quickstart](https://learn.microsoft.com/azure/key-vault/general/quick-create-bicep)).
- Soft delete kept at its 7-day minimum. Purge protection is off: once on it can't be turned off, and a demo vault must be removable.
- The order plane's identity gets **Key Vault Secrets User**, read-only ([built-in roles](https://learn.microsoft.com/azure/role-based-access-control/built-in-roles/security#key-vault-secrets-user)). The deployer can assign it, because its role-assignment condition allows roles for service principals.
- `bootstrap.ps1` registers `Microsoft.KeyVault`, which the deployer can't do.

**The app** (`Extensions/KeyVaultExtensions.cs`), using `AddAzureKeyVault` ([Learn](https://learn.microsoft.com/aspnet/core/security/key-vault-configuration)):
- `ManagedIdentityCredential(ManagedIdentityId.SystemAssigned)`, which Learn recommends over `DefaultAzureCredential` in Azure ([Learn](https://learn.microsoft.com/dotnet/azure/sdk/authentication/system-assigned-managed-identity)).
- `PrefixedSecretManager` loads only the two prefixes, so `Simulator--` secrets stay out ([ADR-0022 §5](../../../adr/order-plane/0022-order-plane-security.md#5-the-simulators-secret)).
- `ReloadInterval` 30 minutes. `TokenService` now reads clients through `IOptionsMonitor`, so a reloaded secret hash applies without a restart.
- `TokenOptions` moves to `AddValidatedOptions`: every environment now sets `Issuer` and `Audience`, so a missing one stops the app at startup, as M1.2 planned.

**The script** (`infra/secrets.ps1`), run by the owner after the vault exists:
- It grants the person running it **Key Vault Secrets Officer** on the vault. A data role is needed even by the subscription's owner.
- Values pass through a temporary file, never the command line.
- A rotation ends by **disabling** the old hash, not deleting it. Disabled secrets are never loaded ([Learn](https://learn.microsoft.com/aspnet/core/security/key-vault-configuration#disabled-and-expired-secrets)), and the name stays free for the next rotation. ADR-0022 §1 is edited to say so.

## Risk

The first deploy assigns the role and starts the new build minutes apart. If Azure hasn't applied the role yet, loading secrets fails, and the app doesn't start until the next try. The alive check retries for 5 minutes, which usually covers it. If it doesn't, the "deploy everything" button repairs it.
