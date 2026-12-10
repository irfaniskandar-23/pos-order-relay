# M1 exit: V1 settled, V4 dropped

**Milestone:** [M1 Orders flow](../../../product/prd.md#phase-1-milestones). The second M1 exit PR, after the scenario tests ([M1 exit scenarios](../../order-plane/specs/2026-12-10-m1-exit-scenarios-design.md)). Both checks were listed as due before M1 in [open-questions.md](../../../open-questions.md#to-verify-during-the-build). **Docs only.**

## V1: GrabFood's webhook retries

- **Answer:** 4 attempts. The first retry comes within 500 ms, then at most 5 seconds apart ([GrabFood FAQ](https://developer.grab.com/docs/grabfood/api/v1-1-3/#section/Order/What-is-the-retry-mechanism-if-the-Submit-Order-and-Push-Order-State-webhook-API-request-fails)). Each attempt waits up to 10 seconds, so GrabFood gives up after about 50 seconds.
- **What it changes:** the free Azure SQL resumes in about a minute. So a resume can outlast every attempt, and that order never arrives. The PRD's S1 known exception said the retry "then succeeds", which isn't guaranteed.
- **Owner's decision (2026-12-10):** it's a demo, so the risk is accepted. There's no keep-warm, and no change to "save, then reply" ([ADR-0003 §2](../../../adr/order-plane/0003-order-plane.md#2-ingest-save-then-send)). A missed order can be fetched with List orders, which keeps 30 days ([GrabFood FAQ](https://developer.grab.com/docs/grabfood/api/v1-1-3/#section/Order/How-can-I-retrieve-the-order-received-throughout-a-specified-period)).
- **Where it's recorded:** the PRD's S1 known exception, and [ADR-0003 action item 5](../../../adr/order-plane/0003-order-plane.md#action-items), ticked.

## V4: instance size and always-ready, dropped

- **Owner's decision (2026-12-10):** don't measure. In a demo, a Functions cold start only slows the first order after a quiet period. The order plane keeps Microsoft's default 2,048 MB, with no always-ready instance ($0).
- **Where it's recorded:** [ADR-0008's Consequences](../../../adr/general/0008-zero-cost-hosting.md#consequences). The links to V4 in ADR-0001 and architecture.md now point there.
- **Left for M2:** the comment on `instanceMemoryMB` in `infra/main.bicep` still mentions V4. Any `infra/` change redeploys every app ([ADR-0025 §4](../../../adr/general/0025-ci-cd-and-deployment.md#4-deploy-only-what-changed)), so the comment is fixed in M2's first infra change, which redeploys anyway.

## Also in this PR

- The README's status: M1 done, M2 next.
- [Q22](../../../open-questions.md#to-decide), the runbook, parked for M2.
