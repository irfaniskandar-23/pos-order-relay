# Inception log

The design phase was a series of conversations between the developer and Claude (Claude Code, using the Superpowers `brainstorming` skill and, for the final restructure, the engineering and product-management plugins). The raw transcripts aren't kept in the repo, because they're long and mix in private context. This log keeps what matters: what was decided, and where the human changed the AI's direction.

## Outcome

- Problem, scope, requirements and phases: [PRD](../product/prd.md)
- Acceptance criteria: [PRD §8](../product/prd.md#8-acceptance-scenarios)
- System shape: [architecture.md](../architecture/architecture.md)
- Decisions: [ADRs](../adr/README.md)
- Still open: [open-questions.md](../open-questions.md)

## 2026-10-30: the first design

| Topic | What was on the table | Human's decision | Recorded in |
|---|---|---|---|
| Scope | The AI explored growing the design into event-driven fan-out | Keep it a message-queue project | [ADR-0003 §1](../adr/order-plane/0003-order-plane.md#1-scope-one-queue-one-consumer) |
| Authentication | The human asked whether to standardise on OAuth for every hop | Choose each hop's mechanism by fit, not popularity | [ADR-0010](../adr/general/0010-security-boundaries.md) |
| POS keys | The AI treated per-customer API keys as a weakness | The POS API is public, so its API keys are its contract and fit the purpose | [ADR-0022 §3](../adr/order-plane/0022-order-plane-security.md#3-processor--pos-the-poss-contract) |
| Success criteria | The AI included deadline auto-cancel and reconciliation | Drop both from scope (reconciliation came back later in a narrower form) | [PRD §5](../product/prd.md#5-non-goals-and-guardrails) |
| AI workflow | The AI compared only the four frameworks the human had named | Survey more widely before deciding (12 frameworks) | [ADR-0000](../adr/general/0000-ai-development-workflow.md) |
| Hosting cost | The AI recommended about $5 to $12 a month for always-on SQL and warm Functions | Run at about $0 on free tiers | [ADR-0008](../adr/general/0008-zero-cost-hosting.md) |
| Demo | The AI suggested deploying only before interviews | Keep the system live all the time | [ADR-0008](../adr/general/0008-zero-cost-hosting.md) |
| Ingest flow | The AI proposed replying after the queue send, to suit free SQL's sleep | Keep the transactional outbox, and handle the sleep with retries and a warm-up | [ADR-0003](../adr/order-plane/0003-order-plane.md#options-considered) |
| Cloud | The human asked for an evaluation of Render | Stay on Azure, after research | [ADR-0001](../adr/general/0001-platform-and-runtime.md) |
| Code ownership | — | The AI writes, the human reads every line, and plans are sized to readable pull requests | [ai-development-lifecycle.md](ai-development-lifecycle.md) |

## 2026-11-28: order statuses, retries and recovery

A second design conversation scoped how orders recover from failures by themselves. Its two ADRs (0019 and 0020) replaced the original ingest, duplicate-handling and failure-classification ADRs, and were merged into [ADR-0003](../adr/order-plane/0003-order-plane.md) on 2026-11-30.

| Topic | What was on the table | Human's decision | Recorded in |
|---|---|---|---|
| Database | The human asked to move to Azure Database for PostgreSQL, for JSON payloads and vectors. The AI checked: it's free for only 12 months (then about $23 a month), and Azure SQL already has native JSON and vector types. | Stay on Azure SQL | [ADR-0003](../adr/order-plane/0003-order-plane.md#other-alternatives) |
| First status | The AI dropped `RECEIVED`, arguing that the outbox row already records an unsent message | Keep `RECEIVED`, so orders that never reached the queue are visible by their status | [ADR-0003 §8](../adr/order-plane/0003-order-plane.md#8-order-statuses) |
| Reply when the send fails | The human pointed out that the original design returned 5xx to Grab for our own failures after the order was already saved | Reply 2xx once the order is saved. A sweep request on a Storage queue re-sends it. | [ADR-0003 §2](../adr/order-plane/0003-order-plane.md#2-ingest-save-then-send) |
| `PROCESSING` status | The human asked whether the status was needed, and why a lease was needed if Service Bus redelivers failed messages | Drop the status. Keep a per-order lease, because two different messages for one order can run at once. | [ADR-0003 §6](../adr/order-plane/0003-order-plane.md#6-processing-an-order) |
| Duplicate edits | The human found that the same edit sent twice became two versions, and proposed a payload hash and an in-memory cache | Keep the hash, enforced by a unique index rather than a lookup. Drop the cache. | [ADR-0003 §3](../adr/order-plane/0003-order-plane.md#3-duplicate-deliveries) |
| POS idempotency key | The human proposed an idempotency key per order version | Build it from the order key, the version and the re-run count, so a re-run after a mapping fix gets a new key | [ADR-0003 §6](../adr/order-plane/0003-order-plane.md#6-processing-an-order) |
| Replaced ADRs | The AI kept replaced ADRs, marked *Superseded* | Delete a replaced ADR. The survivor carries everything still true, including the rejected alternatives. | [ADR index](../adr/README.md) |

## 2026-11-23 to 2026-11-29: the PRD and the ops portal

| Topic | What was on the table | Human's decision | Recorded in |
|---|---|---|---|
| Reconciliation scope | The AI designed reconciliation against each platform's order list | Count only orders we received, against what reached the POS. Later cut to a daily check plus the portal's live counts. | [PRD ORD-6](../product/prd.md#71-order-plane) |
| Who re-runs orders | Support could re-run any order, or only where the catalog says it helps | Engineers only. Support inspects and escalates with an evidence pack. | [PRD §7.3](../product/prd.md#73-re-run) |
| Phasing | The PRD made the AI assistant part of v1 | Phase 1 is order ingestion, the ops portal and admin re-run. The AI assistant moves to Phase 2. | [PRD §10](../product/prd.md#10-release-plan) |
| Portal layout | The AI proposed three pages | One page: a table with filters, summary cards and a side panel | [ADR-0014 §2](../adr/ops-portal/0014-ops-portal.md#2-one-page-loaded-on-demand) |
| Wake budget | The AI proposed a reviewer snapshot in a separate database | It's a demo project: read the relay database's views directly and accept the risk | [ADR-0014 §3](../adr/ops-portal/0014-ops-portal.md#3-reads-come-straight-from-the-relay-databases-ops-views) |
| Documentation | A long PRD with change logs and duplicated problem statements | One home per topic, with links instead of repeated text | [Documentation map](../README.md) |

## 2026-11-30: the order-plane walkthrough and the restructure

The human walked through the order flow one stop at a time, challenging each table and each step. The four order-plane ADRs (0003, 0011, 0019, 0020) were then merged into one, and every document was rewritten to a standard template.

| Topic | What was on the table | Human's decision | Recorded in |
|---|---|---|---|
| Unreadable webhook body | Not decided anywhere | Reply 400, and log the reason but not the body | [ADR-0003 §2](../adr/order-plane/0003-order-plane.md#2-ingest-save-then-send) |
| "We're breaking the outbox pattern" | The human challenged sending straight after the commit | The pattern holds: the order and the outbox row commit together, and the sweep sends whatever is left. Sending first is a shortcut, not a break. | [ADR-0003 §5](../adr/order-plane/0003-order-plane.md#5-who-sends-outbox-rows) |
| Outbox shape | The AI proposed a minimal outbox table | Follow the real transactional outbox, fitted to this use case (stored body, trace context, send-failure fields), not a minimal one | [ADR-0003 §11](../adr/order-plane/0003-order-plane.md#11-data-model) |
| Outbox column names | The AI named them `SendAt` and `SentAt` ("NULL = now") | `ScheduledAt` (never NULL) and `SubmittedAt` | [ADR-0003 §11](../adr/order-plane/0003-order-plane.md#11-data-model) |
| Raw payload type | The AI proposed `nvarchar(max)` without saying why. The human asked why not the `json` type. | `nvarchar(max)`, after checking that `json` drops whitespace and duplicate keys and can round numbers | [ADR-0003 §11](../adr/order-plane/0003-order-plane.md#11-data-model) |
| Store mapping | The AI proposed one `Merchants` table | The human designed `OutletSettings`: POS customer ID, POS store ID, platform store ID and platform. One customer has many stores, and one store sells on many platforms, so (platform, store ID) is the unique key. The POS key is found by customer ID. | [ADR-0003 §11](../adr/order-plane/0003-order-plane.md#11-data-model), [ADR-0022 §3](../adr/order-plane/0022-order-plane-security.md#3-processor--pos-the-poss-contract) |
| Naming | "Channel" in code, "platform" in the human's model | Use `platform` everywhere, with one short code (`grab`) | [ADR-0007](../adr/order-plane/0007-platform-adapters.md) |
| Pace of design review | The AI answered with long, multi-topic messages | One small point per message, with the goal restated each time | — |

## 2026-12-01: the customer filter

The human asked whether support can watch one customer's orders, and how an order is linked to a POS customer.

| Topic | What was on the table | Human's decision | Recorded in |
|---|---|---|---|
| Customer from the token | Could Grab's token say which POS customer an order is for? | No. The token only proves the caller is Grab. Grab's `merchantID`, looked up in `OutletSettings`, is the only link. | [ADR-0022 §2](../adr/order-plane/0022-order-plane-security.md#2-which-store-is-this-for-authorization-in-the-processor) |
| Orders for unmapped stores | A merchant filter would hide `REQUIRE_SETUP` orders whose store isn't set up | A **Not set up** group in the merchant filter | [PRD OPS-2](../product/prd.md#72-ops-portal-page) |
| Customer on the order | The AI first recommended looking the customer up whenever the portal reads. The human asked why `Orders` has no customer ID. | Save the POS store and customer on the order when the processor finds them, so past orders don't move with their store | [ADR-0003 §11](../adr/order-plane/0003-order-plane.md#11-data-model) |
| `partnerMerchantID` | The AI found Grab's optional field for the partner's own store ID | Not used in Phase 1 | [ADR-0022](../adr/order-plane/0022-order-plane-security.md#other-alternatives) |
| 409 handling | The AI's design treated a POS 409 ("order already exists") as success | The human asked whether an edit could reach the POS before its original. Checking it showed that a create the POS saved before replying 500, followed by an edit, would leave the POS holding the old version. On 409 the processor now updates the existing POS order with the latest version before `COMPLETED`. | [ADR-0003 §6](../adr/order-plane/0003-order-plane.md#6-processing-an-order) |
| Order numbers | The docs' example order key, `grab:GF-123`, used Grab's short order number | The human caught it: the key is Grab's long `orderID` (`123-CYNKLPCVRN5`). The short number, unique per store per day, is stored separately for support to search. | [Data model](../architecture/data-model.md#dboorders) |
| Queue message shape | A message carried a combined order key and a `kind` (`order`, `retry`, `probe`…) | Readable identifiers as separate fields (`platform`, `platformOrderId`, `platformShortOrderNumber`) and a `processingType` with clear values (`NEW_ORDER`, `EDIT`, `RETRY`…). Still no order contents. | [ADR-0003 §4](../adr/order-plane/0003-order-plane.md#4-messages-carry-identifiers-never-contents) |
| "Probe" | The breaker's test call was called a probe | Renamed **health check** everywhere (`HEALTH_CHECK`, `NextHealthCheckAt`): plain words support staff understand | [ADR-0003 §9](../adr/order-plane/0003-order-plane.md#9-automatic-recovery) |
| Raw payload storage | The human proposed Blob Storage with a URL in SQL, from experience of large JSON columns | The AI pushed back: a second system breaks the one-transaction save, and most of Blob's costs don't depend on size. Agreed: keep it in SQL, store it off the main row, measure size with `DATALENGTH`, warn above about 256 KB, and revisit above about 1 MB. A stored size column was dropped at the human's challenge, because it can be computed. | [Data model](../architecture/data-model.md#dboorderversions) |

## 2026-12-02: finishing the schema review

The human reviewed the tables column by column up to `ProcessingResults.ResultStatus`, then delegated the rest to the AI, "for every decision, evaluate critically, as a database administrator", with the data model reorganized and given an ERD.

| Topic | What was on the table | Human's decision | Recorded in |
|---|---|---|---|
| An empty POS status code | It meant both "timed out" and "never called" | A `PosCall` column (`NOT_CALLED`, `ANSWERED`, `NO_ANSWER`), and the status code renamed `PosHttpResponseStatusCode` for clarity | [Data model](../architecture/data-model.md#dboprocessingresults) |
| The remaining tables | `ProcessingResults` from `ReasonCode` on, the breaker, the indexes, the portal's reads and the audit table | Delegated to the AI. Names follow the conventions: `PosStoreBreakers`, and `AuditEntries` with `UserRole` and `ActionType`, because `Role` and `Action` are reserved words. | [Data model](../architecture/data-model.md) |
| Insert-only history | ADR-0003 relied on code alone | The AI's DBA pass changed it to permissions: no app has `DELETE`, and `UPDATE` is denied on the history tables, at no cost | [Data model](../architecture/data-model.md#where-rules-live) |
| Payload encoding | A UTF-8 column was assumed to store any text | The DBA pass found that a `varchar` parameter passes through the database's default code page first. The webhook sends the payload as `nvarchar`, and a test with Chinese text guards it. | [Data model](../architecture/data-model.md#dba-notes) |

## 2026-12-03: index review

The human asked whether every table's indexes were covered. The AI's recheck found three gaps, which the human approved fixing one by one.

| Topic | What was on the table | Human's decision | Recorded in |
|---|---|---|---|
| Search by order ID alone | The unique key `(Platform, PlatformOrderId)` couldn't serve support pasting an order ID with no platform. The human proposed making the portal require a platform pick. | Flip the key to `(PlatformOrderId, Platform)`: the same uniqueness at no cost, with no rule for the UI or other query writers to remember | [Data model](../architecture/data-model.md#indexes) |

## 2026-12-03: organizing the docs by project

The human found the ADR folder hard to trust: topics were mixed, and project decisions sat next to general ones. They asked for the docs to be organized by project before any repository or code is created.

| Topic | What was on the table | Human's decision | Recorded in |
|---|---|---|---|
| Order of work | The AI proposed creating the repository first, with the docs as its first pull request | Docs first: organize them until they can be trusted, then create the repository | [ADR index](../adr/README.md) |
| ADR layout | One flat folder, with ADR-0010 covering both apps' sign-in and authorization | Three folders (general, order plane, ops portal). ADR-0010 was split per app, keeping only the shared rules and the door between the two apps. | [ADR index](../adr/README.md) |
| The Grab simulator | Sending requests by hand, a script, or a separate app | A small console tool with no UI, run on demand and never deployed. It shares its order builder with the tests, and `demo.ps1` tells the demo's story. | [ADR-0021](../adr/order-plane/0021-order-plane-testing.md#stand-ins-for-grab-and-the-pos) |
| Testing per app | The human asked for separate local-tooling and testing records per app | The AI proposed one record per app covering both, and no placeholder files: the ops portal's undecided parts became open questions. The human accepted. | [Open questions](../open-questions.md) |

## 2026-12-03: repository structure

The human walked through the repository layout one step at a time before creating the repository, and set two standing rules for later work.

| Topic | What was on the table | Human's decision | Recorded in |
|---|---|---|---|
| Top-level folders | By file type (`src/`, `tests/`, `tools/`) or by product | By product, with `shared/`, `aspire/` and `infra/` for what spans both, and `simulators/` for the stand-ins | [ADR-0024 §1](../adr/general/0024-monorepo-layout.md#1-top-level-folders-by-what-the-code-belongs-to) |
| Safe-field lists | The AI planned an `OrderPlane.Adapters` project for the portal to reference | The human proposed `shared/`. The lists moved to `shared/SafeFields`, and the order plane stays one project. | [ADR-0024 §3](../adr/general/0024-monorepo-layout.md#3-code-two-projects-need-goes-into-a-small-project-of-its-own) |
| Shared code | — | A standing rule from the human: if two projects need the same code, consider a small project in `shared/`. The AI added four guards, and the human accepted them. | [ADR-0024 §3](../adr/general/0024-monorepo-layout.md#3-code-two-projects-need-goes-into-a-small-project-of-its-own) |
| POS contract | The AI argued for separate copies of the POS records, framing the POS as another company's | The human corrected it: we are the POS company, and its API has one contract. The records are shared in `shared/PosApi`. | [ADR-0024 §3](../adr/general/0024-monorepo-layout.md#3-code-two-projects-need-goes-into-a-small-project-of-its-own) |
| Code structure inside each app | The AI started comparing layered and feature folders | The human deferred it: decide with real code, by brainstorming in the repository before each app's first feature | [Q11](../open-questions.md) |

## 2026-12-04: CI/CD and deployment

The human noticed that no ADR owned CI/CD, and walked through it one point at a time. They came from publish-profile deploys from Visual Studio, so each step was explained against that.

| Topic | What was on the table | Human's decision | Recorded in |
|---|---|---|---|
| Required checks | Listing every check in the ruleset | One gate check, `all-checks-passed`, so docs-only pull requests can skip the tests and still merge. The link check blocks every pull request. | [ADR-0025 §2](../adr/general/0025-ci-cd-and-deployment.md#2-one-required-check-all-checks-passed) |
| Environments | Live only, or staging then live | Live only. Each pull request's CI run is its own throwaway staging. | [ADR-0025 §3](../adr/general/0025-ci-cd-and-deployment.md#3-one-environment-the-live-demo) |
| What a merge deploys | The AI first proposed deploying all three apps on every merge | The human asked whether a portal-only change would redeploy the order plane. It would, which breaks the isolation driver, so only what changed is deployed. | [ADR-0025 §4](../adr/general/0025-ci-cd-and-deployment.md#4-deploy-only-what-changed) |
| Bicep | The human asked why Bicep is needed when setting up the resource group by hand is a one-time job | Keep Bicep: settings keep changing, a rebuild by hand misses things like the free databases' pause option, and it's the record of what runs in Azure | [ADR-0025 §5](../adr/general/0025-ci-cd-and-deployment.md#5-bicep-runs-only-when-infra-changes-and-is-previewed-on-the-pull-request) |
| Tests after the merge | The human asked why tests run again after a pull request already passed | A pull request is tested against an older `main`, so the run after the merge gates the deploy | [ADR-0025 §3](../adr/general/0025-ci-cd-and-deployment.md#3-one-environment-the-live-demo) |
| Signing in to Azure | Publish profiles, or robot identities created by clicking or by a script | Two robot identities with no secrets, created by a script in the repository | [ADR-0025 §6](../adr/general/0025-ci-cd-and-deployment.md#6-signing-in-to-azure-two-robot-identities-no-secrets) |
| Undoing a bad deploy | A revert pull request, or a redeploy-an-older-build button | Revert through a pull request, after an alive check that wakes no database | [ADR-0025 §7](../adr/general/0025-ci-cd-and-deployment.md#7-after-a-deploy-the-alive-check-when-something-breaks-revert) |

## 2026-12-04: security ADR review

The human questioned whether "security" was the right word for ADRs about authentication and authorization, and proposed deleting ADR-0010 and splitting it into one authentication document per product.

| Topic | What was on the table | Human's decision | Recorded in |
|---|---|---|---|
| The admin door's home | The AI argued that authentication and authorization are part of security, and that ADR-0010's shared rules have no single-product home. It also found that the admin door's checks were split between ADR-0010 §2 and ADR-0022 §4. | Move the admin door whole into ADR-0022 §4, because the app that owns a door decides how it's checked. ADR-0010 keeps only what both apps share. | [ADR-0022 §4](../adr/order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready) |

## 2026-12-04: M0.1 planning

The human walked through the first step of M0 one point at a time, asked for outside sources before settling the PR template, and made Microsoft Learn the reference for Microsoft technology.

| Topic | What was on the table | Human's decision | Recorded in |
|---|---|---|---|
| Compiler warnings | Shown only, or failing the build | Fail the build, while there are none yet | [M0.1 spec](../superpowers/general/specs/2026-12-05-m0-1-solution-skeleton-design.md) |
| Reference rules | ADR-0024 §4 had no rule for `aspire/` or the simulators other than the mock POS. The AI found the gap while explaining the check. | Add both rules now, so the check is written once | [ADR-0024 §4](../adr/general/0024-monorepo-layout.md#4-a-reference-check-in-ci) |
| PR template | The template in the AI development lifecycle doc | The human asked for outside sources first. GitHub's docs and blog and Google's engineering practices all put the *why* first and ask authors to review their own work, so the template gained "What and why" and "Before merging", kept short. | [The template](../../.github/pull_request_template.md) |
| Working rules | Copy them into `CLAUDE.md`, link to them, or move them | Move them. `CLAUDE.md` is their one home, because Claude Code reads it in every session. | [CLAUDE.md](../../CLAUDE.md#building) |
| Microsoft facts | The AI's memory of Microsoft products | The human made Microsoft Learn, through the microsoft-docs plugin, the source of truth for Microsoft technology. The repository switches the plugin on and pre-allows its tools and the official doc sites for the tools Learn doesn't cover (Aspire moved to aspire.dev), and Learn pages are linked as evidence. While planning, Learn showed that the Functions project SDK had changed. | [CLAUDE.md rule 7](../../CLAUDE.md#rules) |
| Specs | The AI went from the ADRs straight to a plan, so the small decisions had no home | The human proposed adding specs between ADRs and plans, for the details the ADRs leave open, with a specs and plans folder for each product. The AI added two conditions, which the human accepted: no exact package versions in a spec, and the same three groups as the ADRs, kept under `docs/`. | [ADR-0000](../adr/general/0000-ai-development-workflow.md#decision) decision 6 |
| One .NET version | ADR-0001 named .NET 10 for every app and the plan set it once, but nothing stopped a project from setting its own | The human asked for the rule to be enforced, not only written. A trial build showed that a project on an older version builds without a word, so the build now fails instead, and `CLAUDE.md` says a `.csproj` never sets versions. | [ADR-0001](../adr/general/0001-platform-and-runtime.md#decision) decision 3, [M0.1 spec](../superpowers/general/specs/2026-12-05-m0-1-solution-skeleton-design.md) |

## 2026-12-06: the blockers before M1

The human settled the order plane's code structure and the rest of M1's blockers in one sitting. They pushed back twice on the AI's code structure.

| Topic | What was on the table | Human's decision | Recorded in |
|---|---|---|---|
| Code structure | The AI recommended vertical slices that own their SQL, and dropped the repository pattern after one table row | The human pointed at the processor's data access and asked why repositories weren't considered. The AI re-evaluated: function → service → repository in folders, with repository methods named after each use case and one unit of work. The Strategy pattern is unchanged. | [ADR-0026 §1](../adr/order-plane/0026-order-plane-code-structure.md#1-ports-and-adapters-in-one-project) |
| Where the rules live | An ADR only | ADR-0026 holds the reasons, and `order-plane/CLAUDE.md` the rules, which Claude Code loads when it works in that folder | [`order-plane/CLAUDE.md`](../../order-plane/CLAUDE.md) |
| Data access | EF Core, Dapper or plain SqlClient | EF Core, chosen by the human | [ADR-0026 §2](../adr/order-plane/0026-order-plane-code-structure.md#2-data-access-with-ef-core) |
| Schema changes (Q8) | A migration bundle run by the deploy, migrations when the app starts, or a SQL database project | The human asked how the app works if its identity can't change the schema. The AI showed the bundle running as the deployer, as one more step in the same deploy. A bundle in the deploy, with startup migrations only on laptops and in tests. | [ADR-0026 §3](../adr/order-plane/0026-order-plane-code-structure.md#3-schema-changes-ef-core-migrations-applied-by-the-deploy) |
| POS sign-in (Q12) | One key per POS customer, or one identity for the relay | Keep one key per customer | [ADR-0022 §3](../adr/order-plane/0022-order-plane-security.md#3-processor--pos-the-poss-contract) |
| Signing tokens locally | A key in memory in Development, or a real Key Vault for local runs | A key in memory, in Development only | [ADR-0022 §1](../adr/order-plane/0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect) |
| Parked test ideas | Accept, change or drop each one | Accept all eight | [ADR-0021](../adr/order-plane/0021-order-plane-testing.md#data-model-tests) |

## 2026-12-19: scoping the Phase 2 assistant

Scope only, with nothing technical decided. The human started from five rough ideas: a menu page, a chat with preset questions, error explanations, "is there an outage today?", and a floating assistant on the order panel. Their own last questions sent to an engineer then became the use cases.

| Topic | What was on the table | Human's decision | Recorded in |
|---|---|---|---|
| Use cases | The AI flagged that error explanations already exist in the order panel, and that "is it down right now?" has one right answer, so a screen shows it better than a chatbot | Five use cases, taken from real escalations: rejected orders and setup, GrabFood questions, what to tell the merchant, incident reports, and escalation | [PRD Phase 2 scope](../product/prd.md#phase-2-scope-the-ai-support-assistant) |
| Recovering old orders | Explain only, explain and link, or the assistant re-runs them | Explain and link: re-running stays the admin's button | [PRD Phase 2 scope](../product/prd.md#phase-2-scope-the-ai-support-assistant) |
| Incident report | For support, for the merchant as it is, or both | Support only | [AI-4](../product/prd.md#phase-2-scope-the-ai-support-assistant) |
| Where it lives | A menu page with an "Ask about this" button, a side panel (the PRD's first idea), or a floating bubble | A menu page with the button | [PRD Phase 2 scope](../product/prd.md#phase-2-scope-the-ai-support-assistant) |
| Who can use it | Everyone with an allowance, admins only, or everyone without limits | Everyone signed in, with a daily allowance and a monthly cap | [ADR-0029 §2](../adr/ops-portal/0029-assistant-ai-provider.md#2-the-free-quota-is-the-cost-cap) |
| Learning from engineers | The human wanted engineers' Slack replies fed into the knowledge base automatically. The AI showed how a one-off reply would become policy. | A suggested entry the engineer approves in one click | [AI-5](../product/prd.md#phase-2-scope-the-ai-support-assistant) |
| Escalation for reviewers | Reviewers see the draft only, a demo channel, or no escalation | The draft only. The human asked whether reviewers then miss the cycle; they see both ends, and the recording shows the middle | [PRD Phase 2 scope](../product/prd.md#phase-2-scope-the-ai-support-assistant) |
| GrabFood answers | Answers that cite Grab's page | The human asked for a plain-words summary first, with the link only as its source | [AI-2](../product/prd.md#phase-2-scope-the-ai-support-assistant) |
| Outages and Sentry | A separate outage feature | No separate feature: the status strip covers "right now" and AI-4 covers "earlier". The human moved Sentry to future considerations | [PRD future considerations](../product/prd.md#future-considerations-p2) |

## 2026-12-20: the assistant's AI provider and source lookups

| Topic | What was on the table | Human's decision | Recorded in |
|---|---|---|---|
| Cost and G5 | The AI recommended a $5 prepaid balance on a paid provider, which changes G5's $0 a month. It had set aside Gemini's free tier because Google may read free-tier prompts. | The human asked whether any provider has a free allowance that pauses instead of billing, like the Azure SQL free offer. The AI checked Claude, OpenAI, Azure OpenAI and GitHub Models (none), and agreed the reading concern is small for made-up demo data. Gemini's free tier, G5 unchanged. | [ADR-0029](../adr/ops-portal/0029-assistant-ai-provider.md) |
| Live order data | Tools in the portal API, a separate MCP server, or a fixed set of facts per use case | Tools in the portal API, using the existing read services under the person's sign-in | [ADR-0030](../adr/ops-portal/0030-assistant-live-order-data.md) |
| Document lookup | Portal lookup by reason code or topic, all guides sent with each question, or Gemini File Search | Portal lookup. The catalog supplies the reason explanation and a topic lookup supplies the relevant guide or GrabFood text with its source. | [ADR-0031](../adr/ops-portal/0031-assistant-document-lookup.md) |
| GrabFood's public guide | The AI proposed a portal fetch or reviewed notes. The human asked why the assistant couldn't cite Grab's guide directly. | Give Gemini the official URL and use URL Context to read the guide directly and cite the relevant section. Verify the retry FAQ during the build. | [ADR-0031](../adr/ops-portal/0031-assistant-document-lookup.md), [V10](../open-questions.md#to-verify-during-the-build) |
| Incident report scope | Report on relay data or compare against GrabFood's List orders. The original scope also included POS outages. | Use relay records only, and report outages caused by the order plane. GrabFood is a documentation source only. | [AI-4](../product/prd.md#phase-2-scope-the-ai-support-assistant), [ADR-0030](../adr/ops-portal/0030-assistant-live-order-data.md) |

## 2026-12-21: Gemini settings for the Azure demo

| Topic | What was on the table | Human's decision | Recorded in |
|---|---|---|---|
| Daily allowance (Q28) | Size the shared free quota for one admin and four active reviewers | Use Gemini 3.5 Flash-Lite with 50 questions per admin and 40 per reviewer | [ADR-0029 §2](../adr/ops-portal/0029-assistant-ai-provider.md#2-the-free-quota-is-the-cost-cap) |
| Azure configuration | Add settings directly in App Service or follow the existing Bicep and Key Vault pattern | Use Bicep for settings and a Key Vault reference for the API key. The live portal serves synthetic demo orders. | [Azure demo setup](../engineering/developer-experience.md#connecting-gemini-to-the-azure-demo) |
