# CLAUDE.md: ops portal

Rules for code in `ops-portal/`. The reasons are in [ADR-0027](../docs/adr/ops-portal/0027-ops-portal-code-structure.md). The root [CLAUDE.md](../CLAUDE.md) still applies.

## Architecture: controller → service → repository

```mermaid
flowchart LR
    MW["Middleware<br/>who is this, which role"] --> CT["Controllers<br/>HTTP in, HTTP out"]
    CT --> SV["Services<br/>one per part of the page"]
    SV --> RE["Repositories<br/>all SQL"]
    RE --> DB[("Relay DB<br/>ops views")]
```

## Rules

1. **Folders are named after what they hold:** `Middleware/`, `Controllers/`, `Services/`, `Repositories/` and `Models/`. They appear with their first file. **Any other folder appears when it has a second file.**
2. **A controller holds no logic.** It reads the request, calls one service through its interface, and returns the result. Routes sit under `/api`.
3. **One service per part of the page.** It asks the repository, masks what the role mustn't see, adds the catalog's words, and builds the reply. It gets the signed-in person as a plain value, never the headers: the scoped `SignedInUser` that middleware sets once per request, never a method parameter.
4. **Services and repositories have interfaces**, next to their class, so each layer is tested with a fake of the one below. The masker and the catalog lookup have none: they're pure, and tested as themselves.
5. **SQL lives only in `Repositories/`**, one repository per database. It only reads the `ops` views and function. Methods are named after what the page asks, such as `GetOrderListAsync`, never a generic repository.
6. **The portal never changes the relay database's schema.** A column it needs comes from an order plane migration first.
7. **Every `/api` route needs a signed-in person,** set once for all of `/api`. A route that needs a role says so, such as `[Authorize(Roles = "Admin")]`.
8. **Every error is Problem Details JSON.** The browser never gets a stack trace or exception text.
9. **`Program.cs` is the only place that names the real classes.** The `DbContext`, repositories and services live per request; the masker and the catalog lookup live for the whole app.
10. **Every response body is a DTO in `Models/`**, named with `Dto`.
11. **Tests:** services get unit tests with fakes. The API gets in-memory tests in `OpsPortal.ApiTests`, run as Production, through the real pipeline. The identity handler is never swapped out in a test.
