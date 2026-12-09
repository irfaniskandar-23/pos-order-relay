# ADR-0010: Security boundaries: shared rules and managed identity

- **Status:** Accepted
- **Date:** 2026-10-30. Revised 2026-11-28, 2026-11-30, 2026-12-03 and 2026-12-04, when each app's own doors moved to [ADR-0022](../order-plane/0022-order-plane-security.md) and [ADR-0023](../ops-portal/0023-ops-portal-security.md). Revised 2026-12-08: the mock POS reads Key Vault with managed identity, and the order plane reads the orders queue (§1). Revised 2026-12-09: the SQL server's admin is a group holding the deployer and the owner (§1).
- **Deciders:** Project owner

## Context

The system has **two apps** ([architecture](../../architecture/architecture.md)):
- **The order plane** (one Function App): the token endpoint, the webhook, the processor and the admin endpoints.
- **The ops app** (App Service F1): the React page and its backend (BFF). It reads orders through read-only views and changes them only through the order plane's admin endpoints ([ADR-0014](../ops-portal/0014-ops-portal.md)).

Different parties call them: Grab (simulated in Phase 1), people in a browser, the ops app, the owner's laptop, and our own code calling Azure. Picking one mechanism for every hop because it's popular, such as OAuth everywhere, ignores what each party actually supports. Secrets stored in SQL, configuration or code are a common source of leaks.

This ADR holds what both apps share: the rules every door follows and how our code reaches Azure. Each app's own doors have their own ADR:
- **Order plane:** Grab's token and the webhook, the store check, the POS key, the admin endpoints (called by the ops app and the owner's laptop) and the simulator's secret ([ADR-0022](../order-plane/0022-order-plane-security.md)).
- **Ops portal:** sign-in, the BFF, CSRF and roles ([ADR-0023](../ops-portal/0023-ops-portal-security.md)).

**Constraints**

