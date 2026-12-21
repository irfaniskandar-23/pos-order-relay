# CLAUDE.md: ops portal

Rules for code in `ops-portal/`. The reasons are in [ADR-0027](../docs/adr/ops-portal/0027-ops-portal-code-structure.md) for the API and [ADR-0028](../docs/adr/ops-portal/0028-ops-portal-react-page.md) for the React page. The root [CLAUDE.md](../CLAUDE.md) still applies.

# The API (`src/OpsPortal.Api`)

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
5. **SQL lives only in `Repositories/`.** Relay reads use the `ops` views and function. The portal's database has separate repositories for audit entries and Assistant history. Methods are named after what the page asks, such as `GetOrderListAsync`, never a generic repository.
6. **The portal never changes the relay database's schema.** A column it needs comes from an order plane migration first.
7. **Every `/api` route needs a signed-in person,** set once for all of `/api`. A route that needs a role says so, such as `[Authorize(Roles = "Admin")]`.
8. **Every error is Problem Details JSON.** The browser never gets a stack trace or exception text.
9. **`Program.cs` is the only place that names the real classes.** The `DbContext`, repositories and services live per request; the masker and the catalog lookup live for the whole app.
10. **Every response body is a DTO in `Models/`**, named with `Dto`.
11. **Tests:** services get unit tests with fakes. The API gets in-memory tests in `OpsPortal.ApiTests`, run as Production, through the real pipeline. The identity handler is never swapped out in a test.
12. **A new or changed route updates [the Postman collection](postman/ops-portal.postman_collection.json)** in the same commit: one folder per controller, never a second collection.

# The React page (`src/web`)

## Architecture: screen → hook → api

```mermaid
flowchart LR
    AP["App.tsx<br/>/api/me picks the screen"] --> SC["screens/<br/>one per whole screen"]
    SC --> CO["components/<br/>draw from props"]
    SC --> HO["hooks/<br/>what to fetch, and when"]
    HO --> API["api/<br/>typed client, the only URLs"]
    API --> BE["The API<br/>/api/..."]
```

## Rules

1. **Folders are named after what they hold:** `screens/`, `components/`, `hooks/` and `api/`. They appear with their first file. **Any other folder appears when it has a second file.**
2. **A screen holds no logic.** It calls the hooks it needs and passes their results to components.
3. **A component only draws, from its props.** It never calls a hook that fetches, and never imports `api/`.
4. **Only hooks use `api/`.** Every call goes through `useApi`: once after the first draw, again only when its input changes or on Refresh. No polling, no retries, no refetch on returning to the tab.
5. **Filters and the open order live in the URL**, through `useFilters`. The open order is `order=<platform>/<platformOrderId>`.
6. **API types are generated from `OpsPortal.Api.json`, never written by hand.** A change to a DTO is made in C# first.
7. **The frontend stays thin.** Filtering, counting, masking and role checks stay in the API ([ADR-0014 §1](../docs/adr/ops-portal/0014-ops-portal.md#1-a-separate-app-on-the-free-app-service-f1-plan)).
8. **`dotnet build` builds the page too.** ESLint, React's hook rules, Prettier and TypeScript all fail it. `wwwroot` is build output and is never committed.
9. **Code style:** [React code style](../.claude/rules/react-code-style.md).
10. **Every part comes from shadcn/ui,** added with `npx shadcn add <name>` (the pinned CLI, never `@latest`) into `components/ui/` ([ADR-0028 §9](../docs/adr/ops-portal/0028-ops-portal-react-page.md#9-the-look-and-every-part-come-from-shadcnui)). `components/ui/` and `lib/utils.ts` are its code: leave them where the CLI writes them, and the code style doesn't apply to them.
11. **No React tests yet.** They come after the page's code ([Q10](../docs/open-questions.md#to-decide)).
