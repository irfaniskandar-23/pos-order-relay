# ADR-0008: Run live on Azure free tiers

- **Status:** Accepted
- **Date:** 2026-10-30. Revised 2026-11-30: the sweep triggers and the ops portal's hosting are folded in. Revised 2026-12-03: Key Vault's cost rules moved here from ADR-0010. Revised 2026-12-05: the mock POS and the ops portal get their own F1 plan (former Q4). Revised 2026-12-08: the mock POS has no database. Revised 2026-12-10: no always-ready instance, without measuring (Consequences). Revised again 2026-12-10: the alert row counts its time series (M2). Revised 2026-12-16: telemetry moves to Sentry's free plan. Revised 2026-12-28: one scheduled run a day may send orders, inside set limits (rule 7).
- **Deciders:** Project owner

## Context

The system has to stay **live in Azure all the time**, so it can be shown at any moment, and cost **about $0 a month**. Prices below are Southeast Asia list prices, checked on 2026-10-30.

## Decision

| Part | Choice | Cost |
|---|---|---|
| Functions | **Flex Consumption**, with no always-ready instances. The free grant per subscription per month is 250,000 executions and 100,000 GB-s, roughly 250 full demo runs. | $0 |
| Databases | **Azure SQL free tier** for each of the two databases: relay and ops (audit log). The mock POS keeps its orders in memory ([ADR-0021](../order-plane/0021-order-plane-testing.md)). Each gets 100,000 vCore-seconds and 32 GB a month, and a subscription can have up to 10. Each is set to *pause until next month* when its allowance runs out, so it can never bill. | $0 |
| Queue | **Service Bus Basic**: no monthly fee, $0.05 per million operations. Service Bus has no free tier. | Cents |
| Mock POS and ops portal | **This project's own App Service F1 plan**, in its resource group. F1's CPU and memory limits are per plan, so sharing another project's plan would share its limits. A subscription can have 10 free plans per region ([limits](https://learn.microsoft.com/azure/azure-resource-manager/management/azure-subscription-service-limits#azure-app-service-limits)). Functions can't run on F1. | $0 |
| Storage (required by Functions; also holds the `sweep-requests` queue), Key Vault | Pay per use | Cents ([Key Vault below](#keeping-key-vault-at-cents)) |
| Telemetry | **Sentry's free Developer plan**, one project per app, outside Azure ([ADR-0009](0009-local-development.md#decision) decision 3). Its monthly quotas include 5 million spans and 5 GB of logs ([Sentry](https://sentry.io/pricing/)). The pay-as-you-go budget stays at $0, so data past a quota isn't accepted instead of billed ([Sentry](https://docs.sentry.io/pricing/quotas/)). | $0 |
| Alerts | **Metric alerts only**, which have a free allowance counted in monitored time series ([Learn](https://learn.microsoft.com/azure/azure-monitor/alerts/alerts-metric-multiple-time-series-single-rule#metric-alerts-pricing)). Each alert here watches one time series: four in all (the database's free amount, scheduled and dead-lettered orders, and the daily check's queue). Failed functions alert through Sentry, for free ([ADR-0003 §10](../order-plane/0003-order-plane.md#10-alerts)). Log-search alerts cost $0.50 to $3 each per month. | $0 |
| Spending guard | An Azure budget alert at **$1** | $0 |

**Rules that follow from the free SQL tier**

The free tier pauses after 15 minutes without connections. Resuming takes about a minute, and the first connection fails with error 40613 while it wakes. Each wake costs at least about 450 vCore-seconds (15 minutes at the 0.5 vCore minimum), so **the month allows roughly 200 wakes**. Demos, deployments, health checks, reviewers and real traffic all share them.

1. **No timer may poll SQL.** The outbox sweep runs on a sweep request after a failed send, at the end of processor runs (when the database is already awake), and once a day ([ADR-0003 §5](../order-plane/0003-order-plane.md#5-who-sends-outbox-rows)).
2. **Alerts watch Service Bus and Functions metrics, not SQL.**
3. **Connection-retry logic is mandatory.** The first webhook after a quiet period can take longer than 10 seconds. Grab's retry delivers it, and the unique indexes keep it to one order ([ADR-0003 §3](../order-plane/0003-order-plane.md#3-duplicate-deliveries)).
4. **No anonymous endpoint touches SQL**, so strangers can't spend the wake budget ([ADR-0010](0010-security-boundaries.md)). Signed-in reviewers share the budget: that's an accepted risk for a demo ([ADR-0014 §3](../ops-portal/0014-ops-portal.md#3-reads-come-straight-from-the-relay-databases-ops-views)).
5. **A free metric alert on each database's *free amount remaining*** warns well before the allowance runs out. Running out pauses that database until the 1st of the next month.
6. **Before a live demo,** the demo script calls `/health/ready` to wake the database ([demo](../../engineering/demo.md)).
7. **One scheduled run a day may send orders** ([daily orders](../../superpowers/general/specs/2026-12-28-daily-orders-design.md)), as a single batch, so it wakes the database once. It sends nothing when the relay database has used 80% of its 32 GB, or has less than 25% of the month's compute left.

### Keeping Key Vault at cents

Southeast Asia retail prices, checked 2026-11-28:
- **Standard tier only.** No monthly fee, and $0.03 per 10,000 operations on secrets and RSA 2048 keys.
- **Never used:**
  - automated key rotation ($1 per rotation);
  - secret renewal ($1 each);
  - certificates ($3 per renewal);
  - Premium HSM keys (from $1 per key per month);
  - Managed HSM or Dedicated HSM ($3.20 and $4.85 per hour).

  Rotation is scripted instead.
- **Cache what's read:** the configuration reloads every 30 minutes, and POS keys are cached.
- **Estimated use:** 5,000 to 10,000 operations a month, about $0.02 to $0.03. The worst case, with one instance running all month, is about $0.17.

## Options considered

### Option A: Free tiers, live all the time (chosen)

| Dimension | Assessment |
|---|---|
| Complexity | Medium: the wake budget shapes the design (no polling, event-triggered sweeps) |
| Cost | About $0. Service Bus, Storage and Key Vault cost cents. |
| Scalability | Demo scale. The wake budget is the binding limit. |
| Team familiarity | High |

**Pros:**
- Always verifiable.
- No bill.

**Cons:**
- Cold starts and database wake delays.
- A monthly wake budget.

### Option B: Always-on SQL Basic plus an always-ready Function

| Dimension | Assessment |
|---|---|
| Complexity | Low: no wake budget to design around |
| Cost | About $5 to $12 a month |
| Scalability | Better |
| Team familiarity | High |

**Pros:**
- No first-order delay.
- Polling becomes affordable.

**Cons:**
- Breaks the $0 budget.

### Option C: Deploy only before interviews

| Dimension | Assessment |
|---|---|
| Complexity | Low |
| Cost | Near $0 |
| Scalability | Not applicable |
| Team familiarity | High |

**Pros:**
- Cheapest.

**Cons:**
- The system can't be verified at any time, which is the point of a live portfolio.

## Trade-off analysis

Option A costs design effort instead of money. The constraint it adds (no polling, so sweeps are triggered by events) also makes the design better at showing event-triggered recovery. Option B is the right answer for a production deployment, where always-on SQL Basic (about $4.90 a month) would remove the sleep and the first-order delay.

## Consequences

- **Harder:** the first request after a quiet period is slow:
  - **Functions** scale to zero, so the first request has a cold start. An always-ready instance (about $6.60 a month at 512 MB) isn't used, and the order plane keeps Microsoft's default size of 2,048 MB. The owner decided on 2026-12-10 not to measure: in a demo, a cold start only slows the first order after a quiet period.
  - **The F1 mock POS** also sleeps when idle. The first POS call after a quiet period is slow, and the processor's retry handles it, which shows the retry path working in the live system. A sleeping mock POS also forgets its orders, which a stand-in accepts ([M1.9 design](../../superpowers/order-plane/specs/2026-12-08-m1-9-mock-pos-design.md)).
- **Harder:** running out of the wake budget would stop the system until the 1st. The free-amount alert is the guard.
- **Revisit when:** reviewer traffic or real use approaches the wake budget. The first steps would then be the reviewer snapshot ([ADR-0014](../ops-portal/0014-ops-portal.md#options-considered)), or always-on SQL Basic.

## Action items

1. [ ] Set each database's auto-pause behaviour and *pause until next month* in Bicep.
2. [ ] Create the free-amount-remaining metric alert for each database, with the databases in M1.
3. [x] Create the $1 budget alert, for this project's resource group only ([bootstrap.ps1](../../../infra/bootstrap.ps1)).

Sources: [Functions pricing](https://azure.microsoft.com/en-us/pricing/details/functions/), [Flex Consumption billing](https://learn.microsoft.com/azure/azure-functions/flex-consumption-plan#billing), [Azure SQL free tier](https://learn.microsoft.com/azure/azure-sql/database/free-tier), [SQL auto-resume](https://learn.microsoft.com/azure/azure-sql/database/serverless-tier-auto-pause-resume), [Functions on dedicated plans](https://learn.microsoft.com/azure/azure-functions/dedicated-plan).
