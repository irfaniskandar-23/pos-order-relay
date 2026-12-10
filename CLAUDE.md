# CLAUDE.md

Guidance for Claude Code in this repository. People should start with the [README](README.md).

## The docs are the source of truth

The design is decided before the code. Read the relevant documents before designing or changing anything.

| Question | Home |
|---|---|
| What gets built, and in which milestone | [PRD](docs/product/prd.md) (milestones in §10) |
| What the system is, and the contracts between the two products | [architecture.md](docs/architecture/architecture.md) |
| Why each technical choice was made | [ADRs](docs/adr/README.md), in `general/`, `order-plane/` and `ops-portal/` |
| What exactly one piece of work builds, and its steps | Specs and plans in `docs/superpowers/<group>/`, grouped like the ADRs ([ADR-0000](docs/adr/general/0000-ai-development-workflow.md#decision) decision 6) |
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
7. **Check every tool against its official docs, never memory.** SDKs, limits and best practices change.
   - **Microsoft technology** (.NET, C#, ASP.NET Core, Azure Functions, Azure services, Entra ID, Bicep, Visual Studio): use the microsoft-docs plugin, which searches Microsoft Learn.
   - **Tools whose docs aren't on Microsoft Learn** (Aspire at aspire.dev, GitHub Actions, xUnit, Testcontainers): use their own official docs.
   - **Evidence:** when a decision or fix depends on the docs, link the page in the ADR or PR.
   - **The docs explain how a tool works. The ADRs decide what gets built.** If the docs show an ADR is wrong, follow rule 1.

## Building

1. **Small plans, small PRs.** A plan runs without stopping, so its size is how much code the human reads at once: one PR, read in one sitting. [/git-ops](.claude/skills/git-ops/SKILL.md) is the procedure.
   - **One reviewable outcome per PR, one coherent task per commit.** State the intended outcome and scope before editing.
   - **A commit holds one task's code, tests and docs together.** Distinct tasks get separate commits, even when they serve the same PR outcome. File count alone doesn't decide where a commit ends.
   - **Unrelated work becomes a follow-up before it's touched.** If it needs its own review decision, keep it out of the open PR and agree where it belongs. A later commit on the same branch is still part of the open PR.
   - **Review the whole diff against the PR's base before asking for review.** If it has grown past one sitting, propose a split, or explain which parts must stay together.
2. **The human merges.** Never merge a pull request yourself.
3. **Every PR follows [the template](.github/pull_request_template.md).**
4. **Readable over clever.** Comments explain why. No pattern the problem doesn't need.
5. **Versions live in the root build files.** The .NET version and package versions are set only in the root build files ([ADR-0001](docs/adr/general/0001-platform-and-runtime.md#decision) decision 3). A `.csproj` never sets them.
6. **Code follows [.editorconfig](.editorconfig).** The build enforces it, so a broken style rule fails the build like a compile error. `dotnet format PosOrderRelay.slnx` fixes most of them.
7. **Code follows [.claude/rules/](.claude/rules/code-style.md):** [code style](.claude/rules/code-style.md) (readability, DTO names) and [comments](.claude/rules/comments.md). The build checks what it can; the rest is on review.

## Docs

- Each topic has one home. Link to it instead of repeating it. Every reference to an ADR, a problem, a requirement or a scenario is a link.
- Documents carry no change logs. The [inception log](docs/process/inception-log.md) records the history, and an ADR's date line says when it changed.
- Save specs to `docs/superpowers/<group>/specs/` and plans to `docs/superpowers/<group>/plans/`, where `<group>` is `general`, `order-plane` or `ops-portal`, as for the ADRs. Exact package versions never go in a spec.
- After any doc change, run the link check: `python .github/scripts/check_links.py .`
