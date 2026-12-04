# CLAUDE.md

Guidance for Claude Code in this repository. People should start with the [README](README.md).

## The docs are the source of truth

The design is decided before the code. Read the relevant documents before designing or changing anything.

| Question | Home |
|---|---|
| What gets built, and in which milestone | [PRD](docs/product/prd.md) (milestones in §10) |
| What the system is, and the contracts between the two products | [architecture.md](docs/architecture/architecture.md) |
| Why each technical choice was made | [ADRs](docs/adr/README.md), in `general/`, `order-plane/` and `ops-portal/` |
| Tables, columns and why each was chosen | [data-model.md](docs/architecture/data-model.md) |
| What's still undecided, and by which milestone | [open-questions.md](docs/open-questions.md) |
| How AI is used to build the project | [ADR-0000](docs/adr/general/0000-ai-development-workflow.md), [AI development lifecycle](docs/process/ai-development-lifecycle.md) |

## Rules

1. **Every design decision follows the ADRs.** If a change needs something an ADR doesn't allow, stop and say so. The ADR is changed first, edited in place. The code never drifts from it silently.
2. **Nothing undecided gets invented.** An undecided topic goes in [open-questions.md](docs/open-questions.md) with the milestone it blocks. It never goes into a placeholder ADR or a guess in code.
3. **Don't start a topic before it's needed.** If a topic isn't needed until a later milestone (see the "Before" column), park it as an open question and say where it will be picked up.
4. **Code goes where [ADR-0024](docs/adr/general/0024-monorepo-layout.md) says:**
   - `order-plane/` and `ops-portal/` never reference each other.
   - Each app is one project. It's split only when something outside it must reference part of it.
   - If two projects need the same code, consider a small one-job project under `shared/`. Code shared only by tests and stand-ins lives in `simulators/`.
   - Share knowledge (records, lists), never a product's behaviour.
5. **Plain-word names.** Names in code, data and the UI should make sense to support staff in Malaysia, for example "health check", not "probe".
6. **Demo scale.** Size risks and solutions for a demo running on free tiers ([ADR-0008](docs/adr/general/0008-zero-cost-hosting.md)), and prefer the option that needs nothing built.
7. **Microsoft Learn is the source of truth for Microsoft technology.** Before writing, fixing or advising on anything Microsoft (.NET, C#, ASP.NET Core, Azure Functions, Azure services, Entra ID, Bicep, Visual Studio), check it with the microsoft-docs plugin, never from memory: SDKs, limits and best practices change. Link the Learn page in the ADR or PR when a decision or fix depends on it. For tools outside Microsoft Learn (Aspire at aspire.dev, GitHub Actions, xUnit, Testcontainers), use their official docs. The ADRs still decide *what* gets built. If Learn shows an ADR rests on something wrong, rule 1 applies.

## Building

1. **Small plans, small PRs.** A plan runs without stopping, so its size is how much code the human reads at once: one PR, read in one sitting.
2. **Tests first.** Every task starts with a failing test.
3. **The human merges.** Never merge a pull request yourself.
4. **Every PR follows [the template](.github/pull_request_template.md).**
5. **Record overrules.** When the human rejects a proposal, write down why, in the PR or the ADR.
6. **Readable over clever.** Comments explain why. No pattern the problem doesn't need.

## Docs

- Each topic has one home. Link to it instead of repeating it. Every reference to an ADR, a problem, a requirement or a scenario is a link.
- Documents carry no change logs. The [inception log](docs/process/inception-log.md) records the history, and an ADR's date line says when it changed.
- After any doc change, run the link check: `python .github/scripts/check_links.py .`

## Git

`main` is protected. Every change arrives through a pull request and is merged with a merge commit (no squash, no rebase). Commit messages follow Conventional Commits. Never push code that doesn't build.
