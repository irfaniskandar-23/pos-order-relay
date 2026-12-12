# The ops portal API's sign-in check

**Milestone:** [M3 Ops portal](../../../product/prd.md#phase-1-milestones). **Chosen by the owner, 2026-12-12:** Q9 is answered with a pretend person in `appsettings.Development.json`, and `GET /api/me` is the first `/api` route. The [skeleton](2026-12-12-ops-portal-api-skeleton-design.md) came first.

## Why

The ops API must refuse anyone without an identity ([ADR-0023 §1](../../../adr/ops-portal/0023-ops-portal-security.md#1-people--ops-portal-sign-in-bff-and-csrf)), and give each signed-in person a role ([ADR-0023 §2](../../../adr/ops-portal/0023-ops-portal-security.md#2-roles-in-the-portal)). In Azure the identity comes from App Service's sign-in. On a laptop there's no App Service, so something must stand in for it, or the developer can't use the API at all.

## Goals

- **No identity, no data:** any `/api` request without one gets `401`, as Problem Details.
- **In Azure:** the identity comes from the `X-MS-CLIENT-PRINCIPAL` header, trusted only while `WEBSITE_AUTH_ENABLED` is `True`. Otherwise anyone could send a fake one.
- **On a laptop:** a pretend person, `DevSignIn:UserId` in `appsettings.Development.json`. Switching between admin, reviewer and signed out is one edit, with no restart.
- **Roles:** an ID in `Access:AdminUserIds` is Admin, and anyone else is Reviewer. If `Access:AllowPublicReviewers` is `false`, anyone who isn't an admin gets `403`.
- **`GET /api/me`** returns the signed-in person's ID and role, for React's admin-only button and for finding the owner's ID in Azure.

## Not in this pull request

| Topic | Where it goes |
|---|---|
| Switching App Service's sign-in on in Azure: the Entra app, the secret, Bicep | Later in M3 |
| The CSRF check | M4, with the first state-changing request |
| The database and the orders endpoints | The next pull requests |

## Design

### Where the user ID comes from

The handler, `Middleware/EasyAuthHandler.cs`, is the only code that knows the environment.

| Running as | The ID comes from | The ID looks like |
|---|---|---|
| Development | `DevSignIn:UserId` | `dev-admin` |
| Anything else, while `WEBSITE_AUTH_ENABLED` is `True` | `X-MS-CLIENT-PRINCIPAL`, decoded ([Learn](https://learn.microsoft.com/azure/app-service/configure-authentication-user-identities#decode-the-client-principal-header)) | `aad\|<directory-id>\|<object-id>` ([ADR-0023 §2](../../../adr/ops-portal/0023-ops-portal-security.md#2-roles-in-the-portal)) |
| Anything else | Nowhere: the header is ignored | — |

- **The directory ID and the object ID are claims in the header.** Their claim names depend on App Service's claims mapping, which needs the token store ([Learn](https://learn.microsoft.com/azure/app-service/configure-authentication-user-identities#framework-specific-alternatives), [Q23](../../../open-questions.md)). The handler accepts both the short names (`tid`, `oid`) and the mapped ones (`http://schemas.microsoft.com/identity/claims/tenantid` and `…/objectidentifier`). Which one Azure sends is checked when sign-in is switched on (V7).
- **No ID means an anonymous request**, never an error. **A header that can't be read**, or that lacks either claim, fails sign-in: `401`.
- **`WEBSITE_AUTH_ENABLED` is compared ignoring case**, because Learn doesn't say how it's spelled ([Learn](https://learn.microsoft.com/azure/app-service/reference-app-settings#authentication-and-authorization)).
- **Settings are read on each request**, so saving `appsettings.Development.json` changes the pretend person straight away.

### The lock

- **`MapControllers()` requires the `PortalUser` policy**, so every controller, and so every `/api` route, is locked in one place. The policy needs the role Admin or Reviewer.
- An anonymous request gets `401`, and a signed-in person with no role gets `403`. Both get a Problem Details body from the skeleton's status code pages.
- `/`, `/alive` and unknown routes stay as they are.

### `GET /api/me`

```json
{ "userId": "aad|<directory-id>|<object-id>", "role": "Admin" }
```

- `MeController` returns `MeDto` straight from the signed-in person. It has no service, because there's nothing to look up.

### Settings

| Setting | `appsettings.json` | `appsettings.Development.json` |
|---|---|---|
| `Access:AdminUserIds` | `[]` | `["dev-admin"]` |
| `Access:AllowPublicReviewers` | `true` | — |
| `DevSignIn:UserId` | — | `dev-admin` |

In Azure the admin's real ID is added as an app setting when sign-in is switched on. Until then the deployed API answers `401` to every `/api` request, as ADR-0023 decided.

### Tests

API tests in `OpsPortal.ApiTests`, through the real handler:

| Test | Expected |
|---|---|
| No identity | `401`, Problem Details |
| An admin's header | `200`, their ID and `Admin` |
| Anyone else's header | `200`, their ID and `Reviewer` |
| A header with the short claim names | Signed in, same ID |
| A header while `WEBSITE_AUTH_ENABLED` isn't `True` | `401` |
| A header that isn't Base64 JSON | `401` |
| A non-admin while `AllowPublicReviewers` is `false` | `403` |
| Development, with `DevSignIn:UserId` set | `200`, the pretend person |
| Development, with a header but no `DevSignIn:UserId` | `401`: the header is ignored on a laptop |
| `/` with no identity | `200` |

The skeleton's throwing-route test now sends an identity, because the route sits behind the lock.

### Docs

- **ADR-0023:** §1 records how sign-in works on a laptop, §2 says the owner finds their ID at `/api/me`, and action item 1 is ticked.
- **ADR-0027:** §3 drops "Q9", action item 3 is ticked, and §1 says the five pattern folders appear with their first file.
- **[open-questions.md](../../../open-questions.md):** Q9 is removed, Q23 no longer says ADR-0023 needs `/.auth/me`, and V7 is added.
- **[developer-experience.md](../../../engineering/developer-experience.md):** how to sign in as admin, reviewer or nobody on a laptop.
