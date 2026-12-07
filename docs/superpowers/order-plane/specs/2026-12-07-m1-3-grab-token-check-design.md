# M1.3 Grab token check: design

- **Group:** order-plane
- **Builds on:** [ADR-0022 §1](../../../adr/order-plane/0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect) ("What the webhook checks"), [ADR-0026](../../../adr/order-plane/0026-order-plane-code-structure.md) (access checks), [M1.2](2026-12-07-m1-2-token-endpoint-design.md)
- **Plan:** [M1.3 Grab token check](../plans/2026-12-07-m1-3-grab-token-check.md)

## Why

Every webhook call carries the token from [M1.2](2026-12-07-m1-2-token-endpoint-design.md). The webhook must turn away a call whose token is missing, forged, expired, meant for someone else, or not Grab's. This step builds that check, so the webhook step only has to attach it.

## Goals

- `GrabTokenCheck.CheckAsync(authorizationHeader)` returns one of four decisions, following ADR-0022 §1's table.
- Each row of the table has a unit test, and one test proves a token from `TokenService` passes the check through `AddOAuth`'s wiring.

## Not in M1.3

| Item | Why |
|---|---|
| Attaching the check to the webhook, and writing the 401/403 reply with its `WWW-Authenticate` header | Needs the webhook function. Built with it. |
| Trusting the previous key during a signing-key rotation | Needs the rotation script, which comes with the vault in M1.4 |

## Design

`Functions/Access/GrabTokenCheck.cs`, a singleton (ADR-0026's lifetimes table):

| Step | Fails when | Decision |
|---|---|---|
| Read `Authorization: Bearer <token>` | No header, another scheme, or nothing after `Bearer` | `401`, no error code ([RFC 6750 §3.1](https://www.rfc-editor.org/rfc/rfc6750#section-3.1)) |
| `JsonWebTokenHandler.ValidateTokenAsync` | Bad signature, algorithm not RS256, `typ` not `at+jwt`, wrong `iss` or `aud`, expired (1 minute leeway) | `401 invalid_token` |
| Claims | `platform` isn't `grab`, or `scope` lacks `food.partner_api` | `403 insufficient_scope` |

- **The check gets only the public half of the signing key.** `AddOAuth` derives it, with the same `kid`, so the check can never sign a token (ADR-0026: "they share only facts").
- **The algorithm is pinned** with `ValidAlgorithms = [RS256]`, so a token's header can't choose a weaker one ([TokenValidationParameters](https://learn.microsoft.com/dotnet/api/microsoft.identitymodel.tokens.tokenvalidationparameters?view=msal-web-dotnet-latest)).
- **A new `JsonWebTokenHandler` per call.** Learn doesn't say whether a shared handler is thread-safe, and one handler is cheap to create.
- `AccessDecision` lives in `Functions/Access/`, because a status code is HTTP's word, not the core's.
- The claim names move into `Core/Tokens/TokenClaims.cs`, shared by the service that writes them and the check that reads them.
