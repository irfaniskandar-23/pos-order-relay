# Demo

The demo is built around an outage, not the happy path. The POS goes down, yet nothing is lost and nothing is duplicated. An alert fires, everything recovers, and the ops page shows exactly what happened. Every step maps to an [acceptance scenario](../product/prd.md#8-acceptance-scenarios).

## Audiences

| Who | Time they give | What they get |
|---|---|---|
| Someone skimming | 30 seconds | The README: a 60-second recording of the outage demo, the architecture diagrams and the CI badge |
| A reviewer | 2–5 minutes | Signs in to the live ops page with a Microsoft account and explores the seeded demo data, read-only |
| An engineer | 5 minutes | Clones the repo, runs `aspire run` and the demo script, and watches the ops page and the Aspire dashboard |
| An interviewer | 20+ minutes | A live run against Azure, then the code behind each step, then the trail of documents |

## The outage script

`simulators/demo.ps1 outage` runs these steps in order, against the local stack or Azure ([running it](#running-the-demo)).

0. **Warm-up.** Call `/health/ready` until it returns 200. This wakes the free-tier SQL database, which can take up to about a minute.
1. Send a lunch-rush burst of orders. Each one is acknowledged within 10 seconds ([S1](../product/prd.md#s1)).
2. Turn on the mock POS's `pos-outage` switch ([the switches](../superpowers/order-plane/specs/2026-12-10-m2-recovery-design.md#the-failure-mode-switches)).
3. Orders wait as scheduled retries, the store's breaker opens, and the alert fires ([S2](../product/prd.md#s2)).
4. Resend some orders: there's still only one POS order each ([S3](../product/prd.md#s3)). Send an edit, then resend an older edit: the POS keeps the newest version ([S4](../product/prd.md#s4)).
5. Send an invalid order. It's rejected immediately, with a reason ([S5](../product/prd.md#s5)).
6. Switch the POS back on. The health check finds it answering, and waiting orders drain by themselves, with no re-run needed.
7. Send orders with the item code `ZZERR1`, which the POS always fails while answering everything else. Those orders end as `FAILED`.
8. **On the ops page:** filter to Needs attention. The cards add up, the `FAILED` orders share one cause, and the invalid order says "fix first". Open one order and copy its payload ([S6](../product/prd.md#s6), [S7](../product/prd.md#s7)).
9. As admin, choose "Re-run all N matching" for the `FAILED` cause and confirm. After a refresh, every recoverable order is in the POS exactly once, with one audit entry each ([S8](../product/prd.md#s8)).
10. A final tally prints how many orders were sent, how many are in the POS with their newest edit, how many were kept out on purpose by cause, and how many were lost: zero ([SM-2](../product/prd.md#9-success-metrics)). The ops page shows each kept-out order's reason.

Every step except the alert e-mail is also an automated test, so on every commit the CI badge proves what the demo shows.

## Running the demo

- **Locally:** `aspire run`, then press Start on `demo-data` in the Aspire dashboard, which writes the Kopi Kita stores and the demo day. Then run `./simulators/demo.ps1`. It pauses before the POS comes back, and for steps 8 and 9.
- **On Azure:** `./simulators/demo.ps1 -Target Azure`, signed in with `az login`, with access to the Key Vault and the `Orders.Admin` role. Retries and health checks are minutes apart there, so the tally waits up to 20 minutes.
- **One scenario at a time:** `./simulators/demo.ps1 <command>`, in any order and on either target. `help` lists the commands ([the simulator's design](../superpowers/general/specs/2026-12-18-grab-simulator-and-demo-script-design.md#the-two-pieces)).
- **The tally** checks every order sent since the last `clear`. Each outage run gets its own record. Run `clear` after restarting the stack, because the mock POS forgets its orders.

## Live environment

The system runs in Azure all the time on free tiers ([ADR-0008](../adr/general/0008-zero-cost-hosting.md)). A short recording also shows what only real Azure can show: the alert e-mail, managed identity, and one order's trace in Sentry.

## Honesty notes

- GrabFood is simulated from its public API documentation. There's no real Grab connection.
- The POS is a mock with its own contract. It returns 409 for a duplicate external order ID. A real POS might not, and the POS client would then need to look up the order before creating it.
- All data is synthetic. Reviewers still see personal fields masked, to show the policy working.
- The warm-up is a demo convenience only, because a real platform doesn't ping first. The design's real answer to a sleeping database is the platform's retry plus the unique indexes.
