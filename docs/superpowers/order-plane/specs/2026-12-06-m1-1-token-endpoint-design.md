# M1.1 Token endpoint: design

- **Group:** order-plane
- **Builds on:** [ADR-0022 §1](../../../adr/order-plane/0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect) (the token, its checks and running locally), [ADR-0026 §1](../../../adr/order-plane/0026-order-plane-code-structure.md#1-function--service--repository-in-folders) (function → service, in folders)
- **Plan:** none. The owner asked for working token and order-plane code by the end of the day, so the AI built this step end to end in one pull request. This page records what it built and the calls it made.

## Why

Every order Grab sends carries a token from this endpoint, so the webhook (M1.2) can't be built or tested without it. It needs no database, so it comes first.

## What it builds

- **`POST /oauth/token`** ([`TokenFunction`](../../../../order-plane/src/OrderPlane.Functions/Tokens/TokenFunction.cs) → [`TokenService`](../../../../order-plane/src/OrderPlane.Functions/Tokens/TokenService.cs)):
  - it reads Grab's JSON body and runs ADR-0022's four checks in order;
  - it answers with a 1-hour RS256 JWT in RFC 9068's layout, or with an OAuth error.
- **[`TokenChecker`](../../../../order-plane/src/OrderPlane.Functions/Tokens/TokenChecker.cs)**, the webhook's check: 401 for a bad token, and 403 for the wrong platform or a missing scope. The webhook calls it in M1.2.
- **[`ITokenKey`](../../../../order-plane/src/OrderPlane.Functions/Tokens/ITokenKey.cs)**, the signing key, with [`LocalTokenKey`](../../../../order-plane/src/OrderPlane.Functions/Tokens/LocalTokenKey.cs) for Development: an RSA key in memory.
- **The AppHost** gives the order plane one OAuth client, `simulator`, as configuration under the names Key Vault will use live. The secret is made for each run, and the order plane gets only its hash.
- **`order-plane/tests/OrderPlane.UnitTests`**, the order plane's first test project: one test per row of ADR-0022 §1's checks. Both workflows run it after the build.
- **The scenario tests share one running system** (`RunningSystem`, an xUnit assembly fixture), so each new scenario doesn't start Aspire again. Two new ones call the running token endpoint.

## Calls made, open to challenge

1. **The JWT is assembled by hand.** Live, Key Vault signs it, and the private key never leaves the vault. A library would need a custom signature provider to do the same. `JsonWebTokenHandler` still checks the tokens, as ADR-0022 says.
2. **A body that isn't JSON gets `400 invalid_request`**, OAuth's code for a malformed request (RFC 6749 §5.2). ADR-0022 doesn't list this case.
3. **Every answer carries `Cache-Control: no-store`**, refusals included, as RFC 6749 §5.1 requires.
4. **No Key Vault signer yet.** Outside Development nothing is registered, so a live token request fails until the Key Vault exists. It comes with the M1 infrastructure pull request, which can test it in Azure.
5. **The settings aren't checked at startup**, so the live app still starts, and passes its alive check, before they're set.
6. **The local client ID is `simulator`.** It contains no dash, so it works as an environment variable name on every OS.
7. **The local issuer is the order plane's own URL**, from the AppHost, matching the ADR's "the order plane's base URL". The audience is `order-plane-webhooks`.

## Not in M1.1

| What | When |
|---|---|
| The webhook, which calls `TokenChecker` | M1.2 |
| The Key Vault signer, the configuration provider and the Bicep for the vault | The M1 infrastructure pull request |
| Scripts that generate and rotate secrets ([ADR-0022 action item 1](../../../adr/order-plane/0022-order-plane-security.md#action-items)) | With the Key Vault |
| The Grab simulator getting tokens | With the webhook, so it can send orders |
