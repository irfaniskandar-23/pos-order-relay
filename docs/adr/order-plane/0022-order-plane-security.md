# ADR-0022: Order plane security: Grab's token, the store check, the POS key and admin access

- **Status:** Accepted
- **Date:** 2026-12-03. Split from [ADR-0010](../general/0010-security-boundaries.md), where these decisions were made between 2026-10-30 and 2026-11-30. Revised 2026-12-04, when the admin endpoints' checks moved here from ADR-0010. Revised 2026-12-06: how the token endpoint runs locally (§1), and the POS key confirmed (§3). Revised 2026-12-07: a client rotation ends by disabling the old hash, not deleting it (§1); the local OAuth clients without Aspire, the signing key became a Key Vault secret that `JsonWebTokenHandler` signs with, the `kid` became the key's thumbprint, and OpenIddict was weighed and rejected (§1); what the door refuses (§7). Revised 2026-12-08: how the mock POS gets the same keys (§3). Revised 2026-12-12: why on-behalf-of tokens were rejected, now that the portal signs in with Microsoft only. Revised 2026-12-16: the caller's object ID is logged to Sentry (§4). Revised 2026-12-17: the admin endpoints live under `/ops/`, because the Functions host keeps `/admin` (§4). Later the same day: the admin API's Entra setup moved to `infra/secrets.ps1`, because it needs the portal's identity, which the deploy creates. Revised 2026-12-28: the daily orders workflow reads the simulator's secret (§5).
- **Deciders:** Project owner

## Context

The order plane has three doors (the token endpoint, the webhook and the admin endpoints), and it calls one outside system, the POS. The rules every door follows and how our code reaches Azure are shared with the ops portal, and live in [ADR-0010](../general/0010-security-boundaries.md).

**Constraints**

