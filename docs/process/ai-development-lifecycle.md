# AI-driven development lifecycle

AI proposes, and a human decides and reads every line. The reasons for choosing this workflow are in [ADR-0000](../adr/general/0000-ai-development-workflow.md).

## Phases

| Phase (AWS AI-DLC terms) | What runs (Superpowers skills in Claude Code) | What it leaves in the repo |
|---|---|---|
| Inception | `brainstorming`, plus the engineering and product-management plugins for the ADR and PRD templates | `docs/product`, `docs/architecture`, `docs/adr` and the [inception log](inception-log.md) |
| Construction | `writing-plans` → `test-driven-development` → `executing-plans` → `requesting-code-review` → `finishing-a-development-branch` | Plans, tests named after the [acceptance scenarios](../product/prd.md#8-acceptance-scenarios), and pull requests with reading guides |
| Operations | Added by this project | Bicep, alert rules, a runbook and `lessons-learned.md` |

## Working rules

1. **Small plans, small pull requests.** `executing-plans` runs a whole plan without stopping, so the size of a plan is the amount of code the human reads in one go. Each plan is sized to a single PR that can be read in one sitting.
2. **Tests first.** Every task starts with a failing test.
3. **The human merges.** `main` is protected, and nothing merges until the human has read the PR.
4. **Every PR has a reading guide.** It says which file to read first and what to look for. It also says which scenario each test proves, and lists each AI review finding with the human's decision.
5. **Overrules are recorded.** When the human rejects an AI proposal, the reason goes into the PR or an ADR.
6. **Readable over clever.** Use plain names, comments that explain *why*, and no patterns the problem doesn't need. These rules also go into the repo's `CLAUDE.md`.
7. **Git.** Use Conventional Commits. Always merge, never rebase. Never push code that doesn't build.

## Pull request template

~~~markdown
## What this PR does

## Read in this order
1. `path/to/first-file.cs`: what to look for

## Scenarios proven
- S3: `DuplicateWebhookTests`

## AI review → my decision
| Finding | Decision | Why |
|---|---|---|
~~~

## Lessons learned

During construction, anything that surprised us goes into `docs/process/lessons-learned.md`, one entry per lesson. That includes a wrong assumption, a platform limit, or an approach that failed.
