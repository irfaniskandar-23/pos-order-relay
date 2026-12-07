# M1.2 Token endpoint: design

- **Group:** order-plane
- **Builds on:** [ADR-0022 §1](../../../adr/order-plane/0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect) (the token, its checks, running locally), [ADR-0026](../../../adr/order-plane/0026-order-plane-code-structure.md) (ports and adapters, tests, wiring), the [M1.1 skeleton](2026-12-07-m1-1-order-plane-skeleton-design.md)
- **Plan:** [M1.2 token endpoint](../plans/2026-12-07-m1-2-token-endpoint.md)

## Why

Grab asks the partner for a token before it sends an order, and sends that token with every webhook call ([ADR-0022, Flow C](../../../adr/order-plane/0022-order-plane-security.md#flow-c-the-grab-simulator-sends-an-order)). This step builds the endpoint that hands tokens out: `POST /oauth/token`, in Grab's dialect. It touches no SQL, so it never wakes the database.

## Goals

- `POST /oauth/token` runs ADR-0022 §1's four checks, in order, and answers with a 1-hour RS256 token in RFC 9068's layout, or with an OAuth error.
- On a laptop it works end to end, both under `aspire run` and with the Functions host alone, and it can be called from Postman with a fixed local secret.
- Every check has a unit test, and a scenario test calls the running endpoint.

## Not in M1.2

| Item | Why |
|---|---|
| Checking the token on the webhook (the Grab access check) | It protects the webhook, so it's built with the webhook |
| The vault, and loading `OAuthClients--` and `Tokens--SigningKey` from it | Key Vault has no local emulator, so loading from it is checked only once deployed ([ADR-0026 §4](../../../adr/order-plane/0026-order-plane-code-structure.md#4-tests)). It comes with the vault's Bicep. Until then, **the live endpoint answers `500`**: outside Development there is no signing key. |
| `Tokens__Issuer` and `Tokens__Audience` in the live app's settings (Bicep) | With the vault's Bicep, when the live endpoint can first work. Until then the live app has neither, so they aren't checked at startup (see Configuration). |
| Scripts that make and rotate secrets ([ADR-0022 action item 1](../../../adr/order-plane/0022-order-plane-security.md#action-items)) | With the vault |
| The Grab simulator getting tokens | With the webhook, so it has somewhere to send orders |

## How a token request travels

```mermaid
sequenceDiagram
    autonumber
    participant C as Caller (Postman, a test, the simulator)
    participant F as TokenFunction<br/>Functions/Tokens
    participant S as TokenService<br/>Core/Tokens
    participant J as JsonWebTokenHandler<br/>the package

    C->>F: POST /oauth/token (JSON)
    F->>F: Read and validate the body. Not JSON, a field missing or too long? 400 invalid_request
    F->>S: Issue(request)
    S->>S: 1. grant_type, 2. known client, 3. secret hash, 4. scope
    alt A check fails
        S-->>F: The OAuth error
        F-->>C: 400 or 401 { "error": "…" }
    else All pass
        S->>J: CreateToken(claims, signing key)
        J-->>S: The token, signed RS256
        S-->>F: The token and its lifetime
        F-->>C: 200 { access_token, token_type: Bearer, expires_in: 3600 }
    end
```

The client list, the token settings and the signing key are read from configuration, so `TokenService` never knows whether they came from the AppHost, `local.settings.json` or, later, Key Vault.

## What it builds

```
order-plane/src/OrderPlane.Functions/
├── Program.cs                              + builder.AddOAuth()
├── Config/TokenOptions.cs                  section "Tokens": Issuer, Audience, Lifetime, SigningKey
├── Config/OAuthClient.cs                   one entry of section "OAuthClients", keyed by client ID
├── Extensions/OAuthExtensions.cs           AddOAuth: the registrations below
├── Functions/Tokens/TokenFunction.cs       POST /oauth/token: body in, reply out, no logic
├── Models/Tokens/TokenRequestDto.cs       Grab's JSON body, with its data annotations
├── Core/Tokens/TokenService.cs             the four checks, then JsonWebTokenHandler makes the token
├── Core/Tokens/TokenRequest.cs             grant type, client ID, secret, scope, in the core's words
└── Core/Tokens/TokenResult.cs              a token and its lifetime, or an OAuth error

order-plane/tests/OrderPlane.UnitTests/     the order plane's first test project
aspire/AppHost/                             the local client and the token settings
aspire/ScenarioTests/                       one scenario test for the endpoint
```

### The endpoint

**The body's shape is checked first, at the front door.** `TokenRequestDto` carries .NET's data annotations (`System.ComponentModel.DataAnnotations`, no package): `grant_type`, `client_id` and `client_secret` are `[Required]`, and `client_id` and `client_secret` are `[MaxLength(32)]`, Grab's limit. `TokenFunction` checks them with `Validator.TryValidateObject`. A body that isn't JSON, or fails a rule, gets `400 { "error": "invalid_request" }`, OAuth's error for a malformed request (RFC 6749 §5.2). ADR-0022 doesn't list this case.

**Then ADR-0022 §1's checks run in `TokenService`**, in order, each with its own error:

| Order | Check | If it fails |
|---|---|---|
| 1 | `grant_type` is `client_credentials` | `400 unsupported_grant_type` |
| 2 | `client_id` is a known client | `401 invalid_client` |
| 3 | SHA-256 of `client_secret`, in hex, equals `SecretHash` or `PreviousSecretHash`, compared with `CryptographicOperations.FixedTimeEquals` | `401 invalid_client` |
| 4 | Every requested scope is in `AllowedScopes`. A missing scope is granted the client's `AllowedScopes`, so `Core/` names no platform's scope. | `400 invalid_scope` |

The reply is `{ "access_token": "…", "token_type": "Bearer", "expires_in": 3600 }`. An error is `{ "error": "…" }`.

### The token

The claims are ADR-0022 §1's: `iss` (`Tokens:Issuer`), `aud` (`Tokens:Audience`), `sub` and `client_id` (the client ID), `platform` (the client's `Platform`), `scope`, `iat`, `exp` (`iat` + `Tokens:Lifetime`, 1 hour), and `jti` (a new GUID). The header is `alg` `RS256`, `typ` `at+jwt`, and `kid`: the key's own thumbprint (RFC 7638), so a new key gets a new `kid` with no setting to keep in step.

`JsonWebTokenHandler.CreateToken` (`Microsoft.IdentityModel.JsonWebTokens`, the library the webhook will check tokens with) writes and signs the token. Its automatic `nbf` is switched off, because ADR-0022 §1 doesn't list it. The signing key is an RSA 2048 key: made in memory at startup in Development, and read from `Tokens:SigningKey` everywhere else ([ADR-0022 §1](../../../adr/order-plane/0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect)).

### Configuration

The names are ADR-0022 §1's, with `:` (or `__` in an environment variable) where Key Vault uses `--`:

| Key | Example | Read by |
|---|---|---|
| `OAuthClients:{clientId}:Platform` | `grab` | `TokenService` |
| `OAuthClients:{clientId}:SecretHash` | 64 hex characters | `TokenService` |
| `OAuthClients:{clientId}:PreviousSecretHash` | only during a rotation | `TokenService` |
| `OAuthClients:{clientId}:AllowedScopes` | `food.partner_api` | `TokenService` |
| `Tokens:Issuer` | the order plane's base URL | `TokenService` |
| `Tokens:Audience` | `order-plane-webhooks` | `TokenService` |
| `Tokens:Lifetime` | `01:00:00` (the default) | `TokenService` |
| `Tokens:SigningKey` | the RSA private key, in PEM; not set in Development | `AddOAuth` |

`Issuer` is different in each place, so each token says truthfully where it was made: the local address on a laptop, the live address in Azure. `Audience` names the webhook API, so it's the same everywhere.

`Issuer` and `Audience` are required (`[Required]`), but **checked when first read, not at startup**: the live app has neither until the vault's Bicep adds them, and a startup check would stop it and fail the deploy's alive check ([ADR-0025 §7](../../../adr/general/0025-ci-cd-and-deployment.md#7-after-a-deploy-the-alive-check-when-something-breaks-revert)). Until then, a live token request fails its check and answers `500`, as it would anyway with no signing key. When the Bicep adds them, the registration moves to `AddValidatedOptions` (M1.1). The client list isn't validated either: live has no clients yet, and every request would get `401 invalid_client`.

### Where the local secret lives

| Where | Holds | Used by |
|---|---|---|
| `aspire/AppHost/appsettings.json` (committed) | A client ID, a GUID without dashes like a live client's, and a fixed raw secret, `local-only-not-a-real-secret-123` (32 characters, Grab's maximum), labelled local-only | The AppHost, which hashes it and passes only the hash to the order plane; the scenario tests; you, in Postman |
| `order-plane/…/local.settings.json` (git-ignored, yours) | The same client's **hash**, and the token settings | The Functions host when it runs without Aspire |

The committed secret is safe to publish: it's accepted only where the AppHost or `local.settings.json` passes its hash, which is on a laptop. The Azurite emulator's well-known key works the same way.

### Wiring: `AddOAuth`, called from `Program.cs`

| Registration | Lifetime | Why |
|---|---|---|
| `AddOptions<TokenOptions>().BindConfiguration("Tokens").ValidateDataAnnotations()` | Options | Required settings, checked when first read (see Configuration) |
| The `OAuthClients` section, bound to a dictionary of `OAuthClient` by client ID | Options | Read from memory on every request; made-up IDs never reach Key Vault |
| `TokenService` | Scoped | One per function execution ([ADR-0026 §5](../../../adr/order-plane/0026-order-plane-code-structure.md#5-wiring-dependency-injection)) |
| `SigningCredentials`: RS256 with an in-memory key **in Development only**, otherwise the key from `Tokens:SigningKey` | Singleton | Made once, when first needed, and kept for the life of the process. Outside Development a missing key throws, so a live app can never sign with a made-up key ([ADR-0022 §1](../../../adr/order-plane/0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect)). |
| `TimeProvider.System` | Singleton | `TokenService` reads the time through it, so tests can fix it |

## Approaches

| Choice | Options | Picked | Why |
|---|---|---|---|
| Where the local secret lives | **A.** Only `local.settings.json`. **B.** The AppHost's settings, with your own `local.settings.json` for runs without Aspire. | B | `local.settings.json` is git-ignored, so a fresh clone, CI and the scenario tests wouldn't have it. ADR-0022 §1 names the AppHost. `local.settings.json` still works for you, holding the hash. |
| Reading the clients | **A.** An `IClientList` port. **B.** Configuration, through `IOptions`. | B | Configuration already hides where values come from. A port with one implementation adds nothing. |
| Building the token | **A.** `TokenService` writes the header and payload with `System.Text.Json`, and a signer port signs them. **B.** `JsonWebTokenHandler.CreateToken` builds and signs the whole token. | B | The owner's call: the library we already use, and none of our own token code. It needs the private key in hand, so the key is a Key Vault secret, not a Key Vault key that signs for us (ADR-0022 §1's alternatives). |
| Checking the body's shape | **A.** Data annotations, checked in `TokenFunction`. **B.** FluentValidation. **C.** A generic validation middleware. | A | Built into .NET, no package, and the rules sit on the body class. B is a package for three required fields and two lengths. C would be our own code: the Functions worker doesn't validate bodies the way `[ApiController]` does. |
| When the token settings are checked | **A.** At startup, with Bicep setting them live now. **B.** When first read, with Bicep setting them in the Key Vault step. | B | The owner's call: the live endpoint can't work before the vault anyway, and the vault's step changes Bicep already. |
| Where settings classes live | **A.** Next to the code that reads them. **B.** One `Config/` folder. | B | The owner's call: one place to find every setting ([ADR-0026](../../../adr/order-plane/0026-order-plane-code-structure.md)). |
| Proving the endpoint runs | **A.** A scenario test sharing one started system with the existing test. **B.** A scenario test that starts its own system. **C.** Unit tests only. | A | The owner's call. Only a scenario test proves the AppHost, the configuration and the signing key are wired together; functions get no unit tests ([ADR-0026 §4](../../../adr/order-plane/0026-order-plane-code-structure.md#4-tests)). Each start takes about 90 seconds, and S1–S10 will all need one, so they share it from now on. |

## Tests

**Unit, `OrderPlane.UnitTests` (xUnit v3, like the scenario tests).** `TokenService` with an RSA key the test holds, and `TimeProvider` fixed. Each issued token is checked with `JsonWebTokenHandler`, the library the webhook will use, pinned to RS256.

| Test | Expects |
|---|---|
| A good request | 200 shape; the token verifies with the test key; every claim and header field above; `exp` − `iat` = 3600; `expires_in` 3600 |
| No scope | `scope` is the client's `AllowedScopes` |
| The previous secret, during a rotation | A token |
| `grant_type` `password` | `unsupported_grant_type` |
| An unknown client ID | `invalid_client` |
| A known client, wrong secret | `invalid_client`, the same error as an unknown ID |
| Scope `food.other` | `invalid_scope` |
| A wrong grant type and an unknown client together | `unsupported_grant_type`: check 1 runs first |

**Scenario, `aspire/ScenarioTests`.** One test asks the running order plane for a token with the AppHost's local client, and gets 200 with a token. A second request with a wrong secret gets 401. Both share one started system with the existing test, through an xUnit assembly fixture, so CI starts Aspire once, not twice.

**CI.** The pull request and deploy workflows run `OrderPlane.UnitTests` after the build.

## Docs in the same pull request

- [ADR-0022 §1](../../../adr/order-plane/0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect), "Running locally": the clients come from the AppHost's configuration **or, when the host runs without Aspire, from `local.settings.json`**.
- [ADR-0022 §1](../../../adr/order-plane/0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect) and [ADR-0026](../../../adr/order-plane/0026-order-plane-code-structure.md): the token is made and signed by `JsonWebTokenHandler`, the signing key is a Key Vault secret, there's no signer port, and every settings class lives in `Config/`.
- [developer-experience.md](../../../engineering/developer-experience.md#running-locally): how to run the order plane without Aspire, with a `local.settings.json` example, and how to get a token in Postman.

## Left to the builder

- Exact package versions, in `Directory.Packages.props` only.
- How the `OAuthClients` section binds to a dictionary keyed by client ID.
- How the AppHost passes the order plane's own URL as `Tokens:Issuer`.

## Notes

- **Every reply carries `Cache-Control: no-store`**, errors included, as RFC 6749 §5.1 asks of a token endpoint.
- Without Aspire, `dotnet run` from the project folder starts the host when Core Tools is installed ([Learn](https://learn.microsoft.com/azure/azure-functions/dotnet-isolated-process-guide#project-and-package-references)). Core Tools sets `AZURE_FUNCTIONS_ENVIRONMENT` to `Development` itself, so the in-memory key is used. Setting it again in `local.settings.json` stops the host with a duplicate-key error.