- **Nothing on the order path may wait for SQL to prove who someone is** ([ADR-0010, rule 4](../general/0010-security-boundaries.md#the-rules)). Free SQL sleeps, and resuming takes about a minute ([ADR-0008](../general/0008-zero-cost-hosting.md)).
- **Key Vault charges per operation**, and some of its features bill in whole dollars ([ADR-0008](../general/0008-zero-cost-hosting.md#keeping-key-vault-at-cents)).
- **Grab's contract** ([GrabFood API v1.1.3](https://developer.grab.com/docs/grabfood/api/v1-1-3)):
  - Grab gets its token from an endpoint **the partner hosts**, at a partner-defined path ending in `/oauth/token`.
  - The request body is **JSON**: `client_id` and `client_secret` (each at most 32 characters), `grant_type` `client_credentials`, and an optional `scope` (`food.partner_api`).
  - Grab expects `access_token`, `token_type` `Bearer` and `expires_in` back. It asks for a new token when it has none, when its token is expiring, or after a 401.
  - Credentials are configured once per Grab project, not per store. Each order names its store (`merchantID`).
  - The parts of the spec that were read show no webhook signature.

## Decision

### Flow C: the Grab simulator sends an order

```mermaid
sequenceDiagram
    autonumber
    participant S as Grab simulator<br/>(owner's laptop, plays Grab)
    participant KV as Azure Key Vault
    participant TE as Token endpoint
    participant WH as Webhook

    Note over TE: At startup the Function App loaded the OAuthClients entries and the signing key<br/>from Key Vault with its managed identity. It reloads them every 30 minutes.
    S->>KV: Read Simulator--ClientId and Simulator--ClientSecret (owner's az login)
    KV-->>S: The client ID and the raw secret
    S->>TE: POST /oauth/token (JSON): client_id, client_secret, grant_type, scope
    TE->>TE: Known client_id? SHA-256 of the secret equals the stored hash?<br/>(in memory, constant time) Else 401 invalid_client. Scope allowed? Else 400 invalid_scope
    TE->>TE: JsonWebTokenHandler writes and signs the token (RS256, the key loaded at startup)
    TE-->>S: access_token, token_type Bearer, expires_in 3600
    S->>WH: POST /webhooks/grab/orders, Authorization: Bearer token
    WH->>WH: Signature (cached public key), exp, iss, aud, else 401<br/>platform is grab and scope is food.partner_api, else 403
    WH->>WH: Read the envelope and save the order (ADR-0003 §2).<br/>No store lookup here: the processor does it.
    WH-->>S: 200 OK
    Note over S,KV: With a real Grab, steps 1 and 2 don't happen. Grab sends the secret it was given.
```

### 1. Grab → order plane: OAuth client credentials, in Grab's dialect

**Credentials**

- **One client ID and secret per Grab environment** (staging, production), shared by every store. Which store an order belongs to is decided later, from the order itself (§2), not by the credentials.
- In Phase 1, the only client is **the simulator's** (§5). A real Grab connection would get its own client entry, with no code change.
- **The secret is 32 random characters**, Grab's maximum. A script generates it and shows it once, and **only its SHA-256 hash is stored**. A fast hash is enough because the secret is random. Slow hashes such as bcrypt exist for human passwords, which can be guessed.
- **There is no credentials table in SQL.** Each client is a set of Key Vault secrets:

  ```
  OAuthClients--{clientId}--Platform            grab
  OAuthClients--{clientId}--SecretHash          SHA-256 of the current secret, in hex
  OAuthClients--{clientId}--PreviousSecretHash  only during a rotation
  OAuthClients--{clientId}--AllowedScopes       food.partner_api
  ```

- The Function App loads only the `OAuthClients--` and `Tokens--` prefixes into its configuration at startup, using the Key Vault configuration provider and its managed identity, and reloads it every 30 minutes. An unknown client ID is rejected from memory, so made-up IDs never cause Key Vault calls.

**The token endpoint**

- It accepts Grab's JSON body. Standard OAuth servers expect a form body, so we write the endpoint ourselves.
- It checks, in order:
  1. `grant_type` is `client_credentials`; otherwise `400 unsupported_grant_type`.
  2. `client_id` is a known client; otherwise `401 invalid_client`.
  3. The SHA-256 hash of `client_secret` equals the stored hash, or the previous one during a rotation. The comparison runs in constant time (`CryptographicOperations.FixedTimeEquals`). Otherwise `401 invalid_client`. A wrong ID and a wrong secret get the same error, so a caller can't tell which half was wrong.
  4. The requested scope is allowed; otherwise `400 invalid_scope`. Grab marks `scope` optional, so a missing scope is granted `food.partner_api`.
- It replies `{ "access_token": "…", "token_type": "Bearer", "expires_in": 3600 }`.

**The token** is a JWT in the [RFC 9068](https://www.rfc-editor.org/rfc/rfc9068) layout, with header `typ` `at+jwt`:

| Claim | Value |
|---|---|
| `iss` | The order plane's base URL |
| `aud` | The webhook API's identifier |
| `sub`, `client_id` | The client ID |
| `platform` | `grab` (our own claim, the platform code from [ADR-0007](0007-platform-adapters.md)) |
| `scope` | `food.partner_api` |
| `iat`, `exp` | When it was issued; it expires 1 hour later |
| `jti` | A unique ID, for logs |

- **It carries no secrets, no store and no personal data.** The payload is encoded, not encrypted, so anyone holding a token can read it.
- **It's written and signed by `JsonWebTokenHandler`, with RS256 and an RSA 2048 private key stored as the Key Vault secret `Tokens--SigningKey`** (PEM). The Function App loads it with the other settings, so signing makes no Key Vault call. The header's `kid` is the key's own thumbprint ([RFC 7638](https://www.rfc-editor.org/rfc/rfc7638)), so a new key gets a new `kid` with no setting to keep in step.
- **The private key sits in the app's memory.** A leak from our app would let someone forge tokens until the key is rotated. At demo scale that's accepted, so the token is made by the library instead of by our own code (see the alternatives).
- **It lasts 1 hour** (configuration), with 1 minute of clock leeway. Self-contained tokens can't be revoked one at a time, so a short life limits what a stolen token can do. Changing the signing key revokes every token at once.
- **There are no refresh tokens.** The client still has its secret, so it simply asks again.

**What the webhook checks**, using `JsonWebTokenHandler` with the algorithm pinned to RS256, so the token's header can't choose it:

| Check | If it fails |
|---|---|
| Signature, with the cached public key for the token's `kid` | 401 |
| `exp`, `iss`, `aud` | 401 |
| `platform` matches the route (`grab`), and `scope` includes `food.partner_api` | 403 `insufficient_scope` |

**App Service Authentication is not switched on for the order plane**, because it could intercept Grab's webhook calls. The webhook checks the token in its own code, as above.

**Running locally** (on a laptop under Aspire, and in the tests) there is no Key Vault, because it has no local emulator and each run gets a throwaway copy of everything ([ADR-0009](../general/0009-local-development.md)):
- **In the Development environment only, the token endpoint signs with an RSA key created in memory at startup.** The webhook checks tokens against that key's public half. The key dies with the process.
- **The OAuth clients come from the AppHost's configuration**, under the same `OAuthClients` names, so the code that checks them is the same. When the order plane runs without Aspire, they come from its git-ignored `local.settings.json` instead.
- **Outside Development, the signing key comes only from Key Vault**, so a live app can never sign with a key made in memory.
- The Key Vault path is therefore checked only in Azure, once deployed.

**Rotation** is done by script, never by Key Vault's automated rotation ([ADR-0008](../general/0008-zero-cost-hosting.md#keeping-key-vault-at-cents)):
- **The secret:** write the new hash and move the old one to `PreviousSecretHash`. Wait one configuration reload (30 minutes), give the new secret to the client, then disable the old hash. The configuration provider never loads a disabled secret ([Learn](https://learn.microsoft.com/aspnet/core/security/key-vault-configuration#disabled-and-expired-secrets)), and the next rotation writes a new, enabled version. `infra/secrets.ps1` runs each step.
- **The signing key:** write a new private key to `Tokens--SigningKey`, with a new `kid`. The webhook trusts both public keys until the last token signed with the old one has expired. How the old public key is kept, and when the app picks up the new key, is [open question Q18](../../open-questions.md#to-decide).

### 2. Which store is this for? Authorization in the processor

The token proves "this is Grab", not which store an order is for. **The store comes from the order**: Grab's `merchantID` is the platform's store ID.
- The webhook stores it as text, without looking it up, so an order for a store that isn't set up yet is still saved ([ADR-0003 §2](0003-order-plane.md#2-ingest-save-then-send)).
- The **processor** looks up `PlatformStores` by platform and store ID. That gives the POS store and the POS customer.
- If there's no row, the order waits as `REQUIRE_SETUP` ([ADR-0003 §6](0003-order-plane.md#6-processing-an-order)).

### 3. Processor → POS: the POS's contract

- **The POS identifies its customers by API key.** One key per POS customer covers all of that customer's stores.
- **The key is stored raw in Key Vault, as `PosKeys--{PosCustomerId}`, because we have to send it.** It's cached after the first read.
- A missing key, or a 401 or 403 from the POS, parks the order as `REQUIRE_SETUP` ([ADR-0003 §7](0003-order-plane.md#7-classifying-results-did-the-pos-answer)).
- **Confirmed on 2026-12-06.** The POS API is our own company's, but its one contract identifies each customer by its own key. `REQUIRE_SETUP` for a missing or refused key, and the demo's expired-key switch ([PRD DEMO-2](../../product/prd.md#76-demo-data-and-failure-modes)), rest on that. A single identity for the relay was rejected: it would let a relay bug write into the wrong customer's POS.
- **Running locally,** the AppHost gives the order plane and the mock POS the same key under the same `PosKeys` names.
- **The mock POS checks keys against the same secrets.** In Azure, its own managed identity reads `PosKeys--{PosCustomerId}` through a Key Vault reference ([Learn](https://learn.microsoft.com/azure/app-service/app-service-key-vault-references)). A reference that hasn't resolved is never accepted as a key ([ADR-0021](0021-order-plane-testing.md)).

### 4. Ops app and owner's laptop → admin endpoints and `/health/ready`

The admin endpoints (re-run, dead-letter re-queue, store setup) and `/health/ready` have two callers: the ops app and the owner's laptop. Both send a Microsoft Entra ID access token, and the order plane checks both the same way.

The admin endpoints live under `/ops/`, such as `/ops/orders/rerun`. The Functions host keeps `/admin` for its own API, and our app serves functions from the root, so a function under `/admin` would never be reached ([Learn](https://learn.microsoft.com/azure/azure-functions/functions-bindings-http-webhook-trigger#usage)).

**Flow B: the admin re-runs an order from the portal.**

```mermaid
sequenceDiagram
    autonumber
    actor A as Owner (signed in as admin)
    participant EA as App Service Authentication
    participant OA as Ops app code (BFF)
    participant ME as Microsoft Entra ID
    participant OP as Order plane admin endpoint
    participant DB as Ops database

    A->>EA: Confirm re-run: POST /api/orders/rerun (cookie attached)
    EA->>EA: Session valid? Origin is our portal? (CSRF layer 1)
    EA->>OA: Forward with identity headers
    OA->>OA: Sec-Fetch-Site is same-origin? (CSRF layer 3)<br/>Role is admin? (Access:AdminUserIds)
    OA->>ME: Token for the admin API (managed identity, no secret)
    ME-->>OA: Access token: iss our directory, aud admin API, roles Orders.Admin
    OA->>OP: POST /ops/orders/rerun, Authorization: Bearer token
    OP->>OP: Signature, exp, iss is our directory, aud is the admin API (else 401)<br/>roles includes Orders.Admin (else 403)
    OP->>OP: Re-run each order through the outbox (ADR-0003)
    OP-->>OA: Per order: queued with re-run number, or skipped with why
    OA->>DB: One audit entry per order
    OA-->>A: "4 queued, 1 skipped"
    Note over OP: The owner's laptop uses the same door: az login gets an Entra token with Orders.Admin.
```

The portal's steps (sign-in, CSRF and roles) are decided in [ADR-0023](../ops-portal/0023-ops-portal-security.md).

**The ops app proves who it is with its managed identity.**
1. It asks Azure for an Entra token for the order plane's admin API. Azure recognises the app by where it runs, so no secret is involved.
2. It sends that token as a Bearer token.

**The owner's laptop uses `az login`.**
- The owner gets an Entra token for the admin API and calls the endpoint. There are no function keys and nothing to rotate.
- This covers admin commands before the portal exists, and the warm-up call before a demo.
- It needs one-time Entra setup: the admin API exposes a scope that the Azure CLI may request.

**What the admin endpoints check**, in our own code, with the public keys Entra ID publishes:

| Check | If it fails |
|---|---|
| Signature, `exp`, `aud` (the admin API), and `iss` (**our** directory). Microsoft signs tokens for every directory with the same keys, so "signed by Microsoft" alone isn't enough. | 401 |
| `roles` includes `Orders.Admin` | 403 |

`Orders.Admin` is an app role on the admin API's Entra registration, assigned only to the ops app's managed identity and to the owner's user. By default, Entra issues a token for an API to any app in the directory, and the role is what narrows the door to these two callers.

**The order plane stays free of people.** Its admin API and the relay database hold no user details.
- Who clicked in the portal lives only in the ops audit log, which is written even when the call to the order plane fails ([PRD RUN-3](../../product/prd.md#73-re-run), [ADR-0014 §6](../ops-portal/0014-ops-portal.md#6-audit-log-in-its-own-free-database)).
- A re-run from the laptop has no ops audit entry. The order plane logs the caller's object ID to Sentry, and never writes it to the relay database.

### 5. The simulator's secret

The simulator plays Grab, so it has to **send** the raw secret. The rule from §1 still holds: keep a hash of anything you only check, and the raw value of anything you must send. For the simulator, we're on both sides of the conversation:

```
Simulator--ClientId       the simulator's client ID
Simulator--ClientSecret   the raw secret
```

- The simulator reads both with the owner's `az login`, so no secret files are kept on the laptop.
- The Function App never loads them, because its prefix filter loads only `OAuthClients--`. Its identity *could* read them, since they're in the same vault. We accept that: code running inside the Function App can already write orders straight to SQL.
- The [daily orders](../../superpowers/general/specs/2026-12-28-daily-orders-design.md) workflow reads both as the deployer. Its role covers these two secrets only, never the whole vault, so a workflow can't read the signing key or the POS keys.
- A real Grab client would have no `Simulator--` copy, because Grab sends its own secret.

### 6. Recorded, not built

- **An allow-list of Grab's published outbound IP addresses**, for a real Grab connection. It would block the simulator, which runs from a laptop. Check Flex Consumption's support for access restrictions before adding it.

### 7. What the door refuses

- **A POST, PUT or PATCH without a JSON body never reaches a function.** One that can't have a body gets `400`. One whose media type isn't `application/json` gets `415`. Parameters such as `; charset=utf-8` and letter case are ignored, so a real Grab order is never refused for spelling. A worker middleware does it before any function runs.
- **A mismatched, repeated or short `Content-Length` is the web server's job.** Kestrel refuses it with `400` before the app runs ([Learn](https://learn.microsoft.com/aspnet/core/fundamentals/servers/kestrel/security-considerations#content-length-validation)), so the order plane builds nothing for it.
- **`Accept` isn't checked.** Every reply is JSON whatever the caller asks for, and refusing `Accept: */*` could block real orders.

## Options considered

### Option A: Our own token endpoint in Grab's dialect, with keys in Key Vault (chosen)

| Dimension | Assessment |
|---|---|
| Complexity | Medium: a token endpoint and JWT checks of our own, each in one place |
| Cost | Cents: Key Vault operations only |
| Scalability | A real Grab connection or another platform adds one client entry, with no code change |
| Team familiarity | Medium: JWT validation is new to the developer, and Flows B and C document it |

**Pros:**
- Grab gets exactly the contract it expects.
- Nothing on the order path waits for SQL.

**Cons:**
- JWT validation is our own code and needs careful tests.
- The private signing key is in the app's memory, so a leak lets someone forge tokens until it's rotated.

### Other alternatives

The whole-system options, Entra ID for every hop and static keys everywhere, are compared in [ADR-0010](../general/0010-security-boundaries.md#options-considered).

| Option | Why not |
|---|---|
| Trusting a store ID in the payload as authentication | Anyone who knows an ID could post orders |
| Duende IdentityServer as Grab's token issuer | The same JSON-body problem as Entra: its token endpoint refuses anything but a form body ([source](https://github.com/DuendeSoftware/products/blob/main/identity-server/src/IdentityServer/Endpoints/TokenEndpoint.cs)). It also runs only as [ASP.NET Core middleware](https://docs.duendesoftware.com/identityserver/fundamentals/) and needs a [licence](https://duendesoftware.com/products/communityedition), for a single caller. |
| OpenIddict as Grab's token issuer | Free, but its token endpoint also refuses anything but a form body ([source](https://github.com/openiddict/openiddict-core/blob/dev/src/OpenIddict.Server.AspNetCore/OpenIddictServerAspNetCoreHandlers.cs), `ExtractPostRequest`). Without a database it runs in [degraded mode](https://documentation.openiddict.com/introduction), where the client ID, secret and scope checks are our own handlers anyway, and it has no [Azure Functions host](https://documentation.openiddict.com/integrations/). We'd keep today's checks and add a JSON reader, a host and a framework around them. |
| A credentials table in SQL | There's one client, and the token endpoint would wait for a sleeping database |
| The client ID in SQL and the secret in Key Vault | Two lookups, and it still needs SQL |
| One set of credentials per brand | Grab configures credentials per project and would hold every set, so they'd prove nothing more. The store comes from the order. |
| Storing the raw client secret | A leak would let anyone act as the client. We only check the secret, so a hash is enough. |
| Looking up `OAuthClients--{id}` in Key Vault on each request | Callers choose the ID, so made-up IDs would cause paid, throttled Key Vault calls |
| HS256 with a shared key | Whoever checks a token could also make one. With RSA, a checker needs only the public half. |
| A non-exportable Key Vault key that signs for us | Safer, since the private key never leaves Key Vault, but `JsonWebTokenHandler` must hold the private key to sign ([Learn](https://learn.microsoft.com/dotnet/api/microsoft.identitymodel.tokens.cryptoproviderfactory.createforsigning?view=msal-web-dotnet-latest)). Microsoft's bridge, `Microsoft.IdentityModel.KeyVaultExtensions`, stops at version 7 and depends on `Microsoft.Azure.KeyVault`, obsolete since 2023. Our own bridge would block a thread on every Key Vault call, and writing the token by hand means more of our own code. |
| A token lifetime of 24 hours or 7 days | A stolen token works for longer, and a signing-key rotation has to overlap for longer |
| Accepting the scope and ignoring it | Checking it costs two lines and keeps Grab's token off any other door |
| Looking up the store in the webhook | Brings a lookup, and a way to fail, into the part of the flow where an order can still be lost |
| Finding the store by Grab's `partnerMerchantID` | It's our own store ID, which Grab repeats on each order once a store is activated through Grab's integration flow. It's optional in the payload, and Phase 1 doesn't simulate that flow. It stays in the raw payload, to revisit with the setup checklist ([PRD §10](../../product/prd.md#future-considerations-p2)). |
| One POS key per store | The POS issues one key per customer. Per-store copies would multiply secrets with nothing gained. |
| App Service Authentication on the order plane | It could intercept Grab's webhook calls |
| Per-secret Key Vault permissions for the simulator's secret | Protects nothing extra, because code inside the Function App can already write orders |
| Sending the user (`requestedBy`) to the order plane | Auditing belongs to the ops portal. Keeping the order plane free of people keeps its API and data model smaller. |
| On-behalf-of tokens, so the order plane sees the user | Would repeat the portal's role rules in the order plane, which keeps no record of people (row above) |

## Trade-off analysis

Grab's JSON body, its 32-character client IDs and its optional scope rule out off-the-shelf issuers such as Entra ID, Duende IdentityServer or OpenIddict, so the token endpoint is our own code. Rule 4 then decides where credentials live: nothing on the order path may wait for a sleeping database, which rules out every credential store in SQL and leaves Key Vault and configuration. The store comes from the order, not from the token, so an order for a store that isn't set up yet is still saved.

## Consequences

- **Easier:**
  - The token endpoint and the webhook never touch SQL to check a caller, so the wake budget is spent only on orders.
  - A real Grab connection is one more client entry, with no code change.
  - One mechanism guards the admin endpoints, for the portal and the owner alike.
- **Harder:**
  - JWT validation is our own code and needs careful tests.
  - The admin API's Entra setup (its app registration, the app role and the CLI scope) is one-time work the owner runs: `infra/secrets.ps1 -Action AdminApi`.
- **Revisit when:** a real Grab connection goes live (the IP allow-list, §6), or a second platform's authentication can't fit the token endpoint ([ADR-0007](0007-platform-adapters.md)).

## Action items

1. [ ] Script secret generation and rotation for OAuth clients and the signing key.
2. [ ] Write the token endpoint and the JWT checks, with tests for each failure row above.
3. [x] Script the admin API's Entra setup: its app registration, the `Orders.Admin` role and the CLI scope. It's `infra/secrets.ps1 -Action AdminApi`, not `infra/bootstrap.ps1` ([ADR-0025 §6](../general/0025-ci-cd-and-deployment.md#6-signing-in-to-azure-two-robot-identities-no-secrets)): the role goes to the portal's managed identity, which only exists after the first deploy.

## Sources

- GrabFood API v1.1.3: https://developer.grab.com/docs/grabfood/api/v1-1-3
- RFC 9068, JWT profile for OAuth 2.0 access tokens: https://www.rfc-editor.org/rfc/rfc9068
