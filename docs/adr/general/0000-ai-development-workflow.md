# ADR-0000: AI development workflow

- **Status:** Accepted
- **Date:** 2026-10-30. Revised 2026-12-05: specs added between the ADRs and the plans (decision 6).
- **Deciders:** Project owner

## Context

The project has to show an AI-driven development lifecycle (planning, architecture, repository structure, code review, testing) as well as the software itself.

**Constraints**
- There is one developer, and Claude Code is the main tool.
- A Claude Pro plan has usage limits, so heavy multi-agent workflows burn through them quickly.
- The AI writes the code, but the developer **reads every line** before it's merged.
- Reviewers need to see where the *human* made the calls. Proving only that an AI produced the output isn't enough.

## Decision

1. **Superpowers (a Claude Code plugin) does the work.** Its skills run in this order: `brainstorming` → `writing-plans` → `test-driven-development` → `executing-plans` → `requesting-code-review` → `finishing-a-development-branch`.
2. **The process is described with AWS AI-DLC's three phases** (Inception, Construction, Operations). We follow the method but don't install AWS's tooling.
3. **We add the Operations phase ourselves**, because Superpowers stops at the merge. It covers Bicep, alert rules, a runbook and a lessons-learned log.
4. **Two ideas are borrowed without installing their tools:** EARS-style acceptance criteria (from Kiro and cc-sdd), and a lessons-learned log (from Compound Engineering).
5. **Code is built with `executing-plans`**, which works inline with one review at the end. It's the cheapest mode on a Pro plan. Plans are kept small, so each one produces one readable pull request.
6. **Three kinds of document, each answering one question:**

   | Document | Answers | Written by |
   |---|---|---|
   | ADR | **Why** a technical choice was made, for the whole project | Inception, or an ADR edit |
   | Spec | **What exactly** one piece of work builds: the details the ADRs leave open, such as which library and why, each with its official-docs link | `brainstorming` |
   | Plan | **How**, step by step, with the tests for each step | `writing-plans` |

   - Specs and plans live in `docs/superpowers/<group>/specs/` and `docs/superpowers/<group>/plans/`. The groups match the ADR folders: `general`, `order-plane` and `ops-portal`. The simulators belong to `order-plane`, and work that spans both products (`shared/`, `aspire/`, `infra/`, all of M0) belongs to `general`.
   - A spec builds on its group's ADRs and the general ones, and never contradicts them. A decision that would matter across milestones, or change the architecture, becomes an ADR instead.
   - Exact package versions never go in a spec. They live only in `Directory.Packages.props` and `global.json`.

How this works day to day is in [ai-development-lifecycle.md](../../process/ai-development-lifecycle.md).

## Options considered

Twelve frameworks were surveyed on 2026-10-30. Star counts are as of that date.

### Option A: Superpowers, described in AI-DLC phases (chosen)

| Dimension | Assessment |
|---|---|
| Complexity | Low: a handful of skills, chained in order |
| Cost | Low token use: inline execution, one review per plan |
| Scalability | Fits a single developer. Plans scale by staying small. |
| Team familiarity | High: it runs inside Claude Code |

**Pros:**
- Tests come first.
- Code review is built in.
- It's cheap on a Pro plan.

**Cons:**
- No Operations phase.
- Less widely recognised than spec-kit or AWS.

### Option B: GitHub spec-kit (144k★)

| Dimension | Assessment |
|---|---|
| Complexity | Medium: about seven documents per feature |
| Cost | Medium |
| Scalability | Works with any agent |
| Team familiarity | Medium |

**Pros:**
- Widely known.
- Works with any agent.

**Cons:**
- Heavy documentation per feature.
- No code-review step.

### Option C: AWS `aidlc-workflows` (5.6k★)

| Dimension | Assessment |
|---|---|
| Complexity | High: 33 stages, 14 agents, about 19 approval gates |
| Cost | Far too heavy for a Pro plan |
| Scalability | Built for teams |
| Team familiarity | Low |

**Pros:**
- The full AI-DLC method.

**Cons:**
- Far too heavy for one developer.
- It writes a `settings.json` that pre-approves about 45 tool permissions.

### Other alternatives

| Framework | Why not |
|---|---|
| OpenSpec (73k★) | Lightweight, but built mainly for changing existing codebases, and has no test-first rule |
| BMAD-METHOD (55k★) | A heavy set of personas, the most expensive per merged ticket in the benchmark below, and partway through a major version change |
| Kiro | A separate IDE whose terms forbid using it through other harnesses |
| Tessl | Has pivoted into an agent-skills platform |
| Compound Engineering (26k★) | A close runner-up, but it doesn't mention test-first, and its multi-agent reviews use more of the plan's limits |
| cc-sdd (3.7k★) | A close runner-up with a smaller community. We borrow its EARS idea. |
| CCPM, Agent OS | Each covers only part of the lifecycle |
| GSD | Archived in June 2026 |

## Trade-off analysis

- **What the evidence shows:**
  - The Uvik benchmark (October 2026) ran 50 tickets in Claude Code. Spec Kit, Kiro, BMAD and OpenSpec all landed within noise of each other.
  - Writing a spec first, with any of them, roughly **halved defects** (0.46 against 0.86 per merged ticket).
  - Birgitta Böckeler (Thoughtworks) found that these tools produce a lot of documentation to review: *"I'd rather review code than all these markdown files."*
- **The conclusion:** the step that matters is writing the spec first, and the framework around it matters less. So pick the lightest framework that still enforces tests and review.

## Consequences

- **Easier:** token use stays low, tests come first, and review is built in.
- **Harder:**
  - Operations isn't covered by the tooling, so this project owns it.
  - Only one lifecycle framework may be installed. Two would trigger on the same words and compete.
- **Revisit when:** the plan's usage limits change, or a lighter framework adds test-first and review.

## Action items

1. [x] Add the repository's `CLAUDE.md` with the working rules ([ai-development-lifecycle.md](../../process/ai-development-lifecycle.md#working-rules)).
2. [ ] Create `docs/process/lessons-learned.md` at the first construction lesson.

Sources: [Uvik SDD benchmark](https://uvik.net/spec-driven-development-benchmark/), [Böckeler on martinfowler.com](https://www.martinfowler.com/articles/exploring-gen-ai/sdd-3-tools.html), [AWS AI-DLC](https://aws.amazon.com/blogs/devops/ai-driven-development-life-cycle/), [Superpowers](https://github.com/obra/superpowers).