- **Free SQL sleeps**, and resuming takes about a minute ([ADR-0008](0008-zero-cost-hosting.md)). Nothing a caller waits on before an order arrives, such as getting a token, may need SQL. Nothing anonymous may touch SQL.
- **Key Vault has no free tier.** Standard has no monthly fee and charges per operation, but some of its features bill in whole dollars ([ADR-0008](0008-zero-cost-hosting.md#keeping-key-vault-at-cents)).
- **The partners' contracts are fixed.** Grab dictates how it gets a token, and the POS how it's called ([ADR-0022](../order-plane/0022-order-plane-security.md#context)).

## Decision

### The rules

1. **Managed identity inside our Azure; follow the other party's contract at the edges.**
2. **One door, one kind of key.** Each endpoint accepts exactly one kind of credential. Issuer (`iss`) and audience (`aud`) checks stop a valid key for one door from opening another.
3. **Every door does both jobs.** Authentication proves who is calling. Authorization decides what that caller may do there.
4. **Nothing on the order path waits for SQL to prove who someone is.** Credentials live in Key Vault and configuration, and tokens are checked by their signature.

### The doors

| App | Door | Caller | The only key it accepts | Decided in |
|---|---|---|---|---|
| Order plane | Token endpoint | Grab (the simulator in Phase 1) | Client ID and secret | [ADR-0022 §1](../order-plane/0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect) |
| Order plane | Webhook | Grab | Our signed token with scope `food.partner_api` | [ADR-0022 §1](../order-plane/0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect) |
| Order plane | Admin endpoints (re-run, dead-letter re-queue, store setup) and `/health/ready` | The ops app; the owner's laptop | A Microsoft Entra ID access token with the `Orders.Admin` role | [ADR-0022 §4](../order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready) |
| Ops app | Portal pages and API | People's browsers | App Service's session cookie | [ADR-0023](../ops-portal/0023-ops-portal-security.md) |
| Azure resources | SQL, Service Bus, Storage, Key Vault | The order plane and the ops app; the mock POS (Key Vault only) | Managed identity | [§1](#1-our-code--azure-resources-managed-identity) |
| Mock POS | POS API | The processor | The POS customer's API key | [ADR-0022 §3](../order-plane/0022-order-plane-security.md#3-processor--pos-the-poss-contract) |

### Products and services

Three words get mixed up:
- **OAuth 2.0** and **OpenID Connect** are *protocols*: rules for asking for and handing out tokens.
- An **identity provider** is a *role*: whoever checks a person's password and vouches for them.
- **Microsoft Entra ID** (called Azure Active Directory until 2023) is the *product* that plays that role for Microsoft accounts.

| Job | Product or service | Protocol |
|---|---|---|
| Issues Grab's tokens | **Our own code**: an HTTP function in the order plane's Azure Functions app | OAuth 2.0 client credentials, in Grab's JSON variant |
| Signs Grab's tokens; stores client-secret hashes | **Azure Key Vault** (Standard): *Keys* for signing, *Secrets* for the hashes | JWT, RS256 |
| Checks tokens on the webhook and admin endpoints | **Our code**, with **`Microsoft.IdentityModel.JsonWebTokens`** (plus **`Microsoft.IdentityModel.Protocols.OpenIdConnect`** to fetch Entra's public keys) | JWT |
| The portal's sign-in gatekeeper | **Azure App Service Authentication** ("Easy Auth"). It holds no user accounts and hands sign-in to the providers below. It's off by default, and each provider is added explicitly. | Runs the flows below |
| Checks a Microsoft account's password | **Microsoft Entra ID**, through an *app registration* we create (`/.auth/login/aad`) | OpenID Connect |
| Checks a GitHub account's password | **GitHub**, through a **GitHub OAuth App** we register (`/.auth/login/github`) | OAuth 2.0 |
| Gives the ops app an identity with no secret | **Managed identities for Azure resources**, a feature of Entra ID | OAuth 2.0 client credentials |
| Gives the owner's laptop an identity | **Azure CLI** (`az login`) | OAuth 2.0 |
| Defines the `Orders.Admin` role | An **app registration in Entra ID** for the order plane's admin API | — |
| Our code's tokens for SQL, Service Bus, Storage and Key Vault | **Managed identities**, through **`Azure.Identity`** | OAuth 2.0 |

Everything used in Entra ID (app registrations, managed identities, app roles assigned to users and apps, guest users) is in its free tier.

### The flows

**The map: who knocks on which door, and who vouches for them.**

```mermaid
flowchart LR
    U["You, in a browser"]
    L["Owner's laptop<br/>(Azure CLI)"]
    G["Grab simulator<br/>(plays Grab)"]

    subgraph ops ["Ops app: Azure App Service F1"]
        EA["App Service Authentication<br/>(Easy Auth)"]
        OA["Ops app code<br/>(ASP.NET Core BFF + React)"]
    end

    subgraph orders ["Order plane: Azure Functions"]
        TE["Token endpoint"]
        WH["Webhook"]
        AD["Admin endpoints and /health/ready"]
    end

    ENTRA["Microsoft Entra ID"]
    GH["GitHub<br/>(GitHub OAuth App)"]
    KV["Azure Key Vault"]

    U -- "A: sign in, then session cookie" --> EA
    EA -- "who is this person?" --> ENTRA
    EA -- "who is this person?" --> GH
    EA -- "identity headers" --> OA
    OA -- "B: token via managed identity" --> ENTRA
    OA -- "B: Entra token, role Orders.Admin" --> AD
    L -- "az login" --> ENTRA
    L -- "Entra token, role Orders.Admin" --> AD
    G -- "C: client ID and secret" --> TE
    TE -- "sign the token" --> KV
    G -- "C: our token" --> WH
```

Each flow has its own diagram, in the ADR that decides it:
- **Flow A**, signing in to the portal: [ADR-0023](../ops-portal/0023-ops-portal-security.md#flow-a-you-sign-in-to-the-portal-with-a-microsoft-account).
- **Flow B**, the admin re-running an order from the portal: [ADR-0022](../order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready).
- **Flow C**, Grab getting a token and sending an order: [ADR-0022](../order-plane/0022-order-plane-security.md#flow-c-the-grab-simulator-sends-an-order).

### 1. Our code → Azure resources: managed identity

- The order plane and the ops app reach SQL, Service Bus, Storage and Key Vault with managed identity. Configuration holds no passwords or connection strings.
- On Service Bus, the order plane's identity has Data Sender and Data Receiver on the `orders` queue only, never Data Owner. The cost: the processor's scaling works from peek estimates, not exact counts, which suits a demo ([Learn](https://learn.microsoft.com/azure/azure-functions/functions-bindings-service-bus-trigger#scaling-permissions)).
- The mock POS reads only the POS keys from Key Vault, with its own managed identity, to check the keys the processor sends ([ADR-0022 §3](../order-plane/0022-order-plane-security.md#3-processor--pos-the-poss-contract)).
- The SQL server's Entra admin is the group `pos-order-relay-sql-admins`, which holds the deployer and the owner. The deployer applies migrations and creates the apps' users, and the owner can run one-off SQL such as demo data. An app can be an admin through a group ([Learn](https://learn.microsoft.com/azure/azure-sql/database/authentication-aad-service-principal)), and sign-in stays Entra only, with no SQL password.
- Locally, the emulators can't use managed identity, so they use local-only connection strings ([ADR-0009](0009-local-development.md)).

## Options considered

### Option A: Pick each hop's mechanism by fit (chosen)

| Dimension | Assessment |
|---|---|
| Complexity | Medium: four mechanisms (Grab's OAuth dialect, Easy Auth, Entra tokens, managed identity), each in one place |
| Cost | Cents: Key Vault operations only. Entra features used are free. |
| Scalability | Each door scales independently. Adding a platform adds one client entry. |
| Team familiarity | Medium: JWT validation and Easy Auth are new to the developer, and the flows in ADR-0022 and ADR-0023 document them |

**Pros:**
- Each party uses its own contract.
- No shared secrets between our services.
- Nothing on the order path waits for SQL.

**Cons:**
- More concepts to learn than a single mechanism would need.

### Option B: OAuth with Entra ID for every hop, including Grab and the POS

| Dimension | Assessment |
|---|---|
| Complexity | High: a translating endpoint in front of Entra for Grab, and the POS doesn't support it |
| Cost | Free |
| Scalability | Good |
| Team familiarity | Medium |

**Pros:**
- One token issuer.

**Cons:**
- Grab sends a JSON body, while Entra expects a form body.
- Entra requires `scope` to be `{resource}/.default`, and its client IDs are 36 characters long, while Grab allows 32.
- The POS doesn't offer OAuth at all. This would be OAuth for its own sake.

### Option C: Static keys everywhere (function keys, API keys in app settings)

| Dimension | Assessment |
|---|---|
| Complexity | Low |
| Cost | Free |
| Scalability | Poor: every key must be stored, shared and rotated |
| Team familiarity | High |

**Pros:**
- The simplest to build.

**Cons:**
- Keys leak through configuration and logs.
- The order plane can't tell callers apart.
- It isn't Grab's contract.

### Other alternatives

Alternatives for a single door are in [ADR-0022](../order-plane/0022-order-plane-security.md#other-alternatives) and [ADR-0023](../ops-portal/0023-ops-portal-security.md#other-alternatives).

## Trade-off analysis

Option A costs more concepts than a single mechanism, but every concept sits at exactly one door and matches what the caller supports. Option B looks uniform but needs translation layers for Grab and doesn't work for the POS at all. Option C is easy to build but spreads shared secrets, and it can't tell callers apart. The deciding constraint is rule 4: nothing on the order path may wait for a sleeping database. That rules out every credential store in SQL.

## Consequences

- **Easier:** No hop between our own services needs a password, connection string or key. The secrets we do store are all in Key Vault: the POS customers' keys, the simulator's client secret, and the portal's two sign-in client secrets.
- **Harder:** four mechanisms to learn instead of one, though each sits at exactly one door.
- **Revisit when:** support staff join ([ADR-0023 §2](../ops-portal/0023-ops-portal-security.md#2-roles-in-the-portal)), or a real Grab connection goes live ([ADR-0022 §6](../order-plane/0022-order-plane-security.md#6-recorded-not-built)).

## Action items

None of its own. Each door's setup is an action item in the ADR that decides it.

## Sources

- Microsoft identity platform, client credentials flow: https://learn.microsoft.com/entra/identity-platform/v2-oauth2-client-creds-grant-flow
- Microsoft identity platform, scopes and `.default`: https://learn.microsoft.com/entra/identity-platform/scopes-oidc
