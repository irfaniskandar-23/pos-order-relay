# Documentation map

Each topic has exactly one home. Other documents link to that home instead of repeating it.

| Document | Answers |
|---|---|
| [product/prd.md](product/prd.md) | **What** gets built, for whom, in which phase, and what "done" means: problem, goals, user stories, requirements, acceptance scenarios, metrics, release plan |
| [product/discovery.md](product/discovery.md) | The original problem statements and proposal that started the project |
| [architecture/architecture.md](architecture/architecture.md) | **What the system is**: the big-picture diagrams for each product, how the two products talk, the components, the tech stack, deployment and reliability |
| [architecture/data-model.md](architecture/data-model.md) | Every table and column in the relay and ops databases, with ERDs: type, keys, constraints, an example value, and why each was chosen |
| [adr/README.md](adr/README.md) | **Why** each significant technical choice was made, what else was considered, and the detailed flow diagrams. ADRs sit in three folders: general, the order plane and the ops portal. |
| [superpowers/](superpowers/) | **What exactly** each piece of work builds (a spec, with the details the ADRs leave open) and **how**, step by step (a plan). Grouped like the ADRs: general, the order plane and the ops portal. |
| [engineering/developer-experience.md](engineering/developer-experience.md) | How do I run and test it on my own machine? |
| [engineering/demo.md](engineering/demo.md) | How is it demonstrated, live and recorded? |
| [process/ai-development-lifecycle.md](process/ai-development-lifecycle.md) | How is AI used to *build* the project, and where does the human decide? |
| [process/inception-log.md](process/inception-log.md) | Which AI proposals did the human change during design? |
| [open-questions.md](open-questions.md) | What's still undecided, who decides it, and by when? |

## Reading order

1. **Product:** the [PRD](product/prd.md) summary, goals and release plan.
2. **Big picture:** [architecture](architecture/architecture.md) §2 (system context), then §4.1 and §5.1 (one diagram per product).
3. **Decisions:** the [ADR index](adr/README.md), starting with [ADR-0003](adr/order-plane/0003-order-plane.md) (order plane) and [ADR-0014](adr/ops-portal/0014-ops-portal.md) (ops portal).

## Conventions

- **What, shape, why.** The PRD says *what* gets built. The architecture says *what the system is* and how it fits together. ADRs say *why* each technical choice was made.
- **One template per document type.** Every ADR follows the [ADR template](adr/README.md#template). The PRD follows a standard product spec structure.
- **Diagrams are code.** They're Mermaid blocks inside the docs, so pull requests review them like any other change. The big picture lives in the architecture, and each flow lives next to the decision that shapes it.
- **Links, not names.** A reference to an ADR, a problem (A1–B3, P1–P6), a requirement or a scenario (S1–S10) is a link to its home.
- **Plain language.** Every term is explained the first time it appears. The PRD has a glossary.
- **Open questions shrink.** Once a question is decided, its answer moves to its home document and the question is deleted.
