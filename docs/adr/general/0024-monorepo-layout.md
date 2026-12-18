# ADR-0024: Monorepo layout: folders by product, shared contracts, and a reference check

- **Status:** Accepted
- **Date:** 2026-12-03. Revised 2026-12-04: §4 gains rules for tests, `aspire/` and the other simulators. Revised 2026-12-05: §4 gains the rule for `infra/`. Revised 2026-12-11: the ops portal's code structure is decided in ADR-0027. Revised 2026-12-12: the ops portal's test project is named. Revised 2026-12-13: the error catalog is `shared/ErrorCatalog` (§1, §3). Revised 2026-12-14: the platform codes are `shared/Platforms` (§1, §3), and `SafeFields` keys its lists by them (§3). Revised 2026-12-15: the portal API may reference its React page (§4). Revised 2026-12-16: the portal API's Postman collection is `ops-portal/postman/` (§1). Revised 2026-12-17: `simulators/DemoData` writes the demo day (§1, §4). Revised 2026-12-18: each catalog entry names the statuses its code can explain, and the order plane's unit tests check them (§3). Revised again 2026-12-18: `simulators/GrabOrders` also holds the demo stores, which the Grab simulator and the demo day share (§1).
- **Deciders:** Project owner

## Context

One repository holds:
- the two products, the order plane and the ops portal;
- the stand-ins for the parties the order plane talks to, which are Grab and the POS;
- the local tooling (Aspire);
- the Bicep templates.

