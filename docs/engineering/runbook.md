# Runbook

What to do when an alert e-mail arrives. Every alert goes to the `pos-order-relay-alerts` action group ([ADR-0003 §10](../adr/order-plane/0003-order-plane.md#10-alerts), [ADR-0008](../adr/general/0008-zero-cost-hosting.md)).

## First, for any alert

1. **Read the alert's name.** Each one has its own section below.
2. **Check what changed.** Open the deploy workflow's latest runs on GitHub. A run within the last hour or so is the first suspect.
3. **If a merge broke it, revert it.** Run `git revert` on the merge commit in a new pull request, and merge it once CI is green. History is never rewritten ([ADR-0025 §7](../adr/general/0025-ci-cd-and-deployment.md#7-after-a-deploy-the-alive-check-when-something-breaks-revert)). A database change is undone by a **new migration** in that pull request, never by deleting the old one ([ADR-0026 §3](../adr/order-plane/0026-order-plane-code-structure.md#3-schema-changes-ef-core-migrations-applied-by-the-deploy)).
4. **Orders are never lost while you look.** Every order is in SQL from the moment it's acknowledged, and recovery is automatic once the cause is gone ([ADR-0003 §9](../adr/order-plane/0003-order-plane.md#9-automatic-recovery)). Don't re-run orders to "help": re-run is for `FAILED` and `REJECTED` orders only, after the cause is fixed.

## Orders are waiting on retries (`ScheduledMessages`)

**What it means:** the `orders` queue has held more than 5 scheduled messages for 5 minutes. Orders are waiting on retries, or a POS store's breaker is open.

1. In the relay database, look for an open breaker: `SELECT * FROM dbo.PosStoreBreakers WHERE IsOpen = 1`. From M3, the ops page shows "POS down" instead.
2. **A breaker is open:** that store's POS isn't answering. Tell the merchant. Nothing else is needed: health checks close the breaker when the POS answers, and the waiting orders drain by themselves.
3. **No breaker is open:** look at `RETRY_SCHEDULED` orders and their reason. A burst of `POS_ERROR` for one store while others are fine means the POS is failing some orders; they end `FAILED` and get re-run after the cause is fixed.
4. **During a demo,** check the mock POS's switches (`GET /switches`): a forgotten `pos-outage` switch causes this alert.

## Our own side is failing (`DeadletteredMessages`)

**What it means:** a message on the `orders` queue failed delivery 10 times. The failure is ours (SQL, Key Vault, a bug), not the POS's ([ADR-0003 §7](../adr/order-plane/0003-order-plane.md#7-classifying-results-did-the-pos-answer)).

1. Check the deploy history (step 2 above). A new bug is the usual cause: revert it.
2. Check the relay database isn't paused for the month: the `relay-free-amount-low` alert would have fired first.
3. Peek at the dead-letter queue in the Azure portal. The reason says why, for example `UnreadableMessage`.
4. Once the cause is fixed, the orders are re-queued by the admin command that comes with M4. Until then they show as Stuck, and nothing is lost.

## The daily check found something (`daily-check-alerts`)

**What it means:** last night's check found Stuck orders, or a store whose failure rate for the previous day was above the threshold ([PRD ORD-6](../product/prd.md#71-order-plane)). The alert clears by itself after 12 hours.

1. Peek at the message on the `daily-check-alerts` queue in the Azure portal. It holds the Stuck count and the stores above the threshold.
2. **Stuck orders:** part of the system has stalled. Check that the processor function isn't disabled (`AzureWebJobs.ProcessorFunction.Disabled`, the demo's pause), then follow "Our own side is failing". Never re-run a Stuck order ([PRD RUN-4](../product/prd.md#73-re-run)).
3. **A store above the threshold:** look at that store's orders by reason. `REQUIRE_SETUP` means its setup isn't finished; `REJECTED` means bad data; `FAILED` means the POS kept failing.

## The relay database's free amount is low (`relay-free-amount-low`)

**What it means:** 10% of the month's free database allowance is left. At 0 the database pauses until the 1st ([ADR-0008](../adr/general/0008-zero-cost-hosting.md)).

1. Stop any demo or load test that's running.
2. Look for something waking the database too often, such as a client calling `/health/ready` in a loop.

## Checking the alerts live

The alerts only fire in Azure ([PRD §8](../product/prd.md#8-acceptance-scenarios)). To check them after a deploy that changes them:

1. Turn on the mock POS's `pos-outage` switch, send at least 6 orders, and wait about 5 minutes for the `ScheduledMessages` e-mail. Turn the switch off; the orders complete.
2. The daily check's alert is checked by running `DailyFunction` by hand while an order is Stuck: `POST /admin/functions/DailyFunction` with the body `{}` and the app's master key in `x-functions-key` ([Learn](https://learn.microsoft.com/azure/azure-functions/functions-manually-run-non-http)).
