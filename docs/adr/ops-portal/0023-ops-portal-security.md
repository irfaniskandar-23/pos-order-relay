# ADR-0023: Ops portal security: sign-in, BFF, CSRF and roles

- **Status:** Accepted
- **Date:** 2026-12-03. Split from [ADR-0010](../general/0010-security-boundaries.md), where these decisions were made on 2026-11-28. Revised 2026-12-11: the ops API refuses requests without an identity, and the sign-in flow is named as Microsoft names it. Revised 2026-12-12: sign-in is Microsoft accounts only; how sign-in works on a laptop, and when the identity headers are trusted (§1); how sign-in is set up, the token store, and how the admin ID reaches Azure (§1, §2). Revised 2026-12-15: how sign-out works (§1), and support sees masked data (§2).
- **Deciders:** Project owner

## Context

The ops portal has one door: people's browsers, for its pages and its API. How the portal is built is in [ADR-0014](0014-ops-portal.md). The rules every door follows and how the ops app reaches Azure are shared with the order plane, and live in [ADR-0010](../general/0010-security-boundaries.md). The order plane owns the door the ops app calls for re-runs, so how that call is checked is in [ADR-0022 §4](../order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready).

**Constraints**

- **The portal is public for now** ([PRD ACC-1 and ACC-2](../../product/prd.md#74-access-and-roles)). Anyone with a Microsoft account can sign in as a read-only reviewer.
- **Nothing anonymous may touch SQL**, because the free database's wakes are shared with order ingestion ([ADR-0008](../general/0008-zero-cost-hosting.md)).
- **The portal shows order text that came from outside**, so a script could end up injected into the page.

## Decision

### Flow A: you sign in to the portal with a Microsoft account

```mermaid
sequenceDiagram
    autonumber
    actor U as You (browser)
    participant EA as App Service Authentication<br/>(Easy Auth, in front of the ops app)
    participant ME as Microsoft Entra ID
    participant OA as Ops app code<br/>(ASP.NET Core)

    U->>EA: Open the portal
    EA->>OA: Not signed in, but anonymous requests are allowed
    OA-->>U: Landing page with "Sign in with Microsoft" (a link to /.auth/login/aad)
    U->>EA: GET /.auth/login/aad
    EA-->>U: Redirect to Entra ID, naming our app registration<br/>and the callback /.auth/login/aad/callback
    U->>ME: Type your e-mail address and password, or use MFA or a passkey
    Note over U,ME: Microsoft checks the password. Our app never sees it.
    ME-->>U: First time only: a consent screen
    ME-->>U: Back to /.auth/login/aad/callback with a one-time code and an ID token
    U->>EA: The browser delivers them
    EA->>ME: Server to server: swap the code for tokens,<br/>proving itself with our app registration's client secret
    ME-->>EA: Signed tokens. The ID token says who you are: tid, oid, name, e-mail
    EA->>EA: Check signature, issuer, audience and expiry
    EA-->>U: Set the session cookie (AppServiceAuthSession, HttpOnly), redirect to the portal
    U->>EA: GET /api/orders (the browser attaches the cookie)
    EA->>OA: Forward with X-MS-CLIENT-PRINCIPAL headers (provider aad, tid, oid, name)
    OA->>OA: Authorization: is aad|tid|oid in Access:AdminUserIds?<br/>Yes: admin. No: reviewer (read-only, masked)
    OA-->>U: The orders
```

Steps 4 to 14 are **authentication**, done by App Service Authentication and Entra ID; our code never takes part. Steps 15 to 18 happen on every request after that. Step 17 is **authorization**, and that is our code's only job.

### 1. People → ops portal: sign-in, BFF and CSRF

**Sign-in**

- **App Service Authentication** handles sign-in for the ops app (Flow A). It's off by default, and one provider is added: **Microsoft Entra ID** (`/.auth/login/aad`), through an app registration whose supported account types are *any Microsoft Entra directory and personal Microsoft accounts*, because the portal is public for now.
- **The provider gives App Service a client ID and client secret.**
  - `infra/secrets.ps1 -Action SignIn` creates the app registration once and keeps the secret in Key Vault. The client ID is the GitHub variable `OPS_PORTAL_SIGN_IN_CLIENT_ID`, and Bicep switches sign-in on only once it's set.
  - The secret is an app setting that points at Key Vault through a Key Vault reference, so its value lives only in Key Vault.
  - With a client secret, App Service uses the hybrid flow (`response_type=code id_token`) and swaps the one-time code for tokens server to server. Without one, it falls back to the implicit flow, which Microsoft doesn't recommend ([Learn: client type and OAuth flow](https://learn.microsoft.com/azure/app-service/overview-authentication-authorization#client-type-and-oauth-flow-behavior)).
- **The token store stays off.** Our code reads only the identity headers, and with the store on, `/.auth/me` would hand the sign-in tokens to any script in the page ([Learn](https://learn.microsoft.com/azure/app-service/configure-authentication-oauth-tokens#retrieve-tokens-in-app-code)).
- **Identity reaches our code as headers** that App Service adds (`X-MS-CLIENT-PRINCIPAL` and related). App Service strips copies of those headers sent from outside. In local tests, the test sets them.
- **The headers are trusted only while App Service's sign-in is on**, which App Service reports in the read-only `WEBSITE_AUTH_ENABLED` setting ([Learn](https://learn.microsoft.com/azure/app-service/reference-app-settings#authentication-and-authorization)). While it's off, nothing strips the headers, so anyone could send fake ones.
- **On a laptop, a pretend person signs in.** When the portal runs as Development, the handler takes the user ID from `DevSignIn:UserId` in `appsettings.Development.json` and ignores the headers. That's the only place the code checks the environment, so roles, the lock and masking run the same code as in Azure. Azure runs as Production, which never loads that file.
- **Anonymous visitors see only a landing page.** No anonymous endpoint touches SQL ([ADR-0008](../general/0008-zero-cost-hosting.md)). Its sign-in button links to `/.auth/login/aad?post_login_redirect_uri=/`.
- **Sign-out is a link, and nothing is built for it.** The account menu links to `/.auth/logout?post_logout_redirect_uri=/`. App Service clears its session cookie, signs the person out of Microsoft Entra too, and returns them to the landing page ([Learn: sign out of a session](https://learn.microsoft.com/azure/app-service/configure-authentication-customize-sign-in-out#sign-out-of-a-session)).
- **The ops API is locked by default.** It answers `401` to any data request without the identity headers, so a deployed portal shows no orders until sign-in is switched on.

**BFF**

- **The browser holds only App Service's HttpOnly session cookie.** React holds no tokens, and only the ops app's backend makes calls that need credentials (to SQL and to the order plane).
- A script injected into the page can't read the cookie, so it can't steal a session. This matters because the portal shows order text that came from outside.

**CSRF.** The browser sends the cookie automatically, even on a request another website starts. Four layers stop such forged requests:

1. **App Service's built-in check** rejects a cookie-authenticated POST whose `Origin` or `Referer` is missing or not on the approved list.
2. **State changes are POST only, never GET.** A link, a preview or a crawler can fire a GET.
3. **Our middleware rejects any state-changing request whose `Sec-Fetch-Site` isn't `same-origin`** (403). The browser writes that header, and pages can't change it.
4. **The session cookie's `SameSite` setting.** The value App Service sets is checked when the ops app is built ([V6](../../open-questions.md)).

The confirmation card for a re-run doesn't protect against CSRF, because a forged request never shows the page.

### 2. Roles in the portal

- **Admin:** only the owner's account in Phase 1.
- **Reviewer:** everyone else who signs in. Read-only, with personal data masked.
- **Support:** stays in the role model, with nobody assigned in Phase 1. It sees masked data, like a reviewer ([ADR-0014 §5](0014-ops-portal.md#5-masking-on-the-server-with-an-allow-list-per-platform)).
- **Users are identified by the ID their provider owns, never by e-mail or name.** That's the directory ID plus the object ID. The portal accepts any Microsoft directory, and anyone can create a directory and put any e-mail address on a user in it, so "admin = this e-mail" could be spoofed.
- **Roles are app settings, not a table.** A role check makes no database call, so it never wakes the database. The owner gets their ID by signing in once and opening `/api/me`, and saves it as the GitHub variable `OPS_PORTAL_ADMIN_USER_ID`, which Bicep sets as `Access__AdminUserIds__0`.

  ```
  Access:AdminUserIds          ["aad|<directory-id>|<object-id>"]
  Access:AllowPublicReviewers  true
  ```

**Later: company accounts only.** This is a settings change and one deploy:

1. In Entra, set the portal's supported account types to "this directory only".
2. Point App Service's Microsoft provider at that directory.
3. Set `AllowPublicReviewers` to `false`, so outsiders who are already signed in lose access straight away.
4. Update the admin entry if the owner's ID is different in that directory.

## Options considered

### Option A: App Service sign-in in front of a BFF, with roles in app settings (chosen)

| Dimension | Assessment |
|---|---|
| Complexity | Low: sign-in is configuration, and our code checks roles and one CSRF header |
| Cost | Free: App Service Authentication comes with App Service, and the Entra features used are in its free tier |
| Scalability | Moving to company accounts only is a settings change and one deploy (§2) |
| Team familiarity | Medium: App Service Authentication is new to the developer, and Flow A documents it |

**Pros:**
- Our code never sees a password or holds a token.
- A script injected into the page can't steal a session.
- A role check never wakes the database.

**Cons:**
- App Service Authentication runs only in Azure, so local runs and tests have to stand in for it (§1).

### Other alternatives

| Option | Why not |
|---|---|
| Tokens held by the browser | A script on the page could steal them. The BFF keeps every token on the server. |
| Identifying the admin by e-mail | Can be spoofed in an app open to any Microsoft directory |
| A role table in the ops database | There's one admin, and a table would wake the database on every role check |
| GitHub sign-in as a second provider | A second app to register, a second secret in Key Vault and a second ID format in the role settings. Personal Microsoft accounts are already accepted and free to create, so nobody is shut out. |
| Company accounts only, from the start | Deferred. The portfolio demo needs self-serve read-only access, and the switch is a settings change (§2). |

## Trade-off analysis

Sign-in is the riskiest code to write and the easiest to configure, so App Service does it, and our code keeps only the job that's ours: deciding what a signed-in person may do. Keeping every token on the server means a script injected through order text can't steal a session. Keeping roles in app settings means a role check never wakes the database.

## Consequences

- **Easier:**
  - Our code never handles passwords or tokens.
  - Shutting reviewers out, or allowing company accounts only, is a settings change.
- **Harder:** sign-in can't run on a laptop the way it does in Azure, so a pretend person stands in (§1).
- **Revisit when:** support staff join (Entra app roles replace `AdminUserIds`).

## Action items

1. [x] Decide how sign-in works when the portal runs on a laptop (§1).
2. [ ] Check App Service's `SameSite` setting when the ops app is built ([V6](../../open-questions.md)).

## Sources

- App Service authentication, providers, flows and CSRF mitigation: https://learn.microsoft.com/azure/app-service/overview-authentication-authorization
- App Service sign-in with Microsoft Entra: https://learn.microsoft.com/azure/app-service/configure-authentication-provider-aad
