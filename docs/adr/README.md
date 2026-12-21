# Architecture Decision Records

An ADR records one significant technical decision: its context, the options considered, the trade-offs, and what follows from it.
- **Features and priorities** belong in the [PRD](../product/prd.md).
- **The system's current shape and stack, and how the two products talk,** belong in [architecture.md](../architecture/architecture.md).
- **An ADR states a decision as a rule** ("the current .NET LTS"), never as a pinned version, so it doesn't go stale.

## Index

### [General](general/): the whole system, or both apps

| ADR | Decision |
|---|---|
| [0000](general/0000-ai-development-workflow.md) | AI-assisted development: Superpowers in Claude Code, described in AI-DLC phases |
| [0001](general/0001-platform-and-runtime.md) | Platform and runtime: Azure, Functions on the isolated worker model, the current .NET LTS, Service Bus, Azure SQL |
| [0008](general/0008-zero-cost-hosting.md) | Run live on Azure free tiers for about $0 a month, with Key Vault at cents |
| [0009](general/0009-local-development.md) | Local development: a throwaway copy of everything for each developer and test run, started by Aspire (local only) |
| [0010](general/0010-security-boundaries.md) | Security boundaries: the shared rules and managed identity |
| [0024](general/0024-monorepo-layout.md) | Monorepo layout: folders by product, code both apps use in small `shared/` projects, and a reference check in CI |
| [0025](general/0025-ci-cd-and-deployment.md) | CI/CD and deployment: every test in containers on each pull request, live only, deploy only what changed, two robot identities with no secrets, and revert to undo |

### [Order plane](order-plane/)

| ADR | Decision |
|---|---|
| [0003](order-plane/0003-order-plane.md) | Architecture: one queue, transactional outbox, latest version wins, duplicates, lease, retries, statuses, circuit breaker, data model |
| [0007](order-plane/0007-platform-adapters.md) | One adapter per delivery platform; Grab first |
| [0021](order-plane/0021-order-plane-testing.md) | Local tooling and testing: test levels, Testcontainers, the data model tests, the Grab simulator and the mock POS |
| [0022](order-plane/0022-order-plane-security.md) | Security: Grab's token and the webhook, the store check, the POS key, the admin endpoints and the simulator's secret |
| [0026](order-plane/0026-order-plane-code-structure.md) | Code structure: function → service → repository in folders; EF Core with the `DbContext` as the unit of work; schema changes as migrations the deploy applies |

### [Ops portal](ops-portal/)

| ADR | Decision |
|---|---|
| [0014](ops-portal/0014-ops-portal.md) | Architecture: a separate app reading the relay database's views; Orders and Assistant pages, masking, re-run and audit |
| [0023](ops-portal/0023-ops-portal-security.md) | Security: sign-in, BFF, CSRF and roles |
| [0027](ops-portal/0027-ops-portal-code-structure.md) | Code structure: controller → service → repository, with interfaces, in five folders; EF Core over the `ops` views; identity headers read by an authentication handler; Problem Details for errors |
| [0028](ops-portal/0028-ops-portal-react-page.md) | The React page: Vite, built and published through an `.esproj`; types from the OpenAPI document with openapi-fetch; our own hooks for calls and URL filters; folders by pattern; ESLint, React's hook rules and Prettier in the build |
| [0029](ops-portal/0029-assistant-ai-provider.md) | The assistant's AI model: Gemini's free tier, whose quota is the cost cap; only demo data goes to it |
| [0030](ops-portal/0030-assistant-live-order-data.md) | The assistant's live order data: read-only tools in the portal API using the existing services |
| [0031](ops-portal/0031-assistant-document-lookup.md) | The assistant's document lookup: the portal supplies relevant catalog entries and document text with sources |

The ops portal's React tests come after the page's code ([ADR-0028 §8](ops-portal/0028-ops-portal-react-page.md#8-no-react-tests-in-this-iteration)). The runner is an [open question](../open-questions.md) (Q10).

All ADRs are **Accepted**. Gaps in the numbering are intentional, and numbers are never reused. Merges and splits so far:
- 0002 was merged into 0001 on 2026-11-29.
- 0011, 0019 and 0020 were merged into 0003 on 2026-11-30.
- On 2026-12-03, 0010 was split into 0010, 0022 and 0023, 0009's testing parts moved into 0021, and 0010's Key Vault cost rules moved into 0008.
- On 2026-12-04, 0010's admin door (its §2 and Flow B) moved into 0022 §4.

## Rules

- **Three folders.** An ADR goes into a project's folder only if that project alone depends on it. Anything both apps depend on goes into `general/`. Numbers run across all folders, so an ADR keeps its number when it moves.
- **Decided things only.** Undecided things go in [open-questions.md](../open-questions.md), not into placeholder ADRs. An ADR is written once its decision is made.
- **One home per decision.** A decision that changes keeps its ADR, which is edited in place, and its date line says when. A replaced or merged ADR is deleted, and the surviving ADR carries everything still true, including its rejected alternatives.
- **Every ADR follows the template below**, so the options and trade-offs can be compared across ADRs.
- **Diagrams sit next to the decision they explain.** Flows are in the ADRs, and the big picture is in [architecture.md](../architecture/architecture.md).

## Template

~~~markdown
# ADR-NNNN: Title

- **Status:** Proposed | Accepted
- **Date:** YYYY-MM-DD
- **Deciders:** Who signs off

## Context
The situation, the forces at play, and the constraints.

## Decision
What we will do, with diagrams where a flow or structure needs one.

## Options considered
### Option A: Name (chosen)
| Dimension | Assessment |
|---|---|
| Complexity | |
| Cost | |
| Scalability | |
| Team familiarity | |

**Pros:** …
**Cons:** …

### Other alternatives
| Option | Why not |
|---|---|

## Trade-off analysis
Why the chosen option wins, in plain reasoning.

## Consequences
What becomes easier, what becomes harder, and when to revisit.

## Action items
1. [ ] Build or follow-up step
~~~
