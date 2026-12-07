# M1.2 Token endpoint: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** `POST /oauth/token` issues a 1-hour RS256 token in Grab's dialect, on a laptop, with and without Aspire.

**Architecture:** `TokenFunction` (front door, body shape) → `TokenService` (ADR-0022's four checks) → `JsonWebTokenHandler.CreateToken` with the `SigningCredentials` that `AddOAuth` registers: an in-memory key in Development, `Tokens:SigningKey` elsewhere. Every settings class lives in `Config/`.

**Tech Stack:** Azure Functions isolated worker, `System.ComponentModel.DataAnnotations`, `Microsoft.IdentityModel.JsonWebTokens`, xUnit v3, Aspire.

**Spec:** [M1.2 token endpoint: design](../specs/2026-12-07-m1-2-token-endpoint-design.md). Read it first.

## Global Constraints

- Package versions only in `Directory.Packages.props`. The build shows `0 Warning(s)`.
- Configuration names exactly as the spec's table: `OAuthClients:{clientId}:Platform|SecretHash|PreviousSecretHash|AllowedScopes`, `Tokens:Issuer|Audience|Lifetime|SigningKey`.
- `Core/` never names an Azure, EF Core or HTTP type.
- No Bicep change. Nothing is committed until the owner has reviewed it.

## Review Focus

1. **A wrong ID and a wrong secret look the same:** both `401 invalid_client`. Pinned by unit tests.
2. **Check order:** a bad grant type with an unknown client gets `unsupported_grant_type`. Pinned by a unit test.
3. **A stored hash in upper or lower case both match.** Pinned by a unit test with an upper-case hash.
4. **Every reply, errors included, has `Cache-Control: no-store`.** Checked by hand with `curl -i`.
5. **Outside Development the key comes only from `Tokens:SigningKey`**, and a missing key throws. Checked in review of `AddOAuth`.

---

### Task 1: The core and its unit tests

**Files:** `Core/Tokens/{TokenRequest,TokenResult,TokenService}.cs`, `Config/{TokenOptions,OAuthClient}.cs`, `order-plane/tests/OrderPlane.UnitTests/` (project, `TokenServiceTests.cs`), `Directory.Packages.props`, `PosOrderRelay.slnx`.

**Interfaces (produced):**
- `public sealed record TokenRequest(string GrantType, string ClientId, string ClientSecret, string? Scope)`.
- `public sealed record TokenResult(string? AccessToken, int ExpiresIn, string? Error)`, with `OAuthErrors` constants `invalid_request`, `unsupported_grant_type`, `invalid_client`, `invalid_scope`.
- `public sealed class TokenService(IOptions<TokenOptions>, IOptions<Dictionary<string, OAuthClient>>, SigningCredentials, TimeProvider)` with `TokenResult Issue(TokenRequest)`.

- [ ] **Step 1:** write `TokenServiceTests` with the spec's eight cases, plus an upper-case stored hash. Each issued token is checked with `JsonWebTokenHandler`, `ValidAlgorithms = ["RS256"]`, the public half of the test's RSA key, issuer and audience from the test options.
- [ ] **Step 2:** run `dotnet test --project order-plane/tests/OrderPlane.UnitTests`. Expected: build fails, `TokenService` missing.
- [ ] **Step 3:** write the core types. `JsonWebTokenHandler.CreateToken` with `SetDefaultTimesOnTokenCreation = false`, so no `nbf`.
- [ ] **Step 4:** run the tests. Expected: all pass.

### Task 2: The front door, the signing key and the wiring

**Files:** `Functions/Tokens/TokenFunction.cs`, `Models/Tokens/{TokenRequestDto,TokenResponseDto}.cs`, `Extensions/OAuthExtensions.cs`, `Program.cs`, `aspire/AppHost/{AppHost.cs,appsettings.json}`.

- [ ] **Step 1:** `TokenFunction`, `POST oauth/token`, anonymous: sets `Cache-Control: no-store`, reads the body, `Validator.TryValidateObject` (all properties), calls `TokenService`, answers 200, or `{ "error" }` with 401 for `invalid_client` and 400 otherwise.
- [ ] **Step 2:** `AddOAuth(this IHostApplicationBuilder)`: the spec's wiring table. The `SigningCredentials` hold an RSA 2048 key, made in memory in Development and imported from `Tokens:SigningKey` (PEM) elsewhere, with `kid` the key's RFC 7638 thumbprint.
- [ ] **Step 3:** `Program.cs` calls `builder.AddOAuth()`.
- [ ] **Step 4:** the AppHost reads `LocalOAuthClient:ClientId` and `LocalOAuthClient:Secret` from its `appsettings.json`, and gives the order plane the hash and the token settings.
- [ ] **Step 5:** run without Aspire: `local.settings.json` with the hash and the token settings (Core Tools sets `AZURE_FUNCTIONS_ENVIRONMENT` itself); start the host; `curl -i` a good request (200, a token, `no-store`), a wrong secret (401 `invalid_client`), and a non-JSON body (400 `invalid_request`).

### Task 3: The scenario test, CI and docs

**Files:** `aspire/ScenarioTests/{RunningSystem.cs,LocalRunTests.cs,TokenEndpointTests.cs}`, both workflows, ADR-0022 §1, ADR-0026, `docs/engineering/developer-experience.md`.

- [ ] **Step 1:** `RunningSystem`, an xUnit assembly fixture that starts the AppHost once (10-minute limit) and waits until every resource is healthy. `LocalRunTests` uses it.
- [ ] **Step 2:** `TokenEndpointTests`: the local client gets 200 with a three-part token, `token_type` `Bearer`, `expires_in` 3600; a wrong secret gets 401 `invalid_client`.
- [ ] **Step 3:** run `dotnet test --project aspire/ScenarioTests` (Docker running). Expected: 3 passed.
- [ ] **Step 4:** the pull request and deploy workflows run the unit tests after the build. ADR-0022 §1, ADR-0026 and developer-experience.md as the spec says.
- [ ] **Step 5:** `dotnet build PosOrderRelay.slnx`, `check_references.py`, `check_links.py`: all clean. Stop for the owner's review. No commit.
