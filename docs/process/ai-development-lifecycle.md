# AI-driven development lifecycle

AI proposes, and a human decides and reads every line. The reasons for choosing this workflow are in [ADR-0000](../adr/general/0000-ai-development-workflow.md).

## Phases

| Phase (AWS AI-DLC terms) | What runs (Superpowers skills in Claude Code) | What it leaves in the repo |
|---|---|---|
| Inception | `brainstorming`, plus the engineering and product-management plugins for the ADR and PRD templates | `docs/product`, `docs/architecture`, `docs/adr` and the [inception log](inception-log.md) |
| Construction | `brainstorming` → `writing-plans` → `test-driven-development` → `executing-plans` → `requesting-code-review` → `finishing-a-development-branch` | Specs and plans in `docs/superpowers/` ([ADR-0000](../adr/general/0000-ai-development-workflow.md#decision) decision 6), tests named after the [acceptance scenarios](../product/prd.md#8-acceptance-scenarios), and pull requests with reading guides |
| Operations | Added by this project | Bicep, alert rules, a runbook and `lessons-learned.md` |

## Working rules

The working rules live in the repository's [`CLAUDE.md`](../../CLAUDE.md#building), under "Building", because Claude Code reads that file in every session. The git procedure behind them (branches, commits and pull requests) is the [/git-ops](../../.claude/skills/git-ops/SKILL.md) skill. Every pull request starts from [the template](../../.github/pull_request_template.md), which GitHub fills in automatically.

## Lessons learned

During construction, anything that surprised us goes into `docs/process/lessons-learned.md`, one entry per lesson. That includes a wrong assumption, a platform limit, or an approach that failed.
