# ADR-0025: CI/CD and deployment: test in containers, deploy only what changed, straight to live

- **Status:** Accepted
- **Date:** 2026-12-04. Revised 2026-12-05: the build checks the Bicep, §5 corrects what the previewer needs, §6 lists everything the bootstrap script sets up, §4 adds the root build files and counts changes since the last deploy that succeeded, and §8 decides how each build is identified ([Q13](../../open-questions.md)). Revised 2026-12-06: the relay database's migrations joined the deploy order (§4). Revised 2026-12-09: the bootstrap script creates the SQL admin group (§6). Revised 2026-12-10: each pull request gets its reviewer, assignee and label automatically (§9), and a second required check makes the merge checklist mandatory (§10). Later the same day: CI-only pull requests skip the scenario tests (§1). Revised 2026-12-17: the scenario tests can be paused (§1), the ops database's migrations joined the deploy order (§4), and a manual workflow regenerates the demo day (§4). Revised 2026-12-28: a scheduled workflow sends daily orders (§4).
- **Deciders:** Project owner

## Context

Problem [B3](../../product/discovery.md#b3) describes today's delivery:
- apps are published by right-click from Visual Studio, with a downloaded publish profile;
- changes are checked by hand on a shared staging environment;
- there's no record of what went live, or when.

[ADR-0001](0001-platform-and-runtime.md) chose the tools: Bicep, and GitHub Actions signing in to Azure with OIDC. This ADR decides how the pipeline uses them.

**Constraints**
- $0. The repository is public, so GitHub-hosted standard runners are free.
- One developer, with `main` protected by a ruleset: pull requests only, and merge commits only.
- One live demo, always on ([ADR-0008](0008-zero-cost-hosting.md)), with free SQL databases that each have a monthly wake allowance.
- Isolation: changing or breaking the portal never affects ingestion ([architecture §1](../../architecture/architecture.md#1-scope-and-drivers)).
- Neither App Service F1 nor Flex Consumption has deployment slots, so there's no instant swap back to the previous version.

## Decision

### 1. What every pull request checks

| Check | Notes |
|---|---|
| Build | Every project, from the root solution ([ADR-0024](0024-monorepo-layout.md)) |
| Reference check | Who may reference whom ([ADR-0024 §4](0024-monorepo-layout.md#4-a-reference-check-in-ci)) |
| Unit tests | Including the catalog check ([PRD CAT-3](../../product/prd.md#75-error-catalog)) |
| Integration tests | Testcontainers ([ADR-0021](../order-plane/0021-order-plane-testing.md)) |
| Scenario tests | S1–S10, started by Aspire ([PRD SM-1](../../product/prd.md#9-success-metrics)) |
| Component tests | From M3 ([Q10](../../open-questions.md)) |
| Bicep build and lint | Part of the build: `infra/Infra.csproj` compiles `main.bicep`, and a template error or a linter warning fails it, on the laptop too. Template errors are caught before anything reaches Azure. |
| Link check | Every relative link and anchor in the Markdown files resolves. The docs are Claude Code's source of truth. |

- **Everything runs on GitHub's Linux runners, in throwaway containers** ([ADR-0009](0009-local-development.md)). No test runs in Azure. GitHub's Windows runners can't run the Linux containers for SQL Server and the Service Bus emulator.
- **Docs-only pull requests run only the link check.** A first job, `what-changed`, lists the pull request's files. If every file is under `docs/` or ends in `.md`, the build and test jobs are skipped.
- **CI-only pull requests skip the scenario tests, but still build.** If every non-docs file is on a short list of CI files the scenario tests never use, the build runs (it runs the CI scripts' own tests) and the scenario tests don't. The list is `.github/scripts/`, `.github/CODEOWNERS`, `.github/labeler.yml`, `pull-request-details.yml` and `merge-checklist.yml`. It names what may skip rather than what must run, so the scenario tests' own workflow and setup action always run them, and so does a new CI file until it's added to the list.
- **The scenario tests can be paused** with the repository variable `SCENARIO_TESTS_PAUSED` set to `true`, in pull requests and in the deploy. The build, unit tests and API tests still gate every merge. The owner paused them on 2026-12-17, so merges and deploys stay fast while telemetry is tuned; setting the variable to `false` turns them back on.
- **CodeQL**, GitHub's free code-security scan for public repositories, is switched on in the repository settings. It reports findings in the Security tab without blocking a merge.

### 2. One required check: `all-checks-passed`

The ruleset requires one check, `all-checks-passed`. That job waits for every other job and fails if any of them failed, while a job skipped on purpose counts as fine.
- Adding a job never means editing the ruleset.
- A docs-only pull request can still merge. If the ruleset listed the skipped jobs instead, GitHub would wait for them forever.
- The ruleset also requires `merge-checklist`, which comes from a workflow of its own (§10).

### 3. One environment: the live demo

```mermaid
flowchart LR
    PR["Pull request:<br/>checks in containers"] --> M["Merge to main"]
    M --> T["Build main and<br/>run every test again"]
    T -- pass --> D["Deploy what changed"]
    D --> A["Alive check"]
    T -- fail --> R["Nothing deployed;<br/>main shows red"]
```

- **There's no staging.** Each pull request's CI run is its own throwaway copy of the whole system, so a shared staging would add little.
- **After a merge, `main` is built and tested again, and only that build is deployed.** A pull request is tested against `main` as it was when the run started. Another merge in between can break the combination, so the run after the merge is what gates the deploy.
- **Build once, deploy that build.** The deploy ships exactly what the tests ran against, never a rebuild.

### 4. Deploy only what changed

| What changed | What happens |
|---|---|
| `order-plane/` | The order plane is deployed |
| `ops-portal/` | The portal (the BFF with the built React page in `wwwroot`) is deployed |
| `simulators/MockPos/` | The mock POS is deployed |
| Anything in `shared/` | All three apps are deployed |
| `infra/` | Bicep runs, then all three apps are deployed |
| The build files at the root: `Directory.Build.props`, `Directory.Packages.props`, `global.json` | The same as `infra/`. They hold the .NET version, which the Bicep reads, and the package versions. |
| Only docs | Nothing |

- **The order is fixed: Bicep, then the mock POS, then the database migrations (relay, then ops), then the order plane, then the portal.** Infrastructure comes before apps, the schema before the code that uses it, and each server before the app that calls it, so a caller never sends a new request shape to a server still running the old one. The relay migrations run whenever the order plane is deployed, the ops migrations whenever the portal is, and each does nothing when its database already has them ([ADR-0026 §3](../order-plane/0026-order-plane-code-structure.md#3-schema-changes-ef-core-migrations-applied-by-the-deploy), [ADR-0027](../ops-portal/0027-ops-portal-code-structure.md)).
- **The `shared/` and `infra/` rows are blunt on purpose.** Deploying all three is always correct, and a precise map of which shared project goes to which app would drift.
- **Changes are counted since the last deploy that succeeded**, not only since the previous commit. A change whose deploy failed, or whose run GitHub dropped while another deploy was running, goes out with the next deploy.
- **A manual "deploy everything" button** runs the full sequence, for the first deploy and for repairs.
- The Grab simulator is never deployed.
- **A manual workflow, "Regenerate demo data", rewrites the demo day** ([M5 design](../../superpowers/general/specs/2026-12-17-m5-demo-day-design.md)). It signs in as the deployer and lets the runner through the database's firewall only for the run, as the deploy does. It's never scheduled, so it costs no daily wake ([ADR-0008](0008-zero-cost-hosting.md)).
- **A scheduled workflow, "Daily orders", sends new orders through the live webhook every morning** ([design](../../superpowers/general/specs/2026-12-28-daily-orders-design.md)). It checks the free limits first ([ADR-0008](0008-zero-cost-hosting.md), rule 7), uses the same sign-in and short-lived firewall rule, and fails when an order is lost or unfinished.

### 5. Bicep runs only when `infra/` changes, and is previewed on the pull request

- A pull request that changes `infra/` shows Bicep's **what-if** result, the list of what would change in Azure, without changing anything. Because there's no staging, this is the one look before a change goes live.
- The preview runs as an identity that can only read and preview. `--validation-level ProviderNoRbac` makes what-if check only read access on each resource, but the preview itself still needs the `Microsoft.Resources/deployments/whatIf/action` permission ([Microsoft Learn](https://learn.microsoft.com/azure/azure-resource-manager/bicep/deploy-what-if#required-permissions)), which Reader lacks. So the previewer has Reader plus a custom role with that one permission. A preview changes nothing.
- So CI touches Azure in only two ways: this read-only preview, and the deploy after a merge.

### 6. Signing in to Azure: two robot identities, no secrets

There are no publish profiles and no stored passwords. GitHub proves on each run that it's this repository, Azure trusts that proof (OIDC), and Azure gives the run a short-lived pass.

| Identity | Trusted for | Can do |
|---|---|---|
| **Deployer** | Runs on `main` only | Change this project's resource group, including granting the apps' managed identities their roles, but never a role that grants roles, and never to a person. Nothing outside the resource group. |
| **Previewer** | Pull requests | Read, and preview with what-if. Nothing else. |

Pull requests from forks get no sign-in.

**Both are created once by [`infra/bootstrap.ps1`](../../../infra/bootstrap.ps1)**, run from the owner's laptop with `az login`. Bicep can't create the identity that runs it. The script also:
- registers the resource providers the Bicep uses, which the deployer can't do from inside the resource group;
- creates the resource group and its $1 budget alert ([ADR-0008](0008-zero-cost-hosting.md#decision));
- creates the SQL admin group with the deployer and the owner in it ([ADR-0010 §1](0010-security-boundaries.md#1-our-code--azure-resources-managed-identity)). Bicep can't create Entra groups;
- saves the IDs the workflows sign in with, and the SQL admin group's ID, as GitHub secrets. They're IDs, not passwords, and as secrets GitHub hides them in this public repository's logs;
- from M4, creates the Entra setup from [ADR-0010](0010-security-boundaries.md#action-items) ([ADR-0022 action item 3](../order-plane/0022-order-plane-security.md#action-items)).

It's rerun after a rebuild, a new subscription or a renamed repository.

### 7. After a deploy: the alive check; when something breaks: revert

- **Each deployed app answers `/alive`** if it started, with the build it runs (§8). It doesn't touch the database, so it costs no wakes. The workflow calls it after each deploy and waits until the new build answers. If it doesn't, the run goes red and GitHub e-mails the owner.
- **This is called the "alive check"**, because "health check" already names the circuit breaker's call to the POS ([ADR-0003 §9](../order-plane/0003-order-plane.md#9-automatic-recovery)). The deeper `/health/ready` wakes the database, and stays a manual step before a demo ([ADR-0022 §4](../order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready)).
- **A bad deploy is undone with `git revert` in a pull request.** It's tested and deployed like any change, and it never rewrites history.
- **A database change is undone by a new migration** in the revert pull request, and each migration keeps the code it replaces working ([ADR-0026 §3](../order-plane/0026-order-plane-code-structure.md#3-schema-changes-ef-core-migrations-applied-by-the-deploy)).

### 8. Each build is identified by its commit

- **The commit identifies each deployed build.** The .NET SDK adds the commit's SHA to every app's version, for example `1.0.0+3f2a9c…` ([Microsoft Learn](https://learn.microsoft.com/dotnet/core/compatibility/sdk/8.0/source-link)), so there's nothing to build. `/alive` answers with it (§7), and the portal header shows it ([PRD OPS-1](../../product/prd.md#72-ops-portal-page)).
- **Every merge that changes an app is a release.** There's no separate release step. The deploy workflow's runs on GitHub record what went live, and when ([B3](../../product/discovery.md#b3)).
- **No Git tags, GitHub Releases or release notes for now.** Semantic versions and release notes are P2 ([PRD §10](../../product/prd.md#future-considerations-p2)).

### 9. Each pull request gets its reviewer, assignee and label automatically

- **The owner is asked to review.** `.github/CODEOWNERS` names the owner for every file, so GitHub requests their review on each pull request someone else opens ([GitHub Docs](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/customizing-your-repository/about-code-owners)). GitHub never asks a pull request's own author.
- **The ruleset doesn't require that review.** Authors can't approve their own pull requests ([GitHub Docs](https://docs.github.com/en/pull-requests/how-tos/review-pull-requests/reviewing-proposed-changes-in-a-pull-request)), so with one developer, "Require review from Code Owners" would block every merge. Turn it on when a second developer joins.
- **The author is assigned, and a label names the branch type.** A workflow of its own, `pull-request-details.yml`, runs when a pull request opens. It assigns the author with `gh`, and `actions/labeler` adds the label that matches the branch's type prefix, for example `feat/` → `feat` ([/git-ops](../../../.claude/skills/git-ops/SKILL.md)).
- **It runs on `pull_request`, not `pull_request_target`.** GitHub blocks `pull_request_target` by default in public repositories from 2 December 2026, and it runs with write access ([labeler README](https://github.com/actions/labeler)). A pull request from a fork gets a read-only token and stays unlabelled, which a one-developer demo accepts.
- **It's not part of `all-checks-passed` (§2).** A missing label or assignee never blocks a merge.

### 10. A pull request can't merge until the owner has ticked its checklist

- **A second required check, `merge-checklist`, reads the pull request's body.** It fails while any box under "Before merging" is unticked, or any line under "Decisions" still starts with `Open:` ([the template](../../../.github/pull_request_template.md)). Each problem is named in the check's log.
- **Ticking a box edits the body, and that runs the check again.** The check lives in a workflow of its own, so a tick re-runs this check in seconds, never the build or the tests.
- **It reads the body from the event file, never from the workflow's text.** Anyone can write a pull request's body, and pasting it into a script invites [script injection](https://docs.github.com/en/actions/security-for-github-actions/security-guides/security-hardening-for-github-actions#understanding-the-risk-of-script-injections).
- **It can't tell who ticked.** Claude works through the owner's GitHub account, so the check stops a merge made without looking, but it isn't a signature. The rule that only the owner ticks lives in [/git-ops](../../../.claude/skills/git-ops/SKILL.md).
- **A tick made before a later push still counts.** When new commits reach a pull request whose boxes are ticked, /git-ops tells the owner the ticks cover the older diff.

## Options considered

### Option A: Containers per pull request, live only, deploy what changed (chosen)

| Dimension | Assessment |
|---|---|
| Complexity | Medium: a few workflow jobs, one bootstrap script |
| Cost | $0 |
| Scalability | Fine for one developer. A second developer would add a merge queue or "require branches up to date". |
| Team familiarity | Medium: the owner is moving from right-click publish |

**Pros:**
- Every change is reviewed, tested twice and recorded, and nobody holds a publish profile.
- A portal change never restarts ingestion.

**Cons:**
- A problem the containers can't show, such as identity or an Azure setting, reaches the live demo first.

### Option B: Staging, then live after approval

| Dimension | Assessment |
|---|---|
| Complexity | High: a second copy of every resource and identity |
| Cost | About $0 on free tiers, but double the setup |
| Scalability | Good |
| Team familiarity | High |

**Pros:**
- Azure-only problems are caught before reviewers see them.

**Cons:**
- A manual approval on every change, which is the hand-checked staging that [B3](../../product/discovery.md#b3) complains about.

### Option C: Deploy everything on every merge

| Dimension | Assessment |
|---|---|
| Complexity | Low: no map |
| Cost | $0 |
| Scalability | Every merge restarts every app |
| Team familiarity | High |

**Pros:**
- Nothing to keep in sync.

**Cons:**
- A portal change restarts the order plane, which breaks the isolation driver.

### Other alternatives

| Option | Why not |
|---|---|
| Publish profiles stored as GitHub secrets | A password per app, which can leak. They deploy code to one app only, and can't run Bicep. Microsoft recommends switching off the basic authentication they rely on. |
| Azure pulling from GitHub (the portal's Deployment Center) | The setup lives in Azure, where no pull request reviews it |
| Setting Azure up by hand in the portal | No record, and a rebuild misses settings such as the free databases' "pause when the allowance runs out" |
| Running Bicep before every deploy | Every merge, even a portal fix, would touch infrastructure |
| No preview on infrastructure pull requests | With no staging, the first look at an infrastructure change would be on the live demo |
| Listing every check in the ruleset | Jobs skipped for docs-only pull requests would never report, so those pull requests could never merge |
| A redeploy-an-older-build button | It skips the tests, and doesn't undo Bicep or database changes |
| Deployment slots | Need paid App Service and Functions tiers |
| "Require branches to be up to date before merging" | Each pull request re-tests whenever `main` moves. The run after the merge gives the same safety with less waiting. |
| A post-deploy check that reaches the database | It would spend a database wake on every deploy |
| Requiring the code owner's review in the ruleset | With one developer, nobody can approve the owner's pull requests |
| Labelling with `pull_request_target` | Blocked by default in public repositories, and it runs with write access |
| Skipping the scenario tests for every `.github/` change | `.github/actions/` and `pull-request.yml` set up and run the scenario tests, so a break there would stay hidden until the next code change |
| The checklist check as a job inside `all-checks-passed` | Each tick would re-run the build and tests, and a run started by a body edit could report `all-checks-passed` over an earlier failed build |

## Trade-off analysis

Option B buys an early look at Azure-only problems with a second environment and a manual gate, which is the slow process this project exists to replace. Option C is simpler, but it breaks the isolation driver. Option A accepts that a rare Azure-only problem reaches the live demo first, and answers it with three things: the what-if preview, the alive check, and a tested revert path. For a demo, a short outage is an acceptable price for one deploy path that's always tested.

## Consequences

- **Easier:**
  - What went live, when, and why is in the Git history.
  - Nobody can deploy from a laptop by accident, because no laptop holds a deploy credential.
- **Harder:**
  - A bad change can break the live demo for about one CI run, until its revert deploys.
  - A `shared/` or `infra/` change restarts all three apps.
  - Identity and alerting are only verified live ([ADR-0009](0009-local-development.md)).
- **Revisit when:**
  - a second developer joins;
  - downtime starts to cost money (deployment slots);
  - the scenario tests prove too slow on GitHub's runners ([measured](../../engineering/developer-experience.md#continuous-integration)).

## Action items

1. [x] Write `infra/bootstrap.ps1`: the resource group, the two identities with their OIDC trust and roles ([bootstrap.ps1](../../../infra/bootstrap.ps1)). ADR-0010's Entra setup joins it in M4.
2. [x] Write the pull-request workflow: `what-changed`, the checks in §1, and `all-checks-passed` ([pull-request.yml](../../../.github/workflows/pull-request.yml)). Each later check joins it when its code arrives.
3. [x] Write the deploy workflow: build and test `main`, the map and order in §4, the alive checks, and the manual "deploy everything" button ([deploy.yml](../../../.github/workflows/deploy.yml)).
4. [x] Require `all-checks-passed` in the ruleset **only after** the workflow that produces it is on `main`. Until then, every pull request would wait for a check that never runs.
5. [x] Switch on CodeQL's default setup.
6. [x] Expose `/alive` in production from `shared/ServiceDefaults`. Aspire's template maps it in development only ([Extensions.cs](../../../shared/ServiceDefaults/Extensions.cs)). The order plane answers it with a function of its own ([Alive.cs](../../../order-plane/src/OrderPlane.Functions/Alive.cs)).
7. [x] Measure the scenario tests on GitHub's runners: about 2½ minutes for the job ([measured](../../engineering/developer-experience.md#continuous-integration)).
8. [x] Create the seven type labels once, before the labeller first runs: `feat`, `fix`, `docs`, `test`, `chore`, `ci`, `refactor`. The workflow can't create them, because it has no `issues: write` permission.
9. [x] Require `merge-checklist` in the ruleset **only after** its workflow is on `main`, as with `all-checks-passed` (item 4).