The products talk through three contracts and nothing else ([how the two products talk](../../architecture/architecture.md#how-the-two-products-talk)). If one product references the other's project, it pulls in that whole app and every package the app depends on. It can then call the other product's internals directly, and the contracts break without anyone noticing.

**Constraints**
- One developer, working with Claude Code, which reads the repository's `CLAUDE.md` files.
- Demo scale ([ADR-0008](0008-zero-cost-hosting.md)): no more projects than the boundaries need.
- We are the POS company ([PRD](../../product/prd.md)), so the same owner owns both sides of every contract in this repository.

## Decision

### 1. Top-level folders by what the code belongs to

| What it belongs to | Folders |
|---|---|
| One of our products | `order-plane/`, `ops-portal/` |
| The glue between them | `shared/`, `aspire/`, `infra/` |
| A stand-in for a party we talk to | `simulators/` |

```
pos-order-relay/
├── order-plane/
│   ├── src/OrderPlane.Functions/      the Function App (deployed)
│   └── tests/OrderPlane.UnitTests/, OrderPlane.IntegrationTests/
├── ops-portal/
│   ├── src/OpsPortal.Api/             the BFF; also serves the page (deployed)
│   ├── src/web/                       the React + TypeScript page
│   ├── tests/OpsPortal.ApiTests/      the API, run in memory (ADR-0027 §7)
│   └── postman/                       the API's Postman collection, for calls by hand
├── simulators/
│   ├── GrabSimulator/                 console tool, never deployed
│   ├── GrabOrders/                    the one Grab order builder and the demo stores (library)
│   ├── DemoData/                      console tool that writes the demo day, never deployed
│   ├── MockPos/                       minimal API (deployed)
│   └── demo.ps1
├── shared/
│   ├── ServiceDefaults/               OpenTelemetry and health checks
│   ├── SafeFields/                    each platform's fields that are safe to show
│   ├── ErrorCatalog/                  each reason code's words for support staff
│   ├── Platforms/                     the delivery platforms' codes and names
│   ├── AdminApi/                      the admin endpoint's request and response records
│   └── PosApi/                        the POS API's request and response records
├── aspire/
│   ├── AppHost/                       aspire run
│   └── ScenarioTests/                 S1–S10, which span both products
├── infra/                             main.bicep, compiled by Infra.csproj; bootstrap.ps1
└── docs/
```

There's one solution file at the root, so a single `dotnet build` builds and checks everything.

### 2. One project per app, split only for a reference

Each app is one project, and its code is organized in folders. An app gets a second project only when something outside it must reference part of it. How the code inside each app is organized is decided before its first feature: for the order plane in [ADR-0026](../order-plane/0026-order-plane-code-structure.md), and for the ops portal in [ADR-0027](../ops-portal/0027-ops-portal-code-structure.md).

### 3. Code two projects need goes into a small project of its own

**If two projects need to reference the same code, consider moving it into its own small project under `shared/`.** Four guards keep `shared/` from becoming a junk drawer:
1. If both projects are in the same top-level folder, the shared code stays in that folder.
2. Each shared project does one job, so there's no `Common` or `Utils`.
3. `shared/` never references a product project.
4. Share knowledge, never a product's internals. The portal re-runs orders through the admin endpoint, so the order plane's outbox code isn't shared with it.

**`shared/` holds only code that deployed apps use.** Code shared only by tests and stand-ins lives with the stand-ins. That's why the Grab order builder is `simulators/GrabOrders`.

| Shared project | Used by | Why it's shared |
|---|---|---|
| `ServiceDefaults` | Every app | Telemetry and health checks, set up once ([ADR-0009](0009-local-development.md)) |
| `SafeFields` | The ops portal's masker | Only the masker uses the lists, so the portal doesn't have to reference order-plane code ([ADR-0014 §5](../ops-portal/0014-ops-portal.md#5-masking-on-the-server-with-an-allow-list-per-platform)) |
| `ErrorCatalog` | `OpsPortal.Api`, and the order plane's unit tests | The order plane produces the reason codes and the portal shows their words, and offers each reason only with the statuses it can explain. Unit tests fail if a code in `ReasonCodes` has no entry ([PRD CAT-3](../../product/prd.md#75-error-catalog)), or if an entry's statuses aren't the ones the order plane's rules give its code, so the order plane's app code never references the catalog. |
| `Platforms` | `OpsPortal.Api`, `SafeFields` | The portal turns the platform code in a URL into a known platform, by the exact, case-sensitive code ([ADR-0007](../order-plane/0007-platform-adapters.md)). The order plane's platform adapters name the same codes. `SafeFields` keys each list by platform. |
| `AdminApi` | `OrderPlane.Functions`, `OpsPortal.Api` | If a field is renamed, the build fails in whichever app didn't follow |
| `PosApi` | `OrderPlane.Functions`, `MockPos` | The POS API is our own company's, with one contract for every customer. The mock stands in for it. |

### 4. A reference check in CI

The check fails if a project breaks these rules:
- App code (`*/src/`, `simulators/MockPos`) references only `shared/`. The one exception: the portal API references its React page, `ops-portal/src/web/`, which references no project ([ADR-0028 §2](../ops-portal/0028-ops-portal-react-page.md#2-the-page-is-a-javascript-project-in-the-solution-and-publish-puts-it-in-wwwroot)).
- Tests reference their own product's `src/`, `shared/` and `simulators/`.
- The other simulators (`GrabSimulator`, `GrabOrders`, `DemoData`) reference only `shared/` and `simulators/`.
- `shared/` references no project outside `shared/`.
- `aspire/` may reference any project, because the AppHost starts the apps and the scenario tests start the AppHost. Nothing outside `aspire/` references it.
- `infra/` references no project. Its one project only compiles the Bicep, so the build checks it ([ADR-0025 §1](0025-ci-cd-and-deployment.md#1-what-every-pull-request-checks)).
- `order-plane/` and `ops-portal/` never reference each other.
- A project in a folder these rules don't cover fails the check, until a rule is added here.

The repository's root `CLAUDE.md` states the same rules, so they guide placement before the check enforces it.

## Options considered

### Option A: Folders by product, with shared contracts in small projects (chosen)

| Dimension | Assessment |
|---|---|
| Complexity | Low: six top-level folders and one reference check |
| Cost | None |
| Scalability | A new platform adds an adapter and a list in `SafeFields`. A new product adds a folder. |
| Team familiarity | High: plain folders and project references |

**Pros:**
- A reviewer sees the two products, and what each one ships, from the folder names.
- A reference across products fails the build.
- Each product folder can hold its own `CLAUDE.md` next to its code.

**Cons:**
- Grab knowledge sits in two places: its adapter in `order-plane/`, and its safe fields in `shared/SafeFields`.
- A change to a shared contract redeploys both apps that use it.

### Option B: Folders by file type (`src/`, `tests/`, `tools/`)

| Dimension | Assessment |
|---|---|
| Complexity | Low |
| Cost | None |
| Scalability | Fine for one product, but blurs two |
| Team familiarity | High: the usual .NET layout |

**Pros:**
- The layout most .NET developers expect.

**Cons:**
- Nothing shows where one product ends. A reference from the portal into the order plane looks like any other reference.

### Option C: One repository per product

| Dimension | Assessment |
|---|---|
| Complexity | High: the shared contracts become versioned packages |
| Cost | None |
| Scalability | Suits separate teams |
| Team familiarity | Medium |

**Pros:**
- Each product builds and deploys on its own.

**Cons:**
- The three contracts need publishing and versioning. The Aspire AppHost and the scenario tests need both products in one place.

### Other alternatives

| Option | Why not |
|---|---|
| An `OrderPlane.Adapters` project that the portal references for the safe fields | The order plane's code never uses the lists. Only the masker does, so they moved to `shared/SafeFields`, and the order plane stays one project. |
| The portal referencing `OrderPlane.Functions` | It would pull in the whole Function App (the Functions worker, the Service Bus SDK and the triggers) and expose its internals |
| One `Shared` or `Common` project for everything shared | It grows until everything depends on everything (guard 2) |
| The Grab order builder in `shared/` | Fake-data code would sit next to code that ships, and a deployed app could reference it by mistake |
| The Grab order builder inside the simulator console | Every test would pull in the console's Key Vault and sign-in packages ([ADR-0022 §5](../order-plane/0022-order-plane-security.md#5-the-simulators-secret)) |
| Each app keeping its own copy of the admin records | The copies drift, and a mismatch shows only at run time. That suits APIs owned by different teams, not this one. |
| Separate copies of the POS records, so the mock is an independent check | This assumed the POS belongs to another company. It's our own API, so one owner owns both sides. |

## Trade-off analysis

Option B is familiar, but it hides the boundary this design depends on: two products and three contracts. Option C makes the boundary hard, but it charges for that with package publishing and split tooling, which a single developer doesn't need. Option A makes the boundary visible in the folders and checked in CI, at the cost of a few small contract projects. The share-or-copy question has one answer here: share the contract when the same owner owns both sides and ships them together, which is true for every contract in this repository.

## Consequences

- **Easier:**
  - What ships as each product is exactly what's in its `src/` folder.
  - A renamed field in a shared contract fails the build, not the demo.
- **Harder:**
  - Changing a platform's adapter means checking its list in `shared/SafeFields` in the same pull request. Forgetting is safe, because an unlisted field stays masked.
  - A contract change redeploys both apps that use it.
- **Revisit when:** another team takes over one of the products, or a second POS is integrated. Either one makes the contracts worth versioning.

## Action items

1. [ ] Scaffold the folders, projects and root solution in M0.
2. [ ] Add the reference check to CI in M0.
3. [ ] Write the root `CLAUDE.md` with these rules, plus "every design decision follows the ADRs".
4. [x] Decide the code structure inside each app before its first feature: the order plane's is [ADR-0026](../order-plane/0026-order-plane-code-structure.md), and the ops portal's is [ADR-0027](../ops-portal/0027-ops-portal-code-structure.md).
